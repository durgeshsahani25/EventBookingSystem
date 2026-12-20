"""Real integration assertions against the running ASP.NET Core + SQL Server API."""
from concurrent.futures import ThreadPoolExecutor
import uuid
from api_client import *

health = expect(call("GET", "/api/health"), 200)
assert health["database"] == "SQL Server"

organizer, other, customer, second = (register(role) for role in ["Organizer", "Organizer", "Customer", "Customer"])
org, outsider, a, b = map(token, (organizer, other, customer, second))
assert expect(call("GET", "/api/auth/me", org), 200)["role"] == "Organizer"
assert expect(call("POST", "/api/auth/login", body={"email":customer["user"]["email"],"password":"TestPassword!123456"}), 200)["user"]["id"] == customer["user"]["id"]
assert call("GET", "/api/auth/me")[0] == 401
assert call("POST", "/api/auth/register", body={"name":"No access","email":"deny-"+uuid.uuid4().hex+"@example.invalid","password":"TestPassword!123456","role":"Organizer","registrationCode":REGISTRATION_CODE,"organizerCode":"wrong"})[0] == 403
assert call("POST", "/api/events", a, {"title":"Forbidden","venue":"Mumbai","startsAt":future(),"capacity":5})[0] == 403

# All test events are marked benchmark when email is configured, avoiding synthetic mail.
e = create_event(org, capacity=4, benchmark=health["emailConfigured"], title="Integration test")
eid = e["id"]
assert update(outsider, eid, 1, title="Not mine")[0] == 403
assert call("GET", f"/api/events/{eid}/bookings", outsider)[0] == 403
assert book(org, eid)[0] == 403
if not health["emailConfigured"]:
    assert book(a, eid, baseline=True)[0] == 403
key = uuid.uuid4().hex
original = expect(book(a, eid, 2, key), 201)["booking"]
replay = expect(book(a, eid, 2, key), 200)["booking"]
assert original["id"] == replay["id"]
assert book(a, eid, 1, key)[0] == 409
expect(book(a, eid), 201)
expect(book(b, eid), 201)
assert expect(call("GET", f"/api/events/{eid}"), 200)["event"]["sold"] == 4
assert book(b, eid)[1]["error"]["code"] == "TICKETS_UNAVAILABLE"
assert update(org, eid, 1, capacity=3)[0] == 409
changed = expect(update(org, eid, 1, venue="Updated venue"), 200)
assert changed["event"]["version"] == 2
assert update(org, eid, 1, venue="Stale")[0] == 409
assert expect(update(org, eid, 2, venue="Updated venue"), 200)["changed"] is False
jobs = expect(call("GET", "/api/jobs", org), 200)["jobs"]
specific = [j for j in jobs if j["eventId"] == eid]
assert sum(j["type"] == "BookingConfirmation" for j in specific) == 3
assert sum(j["type"] == "EventUpdate" for j in specific) == 2
assert all(j["state"] == ("Suppressed" if health["emailConfigured"] else "Pending") for j in specific)
assert len([j for j in expect(call("GET", "/api/jobs", a), 200)["jobs"] if j["eventId"] == eid and j["type"]=="EventUpdate"]) == 1

race = create_event(org, capacity=5, benchmark=True, title="Oversell test")
with ThreadPoolExecutor(max_workers=30) as pool:
    results = list(pool.map(lambda i: book(a if i % 2 else b, race["id"]), range(30)))
assert sum(status == 201 for status, _ in results) == 5, results
assert sum(status == 409 and data["error"]["code"] == "TICKETS_UNAVAILABLE" for status, data in results) == 25, results
assert expect(call("GET", f"/api/events/{race['id']}"), 200)["event"]["sold"] == 5

same = create_event(org, capacity=10, benchmark=True, title="Concurrent idempotency test")
same_key = uuid.uuid4().hex
with ThreadPoolExecutor(max_workers=10) as pool:
    results = list(pool.map(lambda _: book(a, same["id"], 2, same_key), range(10)))
assert sum(s == 201 for s, _ in results) == 1, results
assert sum(s == 200 for s, _ in results) == 9, results
assert expect(call("GET", f"/api/events/{same['id']}"), 200)["event"]["sold"] == 2

cancel = create_event(org, capacity=5, benchmark=True)
expect(book(a, cancel["id"]), 201)
expect(update(org, cancel["id"], 1, status="Cancelled"), 200)
assert book(b, cancel["id"])[0] == 409
assert update(org, cancel["id"], 2, status="Open")[0] == 400
print("PASS: SQL Server health, JWT authentication, invitation/role/ownership, idempotency, event versioning, distinct notification jobs, cancellation")
print("PASS: 30 simultaneous requests for five tickets -> 5 bookings, 25 unavailable, sold=5")
print("PASS: 10 simultaneous identical-key requests -> 1 booking, 9 replays, sold=2")
print("Email delivery not tested by these HTTP assertions: job persistence/suppression only.")
