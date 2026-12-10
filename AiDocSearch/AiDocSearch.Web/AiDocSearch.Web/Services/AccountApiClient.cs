using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using AiDocSearch.Common.Account;
using Microsoft.AspNetCore.Authentication;

namespace AiDocSearch.Web.Services;

public sealed record ApiResult(bool Succeeded, IReadOnlyList<string> Errors)
{
    public static ApiResult Ok { get; } = new(true, []);
}

// Attaches the access token stored in the Web auth cookie to outgoing API calls.
internal sealed class BearerTokenHandler(IHttpContextAccessor httpContextAccessor) : DelegatingHandler
{
    public const string AccessTokenName = "access_token";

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

    public async Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("account/login", request, JsonOptions, ct);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        return await response.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions, ct);
    }

    public async Task<ApiResult> RegisterAsync(RegisterRequest request, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("account/register", request, JsonOptions, ct);
        return await ToResultAsync(response, ct);
    }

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

    public async Task<ApiResult> UpdateUserInfoAsync(UpdateUserInfoRequest request, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("account/manage/info", request, JsonOptions, ct);
        return await ToResultAsync(response, ct);
    }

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
