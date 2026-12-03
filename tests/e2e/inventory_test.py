"""Inventory, stock movements and purchase orders end-to-end test (localhost only).
Test phones 0788600xxx, test item names start with 'ZTest '. 3 logins. Never prints passwords."""
import json, sys, datetime, urllib.request, urllib.error

BASE = "http://localhost:5009/api/v1"
seed = json.load(open(sys.argv[1], encoding="utf-8-sig"))["SeedAdmin"]
results = []
PW = "Stock#2026x"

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

adminLogin = login(seed["PhoneNumber"], seed["Password"]); admin = adminLogin["accessToken"]
s, dent = call("POST", "/users", {"firstName": "Dana", "lastName": "Stock", "phoneNumber": "0788600001", "password": PW, "role": "Dentist"}, admin)
s, sec = call("POST", "/users", {"firstName": "Sara", "lastName": "Stock", "phoneNumber": "0788600003", "password": PW, "role": "Secretary"}, admin)
tokD = login("0788600001", PW)["accessToken"]
tokS = login("0788600003", PW)["accessToken"]

# ---------- Items ----------
s, gloves = call("POST", "/inventory", {"name": " ZTest Gloves ", "unit": "box", "quantity": 20, "minimumQuantity": 5, "price": 4.5}, tokS)
check("create item with opening stock", (s, gloves["name"], gloves["quantity"], gloves["isLowStock"], gloves["isActive"]), (201, "ZTest Gloves", 20, False, True))
s, b = call("GET", f"/inventory/movements?inventoryItemId={gloves['id']}", token=tokS)
check("opening stock is the first history row", [(m["movementType"], m["quantityChange"], m["quantityAfter"], m["reason"]) for m in b["items"]],
      [("Adjustment", 20, 20, "Opening stock")])
s, comp = call("POST", "/inventory", {"name": "ZTest Composite", "unit": "tube", "quantity": 0, "minimumQuantity": 2, "price": 12}, admin)
check("item with 0 stock has no history and is low", (s, comp["isLowStock"]), (201, True))
s, b = call("GET", f"/inventory/movements?inventoryItemId={comp['id']}", token=tokS)
check("no history for 0 opening stock", b["totalCount"], 0)
s, b = call("POST", "/inventory", {"name": "ztest gloves", "quantity": 1, "minimumQuantity": 0, "price": 1}, tokS)
check("duplicate item name", s, 409)
s, dentItem = call("POST", "/inventory", {"name": "ZTest Dentist Item", "unit": "pack", "quantity": 3, "minimumQuantity": 1, "price": 2}, tokD)
check("dentist adds an item", (s, dentItem["quantity"]), (201, 3))
s, b = call("PUT", f"/inventory/{dentItem['id']}", {"name": "ZTest Dentist Item 2", "unit": "box", "minimumQuantity": 2, "price": 3, "isActive": True}, tokD)
check("dentist edits an item (quantity untouched)", (s, b["name"], b["minimumQuantity"], b["quantity"]), (200, "ZTest Dentist Item 2", 2, 3))
s, b = call("PUT", f"/inventory/{dentItem['id']}", {"name": "ZTest Dentist Item 2", "unit": "box", "minimumQuantity": 2, "price": 3, "isActive": False}, tokD)
check("dentist archives an item", (s, b["isActive"]), (200, False))
s, b = call("GET", "/inventory?searchTerm=ztest%20dentist&includeInactive=true", token=tokD)
check("dentist sees the archive", [(i["name"], i["isActive"]) for i in b["items"]], [("ZTest Dentist Item 2", False)])
s, b = call("PUT", f"/inventory/{dentItem['id']}", {"name": "ZTest Dentist Item 2", "unit": "box", "minimumQuantity": 2, "price": 3, "isActive": True}, tokD)
check("dentist restores it", (s, b["isActive"]), (200, True))
s, b = call("PUT", f"/inventory/{dentItem['id']}", {"name": "ZTest Dentist Item 2", "unit": "box", "minimumQuantity": 2, "price": 3, "isActive": False}, tokD)
check("dentist archives it again", b["isActive"], False)

# ---------- Adjustments ----------
s, b = call("POST", f"/inventory/{gloves['id']}/adjustments", {"movementType": "Usage", "change": -3, "reason": "Root canal"}, tokD)
check("dentist records usage", (s, b["quantity"]), (200, 17))
s, b = call("POST", f"/inventory/{gloves['id']}/adjustments", {"movementType": "Adjustment", "change": 5, "reason": "count"}, tokD)
check("dentist can also do stock counts", (s, b["quantity"]), (200, 22))
s, b = call("POST", f"/inventory/{gloves['id']}/adjustments", {"movementType": "Usage", "change": 3}, tokS)
check("usage must be negative", s, 400)
s, b = call("POST", f"/inventory/{gloves['id']}/adjustments", {"movementType": "Usage", "change": 0}, tokS)
check("change 0 refused", s, 400)
s, b = call("POST", f"/inventory/{gloves['id']}/adjustments", {"movementType": "Damaged", "change": -2}, tokS)
check("damaged needs a reason", s, 400)
s, b = call("POST", f"/inventory/{gloves['id']}/adjustments", {"movementType": "PurchaseReceived", "change": 10, "reason": "x"}, tokS)
check("cannot type PurchaseReceived by hand", s, 400)
s, b = call("POST", f"/inventory/{gloves['id']}/adjustments", {"movementType": "Usage", "change": -100}, tokS)
check("stock never below zero", s, 422, b and b.get("detail"))
s, b = call("POST", f"/inventory/{gloves['id']}/adjustments", {"movementType": "Damaged", "change": -2, "reason": "Torn box"}, tokD)
s, b = call("POST", f"/inventory/{gloves['id']}/adjustments", {"movementType": "Adjustment", "change": -16, "reason": "Stock count"}, tokS)
check("adjust down to low stock", (s, b["quantity"], b["isLowStock"]), (200, 4, True))

s, b = call("GET", f"/inventory/movements?inventoryItemId={gloves['id']}", token=tokS)
check("history newest first with who did it", [(m["movementType"], m["quantityChange"], m["quantityAfter"]) for m in b["items"]],
      [("Adjustment", -16, 4), ("Damaged", -2, 20), ("Adjustment", 5, 22), ("Usage", -3, 17), ("Adjustment", 20, 20)])
check("history shows who", [m["performedByName"] for m in b["items"]][:3], ["Sara Stock", "Dana Stock", "Dana Stock"])
s, b = call("GET", f"/inventory/movements?movementType=Usage&performedByUserId={dent['id']}", token=admin)
check("filter usage by dentist", [m["quantityChange"] for m in b["items"]], [-3])

s, b = call("GET", "/inventory?lowStockOnly=true&searchTerm=ztest", token=tokD)
check("low-stock list", sorted(i["name"] for i in b["items"]), ["ZTest Composite", "ZTest Gloves"])

s, b = call("PUT", f"/inventory/{gloves['id']}", {"name": "ZTest Gloves", "unit": "box", "minimumQuantity": 3, "price": 5, "quantity": 999}, tokS)
check("edit never changes quantity", (s, b["quantity"], b["minimumQuantity"], b["isLowStock"]), (200, 4, 3, False))

# ---------- Purchase orders ----------
s, b = call("POST", "/purchase-orders", {"items": []}, tokS)
check("order needs lines", s, 400)
s, b = call("POST", "/purchase-orders", {"items": [{"inventoryItemId": gloves["id"], "quantity": 1}, {"inventoryItemId": gloves["id"], "quantity": 2}]}, tokS)
check("one line per item", s, 400)
s, dentDraft = call("POST", "/purchase-orders", {"notes": "Gloves almost finished, please order", "items": [{"inventoryItemId": gloves["id"], "quantity": 20}]}, tokD)
check("dentist writes a draft with a note for the secretary", (s, dentDraft["status"], dentDraft["createdByName"], dentDraft["notes"]),
      (201, "Draft", "Dana Stock", "Gloves almost finished, please order"))
s, b = call("POST", f"/purchase-orders/{dentDraft['id']}/status", {"newStatus": "Submitted"}, tokD)
check("dentist cannot submit", s, 403)
s, b = call("GET", "/purchase-orders?status=Draft", token=tokS)
check("secretary sees the dentist's request", dentDraft["id"] in [o["id"] for o in b["items"]], True)
s, b = call("PUT", f"/purchase-orders/{dentDraft['id']}", {"notes": "Ordered by phone", "items": [{"inventoryItemId": gloves["id"], "quantity": 25}]}, tokS)
check("secretary edits the dentist's draft", (s, b["items"][0]["quantity"]), (200, 25))
call("POST", f"/purchase-orders/{dentDraft['id']}/status", {"newStatus": "Cancelled"}, tokS)
s, order = call("POST", "/purchase-orders", {"notes": " restock ", "items": [{"inventoryItemId": gloves["id"], "quantity": 10},
                                                                          {"inventoryItemId": comp["id"], "quantity": 4, "unitPrice": 11}]}, tokS)
check("create draft order (price defaults to item price)", (s, order["status"], order["totalCost"], order["notes"], order["createdByName"]),
      (201, "Draft", 10 * 5 + 4 * 11, "restock", "Sara Stock"))
check("order number format", order["orderNumber"].startswith("PO-" + datetime.date.today().strftime("%Y%m%d") + "-"), True, order["orderNumber"])

s, b = call("PUT", f"/purchase-orders/{order['id']}", {"notes": "restock v2", "items": [{"inventoryItemId": gloves["id"], "quantity": 12, "unitPrice": 4}]}, tokS)
check("edit draft replaces lines", (s, len(b["items"]), b["totalCost"]), (200, 1, 48.0))
s, b = call("PUT", f"/purchase-orders/{order['id']}", {"items": [{"inventoryItemId": gloves["id"], "quantity": 1}]}, tokD)
check("dentist cannot edit someone else's order", s, 403)
s, b = call("POST", f"/purchase-orders/{order['id']}/status", {"newStatus": "Received"}, tokS)
check("deliveries are not a status change", s, 400)
s, b = call("POST", f"/purchase-orders/{order['id']}/receive", {"mode": "Full"}, tokS)
check("cannot receive a draft", s, 422)
s, b = call("POST", f"/purchase-orders/{order['id']}/status", {"newStatus": "Submitted"}, tokS)
check("submit", (s, b["status"]), (200, "Submitted"))
s, b = call("PUT", f"/purchase-orders/{order['id']}", {"items": [{"inventoryItemId": gloves["id"], "quantity": 1}]}, tokS)
check("submitted order cannot be edited", s, 422)
s, b = call("POST", f"/purchase-orders/{order['id']}/status", {"newStatus": "Ordered"}, tokS)
check("secretary cannot approve", s, 403)
s, b = call("POST", f"/purchase-orders/{order['id']}/status", {"newStatus": "Draft"}, tokS)
check("send back to draft", b["status"], "Draft")
s, b = call("PUT", f"/purchase-orders/{order['id']}", {"items": [{"inventoryItemId": gloves["id"], "quantity": 12, "unitPrice": 4},
                                                              {"inventoryItemId": comp["id"], "quantity": 4}]}, tokS)
call("POST", f"/purchase-orders/{order['id']}/status", {"newStatus": "Submitted"}, tokS)
s, b = call("POST", f"/purchase-orders/{order['id']}/status", {"newStatus": "Ordered"}, admin)
check("admin approves → Ordered", (s, b["status"]), (200, "Ordered"))
s, b = call("GET", f"/inventory/{gloves['id']}", token=tokS)
check("stock unchanged until received", b["quantity"], 4)
s, b = call("GET", f"/purchase-orders/{order['id']}", token=tokS)
gl = next(i for i in b["items"] if i["inventoryItemName"] == "ZTest Gloves")
cl = next(i for i in b["items"] if i["inventoryItemName"] == "ZTest Composite")

# Partial delivery: 5 gloves of 12, composite not available yet
s, b = call("POST", f"/purchase-orders/{order['id']}/receive", {"mode": "Partial", "lines": [{"purchaseOrderItemId": gl["id"], "receivedQuantity": 5},
            {"purchaseOrderItemId": cl["id"], "receivedQuantity": 0}], "notes": "Composite out of stock at supplier"}, tokD)
check("dentist cannot receive deliveries", s, 403)
s, b = call("POST", f"/purchase-orders/{order['id']}/receive", {"mode": "Partial", "lines": [{"purchaseOrderItemId": gl["id"], "receivedQuantity": 5},
            {"purchaseOrderItemId": cl["id"], "receivedQuantity": 0}], "notes": "Composite out of stock at supplier"}, tokS)
lines = {i["inventoryItemName"]: (i["receivedQuantity"], i["remainingQuantity"]) for i in b["items"]}
check("partial delivery → PartiallyReceived", (s, b["status"], b["receivedAt"], b["receivedCost"]), (200, "PartiallyReceived", None, 20.0))
check("received / remaining per line", lines, {"ZTest Gloves": (5, 7), "ZTest Composite": (0, 4)})
s, b = call("GET", f"/inventory/{gloves['id']}", token=tokS)
check("only arrived quantity added + last purchase price", (b["quantity"], b["price"]), (9, 4.0))
s, b = call("POST", f"/purchase-orders/{order['id']}/receive", {"mode": "Partial", "lines": [{"purchaseOrderItemId": gl["id"], "receivedQuantity": 8}]}, tokS)
check("cannot receive more than still expected", s, 422, b and b.get("detail"))
s, b = call("POST", f"/purchase-orders/{order['id']}/receive", {"mode": "Partial", "lines": [{"purchaseOrderItemId": 999999, "receivedQuantity": 1}]}, tokS)
check("unknown line", s, 400)
s, b = call("POST", f"/purchase-orders/{order['id']}/receive", {"mode": "Partial", "lines": []}, tokS)
check("partial with nothing typed", s, 400)
s, b = call("POST", f"/purchase-orders/{order['id']}/status", {"newStatus": "Cancelled"}, tokS)
check("partly received order cannot be cancelled", s, 422)

# The rest arrives: Full receives everything still expected
s, b = call("POST", f"/purchase-orders/{order['id']}/receive", {"mode": "Full"}, tokS)
check("full delivery of the rest → Received", (s, b["status"], b["receivedAt"] is not None, b["receivedCost"], b["totalCost"]), (200, "Received", True, 96.0, 96.0))
s, b = call("GET", f"/inventory/{gloves['id']}", token=tokS)
check("gloves after both deliveries", b["quantity"], 16)
s, b = call("GET", f"/inventory/{comp['id']}", token=tokS)
check("composite arrived in the second delivery", (b["quantity"], b["isLowStock"]), (4, False))
s, b = call("GET", f"/inventory/movements?movementType=PurchaseReceived", token=tokS)
rows = [m for m in b["items"] if m["inventoryItemName"].startswith("ZTest")]
check("one history row per arrived line per delivery", sorted((m["inventoryItemName"], m["quantityChange"], m["purchaseOrderId"]) for m in rows),
      sorted([("ZTest Composite", 4, order["id"]), ("ZTest Gloves", 5, order["id"]), ("ZTest Gloves", 7, order["id"])]))
check("delivery note kept on history", any("Composite out of stock" in (m["reason"] or "") for m in rows), True)
s, b = call("POST", f"/purchase-orders/{order['id']}/receive", {"mode": "Full"}, tokS)
check("cannot receive twice", s, 422)
s, b = call("POST", f"/purchase-orders/{order['id']}/status", {"newStatus": "Cancelled"}, admin)
check("received order is final", s, 422)

# Close early: part arrives, the rest is not available
s, order3 = call("POST", "/purchase-orders", {"items": [{"inventoryItemId": comp["id"], "quantity": 10}]}, tokS)
call("POST", f"/purchase-orders/{order3['id']}/status", {"newStatus": "Submitted"}, tokS)
call("POST", f"/purchase-orders/{order3['id']}/status", {"newStatus": "Ordered"}, admin)
s, b = call("POST", f"/purchase-orders/{order3['id']}/receive", {"mode": "Partial", "lines": [], "closeRemaining": True}, tokS)
check("closing with nothing received → cancel instead", s, 422)
c3 = order3["items"][0]["id"]
s, b = call("POST", f"/purchase-orders/{order3['id']}/receive", {"mode": "Partial", "lines": [{"purchaseOrderItemId": c3, "receivedQuantity": 6}],
            "closeRemaining": True, "notes": "Supplier has no more"}, tokS)
check("partial + close → Received with 4 never delivered", (s, b["status"], b["items"][0]["receivedQuantity"], b["items"][0]["remainingQuantity"]),
      (200, "Received", 6, 4))
s, b = call("GET", f"/inventory/{comp['id']}", token=tokS)
check("only the 6 that arrived were added", b["quantity"], 10)

s, order2 = call("POST", "/purchase-orders", {"items": [{"inventoryItemId": comp["id"], "quantity": 1}]}, tokS)
s, b = call("POST", f"/purchase-orders/{order2['id']}/status", {"newStatus": "Cancelled"}, tokS)
check("cancel a draft", b["status"], "Cancelled")
s, b = call("GET", "/purchase-orders?status=Received", token=tokS)
check("filter orders by status", order["id"] in [o["id"] for o in b["items"]] and order2["id"] not in [o["id"] for o in b["items"]], True)
s, b = call("GET", f"/purchase-orders?searchTerm={order['orderNumber']}", token=admin)
check("search by order number", [o["id"] for o in b["items"]], [order["id"]])

# ---------- Archive ----------
s, b = call("PUT", f"/inventory/{comp['id']}", {"name": "ZTest Composite", "minimumQuantity": 2, "price": 11, "isActive": False}, tokS)
check("archive item", (s, b["isActive"]), (200, False))
s, b = call("GET", "/inventory?searchTerm=ztest", token=tokS)
check("archived item hidden by default", [i["name"] for i in b["items"]], ["ZTest Gloves"])
s, b = call("GET", "/inventory?searchTerm=ztest&includeInactive=true", token=tokS)
check("archive visible with includeInactive (gloves + 2 archived)", len(b["items"]), 3)
s, b = call("POST", "/purchase-orders", {"items": [{"inventoryItemId": comp["id"], "quantity": 1}]}, tokS)
check("archived item cannot be ordered", s, 400)
s, b = call("GET", "/inventory", token=None)
check("inventory needs sign-in", s, 401)

print(f"\n{sum(results)}/{len(results)} passed")
