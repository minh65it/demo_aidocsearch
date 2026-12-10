using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AiDocSearch.Common.Account;
using Microsoft.AspNetCore.Authentication;

namespace AiDocSearch.Web.Services;

/// <summary>Outcome of an account call: success flag plus user-displayable error messages.</summary>
public sealed record ApiResult(bool Succeeded, IReadOnlyList<string> Errors)
{
    /// <summary>Shared success instance.</summary>
    public static ApiResult Ok { get; } = new(true, []);
}

/// <summary>Outgoing-request handler that adds the Bearer token from the Web auth cookie, unless the request already has an Authorization header.</summary>
// Attaches the access token stored in the Web auth cookie to outgoing API calls.
internal sealed class BearerTokenHandler(IHttpContextAccessor httpContextAccessor) : DelegatingHandler
{
    /// <summary>Name under which the access token is stored in the authentication properties.</summary>
    public const string AccessTokenName = "access_token";

    /// <summary>Reads the token from the current HttpContext (if any) and forwards the request.</summary>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Headers.Authorization is null && httpContextAccessor.HttpContext is { } context)
        {
            var token = await context.GetTokenAsync(AccessTokenName);
            if (!string.IsNullOrEmpty(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }
        }

        return await base.SendAsync(request, cancellationToken);
    }
}

// Typed client for the API's account endpoints; Web never touches the database directly.
public sealed class AccountApiClient(HttpClient http)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>Logs in via /account/login; returns null for any failure (the API does not reveal why).</summary>
    public async Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("account/login", request, JsonOptions, ct);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        return await response.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions, ct);
    }

    /// <summary>Registers a user via /account/register.</summary>
    public async Task<ApiResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("account/register", request, JsonOptions, ct);
        return await ToResultAsync(response, ct);
    }

    /// <summary>Gets the current user's info; an explicit <paramref name="accessToken"/> is used right after login, before the cookie exists. Returns null on failure.</summary>
    public async Task<UserInfoResponse?> GetUserInfoAsync(string? accessToken = null, CancellationToken ct = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, "account/manage/info");
        if (accessToken is not null)
        {
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        using var response = await http.SendAsync(message, ct);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        return await response.Content.ReadFromJsonAsync<UserInfoResponse>(JsonOptions, ct);
    }

    /// <summary>Updates email and/or password via /account/manage/info.</summary>
    public async Task<ApiResult> UpdateUserInfoAsync(UpdateUserInfoRequest request, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("account/manage/info", request, JsonOptions, ct);
        return await ToResultAsync(response, ct);
    }

    /// <summary>Maps a response to <see cref="ApiResult"/>; for 400s it flattens the ASP.NET validation problem "errors" object into messages, otherwise a generic status message.</summary>
    private static async Task<ApiResult> ToResultAsync(HttpResponseMessage response, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return ApiResult.Ok;
        }

        var errors = new List<string>();
        if (response.StatusCode == HttpStatusCode.BadRequest)
        {
            try
            {
                using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
                if (doc.RootElement.TryGetProperty("errors", out var errorsElement) && errorsElement.ValueKind == JsonValueKind.Object)
                {
                    foreach (var property in errorsElement.EnumerateObject())
                    {
                        errors.AddRange(property.Value.EnumerateArray().Select(e => e.GetString() ?? ""));
                    }
                }
            }
            catch (JsonException)
            {
            }
        }

        if (errors.Count == 0)
        {
            errors.Add($"Request failed ({(int)response.StatusCode}).");
        }

        return new ApiResult(false, errors);
    }
}
