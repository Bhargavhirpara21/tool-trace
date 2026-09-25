# ToolTrace

**Manufacturing tool & production-order tracking platform** — cutting-tool inventory, tool–machine assignments, inspections, and an audited production-order state machine.

**Stack:** C# · .NET 10 · ASP.NET Core Minimal APIs · EF Core 10 · SQL Server · Docker · Azure Container Apps · GitHub Actions

> 🚧 **In development.** This README becomes the project's landing page at the end of Phase 2 (live demo URL, credentials, architecture diagram, stack table, CI badge). Until then, everything lives in [`docs/`](docs/README.md).

## Quickstart

*Filled in at WP0.3* — once the Dockerfile and `docker-compose.yml` exist, this becomes `git clone` → `docker compose up` → open the API.

Until then, build and test with the .NET 10 SDK alone (the 655 unit tests need no database):

```bash
dotnet build
dotnet test
```

Running the API also needs SQL Server and two user-secrets (a connection string and a JWT signing key). See [docs/as-built.md §2](docs/as-built.md#2-running-the-api-locally). Then `dotnet run --project src/ToolTrace.Api` serves Swagger at http://localhost:5080/swagger.

## Where to start

| If you want… | Go to |
|---|---|
| The full requirements — scope, domain model, gates, risks, budget | [docs/ToolTrace_PRD.md](docs/ToolTrace_PRD.md) |
| How the project is built, phase by phase | [docs/README.md](docs/README.md) → [docs/phases/](docs/phases/) |
| What's done and what's next | [docs/progress.md](docs/progress.md) |
| What the code looks like today | [docs/as-built.md](docs/as-built.md) |
| Why things were built this way | [docs/adr/](docs/adr/README.md) |
