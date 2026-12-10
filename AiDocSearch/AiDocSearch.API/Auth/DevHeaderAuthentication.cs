using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace AiDocSearch.API.Auth;

// DEVELOPMENT ONLY. Authenticates the caller from the X-User-Id header so the app can be exercised without an
// identity provider. Production must use Entra ID JWT bearer authentication; this scheme is registered only
// when the environment is Development (see Program.cs).
/// <summary>Constants for the dev header scheme, plus the shared "ApiUser" authorization policy name used by all API endpoints.</summary>
public static partial class DevHeaderDefaults
{
    /// <summary>Authentication scheme name.</summary>
    public const string Scheme = "DevHeader";
    /// <summary>Request header carrying the user id.</summary>
    public const string HeaderName = "X-User-Id";
    /// <summary>Authorization policy requiring an authenticated user on any accepted scheme (dev header, Identity bearer or Entra JWT).</summary>
    public const string PolicyName = "ApiUser";

    /// <summary>Allowed user id shape: lower-case folder-name-like token (1-64 chars, starts alphanumeric).</summary>
    [GeneratedRegex("^[a-z0-9][a-z0-9._-]{0,63}$")]
    internal static partial Regex ValidUserId();
}

/// <summary>Development-only handler that turns a valid X-User-Id header into an authenticated principal.</summary>
public sealed class DevHeaderAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>
    /// No header means NoResult (lets other schemes try). The id is trimmed and lower-cased to match OwnerId, and
    /// "_shared" is rejected so nobody can impersonate the shared owner.
    /// </summary>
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

/// <summary>Helpers for reading the caller identity from the authenticated principal.</summary>
public static class UserContext
{
    // The only source of the user id: the authenticated principal, never the request body or query string.
    /// <summary>Returns the lower-cased NameIdentifier claim (the OwnerId), or null when unauthenticated.</summary>
    public static string? GetUserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)?.ToLowerInvariant();
}