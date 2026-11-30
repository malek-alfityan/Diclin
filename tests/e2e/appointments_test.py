"""Appointments module end-to-end test (localhost only). Test staff use phones 0788300001-3 with the admin's
password (inserted by SQL for the test); test patients use 0788400xxx. Never prints passwords."""
import json, sys, datetime, subprocess, urllib.request, urllib.error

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
    s, b = call("POST", "/auth/login", {"phoneNumber": phone, "password": password})
    assert s == 200, (phone, s, b); return b["accessToken"]

def sql(query):
    out = subprocess.run(["sqlcmd", "-S", r"(localdb)\MSSQLLocalDB", "-d", "DiclinDb", "-I", "-h", "-1", "-W", "-Q", "SET NOCOUNT ON; " + query],
                         capture_output=True, text=True).stdout
    return [line.strip() for line in out.splitlines() if line.strip()]

today = datetime.date.today(); tomorrow = today + datetime.timedelta(days=1)
T, TM = today.isoformat(), tomorrow.isoformat()
pw = seed["Password"]

admin = login(seed["PhoneNumber"], pw)
dentist_a = login("0788300001", pw)      # normal dentist, id 1
head = login("0788300002", pw)           # head dentist, id 2
secretary = login("0788300003", pw)
import os as _os
_ids = json.load(open(_os.path.join(_os.path.dirname(_os.path.abspath(__file__)), "staff_ids.json")))
A, B = _ids["A"], _ids["B"]
all_days = ["Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"]

# ---------- Working hours ----------
s, b = call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30,
            "workingDays": [{"dayOfWeek": "Monday", "startTime": "10:00", "endTime": "09:00"}]}, dentist_a)
check("working hours: end before start", s, 400)
s, b = call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30,
            "workingDays": [{"dayOfWeek": "Monday", "startTime": "08:00", "endTime": "12:00"},
                            {"dayOfWeek": "Monday", "startTime": "13:00", "endTime": "15:00"}]}, dentist_a)
check("working hours: same day twice", s, 400)
s, b = call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30,
            "workingDays": [{"dayOfWeek": d, "startTime": "06:00", "endTime": "23:30"} for d in all_days]}, dentist_a)
check("dentist A sets 7 working days", (s, len(b["workingDays"]), b["workingDays"][0]["dayOfWeek"]), (200, 7, "Sunday"))
s, b = call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 60,
            "workingDays": [{"dayOfWeek": d, "startTime": "06:00", "endTime": "22:00"} for d in all_days if d != "Friday"]}, head)
check("head dentist sets 6 days (Friday off)", (s, len(b["workingDays"])), (200, 6))
s, b = call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30, "workingDays": []}, secretary)
check("secretary cannot set working hours", s, 403)
s, b = call("GET", f"/dentists/{A}/working-hours")
check("anyone can read working hours", (s, b["appointmentSlotMinutes"]), (200, 30))

# ---------- Public schedule & free slots (anonymous) ----------
s, slots = call("GET", f"/schedule?dentistId={A}&fromDate={TM}&toDate={TM}")
check("public schedule: 35 free slots tomorrow", (s, len(slots), sum(x["isBooked"] for x in slots)), (200, 35, 0))
check("public schedule has no patient fields", any("patient" in k.lower() for k in slots[0].keys()), False, f"keys={list(slots[0].keys())}")
s, b = call("GET", f"/schedule?fromDate={T}&toDate={(today + datetime.timedelta(days=40)).isoformat()}")
check("public schedule max 31 days", s, 400)
s, free = call("GET", f"/dentists/{A}/available-slots?date={TM}")
check("free slots tomorrow (anonymous)", (s, len(free)), (200, 35))

# ---------- Patients ----------
s, p1 = call("POST", "/patients", {"firstName": "Pat", "lastName": "One", "phoneNumber": "0788400001",
                                   "dateOfBirth": "1990-05-05", "gender": "Male"}, secretary)
check("secretary registers patient", s, 201)
call("POST", f"/patients/{p1['id']}/login", {"patientId": p1["id"], "phoneNumber": "0788400001", "password": "Patient#123"}, secretary)
s, p2 = call("POST", "/patients", {"firstName": "Pat", "lastName": "Two", "phoneNumber": "0788400002",
                                   "dateOfBirth": "1985-01-01", "gender": "Female"}, secretary)
patient = login("0788400001", "Patient#123")

# ---------- Patient requests ----------
s, r1 = call("POST", "/appointments/requests", {"dentistId": A, "date": TM, "startTime": "10:00", "reason": "Toothache"}, patient)
check("patient requests tomorrow 10:00", (s, r1["status"], r1["endTime"]), (201, "Pending", "10:30:00"))
s, b = call("POST", "/appointments/requests", {"dentistId": A, "date": TM, "startTime": "10:00"}, patient)
check("same slot again", s, 409, b and b.get("detail"))
s, b = call("POST", "/appointments/requests", {"dentistId": A, "date": TM, "startTime": "05:00"}, patient)
check("outside working hours", s, 422, b and b.get("detail"))
s, b = call("POST", "/appointments/requests", {"dentistId": A, "date": (today - datetime.timedelta(days=1)).isoformat(), "startTime": "10:00"}, patient)
check("date in the past", s, 400)
s, r2 = call("POST", "/appointments/requests", {"dentistId": A, "date": TM, "startTime": "11:00"}, patient)
s, r3 = call("POST", "/appointments/requests", {"dentistId": A, "date": TM, "startTime": "12:00"}, patient)
s, b = call("POST", "/appointments/requests", {"dentistId": A, "date": TM, "startTime": "13:00"}, patient)
check("4th pending request blocked", s, 422, b and b.get("detail"))
s, slots = call("GET", f"/schedule?dentistId={A}&fromDate={TM}&toDate={TM}")
check("public schedule shows 3 booked", sum(x["isBooked"] for x in slots), 3)
s, free = call("GET", f"/dentists/{A}/available-slots?date={TM}")
check("10:00 no longer free", "10:00:00" in [x["startTime"] for x in free], False)

# ---------- Status workflow ----------
s, b = call("POST", f"/appointments/{r1['id']}/status", {"newStatus": "Approved"}, patient)
check("patient cannot approve", s, 403)
s, b = call("POST", f"/appointments/{r1['id']}/status", {"newStatus": "Approved"}, secretary)
check("secretary approves", (s, b["status"]), (200, "Approved"))
notes = [f"{n['type']}/{n['channel']}/{n['status']}" for n in sorted(call("GET", f"/notifications?patientId={r1['patientId']}&pageSize=50", token=admin)[1]["items"], key=lambda n: n["id"]) if n["appointmentId"] == r1["id"]]
check("approval notifications created", "AppointmentApproved/InApp/Sent" in notes and "Reminder1Hour/Sms/Scheduled" in notes, True, f"{notes}")
s, b = call("POST", f"/appointments/{r2['id']}/status", {"newStatus": "Rejected"}, secretary)
check("reject without reason", s, 400)
s, b = call("POST", f"/appointments/{r2['id']}/status", {"newStatus": "Rejected", "reason": "Dentist on leave"}, secretary)
check("reject with reason", (s, b["status"], b["rejectionReason"]), (200, "Rejected", "Dentist on leave"))
s, b = call("POST", f"/appointments/{r3['id']}/status", {"newStatus": "Cancelled", "reason": "Travelling"}, patient)
check("patient cancels own request", (s, b["status"]), (200, "Cancelled"))
s, b = call("POST", f"/appointments/{r3['id']}/status", {"newStatus": "Approved"}, secretary)
check("cancelled → approved not allowed", s, 422, b and b.get("detail"))
s, b = call("POST", f"/appointments/{r1['id']}/status", {"newStatus": "Completed"}, secretary)
check("cannot complete a future appointment", s, 422)

# Reschedule approved → reminders follow
s, b = call("PUT", f"/appointments/{r1['id']}", {"dentistId": A, "date": TM, "startTime": "14:00", "endTime": "14:30", "reason": "Toothache"}, secretary)
check("move approved appointment to 14:00", (s, b["startTime"]), (200, "14:00:00"))
sched = [str(sum(1 for n in call("GET", f"/notifications?patientId={r1['patientId']}&status=Scheduled&pageSize=50", token=admin)[1]["items"] if n["appointmentId"] == r1["id"]))]
check("reminders rescheduled (no duplicates)", sched, ["2"] if (datetime.datetime.combine(tomorrow, datetime.time(14)) - datetime.timedelta(hours=24)) > datetime.datetime.now() else ["1"])

s, b = call("POST", f"/patients/{p1['id']}/archive", {}, secretary)
check("cannot archive patient with upcoming appointment", s, 422, b and b.get("detail"))

# ---------- Staff bookings today ----------
s, t1 = call("POST", "/appointments", {"patientId": p2["id"], "dentistId": A, "date": T, "startTime": "06:30", "endTime": "07:00"}, secretary)
s, t2 = call("POST", "/appointments", {"patientId": p1["id"], "dentistId": A, "date": T, "startTime": "06:00", "endTime": "06:30"}, secretary)
s, t3 = call("POST", "/appointments", {"patientId": p2["id"], "dentistId": B, "date": T, "startTime": "06:15", "endTime": "07:15"}, head)
check("staff bookings today (approved)", (t1["status"], t2["status"], t3["status"]), ("Approved", "Approved", "Approved"))
s, b = call("POST", "/appointments", {"patientId": p2["id"], "dentistId": B, "date": T, "startTime": "08:00", "endTime": "08:30"}, dentist_a)
check("normal dentist cannot book for another dentist", s, 403)

s, b = call("GET", "/appointments/today", token=secretary)
check("today (secretary): all, ordered by time", [x["startTime"] for x in b], ["06:00:00", "06:15:00", "06:30:00"])
s, b = call("GET", "/appointments/today", token=dentist_a)
check("today (normal dentist): own only", [x["dentistId"] for x in b], [A, A])
s, b = call("GET", f"/appointments/today?dentistId={B}", token=dentist_a)
check("normal dentist asking for another dentist", s, 403)
s, b = call("GET", f"/appointments/today?dentistId={A}", token=head)
check("head dentist sees dentist A", [x["dentistId"] for x in b], [A, A])
s, b = call("GET", "/appointments/today", token=head)
check("head dentist sees all", len(b), 3)
s, b = call("GET", f"/appointments/{t3['id']}", token=dentist_a)
check("normal dentist opens another dentist's appointment", s, 403)

# ---------- Paged schedule ----------
s, b = call("GET", "/appointments?period=Weekly&pageSize=2", token=secretary)
check("this week, page 1 of 3", (s, len(b["items"]), b["totalCount"], b["totalPages"]), (200, 2, 6, 3))
s, b = call("GET", f"/appointments?period=Monthly&dentistId={A}&status=Approved", token=secretary)
# One approved appointment of dentist A is tomorrow: on the last day of a month it belongs to next month
expected_this_month = 3 if tomorrow.month == today.month else 2
check("this month, dentist A, approved", (b["totalCount"], sorted({x["dentistId"] for x in b["items"]})), (expected_this_month, [A]))
s, b = call("GET", "/appointments?period=Daily&patientName=pat%20two", token=secretary)
check("search by patient name today", sorted(x["patientName"] for x in b["items"]), ["Pat Two", "Pat Two"])
s, b = call("GET", "/appointments?period=Weekly&sortBy=date&sortDescending=true&pageSize=1", token=secretary)
check("sort newest first", b["items"][0]["date"], TM)
s, b = call("GET", f"/appointments?fromDate={TM}&toDate={T}", token=secretary)
check("from after to", s, 400)

# ---------- Patient views ----------
s, b = call("GET", "/appointments/mine?period=Weekly", token=patient)
check("patient: own appointments only", sorted({x["patientId"] for x in b["items"]}), [p1["id"]])
s, b = call("GET", f"/appointments/{t1['id']}", token=patient)
check("patient: someone else's appointment", s, 403)
s, b = call("GET", "/appointments", token=patient)
check("patient: staff schedule", s, 403)
s, b = call("GET", "/appointments/today")
check("anonymous: today list", s, 401)

# ---------- Complete today's ----------
s, b = call("POST", f"/appointments/{t2['id']}/status", {"newStatus": "Completed"}, dentist_a)
check("dentist completes today's appointment", (s, b["status"]), (200, "Completed"))

print(f"\n{sum(results)}/{len(results)} passed")
