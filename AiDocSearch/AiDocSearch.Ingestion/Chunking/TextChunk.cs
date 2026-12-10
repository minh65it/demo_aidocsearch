namespace AiDocSearch.Ingestion.Chunking;

/// <summary>A chunk ready to embed. ContentHash is SHA-256 of Content and enables embedding reuse; PageNumber is set only by paged sources.</summary>
public sealed record TextChunk(int Index, string Content, string? HeadingPath, int TokenCount, string ContentHash, int? PageNumber = null);

/// <summary>Splits Markdown text into chunks.</summary>
public interface IChunker
{
    /// <summary>Returns chunks in document order with sequential indexes.</summary>
    IReadOnlyList<TextChunk> Chunk(string markdown);
}
