"""Notifications end-to-end test (localhost only). Phones 0788600xxx. Never prints passwords.
Usage: notif_test.py <devsettings> setup   → creates data, writes notif_state.json (test tokens + ids, temp folder only)
       notif_test.py <devsettings> check   → after visits were back-dated in SQL: recall, manual messages, worker, inbox."""
import json, sys, time, datetime, urllib.request, urllib.error, os

BASE = "http://localhost:5009/api/v1"
STATE = os.path.join(os.path.dirname(os.path.abspath(__file__)), "notif_state.json")
results = []
PW = "Notify#2026x"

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

if sys.argv[2] == "setup":
    seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
    admin = login(seed["PhoneNumber"], seed["Password"])
    s, dent = call("POST", "/users", {"firstName": "Nour", "lastName": "Notify", "phoneNumber": "0788600001", "password": PW, "role": "Dentist"}, admin)
    s, sec = call("POST", "/users", {"firstName": "Sara", "lastName": "Notify", "phoneNumber": "0788600003", "password": PW, "role": "Secretary"}, admin)
    tokD = login("0788600001", PW); tokS = login("0788600003", PW)
    week = [{"dayOfWeek": d, "startTime": "00:00", "endTime": "23:59"} for d in ["Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"]]
    call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30, "workingDays": week}, tokD)

    def patient(first, phone=None, password=None, guardian=None, dob="1990-01-01"):
        body = {"firstName": first, "lastName": "Notify", "dateOfBirth": dob, "gender": "Female"}
        if phone: body["phoneNumber"] = phone
        if password: body["password"] = password
        if guardian: body["guardianId"] = guardian
        s, b = call("POST", "/patients", body, tokS); assert s == 201, (first, s, b); return b
    G = patient("Guard", "0788600010", PW)
    C = patient("Child", guardian=G["id"], dob="2015-01-01")
    R1 = patient("Old", "0788600011"); R2 = patient("Booked", "0788600012"); R3 = patient("Recent", "0788600013")
    R4 = patient("Archived", "0788600014"); R5 = patient("NoVisit", "0788600015")
    for p in (C, R1, R2, R3, R4):
        s, b = call("POST", "/treatments", {"patientId": p["id"], "diagnosis": "Check-up"}, tokD); assert s == 201, b
    tomorrow = (datetime.date.today() + datetime.timedelta(days=1)).isoformat()
    s, apR2 = call("POST", "/appointments", {"patientId": R2["id"], "dentistId": dent["dentistId"], "date": tomorrow, "startTime": "10:00", "endTime": "10:30"}, tokS)
    s, apR3 = call("POST", "/appointments", {"patientId": R3["id"], "dentistId": dent["dentistId"], "date": tomorrow, "startTime": "23:00", "endTime": "23:30"}, tokS)
    call("POST", f"/patients/{R4['id']}/archive", {"reason": "Moved"}, tokS)
    tokG = login("0788600010", PW)
    json.dump({"tokD": tokD, "tokS": tokS, "tokG": tokG, "admin": admin, "G": G, "C": C, "R1": R1, "R2": R2, "R3": R3, "R4": R4, "R5": R5,
               "apR3": apR3["id"]}, open(STATE, "w"))
    print("SETUP", json.dumps({"backdate8": R1["id"], "backdate7": [C["id"], R2["id"], R4["id"]], "staleAppointment": apR3["id"]}))
    sys.exit(0)

st = json.load(open(STATE)); tokD, tokS, tokG, admin = st["tokD"], st["tokS"], st["tokG"], st["admin"]
G, C, R1, R5 = st["G"], st["C"], st["R1"], st["R5"]

# ---------- Check-up recall (button) ----------
s, b = call("GET", "/notifications/checkup-recall", token=tokD)
check("dentist has no access to notifications", s, 403)
s, prev = call("GET", "/notifications/checkup-recall", token=tokS)
check("preview: only old, not archived, nothing booked (oldest first)",
      (prev["totalCount"], [c["patientId"] for c in prev["items"]]), (2, [R1["id"], C["id"]]))
check("child's recall goes to the guardian's phone", next(c["notificationPhoneNumber"] for c in prev["items"] if c["patientId"] == C["id"]), "0788600010")
s, b = call("POST", "/notifications/checkup-recall", token=tokS)
check("send recall: in-app + SMS", (s, b["recalledPatients"], b["smsQueued"]), (200, 2, 2))
s, b = call("GET", "/notifications/checkup-recall", token=tokS)
check("pressing again within 30 days sends nothing", b["totalCount"], 0)
s, b = call("POST", "/notifications/checkup-recall", token=tokS)
check("second press → 0", b["recalledPatients"], 0)

# ---------- Manual messages ----------
s, b = call("POST", "/notifications", {"patientId": G["id"], "channels": [], "message": "x"}, tokS)
check("needs a channel", s, 400)
past = (datetime.datetime.now(datetime.timezone.utc) - datetime.timedelta(hours=1)).isoformat()
s, b = call("POST", "/notifications", {"patientId": G["id"], "message": "x", "scheduledAt": past}, tokS)
check("time in the past refused", s, 400)
far = (datetime.datetime.now(datetime.timezone.utc) + datetime.timedelta(days=120)).isoformat()
s, b = call("POST", "/notifications", {"patientId": G["id"], "message": "x", "scheduledAt": far}, tokS)
check("more than 90 days ahead refused", s, 400)
s, now_msgs = call("POST", "/notifications", {"patientId": G["id"], "channels": ["InApp", "Sms"], "message": "  Your x-ray results are ready.  "}, tokS)
check("manual message in-app + SMS now", (s, sorted((m["channel"], m["status"]) for m in now_msgs), now_msgs[0]["message"], now_msgs[0]["createdByName"]),
      (200, [("InApp", "Sent"), ("Sms", "Scheduled")], "Your x-ray results are ready.", "Sara Notify"))
later = (datetime.datetime.now(datetime.timezone.utc) + datetime.timedelta(hours=2)).isoformat()
s, later_msgs = call("POST", "/notifications", {"patientId": G["id"], "channels": ["Sms"], "message": "See you tomorrow", "scheduledAt": later}, tokS)
check("scheduled SMS for later", later_msgs[0]["status"], "Scheduled")
s, b = call("POST", f"/notifications/{later_msgs[0]['id']}/cancel", token=tokS)
check("cancel before sending", (s, b["status"]), (200, "Cancelled"))
s, b = call("POST", f"/notifications/{later_msgs[0]['id']}/cancel", token=tokS)
check("cancel twice", s, 409)
s, b = call("POST", f"/notifications/{now_msgs[0]['id']}/cancel", token=tokS)
check("a sent notification cannot be cancelled", s, 409)
s, b = call("POST", "/notifications", {"patientId": R5["id"], "channels": ["Sms"], "message": "Test"}, tokS)
s, b = call("POST", "/notifications", {"patientId": G["id"], "message": "x"}, tokG)
check("patient cannot send", s, 403)
s, b = call("GET", "/notifications", token=tokG)
check("patient cannot see the history", s, 403)

# ---------- Background worker (every 10 s in development) ----------
time.sleep(25)
s, b = call("GET", f"/notifications?type=CheckupRecall&channel=Sms", token=tokS)
check("worker sent the recall SMS", sorted((n["patientId"], n["status"], n["sentToPhoneNumber"], n["attemptCount"]) for n in b["items"]),
      sorted([(R1["id"], "Sent", "0788600011", 1), (C["id"], "Sent", "0788600010", 1)]))
s, b = call("GET", f"/notifications?patientId={G['id']}&channel=Sms&status=Sent", token=tokS)
check("manual SMS sent by the worker", [n["message"] for n in b["items"]], ["Your x-ray results are ready."])
s, b = call("GET", f"/notifications?patientId={st['R3']['id']}&type=Reminder1Hour", token=tokS)
check("reminder of a cancelled appointment is stopped, not sent", [(n["status"], (n["lastError"] or "")[:25]) for n in b["items"]],
      [("Cancelled", "Not sent: the appointment")])
s, b = call("GET", "/notifications?status=Scheduled&fromDate=" + datetime.date.today().isoformat(), token=tokS)
check("nothing due is left waiting", [n for n in b["items"] if datetime.datetime.fromisoformat(n["scheduledAt"].rstrip("Z")) < datetime.datetime.utcnow()], [])

# ---------- Patient inbox ----------
s, b = call("GET", "/notifications/mine", token=tokG)
check("inbox: own + child's in-app only, newest first", [(n["patientId"], n["type"]) for n in b["items"]],
      [(G["id"], "General"), (C["id"], "CheckupRecall")])
s, b = call("GET", "/notifications/mine/unread-count", token=tokG)
check("unread count", b["unreadCount"], 2)
recall_inapp = next(n for n in call("GET", "/notifications/mine", token=tokG)[1]["items"] if n["type"] == "CheckupRecall")
s, b = call("POST", f"/notifications/{recall_inapp['id']}/read", token=tokG)
check("mark one read", (s, b["isRead"]), (200, True))
s, b = call("GET", f"/notifications?patientId={R1['id']}&channel=InApp", token=tokS)
s, other = call("POST", f"/notifications/{b['items'][0]['id']}/read", token=tokG)
check("cannot read someone else's notification", s, 404)
s, b = call("POST", "/notifications/mine/read-all", token=tokG)
check("mark all read", (s, b["unreadCount"]), (200, 0))
print(f"\n{sum(results)}/{len(results)} passed")
