"""Family dropdown test: GET patients/me/family, then book for a child from the list; a tampered id is refused. Localhost only."""
import json, sys, datetime, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
results = []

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

def login(phone, password):
    s, b = call("POST", "/auth/login", {"phoneNumber": phone, "password": password}); assert s == 200, (phone, s, b); return b["accessToken"]

D3 = (datetime.date.today() + datetime.timedelta(days=3)).isoformat()
import os as _os
_ids = json.load(open(_os.path.join(_os.path.dirname(_os.path.abspath(__file__)), "staff_ids.json")))
dentist = login("0788300001", seed["Password"]); secretary = login("0788300003", seed["Password"])
call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30, "workingDays": [{"dayOfWeek": d, "startTime": "08:00", "endTime": "20:00"}
     for d in ["Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"]]}, dentist)

s, dad = call("POST", "/patients", {"firstName": "Sami", "lastName": "Family", "phoneNumber": "0788400020", "dateOfBirth": "1982-03-03", "gender": "Male"}, secretary)
call("POST", f"/patients/{dad['id']}/login", {"patientId": dad["id"], "phoneNumber": "0788400020", "password": "Patient#123"}, secretary)
s, yara = call("POST", "/patients", {"firstName": "Yara", "lastName": "Family", "dateOfBirth": "2015-01-01", "gender": "Female", "guardianId": dad["id"]}, secretary)
s, adam = call("POST", "/patients", {"firstName": "Adam", "lastName": "Family", "dateOfBirth": "2019-01-01", "gender": "Male", "guardianId": dad["id"]}, secretary)
s, zaid = call("POST", "/patients", {"firstName": "Zaid", "lastName": "Family", "dateOfBirth": "2017-01-01", "gender": "Male", "guardianId": dad["id"]}, secretary)
call("POST", f"/patients/{zaid['id']}/archive", {"reason": "Moved"}, secretary)
s, stranger = call("POST", "/patients", {"firstName": "Stranger", "lastName": "X", "phoneNumber": "0788400021", "dateOfBirth": "1990-01-01", "gender": "Male"}, secretary)
dad_token = login("0788400020", "Patient#123")

s, family = call("GET", "/patients/me/family", token=dad_token)
check("dropdown: me first, then active children A→Z (archived hidden)",
      (s, [(m["fullName"], m["isSelf"]) for m in family]),
      (200, [("Sami Family", True), ("Adam Family", False), ("Yara Family", False)]))
print("      dropdown JSON:", json.dumps(family, ensure_ascii=False))

s, b = call("POST", "/appointments/requests", {"patientId": family[2]["patientId"], "dentistId": _ids["A"], "date": D3, "startTime": "09:00"}, dad_token)
check("book for Yara chosen from the dropdown", (s, b and b["patientName"]), (201, "Yara Family"))
s, b = call("POST", "/appointments/requests", {"patientId": stranger["id"], "dentistId": _ids["A"], "date": D3, "startTime": "10:00"}, dad_token)
check("tampered request with a stranger's id is refused", s, 403, b and b.get("detail"))
s, b = call("GET", "/patients/me/family", token=secretary)
check("staff have no family list", s, 403)

print(f"\n{sum(results)}/{len(results)} passed")
