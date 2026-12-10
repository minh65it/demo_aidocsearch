using AiDocSearch.Common.Options;
using AiDocSearch.Ingestion;
using AiDocSearch.Ingestion.Chunking;
using AiDocSearch.Ingestion.Embeddings;
using AiDocSearch.Ingestion.Pipeline;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace AiDocSearch.Ingestion.Tests;

/// <summary>Tests for heading-aware, token-bounded markdown chunking.</summary>
public class ChunkerTests
{
    private static MarkdownChunker Create(int min = 20, int max = 60, int overlap = 15) =>
        new(new TiktokenTokenCounter(), Options.Create(new IngestionOptions { ChunkMinTokens = min, ChunkMaxTokens = max, ChunkOverlapPercent = overlap }));

    private static string Words(int n, string w = "alpha") => string.Join(' ', Enumerable.Repeat(w, n)) + ".";

    [Fact]
    public void Prepends_heading_path_and_splits_sections()
    {
        var md = $"# Guide\n\n## Setup\n\n{Words(30)}\n\n## Usage\n\n{Words(30, "beta")}";
        var chunks = Create().Chunk(md);

        Assert.Equal(2, chunks.Count);
        Assert.Equal("Guide > Setup", chunks[0].HeadingPath);
        Assert.StartsWith("Guide > Setup", chunks[0].Content);
        Assert.Equal("Guide > Usage", chunks[1].HeadingPath);
    }

    [Fact]
    public void Merges_small_sections_until_minimum()
    {
        var md = "# A\n\nshort one.\n\n# B\n\nshort two.";
        var chunks = Create(min: 300, max: 800).Chunk(md);
        Assert.Single(chunks);
    }

    [Fact]
    public void Keeps_tables_whole()
    {
        var table = string.Join('\n', Enumerable.Range(0, 40).Select(i => $"| row{i} | value{i} |"));
        var chunks = Create(max: 60).Chunk($"# T\n\n{table}");
        Assert.Contains(chunks, c => c.Content.Contains("| row0 |") && c.Content.Contains("| row39 |"));
    }

    [Fact]
    public void Splits_long_prose_with_overlap_and_respects_max()
    {
        var sentences = string.Join(' ', Enumerable.Range(0, 60).Select(i => $"Sentence number {i} talks about topic {i}."));
        var chunks = Create(min: 20, max: 60, overlap: 20).Chunk(sentences);

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.True(c.TokenCount <= 60 + 10));
        // Overlap: the end of chunk N appears at the start of chunk N+1.
        var lastSentence = chunks[0].Content.Split("\n\n").Last();
        Assert.Contains(lastSentence, chunks[1].Content);
    }

    [Fact]
    public void Same_input_gives_same_hashes()
    {
        var md = $"# X\n\n{Words(40)}";
        Assert.Equal(Create().Chunk(md).Select(c => c.ContentHash), Create().Chunk(md).Select(c => c.ContentHash));
    }
}

/// <summary>Tests for mapping file paths to owner ids (user folders, _shared).</summary>
public class OwnerMapperTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "root");

    [Fact]
    public void Folder_name_is_lowercased_owner()
    {
        var r = OwnerMapper.Map(Root, Path.Combine(Root, "Alice", "Sub", "Doc.md"));
        Assert.Equal(("alice", "Sub/Doc.md"), r);
    }

    [Theory]
    [InlineData("_shared")]
    [InlineData("_SHARED")]
    public void Shared_folder_maps_to_shared(string folder)
    {
        Assert.Equal("_shared", OwnerMapper.Map(Root, Path.Combine(Root, folder, "a.txt"))!.Value.OwnerId);
    }

    [Fact]
    public void Files_in_root_or_outside_root_are_ignored()
    {
        Assert.Null(OwnerMapper.Map(Root, Path.Combine(Root, "a.txt")));
        Assert.Null(OwnerMapper.Map(Root, Path.Combine(Path.GetTempPath(), "elsewhere", "bob", "a.txt")));
    }

    [Theory]
    [InlineData("~$report.docx", true)]
    [InlineData("draft.tmp", true)]
    [InlineData(".hidden.md", true)]
    [InlineData("notes.md", false)]
    public void Temp_files_are_detected(string name, bool expected) =>
        Assert.Equal(expected, FileFilter.IsTemporary(Path.Combine(Root, "u", name)));
}

/// <summary>Tests for hash-based change detection and embedding reuse matching.</summary>
public class ChangeDetectionTests
{
    [Fact]
    public async Task File_hash_is_stable_and_changes_with_content()
    {
        var path = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(path, "hello");
            var h1 = await Hashing.Sha256HexOfFileAsync(path, default);
            var h2 = await Hashing.Sha256HexOfFileAsync(path, default);
            await File.WriteAllTextAsync(path, "hello!");
            var h3 = await Hashing.Sha256HexOfFileAsync(path, default);
            Assert.Equal(h1, h2);
            Assert.NotEqual(h1, h3);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Unchanged_requires_same_hash_and_not_deleted()
    {
        Assert.True(ChangeDetection.IsUnchanged("AB", false, "ab"));
        Assert.False(ChangeDetection.IsUnchanged("AB", true, "AB"));
        Assert.False(ChangeDetection.IsUnchanged("AB", false, "CD"));
        Assert.False(ChangeDetection.IsUnchanged(null, false, "AB"));
    }

    [Fact]
    public void Reuses_chunks_with_identical_hash_once()
    {
        TextChunk C(int i, string h) => new(i, "x", null, 1, h);
        var reuse = ChangeDetection.MatchReusableChunks(["a", "b", "a"], [C(0, "a"), C(1, "new"), C(2, "a"), C(3, "a")]);
        Assert.Equal(new int?[] { 0, null, 2, null }, reuse);
    }
}

/// <summary>Tests for the embedding service using a fake generator.</summary>
public class EmbeddingServiceTests
{
    private sealed class FakeGenerator : IEmbeddingGenerator<string, Embedding<float>>
    {
        public List<int> BatchSizes { get; } = [];
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
        {
            var list = values.ToList();
            BatchSizes.Add(list.Count);
            return Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(list.Select(v => new Embedding<float>(new float[] { v.Length, 1 })).ToList()));
        }
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }

    [Fact]
    public async Task Batches_requests_and_keeps_order()
    {
        var fake = new FakeGenerator();
        var svc = new EmbeddingService(fake, Options.Create(new AzureOpenAIOptions()), Options.Create(new IngestionOptions { EmbeddingBatchSize = 2 }));

        var result = await svc.EmbedAsync(["a", "bb", "ccc", "dddd", "eeeee"], default);

        Assert.Equal([2, 2, 1], fake.BatchSizes);
        Assert.Equal([1f, 2f, 3f, 4f, 5f], result.Select(v => v[0]));
    }

    [Fact]
    public async Task Placeholder_configuration_skips_azure_with_clear_error()
    {
        var svc = new EmbeddingService(null, Options.Create(new AzureOpenAIOptions { Endpoint = "https://REPLACE_ME_DUMMY.openai.azure.com/", ApiKey = "REPLACE_ME_DUMMY_KEY" }), Options.Create(new IngestionOptions()));
        Assert.False(svc.IsConfigured);
        var ex = await Assert.ThrowsAsync<AzureOpenAINotConfiguredException>(() => svc.EmbedAsync(["x"], default));
        Assert.Contains("placeholder", ex.Message);
        Assert.True(new AzureOpenAIOptions { Endpoint = "https://<your-resource>.openai.azure.com/" }.IsPlaceholder);
        Assert.False(new AzureOpenAIOptions { Endpoint = "https://real.openai.azure.com/" }.IsPlaceholder);
    }
}