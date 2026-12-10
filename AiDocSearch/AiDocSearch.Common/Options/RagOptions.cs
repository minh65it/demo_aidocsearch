namespace AiDocSearch.Common.Options;

/// <summary>Chat/RAG settings ("Rag" section).</summary>
public class RagOptions
{
    /// <summary>Configuration section name.</summary>
    public const string SectionName = "Rag";

    /// <summary>Maximum chunks retrieved as context for an answer.</summary>
    public int TopK { get; set; } = 8;
    // Chunks scoring below this cosine similarity are dropped; if none remain the model is not called.
    public double MinScore { get; set; } = 0.15;
    /// <summary>Number of most recent history turns kept in the prompt.</summary>
    public int MaxHistoryTurns { get; set; } = 6;
    /// <summary>Rewrite follow-up questions into standalone search queries using the history.</summary>
    public bool RewriteQuery { get; set; } = true;
    /// <summary>Budget for the combined chunk text placed in the prompt.</summary>
    public int MaxContextChars { get; set; } = 12000;
}