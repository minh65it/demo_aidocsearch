using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AiDocSearch.Data;

/// <summary>DI registration for the data layer.</summary>
public static class DataServiceCollectionExtensions
{
    /// <summary>Connection string name (provided by Aspire in the AppHost).</summary>
    public const string ConnectionStringName = "DefaultConnection";

    /// <summary>Registers <see cref="ApplicationDbContext"/> on SQL Server; migrations are kept in this assembly. Throws if the connection string is missing.</summary>
    public static IServiceCollection AddDataServices(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName)
            ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' not found.");

        services.AddDbContext<ApplicationDbContext>(options =>
            options.UseSqlServer(connectionString, sql => sql.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.GetName().Name)));

        return services;
    }
}
