# Diclin — performance check with a large data set

Measures how fast the heavy endpoints answer when the database holds about two years of a busy clinic.

## Run

1. Load the large data (a few seconds):
   ```powershell
   sqlcmd -S "(localdb)\MSSQLLocalDB" -d DiclinDb -I -i tests\perf\seed_large_data.sql
   ```
2. Start `Diclin.Api` (Visual Studio, profile `http`), then measure:
   ```powershell
   python -I -X utf8 tests\perf\perf_test.py diclin\Diclin.Api\appsettings.Development.json
   ```
3. Remove the data again (about 20 seconds):
   ```powershell
   sqlcmd -S "(localdb)\MSSQLLocalDB" -d DiclinDb -I -i tests\e2e\cleanup.sql
   ```

## The data set

3 dentists, 20,000 patients (2 % archived), 60,000 appointments (one year back, one month ahead), 40,000 visits with
40,000 invoices and 60,000 lines, 30,000 payments, 50,000 notifications, 300 stock items and 10,000 stock movements.
All rows use test phones `07889xxxxx` or `ZTest ...` names, so the e2e cleanup removes them.

## How it is judged

Each endpoint: one warm-up request, then 5 timed requests → median and slowest.
OK ≤ 300 ms median, SLOW ≤ 1000 ms, TOO SLOW above (fails).

## Result (30 Nov 2026, LocalDB on a laptop)

All 25 endpoints OK. After the phase 8.3 date indexes:

| Endpoint | Median |
|---|---|
| patients: first page / deep page 900 | 27 ms / 54 ms |
| patients: search by name / phone part | 140 ms / 83 ms |
| appointments: this month / today | 30 ms / 21 ms |
| public schedule (31 days) | 114 ms |
| invoices with balance / search by number | 32 ms / 168 ms |
| payments of the last 30 days | 6 ms (was 31 ms) |
| check-up recall preview | 104 ms |
| clinic dashboard: month / full year | 139 ms (was 172) / 209 ms (was 258) |
| dentist dashboard / queue board | 30 ms / 27 ms |

Free-text searches ("contains") cannot use an index and read the whole table; at 20,000 patients they still answer
in under 200 ms. If the clinic grows far beyond that, the next step would be SQL Server full-text search.
