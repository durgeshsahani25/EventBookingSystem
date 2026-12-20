# Deploy the ASP.NET Core API with Microsoft SQL Server

The API requires a .NET 10-compatible service and a reachable SQL Server or Azure SQL Database. Cloudflare Workers do not host this ASP.NET Core runtime. Do not use the prior JavaScript deployment link.

## Option A — Azure App Service + Azure SQL Database (recommended)

This is the simplest SQL Server-compatible hosted architecture. Azure's SQL Database free offer has subscription/usage conditions, and App Service Free F1 is limited by availability and quota. Check the portal pricing and select the free or desired tier explicitly before creating resources. A free web app may sleep; a reliably unattended email queue requires always-on hosting.

1. Sign into [Azure portal](https://portal.azure.com/). Create a resource group (e.g. event-booking-demo).
2. Search SQL databases, create a database named EventBooking with a new logical SQL server in a region close to the app. If eligible select the **free offer** and select behavior that avoids charges after the free quota, where offered. Set a strong SQL admin password or appropriate identity. Do not publish it.
3. Ensure public network access is restricted to the app's outbound IP addresses and your own client IP when needed for migrations. Do not open SQL firewall to all IPs. Use encrypted connections. For production prefer a private network and managed identity / least-privilege database user.
4. In Visual Studio 2026 open EventBooking.sln, right-click **EventBooking.Api** (not the tests project), Publish → Azure → Azure App Service. Create/select a .NET 10-compatible web app. Choose Free F1 only if available for a demo; confirm pricing. Alternatively follow official VS Code / Azure App Service publishing docs linked below.
5. In App Service → Settings → Environment variables (or Configuration), set:
   - `ASPNETCORE_ENVIRONMENT=Production`
   - `ConnectionStrings__DefaultConnection` = `Server=tcp:YOUR_SERVER.database.windows.net,1433;Initial Catalog=EventBooking;User ID=APP_USER;Password=SECRET;Encrypt=True;TrustServerCertificate=False;Connect Timeout=30;Max Pool Size=100`
   - `Jwt__Key` = securely generated random key at least 32 bytes (see README local setup).
   - `Registration__Code` = new private customer/registration invitation.
   - `Registration__OrganizerCode` = different private organizer invitation.
   - `Email__ApiKey` = real Brevo API key.
   - `Email__FromEmail` = verified sender.
   - optional `Email__FromName`.
   - `Database__ApplyMigrations` = true for a single-instance fresh demo where the database principal can run migrations. For production apply migration using a dedicated privileged identity before deploying, then set false and use a least-privilege app DB principal. Do not grant server-admin permissions to the runtime.
6. Publish the API. Check application logs; SQL connection/firewall errors or unavailable Azure SQL free database must be fixed before calling APIs. The first startup applies migration; the database persists even if web server restarts.
7. Open the app's actual HTTPS URL, e.g. `https://YOUR_ACTUAL_APP.azurewebsites.net/api/health`. Confirm status=ok and database=SQL Server. When email configured, verify actual mailbox delivery.
8. Use the app's HTTPS URL as BASE_URL for `scripts/demo.py` and `scripts/benchmark.py`. Save hosted metrics under a different output filename from local results. Restrict to the API you own; start with modest concurrency and check quota.
9. For live production use an always-on service or a separately deployed worker, monitoring and alerts; free F1 can be idle/unavailable and cannot guarantee background retries while stopped.

Apply schema separately (optional; use dedicated local test/migration credentials and restricted firewall):

```powershell
dotnet tool install --global dotnet-ef --version 10.0.16
$env:ConnectionStrings__DefaultConnection="YOUR_PRIVILEGED_SQL_CONNECTION"
dotnet ef database update --project EventBooking.Api --startup-project EventBooking.Api
Remove-Item Env:ConnectionStrings__DefaultConnection
```

The included design-time factory reads this environment variable (or defaults to LocalDB for generating migration). Azure SQL database creation itself must happen in portal first; applying migration then creates the tables/indexes.

## Option B — Render Docker + Azure SQL Database

1. Create an Azure SQL database as described above. It must be external; a free Render container has ephemeral storage. Do not attempt to run SQL Server in the 512 MB free web service.
2. Create a **private GitHub repository** until you decide to share it. Extract the project, commit source (never .env or credentials), push to your own repository.
3. Sign into Render and select New Web Service → connect that repository → choose Docker runtime and the root Dockerfile. Use the Free plan only if suitable and offered, or the included render.yaml as a Blueprint. Render assigns the actual .onrender.com URL. Verify Docker build and health check path /api/health.
4. Configure the environment keys from Option A. Render outbound IP ranges are listed in its dashboard/docs; allow only the applicable ranges on the Azure SQL firewall, not all IPs. SQL connection must use encrypted transport and strict certificate checking. If the plan/network blocks access to SQL Server, use Azure App Service instead.
5. Deploy. When healthy, perform the hosted API walkthrough and controlled load trial. Render free services may sleep and restart; background email tasks do not run while the service is asleep. The persisted SQL jobs survive this pause and resume when the application returns. A production always-on web service/worker is recommended for timely jobs.

## Demo commands after deployment (Windows PowerShell)

```powershell
$env:BASE_URL="https://YOUR_REAL_DOTNET_URL"
$env:REGISTRATION_CODE="your-private-code"
$env:ORGANIZER_CODE="your-private-organizer-code"
$env:DEMO_CUSTOMER_EMAIL="your-own-fresh-recipient@example.com"
python scripts/demo.py
python scripts/benchmark.py --levels 1,2,5,10,25,50 --output results/hosted-benchmark.json
```

Use a real recipient only after verifying your sender. If credentials are unconfigured the jobs remain Pending and health reports emailConfigured=false. Show actual Brevo accepted IDs and two actual inbox emails. Remove any credentials from the visible screen. When sharing a repo, ensure local .env and all real secrets are excluded (the .gitignore covers .env). Stop/clean up cloud resources or free limits to avoid unintended charges. The local test SQL Server Developer edition is development/test only.

## Official documentation
- https://learn.microsoft.com/azure/app-service/quickstart-dotnetcore
- https://learn.microsoft.com/azure/app-service/tutorial-dotnetcore-sqldb-app
- https://learn.microsoft.com/azure/azure-sql/database/free-tier
- https://render.com/docs/docker
- https://render.com/docs/outbound-ip-addresses
- https://render.com/docs/free
- https://developers.brevo.com/reference/send-transac-email
