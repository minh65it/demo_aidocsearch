using AiDocSearch.Common.Search;

namespace AiDocSearch.Common.Chat;

public record ChatTurn(string Role, string Content);

// History is supplied by the client (no server-side chat storage). The user id is never part of the request.
public record ChatRequest(string Message, IReadOnlyList<ChatTurn>? History = null);

public record ChatCitation(
    int Index,
    long DocumentId,
    string FileName,
    string Path,
    string? HeadingPath,
    int? PageNumber,
    string Snippet,
    double Score);

public record ChatResponse(
    string Answer,
    IReadOnlyList<ChatCitation> Citations,
    IReadOnlyList<RelatedDocument> Documents);

// SSE event types: "token" (Text) followed by one "final" (Final) or an "error" (Text).
public record ChatStreamEvent(string Type, string? Text = null, ChatResponse? Final = null)
{
    public const string Token = "token";
    public const string FinalType = "final";
    public const string Error = "error";
}