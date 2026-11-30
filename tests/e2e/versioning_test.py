"""API versioning smoke test (localhost only): every controller answers on /api/v1, version headers, unknown versions,
and the OpenAPI document per version. 1 login. Never prints passwords."""
import json, sys, urllib.request, urllib.error

ROOT = "http://localhost:5009"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
results = []

def call(method, path, body=None, token=None):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(ROOT + path, data=data, method=method)
    req.add_header("Content-Type", "application/json")
    if token: req.add_header("Authorization", "Bearer " + token)
    try:
        with urllib.request.urlopen(req) as r:
            raw = r.read(); return r.status, dict(r.headers), (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as e:
        raw = e.read()
        try: parsed = json.loads(raw) if raw else None
        except ValueError: parsed = raw.decode(errors="replace")[:200]
        return e.code, dict(e.headers), parsed

def check(name, got, expected, extra=""):
    ok = got == expected; results.append(ok)
    print(f"{'PASS' if ok else 'FAIL'}  {name}: {got} (expected {expected}) {extra}")

s, h, b = call("POST", "/api/v1/auth/login", {"phoneNumber": seed["PhoneNumber"], "password": seed["Password"]})
check("login on /api/v1", s, 200)
token = b["accessToken"]

endpoints = ["/auth/me", "/users", "/patients", "/patients/archive", "/appointments/today", "/appointments", "/dentists", "/schedule",
             "/services", "/treatments", "/treatment-plans", "/invoices", "/payments", "/inventory", "/inventory/movements",
             "/purchase-orders", "/queue/board", "/rooms", "/notifications", "/dashboards/clinic"]
for path in endpoints:
    s, h, b = call("GET", "/api/v1" + path, token=token)
    check(f"GET /api/v1{path}", (s, h.get("api-supported-versions")), (200, "1.0"))

s, h, b = call("GET", "/api/v9/schedule")
check("anonymous caller on an unknown version → 401 (nothing revealed)", s, 401)
s, h, b = call("GET", "/api/v9/patients", token=token)
check("signed in, unknown version → 404 with the standard error body", (s, b.get("errorCode") if isinstance(b, dict) else None), (404, "not_found"))
s, h, b = call("GET", "/api/patients", token=token)
check("signed in, no version in the URL → not found", s, 404, b)
s, h, b = call("GET", "/api/v1/patients")
check("auth still required on versioned routes", s, 401)

s, h, doc = call("GET", "/openapi/v1.json")
paths = list(doc["paths"].keys()) if isinstance(doc, dict) else []
check("OpenAPI document for v1", (s, "/api/v1/patients" in paths, any("{version}" in p for p in paths)), (200, True, False))
check("document lists every controller", len({p.split("/")[3] for p in paths}), 17, sorted({p.split("/")[3] for p in paths}))
print(f"\n{sum(results)}/{len(results)} passed")
