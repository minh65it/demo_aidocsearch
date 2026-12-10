namespace AiDocSearch.Ingestion.Chunking;

public sealed record TextChunk(int Index, string Content, string? HeadingPath, int TokenCount, string ContentHash, int? PageNumber = null);

public interface IChunker
{
    IReadOnlyList<TextChunk> Chunk(string markdown);
}
