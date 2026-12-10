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

builder.AddDotnetProject("AiDocSearchWeb", "../AiDocSearch.Web/AiDocSearch.Web/AiDocSearch.Web.csproj")
    .WithReference(api)
    .WaitFor(api)
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health");

builder.AddDotnetProject("AiDocSearchWorker", "../AiDocSearch.WorkerService/AiDocSearch.WorkerService.csproj")
    .WithReference(api)
    .WaitFor(api);

builder.Build().Run();

