# Food Rescue Kolkata — Real-Time Food Redistribution & Surplus Waste Mitigation Portal

An end-to-end platform that lets food donors publish surplus batches, verified NGOs claim
portions in real time, and administrators govern KYC approvals, waste-mitigation analytics and
an append-only audit trail. Built as the implementation artefact for a BITS Pilani M.Tech
dissertation.

---

## 1. System Architecture

### Backend — ASP.NET Core 8 Web API (Clean Architecture)

| Project | Responsibility |
|---|---|
| `FoodRedistribution.Domain` | Entities, enums, domain exceptions and invariants. |
| `FoodRedistribution.Application` | Use-case services (auth, listings, reservations, admin), DTOs, FluentValidation validators, audit-log factory, SignalR event contracts. |
| `FoodRedistribution.Infrastructure` | EF Core 8 `AppDbContext`, SQL Server LocalDB migrations, BCrypt hashing, JWT issuing, KYC file storage, expiry background worker, Development seed data. |
| `FoodRedistribution.API` | Controllers, JWT bearer authentication, CORS, RFC 7807 `ProblemDetails` middleware, Serilog, Swagger, SignalR hub (`/hubs/food-rescue`). |

Key capabilities:

- **Live redistribution:** donors post batches with expiry timestamps and map coordinates;
  verified NGOs claim portions (split claims capped by remaining servings and NGO capacity) and
  receive a six-digit pickup OTP.
- **Freshness handover:** one-time OTP verification with a Fresh/Stale decision; stale handovers
  reduce the donor's hygiene score, emit `QualityAlertLogged` and write an audit entry.
- **Real-time updates:** SignalR broadcasts `NewListingAvailable`, `ListingUpdated`,
  `ListingExpired` and `QualityAlertLogged`; the NGO feed never polls.
- **Governance:** JWT access tokens plus revocable refresh tokens, BCrypt password hashing,
  strict UTC timestamps, append-only `AuditLogs`, and admin KYC approval/rejection/deactivation.
- **Background expiry:** an expiry sweeper marks due listings `Expired` and notifies connected
  clients.

### Frontend — Angular 18 (standalone, signals)

| Layer | Technology |
|---|---|
| Framework | Angular 18 standalone components, signals, typed reactive forms, lazy routes, functional guards/interceptors. |
| UI kit | PrimeNG 18 with the Aura preset, primeicons, `animate.css`, custom CSS3 design tokens (no Bootstrap). |
| Data | `HttpClient` + RxJS; a JWT interceptor attaches the bearer token and performs single-flight refresh on 401. |
| Realtime | `@microsoft/signalr` client with automatic reconnect and feed resync. |
| Maps | Leaflet + OpenStreetMap tiles (Kolkata-centred picker and live NGO map). |
| Charts | Chart.js (registered controllers) behind PrimeNG `ChartModule` with instance cleanup on destroy. |
| Roles | Donor dashboard, verified-NGO workspace, and a three-tab admin console (Waste Analytics, KYC & Accounts, Audit Logs). |

```
Angular dev server :4200 ──(/api, /hubs via proxy)──▶ ASP.NET Core API :5163
                                                        ├── EF Core 8 → SQL Server LocalDB
                                                        ├── SignalR hub → live feed
                                                        └── Private KYC blobs (JWT-protected)
```

> The Angular dev proxy forwards `/api` and `/hubs` (WebSockets enabled) to
> `http://localhost:5163`. `UseHttpsRedirection()` is intentionally disabled in Development so
> proxied calls never receive a 307 redirect.

---

## 2. Prerequisites

- **.NET 8 SDK** (`dotnet --version` ≥ 8.0).
- **Node.js 20 LTS** (Angular 18 requires Node 18.19+ or 20.x) and npm.
- **SQL Server LocalDB** — installed with Visual Studio or SQL Server Express LocalDB. The
  Development profile connects to the `FoodRedistributionDb` database on LocalDB.
- **EF Core CLI** (optional, only for manual migrations):
  `dotnet tool install --global dotnet-ef`.
- A modern browser (Chrome/Edge/Firefox).

On first Development start the API applies EF migrations automatically and runs the idempotent
Kolkata demo seed (accounts, KYC placeholder files, listings, reservations and audit entries).

---

## 3. Quick Start

### 3.1 Backend — HTTP profile (recommended for the Angular proxy)

```bash
cd backend/src/FoodRedistribution.API
dotnet run --launch-profile http
```

- API: `http://localhost:5163`
- Swagger UI: `http://localhost:5163/swagger`
- Health probe: `http://localhost:5163/api/health`

### 3.2 Backend — HTTPS profile

```bash
cd backend/src/FoodRedistribution.API
dotnet run --launch-profile https
```

Binds `https://localhost:7163` **and** `http://localhost:5163`, so the Angular proxy keeps
working. Trust the development certificate once with `dotnet dev-certs https --trust` if the
browser warns.

### 3.3 Backend — IIS Express

```bash
cd backend/src/FoodRedistribution.API
dotnet run --launch-profile "IIS Express"
```

Binds `http://localhost:5164` and `https://localhost:44363`. The Angular proxy targets port
**5163**, so either use the `http`/`https` profiles for the SPA or update
`frontend/food-redistribution-ui/proxy.conf.json` to `5164` and restart `ng serve` (the proxy
file is read once at startup).

### 3.4 Frontend — Angular dev server

```bash
cd frontend/food-redistribution-ui
npm install
npm start          # ng serve --proxy-config proxy.conf.json
```

Open **http://localhost:4200**. The login screen provides one-click demo login buttons for the
admin, donor and NGO roles; their Development credentials are seeded by `DbInitializer`
(`backend/src/FoodRedistribution.Infrastructure/Persistence/DbInitializer.cs`).

### 3.5 Build & test gates

```bash
# Backend
dotnet build FoodRedistribution.sln
dotnet test

# Frontend (production build, zero TypeScript/template/CSS errors)
cd frontend/food-redistribution-ui
npm run build
```

---

## 4. Seeded Kolkata Demo Accounts

Development startup seeds the LocalDB database with the following accounts. All use the
`@foodrescue.local` domain; the login screen's one-click demo buttons fill in the matching
Development credentials. Passwords are fixed local Development constants (never production
secrets), and existing demo rows are re-hashed on startup if an older database holds a stale
hash.

| Role | Organisation | KYC status | Access |
|---|---|---|---|
| Admin | Kolkata Food Rescue Administrator | Approved | Active |
| Food donor | Salt Lake Grand Banquet | Approved | Active |
| Food donor | Park Street Heritage Kitchen | Approved | Active |
| Food donor | Ballygunge Catering Collective | Pending | Active |
| Food donor | New Town Cloud Kitchen | Pending | Active |
| Food donor | Gariahat Sweets & Snacks | Approved | Deactivated |
| Verified NGO | Kolkata Hunger Relief Foundation | Approved | Active |
| Verified NGO | Bengal Community Kitchen Network | Approved | Active |
| Verified NGO | Howrah Food Bridge Trust | Pending | Active |
| Verified NGO | Salt Lake Sunday Soup Kitchen | Pending | Active |
| Verified NGO | Behala Care Alliance | Rejected | Active |

The seed also creates KYC document placeholders, surplus listings across Salt Lake, Park Street,
Ballygunge, New Town, Gariahat, Shyambazar, Howrah and Behala, split reservations in
`Reserved`/`PickedUp`/`RejectedStale` states, and matching audit entries. It is per-entity
idempotent, so a partial database is topped up without duplicates.

Exact email addresses are defined as constants in `DbInitializer`
(`backend/src/FoodRedistribution.Infrastructure/Persistence/DbInitializer.cs`) and mirrored by
the login screen's demo buttons.

---

## 5. Repository Layout

```
FoodRedistributionProject/
├── backend/
│   ├── src/
│   │   ├── FoodRedistribution.API/             # controllers, Program.cs, hub
│   │   ├── FoodRedistribution.Application/     # services, DTOs, validators
│   │   ├── FoodRedistribution.Domain/          # entities, enums
│   │   └── FoodRedistribution.Infrastructure/  # EF Core, migrations, seed, storage
│   └── tests/                                  # xUnit integration/unit tests
├── frontend/food-redistribution-ui/            # Angular 18 + PrimeNG workspace
├── docs/
│   ├── BACKEND_SPEC.md
│   └── FRONTEND_SPEC.md
├── CLAUDE.md
└── README.md
```

Private KYC uploads live under `backend/src/FoodRedistribution.API/App_Data/kyc-documents/`
(Development only) and are streamed to admins exclusively through authenticated blob requests.

---

## 6. Admin Console Highlights

- **Waste Analytics** — mitigation-rate hero card, servings posted/rescued/expired, stale
  quality alerts, pending KYC, approved donors/NGOs and deactivated accounts, plus a grouped
  bar chart by food category and a doughnut chart by listing status.
- **KYC & Accounts** — server-side status/role filters with client quick search, credential
  columns (FSSAI/hygiene for donors; registration/agency/capacity for NGOs), authenticated
  inline PDF/image preview with Object-URL revocation, and approve/reject/deactivate governance
  actions with confirmation.
- **Audit Logs** — searchable, server-paged, newest-first trail with severity tags and
  expandable, formatted `detailsJson` payloads. The log is read-only and append-only.
