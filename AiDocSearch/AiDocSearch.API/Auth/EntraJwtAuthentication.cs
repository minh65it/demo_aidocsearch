using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace AiDocSearch.API.Auth;

// Entra ID JWT bearer authentication for non-Development environments.
// Config: Authentication:Entra:Authority (e.g. https://login.microsoftonline.com/<tenant>/v2.0) and Authentication:Entra:Audience.
public static class EntraJwtDefaults
{
    /// <summary>Authentication scheme name.</summary>
    public const string Scheme = "EntraJwt";

    /// <summary>
    /// Registers the Entra JWT bearer scheme; throws at startup if Authority/Audience are missing. After token validation the
    /// oid (or preferred_username) claim is copied into a lower-cased NameIdentifier claim, which becomes the OwnerId;
    /// tokens without either claim are rejected. MapInboundClaims is off so raw claim names are used.
    /// </summary>
    public static IServiceCollection AddEntraJwt(this IServiceCollection services, IConfiguration config)
    {
        var authority = config["Authentication:Entra:Authority"];
        var audience = config["Authentication:Entra:Audience"];
        if (string.IsNullOrWhiteSpace(authority) || string.IsNullOrWhiteSpace(audience))
            throw new InvalidOperationException("Set Authentication:Entra:Authority and Authentication:Entra:Audience to enable Entra ID JWT authentication.");

        services.AddAuthentication().AddJwtBearer(Scheme, o =>
        {
            o.Authority = authority;
            o.Audience = audience;
            o.MapInboundClaims = false;
            o.Events = new JwtBearerEvents
            {
                OnTokenValidated = ctx =>
                {
                    var id = ctx.Principal?.FindFirstValue("oid") ?? ctx.Principal?.FindFirstValue("preferred_username");
                    if (string.IsNullOrWhiteSpace(id)) { ctx.Fail("Token has no oid or preferred_username claim."); return Task.CompletedTask; }
                    // UserContext.GetUserId reads NameIdentifier; always lower-cased, never taken from the request.
                    ((ClaimsIdentity)ctx.Principal!.Identity!).AddClaim(new Claim(ClaimTypes.NameIdentifier, id.Trim().ToLowerInvariant()));
                    return Task.CompletedTask;
                }
            };
        });
        return services;
    }
}