using Microsoft.ML.Tokenizers;

namespace AiDocSearch.Ingestion.Chunking;

/// <summary>Counts model tokens so chunk sizes match what the embedding model sees.</summary>
public interface ITokenCounter
{
    /// <summary>Number of tokens in <paramref name="text"/>.</summary>
    int Count(string text);
}

/// <summary>Token counter using the tiktoken (GPT-4o) vocabulary; an approximation for the embedding model but close enough for sizing.</summary>
public sealed class TiktokenTokenCounter : ITokenCounter
{
    private static readonly Tokenizer Tokenizer = TiktokenTokenizer.CreateForModel("gpt-4o");

    /// <inheritdoc />
    public int Count(string text) => Tokenizer.CountTokens(text);
}
