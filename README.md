# AiDocSearch

.NET 10 Aspire app: per-user document folders (`.txt .md .pdf .docx .xlsx`) are converted to Markdown, chunked, embedded with Azure OpenAI and stored in SQL Server 2025 (`VECTOR`). The API offers hybrid search and RAG chat (SSE) with citations; a Blazor UI offers `/search` and `/chat`.

Isolation: `OwnerId` = lower-case folder name; `_shared` is visible to all; user id comes from the auth claim; the owner filter is applied in SQL.

## Projects
`AppHost` (Aspire, SQL 2025 container) | `ServiceDefaults` | `Common` (DTOs/options) | `Data` (EF Core, migrations) | `Ingestion` (extractors, chunker, embeddings) | `Services` (search, RAG, evaluation) | `API` | `WorkerService` (folder scan + FileSystemWatcher) | `Web` + `Web.Client` | `Ingestion.Tests`, `Services.Tests`.

## Setup
1. Put documents under `C:\AiDocSearchData\<user>\...` (and `_shared`); change via `Ingestion:RootFolder`.
2. Replace the dummy user secrets (they are `REPLACE_ME_*`; Azure calls are skipped/503 until replaced). Keys: `AzureOpenAI:Endpoint`, `AzureOpenAI:ApiKey` (empty = `az login`), `DocumentIntelligence:Endpoint`, `DocumentIntelligence:ApiKey`:
```powershell
dotnet user-secrets set "AzureOpenAI:Endpoint" "https://<res>.openai.azure.com/" --project AiDocSearch\AiDocSearch.API
dotnet user-secrets set "AzureOpenAI:ApiKey" "<key>" --project AiDocSearch\AiDocSearch.API
dotnet user-secrets set "AzureOpenAI:Endpoint" "https://<res>.openai.azure.com/" --project AiDocSearch\AiDocSearch.WorkerService
dotnet user-secrets set "AzureOpenAI:ApiKey" "<key>" --project AiDocSearch\AiDocSearch.WorkerService
dotnet user-secrets set "DocumentIntelligence:Endpoint" "https://<res>.cognitiveservices.azure.com/" --project AiDocSearch\AiDocSearch.WorkerService
dotnet user-secrets set "DocumentIntelligence:ApiKey" "<key>" --project AiDocSearch\AiDocSearch.WorkerService
```
3. Set deployment names (`AzureOpenAI:EmbeddingDeployment`, `ChatDeployment`) in appsettings if different.

## Commands
```powershell
dotnet build AiDocSearch\AiDocSearch.slnx
dotnet run --project AiDocSearch\AiDocSearch.AppHost
dotnet test AiDocSearch\AiDocSearch.slnx
dotnet ef migrations add <Name> --project AiDocSearch\AiDocSearch.Data --startup-project AiDocSearch\AiDocSearch.API
```
The API applies migrations at startup in Development (or `Database:MigrateOnStartup=true`). LocalDB supports `VECTOR` but not full-text (search is vector-only there); the Aspire container supports full-text.

## Status
Done: phases 0-6 (schema, ingestion, search, extractors + Document Intelligence fallback, RAG chat with SSE, hybrid/RRF, watcher, Entra JWT, eval harness, telemetry). Unverified here: real Azure calls, full-text/hybrid on a full-text SQL, DiskANN, Entra tenant. Remaining: persisted chat sessions, document download endpoint, real reranker.

Details: [AGENTS.md](AGENTS.md), [docs/architecture.md](docs/architecture.md).

## Testing chat with local files

Select a document owner on `/chat` or `/search`; the UI deliberately has no implicit owner. `bob/profile.txt` is private to `bob`, while files under `_shared` are visible to every owner. Chat lists the visible files and their ingestion status. Changing owner clears the conversation so history from another owner is not reused.

For the sample files, select `bob` and ask `tell me about bob?` (source: `bob/profile.txt`). Ask `what is greetella?` with any owner selected (source: `_shared/Greetella implementation.md`). Citations show the file name and path; file downloads are not implemented yet.

Aspire passes the same `DefaultConnection` database to both API and Worker. Standalone launches must also configure the same connection string in both processes. LocalDB data is separate from the Aspire SQL container; after switching to Aspire, let the worker scan and index the files there. Restart the app after code/configuration changes; the default RAG similarity threshold is `0.15`.
