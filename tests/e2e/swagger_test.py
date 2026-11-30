"""OpenAPI document + Swagger UI test (localhost only). Usage: swagger_test.py [baseUrl] [expect=dev|prod]."""
import json, sys, urllib.request, urllib.error

ROOT = sys.argv[1] if len(sys.argv) > 1 else "http://localhost:5009"
MODE = sys.argv[2] if len(sys.argv) > 2 else "dev"
results = []

def get(path):
    try:
        with urllib.request.urlopen(ROOT + path) as r:
            return r.status, r.read().decode("utf-8", errors="replace")
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode("utf-8", errors="replace")

def check(name, got, expected, extra=""):
    ok = got == expected; results.append(ok)
    print(f"{'PASS' if ok else 'FAIL'}  {name}: {got} (expected {expected}) {extra}")

if MODE == "prod":
    check("production: no OpenAPI document (401 like any unknown path)", get("/openapi/v1.json")[0] in (401, 404), True)
    check("production: no Swagger page", get("/swagger/index.html")[0] in (401, 404), True)
    print(f"\n{sum(results)}/{len(results)} passed"); sys.exit(0)

s, html = get("/swagger/index.html")
check("Swagger UI opens without signing in", (s, "swagger-ui" in html.lower()), (200, True))
s, cfg = get("/swagger/index.html")
s, raw = get("/openapi/v1.json")
doc = json.loads(raw)
check("document title", doc["info"]["title"], "Diclin API")
check("JWT scheme for the Authorize button", doc["components"]["securitySchemes"]["Bearer"]["scheme"].lower(), "bearer")

def op(path, method):
    return doc["paths"][path][method]
check("login has no lock (anonymous)", "security" in op("/api/v1/auth/login", "post"), False)
check("public schedule has no lock", "security" in op("/api/v1/schedule", "get"), False)
check("patients list is locked", bool(op("/api/v1/patients", "get").get("security")), True)
check("summary from XML comments (action)", op("/api/v1/users", "get").get("summary"), "Paged staff list.")
check("tag per controller", op("/api/v1/queue/board", "get").get("tags", [{}])[0] if isinstance(op("/api/v1/queue/board", "get").get("tags", [{}])[0], str) else op("/api/v1/queue/board", "get")["tags"][0].get("name"), "Queue")

schemas = doc["components"]["schemas"]
status_schema = schemas.get("AppointmentStatus", {})
check("enums documented as text", sorted(status_schema.get("enum", [])), sorted(["Pending", "Approved", "Rejected", "Cancelled", "Completed"]))
people_ahead = schemas.get("QueueTicketDto", {}).get("properties", {}).get("peopleAhead", {})
check("DTO property description from XML comments (Application project)", people_ahead.get("description"), "Waiting patients of the same dentist placed before this one.")
params = {p["name"].lower(): p.get("description") for p in op("/api/v1/patients", "get").get("parameters", [])}
check("query parameter has its own description (inherited PagingParams)", (params.get("pagesize") or "")[:13], "Rows per page")
check("query parameter without a summary is not given the action's text", params.get("name") != op("/api/v1/patients", "get").get("summary"), True)
check("422 documented on queue arrival", "422" in op("/api/v1/queue/arrival", "post")["responses"], True)
print(f"\n{sum(results)}/{len(results)} passed")
