# FreelanceLedger: implementation plan

Status: **approved 2026-12-03** with the defaults in section 8. Phases (a) to (d) are built. Phase (e) was postponed on 2026-12-03 in favour of completing the app and keeping web and API aligned.

## 1. Stack and versions

| Part | Choice | On this machine |
|---|---|---|
| API | .NET 10 (LTS) Web API, EF Core 10, Npgsql | SDK 10.0.401 installed |
| Web | Angular 22, Tailwind CSS 4, `@angular/pwa` | Node 26 OK; global CLI is 17, so I will use `npx @angular/cli@22` |
| DB | PostgreSQL 17 | Installed and running |
| Containers | `docker-compose.yml` (web, api, postgres) | **Docker is not installed** |
| Libraries | FluentValidation, Serilog, QuestPDF, xUnit | |
| Charts | Hand-written SVG component (no chart library) | |

## 2. Folder structure

```
FreelanceLedger/
├─ docker-compose.yml
├─ .env.example              # variable names only, no secrets
├─ .gitignore
├─ README.md
├─ PLAN.md
├─ api/
│  ├─ FreelanceLedger.slnx
│  ├─ Dockerfile
│  ├─ src/
│  │  ├─ FreelanceLedger.Domain/          # entities, enums, pure rules
│  │  │  ├─ Common/                       # Money, FinancialYear, IST clock
│  │  │  ├─ Clients/  Projects/  Invoices/  Payments/  Audit/
│  │  ├─ FreelanceLedger.Infrastructure/
│  │  │  ├─ Persistence/                  # DbContext, configs, migrations, tenant filter
│  │  │  ├─ Auth/                         # OTP, JWT, refresh tokens
│  │  │  ├─ Numbering/                    # invoice and receipt sequences
│  │  │  ├─ Storage/                      # IFileStorage, LocalDiskStorage
│  │  │  ├─ Notifications/                # IOtpSender (console, SMTP)
│  │  │  └─ Documents/                    # PDF and CSV
│  │  └─ FreelanceLedger.Api/
│  │     ├─ Features/                     # one folder per area: endpoints, DTOs, validators
│  │     ├─ Middleware/                   # errors, tenant context, rate limits
│  │     └─ Program.cs
│  └─ tests/
│     ├─ FreelanceLedger.UnitTests/
│     └─ FreelanceLedger.IntegrationTests/  # real PostgreSQL
└─ web/
   ├─ Dockerfile
   ├─ nginx.conf             # serves the app, proxies /api (same origin)
   └─ src/app/
      ├─ core/               # auth, API client, interceptors, offline queue
      ├─ shared/             # UI kit, INR and IST pipes
      ├─ features/           # auth, dashboard, clients, projects, invoices,
      │                      # payments, reports, settings
      └─ public/             # no-login pages: confirm, shared invoice, verify
```

## 3. Database schema (ERD in text)

### Conventions
- Primary keys are UUIDs. Money is `numeric(18,2)`, INR only.
- Timestamps are `timestamptz` in UTC. Business dates (paid on, due date) are `date`, read as IST calendar dates.
- Every tenant table has `tenant_id`. Foreign keys between them are composite `(tenant_id, id)`, so the database itself rejects cross-tenant links.
- Editable tables also have `created_at`, `updated_at`, `deleted_at` (soft delete).

### Relationships

```
tenants 1─* users 1─* refresh_tokens
tenants 1─* clients 1─* projects 1─* milestones
clients 1─* invoices 1─* invoice_line_items
projects 0..1─* invoices        milestones 0..1─* invoices
invoices 1─* invoice_share_links
clients 1─* payments 1─* payment_versions
payments 1─1 receipts
payment_versions *─0..1 invoices
payment_versions *─0..1 milestones
payment_versions *─0..1 files                  (photo proof)
payment_versions 1─* confirmation_tokens
payment_versions 1─0..1 payment_confirmations
tenants 1─* number_sequences
tenants 1─* audit_log
```

### Tables

| Table | Columns (besides id, tenant_id, timestamps) |
|---|---|
| `tenants` | business_name, address, pan?, gstin?, upi_id?, bank_details?, logo_file_id? |
| `users` | phone? (unique), email? (unique), display_name, last_login_at |
| `otp_challenges` *(pre-login, no tenant)* | identifier, channel, code_hash, expires_at, attempts, consumed_at, ip |
| `refresh_tokens` | user_id, token_hash, expires_at, revoked_at, replaced_by_id |
| `clients` | name, phone?, email?, notes?, default_rate? |
| `projects` | client_id, title, billing_type (fixed/hourly/retainer), total_amount, status (planned/active/on_hold/completed/cancelled), deadline? |
| `milestones` | project_id, name, amount, due_date?, position |
| `invoices` | client_id, project_id?, milestone_id?, number?, fy?, seq?, issue_date, due_date, state (draft/sent/void), subtotal, tax_label?, tax_rate?, tax_amount, total, notes?, seller_snapshot, client_snapshot, finalised_at, void_reason? |
| `invoice_line_items` | invoice_id, description, quantity, rate, amount, position |
| `invoice_share_links` | invoice_id, token_hash, expires_at, revoked_at, last_viewed_at |
| `payments` | client_id, client_request_id (unique per tenant), current_version_no, voided_at?, voided_by?, void_reason? |
| `payment_versions` *(append-only)* | payment_id, version_no, amount, tds_amount, paid_on, mode (cash/upi/bank/cheque), reference?, invoice_id?, milestone_id?, notes?, proof_file_id?, edit_reason?, created_by |
| `files` | storage_key, original_name, content_type, size_bytes, sha256 |
| `receipts` | payment_id (unique), number, fy, seq, issued_at, verify_code, seller_snapshot, client_snapshot |
| `confirmation_tokens` | payment_version_id, token_hash, purpose, expires_at, used_at, revoked_at |
| `payment_confirmations` *(append-only)* | payment_version_id (unique), token_id, confirmed_at, ip, user_agent |
| `number_sequences` | kind (invoice/receipt), fy, last_value; unique (tenant_id, kind, fy) |
| `audit_log` *(append-only)* | seq, occurred_at, actor_type, actor_id?, action, entity_type, entity_id, before, after, ip, user_agent, prev_hash, hash |

### Rules

**Invoices**
- Numbers (`2026-27/001`) are assigned when a draft is finalised, so deleted drafts leave no gaps. The financial year (April to March) comes from the issue date.
- The sequence row is locked inside the same transaction, so two requests cannot get the same number.
- A finalised invoice cannot be edited. Void it with a reason and duplicate it.
- Stored state is draft/sent/void. The API reports **partial**, **paid** and **overdue** computed from payments and the due date, so they cannot drift.
- Seller and client details are snapshotted at finalisation.

**Payments**
- A payment links to an invoice, or a milestone, or neither (advance). One payment cannot be split across several invoices in the MVP.
- Paying more than the open balance is rejected.
- An edit adds a new version with a required reason. A void requires a reason. There is no delete.
- Database triggers block UPDATE and DELETE on append-only tables, and DELETE on `payments`.
- A confirmation belongs to one version. **Editing a confirmed payment removes the badge** until the client confirms again, and revokes outstanding links.
- The receipt keeps its number across edits and shows the revision. A voided payment's receipt is stamped VOID.
- Audit entries are hash-chained per tenant, so tampering is detectable.

## 4. API endpoints

Base path `/api/v1`. Everything requires a JWT except rows marked *public*. Lists are paginated.

### Auth and profile
| Method | Path | Notes |
|---|---|---|
| POST | `/auth/otp/request` | public, rate-limited |
| POST | `/auth/otp/verify` | public, rate-limited; creates account on first login |
| POST | `/auth/refresh` | rotates the httpOnly refresh cookie |
| POST | `/auth/logout` | |
| GET, PUT | `/me` | user and business profile |

### Clients, projects, milestones
| Method | Path |
|---|---|
| GET, POST | `/clients` |
| GET, PUT, DELETE (soft) | `/clients/{id}` |
| GET, POST | `/projects` |
| GET, PUT, DELETE (soft) | `/projects/{id}` |
| POST | `/projects/{id}/milestones` |
| PUT, DELETE (soft) | `/projects/{id}/milestones/{milestoneId}` |

### Invoices
| Method | Path | Notes |
|---|---|---|
| GET, POST | `/invoices` | POST creates a draft; `status=` also accepts `pending` (sent or partly paid, not yet due) |
| GET, PUT, DELETE | `/invoices/{id}` | PUT and soft delete for drafts only |
| POST | `/invoices/{id}/finalise` | assigns the number, marks sent |
| POST | `/invoices/{id}/void` | reason required |
| POST | `/invoices/{id}/duplicate` | |
| GET | `/invoices/{id}/pdf` | |
| POST, DELETE | `/invoices/{id}/share-link` | create or revoke |
| GET | `/public/invoices/{token}` and `/pdf` | public, rate-limited |

### Payments, receipts, confirmation
| Method | Path | Notes |
|---|---|---|
| GET, POST | `/payments` | POST is idempotent on `clientRequestId` |
| GET | `/payments/targets?clientId=` | open invoices and milestones |
| GET | `/payments/{id}` | includes version history |
| POST | `/payments/{id}/versions` | edit |
| POST | `/payments/{id}/void` | reason required |
| POST | `/files` | photo upload |
| GET | `/files/{id}` | owner only |
| GET | `/payments/{id}/receipt/pdf` | |
| POST | `/payments/{id}/confirmation-link` | returns link and WhatsApp/SMS text |
| GET | `/public/confirmations/{token}` | public, rate-limited; shows details, changes nothing |
| POST | `/public/confirmations/{token}/confirm` | public, rate-limited; records time, IP, user agent |
| GET | `/public/verify/{code}` | public, rate-limited; receipt authenticity check |

### Dashboard, reports, audit
| Method | Path |
|---|---|
| GET | `/dashboard` |
| GET | `/reports/income?month=2026-11&format=json\|pdf\|csv` |
| GET | `/reports/income?fy=2026-27&format=json\|pdf\|csv` |
| GET | `/audit?entityType=&entityId=` |
| GET | `/audit/verify` |
| GET | `/health` (public) |

## 5. Security and offline

- **OTP:** 6 digits, hashed, 5-minute expiry, 5 attempts, limits per identifier and per IP.
- **Sessions:** 15-minute access token, rotating refresh token in an httpOnly cookie.
- **Tenant isolation:** tenant comes only from the JWT; EF global query filter, automatic stamping on save, composite foreign keys, and tests. Another tenant's id returns 404.
- **Public tokens:** 256-bit random, only the hash stored. Confirmation links expire in 7 days and work once. Invoice links expire in 90 days.
- **Sending links:** `wa.me` and `sms:` links open the freelancer's own app. No messaging provider is needed.
- **Uploads:** JPEG/PNG/WebP, 5 MB, type checked from content.
- **CSV:** cells are escaped against spreadsheet formula injection.
- **Offline:** the service worker caches the app shell; payments and photos queue in IndexedDB and sync when the app is open and online (iOS has no background sync). Rejected items stay visible as "needs attention". Receipt numbers are assigned at sync.

## 6. Phases and verification

| Phase | Build | Verified by |
|---|---|---|
| a | Solution, schema, migrations, OTP + JWT, tenancy, errors, logging, compose, README | build, migrate, login over HTTP, tenant isolation tests |
| b | Clients, projects, milestones, invoices, numbering, PDF, share link, and their screens | unit tests (numbering, FY boundaries, concurrency), browser walk-through |
| c | Payments, versions, void, photos, receipts, confirmation, audit | unit and integration tests (partials, overpayment, immutability, token expiry and reuse), browser walk-through |
| d | Dashboard, reports (PDF, CSV) | totals checked against seeded data |
| e | PWA, offline queue, sync | offline in browser, reconnect, no duplicates |

I will report results after each phase before starting the next.

## 7. Limits you should know

- A client confirmation shows that someone holding the link tapped Confirm. It cannot prove who that was, and banks, embassies or the tax department are not obliged to accept it. It supports bank statements and ITR filings and does not replace them.
- Cash receipts of ₹2,00,000 or more (per person per day, per transaction, or per event) are restricted under Indian tax law (section 269ST of the 1961 Act; check the current numbering and rule with a CA), with a penalty that can equal the amount.
- Tax is a single optional labelled rate. This is not a full GST invoice (no HSN/SAC or CGST/SGST/IGST split).

## 8. Decisions needed

| # | Question | My default |
|---|---|---|
| 1 | QuestPDF is free under its Community licence only below a revenue threshold (USD 1M). Use it? | Yes. Alternative: MigraDoc (MIT), plainer output |
| 2 | Docker is missing. Install Docker Desktop (needs WSL)? | Develop on local PostgreSQL 17; compose files are written but **unverified** until Docker exists |
| 3 | OTP delivery | Console in development, SMTP for email; SMS is an interface only (Indian SMS needs DLT registration) |
| 4 | Additions beyond your brief: TDS field on payments, cash-limit warning, QR code on receipts linking to the verify page, hash-chained audit log | Include all four |

For local PostgreSQL I need a database login. You can create one with `psql -U postgres`:

```sql
CREATE ROLE freelanceledger LOGIN PASSWORD '<choose one>' CREATEDB;
```

Then set it as a user environment variable (not in the repo):

```powershell
[Environment]::SetEnvironmentVariable('FL_DB', 'Host=localhost;Port=5432;Username=freelanceledger;Password=<same>;Database=freelanceledger', 'User')
```
