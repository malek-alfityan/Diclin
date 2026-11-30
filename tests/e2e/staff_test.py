"""Staff module end-to-end test (localhost only). Test staff phones 0788500xxx. Never prints passwords.
Staff are now created through the API (no SQL inserts)."""
import json, sys, time, datetime, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
results = []
PW = "Staff#2026x"; PW2 = "Changed#2026y"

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

s, b = call("POST", "/auth/login", {"phoneNumber": seed["PhoneNumber"], "password": seed["Password"]}); admin = b["accessToken"]
admin_user_id = b["user"]["userId"]

# ---------- Create ----------
s, dentist = call("POST", "/users", {"firstName": "Rami", "lastName": "Staff", "phoneNumber": "0788500001", "password": PW,
                                     "role": "Dentist", "specialization": "Orthodontics", "licenseNumber": "JD-1234"}, admin)
check("create dentist", (s, dentist["role"], dentist["specialization"], dentist["dentistId"] is not None), (201, "Dentist", "Orthodontics", True))
s, secretary = call("POST", "/users", {"firstName": "Lana", "lastName": "Staff", "phoneNumber": "0788500002", "password": PW,
                                       "role": "Secretary", "hireDate": "2025-09-01"}, admin)
check("create secretary", (s, secretary["role"], secretary["hireDate"], secretary["secretaryId"] is not None), (201, "Secretary", "2025-09-01", True))
s, admin2 = call("POST", "/users", {"firstName": "Second", "lastName": "Admin", "phoneNumber": "0788500003", "password": PW, "role": "Admin"}, admin)
check("create second admin", (s, admin2["role"]), (201, "Admin"))
s, b = call("POST", "/users", {"firstName": "P", "lastName": "Q", "phoneNumber": "0788500004", "password": PW, "role": "Patient"}, admin)
check("cannot create a patient here", s, 400, b and b.get("errors"))
s, b = call("POST", "/users", {"firstName": "Dup", "lastName": "Phone", "phoneNumber": "0788500001", "password": PW, "role": "Secretary"}, admin)
check("duplicate phone", s, 409)
s, b = call("POST", "/users", {"firstName": "Weak", "lastName": "Pass", "phoneNumber": "0788500005", "password": "12345678", "role": "Secretary"}, admin)
check("weak password refused", s, 400)

# ---------- List ----------
s, b = call("GET", "/users?role=Dentist", token=admin)
check("filter by role", [u["firstName"] for u in b["items"]], ["Rami"])
s, b = call("GET", "/users?searchTerm=staff&pageSize=1&sortBy=firstName", token=admin)
check("search + paging", (b["totalCount"], b["totalPages"], b["items"][0]["firstName"]), (2, 2, "Lana"))

# ---------- Permissions ----------
s, b = call("POST", "/auth/login", {"phoneNumber": "0788500001", "password": PW}); dentist_session = b
check("new dentist can sign in", (s, b["user"]["role"]), (200, "Dentist"))
s, b = call("POST", "/auth/login", {"phoneNumber": "0788500002", "password": PW}); secretary_token = b["accessToken"]
s, b = call("GET", "/users", token=dentist_session["accessToken"])
check("dentist cannot manage staff", s, 403)
s, b = call("POST", "/users", {"firstName": "X", "lastName": "Y", "phoneNumber": "0788500006", "password": PW, "role": "Admin"}, secretary_token)
check("secretary cannot create accounts", s, 403)

# ---------- Update + password reset ----------
s, b = call("PUT", f"/users/{dentist['id']}", {"firstName": "Rami", "middleName": "K", "lastName": "Staff", "phoneNumber": "0788500001",
                                                "specialization": "Pediatric", "licenseNumber": "JD-1234", "newPassword": PW2}, admin)
check("update dentist + new password", (s, b["fullName"], b["specialization"]), (200, "Rami K Staff", "Pediatric"))
s, b = call("POST", "/auth/refresh", {"refreshToken": dentist_session["refreshToken"]})
check("old session ended after password reset", s, 401)
s, b = call("POST", "/auth/login", {"phoneNumber": "0788500001", "password": PW2}); dentist_token = b["accessToken"]
check("login with the new password", s, 200)
s, b = call("PUT", f"/users/{secretary['id']}", {"firstName": "Lana", "lastName": "Staff", "phoneNumber": "0788500001"}, admin)
check("cannot take another account's phone", s, 409)

# ---------- Head dentist ----------
s, b = call("PUT", f"/dentists/{dentist['dentistId']}/head-dentist", {"isHeadDentist": True}, admin)
check("make head dentist", (s, b["isHeadDentist"]), (200, True))
s, b = call("POST", "/auth/login", {"phoneNumber": "0788500001", "password": PW2}); head_token = b["accessToken"]
check("new token carries head dentist flag", b["user"]["isHeadDentist"], True)
s, b = call("PUT", f"/dentists/{dentist['dentistId']}/head-dentist", {"isHeadDentist": False}, dentist_token)
check("dentist cannot change head dentist", s, 403)

# ---------- Deactivate rules ----------
s, b = call("POST", f"/users/{admin_user_id}/deactivate", token=admin)
check("cannot deactivate yourself", s, 422, b and b.get("detail"))
call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30, "workingDays": [{"dayOfWeek": d, "startTime": "08:00", "endTime": "20:00"}
     for d in ["Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"]]}, head_token)
s, patient = call("POST", "/patients", {"firstName": "Pat", "lastName": "Staff", "phoneNumber": "0788500010", "dateOfBirth": "1990-01-01", "gender": "Male"}, secretary_token)
D3 = (datetime.date.today() + datetime.timedelta(days=3)).isoformat()
s, appt = call("POST", "/appointments", {"patientId": patient["id"], "dentistId": dentist["dentistId"], "date": D3, "startTime": "09:00", "endTime": "09:30"}, secretary_token)
s, b = call("POST", f"/users/{dentist['id']}/deactivate", token=admin)
check("cannot deactivate dentist with upcoming appointments", s, 422, b and b.get("detail"))
call("POST", f"/appointments/{appt['id']}/status", {"newStatus": "Cancelled", "reason": "Dentist leaving"}, secretary_token)
s, b = call("POST", f"/users/{dentist['id']}/deactivate", token=admin)
check("deactivate dentist", (s, b["isActive"]), (200, False))
time.sleep(61)   # this suite signs in more than 5 times: wait for the login limit (5 per minute) to reset
s, b = call("POST", "/auth/login", {"phoneNumber": "0788500001", "password": PW2})
check("deactivated dentist cannot sign in", s, 401)
s, b = call("GET", "/dentists", token=secretary_token)
check("deactivated dentist hidden from booking list", dentist["dentistId"] in [d["id"] for d in b], False)
s, b = call("POST", f"/users/{dentist['id']}/deactivate", token=admin)
check("deactivate twice", s, 409)
s, b = call("PUT", f"/dentists/{dentist['dentistId']}/head-dentist", {"isHeadDentist": True}, admin)
check("inactive dentist cannot become head", s, 422)
s, b = call("POST", f"/users/{dentist['id']}/activate", token=admin)
check("activate again", (s, b["isActive"]), (200, True))
s, b = call("POST", "/auth/login", {"phoneNumber": "0788500001", "password": PW2})
check("reactivated dentist can sign in", s, 200)
s, b = call("POST", f"/users/{admin2['id']}/deactivate", token=admin)
check("deactivate another admin", (s, b["isActive"]), (200, False))

s, b = call("GET", f"/users/{patient['userId']}", token=admin)
check("patients are not staff (404)", s, 404)

print(f"\n{sum(results)}/{len(results)} passed")
