# FreelanceLedger

Income records for freelancers in India. See [PLAN.md](PLAN.md) for the design.

**Status:** phases (a) to (d) of (e) are built: sign-in, clients, projects, invoices, payments with photo proof, numbered receipts with a QR check, client confirmation links, a tamper-evident activity log, a dashboard and income statements (PDF and CSV). The app needs a connection:
installing it as an app and logging payments offline (phase e) are postponed.

## Requirements
- .NET SDK 10
- Node.js 24.15 or newer
- PostgreSQL 17
- Docker (optional, for `docker compose`)

## Quick start (Windows)
```powershell
powershell -ExecutionPolicy Bypass -File .start.ps1
```
The first run asks how to reach PostgreSQL: a user and password for a server on this computer, or the
`postgresql://` address of a hosted one (Neon, Supabase and similar). It can remember the answer in your Windows
user settings, then starts the API in that window and the web app in a second one, on port 4200 or the next free one.
Sign-in codes are printed in the first window.

- `-ChangeDatabase` asks about the database again.
- `-Gmail` emails sign-in codes through your Gmail account. It needs a Google app password.
- To keep email set up between runs, put `Otp:Delivery` (`smtp`) and the `Smtp` settings (`Host`, `Port`, `Username`,
  `From`, `Password`) in the API's .NET user secrets, which are stored outside the project:
  `%APPDATA%\Microsoft\UserSecrets\e072e290-58c7-4520-a537-09b499dbb8d1\secrets.json`.

With a hosted database your client and payment records are stored by that service; photo proofs stay on this computer.
A local PostgreSQL user needs permission to create databases (step 1 below).

## Run the API by hand (PowerShell)

1. Make sure your PostgreSQL role can create databases (run once, as an administrator):
   ```powershell
   psql -U postgres -c "ALTER ROLE <your_role> CREATEDB;"
   ```
   If the role does not exist yet: `CREATE ROLE <your_role> LOGIN PASSWORD '<password>' CREATEDB;`
2. Store the connection string outside the repository:
   ```powershell
   [Environment]::SetEnvironmentVariable('FL_DB', 'Host=localhost;Port=5432;Username=<your_role>;Password=<password>;Database=freelanceledger', 'User')
   ```
   Then restart your editor or terminal. Wrap a password containing `;` in single quotes inside the string.
3. Start the API:
   ```powershell
   cd api
   dotnet tool restore
   dotnet run --project src/FreelanceLedger.Api
   ```
   It listens on http://localhost:5080, creates the database and applies migrations in Development.
   Sign-in codes are printed in this terminal. Check http://localhost:5080/api/v1/health.

In Development without `Auth__SigningKey`, a random key is generated on each start.

## Run the web app
In a second terminal:
```powershell
cd web
npm install
npm start
```
Open http://localhost:4200. If that port is taken, run `npm start -- --port 4310` and set
`$env:App__PublicUrl = 'http://localhost:4310'` before starting the API, so receipt QR codes point to the right place. Sign in, then add your name under
Settings before issuing the first invoice.

## Sign in from the command line
```powershell
$api = 'http://localhost:5080/api/v1'
Invoke-RestMethod "$api/auth/otp/request" -Method Post -ContentType application/json -Body '{"identifier":"you@example.com"}'
$token = (Invoke-RestMethod "$api/auth/otp/verify" -Method Post -ContentType application/json -Body '{"identifier":"you@example.com","code":"<code from the log>"}').accessToken
Invoke-RestMethod "$api/me" -Headers @{ Authorization = "Bearer $token" }
```

## Tests
```powershell
cd api
dotnet test
```
Web tests: `cd web; npm test`.

The web app's types in `web/src/app/core/models.ts` are written by hand. `ContractTests` compares them with the API
(field names, what may be null, enum values) and fails when they differ.

Integration tests use the server in `FL_TEST_DB` (or `FL_DB`), create temporary `fl_test_*` databases and drop them.

## Database migrations
```powershell
cd api
dotnet ef migrations add <Name> -p src/FreelanceLedger.Infrastructure -s src/FreelanceLedger.Api -o Persistence/Migrations
```

## Income statements
Home → Income statements gives a month or a financial year (April to March), on screen, as PDF or as CSV.
Figures are by the date money was received. TDS deducted by clients is shown separately and added in gross income.
Only the current version of each payment counts; voided receipts are listed in the PDF and left out of the CSV.
Statements are prepared from self-entered records and are not audited; the PDF says so.

## Records and backups
Payment versions, receipts, confirmations and the activity log cannot be updated or deleted: database triggers
block it. The activity log is also hash-chained, and Settings → Activity log checks it. This detects alteration;
it does not stop someone who controls the database from rewriting the whole chain, so keep off-site backups.

## Docker
```powershell
Copy-Item .env.example .env   # then fill it in
docker compose up --build
```
The app is then at http://localhost:8080 (set `SECURE_COOKIE=false` for plain http). To expose it, put an HTTPS
reverse proxy in front.
These files have **not yet been run**: Docker was not available when they were written.
Both containers are published on localhost only.

## Configuration

| Variable | Purpose |
|---|---|
| `FL_DB` or `ConnectionStrings__Default` | PostgreSQL connection |
| `Auth__SigningKey` | required outside Development, 32+ characters |
| `App__PublicUrl` | required: web address of the app, printed on receipts |
| `Storage__Path` | folder for photo proofs (default `data/uploads` beside the API). Back it up with the database |
| `Confirmation__ExpiryDays` | lifetime of confirmation links (default 7) |
| `Otp__Delivery` | `smtp` (default) or `console` (Development) |
| `Smtp__Host`, `Port`, `Username`, `Password`, `From` | email delivery |
| `ForwardedHeaders__TrustedNetwork` | CIDR of a reverse proxy whose client IP headers are trusted |

## Free trial hosting (Render + Neon)

The root `Dockerfile` builds the web app and API into one container served from one address.

1. Create a PostgreSQL database on Neon and copy its .NET connection string.
2. Push this folder to a private GitHub repository and create a Render web service from it (Docker, free instance).
3. Set these environment variables on the service:

| Variable | Value |
|---|---|
| `PORT` | `8080` |
| `ConnectionStrings__Default` | the Neon .NET connection string |
| `Database__MigrateOnStartup` | `true` |
| `App__PublicUrl` | the service's `https://` address |
| `Auth__SigningKey` | at least 32 random characters |
| `Auth__DemoLogin` | one email address that signs in without email |
| `Auth__DemoCode` | its fixed 6-digit code |

Use made-up data only: anyone who knows the demo login and code can read that account. Without SMTP settings no other
address can sign in. Free instances sleep when idle and lose uploaded photo proofs when they restart.
