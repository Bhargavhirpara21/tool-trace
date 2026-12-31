# ToolTrace

**Manufacturing tool & production-order tracking platform** — cutting-tool inventory, tool–machine assignments, inspections, and an audited production-order state machine.

**Stack:** C# · .NET 10 · ASP.NET Core Minimal APIs · Blazor · EF Core 10 · SQL Server

> 🚧 **In development.** ToolTrace runs locally. Docker, the CI/CD pipeline and the Azure deployment are planned and not built yet, so there is no live demo.

## What works today

- **Web UI** (Blazor, Interactive Server): a dashboard, tool and machine lists with detail pages, an orders board, the audit log (Admin) and a system status page. It covers the shop-floor actions: mount and release tools, log inspections, change tool and machine status, delete a tool and move orders through their states. Creating and editing records is done through the API for now.
- **REST API** under `/api/v1`: JWT sign-in with refresh tokens, three roles, filtering, sorting and paging, Swagger UI.
- **The same rules everywhere:** the UI and the API run the same handlers, so both enforce the order state machine, one machine per tool at a time, wear limits, soft delete and protection against overwriting someone else's change.
- **Audit log:** every change is saved together with its audit entry, in one transaction.

## Quickstart

You need the .NET 10 SDK and a SQL Server you can connect to. Set the two secrets once, then run:

```bash
dotnet user-secrets set "ConnectionStrings:ToolTraceDb" "<your SQL Server connection string>" --project src/ToolTrace.Api
dotnet user-secrets set "Jwt:SigningKey" "<at least 32 random characters>" --project src/ToolTrace.Api
dotnet run --project src/ToolTrace.Api
```

The first start creates the database and fills it with demo data. Open http://localhost:5080 and pick a demo account, or use Swagger at http://localhost:5080/swagger.

| Demo account | Password | Can do |
|---|---|---|
| `operator@tooltrace.demo` | `Demo123!` | See everything on the shop floor, mount and release tools, log inspections, start and finish orders |
| `supervisor@tooltrace.demo` | `Demo123!` | Also create and edit records (API), change status, delete tools, release, approve, reject and cancel orders |
| `admin@tooltrace.demo` | `Demo123!` (Development only) | Also read the audit log, delete machines and delete unused tools for good |

For SQL Server running locally in Docker, the connection string looks like this:

```text
Server=localhost,1433;Database=ToolTrace;User Id=sa;Password=<your SA password>;Encrypt=True;TrustServerCertificate=True
```

## Build and test

```bash
dotnet build
dotnet test      # 767 unit tests, no database needed
```

The 41 integration tests are skipped unless `TOOLTRACE_TEST_SQLSERVER` holds a connection string to a SQL Server. Each run creates a database of its own there and drops it at the end:

```bash
TOOLTRACE_TEST_SQLSERVER="<connection string>" dotnet test
```

In PowerShell, set `$env:TOOLTRACE_TEST_SQLSERVER` first.

## License

MIT, see [LICENSE](LICENSE).
