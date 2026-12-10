using AiDocSearch.API.Auth;
using AiDocSearch.API.Endpoints;
using AiDocSearch.API.Identity;
using AiDocSearch.API.OpenApi;
using AiDocSearch.Common.Options;
using AiDocSearch.Data;
using AiDocSearch.Data.Entities;
using AiDocSearch.Ingestion.Embeddings;
using AiDocSearch.Services.Chat;
using AiDocSearch.Services.Search;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AiDocSearch.API
{
    /// <summary>API host: wires data, AI/search/RAG services, authentication, Identity endpoints and the search/chat endpoints.</summary>
    public class Program
    {
        /// <summary>
        /// Builds and runs the API. In Development it applies EF migrations at startup and exposes OpenAPI/Swagger;
        /// authentication is the dev X-User-Id header or Identity bearer tokens. Elsewhere it uses Entra ID JWT (or Identity bearer).
        /// All search/chat endpoints require the "ApiUser" policy so the user id always comes from the auth claim.
        /// </summary>
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.AddServiceDefaults();

            builder.Services.AddDataServices(builder.Configuration);

            builder.Services.AddOptions<AzureOpenAIOptions>().BindConfiguration(AzureOpenAIOptions.SectionName);
            builder.Services.AddOptions<IngestionOptions>().BindConfiguration(IngestionOptions.SectionName);
            builder.Services.AddEmbeddingService();
            builder.Services.AddSearchServices();
            builder.Services.AddRagServices();

            // Development: X-User-Id header or Identity bearer. Other environments: Entra ID JWT (or Identity bearer).
            var apiSchemes = builder.Environment.IsDevelopment()
                ? new[] { DevHeaderDefaults.Scheme, IdentityConstants.BearerScheme }
                : [IdentityConstants.BearerScheme, EntraJwtDefaults.Scheme];
            builder.Services.AddAuthorization(o => o.AddPolicy(DevHeaderDefaults.PolicyName, p =>
                p.AddAuthenticationSchemes(apiSchemes).RequireAuthenticatedUser()));
            builder.Services.AddIdentityApiEndpoints<ApplicationUser>(options =>
                {
                    options.SignIn.RequireConfirmedAccount = false;
                })
                .AddEntityFrameworkStores<ApplicationDbContext>();
            builder.Services.AddSingleton<IEmailSender<ApplicationUser>, NoOpEmailSender>();
            if (builder.Environment.IsDevelopment())
            {
                builder.Services.AddAuthentication()
                    .AddScheme<AuthenticationSchemeOptions, DevHeaderAuthenticationHandler>(DevHeaderDefaults.Scheme, null);
            }

            if (!builder.Environment.IsDevelopment()) builder.Services.AddEntraJwt(builder.Configuration);

            builder.Services.AddControllers();
            // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
            builder.Services.AddOpenApi(o =>
            {
                if (builder.Environment.IsDevelopment()) o.AddDocumentTransformer<DevUserIdSecurityTransformer>();
            });

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                using (var scope = app.Services.CreateScope())
                {
                    scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.Migrate();
                }

                app.MapOpenApi();
                app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "AiDocSearch API v1"));
            }

            app.MapDefaultEndpoints();

            app.UseHttpsRedirection();

            app.UseAuthentication();
            app.UseAuthorization();

            app.MapGroup("/account").MapIdentityApi<ApplicationUser>();

            app.MapControllers();
            app.MapSearchEndpoints();
            app.MapChatEndpoints();

            app.Run();
        }
    }
}
