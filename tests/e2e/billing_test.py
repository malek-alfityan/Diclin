"""Invoices, payments, refunds and line corrections end-to-end test (localhost only).
Test phones 0788600xxx (same cleanup script as visits). Exactly 5 logins. Never prints passwords."""
import json, sys, datetime, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
results = []
PW = "Bill#2026x"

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
    assert s == 200, (phone, s, b); return b

admin = login(seed["PhoneNumber"], seed["Password"])["accessToken"]                    # login 1
s, dentA = call("POST", "/users", {"firstName": "Dana", "lastName": "Bill", "phoneNumber": "0788600001", "password": PW, "role": "Dentist"}, admin)
s, dentB = call("POST", "/users", {"firstName": "Basel", "lastName": "Bill", "phoneNumber": "0788600002", "password": PW, "role": "Dentist"}, admin)
s, sec = call("POST", "/users", {"firstName": "Sara", "lastName": "Bill", "phoneNumber": "0788600003", "password": PW, "role": "Secretary"}, admin)
tokA = login("0788600001", PW)["accessToken"]                                           # login 2
tokB = login("0788600002", PW)["accessToken"]                                           # login 3
secLogin = login("0788600003", PW); tokS = secLogin["accessToken"]                      # login 4
s, guardian = call("POST", "/patients", {"firstName": "Omar", "lastName": "Bill", "phoneNumber": "0788600010", "password": PW,
                                         "dateOfBirth": "1985-03-01", "gender": "Male"}, tokS)
s, child = call("POST", "/patients", {"firstName": "Yara", "lastName": "Bill", "dateOfBirth": "2016-05-01", "gender": "Female",
                                      "guardianId": guardian["id"]}, tokS)
s, other = call("POST", "/patients", {"firstName": "Other", "lastName": "Bill", "phoneNumber": "0788600011",
                                      "dateOfBirth": "1990-01-01", "gender": "Male"}, tokS)
tokP = login("0788600010", PW)["accessToken"]                                           # login 5 (guardian)

s, services = call("GET", "/services", token=tokA)
svc = {x["name"]: x for x in services}
s, visit = call("POST", "/treatments", {"patientId": child["id"], "diagnosis": "Caries",
    "services": [{"serviceId": svc["Filling"]["id"], "toothNumber": "36"}, {"serviceId": svc["Root Canal"]["id"], "toothNumber": "36"}]}, tokA)
check("visit creates invoice 190", (s, visit["invoiceTotal"]), (201, 190.0))
INV = visit["invoiceId"]
s, visit2 = call("POST", "/treatments", {"patientId": other["id"], "services": [{"serviceId": svc["Examination"]["id"]}]}, tokB)
INV2 = visit2["invoiceId"]

# ---------- A regular dentist does not see the money of another dentist's visit ----------
s, b = call("GET", f"/treatments/{visit['id']}", token=tokB)
check("other dentist: services shown, money hidden", (s, b["invoiceId"], b["invoiceTotal"], [(x["serviceName"], x["price"]) for x in b["services"]]),
      (200, None, None, [("Filling", None), ("Root Canal", None)]))
s, b = call("GET", f"/treatments?patientId={child['id']}", token=tokB)
check("other dentist: visit list without invoice total", [(t["invoiceId"], t["invoiceTotal"]) for t in b["items"]], [(None, None)])
s, b = call("GET", f"/treatments/{visit['id']}", token=tokA)
check("visit dentist sees the money", (b["invoiceId"], b["invoiceTotal"], sorted(x["price"] for x in b["services"])), (INV, 190.0, [40.0, 150.0]))

# ---------- Read ----------
s, b = call("GET", f"/invoices/{INV}", token=tokS)
check("invoice page", (s, b["totalAmount"], b["remainingAmount"], b["paymentStatus"], len(b["items"]), b["dentistName"]),
      (200, 190.0, 190.0, "Unpaid", 2, "Dana Bill"))
check("invoice number format", b["invoiceNumber"].startswith("INV-" + datetime.date.today().strftime("%Y%m%d") + "-"), True, b["invoiceNumber"])
s, b = call("GET", "/invoices?hasBalance=true&searchTerm=yara", token=tokS)
check("search open invoices by patient name", [i["id"] for i in b["items"]], [INV])
s, b = call("GET", "/invoices?paymentStatus=Unpaid&sortBy=totalAmount&sortDescending=true", token=tokS)
check("secretary reads invoices, sorted by total", [i["id"] for i in b["items"]][:2], [INV, INV2])
s, b = call("GET", "/invoices?paymentStatus=Unpaid", token=tokA)
check("regular dentist reads only own invoices", [i["id"] for i in b["items"]], [INV])
s, b = call("GET", f"/invoices/{INV2}", token=tokA)
check("regular dentist cannot open another dentist's invoice", s, 403)
s, b = call("GET", f"/invoices/{INV2}", token=tokB)
check("dentist opens own invoice", (s, b["totalAmount"]), (200, svc["Examination"]["price"]))
s, b = call("GET", "/invoices", token=tokP)
check("patient cannot list all invoices", s, 403)
s, b = call("GET", "/invoices/mine", token=tokP)
check("guardian sees dependent's invoice", [i["id"] for i in b["items"]], [INV])
s, b = call("GET", f"/invoices/{INV2}", token=tokP)
check("patient cannot open another patient's invoice", s, 403)

# ---------- Payments ----------
s, b = call("POST", f"/invoices/{INV}/payments", {"amount": 50, "paymentMethod": "Cash"}, tokA)
check("dentist cannot record a payment", s, 403)
s, b = call("POST", f"/invoices/{INV}/payments", {"amount": 50, "paymentMethod": "Cash"}, tokP)
check("patient cannot record a payment", s, 403)
s, b = call("POST", f"/invoices/{INV}/payments", {"amount": 0, "paymentMethod": "Cash"}, tokS)
check("zero payment refused", s, 400)
s, b = call("POST", f"/invoices/{INV}/payments", {"amount": 500, "paymentMethod": "Cash"}, tokS)
check("overpayment refused", s, 422, b and b.get("detail"))
s, b = call("POST", f"/invoices/{INV}/payments", {"amount": 100, "paymentMethod": "Cash", "notes": " first part "}, tokS)
check("partial payment", (s, b["paidAmount"], b["remainingAmount"], b["paymentStatus"], b["paidAt"]), (200, 100.0, 90.0, "PartiallyPaid", None))
check("payment row: who + method + note", (b["payments"][0]["recordedByName"], b["payments"][0]["paymentMethod"], b["payments"][0]["notes"]),
      ("Sara Bill", "Cash", "first part"))
s, b = call("GET", f"/invoices/balance?patientId={child['id']}", token=tokS)
check("balance of patient file", (b["totalBilled"], b["totalPaid"], b["remaining"], b["openInvoices"]), (190.0, 100.0, 90.0, 1))

# ---------- Line corrections ----------
s, b = call("POST", f"/invoices/{INV}/items", {"serviceId": svc["Examination"]["id"]}, tokB)
check("other dentist cannot change lines", s, 403)
s, b = call("POST", f"/invoices/{INV}/items", {"serviceId": svc["Examination"]["id"]}, tokS)
check("secretary cannot change lines", s, 403)
s, b = call("POST", f"/invoices/{INV}/items", {"serviceId": svc["Examination"]["id"], "price": 5}, tokA)
check("visit dentist adds a line", (s, b["totalAmount"], b["remainingAmount"], len(b["items"])), (200, 195.0, 95.0, 3))
root = next(i for i in b["items"] if i["serviceName"] == "Root Canal")
exam = next(i for i in b["items"] if i["serviceName"] == "Examination")
s, b = call("DELETE", f"/invoices/{INV}/items/{root['id']}", token=tokA)
check("cannot drop total below paid (195-150 < 100)", s, 422)
s, b = call("DELETE", f"/invoices/{INV}/items/{exam['id']}", token=admin)
check("admin removes a line", (s, b["totalAmount"], len(b["items"])), (200, 190.0, 2))

# ---------- Pay in full ----------
s, b = call("POST", f"/invoices/{INV}/payments", {"amount": 90, "paymentMethod": "Card"}, tokS)
check("full payment → Paid", (s, b["paymentStatus"], b["remainingAmount"], b["paidAt"] is not None), (200, "Paid", 0.0, True))
s, b = call("POST", f"/invoices/{INV}/payments", {"amount": 1, "paymentMethod": "Cash"}, tokS)
check("paid invoice takes no more payments", s, 422)

# ---------- Refunds ----------
s, b = call("POST", f"/invoices/{INV}/refunds", {"amount": 10, "notes": "x"}, tokS)
check("secretary cannot refund", s, 403)
s, b = call("POST", f"/invoices/{INV}/refunds", {"amount": 10}, admin)
check("refund needs a reason", s, 400)
s, b = call("POST", f"/invoices/{INV}/refunds", {"amount": 500, "notes": "too much"}, admin)
check("refund more than paid refused", s, 422)
s, b = call("POST", f"/invoices/{INV}/refunds", {"amount": 40, "paymentMethod": "Cash", "notes": "Typed 90 instead of 50"}, admin)
check("refund → negative row, back to PartiallyPaid", (s, b["paidAmount"], b["paymentStatus"], b["paidAt"], b["payments"][0]["amount"]),
      (200, 150.0, "PartiallyPaid", None, -40.0))

# ---------- Payment history ----------
s, b = call("GET", f"/payments?patientId={child['id']}", token=tokS)
check("payment history of patient (newest first)", [p["amount"] for p in b["items"]], [-40.0, 90.0, 100.0])
check("payment history shows invoice number", b["items"][0]["invoiceNumber"].startswith("INV-"), True)
s, b = call("GET", f"/payments?paymentMethod=Card&recordedByUserId={sec['id']}", token=admin)
check("filter by method + who recorded", [p["amount"] for p in b["items"]], [90.0])
today = datetime.date.today().isoformat()
s, b = call("GET", f"/payments?fromDate={today}&toDate={today}&pageSize=2", token=tokS)
check("today's payments paged", (b["totalCount"], b["totalPages"], len(b["items"])), (3, 2, 2))
s, b = call("GET", "/payments", token=tokA)
check("regular dentist sees payments on own invoices", (s, sorted(p["amount"] for p in b["items"])), (200, [-40.0, 90.0, 100.0]))
s, b = call("GET", "/payments", token=tokB)
check("other regular dentist sees none of them", (s, b["totalCount"]), (200, 0))
s, b = call("GET", "/payments/mine", token=tokP)
check("guardian sees dependent's payments", len(b["items"]), 3)
s, b = call("GET", "/invoices/balance", token=tokP)
check("patient's own balance (no invoices)", (s, b["totalBilled"]), (200, 0.0))
s, b = call("GET", f"/invoices/balance?patientId={child['id']}", token=tokP)
check("guardian sees dependent's balance", (b["totalBilled"], b["remaining"]), (190.0, 40.0))
s, b = call("GET", f"/invoices/balance?patientId={other['id']}", token=tokP)
check("patient cannot see another balance", s, 403)
s, b = call("GET", "/invoices/balance", token=tokS)
check("staff must choose a patient", s, 400)
s, b = call("GET", f"/invoices/balance?patientId={child['id']}", token=tokA)
check("visit dentist: balance on own invoices", (b["totalBilled"], b["remaining"]), (190.0, 40.0))
s, b = call("GET", f"/invoices/balance?patientId={child['id']}", token=tokB)
check("other dentist: balance counts own invoices only", (s, b["totalBilled"], b["remaining"]), (200, 0.0, 0.0))

# ---------- Archived patients still pay ----------
call("POST", f"/patients/{other['id']}/archive", {"reason": "Moved"}, tokS)
s, b = call("POST", f"/invoices/{INV2}/payments", {"amount": 10, "paymentMethod": "BankTransfer"}, tokS)
check("archived patient's debt can still be paid", (s, b["paymentStatus"]), (200, "Paid"))

print(f"\n{sum(results)}/{len(results)} passed")
