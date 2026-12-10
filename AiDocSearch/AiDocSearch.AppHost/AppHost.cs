// Aspire orchestration: SQL Server 2025 container (persistent, with data volume; needed for the native VECTOR type),
// exposed as the "DefaultConnection" connection string, plus the API, Web UI and ingestion worker.
var builder = DistributedApplication.CreateBuilder(args);

var sql = builder.AddSqlServer("sql")
    .WithImageTag("2025-latest")
    .WithDataVolume()
    .WithLifetime(ContainerLifetime.Persistent);
var db = sql.AddDatabase("DefaultConnection", "AiDocSearch");

var api = builder.AddDotnetProject("AiDocSearchAPI", "../AiDocSearch.API/AiDocSearch.API.csproj")
    .WithReference(db)
    .WaitFor(db)
    .WithHttpHealthCheck("/health");

// The Web UI only needs the API (it has no database access) and is the only externally exposed endpoint.
builder.AddDotnetProject("AiDocSearchWeb", "../AiDocSearch.Web/AiDocSearch.Web/AiDocSearch.Web.csproj")
    .WithReference(api)
    .WaitFor(api)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health");

// The worker starts after the API (which applies migrations in Development) so the schema exists before ingestion.
builder.AddDotnetProject("AiDocSearchWorker", "../AiDocSearch.WorkerService/AiDocSearch.WorkerService.csproj")
    .WithReference(db)
    .WithReference(api)
    .WaitFor(api);

builder.Build().Run();

