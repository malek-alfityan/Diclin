"""Creates the staff the older appointment suites expect (localhost only), through the API instead of SQL:
0788300001 = dentist A, 0788300002 = head dentist B, 0788300003 = secretary, all with the seeded admin's password.
Writes their dentist ids to staff_ids.json next to this file. Never prints passwords."""
import json, os, sys, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]

def call(method, path, body=None, token=None):
    req = urllib.request.Request(BASE + path, data=json.dumps(body).encode() if body is not None else None, method=method)
    req.add_header("Content-Type", "application/json")
    if token: req.add_header("Authorization", "Bearer " + token)
    try:
        with urllib.request.urlopen(req) as r:
            raw = r.read(); return r.status, (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as e:
        raw = e.read(); return e.code, (json.loads(raw) if raw else None)

s, b = call("POST", "/auth/login", {"phoneNumber": seed["PhoneNumber"], "password": seed["Password"]}); admin = b["accessToken"]
s, a = call("POST", "/users", {"firstName": "Amal", "lastName": "Test", "phoneNumber": "0788300001", "password": seed["Password"], "role": "Dentist"}, admin)
s, h = call("POST", "/users", {"firstName": "Hadi", "lastName": "Head", "phoneNumber": "0788300002", "password": seed["Password"], "role": "Dentist"}, admin)
s, sec = call("POST", "/users", {"firstName": "Salma", "lastName": "Desk", "phoneNumber": "0788300003", "password": seed["Password"], "role": "Secretary"}, admin)
assert a.get("dentistId") and h.get("dentistId") and sec.get("id"), (a, h, sec)
call("PUT", f"/dentists/{h['dentistId']}/head-dentist", {"isHeadDentist": True}, admin)
json.dump({"A": a["dentistId"], "B": h["dentistId"]}, open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "staff_ids.json"), "w"))
print("PREP OK", a["dentistId"], h["dentistId"])
