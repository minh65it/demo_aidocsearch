using AiDocSearch.API.Auth;
using AiDocSearch.Common.Options;
using AiDocSearch.Common.Search;
using AiDocSearch.Ingestion.Embeddings;
using AiDocSearch.Services.Search;
using Microsoft.Extensions.Options;

namespace AiDocSearch.API.Endpoints;

/// <summary>Minimal-API search endpoints; every route requires authentication and scopes results to the caller.</summary>
public static class SearchEndpoints
{
    /// <summary>
    /// Maps POST /api/search (hybrid search) and GET /api/documents (caller's visible documents). The owner is taken from the
    /// auth claim, never the request, and the SQL owner filter is applied in the service. Returns 503 when Azure OpenAI is not configured.
    /// </summary>
    public static IEndpointRouteBuilder MapSearchEndpoints(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api").RequireAuthorization(DevHeaderDefaults.PolicyName);

        api.MapPost("/search", async (SearchRequest request, HttpContext http, ISearchService search, CancellationToken ct) =>
        {
            var userId = http.User.GetUserId();
            if (userId is null) return Results.Unauthorized();
            if (string.IsNullOrWhiteSpace(request.Query)) return Results.BadRequest("Query is required.");

            try
            {
                return Results.Ok(await search.SearchAsync(userId, request, ct));
            }
            catch (AzureOpenAINotConfiguredException ex)
            {
                return Results.Problem(ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        });

        api.MapGet("/documents", async (HttpContext http, ISearchService search, CancellationToken ct) =>
        {
            var userId = http.User.GetUserId();
            return userId is null ? Results.Unauthorized() : Results.Ok(await search.ListDocumentsAsync(userId, ct));
        });

        return app;
    }
}