"""Tiny HTTP client shared by the demo, smoke tests and load experiment."""
import json
import os
import urllib.error
import urllib.request
import uuid
from datetime import datetime, timedelta, timezone

BASE_URL = os.getenv("BASE_URL", "http://localhost:5080").rstrip("/")
REGISTRATION_CODE = os.getenv("REGISTRATION_CODE", "local-registration")
ORGANIZER_CODE = os.getenv("ORGANIZER_CODE", "local-organizer")

# The API resides on a local or explicitly supplied host. Respect system proxy
# preferences; never send tokens to another host via redirects.
class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None

def call(method, path, token=None, body=None, headers=None, timeout=30):
    extra = {"Accept": "application/json", **(headers or {})}
    if token:
        extra["Authorization"] = "Bearer " + token
    data = None
    if body is not None:
        data = json.dumps(body).encode()
        extra["Content-Type"] = "application/json"
    request = urllib.request.Request(BASE_URL + path, data=data, method=method, headers=extra)
    opener = urllib.request.build_opener(NoRedirect())
    try:
        response = opener.open(request, timeout=timeout)
    except urllib.error.HTTPError as error:
        response = error
    with response:
        raw = response.read()
        try:
            return response.code, json.loads(raw) if raw else {}
        except (ValueError, UnicodeDecodeError):
            return response.code, {"error": {"code": "NON_JSON"}}

def expect(response, status):
    actual, data = response
    if actual != status:
        raise AssertionError(f"Expected HTTP {status}, got {actual}: {data}")
    return data

def register(role, actual_email=None):
    tag = uuid.uuid4().hex
    body = {
        "name": f"{role} {tag[:8]}",
        "email": actual_email or f"{role.lower()}-{tag}@example.invalid",
        "password": "TestPassword!123456",
        "role": role,
        "registrationCode": REGISTRATION_CODE
    }
    if role == "Organizer":
        body["organizerCode"] = ORGANIZER_CODE
    return expect(call("POST", "/api/auth/register", body=body), 201)

def future():
    return (datetime.now(timezone.utc) + timedelta(days=30)).isoformat()

def create_event(organizer, capacity=10, benchmark=False, title="Tech Meetup"):
    return expect(call("POST", "/api/events", organizer, {
        "title": title, "description": "Event Booking API test", "venue": "Mumbai",
        "startsAt": future(), "capacity": capacity, "benchmark": benchmark
    }), 201)["event"]

def book(token, event_id, quantity=1, key=None, baseline=False, timeout=30):
    headers = {"Idempotency-Key": key or str(uuid.uuid4())}
    if baseline:
        headers["X-Booking-Mode"] = "baseline"
    return call("POST", "/api/bookings", token, {"eventId": event_id, "quantity": quantity}, headers, timeout=timeout)

def update(token, event_id, version, **patch):
    return call("PATCH", f"/api/events/{event_id}", token, {"version": version, **patch})

def token(user):
    return user["accessToken"]
