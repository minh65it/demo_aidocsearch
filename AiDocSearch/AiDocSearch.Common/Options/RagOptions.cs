namespace AiDocSearch.Common.Options;

public class RagOptions
{
    public const string SectionName = "Rag";

    public int TopK { get; set; } = 8;
    // Chunks scoring below this cosine similarity are dropped; if none remain the model is not called.
    public double MinScore { get; set; } = 0.3;
    public int MaxHistoryTurns { get; set; } = 6;
    public bool RewriteQuery { get; set; } = true;
    public int MaxContextChars { get; set; } = 12000;
}