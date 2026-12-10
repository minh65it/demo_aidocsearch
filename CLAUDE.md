@AGENTS.md

# Claude Code notes

- `AGENTS.md` is the source of truth for architecture, dependency rules, security and commands; keep edits there.
- Use the PowerShell commands from `AGENTS.md` (Windows); always build `AiDocSearch\AiDocSearch.slnx` before finishing.
- Never weaken per-user isolation (owner filter in SQL, user id from auth claim).
- Docs to keep in sync with code: AGENTS.md, docs/architecture.md, README.md, .github/copilot-instructions.md.
