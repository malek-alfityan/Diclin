# Diclin — end-to-end tests

18 test suites that call the real API (`http://localhost:5009`) the way the front end will, and check every rule:
permissions, validation, business rules, money totals, stock, the queue, notifications, dashboards, versioning,
Swagger and health checks. Every suite creates its own data and the runner deletes it afterwards.

## Run everything (one command)

From the repository root, in PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1
```

Only some suites, without building again:

```powershell
powershell -ExecutionPolicy Bypass -File tests\e2e\run_all.ps1 -Only queue,billing -SkipBuild
```

Names for `-Only`: `auth`, `patients`, `archive`, `appointments`, `appointments_rules`, `family`, `staff`, `patient_password`,
`treatments`, `billing`, `inventory`, `queue`, `dashboard`, `notif`, `versioning`, `swagger`, `health`,
`security`, `production`, `unit`.

The run takes about 8–10 minutes and ends with a table. Exit code 1 means at least one suite failed.

## What the runner does

For each suite: build once → start `Diclin.Api` → run the suite → stop the API → run `cleanup.sql`.
A fresh API for every suite resets the login limit (5 per minute).

Extra checks:
- **notif** back-dates visits in SQL between its two phases (the check-up recall needs visits older than 6 months).
- **production** starts a Production copy on port 5019: the documentation must be hidden, and with a broken
  database `/health/ready` must answer 503 while `/health/live` stays 200.
- **security** checks CORS for the front end, the security headers and forged / tampered tokens.
- **unit** runs `Diclin.Application.Tests` (AutoMapper profiles) and `Diclin.Api.Tests` (permission audit of every endpoint).

## Requirements

- .NET 10 SDK, Python 3 (no extra packages), `sqlcmd`, SQL Server LocalDB with the `DiclinDb` database
  (the API creates it on its first run in Development).
- `diclin\Diclin.Api\appsettings.Development.json` with `SeedAdmin` and `Jwt:SecretKey`
  (copy `appsettings.Development.example.json`). The tests sign in with that admin; no password is printed.
- Nothing else listening on port 5009 (stop Diclin.Api in Visual Studio first).

## Test data

- Test accounts use phone numbers `0788xxxxxx`; test stock items and rooms are named `ZTest ...`.
- `cleanup.sql` removes exactly that data (and everything linked to it). The seeded admin, the services list and the
  three starter rooms are never touched.
- Outputs and API logs of the last run: `tests\e2e\out\` (not committed).

## Adding a suite

1. Copy a small suite (for example `dashboard_test.py`) and keep its `call` / `check` helpers.
2. Use phones `0788xxxxxx`, at most 5 sign-ins, and print `N/M passed` as the last line.
3. Add `Invoke-Suite <name>` to `run_all.ps1`.
