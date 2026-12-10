using AiDocSearch.API.Auth;
using AiDocSearch.Common.Options;
using AiDocSearch.Common.Search;
using AiDocSearch.Ingestion.Embeddings;
using AiDocSearch.Services.Search;
using Microsoft.Extensions.Options;

namespace AiDocSearch.API.Endpoints;

public static class SearchEndpoints
{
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