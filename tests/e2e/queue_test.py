"""Queue, rooms and reception invoices end-to-end test (localhost only). Phones 0788600xxx. 5 logins. Never prints passwords.
Appointments are booked around the current time so the "I've arrived" window can be tested."""
import json, sys, datetime, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
results = []
PW = "Queue#2026x"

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

now = datetime.datetime.now()
slot = (now + datetime.timedelta(minutes=30 - now.minute % 30)).replace(second=0, microsecond=0)   # next half hour
assert slot.date() == now.date() and slot.hour <= 22 and now.hour >= 8, "run between 08:00 and 22:00"
hm = lambda t: t.strftime("%H:%M")
S1, S1p30, S1p60, S1m60 = slot, slot + datetime.timedelta(minutes=30), slot + datetime.timedelta(minutes=60), slot - datetime.timedelta(minutes=60)
TODAY = now.date().isoformat()

admin = login(seed["PhoneNumber"], seed["Password"])                                                   # 1
s, dA = call("POST", "/users", {"firstName": "Amer", "lastName": "Queue", "phoneNumber": "0788600001", "password": PW, "role": "Dentist"}, admin)
s, dB = call("POST", "/users", {"firstName": "Bana", "lastName": "Queue", "phoneNumber": "0788600002", "password": PW, "role": "Dentist"}, admin)
s, sec = call("POST", "/users", {"firstName": "Sara", "lastName": "Queue", "phoneNumber": "0788600003", "password": PW, "role": "Secretary"}, admin)
tokA = login("0788600001", PW); tokB = login("0788600002", PW); tokS = login("0788600003", PW)        # 2-4
week = [{"dayOfWeek": d, "startTime": "08:00", "endTime": "23:30"} for d in ["Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"]]
call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30, "workingDays": week}, tokA)
call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30, "workingDays": week}, tokB)

def patient(first, phone=None, password=None, guardian=None, dob="1990-01-01"):
    body = {"firstName": first, "lastName": "Queue", "dateOfBirth": dob, "gender": "Male"}
    if phone: body["phoneNumber"] = phone
    if password: body["password"] = password
    if guardian: body["guardianId"] = guardian
    s, b = call("POST", "/patients", body, tokS); assert s == 201, (first, s, b); return b
G = patient("Ghazi", "0788600010", PW); K = patient("Kinda", guardian=G["id"], dob="2016-01-01")
P2 = patient("Rana", "0788600012"); P3 = patient("Late", "0788600013"); P4 = patient("Other", "0788600014"); P5 = patient("Walk", "0788600015")
tokG = login("0788600010", PW)                                                                         # 5

def book(p, dent, start, minutes=30):
    s, b = call("POST", "/appointments", {"patientId": p["id"], "dentistId": dent["dentistId"], "date": TODAY,
           "startTime": hm(start), "endTime": hm(start + datetime.timedelta(minutes=minutes))}, tokS)
    assert s == 201, (p["firstName"], s, b); return b
apK = book(K, dA, S1); apP2 = book(P2, dA, S1p30); apP3 = book(P3, dA, S1m60); apG = book(G, dA, S1p60); apP4 = book(P4, dB, S1)

# ---------- "I've arrived" (patient) + secretary confirmation ----------
s, b = call("POST", "/queue/arrival", {"appointmentId": apG["id"]}, tokG)
check("too early to press I've arrived", s, 422, b and b.get("detail"))
s, b = call("POST", "/queue/arrival", {"appointmentId": apP4["id"]}, tokG)
check("cannot check in someone else's appointment", s, 403)
s, b = call("POST", "/queue/arrival", {"appointmentId": apK["id"]}, tokG)
k_status = next(x for x in b if x["appointmentId"] == apK["id"])
check("guardian presses for child → waits for confirmation", (s, k_status["status"], k_status["canRequestArrival"]), (200, "PendingConfirmation", False))
s, b = call("POST", "/queue/arrival", {"appointmentId": apK["id"]}, tokG)
check("press twice", s, 409)

s, board = call("GET", "/queue/board", token=tokS)
pending = [t for t in board["pendingConfirmations"] if t["patientId"] == K["id"]]
check("secretary sees the arrival to confirm", len(pending), 1)
notArrived = [a["id"] for a in board["notArrivedYet"]]
check("not arrived yet: one list, by start time, all dentists", [x for x in notArrived if x in (apP2["id"], apP3["id"], apG["id"], apP4["id"])],
      [apP3["id"], apP4["id"], apP2["id"], apG["id"]])
check("dentist name on each not-arrived row", next(a["dentistName"] for a in board["notArrivedYet"] if a["id"] == apP4["id"]), "Bana Queue")
tK = pending[0]["id"]

s, b = call("POST", f"/queue/tickets/{tK}/leave", {"reason": "Not at the clinic", "cancelAppointment": False}, tokS)
check("secretary rejects (✗) — appointment kept", (s, b["status"], b["leftReason"]), (200, "Left", "Not at the clinic"))
s, b = call("GET", f"/appointments/{apK['id']}", token=tokS)
check("rejected arrival keeps the appointment", b["status"], "Approved")
s, b = call("POST", "/queue/arrival", {"appointmentId": apK["id"]}, tokG)
check("patient can press again after a rejection", s, 200)
s, b = call("POST", f"/queue/tickets/{tK}/confirm", token=tokS)
check("secretary confirms (✓) → Waiting", (s, b["status"], b["priorityTime"] != b["checkedInAt"]), (200, "Waiting", True))
s, b = call("POST", f"/queue/tickets/{tK}/confirm", token=tokS)
check("confirm twice", s, 409)

# ---------- Reception check-in ----------
s, b = call("POST", "/queue/check-in", {"patientId": P2["id"], "appointmentId": apP2["id"], "plannedTime": "10:00"}, tokS)
check("booked patient cannot be given a place", s, 400)
s, tP2 = call("POST", "/queue/check-in", {"patientId": P2["id"], "appointmentId": apP2["id"]}, tokS)
check("secretary checks in a patient who forgot", (s, tP2["status"], tP2["checkInMethod"]), (200, "Waiting", "Reception"))
s, b = call("POST", "/queue/check-in", {"patientId": P2["id"], "appointmentId": apP2["id"]}, tokS)
check("already in the queue", s, 409)
s, tP3 = call("POST", "/queue/check-in", {"patientId": P3["id"], "appointmentId": apP3["id"]}, tokS)
check("more than 15 min late → place = arrival time", tP3["priorityTime"] == tP3["checkedInAt"], True)

s, tP4 = call("POST", "/queue/check-in", {"patientId": P4["id"], "appointmentId": apP4["id"]}, tokS)
s, board = call("GET", "/queue/board", token=tokS)
rows = [(t["patientName"], t["dentistName"], t["peopleAhead"], t["estimatedWaitMinutes"]) for t in board["inQueue"]]
check("one list for all dentists, dentist name next to each patient, by place",
      rows, [("Late Queue", "Amer Queue", 0, 0), ("Kinda Queue", "Amer Queue", 1, 30), ("Other Queue", "Bana Queue", 0, 0), ("Rana Queue", "Amer Queue", 2, 60)])
s, b = call("GET", f"/queue/board?dentistId={dB['dentistId']}", token=tokS)
check("secretary can filter the board by dentist", [t["patientName"] for t in b["inQueue"]], ["Other Queue"])

# ---------- Walk-in / emergency placed by staff ----------
s, b = call("POST", "/queue/check-in", {"patientId": P5["id"]}, tokS)
check("walk-in needs a dentist", s, 400)
s, tW = call("POST", "/queue/check-in", {"patientId": P5["id"], "dentistId": dA["dentistId"], "placeAfterTicketId": tK, "estimatedMinutes": 20}, tokS)
check("walk-in placed after Kinda", (s, tW["peopleAhead"], tW["estimatedMinutes"]), (200, 2, 20))
s, b = call("POST", "/queue/check-in", {"patientId": P5["id"], "dentistId": dA["dentistId"]}, tokS)
check("walk-in twice", s, 409)
s, b = call("PUT", f"/queue/tickets/{tK}/position", {"plannedTime": "08:00"}, tokS)
check("booked patient cannot be moved without a reason", s, 400, b and b.get("errors"))

# ---------- Dentist rights, estimate ----------
s, b = call("POST", f"/queue/tickets/{tP3['id']}/call", {"dentalRoomId": 1}, tokB)
check("other dentist cannot call my patient", s, 403)
s, b = call("PUT", f"/queue/tickets/{tP3['id']}/estimate", {"estimatedMinutes": 45}, tokS)
check("only dentists set the estimate", s, 403)
s, b = call("PUT", f"/queue/tickets/{tP3['id']}/estimate", {"estimatedMinutes": 45}, tokA)
check("dentist sets 45 min for this case", (s, b["estimatedMinutes"]), (200, 45))
s, boardB = call("GET", "/queue/board", token=tokB)
check("dentist sees only own patients", sorted({t["dentistName"] for t in boardB["inQueue"]}), ["Bana Queue"])
s, b = call("GET", f"/queue/board?dentistId={dA['dentistId']}", token=tokB)
check("dentist cannot open another dentist's queue", s, 403)

# ---------- Rooms + call / requeue / start / done ----------
s, b = call("POST", f"/queue/tickets/{tP3['id']}/call", {"dentalRoomId": 1}, tokS)
check("call to room 1", (s, b["status"], b["dentalRoomName"]), (200, "Called", "Room 1"))
s, b = call("POST", f"/queue/tickets/{tK}/call", {"dentalRoomId": 1}, tokS)
check("occupied room cannot be used", s, 422)
s, b = call("POST", "/rooms/1/status", {"newStatus": "Available"}, tokS)
check("occupied room cannot be freed by hand", s, 422)
s, b = call("POST", f"/queue/tickets/{tP3['id']}/requeue", token=tokS)
check("did not come in → back to waiting", (s, b["status"], b["dentalRoomId"]), (200, "Waiting", None))
s, rooms = call("GET", "/rooms", token=tokS)
check("room freed", next(r["status"] for r in rooms if r["id"] == 1), "Available")
call("POST", f"/queue/tickets/{tP3['id']}/call", {"dentalRoomId": 1}, tokA)
s, b = call("POST", f"/queue/tickets/{tP3['id']}/start", token=tokA)
check("in service", b["status"], "InService")

s, mine = call("GET", "/queue/me", token=tokG)
kMine = next(x for x in mine if x["patientId"] == K["id"])
gMine = next(x for x in mine if x["patientId"] == G["id"])
check("patient sees people ahead + wait (45-min case in the room)", (kMine["status"], kMine["peopleAhead"], 40 <= kMine["estimatedWaitMinutes"] <= 45), ("Waiting", 0, True))
check("own later appointment not yet open for arrival", (gMine["status"], gMine["canRequestArrival"]), (None, False))
s, b = call("GET", "/queue/board", token=tokG)
check("patient cannot open the board", s, 403)

s, b = call("POST", f"/queue/tickets/{tP3['id']}/done", token=tokA)
check("dentist presses Done", (s, b["status"], b["invoiceId"]), (200, "Done", None))
s, rooms = call("GET", "/rooms", token=tokS)
check("room → Sterilizing after Done", next(r["status"] for r in rooms if r["id"] == 1), "Sterilizing")
s, b = call("GET", f"/appointments/{apP3['id']}", token=tokS)
check("appointment completed by Done", b["status"], "Completed")
s, b = call("POST", f"/queue/tickets/{tP3['id']}/done", token=tokS)
check("done twice", s, 422)
s, b = call("POST", "/rooms/1/status", {"newStatus": "Available"}, tokS)
check("ready after sterilizing", (s, b["status"]), (200, "Available"))

# ---------- Reception invoice + dentist review ----------
s, svcs = call("GET", "/services", token=tokS); svc = {x["name"]: x for x in svcs}
s, inv = call("POST", "/invoices", {"patientId": P3["id"], "dentistId": dA["dentistId"], "appointmentId": apP3["id"],
                                    "items": [{"serviceId": svc["Filling"]["id"], "toothNumber": "16"}]}, tokS)
check("secretary types the services → waits for review", (s, inv["reviewStatus"], inv["totalAmount"], inv["createdByName"]), (201, "PendingReview", 40.0, "Sara Queue"))
s, b = call("POST", "/invoices", {"patientId": P3["id"], "dentistId": dA["dentistId"], "items": [{"serviceId": svc["Filling"]["id"]}]}, tokS)
check("one invoice per patient + dentist per day", s, 409)
s, b = call("POST", f"/invoices/{inv['id']}/payments", {"amount": 25, "paymentMethod": "Cash"}, tokS)
check("patient pays before the review", (s, b["paidAmount"]), (200, 25.0))
s, board = call("GET", "/queue/board", token=tokS)
fin = next(t for t in board["finished"] if t["id"] == tP3["id"])
check("finished patient shows the invoice on the board", (fin["invoiceId"], fin["invoicePaymentStatus"], fin["invoiceRemainingAmount"]), (inv["id"], "PartiallyPaid", 15.0))
s, b = call("POST", f"/invoices/{inv['id']}/items", {"serviceId": svc["Examination"]["id"]}, tokS)
check("secretary can still fix lines before review", (s, b["totalAmount"]), (200, 50.0))
s, b = call("GET", "/invoices/to-review", token=tokA)
check("dentist's list to review", [i["id"] for i in b["items"]], [inv["id"]])
s, b = call("GET", "/invoices/to-review", token=tokB)
check("other dentist does not see it", b["totalCount"], 0)
s, b = call("POST", f"/invoices/{inv['id']}/review", token=tokB)
check("other dentist cannot review", s, 403)
s, b = call("POST", f"/invoices/{inv['id']}/review", token=tokA)
check("dentist reviews", (s, b["reviewStatus"], b["reviewedByName"]), (200, "Reviewed", "Amer Queue"))
s, b = call("POST", f"/invoices/{inv['id']}/items", {"serviceId": svc["Examination"]["id"]}, tokS)
check("secretary cannot change lines after review", s, 403)
s, b = call("POST", "/treatments", {"patientId": P3["id"], "appointmentId": apP3["id"], "services": [{"serviceId": svc["Filling"]["id"]}]}, tokA)
check("visit with services again → refused (no double billing)", s, 422, b and b.get("detail"))
s, b = call("POST", "/treatments", {"patientId": P3["id"], "appointmentId": apP3["id"], "diagnosis": "Caries 16"}, tokA)
check("visit links to the reception invoice", (s, b["invoiceId"], b["invoiceTotal"]), (201, inv["id"], 50.0))

# ---------- Apologised, move, delay notice ----------
s, b = call("POST", f"/queue/tickets/{tP2['id']}/leave", {"reason": "Apologised, has to leave"}, tokS)
check("apologised → removed", b["status"], "Left")
s, b = call("GET", f"/appointments/{apP2['id']}", token=tokS)
check("apology cancels the appointment", (b["status"], b["cancellationReason"]), ("Cancelled", "Apologised, has to leave"))
s, b = call("PUT", f"/queue/tickets/{tW['id']}/position", {"plannedTime": hm(now - datetime.timedelta(minutes=120))}, tokS)
check("emergency moved to the front", (s, b["peopleAhead"]), (200, 0))
s, board = call("GET", f"/queue/board?dentistId={dA['dentistId']}", token=tokS)
check("queue after changes", [t["patientName"] for t in board["inQueue"]], ["Walk Queue", "Kinda Queue"])
s, b = call("PUT", f"/queue/tickets/{tK}/position", {"plannedTime": "08:00", "reason": "  Emergency: severe pain  "}, tokS)
check("booked patient moved up with a reason (who + when saved)",
      (s, b["peopleAhead"], b["moveReason"], b["movedByUserId"], b["movedAt"] is not None), (200, 0, "Emergency: severe pain", sec["id"], True))
s, b = call("PUT", f"/queue/tickets/{tK}/position", {"reason": "x"}, tokS)
check("move needs a place", s, 400)
s, board = call("GET", f"/queue/board?dentistId={dA['dentistId']}", token=tokS)
check("order after the emergency move", [t["patientName"] for t in board["inQueue"]], ["Kinda Queue", "Walk Queue"])
s, b = call("POST", "/queue/delay-notice", {"dentistId": dA["dentistId"], "delayMinutes": 20}, tokS)
check("delay notice to waiting + later patients", (s, b["notifiedPatients"]), (200, 3))
print("DELAY_CHECK_PATIENT", G["id"])
s, b = call("POST", "/queue/delay-notice", {"dentistId": dA["dentistId"], "delayMinutes": 20}, tokB)
check("other dentist cannot send for me", s, 403)

# ---------- Rooms admin ----------
s, b = call("POST", "/rooms", {"name": "ZTest Room"}, tokS)
check("only admin adds rooms", s, 403)
s, room = call("POST", "/rooms", {"name": "ZTest Room"}, admin)
check("admin adds a room", (s, room["status"]), (201, "Available"))
s, b = call("POST", "/rooms", {"name": "ztest room"}, admin)
check("duplicate room name", s, 409)
s, b = call("PUT", f"/rooms/{room['id']}", {"name": "ZTest Room", "isActive": False}, admin)
check("archive a room", b["isActive"], False)
s, b = call("POST", f"/queue/tickets/{tK}/call", {"dentalRoomId": room["id"]}, tokS)
check("archived room cannot be used", s, 422)

print(f"\n{sum(results)}/{len(results)} passed")
