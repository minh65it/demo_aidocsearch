using AiDocSearch.Common.Search;

namespace AiDocSearch.Common.Chat;

/// <summary>One prior message in the conversation; Role is "user" or "assistant".</summary>
public record ChatTurn(string Role, string Content);

/// <summary>Chat request: the new message plus optional prior turns.</summary>
// History is supplied by the client (no server-side chat storage). The user id is never part of the request.
public record ChatRequest(string Message, IReadOnlyList<ChatTurn>? History = null);

/// <summary>A source chunk backing the answer; Index is the 1-based [n] marker used in the answer text.</summary>
public record ChatCitation(
    int Index,
    long DocumentId,
    string FileName,
    string Path,
    string? HeadingPath,
    int? PageNumber,
    string Snippet,
    double Score);

/// <summary>Complete chat result: answer text, its citations and the related documents of the retrieved chunks.</summary>
public record ChatResponse(
    string Answer,
    IReadOnlyList<ChatCitation> Citations,
    IReadOnlyList<RelatedDocument> Documents);

/// <summary>Payload of one SSE event; Type doubles as the SSE event name.</summary>
// SSE event types: "token" (Text) followed by one "final" (Final) or an "error" (Text).
public record ChatStreamEvent(string Type, string? Text = null, ChatResponse? Final = null)
{
    /// <summary>Incremental answer text in <c>Text</c>.</summary>
    public const string Token = "token";
    /// <summary>Terminal event carrying the full <c>Final</c> response (answer, citations, documents).</summary>
    public const string FinalType = "final";
    /// <summary>Terminal event carrying an error message in <c>Text</c>.</summary>
    public const string Error = "error";
}