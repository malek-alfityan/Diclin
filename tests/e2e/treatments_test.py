"""Visits, treatment plans and services catalog end-to-end test (localhost only).
Test phones 0788600xxx. Exactly 5 logins (login rate limit is 5/min). Never prints passwords."""
import json, sys, datetime, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
results = []
PW = "Visit#2026x"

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
    assert s == 200, (phone, s, b)
    return b["accessToken"]

admin = login(seed["PhoneNumber"], seed["Password"])                                   # login 1

# ---------- Setup: 2 dentists, 1 secretary, guardian + minor patient ----------
s, dentA = call("POST", "/users", {"firstName": "Dana", "lastName": "Visit", "phoneNumber": "0788600001", "password": PW, "role": "Dentist"}, admin)
s, dentB = call("POST", "/users", {"firstName": "Basel", "lastName": "Visit", "phoneNumber": "0788600002", "password": PW, "role": "Dentist"}, admin)
s, sec = call("POST", "/users", {"firstName": "Sara", "lastName": "Visit", "phoneNumber": "0788600003", "password": PW, "role": "Secretary"}, admin)
call("PUT", f"/dentists/{dentB['dentistId']}/head-dentist", {"isHeadDentist": True}, admin)
tokA = login("0788600001", PW)                                                          # login 2
tokB = login("0788600002", PW)                                                          # login 3 (head dentist)
tokS = login("0788600003", PW)                                                          # login 4
week = [{"dayOfWeek": d, "startTime": "08:00", "endTime": "20:00"} for d in
        ["Saturday", "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday"]]
call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30, "workingDays": week}, tokA)
call("PUT", "/dentists/me/working-hours", {"appointmentSlotMinutes": 30, "workingDays": week}, tokB)

s, guardian = call("POST", "/patients", {"firstName": "Omar", "lastName": "Visit", "phoneNumber": "0788600010", "password": PW,
                                         "dateOfBirth": "1985-03-01", "gender": "Male"}, tokS)
s, child = call("POST", "/patients", {"firstName": "Yara", "lastName": "Visit", "dateOfBirth": "2016-05-01", "gender": "Female",
                                      "guardianId": guardian["id"]}, tokS)
s, other = call("POST", "/patients", {"firstName": "Other", "lastName": "Visit", "phoneNumber": "0788600011",
                                      "dateOfBirth": "1990-01-01", "gender": "Male"}, tokS)
check("setup patients", (guardian.get("id") is not None, child.get("id") is not None, other.get("id") is not None), (True, True, True), child if not child.get("id") else "")
tokP = login("0788600010", PW)                                                          # login 5 (guardian patient)

TODAY = datetime.date.today().isoformat()
D3 = (datetime.date.today() + datetime.timedelta(days=3)).isoformat()
def book(patient_id, dentist, date, start, end):
    s, b = call("POST", "/appointments", {"patientId": patient_id, "dentistId": dentist["dentistId"], "date": date,
                                          "startTime": start, "endTime": end}, tokS)
    assert s == 201, (s, b); return b
apptToday = book(child["id"], dentA, TODAY, "10:00", "10:30")
apptFuture = book(child["id"], dentA, D3, "10:00", "10:30")
apptOfB = book(child["id"], dentB, TODAY, "11:00", "11:30")

# ---------- Services catalog ----------
s, b = call("GET", "/services", token=tokA)
check("dentist reads price list", (s, len(b) >= 6), (200, True))
filling = next(x for x in b if x["name"] == "Filling")
cleaning = next(x for x in b if x["name"] == "Dental Cleaning")
s, b = call("POST", "/services", {"name": "Test Crown Visit", "price": 200}, tokA)
check("dentist cannot add a service", s, 403)
s, crown = call("POST", "/services", {"name": "Test Crown Visit", "description": "test", "price": 200}, admin)
check("admin adds a service", (s, crown["isActive"]), (201, True))
s, b = call("POST", "/services", {"name": "test crown visit", "price": 1}, admin)
check("duplicate service name (any case)", s, 409)
s, b = call("GET", "/services", token=None)
check("price list needs sign-in", s, 401)

# ---------- Treatment plans ----------
s, plan = call("POST", "/treatment-plans", {"patientId": child["id"], "serviceId": crown["id"], "title": "  Crown tooth 36 ",
                                            "description": "Two visits", "estimatedCost": 0}, tokA)
check("create plan (cost from service, title trimmed)", (s, plan["status"], plan["estimatedCost"], plan["title"], plan["dentistName"]),
      (201, "Planned", 200.0, "Crown tooth 36", "Dana Visit"))
s, b = call("POST", "/treatment-plans", {"patientId": child["id"], "title": "X", "estimatedCost": 5}, tokS)
check("secretary cannot create a plan", s, 403)
s, otherPlan = call("POST", "/treatment-plans", {"patientId": other["id"], "title": "Cleaning plan", "estimatedCost": 30}, tokA)
s, b = call("GET", f"/treatment-plans?patientId={child['id']}", token=tokS)
check("secretary lists plans by patient", (s, [p["id"] for p in b["items"]]), (200, [plan["id"]]))

# ---------- Record a visit ----------
visit_body = {"patientId": child["id"], "appointmentId": apptToday["id"], "treatmentPlanId": plan["id"],
              "diagnosis": "Caries on 36", "medicalNotes": "Prepared for crown",
              "services": [{"serviceId": filling["id"], "toothNumber": " 36 "},
                           {"serviceId": cleaning["id"], "price": 20}]}
s, b = call("POST", "/treatments", visit_body, tokS)
check("secretary cannot record a visit", s, 403)
s, b = call("POST", "/treatments", dict(visit_body, appointmentId=apptOfB["id"]), tokA)
check("cannot record a visit on another dentist's appointment", s, 403)
s, b = call("POST", "/treatments", dict(visit_body, appointmentId=apptFuture["id"]), tokA)
check("cannot record a visit before the appointment day", s, 422)
s, b = call("POST", "/treatments", dict(visit_body, patientId=other["id"]), tokA)
check("appointment of another patient", s, 400)
s, b = call("POST", "/treatments", dict(visit_body, treatmentPlanId=otherPlan["id"], appointmentId=None), tokA)
check("plan of another patient", s, 400)
s, b = call("POST", "/treatments", dict(visit_body, services=[{"serviceId": 99999}]), tokA)
check("unknown service", s, 400)

s, visit = call("POST", "/treatments", visit_body, tokA)
check("record visit", (s, visit["dentistName"], visit["appointmentId"], visit["treatmentPlanTitle"]),
      (201, "Dana Visit", apptToday["id"], "Crown tooth 36"))
check("invoice from services (catalog 40 + typed 20)", (visit["invoiceTotal"], len(visit["services"])), (60.0, 2))
check("line keeps tooth number + price", sorted((x["serviceName"], x["price"], x["toothNumber"]) for x in visit["services"]),
      sorted([("Filling", 40.0, "36"), ("Dental Cleaning", 20.0, None)]))
s, b = call("GET", f"/appointments/{apptToday['id']}", token=tokS)
check("appointment marked Completed", b["status"], "Completed")
s, b = call("GET", f"/treatment-plans/{plan['id']}", token=tokA)
check("plan moved to InProgress", b["status"], "InProgress")
s, b = call("POST", "/treatments", visit_body, tokA)
check("one visit per appointment", s, 409)

s, walkin = call("POST", "/treatments", {"patientId": other["id"], "diagnosis": "Check-up only"}, tokB)
check("walk-in visit without services → no invoice", (s, walkin["invoiceId"], walkin["services"]), (201, None, []))

# ---------- Edit a visit ----------
s, b = call("PUT", f"/treatments/{walkin['id']}", {"diagnosis": "Check-up only (fixed by head)"}, tokB)
check("head dentist edits own walk-in", s, 200)
s, b = call("PUT", f"/treatments/{visit['id']}", {"diagnosis": "Caries on 36", "medicalNotes": "Head dentist note", "treatmentPlanId": plan["id"]}, tokB)
check("head dentist can edit another dentist's visit", (s, b["medicalNotes"]), (200, "Head dentist note"))
s, b = call("PUT", f"/treatments/{visit['id']}", {"diagnosis": "Deep caries 36", "medicalNotes": "Crown next visit", "treatmentPlanId": plan["id"]}, tokA)
check("author edits visit (invoice untouched)", (s, b["diagnosis"], b["invoiceTotal"]), (200, "Deep caries 36", 60.0))
s, b = call("PUT", f"/treatments/{visit['id']}", {"diagnosis": "Deep caries 36", "treatmentPlanId": otherPlan["id"]}, tokA)
check("cannot link visit to another patient's plan", s, 400)

# ---------- Lists + patient access ----------
s, b = call("GET", f"/treatments?patientId={child['id']}", token=tokS)
check("secretary lists visits by patient", (s, b["totalCount"], b["items"][0]["invoiceTotal"]), (200, 1, 60.0))
s, b = call("GET", f"/treatments?dentistId={dentB['dentistId']}&fromDate={TODAY}&toDate={TODAY}", token=tokA)
check("filter by dentist + today", [t["id"] for t in b["items"]], [walkin["id"]])
s, b = call("GET", "/treatments?fromDate=2026-01-10&toDate=2026-01-01", token=tokA)
check("reversed date range", s, 400)
s, b = call("GET", f"/treatments?treatmentPlanId={plan['id']}", token=tokA)
check("visits of a plan", [t["id"] for t in b["items"]], [visit["id"]])
s, b = call("GET", "/treatments/mine", token=tokP)
check("guardian sees dependent's visits only", (s, [t["id"] for t in b["items"]]), (200, [visit["id"]]))
s, b = call("GET", f"/treatments/{visit['id']}", token=tokP)
check("guardian opens dependent's visit", (s, len(b["services"])), (200, 2))
s, b = call("GET", f"/treatments/{walkin['id']}", token=tokP)
check("patient cannot open another patient's visit", s, 403)
s, b = call("GET", "/treatments", token=tokP)
check("patient cannot list all visits", s, 403)
s, b = call("GET", "/treatment-plans/mine", token=tokP)
check("guardian sees dependent's plans", [p["id"] for p in b["items"]], [plan["id"]])
s, b = call("GET", f"/treatment-plans/{otherPlan['id']}", token=tokP)
check("patient cannot open another patient's plan", s, 403)

# ---------- Plan status workflow ----------
s, b = call("PUT", f"/treatment-plans/{plan['id']}", {"title": "Crown tooth 36", "estimatedCost": 220, "status": "Planned"}, tokA)
check("cannot go back InProgress → Planned", s, 422)
s, b = call("PUT", f"/treatment-plans/{otherPlan['id']}", {"title": "Cleaning plan", "estimatedCost": 30, "status": "Cancelled"}, tokS)
check("secretary cannot edit plans", s, 403)
s, b = call("PUT", f"/treatment-plans/{plan['id']}", {"serviceId": crown["id"], "title": "Crown tooth 36", "estimatedCost": 220, "status": "Completed"}, tokB)
check("head dentist completes another dentist's plan", (s, b["status"], b["completedAt"] is not None, b["estimatedCost"]), (200, "Completed", True, 220.0))
s, b = call("PUT", f"/treatment-plans/{plan['id']}", {"title": "Reopen", "estimatedCost": 1, "status": "InProgress"}, tokA)
check("completed plan is closed", s, 422)
s, b = call("POST", "/treatments", {"patientId": child["id"], "treatmentPlanId": plan["id"], "diagnosis": "6-month check-up"}, tokA)
check("follow-up visit on a completed plan (plan stays Completed)", (s, b["treatmentPlanTitle"]), (201, "Crown tooth 36"))
s, b = call("GET", f"/treatment-plans/{plan['id']}", token=tokA)
check("plan still Completed after follow-up", b["status"], "Completed")
s, b = call("PUT", f"/treatment-plans/{otherPlan['id']}", {"title": "Cleaning plan", "estimatedCost": 30, "status": "Cancelled"}, tokA)
s, b = call("POST", "/treatments", {"patientId": other["id"], "treatmentPlanId": otherPlan["id"]}, tokA)
check("no visits on a cancelled plan", s, 422)

# ---------- Inactive service + archived patient ----------
s, b = call("PUT", f"/services/{crown['id']}", {"name": "Test Crown Visit", "price": 250, "isActive": False}, admin)
check("admin turns service off + new price", (s, b["isActive"], b["price"]), (200, False, 250.0))
s, b = call("GET", "/services", token=tokA)
check("inactive service hidden from picker", crown["id"] in [x["id"] for x in b], False)
s, b = call("GET", "/services?includeInactive=true", token=admin)
check("admin sees inactive with includeInactive", crown["id"] in [x["id"] for x in b], True)
s, b = call("POST", "/treatments", {"patientId": other["id"], "services": [{"serviceId": crown["id"]}]}, tokA)
check("inactive service cannot be billed", s, 400)
s, b = call("GET", f"/treatments/{visit['id']}", token=tokA)
check("old invoice keeps its prices", b["invoiceTotal"], 60.0)

s, b = call("POST", f"/patients/{other['id']}/archive", {"reason": "Moved away"}, tokS)
s, b = call("POST", "/treatments", {"patientId": other["id"], "diagnosis": "x"}, tokA)
check("no visit for an archived patient", s, 422)
s, b = call("POST", "/treatment-plans", {"patientId": other["id"], "title": "x", "estimatedCost": 1}, tokA)
check("no plan for an archived patient", s, 422)
s, b = call("GET", f"/treatments?patientId={other['id']}", token=tokA)
check("archived patient's history is still readable", b["totalCount"], 1)

print(f"\n{sum(results)}/{len(results)} passed")
print("IDS", json.dumps({"users": [dentA["id"], dentB["id"], sec["id"]], "patients": [guardian["id"], child["id"], other["id"]],
                          "service": crown["id"]}))
