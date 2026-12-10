using AiDocSearch.API.Auth;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace AiDocSearch.API.OpenApi;

// Adds the X-User-Id header as an API-key security scheme so Swagger UI shows an "Authorize" button (dev only).
internal sealed class DevUserIdSecurityTransformer : IOpenApiDocumentTransformer
{
    /// <summary>Registers the X-User-Id API-key scheme in the document and applies it as a global security requirement.</summary>
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[DevHeaderDefaults.Scheme] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.ApiKey,
            Name = DevHeaderDefaults.HeaderName,
            In = ParameterLocation.Header,
            Description = "Development only: user id (folder name), e.g. alice"
        };
        document.Security ??= [];
        document.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(DevHeaderDefaults.Scheme, document)] = []
        });
        return Task.CompletedTask;
    }
}