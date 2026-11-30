"""Health checks test (localhost only). Usage: health_test.py <devsettings> up|down [baseUrl]. 2 logins (admin, secretary). No passwords printed."""
import json, sys, urllib.request, urllib.error

ROOT = sys.argv[3] if len(sys.argv) > 3 else "http://localhost:5009"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
MODE = sys.argv[2]
results = []
PW = "Health#2026x"

def call(method, path, body=None, token=None):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(ROOT + path, data=data, method=method)
    req.add_header("Content-Type", "application/json")
    if token: req.add_header("Authorization", "Bearer " + token)
    try:
        with urllib.request.urlopen(req, timeout=60) as r:
            raw = r.read(); return r.status, (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as e:
        raw = e.read()
        try: return e.code, (json.loads(raw) if raw else None)
        except ValueError: return e.code, raw.decode(errors="replace")[:200]

def check(name, got, expected, extra=""):
    ok = got == expected; results.append(ok)
    print(f"{'PASS' if ok else 'FAIL'}  {name}: {got} (expected {expected}) {extra}")

if MODE == "down":
    s, b = call("GET", "/health/live")
    check("database down: live still answers", (s, b), (200, {"status": "Healthy"}))
    s, b = call("GET", "/health/ready")
    check("database down: ready → 503 Unhealthy (status only)", (s, b), (503, {"status": "Unhealthy"}))
    print(f"\n{sum(results)}/{len(results)} passed"); sys.exit(0)

s, b = call("GET", "/health/live")
check("live: anonymous, status only", (s, b), (200, {"status": "Healthy"}))
s, b = call("GET", "/health/ready")
check("ready: anonymous, status only (no check names)", (s, b), (200, {"status": "Healthy"}))
s, b = call("GET", "/health/details")
check("details: anonymous → 401", s, 401)

s, b = call("POST", "/api/v1/auth/login", {"phoneNumber": seed["PhoneNumber"], "password": seed["Password"]}); admin = b["accessToken"]
call("POST", "/api/v1/users", {"firstName": "Sara", "lastName": "Health", "phoneNumber": "0788600003", "password": PW, "role": "Secretary"}, admin)
s, b = call("POST", "/api/v1/auth/login", {"phoneNumber": "0788600003", "password": PW}); secretary = b["accessToken"]
s, b = call("GET", "/health/details", token=secretary)
check("details: secretary → 403", s, 403)

s, b = call("GET", "/health/details", token=admin)
checks = {c["name"]: c for c in b["checks"]} if isinstance(b, dict) else {}
check("details: admin sees every check", (s, b.get("status"), sorted(checks)), (200, "Healthy", ["database", "notification-worker"]))
check("database check healthy", checks["database"]["status"], "Healthy")
check("worker check healthy + last round shown", (checks["notification-worker"]["status"], "lastSuccessAtUtc" in (checks["notification-worker"]["data"] or {})), ("Healthy", True),
      checks["notification-worker"]["description"])
check("no exception text in the report", "exception" in json.dumps(b).lower(), False)

s, doc = call("GET", "/openapi/v1.json")
check("health endpoints are not in the API document", any(p.startswith("/health") for p in doc["paths"]), False)
print(f"\n{sum(results)}/{len(results)} passed")
