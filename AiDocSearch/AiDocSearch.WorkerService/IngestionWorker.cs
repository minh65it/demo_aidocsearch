using AiDocSearch.Common.Options;
using AiDocSearch.Data;
using AiDocSearch.Data.Models.Entities;
using AiDocSearch.Ingestion;
using AiDocSearch.Ingestion.Chunking;
using AiDocSearch.Ingestion.Embeddings;
using AiDocSearch.Ingestion.Extraction;
using AiDocSearch.Ingestion.Pipeline;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AiDocSearch.WorkerService;

/// <summary>
/// Background service that keeps the database in sync with the document folders: a periodic full scan (reconcile) plus a
/// debounced FileSystemWatcher trigger for fast updates. Ingestion is skipped entirely while Azure OpenAI is a placeholder.
/// </summary>
public class IngestionWorker(
    IServiceScopeFactory scopeFactory,
    DocumentExtractorRouter extractors,
    IChunker chunker,
    IEmbeddingService embeddings,
    IOptions<IngestionOptions> options,
    IOptions<AzureOpenAIOptions> aiOptions,
    ILogger<IngestionWorker> logger) : BackgroundService
{
    /// <summary>Attempts to hash a file that another process has locked before giving up until the next scan.</summary>
    private const int LockedFileRetries = 3;

    /// <summary>Binary-style signal (max count 1) set by watcher events; coalesces any number of events into one wake-up.</summary>
    private readonly SemaphoreSlim _changed = new(0, 1);

    /// <summary>Scan loop: scan, then sleep until a file event or the reconcile interval. Errors in a scan are logged and never stop the worker.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Max(5, options.Value.ScanIntervalSeconds));
        var debounce = TimeSpan.FromSeconds(Math.Max(0, options.Value.WatchDebounceSeconds));
        using var watcher = StartWatcher();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ScanOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Ingestion scan failed");
            }

            try
            {
                // Wake on a file event or after the reconcile interval, whichever comes first.
                if (await _changed.WaitAsync(interval, stoppingToken))
                {
                    // Debounce: keep waiting while more events arrive (editors fire bursts of events).
                    while (await _changed.WaitAsync(debounce, stoppingToken)) { }
                    logger.LogDebug("File change detected; rescanning");
                }
            }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Starts a recursive watcher on the root that signals <c>_changed</c>; returns null (periodic scan only) if disabled, the root is missing, or setup fails.</summary>
    private FileSystemWatcher? StartWatcher()
    {
        var root = options.Value.RootFolder;
        if (!options.Value.WatchEnabled || string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return null;
        try
        {
            var w = new FileSystemWatcher(root) { IncludeSubdirectories = true, EnableRaisingEvents = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
            void Signal(object? s, EventArgs e) { try { _changed.Release(); } catch (SemaphoreFullException) { } }
            w.Created += Signal; w.Changed += Signal; w.Deleted += Signal; w.Renamed += Signal;
            w.Error += (_, e) => { logger.LogWarning(e.GetException(), "File watcher error; relying on periodic rescan"); Signal(null, EventArgs.Empty); };
            w.EnableRaisingEvents = true;
            logger.LogInformation("Watching {Root} for changes (debounce {Debounce}s)", root, options.Value.WatchDebounceSeconds);
            return w;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not start file watcher; relying on periodic rescan");
            return null;
        }
    }
    /// <summary>
    /// One full pass: ingests every supported, non-temporary file under an owner folder (files directly in the root have no owner and are
    /// ignored), then soft-deletes documents whose files vanished. A failing file is logged and does not abort the pass.
    /// </summary>
    internal async Task ScanOnceAsync(CancellationToken ct)
    {
        var root = options.Value.RootFolder;
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            logger.LogWarning("Ingestion root folder '{Root}' is not set or does not exist; set Ingestion:RootFolder. Skipping scan.", root);
            return;
        }

        if (!embeddings.IsConfigured)
        {
            logger.LogWarning("Azure OpenAI is not configured (endpoint '{Endpoint}' / API key are placeholders). Skipping ingestion; " +
                "set real values via `dotnet user-secrets set` or sign in with `az login`.", aiOptions.Value.Endpoint);
            return;
        }

        var seen = new HashSet<(string Owner, string Path)>();
        foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            if (FileFilter.IsTemporary(file) || !extractors.CanExtract(file)) continue;
            var mapped = OwnerMapper.Map(root, file, options.Value.SharedFolderName);
            if (mapped is null) continue;

            seen.Add((mapped.Value.OwnerId, mapped.Value.RelativePath));
            try
            {
                await ProcessFileAsync(file, mapped.Value.OwnerId, mapped.Value.RelativePath, ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to ingest {File}", file);
            }
        }

        await SoftDeleteMissingAsync(seen, ct);
    }

    /// <summary>Marks documents not seen in this scan as deleted (soft delete keeps the row and history) and removes their chunks immediately so they can no longer be retrieved.</summary>
    private async Task SoftDeleteMissingAsync(HashSet<(string Owner, string Path)> seen, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var live = await db.Documents.Where(d => !d.IsDeleted).ToListAsync(ct);
        foreach (var doc in live.Where(d => !seen.Contains((d.OwnerId, d.Path))))
        {
            doc.IsDeleted = true;
            // Drop chunks so deleted content can never be retrieved.
            await db.Chunks.Where(c => c.DocumentId == doc.Id).ExecuteDeleteAsync(ct);
            logger.LogInformation("Soft-deleted missing document {Owner}/{Path}", doc.OwnerId, doc.Path);
        }
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Ingests one file. Skips it if the file hash matches an Indexed, live document (failed or soft-deleted rows are retried or revived).
    /// Otherwise extracts, chunks, reuses embeddings of chunks whose content hash is unchanged (saving embedding cost), embeds only the
    /// new chunks, and swaps chunks in one transaction so searches never see a half-indexed document. The document hash is stored only
    /// after success, so a failure leaves it Failed and the file is retried on the next scan.
    /// </summary>
    private async Task ProcessFileAsync(string file, string ownerId, string relativePath, CancellationToken ct)
    {
        var hash = await HashWithRetryAsync(file, ct);
        if (hash is null)
        {
            logger.LogWarning("File {File} is locked; will retry on next scan", file);
            return;
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var doc = await db.Documents.Include(d => d.Chunks)
            .FirstOrDefaultAsync(d => d.OwnerId == ownerId && d.Path == relativePath, ct);

        if (doc is not null && ChangeDetection.IsUnchanged(doc.Status == DocumentStatus.Indexed ? doc.ContentHash : null, doc.IsDeleted, hash))
            return;

        var info = new FileInfo(file);
        if (doc is null)
        {
            doc = new Document { OwnerId = ownerId, Path = relativePath };
            db.Documents.Add(doc);
        }
        doc.FileName = info.Name;
        doc.FileType = info.Extension.TrimStart('.').ToLowerInvariant();
        doc.SizeBytes = info.Length;
        doc.LastModified = info.LastWriteTimeUtc;
        doc.IsDeleted = false;
        doc.Status = DocumentStatus.Pending;

        var job = new IngestionJob { Document = doc, Status = IngestionJobStatus.Running, Attempts = 1, StartedAt = DateTime.UtcNow };
        db.IngestionJobs.Add(job);
        await db.SaveChangesAsync(ct);

        try
        {
            var markdown = await extractors.ExtractAsync(file, ct);
            var chunks = chunker.Chunk(markdown);

            var existing = doc.Chunks.OrderBy(c => c.ChunkIndex).ToList();
            var reuse = ChangeDetection.MatchReusableChunks(existing.Select(c => c.ContentHash).ToList(), chunks);

            var toEmbed = Enumerable.Range(0, chunks.Count).Where(i => reuse[i] is null).ToList();
            var vectors = toEmbed.Count == 0
                ? []
                : await embeddings.EmbedAsync(toEmbed.Select(i => chunks[i].Content).ToList(), ct);

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var reusedIds = reuse.Where(r => r is not null).Select(r => existing[r!.Value]).ToHashSet();
            db.Chunks.RemoveRange(existing.Where(c => !reusedIds.Contains(c)));

            var model = aiOptions.Value.EmbeddingDeployment;
            for (var i = 0; i < chunks.Count; i++)
            {
                var c = chunks[i];
                var entity = reuse[i] is { } idx ? existing[idx] : new Chunk { DocumentId = doc.Id, Embedding = null };
                if (reuse[i] is null)
                {
                    entity.Embedding = new SqlVector<float>(vectors[toEmbed.IndexOf(i)]);
                    entity.EmbeddingModel = model;
                    doc.Chunks.Add(entity);
                }
                entity.OwnerId = ownerId;
                entity.ChunkIndex = c.Index;
                entity.Content = c.Content;
                entity.HeadingPath = c.HeadingPath;
                entity.PageNumber = c.PageNumber;
                entity.TokenCount = c.TokenCount;
                entity.ContentHash = c.ContentHash;
            }

            doc.ContentHash = hash;
            doc.Status = DocumentStatus.Indexed;
            doc.IndexedAt = DateTime.UtcNow;
            job.Status = IngestionJobStatus.Succeeded;
            job.CompletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            logger.LogInformation("Indexed {Owner}/{Path}: {Chunks} chunks ({Embedded} embedded)", ownerId, relativePath, chunks.Count, toEmbed.Count);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            var failed = await db.Documents.FirstAsync(d => d.Id == doc.Id, ct);
            failed.Status = DocumentStatus.Failed;
            var failedJob = await db.IngestionJobs.FirstAsync(j => j.Id == job.Id, ct);
            failedJob.Status = IngestionJobStatus.Failed;
            failedJob.Error = ex.Message.Length > 4000 ? ex.Message[..4000] : ex.Message;
            failedJob.CompletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            throw;
        }
    }

    /// <summary>Hashes the file, retrying with a growing delay on IO errors (e.g. still being written); returns null if it stays locked.</summary>
    private static async Task<string?> HashWithRetryAsync(string file, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= LockedFileRetries; attempt++)
        {
            try { return await Hashing.Sha256HexOfFileAsync(file, ct); }
            catch (IOException) when (attempt < LockedFileRetries) { await Task.Delay(TimeSpan.FromMilliseconds(500 * attempt), ct); }
            catch (IOException) { return null; }
        }
        return null;
    }
}