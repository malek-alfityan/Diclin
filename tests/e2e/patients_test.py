"""Phase 6 patients module end-to-end test against the local API (localhost only). Never prints passwords.
Creates test patients with phones 0788xxxxxx and prints their ids for cleanup."""
import json, sys, datetime, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
created_ids = []
results = []

def call(method, path, body=None, token=None):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(BASE + path, data=data, method=method)
    req.add_header("Content-Type", "application/json")
    if token:
        req.add_header("Authorization", "Bearer " + token)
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

s, login = call("POST", "/auth/login", {"phoneNumber": seed["PhoneNumber"], "password": seed["Password"]})
admin = login["accessToken"]

# --- Create 23 adult patients
first_names = ["Ahmad", "Lina", "Omar", "Sara", "Yousef", "Huda", "Khaled", "Rana", "Sami", "Noor", "Fadi", "Maya",
               "Tariq", "Dana", "Ziad", "Reem", "Basel", "Hala", "Nabil", "Aya", "Majd", "Lama", "Hadi"]
for i, fn in enumerate(first_names, start=1):
    s, b = call("POST", "/patients", {"firstName": fn, "lastName": "Testson" if i % 2 else "Haddad",
                                      "phoneNumber": f"0788{i:06d}", "dateOfBirth": years_ago(20 + i),
                                      "gender": "Male" if i % 2 else "Female"}, admin)
    if s == 201: created_ids.append(b["id"])
check("create 23 adult patients", len(created_ids), 23)

s, b = call("GET", "/patients/" + str(created_ids[0]), token=admin)
check("new file: notification phone = login phone", b["notificationPhoneNumber"], "0788000001",
      f"hasCustom={b['hasCustomNotificationPhone']} hasLogin={b['hasLogin']}")

# --- Paging and search
s, page1 = call("GET", "/patients?pageSize=10&searchTerm=0788", token=admin)
check("page 1 of search", (s, len(page1["items"]), page1["totalCount"], page1["totalPages"], page1["hasNextPage"]), (200, 10, 23, 3, True))
s, page3 = call("GET", "/patients?pageSize=10&pageNumber=3&searchTerm=0788", token=admin)
check("page 3 has the last 3", (len(page3["items"]), page3["hasNextPage"], page3["hasPreviousPage"]), (3, False, True))
s, big = call("GET", "/patients?pageSize=500&searchTerm=0788", token=admin)
check("pageSize capped at 50", big["pageSize"], 50)
s, b = call("GET", "/patients?searchTerm=lina%20haddad", token=admin)
check("search two words (first + last name)", [p["fullName"] for p in b["items"]], ["Lina Haddad"])
s, b = call("GET", "/patients?phoneNumber=0788000005", token=admin)
check("filter by phone", [p["firstName"] for p in b["items"]], ["Yousef"])
s, b = call("GET", "/patients?searchTerm=0788&sortBy=firstName&pageSize=3", token=admin)
check("sort by first name A→Z", [p["firstName"] for p in b["items"]], ["Ahmad", "Aya", "Basel"])
s, b = call("GET", "/patients?searchTerm=0788&sortBy=firstName&sortDescending=true&pageSize=2", token=admin)
check("sort by first name Z→A", [p["firstName"] for p in b["items"]], ["Ziad", "Yousef"])

# --- Rules
guardian_id = created_ids[1]  # Lina Haddad
s, b = call("POST", "/patients", {"firstName": "Kid", "lastName": "Haddad", "dateOfBirth": years_ago(8), "gender": "Male"}, admin)
check("minor without guardian", s, 400, b and list(b.get("errors", {}).keys()))
s, b = call("POST", "/patients", {"firstName": "Kid", "lastName": "Haddad", "dateOfBirth": years_ago(8), "gender": "Male",
                                  "guardianId": guardian_id}, admin)
check("minor with guardian", s, 201, b and f"notificationPhone={b['notificationPhoneNumber']} guardian={b['guardianName']}")
minor_id = b["id"]; created_ids.append(minor_id)
s, b = call("POST", "/patients", {"firstName": "No", "lastName": "Phone", "dateOfBirth": years_ago(30), "gender": "Male"}, admin)
check("adult without phone", s, 400)
s, b = call("POST", "/patients", {"firstName": "Dup", "lastName": "Phone", "phoneNumber": "0788000001",
                                  "dateOfBirth": years_ago(30), "gender": "Male"}, admin)
check("duplicate phone", s, 409, b and b.get("detail"))
s, b = call("POST", "/patients", {"firstName": "Bad", "lastName": "Guardian", "dateOfBirth": years_ago(9), "gender": "Male",
                                  "guardianId": minor_id}, admin)
check("minor as guardian", s, 422, b and b.get("detail"))

# Guardian changes notification phone → dependent follows
s, b = call("PUT", f"/patients/{guardian_id}/notification-phone", {"patientId": guardian_id, "notificationPhoneNumber": "0788999999"}, admin)
check("guardian custom notification phone", (s, b["notificationPhoneNumber"], b["hasCustomNotificationPhone"]), (200, "0788999999", True))
s, b = call("GET", f"/patients/{minor_id}", token=admin)
check("dependent follows guardian phone", b["notificationPhoneNumber"], "0788999999")

# Update keeps protected data
s, b = call("PUT", f"/patients/{created_ids[2]}", {"firstName": "Omar", "middleName": "Ali", "lastName": "Testson",
                                                   "phoneNumber": "0788000003", "dateOfBirth": years_ago(23), "gender": "Male",
                                                   "medicalHistory": "Penicillin allergy"}, admin)
check("update patient", (s, b["fullName"], b["medicalHistory"]), (200, "Omar Ali Testson", "Penicillin allergy"))

# --- Permissions
s, b = call("POST", f"/patients/{guardian_id}/login", {"patientId": guardian_id, "phoneNumber": "0788000002", "password": "Patient#123"}, admin)
check("enable login for guardian", s, 204)
s, b = call("POST", f"/patients/{guardian_id}/login", {"patientId": guardian_id, "phoneNumber": "0788000002", "password": "Patient#123"}, admin)
check("enable login twice", s, 409)
s, plogin = call("POST", "/auth/login", {"phoneNumber": "0788000002", "password": "Patient#123"})
patient = plogin["accessToken"]
check("patient login", (s, plogin["user"]["role"], plogin["user"]["patientId"]), (200, "Patient", guardian_id))
s, b = call("GET", "/patients/me", token=patient)
check("patient: own file (me)", (s, b and b["fullName"], b and len(b["dependents"])), (200, "Lina Haddad", 1))
s, b = call("GET", f"/patients/{minor_id}", token=patient)
check("patient: dependent's file", s, 200)
s, b = call("GET", f"/patients/{created_ids[0]}", token=patient)
check("patient: someone else's file", s, 403, b and b.get("detail"))
s, b = call("GET", "/patients", token=patient)
check("patient: patients list", s, 403)
s, b = call("POST", "/patients", {"firstName": "X", "lastName": "Y", "phoneNumber": "0788123123", "dateOfBirth": years_ago(30), "gender": "Male"}, patient)
check("patient: create patient", s, 403)
s, b = call("GET", "/patients")
check("anonymous: patients list", s, 401)
s, b = call("GET", "/patients/999999", token=admin)
check("unknown patient", s, 404)

print(f"\n{sum(results)}/{len(results)} passed")
print("CREATED_IDS=" + ",".join(map(str, created_ids)))
