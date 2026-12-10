using AiDocSearch.Common;
using AiDocSearch.Common.Search;
using AiDocSearch.Data;
using AiDocSearch.Data.Models.Entities;
using AiDocSearch.Ingestion.Embeddings;
using AiDocSearch.Services.Search;
using Microsoft.Data.SqlTypes;
using Microsoft.EntityFrameworkCore;

namespace AiDocSearch.Services.Tests;

/// <summary>Tests that the generated search SQL applies the owner filter.</summary>
public class SearchQueryBuilderTests
{
    [Fact]
    public void Owner_filter_is_in_sql_and_user_is_a_lowercased_parameter()
    {
        var q = SearchQueryBuilder.Build("Alice'; DROP TABLE Chunks;--", new float[1536], 10, 0.3);

        Assert.Contains("c.OwnerId IN (@userId, @sharedId)", q.Sql);
        Assert.DoesNotContain("Alice", q.Sql, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("alice'; drop table chunks;--", q.Parameters.Single(p => p.ParameterName == "@userId").Value);
        Assert.Equal(OwnerIds.Shared, q.Parameters.Single(p => p.ParameterName == "@sharedId").Value);
    }
}

// Runs against a real SQL Server 2025 / LocalDB database (needs the VECTOR type). Set
// AIDOCSEARCH_TEST_CONNECTION to override the connection string. When the server is unavailable the test
// returns early (xUnit v2 has no runtime skip) and reports that on the console.
/// <summary>Real-SQL tests proving user A cannot retrieve user B's chunks while _shared is visible to all.</summary>
public class SearchIsolationTests
{
    private const int Dims = 1536;

    private sealed class FixedEmbedding(float[] vector) : IEmbeddingService
    {
        public bool IsConfigured => true;
        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<float[]>>(texts.Select(_ => vector).ToList());
    }

    private static float[] Vec(float second)
    {
        var v = new float[Dims];
        v[0] = 1;
        v[1] = second;
        return v;
    }

    private static Chunk MakeChunk(string owner, string text) => new()
    {
        OwnerId = owner, ChunkIndex = 0, Content = text, ContentHash = text, TokenCount = 1, Embedding = new SqlVector<float>(Vec(0.01f))
    };

    [Fact]
    public async Task User_never_sees_other_users_chunks_but_sees_shared()
    {
        var cs = Environment.GetEnvironmentVariable("AIDOCSEARCH_TEST_CONNECTION")
            ?? "Server=(localdb)\\mssqllocaldb;Database=AiDocSearchTests;Trusted_Connection=True;MultipleActiveResultSets=true;Connect Timeout=5";
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(cs).Options;

        await using var db = new ApplicationDbContext(options);
        try
        {
            await db.Database.EnsureDeletedAsync();
            await db.Database.MigrateAsync();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"SKIPPED isolation test, SQL Server 2025 not available: {ex.Message}");
            return;
        }

        try
        {
            foreach (var (owner, text) in new[] { ("alice", "alice secret"), ("bob", "bob secret"), (OwnerIds.Shared, "shared handbook") })
            {
                db.Documents.Add(new Document
                {
                    OwnerId = owner, Path = $"{owner}.md", FileName = $"{owner}.md", FileType = "md", ContentHash = owner,
                    Status = DocumentStatus.Indexed, Chunks = [MakeChunk(owner, text)]
                });
            }
            await db.SaveChangesAsync();

            var service = new SearchService(db, new FixedEmbedding(Vec(0.0f)));
            var request = new SearchRequest("anything", Top: 10, MinScore: 0.0);

            var alice = (await service.SearchAsync("alice", request, default)).Results.Select(r => r.Snippet).ToList();
            var bob = (await service.SearchAsync("BOB", request, default)).Results.Select(r => r.Snippet).ToList();
            var nobody = (await service.SearchAsync("carol", request, default)).Results.Select(r => r.Snippet).ToList();

            Assert.Equivalent(new[] { "alice secret", "shared handbook" }, alice);
            Assert.Equivalent(new[] { "bob secret", "shared handbook" }, bob);
            Assert.Equal(["shared handbook"], nobody);

            var aliceDocs = (await service.ListDocumentsAsync("alice", default)).Select(d => d.OwnerId).ToList();
            Assert.DoesNotContain("bob", aliceDocs);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}