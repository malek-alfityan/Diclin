"""Phase 4 end-to-end auth test against the local API (localhost only). Never prints the password."""
import json, sys, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1/auth"
settings_path = sys.argv[1]
seed = json.load(open(settings_path, encoding="utf-8-sig"))["SeedAdmin"]
phone, password = seed["PhoneNumber"], seed["Password"]

def call(method, path, body=None, token=None):
    data = json.dumps(body).encode() if body is not None else None
    req = urllib.request.Request(BASE + path, data=data, method=method)
    req.add_header("Content-Type", "application/json")
    if token:
        req.add_header("Authorization", "Bearer " + token)
    try:
        with urllib.request.urlopen(req) as r:
            raw = r.read()
            return r.status, (json.loads(raw) if raw else None)
    except urllib.error.HTTPError as e:
        raw = e.read()
        return e.code, (json.loads(raw) if raw else None)

results = []
def check(name, got, expected, extra=""):
    ok = got == expected
    results.append(ok)
    print(f"{'PASS' if ok else 'FAIL'}  {name}: HTTP {got} (expected {expected}) {extra}")

s, b = call("POST", "/login", {"phoneNumber": phone, "password": "Wrong#Pass1"})
check("wrong password", s, 401, b and b.get("detail"))

s, b = call("POST", "/login", {"phoneNumber": "07", "password": ""})
check("invalid login input", s, 400, b and list((b.get("errors") or {}).keys()))

s, login = call("POST", "/login", {"phoneNumber": phone, "password": password})
check("login", s, 200, f"role={login['user']['role']} accessTokenLen={len(login['accessToken'])}")

s, b = call("GET", "/me", token=login["accessToken"])
check("me with token", s, 200, b and f"userId={b['userId']} name={b['fullName']}")

s, b = call("GET", "/me")
check("me without token", s, 401, b and b.get("errorCode"))

s, b = call("GET", "/me", token=login["accessToken"][:-4] + "abcd")
check("me with tampered token", s, 401)

s, refreshed = call("POST", "/refresh", {"refreshToken": login["refreshToken"]})
check("refresh", s, 200, "new refresh token differs: " + str(refreshed["refreshToken"] != login["refreshToken"]))

s, b = call("POST", "/refresh", {"refreshToken": login["refreshToken"]})
check("reuse old refresh token", s, 401, b and b.get("detail"))

s, b = call("POST", "/refresh", {"refreshToken": refreshed["refreshToken"]})
check("newest token revoked after reuse", s, 401)

s, login2 = call("POST", "/login", {"phoneNumber": phone, "password": password})
check("login again", s, 200)

s, b = call("POST", "/change-password",
            {"currentPassword": "Wrong#Pass1", "newPassword": "Abcdef#123", "confirmPassword": "Abcdef#123"},
            token=login2["accessToken"])
check("change password with wrong current", s, 400, b and b.get("errors"))

s, b = call("POST", "/logout", {"refreshToken": login2["refreshToken"]})
check("logout", s, 204)

s, b = call("POST", "/refresh", {"refreshToken": login2["refreshToken"]})
check("refresh after logout", s, 401)

# Rate limit: login allows 5/min per IP; 4 used above (wrong, invalid, login, login again)
s, b = call("POST", "/login", {"phoneNumber": phone, "password": "Wrong#Pass1"})
check("5th login attempt still allowed", s, 401)
s, b = call("POST", "/login", {"phoneNumber": phone, "password": password})
check("6th login attempt blocked", s, 429, b and b.get("errorCode"))

print(f"\n{sum(results)}/{len(results)} passed")
