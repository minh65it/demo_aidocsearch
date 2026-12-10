# AGENTS.md

Single source of truth for AI coding agents (Codex, GitHub Copilot, Claude Code, others) working in this repository. Detailed design: [`docs/architecture.md`](docs/architecture.md) (design doc; read it before architectural changes). If it conflicts with this file or the code, raise it and update the docs.

## Purpose

AiDocSearch ingests `.txt`, `.md`, `.pdf`, `.docx`, `.xlsx` files from a root folder with **one subfolder per user** (+ optional `_shared`), converts them to Markdown, chunks them, creates Azure OpenAI embeddings, and stores them in SQL Server 2025 (native `VECTOR` type). The Web API performs hybrid/vector search and RAG chat, returning answers **with citations**.

**Per-user isolation (non-negotiable):**
- `OwnerId` = lower-case name of the user's folder. `_shared` is visible to all users.
- The user id always comes from the authenticated claim, never from request bodies/query strings.
- The owner filter (`OwnerId = @user OR OwnerId = '_shared'`) is applied **in SQL**, inside the vector and full-text queries, never after retrieval.

## Solution layout

Solution: `AiDocSearch\AiDocSearch.slnx` (.NET 10, Aspire). All projects below exist on disk.

| Project | Responsibility |
|---|---|
| `AiDocSearch.AppHost` | Aspire orchestration (SQL Server container, API, Web, Worker). Connection string name `DefaultConnection`. |
| `AiDocSearch.ServiceDefaults` | OpenTelemetry, health checks (`/health`), service discovery, HTTP resilience. |
| `AiDocSearch.Common` | DTOs, contracts, options classes only. No implementations or heavy dependencies. |
| `AiDocSearch.Data` | EF Core `ApplicationDbContext`, entities/models, migrations, `AddDataServices` DI extension, connection/DB settings, design-time factory. |
| `AiDocSearch.Services` | Query side: search, RAG orchestration, hybrid retrieval (vector + full-text, RRF), optional reranker, RAG (RagService, PromptBuilder), RecallEvaluator. |
| `AiDocSearch.Ingestion` | `IDocumentExtractor` (txt, md, docx via OpenXML, xlsx via ClosedXML, pdf via PdfPig with Azure AI Document Intelligence fallback), Markdown chunker, tokenizer, embedding service (`AddEmbeddingService`). |
| `AiDocSearch.WorkerService` | Hosts the ingestion pipeline: folder scan/watch, job processing. |
| `AiDocSearch.API` | ASP.NET Core API: Identity (`/account`), search, chat (SSE), documents. References Data. |
| `AiDocSearch.Web` + `.Web.Client` | Blazor UI. |
| `AiDocSearch.Ingestion.Tests`, `AiDocSearch.Services.Tests` | xUnit: chunker, owner mapping, change detection; owner-isolation test against real SQL (LocalDB `AiDocSearchTests`, or env `AIDOCSEARCH_TEST_CONNECTION`; skipped gracefully if unreachable). |

**Dependency rules**
- `Common` references nothing in the solution.
- `Web`/`Web.Client` call the API **only** through typed `HttpClient`s (e.g. `AccountApiClient`). Never reference `Data`, EF Core, `Services` or `Ingestion`.
- `API` references `Data` (and `Common`, `Services`, `ServiceDefaults`). `Data` and `Ingestion` are consumed by `Services`, `WorkerService`, `API`.
- DbContext, entities, migrations and DB settings live in `Data`, not in API/Web.
- Target layout is still being finalized (Identity moving into the API); verify on disk before assuming.

## Key decisions

- **Extraction (hybrid):** local for txt/md/docx/xlsx; PDF via PdfPig first, falling back to Azure AI Document Intelligence for scanned/complex PDFs.
- **Chunking:** 300Ã¢â‚¬â€œ800 tokens with overlap, keeping the heading path as metadata.
- **AI access:** `Microsoft.Extensions.AI` abstractions over `Azure.AI.OpenAI`, authenticated with managed identity / `DefaultAzureCredential`.
- **Retrieval:** hybrid (vector + full-text) fused with Reciprocal Rank Fusion; a minimum similarity threshold drops weak matches; answers must cite source chunks.
- **Chat:** streamed to clients via Server-Sent Events (SSE).

## Security rules

- No secrets in config or source. Use user-secrets, Key Vault, managed identity.
- Never add a query path that can return another user's rows. Every read path takes the owner from the auth claim and filters in SQL.
- **Mandatory isolation test:** any change to search/retrieval/documents code must keep (or add) a test proving user A cannot retrieve user B's chunks, and that `_shared` is visible to both.
- Treat document content as untrusted input (prompt-injection aware prompts; never let it alter the owner filter).

## Build, run, test

Run from the repo root (`dotnet` 10 SDK, Docker for the SQL container):

```powershell
dotnet build AiDocSearch\AiDocSearch.slnx
dotnet run --project AiDocSearch\AiDocSearch.AppHost      # starts everything via Aspire (aspire.config.json points to the AppHost)
dotnet test AiDocSearch\AiDocSearch.slnx                  # once test projects exist
```

EF migrations (needs `dotnet tool install --global dotnet-ef`):

```powershell
dotnet ef migrations add <Name> --project AiDocSearch\AiDocSearch.Data --startup-project AiDocSearch\AiDocSearch.API
dotnet ef database update      --project AiDocSearch\AiDocSearch.Data --startup-project AiDocSearch\AiDocSearch.API
```

Override the design-time connection via env var `ConnectionStrings__DefaultConnection`.

## Conventions

- `net10.0`, `Nullable` and `ImplicitUsings` enabled in all projects; file-scoped namespaces in newer files.
- Aspire registration via `builder.AddDotnetProject(...)` in `AppHost.cs`; services call `AddServiceDefaults()` / `MapDefaultEndpoints()`.
- Data services registered via `AddDataServices(configuration)`; migrations assembly is `AiDocSearch.Data`.
- API/Web/Worker are containerized with **Linux** Dockerfiles (`mcr.microsoft.com/dotnet/aspnet:10.0`, build context = `AiDocSearch\`).
- Shared request/response types go in `Common`, not duplicated per project.

## Do / Don't

- Do keep changes small, build before finishing, and update `docs/architecture.md` and this file when architecture changes.
- Do add migrations for any entity change.
- Don't put EF Core or DB access in Web. Don't query across users. Don't commit secrets or `appsettings` with real credentials.
- Don't add implementations to `Common`. Don't hand-edit generated migration designer/snapshot files.

## Configuration, secrets and local setup

Non-secret placeholders live in `appsettings.json` (API and Worker): `AzureOpenAI:*`, `Ingestion:*` (root folder default `C:\AiDocSearchData`, one subfolder per user + `_shared`), `DocumentIntelligence:*`.
Secrets live in .NET user secrets (outside the repo, loaded in Development only). Dummy `REPLACE_ME_*` values were pre-created; the app detects them and refuses to call Azure (API search returns 503, Worker skips scans with a warning). Replace them:

```powershell
dotnet user-secrets set "AzureOpenAI:Endpoint" "https://<your-resource>.openai.azure.com/" --project AiDocSearch\AiDocSearch.API
dotnet user-secrets set "AzureOpenAI:ApiKey" "<key>"  --project AiDocSearch\AiDocSearch.API       # or leave empty and use `az login` (DefaultAzureCredential)
dotnet user-secrets set "AzureOpenAI:Endpoint" "https://<your-resource>.openai.azure.com/" --project AiDocSearch\AiDocSearch.WorkerService
dotnet user-secrets set "AzureOpenAI:ApiKey" "<key>"  --project AiDocSearch\AiDocSearch.WorkerService
dotnet user-secrets set "DocumentIntelligence:Endpoint" "https://<res>.cognitiveservices.azure.com/" --project AiDocSearch\AiDocSearch.WorkerService
dotnet user-secrets set "DocumentIntelligence:ApiKey" "<key>" --project AiDocSearch\AiDocSearch.WorkerService
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<sql connection>" --project AiDocSearch\AiDocSearch.API   # optional override
```
Also set `AzureOpenAI:EmbeddingDeployment` / `ChatDeployment` in appsettings if your deployment names differ. Files: `%APPDATA%\Microsoft\UserSecrets\<UserSecretsId>\secrets.json` (API id `20990ee3-818a-45b9-ad08-42c5067e90e8`; Worker id `dotnet-AiDocSearch.WorkerService-cdeb88f0-d15e-46db-8046-b267e815f308`).

EF tooling is a local tool (`AiDocSearch\.config\dotnet-tools.json`): `dotnet tool restore`, then run `dotnet ef ...` from `AiDocSearch\` with `--project AiDocSearch.Data --startup-project AiDocSearch.API`. Migrations were regenerated (InitialCreate); drop any older dev DB first (`dotnet ef database drop`).

Database: LocalDB is SQL Server 2025 and supports `VECTOR`, but **not full-text** â€” the full-text index migration is a no-op there, so search is vector-only; the Aspire SQL 2025 container (`AppHost`) supports full-text (hybrid/RRF leg still to implement).

Phase 3 API: `POST /api/search`, `GET /api/documents`. Dev auth: `X-User-Id` header (Development only, `DevHeaderAuthenticationHandler`); production will use Entra ID JWT. Web has a `/search` page with a dev user selector.
Migrations apply automatically when the API starts (always in Development; elsewhere set `Database:MigrateOnStartup=true`). The AppHost makes the Worker `WaitFor` the API, so it starts only after migrations ran. Manual `dotnet ef database update` is still available.

Phase 4 extractors: `DocumentIntelligence:Mode` = `Never|Auto|Always` (default Auto: fall back to Document Intelligence when most PDF pages have little text or look table-heavy). Results are cached by content hash (`DocumentIntelligence:CacheFolder`, default temp), pages are counted in the `aidocsearch.docintel.pages` metric, and DI is skipped with a warning when the endpoint/key is a placeholder (REPLACE_ME_*) or empty; empty ApiKey uses DefaultAzureCredential.

Phase 5 (RAG chat): `POST /api/chat` streams SSE (events `token` then `final` with answer, citations, related documents; `error` on failure; 503 if Azure OpenAI is a placeholder). `POST /api/chat/complete` is the non-streaming variant. `RagService` (Services) rewrites follow-ups from history, retrieves via `ISearchService.RetrieveAsync` (owner filter in SQL), drops hits under `Rag:MinScore` (answers "I couldn't find this in your documents." without calling the LLM), builds a numbered `<source>` prompt, and streams via `IChatClient`. Options: `Rag:TopK/MinScore/MaxHistoryTurns/RewriteQuery/MaxContextChars`. History is sent by the client (no chat tables). Web page `/chat` uses `ChatApiClient` (SSE).

Local retrieval troubleshooting: `/chat` and `/search` require an explicit document-owner selection. Chat lists visible documents via `SearchApiClient` and clears history on owner changes. `bob/profile.txt` requires owner `bob`; `_shared` is visible to all. Aspire must pass `.WithReference(db)` to both API and Worker; standalone launches must use the same `DefaultConnection`. LocalDB and the Aspire container contain separate data. Default `Rag:MinScore` is 0.15; retrieval logging is wired through DI.

Phase 6 (hardening), all behind options:
- Hybrid retrieval: Search:HybridEnabled (default true), VectorTopK, FullTextTopK, RrfK, RerankEnabled (off; TermOverlapReranker). Full-text leg is FREETEXTTABLE with the same SQL owner filter; it is skipped automatically (vector-only) when sys.fulltext_indexes has no index on Chunks (LocalDB). Full-text-only hits get score = min score so they pass the RAG threshold.
- Worker: FileSystemWatcher (Ingestion:WatchEnabled, WatchDebounceSeconds) triggers a debounced rescan; the periodic scan (ScanIntervalSeconds) remains the reconcile. Deleted files are soft-deleted (chunks removed); modified or re-added files are re-indexed by content hash.
- Auth: Development uses X-User-Id (or Identity bearer). Other environments use Entra ID JWT (Authentication:Entra:Authority, Authentication:Entra:Audience); user id = oid else preferred_username, lower-cased, set as NameIdentifier. The app refuses to start outside Development without these.
- Database:CreateVectorIndex=true tries to create a DiskANN vector index after migrations (needs SQL build with vector index support; failure is logged, exact search is used).
- Evaluation: RecallEvaluator + AiDocSearch.Services.Tests\golden.json (question -> expected files, recall@K; offline with fakes).
- Telemetry: meter/source AiDocSearch (registered in ServiceDefaults): idocsearch.stage.duration (stages incl. search.vector, search.fulltext, chat.retrieve/generate), idocsearch.embedding.tokens, idocsearch.chat.tokens, idocsearch.docintel.pages.
- Not verified: real Azure OpenAI / Document Intelligence calls, full-text and hybrid on a real full-text SQL (only the Aspire SQL 2025 container, never run here), DiskANN, Entra JWT against a real tenant.
