"""Patient password rule (localhost only): patients cannot change their own password; the secretary sets a new one.
Usage: patient_password_test.py <devsettings>. Phones 0788650xxx. 5 logins. Never prints passwords."""
import json, sys, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
results = []
STAFF_PW, OLD_PW, NEW_PW = "Desk#2026x", "Patient#2026a", "Changed#2026b"

def call(method, path, body=None, token=None):
    req = urllib.request.Request(BASE + path, data=json.dumps(body).encode() if body is not None else None, method=method)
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

s, b = call("POST", "/auth/login", {"phoneNumber": seed["PhoneNumber"], "password": seed["Password"]}); admin = b["accessToken"]    # 1
call("POST", "/users", {"firstName": "Sara", "lastName": "Desk", "phoneNumber": "0788650001", "password": STAFF_PW, "role": "Secretary"}, admin)
s, b = call("POST", "/auth/login", {"phoneNumber": "0788650001", "password": STAFF_PW}); secretary = b["accessToken"]             # 2

s, patient = call("POST", "/patients", {"firstName": "Pass", "lastName": "Word", "phoneNumber": "0788650010", "password": OLD_PW,
                                        "dateOfBirth": "1990-01-01", "gender": "Female"}, secretary)
s, no_login = call("POST", "/patients", {"firstName": "No", "lastName": "Login", "phoneNumber": "0788650011",
                                         "dateOfBirth": "1990-01-01", "gender": "Male"}, secretary)
s, patient_session = call("POST", "/auth/login", {"phoneNumber": "0788650010", "password": OLD_PW})                               # 3
check("patient signs in with the first password", s, 200)

# ---------- Patients cannot change their own password ----------
s, b = call("POST", "/auth/change-password", {"currentPassword": OLD_PW, "newPassword": NEW_PW, "confirmPassword": NEW_PW},
            patient_session["accessToken"])
check("patient cannot change own password", s, 403)
s, b = call("PUT", f"/patients/{patient['id']}/password", {"newPassword": NEW_PW}, patient_session["accessToken"])
check("patient cannot use the reception endpoint either", s, 403)

# ---------- The secretary sets a new one ----------
s, b = call("PUT", f"/patients/{patient['id']}/password", {"newPassword": "12345678"}, secretary)
check("weak password refused", s, 400)
s, b = call("PUT", f"/patients/{no_login['id']}/password", {"newPassword": NEW_PW}, secretary)
check("patient without a login: use Enable login instead", s, 422, b and b.get("detail"))
s, b = call("PUT", "/patients/99999999/password", {"newPassword": NEW_PW}, secretary)
check("unknown patient", s, 404)
s, b = call("PUT", f"/patients/{patient['id']}/password", {"newPassword": NEW_PW}, secretary)
check("secretary sets the new password", s, 204)

s, b = call("POST", "/auth/refresh", {"refreshToken": patient_session["refreshToken"]})
check("the patient's old session ended", s, 401)
s, b = call("POST", "/auth/login", {"phoneNumber": "0788650010", "password": OLD_PW})                                           # 4
check("old password no longer works", s, 401)
s, b = call("POST", "/auth/login", {"phoneNumber": "0788650010", "password": NEW_PW})                                           # 5
check("new password works", (s, b and b["user"]["role"]), (200, "Patient"))

# ---------- Staff still change their own password ----------
s, b = call("POST", "/auth/change-password", {"currentPassword": STAFF_PW, "newPassword": "Desk#2026y", "confirmPassword": "Desk#2026y"}, secretary)
check("staff can still change their own password", s, 204)

# ---------- Archived patients ----------
call("POST", f"/patients/{patient['id']}/archive", {"reason": "Moved"}, admin)
s, b = call("PUT", f"/patients/{patient['id']}/password", {"newPassword": NEW_PW}, admin)
check("archived patient: restore first", s, 422)
print(f"\n{sum(results)}/{len(results)} passed")
