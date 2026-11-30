"""Measures the heavy endpoints on the LARGE data set (run seed_large_data.sql first; localhost only).
Usage: perf_test.py <devsettings>. 1 login (admin). Every request: 1 warm-up + 5 timed runs → median and slowest.
Verdict per endpoint: OK ≤ 300 ms median, SLOW ≤ 1000 ms, TOO SLOW above. Prints "N/M passed" (passed = not TOO SLOW)."""
import datetime, json, statistics, sys, time, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
OK_MS, SLOW_MS, RUNS = 300, 1000, 5

def call(path, token=None, method="GET", body=None):
    req = urllib.request.Request(BASE + path, data=json.dumps(body).encode() if body is not None else None, method=method)
    req.add_header("Content-Type", "application/json")
    if token: req.add_header("Authorization", "Bearer " + token)
    started = time.perf_counter()
    try:
        with urllib.request.urlopen(req, timeout=60) as r:
            raw = r.read(); status = r.status
    except urllib.error.HTTPError as e:
        raw = e.read(); status = e.code
    elapsed_ms = (time.perf_counter() - started) * 1000
    return status, (json.loads(raw) if raw else None), elapsed_ms

s, b, _ = call("/auth/login", method="POST", body={"phoneNumber": seed["PhoneNumber"], "password": seed["Password"]})
token = b["accessToken"]
today = datetime.date.today()
iso = lambda d: d.isoformat()
first_patient = call("/patients?searchTerm=Perf1&pageSize=1&sortBy=createdAt", token)[1]["items"][0]["id"]
dentist_id = next(d["id"] for d in call("/dentists", token)[1] if d["fullName"].startswith("PerfDentist"))
counts = call("/dashboards/clinic?fromDate=" + iso(today - datetime.timedelta(days=365)) + "&toDate=" + iso(today), token)[1]

endpoints = [
    ("patients: first page", "/patients?pageSize=20"),
    ("patients: search by name", "/patients?searchTerm=Sara&pageSize=20"),
    ("patients: search by phone part", "/patients?searchTerm=0788915&pageSize=20"),
    ("patients: deep page (900)", "/patients?pageNumber=900&pageSize=20"),
    ("patients: archive", "/patients/archive?pageSize=20"),
    ("patient file", f"/patients/{first_patient}"),
    ("appointments: this month", "/appointments?period=Monthly&pageSize=50"),
    ("appointments: month + dentist", f"/appointments?period=Monthly&dentistId={dentist_id}&pageSize=50"),
    ("appointments: today (unpaged)", "/appointments/today"),
    ("public schedule: 31 days", f"/schedule?fromDate={iso(today)}&toDate={iso(today + datetime.timedelta(days=30))}"),
    ("free slots of a dentist", f"/dentists/{dentist_id}/available-slots?date={iso(today + datetime.timedelta(days=1))}"),
    ("visits: one patient", f"/treatments?patientId={first_patient}"),
    ("visits: newest page", "/treatments?pageSize=50"),
    ("invoices: with balance", "/invoices?hasBalance=true&pageSize=50"),
    ("invoices: search number", "/invoices?searchTerm=PERF-123&pageSize=20"),
    ("patient balance", f"/invoices/balance?patientId={first_patient}"),
    ("payments: last 30 days", f"/payments?fromDate={iso(today - datetime.timedelta(days=30))}&toDate={iso(today)}&pageSize=50"),
    ("notifications: history", "/notifications?pageSize=50"),
    ("check-up recall preview", "/notifications/checkup-recall?pageSize=20"),
    ("inventory: low stock", "/inventory?lowStockOnly=true&pageSize=50"),
    ("stock movements", "/inventory/movements?pageSize=50"),
    ("clinic dashboard: month", "/dashboards/clinic?period=Monthly"),
    ("clinic dashboard: full year", f"/dashboards/clinic?fromDate={iso(today - datetime.timedelta(days=365))}&toDate={iso(today)}"),
    ("dentist dashboard: month", f"/dashboards/dentist?period=Monthly&dentistId={dentist_id}"),
    ("queue board", "/queue/board"),
]

print(f"Data: {counts['appointments']['total']} appointments in the last year, recall candidates {counts['dueForCheckupRecall']}\n")
print(f"{'endpoint':34} {'status':>6} {'median':>8} {'slowest':>8}  verdict")
passed = 0
for name, path in endpoints:
    status, _, _ = call(path, token)   # warm-up (first query plan, caches)
    timings = [call(path, token)[2] for _ in range(RUNS)]
    median, slowest = statistics.median(timings), max(timings)
    verdict = "OK" if median <= OK_MS else ("SLOW" if median <= SLOW_MS else "TOO SLOW")
    passed += status == 200 and verdict != "TOO SLOW"
    print(f"{name:34} {status:>6} {median:7.0f}ms {slowest:7.0f}ms  {verdict if status == 200 else 'ERROR ' + str(status)}")
print(f"\n{passed}/{len(endpoints)} passed")
