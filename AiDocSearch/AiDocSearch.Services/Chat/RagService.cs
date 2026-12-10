using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using AiDocSearch.Common.Chat;
using AiDocSearch.Common.Options;
using AiDocSearch.Common.Search;
using AiDocSearch.Ingestion.Embeddings;
using AiDocSearch.Ingestion.Telemetry;
using AiDocSearch.Services.Search;
using Azure;
using Azure.AI.OpenAI;
using Azure.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using ChatResponse = AiDocSearch.Common.Chat.ChatResponse;

namespace AiDocSearch.Services.Chat;

/// <summary>Output of retrieval: the question, the qualifying hits and the ready-to-send prompt messages.</summary>
// Retrieval result handed from the (eager) retrieval step to the (streamed) generation step.
public sealed record RagContext(string Question, IReadOnlyList<ChunkHit> Hits, IReadOnlyList<ChatMessage> Messages);

/// <summary>Retrieval-augmented chat. Every method takes the user id from the authenticated caller, never from the request.</summary>
public interface IRagService
{
    /// <summary>Rewrites the question if needed, retrieves owner-filtered chunks and builds the prompt. Run before streaming so config/validation errors surface as normal HTTP errors.</summary>
    Task<RagContext> RetrieveAsync(string userId, ChatRequest request, CancellationToken ct);
    /// <summary>Streams "token" events then one "final" event with the answer, citations and related documents.</summary>
    IAsyncEnumerable<ChatStreamEvent> StreamAnswerAsync(RagContext context, CancellationToken ct);
    /// <summary>Non-streaming variant: runs retrieval and generation and returns the final response.</summary>
    Task<ChatResponse> AnswerAsync(string userId, ChatRequest request, CancellationToken ct);
}

/// <summary>RAG implementation: retrieves via <see cref="ISearchService"/> and generates with an <see cref="IChatClient"/> (null when Azure OpenAI is not configured).</summary>
public sealed partial class RagService(
    ISearchService search,
    IChatClient? chat,
    IOptions<RagOptions> options,
    Microsoft.Extensions.Logging.ILogger<RagService>? logger = null) : IRagService
{
    private readonly RagOptions _options = options.Value;

    /// <summary>Matches [n] citation markers in the answer.</summary>
    [GeneratedRegex(@"\[(\d{1,3})\]")]
    private static partial Regex CitationMarker();

    /// <inheritdoc />
    /// <remarks>Hits below MinScore are dropped here; if none remain the model is never called (see <see cref="StreamAnswerAsync"/>).</remarks>
    public async Task<RagContext> RetrieveAsync(string userId, ChatRequest request, CancellationToken ct)
    {
        if (chat is null) throw new AzureOpenAINotConfiguredException();
        if (string.IsNullOrWhiteSpace(userId)) throw new ArgumentException("A user id is required.", nameof(userId));
        if (string.IsNullOrWhiteSpace(request.Message)) throw new ArgumentException("A message is required.", nameof(request));

        var searchText = await RewriteAsync(request, ct);

        IReadOnlyList<ChunkHit> hits;
        using (IngestionTelemetry.Stage("chat.retrieve"))
            hits = await search.RetrieveAsync(userId, searchText, _options.TopK, _options.MinScore, ct);

        var qualifying = hits.Where(h => h.Item.Score >= _options.MinScore).ToList();
        logger?.LogInformation("RAG retrieval for user {User}: query \"{Query}\", {Candidates} candidates, {Qualifying} above MinScore {Min}; top scores [{Scores}]",
            userId, searchText, hits.Count, qualifying.Count, _options.MinScore, string.Join(", ", hits.Take(5).Select(h => h.Item.Score.ToString("0.000"))));
        var messages = PromptBuilder.BuildMessages(request.Message, request.History, qualifying, _options.MaxHistoryTurns, _options.MaxContextChars);
        return new RagContext(request.Message, qualifying, messages);
    }

    /// <inheritdoc />
    /// <remarks>With no qualifying hits it emits the not-found message without calling the model. Token usage is recorded as metrics.</remarks>
    public async IAsyncEnumerable<ChatStreamEvent> StreamAnswerAsync(RagContext context, [EnumeratorCancellation] CancellationToken ct)
    {
        if (context.Hits.Count == 0)
        {
            yield return new ChatStreamEvent(ChatStreamEvent.Token, PromptBuilder.NotFoundMessage);
            yield return new ChatStreamEvent(ChatStreamEvent.FinalType, Final: new ChatResponse(PromptBuilder.NotFoundMessage, [], []));
            yield break;
        }

        var answer = new StringBuilder();
        long input = 0, output = 0;
        using var stage = IngestionTelemetry.Stage("chat.generate");
        await foreach (var update in chat!.GetStreamingResponseAsync(context.Messages, cancellationToken: ct))
        {
            foreach (var content in update.Contents.OfType<UsageContent>())
            {
                input += content.Details.InputTokenCount ?? 0;
                output += content.Details.OutputTokenCount ?? 0;
            }
            if (!string.IsNullOrEmpty(update.Text))
            {
                answer.Append(update.Text);
                yield return new ChatStreamEvent(ChatStreamEvent.Token, update.Text);
            }
        }

        RecordUsage(input, output);
        yield return new ChatStreamEvent(ChatStreamEvent.FinalType, Final: BuildResponse(answer.ToString(), context.Hits));
    }

    /// <inheritdoc />
    public async Task<ChatResponse> AnswerAsync(string userId, ChatRequest request, CancellationToken ct)
    {
        var context = await RetrieveAsync(userId, request, ct);
        ChatResponse? final = null;
        await foreach (var e in StreamAnswerAsync(context, ct))
            if (e.Final is not null) final = e.Final;
        return final ?? new ChatResponse(PromptBuilder.NotFoundMessage, [], []);
    }

    /// <summary>Builds the final response from the full answer text and retrieved hits.</summary>
    // Keeps only the sources the answer actually cites ([n]); falls back to all retrieved sources.
    public static ChatResponse BuildResponse(string answer, IReadOnlyList<ChunkHit> hits)
    {
        var all = hits.Select((h, i) => new ChatCitation(i + 1, h.Item.DocumentId, h.Item.FileName, h.Item.Path,
            h.Item.HeadingPath, h.Item.PageNumber, h.Item.Snippet, h.Item.Score)).ToList();

        var cited = CitationMarker().Matches(answer).Select(m => int.Parse(m.Groups[1].Value)).ToHashSet();
        var citations = cited.Count > 0 && all.Any(c => cited.Contains(c.Index)) ? all.Where(c => cited.Contains(c.Index)).ToList() : all;
        return new ChatResponse(answer.Trim(), citations,
            SearchResults.RelatedDocuments(hits.Select(h => h.Item)));
    }

    /// <summary>Returns a standalone query for retrieval; on any non-cancellation failure it falls back to the original message so chat still works.</summary>
    // Turns a follow-up like "and for 2024?" into a standalone search query using the chat history.
    private async Task<string> RewriteAsync(ChatRequest request, CancellationToken ct)
    {
        var history = PromptBuilder.TrimHistory(request.History, _options.MaxHistoryTurns).ToList();
        if (!_options.RewriteQuery || history.Count == 0) return request.Message;

        try
        {
            using var _ = IngestionTelemetry.Stage("chat.rewrite");
            var transcript = string.Join("\n", history.Select(t => $"{t.Role}: {t.Content}"));
            Microsoft.Extensions.AI.ChatResponse response = await chat!.GetResponseAsync(
            [
                new ChatMessage(ChatRole.System, "Rewrite the user's last question as a single standalone search query using the conversation for context. Output only the query."),
                new ChatMessage(ChatRole.User, $"Conversation:\n{transcript}\n\nLast question: {request.Message}")
            ], cancellationToken: ct);
            RecordUsage(response.Usage?.InputTokenCount ?? 0, response.Usage?.OutputTokenCount ?? 0);
            var text = response.Text?.Trim();
            return string.IsNullOrWhiteSpace(text) ? request.Message : text;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return request.Message;
        }
    }

    /// <summary>Adds non-zero input/output token counts to the chat token metric.</summary>
    private static void RecordUsage(long input, long output)
    {
        if (input > 0) IngestionTelemetry.ChatTokens.Add(input, new KeyValuePair<string, object?>("direction", "input"));
        if (output > 0) IngestionTelemetry.ChatTokens.Add(output, new KeyValuePair<string, object?>("direction", "output"));
    }
}

/// <summary>DI registration for RAG chat.</summary>
public static class ChatServiceCollectionExtensions
{
    // IChatClient is null when Azure OpenAI is a placeholder, so chat is skipped instead of calling Azure.
    /// <summary>
    /// Registers options and <see cref="IRagService"/>. DI fallback policy: reuse an already-registered IChatClient (e.g. a test fake),
    /// else create the Azure one unless settings are placeholders (then the client is null and chat requests yield "not configured").
    /// A holder wraps the nullable client because DI cannot register a null service.
    /// </summary>
    public static IServiceCollection AddRagServices(this IServiceCollection services)
    {
        services.AddSingleton<ChatClientHolder>(sp =>
        {
            var existing = sp.GetService<IChatClient>();
            if (existing is not null) return new ChatClientHolder(existing);
            var ai = sp.GetRequiredService<IOptions<AzureOpenAIOptions>>().Value;
            return new ChatClientHolder(ai.IsPlaceholder ? null : CreateChatClient(ai));
        });
        services.AddOptions<RagOptions>().BindConfiguration(RagOptions.SectionName);
        services.AddScoped<IRagService>(sp => new RagService(
            sp.GetRequiredService<ISearchService>(),
            sp.GetRequiredService<ChatClientHolder>().Client,
            sp.GetRequiredService<IOptions<RagOptions>>(),
            sp.GetRequiredService<ILogger<RagService>>()));
        return services;
    }

    /// <summary>Builds an Azure OpenAI chat client: API key if supplied, otherwise DefaultAzureCredential (managed identity / az login).</summary>
    public static IChatClient CreateChatClient(AzureOpenAIOptions o)
    {
        var endpoint = new Uri(o.Endpoint);
        var client = string.IsNullOrWhiteSpace(o.ApiKey)
            ? new AzureOpenAIClient(endpoint, new DefaultAzureCredential())
            : new AzureOpenAIClient(endpoint, new AzureKeyCredential(o.ApiKey));
        return client.GetChatClient(o.ChatDeployment).AsIChatClient();
    }
}

/// <summary>Holds the possibly-null chat client (null = Azure OpenAI not configured).</summary>
public sealed record ChatClientHolder(IChatClient? Client);
