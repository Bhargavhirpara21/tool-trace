# ToolTrace

**Manufacturing tool & production-order tracking platform** — cutting-tool inventory, tool–machine assignments, inspections, and an audited production-order state machine.

**Stack:** C# · .NET 10 · ASP.NET Core Minimal APIs · EF Core 10 · SQL Server · Docker · Azure Container Apps · GitHub Actions

> 🚧 **In development.** This README becomes the project's landing page at the end of Phase 2 (live demo URL, credentials, architecture diagram, stack table, CI badge). Until then, everything lives in [`docs/`](docs/README.md).

## Quickstart

*Filled in at WP0.3* — once the Dockerfile and `docker-compose.yml` exist, this becomes `git clone` → `docker compose up` → open the API.

Until then, the API runs directly with the .NET 10 SDK:

```bash
dotnet build
dotnet test
dotnet run --project src/ToolTrace.Api     # http://localhost:5080/health/live
```

## Where to start

| If you want… | Go to |
|---|---|
| The full requirements — scope, domain model, gates, risks, budget | [docs/ToolTrace_PRD.md](docs/ToolTrace_PRD.md) |
| How the project is built, phase by phase | [docs/README.md](docs/README.md) → [docs/phases/](docs/phases/) |
| What's done and what's next | [docs/progress.md](docs/progress.md) |
| Why things were built this way | [docs/adr/](docs/adr/README.md) |
