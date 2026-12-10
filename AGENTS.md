# AGENTS.md

Single source of truth for AI coding agents (Codex, GitHub Copilot, Claude Code, others) working in this repository. Detailed design: [`docs/architecture.md`](docs/architecture.md) (design doc; read it before architectural changes). If it conflicts with this file or the code, raise it and update the docs.

## Purpose

AiDocSearch ingests `.txt`, `.md`, `.pdf`, `.docx`, `.xlsx` files from a root folder with **one subfolder per user** (+ optional `_shared`), converts them to Markdown, chunks them, creates Azure OpenAI embeddings, and stores them in SQL Server 2025 (native `VECTOR` type). The Web API performs hybrid/vector search and RAG chat, returning answers **with citations**.

**Per-user isolation (non-negotiable):**
- `OwnerId` = lower-case name of the user's folder. `_shared` is visible to all users.
- The user id always comes from the authenticated claim, never from request bodies/query strings.
- The owner filter (`OwnerId = @user OR OwnerId = '_shared'`) is applied **in SQL**, inside the vector and full-text queries, never after retrieval.

## Solution layout

Solution: `AiDocSearch\AiDocSearch.slnx` (.NET 10, Aspire). Status: *current* = exists on disk; *planned* = in the design doc only.

| Project | Responsibility |
|---|---|
| `AiDocSearch.AppHost` | Aspire orchestration (SQL Server container, API, Web, Worker). Connection string name `DefaultConnection`. |
| `AiDocSearch.ServiceDefaults` | OpenTelemetry, health checks (`/health`), service discovery, HTTP resilience. |
| `AiDocSearch.Common` | DTOs, contracts, options classes only. No implementations or heavy dependencies. |
| `AiDocSearch.Data` | EF Core `ApplicationDbContext`, entities/models, migrations, `AddDataServices` DI extension, connection/DB settings, design-time factory. |
| `AiDocSearch.Services` | Query side: search, RAG orchestration, rank fusion, prompt building (currently a stub). |
| `AiDocSearch.Ingestion` *(planned)* | `IDocumentExtractor` implementations, Markdown normalizer, chunkers, tokenizer. |
| `AiDocSearch.WorkerService` | Hosts the ingestion pipeline: folder scan/watch, job processing. |
| `AiDocSearch.API` | ASP.NET Core API: Identity (`/account`), search, chat (SSE), documents. References Data. |
| `AiDocSearch.Web` + `.Web.Client` | Blazor UI. |
| `*.Tests` *(planned)* | xUnit: extractors, chunkers, retrieval, isolation. |

**Dependency rules**
- `Common` references nothing in the solution.
- `Web`/`Web.Client` call the API **only** through typed `HttpClient`s (e.g. `AccountApiClient`). Never reference `Data`, EF Core, `Services` or `Ingestion`.
- `API` references `Data` (and `Common`, `Services`, `ServiceDefaults`). `Data` and `Ingestion` are consumed by `Services`, `WorkerService`, `API`.
- DbContext, entities, migrations and DB settings live in `Data`, not in API/Web.
- Target layout is still being finalized (Identity moving into the API); verify on disk before assuming.

## Key decisions

- **Extraction (hybrid):** local for txt/md/docx/xlsx; PDF via PdfPig first, falling back to Azure AI Document Intelligence for scanned/complex PDFs.
- **Chunking:** 300–800 tokens with overlap, keeping the heading path as metadata.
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
