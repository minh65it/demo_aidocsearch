using Microsoft.ML.Tokenizers;

namespace AiDocSearch.Ingestion.Chunking;

public interface ITokenCounter
{
    int Count(string text);
}

public sealed class TiktokenTokenCounter : ITokenCounter
{
    private static readonly Tokenizer Tokenizer = TiktokenTokenizer.CreateForModel("gpt-4o");

    public int Count(string text) => Tokenizer.CountTokens(text);
}
