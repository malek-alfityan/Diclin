"""Tests for: no overlaps, patient cancel rules (24h + reason), guardian booking for a dependent. Localhost only."""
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

now = datetime.datetime.now()
D1 = (now + datetime.timedelta(days=1)).date().isoformat()
D3 = (now + datetime.timedelta(days=3)).date().isoformat()
pw = seed["Password"]
dentist_a = login("0788300001", pw); secretary = login("0788300003", pw)
import os as _os
_ids = json.load(open(_os.path.join(_os.path.dirname(_os.path.abspath(__file__)), "staff_ids.json")))
A = _ids["A"]
all_days = ["Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"]
call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30,
     "workingDays": [{"dayOfWeek": d, "startTime": "06:00", "endTime": "23:30"} for d in all_days]}, dentist_a)

# Patients: guardian (with login), dependent minor, unrelated patient
s, guardian = call("POST", "/patients", {"firstName": "Gia", "lastName": "Rules", "phoneNumber": "0788400010", "dateOfBirth": "1980-01-01", "gender": "Female"}, secretary)
call("POST", f"/patients/{guardian['id']}/login", {"patientId": guardian["id"], "phoneNumber": "0788400010", "password": "Patient#123"}, secretary)
s, child = call("POST", "/patients", {"firstName": "Kid", "lastName": "Rules", "dateOfBirth": "2018-06-01", "gender": "Male", "guardianId": guardian["id"]}, secretary)
s, other = call("POST", "/patients", {"firstName": "Other", "lastName": "Rules", "phoneNumber": "0788400011", "dateOfBirth": "1975-01-01", "gender": "Male"}, secretary)
guardian_token = login("0788400010", "Patient#123")

# ---------- 1. No overlaps ----------
s, first = call("POST", "/appointments", {"patientId": other["id"], "dentistId": A, "date": D3, "startTime": "10:00", "endTime": "10:30"}, secretary)
check("staff books 10:00-10:30", (s, first["status"]), (201, "Approved"))
s, b = call("POST", "/appointments", {"patientId": guardian["id"], "dentistId": A, "date": D3, "startTime": "10:15", "endTime": "10:45"}, secretary)
check("overlapping staff booking blocked", s, 409, b and b.get("detail"))
s, second = call("POST", "/appointments", {"patientId": guardian["id"], "dentistId": A, "date": D3, "startTime": "10:30", "endTime": "11:00"}, secretary)
check("back-to-back booking allowed (10:30)", s, 201)
s, b = call("PUT", f"/appointments/{second['id']}", {"dentistId": A, "date": D3, "startTime": "10:00", "endTime": "10:30"}, secretary)
check("moving onto a taken time blocked", s, 409)
s, b = call("PUT", f"/appointments/{first['id']}", {"dentistId": A, "date": D3, "startTime": "10:00", "endTime": "10:30", "reason": "Check-up"}, secretary)
check("editing an appointment in its own time allowed", s, 200)
s, b = call("POST", "/appointments", {"patientId": other["id"], "dentistId": A, "date": D3, "startTime": "23:30", "endTime": "23:59"}, secretary)
check("secretary cannot book outside working hours", s, 422, b and b.get("detail"))
s, b = call("POST", f"/appointments/{first['id']}/status", {"newStatus": "Cancelled", "reason": "Clinic closed"}, secretary)
s, b = call("POST", "/appointments", {"patientId": guardian["id"], "dentistId": A, "date": D3, "startTime": "10:00", "endTime": "10:30"}, secretary)
check("cancelled appointment frees its time", s, 201)

# ---------- 3. Guardian books for dependent ----------
s, kid_req = call("POST", "/appointments/requests", {"patientId": child["id"], "dentistId": A, "date": D3, "startTime": "15:00"}, guardian_token)
check("guardian requests for dependent", (s, kid_req and kid_req["patientId"], kid_req and kid_req["patientName"]), (201, child["id"], "Kid Rules"))
s, b = call("POST", "/appointments/requests", {"patientId": other["id"], "dentistId": A, "date": D3, "startTime": "16:00"}, guardian_token)
check("guardian cannot book for an unrelated patient", s, 403, b and b.get("detail"))
s, own_req = call("POST", "/appointments/requests", {"dentistId": A, "date": D3, "startTime": "17:00"}, guardian_token)
check("guardian requests for self (no patientId)", (s, own_req["patientId"]), (201, guardian["id"]))
s, b = call("GET", "/appointments/mine", token=guardian_token)
check("mine includes dependent's appointments", child["id"] in {x["patientId"] for x in b["items"]}, True)

# ---------- 2. Patient cancel rules ----------
s, b = call("POST", f"/appointments/{kid_req['id']}/status", {"newStatus": "Cancelled"}, guardian_token)
check("patient cancel without reason", s, 400, b and b.get("errors"))
call("POST", f"/appointments/{own_req['id']}/status", {"newStatus": "Approved"}, secretary)
s, b = call("POST", f"/appointments/{own_req['id']}/status", {"newStatus": "Cancelled", "reason": "Exam at school"}, guardian_token)
check("cancel confirmed appointment 3 days ahead", (s, b and b["status"], b and b["cancellationReason"]), (200, "Cancelled", "Exam at school"))

soon = now + datetime.timedelta(hours=3)
soon_time = soon.replace(minute=0 if soon.minute < 30 else 30, second=0, microsecond=0)
if soon_time.date() == now.date() and soon_time.time() <= datetime.time(23, 0):
    s, near = call("POST", "/appointments", {"patientId": guardian["id"], "dentistId": A, "date": soon_time.date().isoformat(),
                                             "startTime": soon_time.strftime("%H:%M"), "endTime": (soon_time + datetime.timedelta(minutes=30)).strftime("%H:%M")}, secretary)
else:
    s, near = call("POST", "/appointments", {"patientId": guardian["id"], "dentistId": A, "date": D1, "startTime": "06:00", "endTime": "06:30"}, secretary)
s2, b = call("POST", f"/appointments/{near['id']}/status", {"newStatus": "Cancelled", "reason": "Sick"}, guardian_token)
check("patient cannot cancel confirmed appointment < 24h before", s2, 422, b and b.get("detail"))
s, b = call("POST", f"/appointments/{near['id']}/status", {"newStatus": "Cancelled", "reason": "Patient called"}, secretary)
check("secretary can still cancel it", (s, b["status"]), (200, "Cancelled"))
s, b = call("POST", f"/appointments/{kid_req['id']}/status", {"newStatus": "Cancelled", "reason": "Feeling better"}, guardian_token)
check("guardian cancels dependent's pending request with reason", (s, b["status"]), (200, "Cancelled"))

print(f"\n{sum(results)}/{len(results)} passed")
