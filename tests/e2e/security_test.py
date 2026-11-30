"""Security checks (localhost only): CORS for the front end, security headers, forged/tampered JWTs.
Usage: security_test.py <devsettings>. 1 login. Never prints passwords or tokens."""
import base64, hashlib, hmac, json, secrets, sys, urllib.request, urllib.error

ROOT = "http://localhost:5009"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
results = []
FRONT_END = "http://localhost:5500"

def call(method, path, headers=None, body=None):
    req = urllib.request.Request(ROOT + path, data=json.dumps(body).encode() if body is not None else None, method=method)
    req.add_header("Content-Type", "application/json")
    for key, value in (headers or {}).items():
        req.add_header(key, value)
    try:
        with urllib.request.urlopen(req) as r:
            raw = r.read(); return r.status, r.headers, (json.loads(raw) if raw and r.headers.get_content_type() == "application/json" else None)
    except urllib.error.HTTPError as e:
        return e.code, e.headers, None

def check(name, got, expected, extra=""):
    ok = got == expected; results.append(ok)
    print(f"{'PASS' if ok else 'FAIL'}  {name}: {got} (expected {expected}) {extra}")

def b64url(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).rstrip(b"=").decode()

# ---------- CORS ----------
preflight = {"Origin": FRONT_END, "Access-Control-Request-Method": "GET", "Access-Control-Request-Headers": "authorization,content-type"}
s, h, _ = call("OPTIONS", "/api/v1/patients", preflight)
check("preflight from the front end is allowed (no token needed)",
      (s in (200, 204), h.get("Access-Control-Allow-Origin"), "authorization" in (h.get("Access-Control-Allow-Headers") or "").lower()),
      (True, FRONT_END, True))
s, h, _ = call("OPTIONS", "/api/v1/patients", dict(preflight, Origin="http://evil.example"))
check("preflight from an unknown site gets no CORS permission", h.get("Access-Control-Allow-Origin"), None)
s, h, _ = call("GET", "/api/v1/schedule", {"Origin": FRONT_END})
check("front end may read the version header", (h.get("Access-Control-Allow-Origin"), "api-supported-versions" in (h.get("Access-Control-Expose-Headers") or "")),
      (FRONT_END, True))
check("no credentials/cookies allowed", h.get("Access-Control-Allow-Credentials"), None)

# ---------- Security headers ----------
s, h, _ = call("GET", "/api/v1/schedule")
check("security headers on API responses",
      (h.get("X-Content-Type-Options"), h.get("X-Frame-Options"), h.get("Referrer-Policy"), h.get("Content-Security-Policy"), h.get("Cache-Control")),
      ("nosniff", "DENY", "no-referrer", "default-src 'none'; frame-ancestors 'none'", "no-store"))
check("server software not advertised", h.get("Server"), None)
s, h, _ = call("GET", "/api/v1/patients")
check("headers also on error responses (401)", (s, h.get("X-Content-Type-Options"), h.get("X-Frame-Options")), (401, "nosniff", "DENY"))
s, h, _ = call("GET", "/swagger/index.html")
check("Swagger page (development) can still load its scripts", (s, h.get("Content-Security-Policy")), (200, None))

# ---------- Forged and tampered tokens ----------
s, h, body = call("POST", "/api/v1/auth/login", body={"phoneNumber": seed["PhoneNumber"], "password": seed["Password"]})
real_token = body["accessToken"]
header_b64, payload_b64, signature_b64 = real_token.split(".")
payload = json.loads(base64.urlsafe_b64decode(payload_b64 + "=" * (-len(payload_b64) % 4)))

s, _, _ = call("GET", "/api/v1/users", {"Authorization": "Bearer " + real_token})
check("real admin token works", s, 200)

unsigned = f'{b64url(json.dumps({"alg": "none", "typ": "JWT"}).encode())}.{payload_b64}.'
s, _, _ = call("GET", "/api/v1/users", {"Authorization": "Bearer " + unsigned})
check("unsigned token (alg none) refused", s, 401)

foreign_header = b64url(json.dumps({"alg": "HS256", "typ": "JWT"}).encode())
foreign_signature = b64url(hmac.new(secrets.token_bytes(48), f"{foreign_header}.{payload_b64}".encode(), hashlib.sha256).digest())
s, _, _ = call("GET", "/api/v1/users", {"Authorization": f"Bearer {foreign_header}.{payload_b64}.{foreign_signature}"})
check("token signed with another key refused", s, 401)

tampered_payload = b64url(json.dumps(dict(payload, sub="999999")).encode())
s, _, _ = call("GET", "/api/v1/users", {"Authorization": f"Bearer {header_b64}.{tampered_payload}.{signature_b64}"})
check("token with a changed payload refused", s, 401)

expired_payload = b64url(json.dumps(dict(payload, exp=payload["iat"] if "iat" in payload else 1)).encode())
s, _, _ = call("GET", "/api/v1/users", {"Authorization": f"Bearer {header_b64}.{expired_payload}.{signature_b64}"})
check("token with a changed expiry refused", s, 401)
print(f"\n{sum(results)}/{len(results)} passed")
