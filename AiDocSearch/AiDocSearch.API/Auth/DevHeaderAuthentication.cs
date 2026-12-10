using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace AiDocSearch.API.Auth;

// DEVELOPMENT ONLY. Authenticates the caller from the X-User-Id header so the app can be exercised without an
// identity provider. Production must use Entra ID JWT bearer authentication; this scheme is registered only
// when the environment is Development (see Program.cs).
public static partial class DevHeaderDefaults
{
    public const string Scheme = "DevHeader";
    public const string HeaderName = "X-User-Id";
    public const string PolicyName = "ApiUser";

    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,63}$")]
    internal static partial Regex ValidUserId();
}

public sealed class DevHeaderAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(DevHeaderDefaults.HeaderName, out var header) || string.IsNullOrWhiteSpace(header))
            return Task.FromResult(AuthenticateResult.NoResult());

        var userId = header.ToString().Trim().ToLowerInvariant();
        if (!DevHeaderDefaults.ValidUserId().IsMatch(userId) || userId == "_shared")
            return Task.FromResult(AuthenticateResult.Fail("Invalid X-User-Id."));

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId), new Claim(ClaimTypes.Name, userId)], Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}

public static class UserContext
{
    // The only source of the user id: the authenticated principal, never the request body or query string.
    public static string? GetUserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)?.ToLowerInvariant();
}