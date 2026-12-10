using AiDocSearch.Ingestion.Chunking;

namespace AiDocSearch.Ingestion.Pipeline;

public static class ChangeDetection
{
    public static bool IsUnchanged(string? existingHash, bool existingIsDeleted, string newHash)
        => existingHash is not null && !existingIsDeleted && string.Equals(existingHash, newHash, StringComparison.OrdinalIgnoreCase);

    // For each new chunk returns the index of an existing chunk with identical content hash (so its embedding can be
    // reused), or null when the chunk must be embedded. Each existing chunk is reused at most once.
    public static int?[] MatchReusableChunks(IReadOnlyList<string> existingHashes, IReadOnlyList<TextChunk> newChunks)
    {
        var pool = new Dictionary<string, Queue<int>>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < existingHashes.Count; i++)
        {
            if (!pool.TryGetValue(existingHashes[i], out var q)) pool[existingHashes[i]] = q = new Queue<int>();
            q.Enqueue(i);
        }

        var result = new int?[newChunks.Count];
        for (var i = 0; i < newChunks.Count; i++)
            if (pool.TryGetValue(newChunks[i].ContentHash, out var q) && q.Count > 0)
                result[i] = q.Dequeue();
        return result;
    }
}