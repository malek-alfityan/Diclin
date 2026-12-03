"""Dashboards end-to-end test (localhost only). Phones 0788600xxx, items 'ZTest ...'. 4 logins. Never prints passwords.
Expects a clean database (only the seeded admin), so every number is exact."""
import json, sys, datetime, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
results = []
PW = "Dash#2026x"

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

admin = login(seed["PhoneNumber"], seed["Password"])
s, dA = call("POST", "/users", {"firstName": "Adam", "lastName": "Dash", "phoneNumber": "0788600001", "password": PW, "role": "Dentist"}, admin)
s, dB = call("POST", "/users", {"firstName": "Basma", "lastName": "Dash", "phoneNumber": "0788600002", "password": PW, "role": "Dentist"}, admin)
s, sec = call("POST", "/users", {"firstName": "Sara", "lastName": "Dash", "phoneNumber": "0788600003", "password": PW, "role": "Secretary"}, admin)
call("PUT", f"/dentists/{dB['dentistId']}/head-dentist", {"isHeadDentist": True}, admin)
tokA = login("0788600001", PW); tokB = login("0788600002", PW); tokS = login("0788600003", PW)
week = [{"dayOfWeek": d, "startTime": "00:00", "endTime": "23:59"} for d in ["Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"]]
call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30, "workingDays": week}, tokA)
call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30, "workingDays": week}, tokB)

def patient(first, phone):
    s, b = call("POST", "/patients", {"firstName": first, "lastName": "Dash", "phoneNumber": phone, "dateOfBirth": "1990-01-01", "gender": "Male"}, tokS)
    assert s == 201, b; return b
P1 = patient("One", "0788600011"); P2 = patient("Two", "0788600012"); P3 = patient("Three", "0788600013")
TODAY = datetime.date.today().isoformat()
def book(p, dent, start, end):
    s, b = call("POST", "/appointments", {"patientId": p["id"], "dentistId": dent["dentistId"], "date": TODAY, "startTime": start, "endTime": end}, tokS)
    assert s == 201, b; return b
a1 = book(P1, dA, "08:00", "08:30"); a2 = book(P2, dA, "08:30", "09:00"); a3 = book(P2, dB, "09:00", "09:30")
call("POST", f"/appointments/{a2['id']}/status", {"newStatus": "Cancelled", "reason": "Sick"}, tokS)

s, svcs = call("GET", "/services", token=tokS); svc = {x["name"]: x for x in svcs}
s, v1 = call("POST", "/treatments", {"patientId": P1["id"], "appointmentId": a1["id"], "services": [{"serviceId": svc["Filling"]["id"]}]}, tokA)        # 40
s, v2 = call("POST", "/treatments", {"patientId": P2["id"], "services": [{"serviceId": svc["Examination"]["id"]}]}, tokA)                              # 10
s, v3 = call("POST", "/treatments", {"patientId": P2["id"], "appointmentId": a3["id"], "services": [{"serviceId": svc["Dental Cleaning"]["id"]}]}, tokB)  # 30
s, rinv = call("POST", "/invoices", {"patientId": P3["id"], "dentistId": dB["dentistId"], "items": [{"serviceId": svc["Examination"]["id"]}]}, tokS)  # 10, PendingReview
call("POST", f"/invoices/{v1['invoiceId']}/payments", {"amount": 40, "paymentMethod": "Cash"}, tokS)
call("POST", f"/invoices/{v2['invoiceId']}/payments", {"amount": 10, "paymentMethod": "Card"}, tokS)
call("POST", f"/invoices/{v1['invoiceId']}/refunds", {"amount": 5, "paymentMethod": "Cash", "notes": "Discount"}, admin)
call("POST", "/treatment-plans", {"patientId": P1["id"], "title": "Crown", "estimatedCost": 200}, tokA)
s, item = call("POST", "/inventory", {"name": "ZTest Bibs", "quantity": 0, "minimumQuantity": 2, "price": 1}, tokS)
s, po = call("POST", "/purchase-orders", {"items": [{"inventoryItemId": item["id"], "quantity": 5}]}, tokS)
call("POST", f"/purchase-orders/{po['id']}/status", {"newStatus": "Submitted"}, tokS)

# ---------- Clinic dashboard: admin (everything) ----------
s, c = call("GET", "/dashboards/clinic", token=admin)
check("default period = today", (s, c["fromDate"], c["toDate"]), (200, TODAY, TODAY))
check("appointments of today", (c["appointments"]["total"], c["appointments"]["completed"], c["appointments"]["cancelled"]), (3, 2, 1))
check("new patients / to review / low stock / PO waiting approval",
      (c["newPatients"], c["invoicesWaitingReview"], c["lowStockItems"], c["purchaseOrdersWaitingApproval"]), (3, 1, 1, 1))
check("rooms now", (c["now"]["roomsAvailable"], c["now"]["waitingPatients"]), (3, 0))
cash = c["todayCashBox"]
check("today's cash box", (cash["collected"], cash["refunded"], cash["net"], cash["paymentCount"]), (50.0, 5.0, 45.0, 2))
check("cash by method (net)", sorted((m["paymentMethod"], m["amount"]) for m in cash["byMethod"]), [("Card", 10.0), ("Cash", 35.0)])
check("admin sees full money", (c["money"]["billed"], c["money"]["outstanding"], c["money"]["payments"]["net"]), (90.0, 45.0, 45.0))
perf = {d["dentistName"]: (d["completedAppointments"], d["visits"], d["billedAmount"]) for d in c["dentists"]}
check("work + income per dentist (admin)", perf, {"Adam Dash": (1, 2, 50.0), "Basma Dash": (1, 1, 40.0)})

# ---------- Secretary: today's cash box only. Head dentist: everything ----------
s, c = call("GET", "/dashboards/clinic", token=tokS)
check("secretary: today's cash box only", (s, c["money"], c["todayCashBox"]["net"], [d["billedAmount"] for d in c["dentists"]]), (200, None, 45.0, [None, None]))
s, c = call("GET", "/dashboards/clinic?period=Weekly", token=tokB)
check("head dentist sees the clinic", (s, c["appointments"]["total"], c["todayCashBox"]["net"]), (200, 3, 45.0))
check("head dentist sees full money", (c["money"]["billed"], c["money"]["outstanding"], c["money"]["payments"]["net"]), (90.0, 45.0, 45.0))
check("head dentist sees income per dentist", {d["dentistName"]: d["billedAmount"] for d in c["dentists"]}, {"Adam Dash": 50.0, "Basma Dash": 40.0})
saturday = datetime.date.today() - datetime.timedelta(days=(datetime.date.today().weekday() - 5) % 7)
check("week starts on Saturday", c["fromDate"], saturday.isoformat())
s, b = call("GET", "/dashboards/clinic", token=tokA)
check("normal dentist cannot open the clinic dashboard", s, 403)

# ---------- Dentist dashboard ----------
s, d = call("GET", "/dashboards/dentist?period=Monthly", token=tokA)
check("dentist: own numbers", (s, d["dentistName"], d["visits"], d["distinctPatients"], d["billedAmount"], d["openTreatmentPlans"], d["invoicesToReview"]),
      (200, "Adam Dash", 2, 2, 50.0, 1, 0))
check("dentist: own money (billed / collected net / still owed)", (d["billedAmount"], d["collectedAmount"], d["outstandingAmount"]), (50.0, 45.0, 5.0))
check("month range", (d["fromDate"][-2:], d["appointments"]["completed"], d["appointments"]["cancelled"]), ("01", 1, 1))
check("today's appointments (not cancelled)", [a["id"] for a in d["todayAppointments"]], [a1["id"]])
s, b = call("GET", f"/dashboards/dentist?dentistId={dB['dentistId']}", token=tokA)
check("dentist cannot open another dentist's dashboard", s, 403)
s, d = call("GET", f"/dashboards/dentist?dentistId={dA['dentistId']}", token=tokB)
check("head dentist opens another dentist's dashboard", (s, d["dentistName"]), (200, "Adam Dash"))
s, d = call("GET", "/dashboards/dentist", token=tokB)
check("head dentist's own: income + invoice to review", (d["billedAmount"], d["invoicesToReview"]), (40.0, 1))
check("head dentist's own money", (d["collectedAmount"], d["outstandingAmount"]), (0.0, 40.0))

# ---------- Invoices and payments lists ----------
s, b = call("GET", "/invoices", token=tokA)
check("regular dentist lists only own invoices", sorted(i["id"] for i in b["items"]), sorted([v1["invoiceId"], v2["invoiceId"]]))
s, b = call("GET", f"/invoices/{v3['invoiceId']}", token=tokA)
check("regular dentist cannot open another dentist's invoice", s, 403)
s, b = call("GET", "/invoices", token=tokB)
check("head dentist lists every invoice", b["totalCount"], 4)
s, b = call("GET", f"/invoices/{v1['invoiceId']}", token=tokB)
check("head dentist opens another dentist's invoice", (s, b["paidAmount"]), (200, 35.0))
s, b = call("GET", "/payments", token=tokB)
check("head dentist sees the payments list", (s, b["totalCount"]), (200, 3))
s, b = call("GET", "/dashboards/dentist", token=admin)
check("admin must choose a dentist", s, 400)
s, b = call("GET", "/dashboards/dentist", token=tokS)
check("secretary has no dentist dashboard", s, 403)
s, b = call("GET", "/dashboards/clinic?fromDate=2026-05-10&toDate=2026-05-01", token=admin)
check("reversed custom range", s, 400)
s, b = call("GET", "/dashboards/clinic?fromDate=2025-01-01&toDate=2026-06-01", token=admin)
check("custom range longer than a year", s, 400)
print(f"\n{sum(results)}/{len(results)} passed")
