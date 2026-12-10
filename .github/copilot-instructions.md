# Copilot instructions

Full context: see [`AGENTS.md`](../AGENTS.md) (source of truth) and [`docs/architecture.md`](../docs/architecture.md).

**Project:** .NET 10 Aspire app. Per-user document folders -> Markdown -> chunks -> Azure OpenAI embeddings -> SQL Server 2025 `VECTOR`. API does hybrid search (vector + full-text, RRF; vector-only fallback) + RAG chat (SSE, `POST /api/chat`) with citations. Worker ingests via scan + FileSystemWatcher. Auth: dev `X-User-Id` (Development only), Entra JWT otherwise.

**Rules**
- Per-user isolation: `OwnerId` = lower-case folder name; `_shared` visible to all; user id only from the auth claim; owner filter applied in SQL.
- Web calls the API only via typed `HttpClient`; no EF/Data reference in Web. DbContext, entities, migrations live in `AiDocSearch.Data`; API references Data; `Common` = DTOs/contracts/options only.
- No secrets in config; use managed identity (`Microsoft.Extensions.AI` over Azure.AI.OpenAI).
- Linux Dockerfiles. Update docs when architecture changes.

**Commands**
- Test: `dotnet test AiDocSearch\AiDocSearch.slnx`
- Build: `dotnet build AiDocSearch\AiDocSearch.slnx`
- Run: `dotnet run --project AiDocSearch\AiDocSearch.AppHost`
- Migrations: `dotnet ef migrations add <Name> --project AiDocSearch\AiDocSearch.Data --startup-project AiDocSearch\AiDocSearch.API`
