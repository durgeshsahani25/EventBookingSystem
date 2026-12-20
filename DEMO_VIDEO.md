# English facecam demo (around 3–4 minutes)

Record yourself and your screen via Loom/OBS with webcam enabled. Do not reveal codes, JWTs, passwords, connection strings or API keys. Prepare the running .NET deployment first following DEPLOYMENT.md. The public cloud URL is not yet configured, so do not present localhost or the prior JS site as the hosted .NET API. Actual delivery requires a verified Brevo sender and credentials.

### 0:00–0:25: health and stack

"Hi, I'm Durgesh. This Event Booking Web API uses ASP.NET Core, C#, Entity Framework Core and Microsoft SQL Server. JWT bearer authentication and role-based policies separate organizer and customer permissions. Here is the deployed API health endpoint."

Show *your actual deployed HTTPS link* and health (SQL Server, emailConfigured true after configuration).

### 0:25–1:15: event and email tasks

Run the Python demo using the actual hosted BASE_URL or Postman. Show 201 organizer event creation, 403 when a customer tries organizer actions, 201 booking, 200 idempotent replay with identical booking ID, 200 organizer PATCH, GET jobs showing both types. Then show real confirmation and update email in your inbox. If delivery has not been verified, state that honestly; console output is not evidence of email.

### 1:15–2:05: initial breaking point

Run `python scripts/benchmark.py --levels 1,2,5,10,25,50 --output results/hosted-benchmark.json` on deployed API (use private registration codes; verify plan quota). Show actual baseline 409 BOOKING_CONTENTION results.

"The initial algorithm reads the inventory revision, then tries an update requiring that revision to remain unchanged. Under concurrency, other users change it first, so otherwise valid requests fail. These are real retryable conflicts rather than sold-out errors."

Show measured local test only as local: first observed failure at two simultaneous customers, 15/200 accepted in first 200-user baseline run.

### 2:05–3:05: optimization and delta

Open BookingService.cs: demonstrate conditional SQL UPDATE checking sold/capacity, transactional booking and durable confirmation job. The optimized path avoids stale snapshot checks. Show matched baseline and optimized hosted rows from the new test. Separately show local measured SQL Server results in results/benchmark.txt, e.g. at 200 users, 15 baseline success vs 200 optimized successes, 185 fewer drops, p95 1236.6 ms, inventory correctly 200. The extended local trial reached 400 simultaneous customers: initial 27/400, optimized 400/400, zero drops in optimized, p95 2144.3 ms, and 400 distinct notification jobs on update. Largest tested zero-drop and p95 <= 1s level was 100. Do not call these hosted results.

### 3:05–3:35: event updates and next steps

"Event changes create a unique notification job per distinct booked customer in the same SQL transaction. The SQL-backed worker leases jobs, sends through Brevo, records provider IDs and retries failed sends. To scale further I would investigate fewer DB round trips, pooled connections, durable batched update fanout and separately hosted always-on workers."

Show real email jobs/inbox and test output. Mention observed limits and what still needs improvement. The README has detailed design and exact benchmark commands.

Finish with shareable video URL and check video access. Submit using https://forms.gle/ER387znmXfN4MvzdA after real deployment and actual email delivery have been verified. Required duration: 2–5 minutes and English narration with your face visible. AI tools are allowed; explain design decisions and make your own meaningful experiments rather than claiming unsupported authorship.
