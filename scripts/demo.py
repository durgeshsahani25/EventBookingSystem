"""API-only walkthrough for the screen recording."""
import os
import uuid
from api_client import *

def show(label, response, expected=None):
    status, payload = response
    print(f"\n{label} | HTTP {status}\n{json.dumps(payload,indent=2)}")
    if expected is not None:
        expect(response, expected)
    return payload

health=show("GET /api/health",call("GET","/api/health"),200)
org=token(register("Organizer"))
actual=os.getenv("DEMO_CUSTOMER_EMAIL")
customer=token(register("Customer",actual_email=actual))
print("\nRegistered separate organizer and customer; JWTs deliberately omitted.")
e=create_event(org,10,health["emailConfigured"] and not actual,"Live Event Demo")
print("\nPOST /api/events | HTTP 201\n"+json.dumps(e,indent=2))
show("Customer attempts organizer action",call("POST","/api/events",customer,{"title":"Blocked","venue":"Mumbai","startsAt":future(),"capacity":10}),403)
key=uuid.uuid4().hex
show("POST /api/bookings",book(customer,e["id"],2,key),201)
show("Retry same booking",book(customer,e["id"],2,key),200)
show("PATCH /api/events/:id",update(org,e["id"],e["version"],venue="Updated Mumbai venue"),200)
show("GET /api/jobs",call("GET","/api/jobs",customer),200)
if not health["emailConfigured"]:
    print("\nEmail credentials not configured: queued jobs will remain Pending; this is not proof of delivery.")
elif not actual:
    print("\nSynthetic email; benchmark event suppressed real notifications. Set DEMO_CUSTOMER_EMAIL to a mailbox you own.")
