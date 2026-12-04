# Diclin — dental clinic backend

> **English** · [العربية](README.ar.md)

ASP.NET Core 10 REST API for a dental clinic: patients and families, appointments, the waiting queue, visits and
treatment plans, invoices and payments, inventory and purchase orders, notifications and dashboards.
The front end (HTML / CSS / JavaScript) talks to this API with JSON and a JWT access token.

## Documentation

Each document has an English copy in `docs/en` and an Arabic copy in `docs/ar`.

| Document | English | العربية |
|---|---|---|
| Backend map — every module, rule and endpoint | [docs/en/BACKEND_MAP.md](docs/en/BACKEND_MAP.md) | [docs/ar/BACKEND_MAP.md](docs/ar/BACKEND_MAP.md) |
| Screen map — every page, who sees it and its states | [docs/en/SCREENS.md](docs/en/SCREENS.md) | [docs/ar/SCREENS.md](docs/ar/SCREENS.md) |
| Front-end guide — structure, rules, components | [docs/en/FRONTEND.md](docs/en/FRONTEND.md) | [docs/ar/FRONTEND.md](docs/ar/FRONTEND.md) |

Interactive API documentation: `http://localhost:5009/swagger` (development).

---

## What is inside

| Area | Main features |
|---|---|
| Accounts & security | JWT sign-in (15 min access token, 1 h rotating refresh token), roles Admin / Dentist / Secretary / Patient, head dentist, login limit 5 per minute |
| Patients | Paged search, guardians and dependents ("family"), archive instead of delete, notification phone |
| Appointments | Patient requests and secretary approval, staff booking, no overlaps, dentist working hours, free slots, public schedule, 24 h / 1 h reminders |
| Queue & rooms | "I've arrived" confirmed by the secretary, priority by appointment time, walk-ins and emergencies, room status (occupied → sterilizing → available), delay notice |
| Visits | Medical record, treatment plans, follow-up visits, services become the visit invoice |
| Billing | Invoices, partial payments, admin refunds, reception invoices reviewed by the dentist, patient balance, cash book |
| Inventory | Stock with full movement history, low-stock list, purchase orders with admin approval and full / partial receiving |
| Notifications | In-app inbox, SMS (log-only sender until a provider is chosen), manual messages, 6-month check-up recall button |
| Dashboards | Clinic (admin sees money, secretary sees today's cash box) and per dentist |
| Platform | API versioning (`/api/v1`), Swagger UI, health checks, CORS, security headers, central error format, Serilog logs |

## Architecture

```
diclin/
├── Diclin.Domain           entities and enums (no dependencies)
├── Diclin.Application      DTOs, business services (all rules), AutoMapper profiles, interfaces
├── Diclin.Infrastructure   EF Core (SQL Server), repositories, migrations, JWT, SMS sender, background worker
├── Diclin.Api              REST controllers (no business logic), security, Swagger, versioning, health checks
├── Diclin.Application.Tests  AutoMapper profile tests
└── Diclin.Api.Tests        permission audit of every endpoint
tests/e2e                   17 end-to-end suites + one-command runner
tests/perf                  large data set + speed check
```

A request goes: **Controller** (receives / returns) → **Service** (rules) → **Repository** (EF Core) → SQL Server.
Every controller starts with a summary and a "value reference" block that explains its variables.

## Requirements

- Windows with **.NET 10 SDK** (Visual Studio 2026 or the `dotnet` CLI)
- **SQL Server LocalDB** (installed with Visual Studio; the database is created automatically)
- For the tests only: **Python 3** and **sqlcmd**

## First run on a new machine

1. Clone the repository.
2. Create the local settings (never committed to Git):
   ```powershell
   Copy-Item diclin\Diclin.Api\appsettings.Development.example.json diclin\Diclin.Api\appsettings.Development.json
   ```
3. Edit `diclin\Diclin.Api\appsettings.Development.json`:
   - `SeedAdmin` — the first admin account (phone and a strong password: 8+ characters with upper, lower, digit and symbol).
   - `Jwt:SecretKey` — random text of at least 32 characters. To generate one:
     ```powershell
     -join ((48..57) + (65..90) + (97..122) | Get-Random -Count 48 | ForEach-Object { [char]$_ })
     ```
   - `Cors:AllowedOrigins` — only needed when the pages come from another address, such as VS Code Live Server on
     `http://localhost:5500` (the default). Pages served by the API itself need no entry.
4. Run the API (Visual Studio: set **Diclin.Api** as startup project, profile **http**, F5), or:
   ```powershell
   dotnet run --project diclin\Diclin.Api --launch-profile http
   ```
   On the first start in Development the API creates the `DiclinDb` database, applies every migration and creates the
   admin from `SeedAdmin`.
5. Open `http://localhost:5009/` (Visual Studio opens it on F5): the API also serves the front end, so the pages and
   the API share one address and one port. Sign in with the admin phone and password.
6. For the API alone, open `http://localhost:5009/swagger`, call `POST /api/v1/auth/login` with the admin phone and password, press
   **Authorize** and paste the `accessToken`.

Ready-made requests for Visual Studio are in `diclin\Diclin.Api\Diclin.Api.http` (choose the `dev` environment; the
admin credentials go in `diclin\Diclin.Api\http-client.env.json.user`, which Git ignores).

## Using the API from the front end

| Topic | How it works |
|---|---|
| Pages | served by the API from the `frontend` folder on `http://localhost:5009/` (a published build: from `wwwroot`; `FrontEnd:RootPath` overrides) |
| Base URL | `/api/v1/...` on the same address (the version is part of the URL); from Live Server (:5500) the pages call `http://localhost:5009/api/v1` |
| Sign in | `POST /api/v1/auth/login` `{ "phoneNumber", "password" }` → `accessToken`, `refreshToken`, `user` (role, ids) |
| Calls | header `Authorization: Bearer <accessToken>` |
| Token expired (401) | `POST /api/v1/auth/refresh` `{ "refreshToken" }` → new pair (the old refresh token stops working) |
| Sign out | `POST /api/v1/auth/logout` `{ "refreshToken" }` |
| Lists | `pageNumber`, `pageSize` (max 50), `sortBy`, `sortDescending`, `searchTerm` → `{ items, totalCount, totalPages, ... }` |
| Errors | always the same body: `{ title, status, detail, errorCode, traceId, errors? }` (400 validation, 401, 403, 404, 409 conflict, 422 business rule, 429 too many logins) |
| Enums | sent and received as text: `"Approved"`, `"Cash"`, `"PendingConfirmation"` |
| Dates / times | dates `yyyy-MM-dd`; times sent as `HH:mm` (answers show `HH:mm:ss`); moments are UTC and end with `Z` (`"2026-11-30T10:14:34Z"`), so `new Date(value)` in JavaScript shows the right local time |
| CORS | not needed for pages served by the API; another front-end address (Live Server) must be listed in `Cors:AllowedOrigins`; cookies are not used |
| Security policy | pages may load scripts, styles, fonts, images and API calls only from the same site (no inline scripts); `/design` exists in Development only |

Swagger shows every endpoint with its fields, descriptions, allowed roles (lock icon) and possible errors.

## Health

| URL | Who | Answer |
|---|---|---|
| `/health/live` | anyone | the process runs |
| `/health/ready` | anyone | the database answers (503 when not) |
| `/health/details` | admin | every check (database, notification worker) with timings |

## Tests

```powershell
# Every end-to-end suite + production checks + unit tests (about 10 minutes)
powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1

# Only some suites
powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1 -Only queue,billing -SkipBuild

# Unit tests only
dotnet test diclin\Diclin.sln
```

Stop the API in Visual Studio before running the e2e runner (it starts its own copies on ports 5009 and 5019).
Test data uses phones `0788xxxxxx` and is deleted after every suite. Details: [tests/e2e/README.md](tests/e2e/README.md);
speed check with a large data set: [tests/perf/README.md](tests/perf/README.md).

## Configuration reference (`diclin/Diclin.Api`)

| Setting | Where | Meaning |
|---|---|---|
| `ConnectionStrings:ClinicDb` | appsettings.json | SQL Server database (LocalDB by default) |
| `Jwt:SecretKey` | appsettings.Development.json / environment | signing key, 32+ characters, required at startup |
| `Jwt:Issuer`, `Jwt:Audience`, `AccessTokenMinutes`, `RefreshTokenMinutes` | appsettings.json | token settings (15 / 60 minutes) |
| `SeedAdmin` | appsettings.Development.json | first admin, created in Development only |
| `Cors:AllowedOrigins` | appsettings*.json | other front-end addresses (Live Server); `*` is refused |
| `FrontEnd:RootPath` | appsettings*.json (optional) | folder with the front end; empty = `wwwroot`, else the repository's `frontend` |
| `Notifications:WorkerEnabled`, `DispatchIntervalSeconds` | appsettings*.json | background sending of reminders / SMS |
| `AutoMapper:LicenseKey` | appsettings / environment | optional AutoMapper license key (a warning is logged without it) |

In production, put secrets in environment variables (for example `Jwt__SecretKey`), never in files in Git.
Swagger and the OpenAPI document exist only in Development; HSTS and HTTPS redirection apply in production.

## Logs

`diclin\Diclin.Api\Logs\diclin-api-YYYYMMDD.log` — one file per day, kept 14 days, not committed. Errors returned to
users never contain internal details; the `traceId` in an error body finds the full entry in the log.

## Postponed on purpose

- Advance payments (deposits) — when the clinic starts using the system.
- Inventory additions (suppliers, expiry dates per batch, materials per service, alerts on the inventory page).
- A real SMS provider (only `LogOnlySmsSender` needs replacing).
