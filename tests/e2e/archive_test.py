"""Patient archive end-to-end test (localhost only). Test phones 0788xxxxxx; prints created ids for cleanup."""
import json, sys, datetime, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
results, created = [], []

def call(method, path, body=None, token=None):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(BASE + path, data=data, method=method)
    req.add_header("Content-Type", "application/json")
    if token: req.add_header("Authorization", "Bearer " + token)
    try:
        with urllib.request.urlopen(req) as r:
            raw = r.read(); return r.status, (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as e:
        raw = e.read(); return e.code, (json.loads(raw) if raw else None)

def check(name, got, expected, extra=""):
    ok = got == expected; results.append(ok)
    print(f"{'PASS' if ok else 'FAIL'}  {name}: {got} (expected {expected}) {extra}")

def years_ago(n):
    d = datetime.date.today(); return d.replace(year=d.year - n).isoformat()

def ids(page): return [p["id"] for p in page["items"]]

admin = call("POST", "/auth/login", {"phoneNumber": seed["PhoneNumber"], "password": seed["Password"]})[1]["accessToken"]

s, adult = call("POST", "/patients", {"firstName": "Archie", "lastName": "Testson", "phoneNumber": "0788100001",
                                      "dateOfBirth": years_ago(40), "gender": "Male"}, admin); created.append(adult["id"])
s, guardian = call("POST", "/patients", {"firstName": "Gina", "lastName": "Testson", "phoneNumber": "0788100002",
                                         "dateOfBirth": years_ago(35), "gender": "Female"}, admin); created.append(guardian["id"])
s, minor = call("POST", "/patients", {"firstName": "Mini", "lastName": "Testson", "dateOfBirth": years_ago(7), "gender": "Male",
                                      "guardianId": guardian["id"]}, admin); created.append(minor["id"])

call("POST", f"/patients/{adult['id']}/login", {"patientId": adult["id"], "phoneNumber": "0788100001", "password": "Patient#123"}, admin)
s, plogin = call("POST", "/auth/login", {"phoneNumber": "0788100001", "password": "Patient#123"})
check("patient can sign in before archive", s, 200)

s, b = call("POST", f"/patients/{adult['id']}/archive", {"reason": "Moved to another city"}, admin)
check("archive patient", (s, b["isArchived"], b["archiveReason"], b["archivedByName"]), (200, True, "Moved to another city", "System Admin"))

s, active = call("GET", "/patients?searchTerm=Testson", token=admin)
check("normal list hides archived", adult["id"] in ids(active), False, f"active={ids(active)}")
s, archive = call("GET", "/patients/archive?searchTerm=Testson", token=admin)
check("archive list shows archived only", ids(archive), [adult["id"]])

s, b = call("GET", f"/patients/{adult['id']}", token=admin)
check("staff can still open archived file", (s, b["isArchived"]), (200, True))

s, b = call("POST", "/auth/login", {"phoneNumber": "0788100001", "password": "Patient#123"})
check("archived patient cannot sign in", s, 401)
s, b = call("POST", "/auth/refresh", {"refreshToken": plogin["refreshToken"]})
check("archived patient's open session ended", s, 401)

s, b = call("PUT", f"/patients/{adult['id']}", {"firstName": "X", "lastName": "Y", "phoneNumber": "0788100001",
                                                 "dateOfBirth": years_ago(40), "gender": "Male"}, admin)
check("cannot edit archived patient", s, 422, b and b.get("detail"))
s, b = call("POST", f"/patients/{adult['id']}/archive", {}, admin)
check("archive twice", s, 409)

s, b = call("POST", "/patients", {"firstName": "Kid2", "lastName": "Testson", "dateOfBirth": years_ago(5), "gender": "Male",
                                  "guardianId": adult["id"]}, admin)
check("cannot link archived guardian", s, 422, b and b.get("detail"))

s, b = call("POST", f"/patients/{guardian['id']}/archive", {}, admin)
check("cannot archive guardian with active dependent", s, 422, b and b.get("detail"))

s, b = call("POST", f"/patients/{adult['id']}/restore", token=admin)
check("restore", (s, b["isArchived"], b["archiveReason"]), (200, False, None))
s, active = call("GET", "/patients?searchTerm=Testson", token=admin)
check("restored patient back in normal list", adult["id"] in ids(active), True)
s, b = call("POST", "/auth/login", {"phoneNumber": "0788100001", "password": "Patient#123"})
check("restored patient can sign in again", s, 200)
patient = b["accessToken"]
s, b = call("POST", f"/patients/{adult['id']}/restore", token=admin)
check("restore a non-archived patient", s, 409)

s, b = call("GET", "/patients/archive", token=patient)
check("patient cannot see the archive", s, 403)
s, b = call("POST", f"/patients/{minor['id']}/archive", {}, patient)
check("patient cannot archive", s, 403)

print(f"\n{sum(results)}/{len(results)} passed")
print("CREATED_IDS=" + ",".join(map(str, created)))
