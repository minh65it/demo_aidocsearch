using AiDocSearch.Web.Client.Pages;
using AiDocSearch.Web.Components;
using AiDocSearch.Web.Components.Account;
using AiDocSearch.Web.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace AiDocSearch.Web
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            builder.AddServiceDefaults();

            // Add services to the container.
            builder.Services.AddRazorComponents()
                .AddInteractiveServerComponents()
                .AddInteractiveWebAssemblyComponents()
                .AddAuthenticationStateSerialization();

            builder.Services.AddCascadingAuthenticationState();
            builder.Services.AddScoped<IdentityRedirectManager>();

            builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie(options =>
                {
                    options.LoginPath = "/Account/Login";
                    options.AccessDeniedPath = "/Account/AccessDenied";
                    options.SlidingExpiration = false;
                });

            builder.Services.AddHttpContextAccessor();
            builder.Services.AddTransient<BearerTokenHandler>();
            builder.Services.AddHttpClient<SearchApiClient>(client =>
                client.BaseAddress = new Uri("https+http://aidocsearchapi"));
            builder.Services.AddHttpClient<ChatApiClient>(client =>
                client.BaseAddress = new Uri("https+http://aidocsearchapi"));
            builder.Services.AddHttpClient<AccountApiClient>(client =>
                    client.BaseAddress = new Uri("https+http://aidocsearchapi"))
                .AddHttpMessageHandler<BearerTokenHandler>();

            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.UseWebAssemblyDebugging();
            }
            else
            {
                app.UseExceptionHandler("/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
            app.UseHttpsRedirection();

            app.UseAntiforgery();

            app.MapStaticAssets();
            app.MapRazorComponents<App>()
                .AddInteractiveServerRenderMode()
                .AddInteractiveWebAssemblyRenderMode()
                .AddAdditionalAssemblies(typeof(Client._Imports).Assembly);

            app.MapPost("/Account/Logout", async (HttpContext context, [FromForm] string? returnUrl) =>
            {
                await context.SignOutAsync();
                return TypedResults.LocalRedirect($"~/{returnUrl}");
            });

            app.MapDefaultEndpoints();

            app.Run();
        }
    }
}
