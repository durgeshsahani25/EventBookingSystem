# Event Booking System

ASP.NET Core Web API for event organizers and customers. Uses C#, .NET 10, Entity Framework Core 10, **Microsoft SQL Server**, JWT bearer authentication and a SQL-backed background email queue.

## Quick start (Windows)

Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), SQL Server Express/Developer (or SQL Server Express LocalDB), and optionally Python 3 for the API demo and performance scripts. Visual Studio or VS Code can open `EventBooking.sln`.

For SQL Server Express LocalDB, in PowerShell at the repository root:

```powershell
sqllocaldb start MSSQLLocalDB
dotnet user-secrets set "ConnectionStrings:DefaultConnection" 'Server=(localdb)\MSSQLLocalDB;Database=EventBooking;Integrated Security=True;Encrypt=True;TrustServerCertificate=True;Max Pool Size=250' --project EventBooking.Api
dotnet user-secrets set "Registration:Code" "local-registration" --project EventBooking.Api
dotnet user-secrets set "Registration:OrganizerCode" "local-organizer" --project EventBooking.Api
$key = [guid]::NewGuid().ToString("N") + [guid]::NewGuid().ToString("N")
dotnet user-secrets set "Jwt:Key" $key --project EventBooking.Api
dotnet restore EventBooking.sln
dotnet run --project EventBooking.Api
```

The app applies the committed EF Core migration, creating the database if the local account has permission. An equivalent idempotent SQL Server migration script for SSMS is provided in `database/initial.sql` (create/select the target database first). Open **http://localhost:5080/api/health** and **http://localhost:5080/openapi/v1.json**. The JSON API docs can be imported into Postman; there is no frontend.

If you have installed regular SQL Server instead of LocalDB, replace the connection string with your own instance name (e.g. `Server=localhost\SQLEXPRESS;Database=EventBooking;Integrated Security=True;TrustServerCertificate=True;Encrypt=True`). TrustServerCertificate=True is for local development only.

For Docker Desktop, copy `.env.example` to `.env`, set strong SQL/JWT secrets and run `docker compose up --build`. The compose file runs SQL Server Developer edition for non-production development and the .NET API. Data persists in a named SQL volume. The API listens at localhost:5080. Docker deployment was configured but not executed in the test environment.

## Planning and decisions

1. Define the database model, role authorization and API contract.
2. Implement initial inventory-revision booking, transactional email jobs and event editing.
3. Run HTTP integration tests and matched concurrency bursts against real SQL Server.
4. Remove the stale inventory-version requirement from the booking path while preserving the atomic inventory condition and outbox transaction.
5. Measure the improvement and notification fanout; capture actual results and document hosting configuration.

### Architecture and directory structure

```
HTTP client / Postman
        |
ASP.NET Core Web API (controllers, model validation, JWT middleware)
        |
Services: AuthService, EventService, BookingService
        |
EF Core / Microsoft SQL Server
   Users — Events — Bookings — EmailJobs
        |              |
        |   durable transactional outbox
        v              v
BackgroundService -> EmailJobProcessor -> Brevo HTTPS email API
```

- `EventBooking.Api/Controllers`: thin HTTP routing and role/ownership checks.
- `Models`, `Contracts`: persistence entities and separate request/response records.
- `Data`: SQL Server DbContext, EF migration and design-time factory.
- `Services`: booking transaction, event edit transaction, auth/token generation, email worker.
- `EventBooking.Tests`: xUnit tests, including an opt-in real SQL Server queue test with mocked external email transport.
- `scripts`: Python 3 standard-library HTTP client, smoke tests, demo and load benchmark.
- `results`: measured .NET/SQL Server build, test and benchmark output, not results from any other framework.
- `Dockerfile`, `compose.yaml`, `render.yaml`: deployment setup. `DEPLOYMENT.md` gives Azure and Render instructions.

ASP.NET Core controllers provide familiar separation of transport and business logic. Entity Framework Core uses the Microsoft SQL Server provider exclusively; **no SQLite or in-memory substitutes**. SQL Server transactions, relational constraints, indexes and atomic UPDATE are used for correctness. Azure SQL Database supports the same SQL Server provider, so persistent data can be hosted separately from the web service.

### Data model

| Table | Important columns / rules |
|---|---|
| Users | ID, unique normalized email, password hash, immutable Organizer/Customer role |
| Events | organizer FK, title/description/venue, date/time, capacity, sold, status, content version, inventory version, benchmark flag |
| Bookings | event/customer FKs, quantity 1–10, unique customer + request key |
| EmailJobs | event/customer/booking FKs, type, recipient, immutable subject/body, unique dedupe key, status, attempt count, available time, lease token/expiry, provider ID |

Events and bookings have SQL CHECK constraints for inventory (0 <= sold <= capacity), status and quantity. Foreign keys restrict deleting referenced records. The unique keys protect idempotency and duplicate notification jobs. The customer request key is case-sensitive. Public browse indexes support status/date filters; booking/attendee and queue indexes support lookup and pending jobs. Event times are DateTimeOffset stored in SQL Server. API validates future event times and stores UTC, accepting an explicit offset.

### Authentication / authorization

JWT HS256 bearer with 120-minute default expiration; issuer, audience, lifetime and key signature validated. User ID and role claims are generated only by the server. The key is never committed; development may generate an ephemeral key if no key exists; production requires a key of at least 32 bytes. Passwords are hashed through ASP.NET Core Identity PasswordHasher (salted PBKDF2; not plaintext). Register requires a separate registration invitation; organizer requires an additional secret. Roles never come from arbitrary request headers, organizers only edit owned events and view their own attendees/jobs; customers only book tickets and list their own jobs/bookings.

The project intentionally has no payment, refund, reserved seat map, refresh-token system or password reset. JWT logout is client-side token deletion; immediate server-side revocation and mutable roles are not implemented. Before unrestricted public registration, add rate limits, validated email ownership, reset flow and abuse monitoring. Invitation codes limit the demo exposure. Do not expose production credentials in demos or git.

### Transactional booking and optimization

Baseline is restricted to events created with `benchmark: true` and selected with `X-Booking-Mode: baseline`. The baseline reads inventory version, then begins a SQL Server transaction and conditionally updates stock only if the observed version still matches. Valid concurrent customers often collide on that revision and receive retryable HTTP 409 BOOKING_CONTENTION. No intentional delay, artificial failure or pre-filled inventory is used.

Optimized booking removes the unnecessary prior inventory revision check. EF Core ExecuteUpdate issues an atomic SQL UPDATE equivalent to:

```sql
UPDATE Events
SET Sold = Sold + @quantity, InventoryVersion = InventoryVersion + 1
WHERE Id = @eventId AND Status = 'Open'
  AND StartsAt > @now AND Capacity - Sold >= @quantity;
```

The SQL Server row update is atomic, and competing writes to the same event serialize. If no row is affected, the API distinguishes unavailable inventory from contention or a previously completed idempotency key. In the same transaction, insert booking and its confirmation outbox record, then commit. The DB inventory CHECK constraint protects capacity, and a unique (CustomerId, RequestKey) index handles concurrent replay safely. If a concurrent replay hits that constraint, its entire stock increment rolls back and it returns the existing booking. Reusing a key with a different event/quantity returns 409. Clients retry transient request failures using the same key.

Both modes keep identical capacity rules and persist outbox records. Booking tests use benchmark-only events: outbox state Suppressed, no real emails to synthetic accounts.

### Event update consistency

PATCH requires the current event content version. A separate inventory revision means ticket reservations do not accidentally conflict with content edits. Updates use a conditional SQL statement that checks ownership, expected content version and sold <= new capacity; hold the row lock through the outbox insert/commit. All bookings also take the same event lock before inserting; a booked customer is either already committed and notified by the edit, or books afterward and receives the new details in their booking confirmation. Event edit builds one immutable job per distinct booked customer, keyed by event ID + version + customer ID. No-op PATCH does not notify; cancelled event remains readable and cannot be reopened or booked.

### Background jobs

Both required tasks are persisted in SQL Server in the same transaction as the successful booking or event update. A .NET `BackgroundService` naturally polls every two seconds when configured and drains one job at a time without blocking HTTP responses.

- BookingConfirmation: recipient = customer; message contains event, location, UTC start time, booking ID and quantity.
- EventUpdate: recipient = each distinct booked customer; includes updated data, new version and cancellation state.

Worker claims a pending/expired-lease job with an atomic conditional update, increments attempt count, records a random lease token and sets a 60-second lease. Send outside database transaction using actual Brevo HTTP API, then persist message ID and Sent only on provider acceptance. Failed jobs become Pending with exponential backoff of 30/60/120/240 seconds, max five attempts then Dead. A crashed worker's expired lease can be reclaimed. Compare lease on completion to keep stale workers from overwriting a new claim. A final expired processing lease is moved to Dead. Jobs stay pending while the app is down or credentials are missing; worker polls again after app starts with configuration.

The email provider is not transactional with SQL Server. Outbox solves the DB/queue dual-write gap, not exact-once inbox delivery. Stable Brevo idempotency key reduces duplicate sends where supported within its TTL; crash or network loss after provider acceptance can cause repeated attempts or duplicates outside that window. Sent means provider accepted, not confirmed in inbox. No "sent" status is produced by console logs. For larger loads, use separate always-on workers and batched fanout, provider rate limits and dead-letter tooling.

**Email setup is mandatory for actual delivery.** Configure a Brevo account and verified sender/domain, then:

```powershell
dotnet user-secrets set "Email:ApiKey" "YOUR_BREVO_API_KEY" --project EventBooking.Api
dotnet user-secrets set "Email:FromEmail" "YOUR_VERIFIED_SENDER" --project EventBooking.Api
```

Restart; health reports emailConfigured=true. Run demo with a real address under your control:

```powershell
$env:DEMO_CUSTOMER_EMAIL="your-own-mailbox@example.com"
python scripts/demo.py
```

Use a fresh account email for each demo run (unique emails enforced), or perform the booking manually using an already registered customer. Verify both messages in your inbox and Brevo transactional logs, along with provider IDs and Sent states in GET /api/jobs. Do not use made-up addresses for real email. No email account/sender credentials were provided at implementation time, so real external email delivery is **not verified**. The unit tests use a fake HTTP handler; the SQL Server queue test uses a fake sender. These test behavior, not inbox delivery.

## API reference

Base `http://localhost:5080`. OpenAPI JSON at `/openapi/v1.json`. Protected endpoint header `Authorization: Bearer <accessToken>`. JSON body `Content-Type: application/json`; POST booking also requires `Idempotency-Key`.

| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| GET | /api/health | Public | SQL Server health / email flag |
| POST | /api/auth/register | Invite | Create organizer/customer |
| POST | /api/auth/login | Public | Issue JWT |
| GET | /api/auth/me | Authenticated | Current user |
| GET | /api/events | Public | Browse future open events |
| GET | /api/events/mine | Organizer | View own events |
| POST | /api/events | Organizer | Create event |
| GET | /api/events/{id} | Public | Details and inventory |
| PATCH | /api/events/{id} | Event owner | Update/cancel (version required) |
| GET | /api/events/{id}/bookings | Event owner | List bookings |
| POST | /api/bookings | Customer | Reserve tickets (key required) |
| GET | /api/bookings | Customer | Own bookings |
| GET | /api/jobs | Authenticated | Own job statuses |

Lists accept `limit` (1–100) and `offset`. HTTP 201 creates; 200 successful/replayed; 400 validation; 401 credentials; 403 role/invitation/ownership; 404 not found; 409 conflict, contention, or capacity; 503 SQL transient failure. Error responses include an error code and message; framework model validation and auth responses use standard ASP.NET Core responses.

Import `postman_collection.json` into Postman. Set private registrationCode and organizerCode collection variables; keep tokens and codes out of recordings. For a live email demonstration, set benchmark false and replace customerEmail with a mailbox you own. For an ordinary flow and benchmark use Python scripts.

## Tests

```powershell
# API running in another terminal
python scripts/smoke.py
python scripts/demo.py
dotnet test EventBooking.sln -c Release
```

For the optional SQL Server queue integration test, set QUEUE_TEST_CONNECTION to a **local test** SQL Server connection string whose login can create/drop a uniquely named temporary database. The test creates and removes only its own random test database. Without it the test is skipped. The SQL Server worker test executes real database claims/backoff and tests fake send outcomes without contacting external mail.

Measured: Release build 0 warnings and 0 errors. Five xUnit tests passed including the SQL Server retry/lease concurrency test with mock sender. HTTP integration assertions passed: auth and roles, event ownership/version, idempotency, update notifications, cancellation. Oversell scenario: 30 simultaneous requests with five available tickets -> exactly five 201, 25 unavailable; same-key scenario: ten simultaneous attempts -> one 201, nine 200 replays, two tickets sold. See `results/build.txt`, `results/unit-tests.txt`, `results/integration-test.txt`, `results/local-demo.txt`.

## Performance

Run in the project root, with API and SQL Server running:

```powershell
$env:BASE_URL="http://localhost:5080"
$env:REGISTRATION_CODE="local-registration"
$env:ORGANIZER_CODE="local-organizer"
python scripts/benchmark.py --levels 1,2,5,10,25,50,100,200
```

For a hosted run, set BASE_URL to your actual .NET API URL and use its own private registration codes. Start with 1,2,5,10,25,50 and ramp responsibly, staying within hosting/database quotas. Set `--output results/hosted-benchmark.json` to separate remote metrics. Use `--repeats 3` for repeated measurements.

### Method

One unique authenticated customer per concurrent booking; accounts pre-created outside timing. A fresh benchmark event with capacity = concurrency + 10 for each mode/level means no stock shortage confound. One ticket/request with fresh idempotency key. Threads wait on a barrier before launching a burst. No automatic retry. Report HTTP 201 success count, failed requests and codes, p95 end-to-end request duration, successful throughput and actual sold inventory. An event update after each burst measures how many distinct notification jobs were persisted, not actual concurrent update throughput or email delivery. Benchmark events are excluded from public browse and suppress sending but still write outbox jobs. Dropped includes retryable 409s; it does not imply network packet loss. p95 includes failures; a baseline that quickly rejects most requests can have lower latency while delivering poor throughput.

### Measured .NET / SQL Server local run (20 December 2026)

Runtime .NET SDK 10.0.405, ASP.NET Core/EF Core 10.0.16, SQL Server 2022 Developer 16.0.4315.2, Release build, local loopback HTTP, SQL memory limited to 2 GB, max SQL pool size 250. This was one burst per level, on the implementation test machine (not hosted cloud capacity).

| Concurrent users | Initial success | Initial dropped | Optimized success | Optimized dropped | Optimized p95 ms |
|---:|---:|---:|---:|---:|---:|
| 1 | 1 | 0 | 1 | 0 | 17.1 |
| 2 | 1 | 1 | 2 | 0 | 15.2 |
| 5 | 1 | 4 | 5 | 0 | 33.2 |
| 10 | 2 | 8 | 10 | 0 | 56.7 |
| 25 | 3 | 22 | 25 | 0 | 198.6 |
| 50 | 5 | 45 | 50 | 0 | 356.2 |
| 100 | 8 | 92 | 100 | 0 | 585.3 |
| 200 | 15 | 185 | 200 | 0 | 1236.6 |

- Initial drop first observed at **2 simultaneous users**, because one request receives BOOKING_CONTENTION.
- At 200 users baseline accepted 15, optimized 200 (7.5% to 100% success; +92.5 percentage points). Successful throughput increased from 20.8 to 141.6 bookings/sec (~6.8x). Optimized p95 1236.6 ms is above a 1-second target, and is higher than baseline p95 (647.9 ms) because baseline rejected most customers.
- Largest tested zero-drop level in this first run = 200; max tested with zero drops and p95 <= 1000ms = 100. No oversell.
- At the 200-success event, PATCH persisted 200 distinct event notification jobs in 221.5 ms in this trial. That confirms fanout persistence, not delivery or concurrent update capacity.
- Raw machine-generated output: `results/benchmark.json`, `results/benchmark.txt`.

### Extended local trial

A second test with fresh accounts/events repeated 100 and 200 and increased concurrency to 300/400. It used the same SQL Server 2022 + .NET runtime, not a hosted service.

| Concurrent users | Initial accepted | Initial dropped | Optimized accepted | Optimized dropped | Optimized p95 ms |
|---:|---:|---:|---:|---:|---:|
| 100 | 8 | 92 | 100 | 0 | 612.5 |
| 200 | 22 | 178 | 200 | 0 | 1290.7 |
| 300 | 30 | 270 | 300 | 0 | 1548.2 |
| 400 | 27 | 373 | 400 | 0 | 2144.3 |

At 400, the optimized API achieved 100% success vs 6.75% baseline (373 fewer failed bookings), 161.8 vs 25.1 successful bookings/sec (~6.45x). All 400 sold matched 400 successful bookings. The subsequent event update persisted 400 per-customer notification jobs in 906.5 ms. The optimized max tested zero-drop level is now **400**, but its actual capacity ceiling was not reached; p95 exceeded 1s at 200+ and largest tested level meeting both zero-drop and p95 <= 1s remains 100. Both trials show no oversell; all failures were BOOKING_CONTENTION in the baseline, not sold-out or server failure. There were two measurements at 100/200; one each at the remaining levels. Raw `results/benchmark-extended.json` and console transcript are included.

### Remaining optimization ideas

More than one event can be handled independently because lock scope is one event update. A popular single event remains a serialization point; keep transactions short and avoid blocking HTTP on external email. For heavy inventory demand, investigate a single SQL stored procedure with OUTPUT (fewer DB round trips), sharding by event, a managed reservation queue, careful connection-pool tuning and app/DB scaling. Avoid preallocated cache as sole source of truth unless consistency and failure recovery are addressed. Large update fanout currently creates per-customer records in one transaction; fanout coordinator jobs with durable paging reduce long locks, but must preserve the intended recipient snapshot. Support bulk email only within provider limits. Run sustained and ramp workloads, multiple trials, latency percentiles and DB diagnostics. Configure connection retries deliberately around the entire idempotent transaction rather than blindly enabling retry on individual SQL operations.

## Deploy and record

### Somee free IIS demo deployment (20 December 2026)

- Provisioned URL: http://durgesheventbooking.somee.com
- GitHub Actions workflow `.github/workflows/publish-iis.yml` publishes a framework-dependent Windows x86 build for the free 32-bit IIS application pool. The deployment package contains no secrets.
- Deployed the release archive to Somee Windows Server/IIS via its file manager. Startup diagnostics confirmed an OK response and the installed .NET 10 runtime. The SQL Server 2022 Express database console confirmed five tables: Users, Events, Bookings, EmailJobs and __EFMigrationsHistory.
- Supply connection string, JWT key and invitation codes privately through IIS environment variables; never commit the deployed secret-bearing web.config. Use Database__ApplyMigrations=true for initial migrations. Production requires valid JWT/registration secrets.
- The free host's database TLS certificate hostname did not match its advertised DNS alias. As an explicit temporary, synthetic-data-only demo exception, the hosted SQL connection uses Encrypt=True;TrustServerCertificate=True. Encryption is enabled but the server identity is not authenticated; this is **not suitable for production or real customer data**. For production, use a certificate matching the actual database hostname, verified TLS, managed secrets and an authenticated private database connection. The source code and production deployment guidance retain normal certificate verification.
- HTTPS certificate issuance was pending on Somee at the time of verification. Do not send passwords, invitation codes, JWTs or customer data through HTTP. Public health/OpenAPI checks and full remote API integration remain unverified; the hosting provider startup diagnostics returned OK. The free host is a demo environment, not a performance-capacity guarantee. Do not run large stress bursts against its shared infrastructure without permission.
- Brevo delivery still requires a verified sender and API key. Local benchmark results are measured locally, not on Somee.

See `DEPLOYMENT.md` for SQL Server compatible alternatives (Azure App Service + Azure SQL Database, or Render Docker with Azure SQL). The earlier Cloudflare Worker URL is not this ASP.NET Core application. Do not submit that as the .NET deployment.

See `DEMO_VIDEO.md` for a 3–4-minute English recording script and instructions to run the actual hosted benchmark. Authentic facecam and inbox verification must be recorded by the candidate. Do not claim unsupported performance, live delivery or deployment. AI tooling is permitted by the assignment; be ready to demonstrate and explain the code and decisions.

## References

- EF Core SQL Server provider: https://learn.microsoft.com/ef/core/providers/sql-server/
- Azure App Service .NET quickstart: https://learn.microsoft.com/azure/app-service/quickstart-dotnetcore
- Azure SQL free database: https://learn.microsoft.com/azure/azure-sql/database/free-tier
- Docker on Render: https://render.com/docs/docker
- Brevo transactional email API: https://developers.brevo.com/reference/send-transac-email
