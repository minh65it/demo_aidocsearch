using System.Text;
using System.Text.RegularExpressions;
using AiDocSearch.Common.Options;
using Microsoft.Extensions.Options;

namespace AiDocSearch.Ingestion.Chunking;

/// <summary>Splits Markdown into heading-aware chunks sized by tokens.</summary>
// Structure first (headings, tables, code fences, paragraphs), then size:
// blocks are packed greedily into chunks of ~Min..Max tokens with block-level overlap.
public sealed partial class MarkdownChunker : IChunker
{
    private readonly ITokenCounter _tokens;
    private readonly IngestionOptions _options;

    /// <summary>Creates the chunker with a token counter and the chunk size/overlap settings.</summary>
    public MarkdownChunker(ITokenCounter tokens, IOptions<IngestionOptions> options)
    {
        _tokens = tokens;
        _options = options.Value;
    }

    /// <summary>An indivisible unit of text (paragraph, table, code fence or sentence) with the heading trail it sits under.</summary>
    /// <param name="IsSectionStart">True for the first block after a heading; lets a chunk break at section boundaries.</param>
    private sealed record Block(string Text, string HeadingPath, int Tokens, bool IsSectionStart);

    /// <summary>
    /// Packs blocks into chunks. A section start closes the current chunk once it holds at least ChunkMinTokens (no overlap,
    /// since the topic changes); otherwise a chunk closes when the next block would exceed ChunkMaxTokens, and trailing whole blocks
    /// within the overlap budget are carried into the next chunk so context is not lost at the cut.
    /// </summary>
    public IReadOnlyList<TextChunk> Chunk(string markdown)
    {
        var blocks = ParseBlocks(markdown);
        var min = _options.ChunkMinTokens;
        var max = _options.ChunkMaxTokens;
        var overlapBudget = Math.Max(0, max * _options.ChunkOverlapPercent / 100);

        var chunks = new List<TextChunk>();
        var current = new List<Block>();
        var currentTokens = 0;
        // Number of leading blocks in `current` that are only overlap carried over from the previous chunk.
        var carried = 0;

        void Flush(bool carryOverlap)
        {
            if (current.Count == carried) { current.Clear(); currentTokens = 0; carried = 0; return; }
            chunks.Add(BuildChunk(chunks.Count, current));
            var carry = new List<Block>();
            var carryTokens = 0;
            for (var i = current.Count - 1; carryOverlap && i >= 0 && overlapBudget > 0; i--)
            {
                if (carryTokens + current[i].Tokens > overlapBudget) break;
                carry.Insert(0, current[i]);
                carryTokens += current[i].Tokens;
            }
            current = carry;
            currentTokens = carryTokens;
            carried = carry.Count;
        }

        foreach (var block in blocks)
        {
            if (block.IsSectionStart && currentTokens >= min)
                Flush(carryOverlap: false);
            else if (current.Count > carried && currentTokens + block.Tokens > max)
                Flush(carryOverlap: true);

            current.Add(block);
            currentTokens += block.Tokens;
        }

        if (current.Count > carried) chunks.Add(BuildChunk(chunks.Count, current));
        return chunks;
    }

    /// <summary>
    /// Builds a chunk from blocks. The heading path of the first block is prepended to the content so the embedded text carries
    /// its context; ContentHash covers that full text, so a heading change also invalidates reuse of the embedding.
    /// </summary>
    private TextChunk BuildChunk(int index, List<Block> blocks)
    {
        var heading = blocks[0].HeadingPath;
        var body = string.Join("\n\n", blocks.Select(b => b.Text));
        var content = heading.Length > 0 ? $"{heading}\n\n{body}" : body;
        return new TextChunk(index, content, heading.Length > 0 ? heading : null, _tokens.Count(content), Hashing.Sha256Hex(content));
    }

    /// <summary>
    /// Scans lines into blocks while tracking the heading stack (a heading drops same-or-deeper levels, so the path is "H1 &gt; H2 ...").
    /// Fenced code and pipe tables are single blocks; blank lines end paragraphs.
    /// </summary>
    private List<Block> ParseBlocks(string markdown)
    {
        var blocks = new List<Block>();
        var headings = new List<(int Level, string Title)>();
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var buffer = new StringBuilder();
        var kind = BlockKind.None;
        var newSection = true;

        string Path() => string.Join(" > ", headings.Select(h => h.Title));

        void Emit()
        {
            var text = buffer.ToString().TrimEnd();
            buffer.Clear();
            var wasKind = kind;
            kind = BlockKind.None;
            if (text.Length == 0) return;

            var path = Path();
            var tokens = _tokens.Count(text);
            // Tables and code fences stay whole; only oversized prose is split into sentences.
            if (tokens > _options.ChunkMaxTokens && wasKind == BlockKind.Paragraph)
            {
                foreach (var sentence in SplitSentences(text))
                {
                    blocks.Add(new Block(sentence, path, _tokens.Count(sentence), newSection));
                    newSection = false;
                }
            }
            else
            {
                blocks.Add(new Block(text, path, tokens, newSection));
                newSection = false;
            }
        }

        foreach (var line in lines)
        {
            if (kind == BlockKind.Code)
            {
                buffer.AppendLine(line);
                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal)) Emit();
                continue;
            }

            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                Emit();
                kind = BlockKind.Code;
                buffer.AppendLine(line);
                continue;
            }

            var heading = HeadingRegex().Match(line);
            if (heading.Success)
            {
                Emit();
                var level = heading.Groups[1].Length;
                headings.RemoveAll(h => h.Level >= level);
                headings.Add((level, heading.Groups[2].Value.Trim()));
                newSection = true;
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                if (kind != BlockKind.None) Emit();
                continue;
            }

            var isTableLine = line.TrimStart().StartsWith('|');
            if (kind == BlockKind.Table && !isTableLine) Emit();
            else if (kind == BlockKind.Paragraph && isTableLine) Emit();
            if (kind == BlockKind.None) kind = isTableLine ? BlockKind.Table : BlockKind.Paragraph;
            buffer.AppendLine(line);
        }
        Emit();
        return blocks;
    }

    /// <summary>Splits oversized prose at sentence ends, falling back to word boundaries for sentences still above the max token size.</summary>
    private IEnumerable<string> SplitSentences(string text)
    {
        foreach (var piece in SentenceRegex().Split(text).Where(s => s.Length > 0))
        {
            if (_tokens.Count(piece) <= _options.ChunkMaxTokens) { yield return piece.Trim(); continue; }
            // Very long run without punctuation: split on words.
            var sb = new StringBuilder();
            foreach (var word in piece.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (sb.Length > 0 && _tokens.Count(sb + " " + word) > _options.ChunkMaxTokens)
                {
                    yield return sb.ToString();
                    sb.Clear();
                }
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(word);
            }
            if (sb.Length > 0) yield return sb.ToString();
        }
    }

    /// <summary>Kind of block currently being accumulated.</summary>
    private enum BlockKind { None, Paragraph, Table, Code }

    /// <summary>Matches ATX headings (# to ######); group 1 is the hashes, group 2 the title without trailing hashes.</summary>
    [GeneratedRegex(@"^(#{1,6})\s+(.*?)\s*#*\s*$")]
    private static partial Regex HeadingRegex();

    /// <summary>Splits after sentence-ending punctuation followed by whitespace.</summary>
    [GeneratedRegex(@"(?<=[.!?])\s+")]
    private static partial Regex SentenceRegex();
}