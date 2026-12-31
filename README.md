# ToolTrace

**Manufacturing tool & production-order tracking platform** — cutting-tool inventory, tool–machine assignments, inspections, and an audited production-order state machine.

**Stack:** C# · .NET 10 · ASP.NET Core Minimal APIs · Blazor · EF Core 10 · SQL Server

> 🚧 **In development.** ToolTrace runs locally. Docker, the CI/CD pipeline and the Azure deployment are planned and not built yet, so there is no live demo.

## What works today

- **Web UI** (Blazor, Interactive Server): a dashboard, tools, machines and orders with search, filters and detail pages, an orders board, the audit log and a system status page. Records are added and edited in the pages, a tool can be copied, and the shop-floor actions are there too: mount and release tools, log inspections, change a status and move orders through their states.
- **Excel and CSV:** a tool list that exists already can be imported, with German or English headings. A preview shows what is new and what has to be corrected before anything is saved. The tool list can be exported to Excel, with the filters of the page.
- **Accounts:** an Admin creates them, gives each one a role, resets a forgotten password and deactivates people who leave. A change ends the open sessions of that account at once.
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
| `operator@tooltrace.demo` | `Demo123!` | See everything on the shop floor, export the tool list, mount and release tools, log inspections, start and finish orders |
| `supervisor@tooltrace.demo` | `Demo123!` | Also import a tool list, add and edit tools, machines and orders, change status, delete tools, release, approve, reject and cancel orders |
| `admin@tooltrace.demo` | `Demo123!` (Development only) | Also manage accounts, read the audit log and delete machines that were never used |

For SQL Server running locally in Docker, the connection string looks like this:

```text
Server=127.0.0.1,1433;Database=ToolTrace;User Id=sa;Password=<your SA password>;Encrypt=True;TrustServerCertificate=True
```

## Your own installation, without demo data

Outside `Development` the application starts empty, creates no demo accounts and does not change its database by itself. A command does that, at the first installation and again after every update:

```bash
dotnet publish src/ToolTrace.Api -c Release -o publish
cd publish

# After the settings below are in the environment of the server:
dotnet ToolTrace.Api.dll setup --admin-email you@company.example
dotnet ToolTrace.Api.dll --urls http://localhost:5080
```

`setup` updates the database and prints a start password for the first administrator, who replaces it at the first sign-in and creates the other accounts under **Users**. The dashboard then shows the first steps: import the tool list, add the machines, create an order. Make a backup before you run `setup` for an update.

Other computers must reach the application over HTTPS, for example through a reverse proxy (then also set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`). Over plain HTTP a browser only stays signed in on the server itself.

If nobody can sign in as an administrator any more, `dotnet ToolTrace.Api.dll reset-password --email <address>` makes a new start password.

### Settings

The application reads them from environment variables. Only the first two are required. If one of them cannot be right, the application does not start and says why. If only the database does not answer, it starts all the same, and its log and the **Status** page say so.

| Variable | What it is for |
|---|---|
| `ConnectionStrings__ToolTraceDb` | The SQL Server database |
| `Jwt__SigningKey` | At least 32 random characters. The API signs its access tokens with them. |
| `Company__TimeZone` | The time zone of the company, for example `Europe/Berlin`. The pages show times in it, and at midnight there an order becomes overdue. Without it the time zone of the server counts, which in a container usually is UTC. |
| `DataProtection__KeysFolder` | The full path of a folder for the keys that protect the sign-ins, for example `C:\ProgramData\ToolTrace\keys`. Without it they are in the profile of the account that runs the application. A container loses them there, and everybody has to sign in again after an update: give it a folder on a volume. Only the account of the application should be able to read the folder, because outside Windows the keys are not encrypted. |
| `ASPNETCORE_FORWARDEDHEADERS_ENABLED` | `true` behind a reverse proxy |
| `Accounts__SelfRegistration` | `true` lets anyone who reaches the API create an Operator account. Normally off. |

## Build and test

```bash
dotnet build
dotnet test      # more than 1000 unit tests, no database needed
```

The more than 50 integration tests are skipped unless `TOOLTRACE_TEST_SQLSERVER` holds a connection string to a SQL Server. Each run creates a database of its own there and drops it at the end:

```bash
TOOLTRACE_TEST_SQLSERVER="<connection string>" dotnet test
```

In PowerShell, set `$env:TOOLTRACE_TEST_SQLSERVER` first.

## License

MIT, see [LICENSE](LICENSE).
