# Frontend Specification — Food Redistribution Portal

Production blueprint for the Angular 18+ frontend. Read this file only for frontend sprints.

---

## 1. Scope & Locked Stack

- Angular 18+ standalone components, signals, RxJS, TypeScript strict mode (no NgRx).
- **UI library:** PrimeNG 18 (`primeng@^18`) with the `@primeng/themes@^18` **Aura** preset via `providePrimeNG({ theme: { preset: Aura } })`, plus `primeicons`. **No Bootstrap** (avoids global CSS reset/conflicts with PrimeNG).
- **Motion:** `@angular/animations` (`provideAnimationsAsync()`) for route/card/modal transitions, `animate.css` for micro-interactions, and custom CSS `@keyframes` for live/expiring/skeleton states.
- Charts & maps: Chart.js (PrimeNG `ChartModule` or direct canvas), Leaflet + OpenStreetMap tiles, Nominatim search.
- SignalR client (`@microsoft/signalr`) for the live NGO feed.
- Mobile-first, usable from 360 px to 1920 px desktop.
- Dev proxy forwards `/api` and `/hubs` to `http://localhost:5163` so no CORS/307 issues occur.

### 1.1 UI & Motion Rules (locked for Sprints 5–8)

| Concern | Decision |
|---|---|
| UI kit | PrimeNG 18 + Aura preset + primeicons. Use PrimeNG controls for forms, tables, dialogs, confirmations, toasts, tabs and pagination. |
| Theming | Custom CSS variables + Flexbox/Grid utilities in `styles.css`. Override Aura tokens with `definePreset` only where branding requires it; never fork PrimeNG component CSS. |
| Forbidden | Bootstrap, ng-bootstrap, jQuery, Kendo, Angular Material, and any second CSS reset. |
| Route transitions | `@angular/animations` with `provideAnimationsAsync()`; 180–240 ms ease-out; skipped under `prefers-reduced-motion`. |
| Micro-interactions | `animate.css`: `fadeInUp` for a newly arrived SignalR listing card, `shakeX` on invalid OTP, `fadeIn` for toasts. |
| Live indicators | Custom `@keyframes`: green `live-pulse` dot while the SignalR connection is open; amber `expiring-pulse` border on cards under 30 min; `skeleton-shimmer` for initial loads. |
| Charting | Chart.js registered once; PrimeNG `ChartModule` wrappers preferred. Destroy chart instances on component destroy. |
| Maps | Leaflet + OSM only; no alternative map SDK. |

Strictly **no Angular source code is generated in Sprint 4**; this section is the binding contract for Sprints 5–8.

---

## 2. Folder Tree

```
frontend/food-redistribution-ui/
├── angular.json
├── package.json
├── tsconfig.json / tsconfig.app.json
├── proxy.conf.json
└── src/
    ├── index.html
    ├── main.ts
    ├── styles.css                         # design tokens + global resets
    ├── environments/
    │   ├── environment.ts                 # apiBaseUrl: '', hubUrl: '/hubs/food-rescue'
    │   └── environment.development.ts
    └── app/
        ├── app.config.ts
        ├── app.routes.ts
        ├── app.component.ts
        ├── core/
        │   ├── auth/
        │   │   ├── auth.service.ts
        │   │   ├── auth.models.ts
        │   │   └── token-storage.service.ts
        │   ├── interceptors/
        │   │   ├── jwt.interceptor.ts
        │   │   └── error.interceptor.ts
        │   ├── guards/
        │   │   ├── auth.guard.ts
        │   │   ├── role.guard.ts
        │   │   ├── verified.guard.ts
        │   │   └── pending.guard.ts
        │   ├── services/
        │   │   ├── api.service.ts
        │   │   ├── signalr.service.ts
        │   │   ├── notification.service.ts
        │   │   ├── geo.service.ts
        │   │   └── clock.service.ts        # single 1s tick signal
        │   └── models/
        │       ├── user.models.ts
        │       ├── listing.models.ts
        │       ├── reservation.models.ts
        │       ├── admin.models.ts
        │       └── problem-details.models.ts
        ├── shared/
        │   ├── components/
        │   │   ├── countdown-timer/
        │   │   ├── hygiene-score-badge/
        │   │   ├── status-chip/
        │   │   ├── empty-state/
        │   │   ├── confirm-dialog/
        │   │   ├── loading-spinner/
        │   │   ├── map-picker/
        │   │   ├── leaflet-map/
        │   │   ├── otp-input/
        │   │   └── page-header/
        │   ├── pipes/
        │   │   ├── utc-countdown.pipe.ts
        │   │   ├── distance-km.pipe.ts
        │   │   └── enum-label.pipe.ts
        │   └── directives/
        │       └── autofocus.directive.ts
        └── features/
            ├── layout/
            │   ├── shell.component.ts
            │   ├── header.component.ts
            │   └── nav.component.ts
            ├── auth/
            │   ├── login/
            │   ├── register-donor/
            │   ├── register-ngo/
            │   ├── pending-review/
            │   └── resubmit-kyc/
            ├── donor/
            │   ├── post-batch/
            │   ├── active-listings/
            │   ├── listing-detail/
            │   ├── otp-handover-modal/
            │   └── donor-history/
            ├── ngo/
            │   ├── live-feed-dashboard/
            │   ├── claim-modal/
            │   ├── claimed-pickups/
            │   └── pickup-detail/
            └── admin/
                ├── kyc-review-console/
                ├── document-preview-modal/
                ├── waste-analytics/
                └── audit-log-viewer/
```

Feature folders contain `*.component.ts`, `*.component.html`, `*.component.css`, and route-level lazy loading.

---

## 3. Bootstrap, Routing & Proxy

### `proxy.conf.json`

```json
{
  "/api":  { "target": "http://localhost:5163", "secure": false, "changeOrigin": true, "logLevel": "debug" },
  "/hubs": { "target": "http://localhost:5163", "secure": false, "changeOrigin": true, "ws": true, "logLevel": "debug" }
}
```

`angular.json` serve options use `"proxyConfig": "proxy.conf.json"`; `npm start` runs `ng serve --proxy-config proxy.conf.json`.

### `app.config.ts`

- `provideHttpClient(withInterceptors([jwtInterceptor, errorInterceptor]))`
- `provideRouter(routes, withComponentInputBinding())`
- `provideZoneChangeDetection({ eventCoalescing: true })`
- `provideAnimationsAsync()` from `@angular/platform-browser/animations/async`
- `providePrimeNG({ theme: { preset: Aura } })` from `primeng/config` + `@primeng/themes/aura`
- `MessageService`, `ConfirmationService` and `ToastModule`/`ConfirmDialogModule` registered once at root.
- No NgRx; signals + services are the state layer.

### Dependencies (locked)

```bash
npm install primeng@^18 @primeng/themes@^18 primeicons animate.css chart.js leaflet @microsoft/signalr
```

### Route map

| Path | Component | Guards |
|---|---|---|
| `/login` | LoginComponent | `guestGuard` |
| `/register/donor` | RegisterDonorComponent | `guestGuard` |
| `/register/ngo` | RegisterNgoComponent | `guestGuard` |
| `/pending` | PendingReviewComponent | `authGuard` |
| `/donor` | ShellComponent → DonorLayout | `authGuard`, `roleGuard(['FoodDonor'])`, `verifiedGuard` |
| `/donor/post` | PostBatchComponent | same |
| `/donor/listings` | ActiveListingsComponent | same |
| `/donor/listings/:id` | ListingDetailComponent | same |
| `/donor/history` | DonorHistoryComponent | same |
| `/ngo` | ShellComponent → NgoLayout | `authGuard`, `roleGuard(['VerifiedNGO'])`, `verifiedGuard` |
| `/ngo/feed` | LiveFeedDashboardComponent | same |
| `/ngo/claims` | ClaimedPickupsComponent | same |
| `/admin` | ShellComponent → AdminLayout | `authGuard`, `roleGuard(['Admin'])` |
| `/admin/kyc` | KycReviewConsoleComponent | same |
| `/admin/analytics` | WasteAnalyticsComponent | same |
| `/admin/audit` | AuditLogViewerComponent | same |
| `/unauthorized` | UnauthorizedComponent | — |
| `**` | redirect `/login` | — |

`verifiedGuard` redirects `Pending`/`Rejected` accounts to `/pending`; `roleGuard` redirects to `/unauthorized`.

---

## 4. Core Auth & Realtime

### `AuthService` (signals)

```ts
private _user = signal<AuthUser | null>(null);
private _accessToken = signal<string | null>(null);
readonly user = this._user.asReadonly();
readonly isAuthenticated = computed(() => !!this._accessToken());
readonly role = computed(() => this._user()?.role ?? null);
readonly verificationStatus = computed(() => this._user()?.verificationStatus ?? null);
```

- Access token kept in memory only; refresh token persisted in `localStorage` via `TokenStorageService` and cleared on logout.
- `login()`, `registerDonor(formData)`, `registerNgo(formData)`, `refresh()`, `logout()`, `loadMe()`.
- On app start: if a refresh token exists, silently refresh and load `/api/auth/me`; otherwise remain logged out.
- `logout()` revokes the refresh token server-side, clears state, stops SignalR, navigates to `/login`.

### `JwtInterceptor` (functional)

- Attaches `Authorization: Bearer <accessToken>` to same-origin `/api` requests except `/api/auth/login`, `/api/auth/register`, `/api/auth/refresh`.
- On `401`: performs a **single-flight** refresh (`refreshInFlight$` shared observable); queued requests retry once after refresh; refresh failure → logout + `/login`.
- Never retries the refresh endpoint itself; no infinite loops.

### `SignalRService`

```ts
new HubConnectionBuilder()
  .withUrl(environment.hubUrl, { accessTokenFactory: () => auth.accessToken() ?? '' })
  .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
  .configureLogging(LogLevel.Warning)
  .build();
```

- Start after authentication; stop on logout.
- Handlers: `NewListingAvailable`, `ListingUpdated`, `ListingExpired`, `QualityAlertLogged`.
- `onreconnecting` / `onreconnected` / `onclose`: expose a `connectionState` signal; on reconnect trigger a full feed resync (`GET /api/listings`) to close event gaps; schedule restart unless logged out.
- Deduplicate events by id; merge into the feed signal instead of appending blindly.

### Other core services

- `ApiService`: typed wrappers for auth, listings, reservations, admin endpoints; always uses relative URLs.
- `NotificationService`: in-app toasts for success/error, driven by `ProblemDetails.detail` and `code`.
- `GeoService`: `navigator.geolocation` wrapper with timeout/denial fallbacks; Haversine helper for client-side distance.
- `ClockService`: one shared `signal<number>` tick per second; countdown components derive from it (no per-card intervals).

---

## 5. Shared UI

| Component | Contract |
|---|---|
| `CountdownTimerComponent` | `expiresAtUtc` input; colors: green > 2 h, amber 30 min–2 h, red < 30 min, grey expired; emits `expired` once. |
| `HygieneScoreBadgeComponent` | `score` input; 90+ green, 70–89 amber, < 70 red. |
| `StatusChipComponent` | `status` input (listing/reservation enum string); color-coded label. |
| `EmptyStateComponent` | `title`, `message`, optional action slot. |
| `ConfirmDialogComponent` | Accessible modal (focus trap, Esc close); used for cancel/reject/deactivate. |
| `MapPickerComponent` | Leaflet mini-map; click/drag pin; Nominatim search (debounced 500 ms); GPS button; emits `{ latitude, longitude, address? }`. |
| `LeafletMapComponent` | Read-only marker map for the NGO feed; auto-fits bounds; OSM attribution required. |
| `OtpInputComponent` | Six digit boxes, paste support, numeric input mode; emits 6-digit string. |
| `UtcCountdownPipe` | Parses UTC ISO strings and formats remaining time. |
| `DistanceKmPipe` | Formats `distanceKm` to one decimal + "km". |
| `EnumLabelPipe` | `PartiallyReserved` → "Partially Reserved". |

All components are standalone, `ChangeDetectionStrategy.OnPush`, and use signals for inputs where reactive updates matter. Wrap PrimeNG primitives (`p-dialog`, `p-table`, `p-select`, `p-toast`, `p-confirmDialog`) in these shared components rather than restyling them per feature.

---

## 6. Feature Modules

### 6.1 Auth

- **Login**: email + password; inline errors; disabled state while pending; redirects by role (`/donor`, `/ngo`, `/admin`) or `/pending`.
- **Register Donor** (multipart): FullName, Email, Phone, Password/Confirm, FSSAI License, Trade/GST, Address, map pin (lat/lng), KYC documents (PDF/JPG/PNG, max 5 MB each, multi-select). Client-side validation mirrors backend; show per-file errors before upload.
- **Register NGO** (multipart): FullName, Email, Phone, Password/Confirm, NGO Darpan Registration No., Distributing Agency Name, Max Serving Capacity (≥ 1), Address, map pin, KYC documents.
- **Pending Review**: status explanation; `Pending` shows "under review"; `Rejected` shows `rejectionReason` and a **Resubmit KYC** form that reuses registration fields and uploads new documents (resets to `Pending`).
- All forms use reactive forms with typed controls; no password echoed in UI state after submit.

### 6.2 Donor

- **PostBatchComponent**:
  - Fields: Title, Description, FoodCategory, TotalServings (≥ 1), StorageCondition, HygieneConfirmed (must be checked), PreparedAtUtc, ExpiresAtUtc (must be > prepared + 30 min), PickupAddress.
  - Interactive Leaflet mini-map pin picker + Nominatim search + HTML5 GPS button; lat/lng required.
  - Submits JSON to `POST /api/listings`; on success navigates to `/donor/listings` and shows a toast.
- **ActiveListingsComponent**:
  - Cards with `RemainingServings / TotalServings` progress bar, status chip, expiry countdown, pickup address.
  - Expandable split-reservations table: NGO name, claimed servings, volunteer, status, OTP handover action for `Reserved` rows.
  - SignalR `ListingUpdated` updates counts live without polling.
- **OtpHandoverModalComponent**:
  - `OtpInputComponent` + Fresh/Stale toggle + remarks (required when stale) + confirm.
  - `POST /api/reservations/{id}/handover`; handles `400 INVALID_OTP`, `409` state conflicts; success closes modal and refreshes listing.
- **ListingDetailComponent**: full listing + reservations + cancel-listing action when no reservations exist.
- **DonorHistoryComponent**: completed/expired/cancelled listings, totals rescued, `HygieneScore` badge.

### 6.3 NGO

- **LiveFeedDashboardComponent**:
  - Zero polling: initial `GET /api/listings`, then SignalR events merge into a signal-backed list.
  - Cards show category, servings left, storage condition, pickup address, `DistanceKm` (Haversine from the NGO's saved coordinates), color-coded UTC countdown.
  - Sort: Nearest / Expiring Soonest; filter by category.
  - Toggle: List view ↔ Interactive Kolkata Leaflet map; marker click opens the claim modal.
- **ClaimModalComponent**:
  - `requestedServings` numeric input capped at `min(remainingServings, maxServingCapacity)`; volunteer name required.
  - `POST /api/reservations`; `409` shows "another NGO just claimed this capacity" and refreshes the listing.
- **ClaimedPickupsComponent**:
  - Lists claims with status; shows the 6-digit OTP prominently for `Reserved` claims (copy button), volunteer name, pickup address, countdown.
  - Cancel action (confirm dialog) calls `POST /api/reservations/{id}/cancel`; disabled after handover.
- **PickupDetailComponent**: reservation timeline (`Reserved` → `PickedUp`/`RejectedStale`), quality remarks when stale.

### 6.4 Admin

- **KycReviewConsoleComponent**:
  - Tabs: Pending / Active / Rejected; search + paging.
  - Table: name, role, contact, submitted date, status; actions Approve / Reject (reason required) / Deactivate.
  - **DocumentPreviewModalComponent**: fetches the document through `HttpClient` with the JWT (`responseType: 'blob'`), creates an object URL for `<iframe>` (PDF) or `<img>` (image), revokes the URL on close. Never uses a bare `<a href>` to the protected endpoint.
- **WasteAnalyticsComponent** (Chart.js):
  - KPI tiles: total/active listings, servings posted/rescued/expired, waste-mitigation %, stale quality flags, approved donors/NGOs, pending KYC, deactivated accounts.
  - Charts: `byCategory` grouped bars (posted/rescued/expired), `byListingStatus` doughnut, mitigation-rate gauge.
  - Data from `GET /api/admin/analytics`; responsive canvases; destroy chart instances on component destroy.
- **AuditLogViewerComponent**:
  - Server-paged, searchable (debounced 400 ms) read-only table: timestamp (UTC → local), actor, action, entity, details.
  - Uses `GET /api/admin/audit-logs?action=&entityType=&search=&page=&pageSize=`; newest first; no edit/delete affordances.

---

## 7. State & Data Conventions

- API DTOs mirror backend camelCase JSON; enums typed as string unions:
  ```ts
  export type ListingStatus = 'Available' | 'PartiallyReserved' | 'Reserved' | 'Completed' | 'Expired';
  ```
- All dates arrive as UTC ISO strings; parse with `new Date(value)` and display in local time; countdown math uses `Date.now()` against the UTC instant.
- No direct DOM manipulation except Leaflet/Chart.js containers; Angular signals drive templates.
- Error handling: `errorInterceptor` maps `ProblemDetails` to toasts; field-level validation errors are surfaced on forms.
- Loading and empty states on every data view; no layout shift when SignalR events arrive.

---

## 8. Maps & Geolocation

- Leaflet with OSM tiles; attribution `© OpenStreetMap contributors` always visible.
- Default center: Kolkata (22.5726, 88.3639), zoom 12.
- Nominatim search: debounce 500 ms, minimum 3 characters, respect usage policy (no autocomplete spam), show "no results".
- Map picker pin: click to place, drag to adjust, GPS button with permission-denied fallback and accuracy note.
- Marker clustering is optional; avoid loading plugins that are not required by the current sprint.

---

## 9. Styling, Motion & Responsiveness

- PrimeNG Aura supplies component internals; project CSS owns layout, spacing, brand tokens and composition. No Bootstrap, no global overrides of PrimeNG structural classes.
- `styles.css` design tokens:
  ```css
  :root {
    --color-primary: #0f7b4f;
    --color-primary-dark: #0a5c3a;
    --color-danger: #c0392b;
    --color-warning: #d97706;
    --color-success: #15803d;
    --color-bg: #f7faf8;
    --color-surface: #ffffff;
    --color-text: #1f2933;
    --color-muted: #64748b;
    --radius-sm: 6px; --radius-md: 10px; --radius-lg: 16px;
    --shadow-sm: 0 1px 3px rgba(0,0,0,.08);
    --space-1: 4px; --space-2: 8px; --space-3: 12px; --space-4: 16px; --space-6: 24px;
  }
  ```
- Mobile-first; breakpoints at 480, 768, 1024 px; single-column cards below 768 px.
- Touch targets ≥ 44×44 px; sticky headers; horizontal overflow avoided at 360 px.
- Forms: labels above inputs, inline error text, visible focus rings, `aria-invalid`.
- Color is never the only status indicator (chip text + icon).

### Motion

- Entry point: `provideAnimationsAsync()`; import `animate.css` once in `styles.css`.
- Route changes: 180–240 ms fade/slide via `@angular/animations`; no animation on initial page load.
- Feed: `fadeInUp` when a new SignalR listing card is merged; cap stagger at ~6 cards and disable under `prefers-reduced-motion`.
- Feedback: `shakeX` on invalid OTP; PrimeNG toast for success/error; skeleton `shimmer` for initial table/list loads.
- Live state: `.live-dot` uses a 1.6 s `live-pulse` keyframe; `.expiring-soon` uses a soft amber `expiring-pulse` border. Both pause under `prefers-reduced-motion`.
- Never animate layout-affecting properties (`width`, `height`, `top`, `left`) in the feed; prefer `transform`/`opacity`.

---

## 10. Accessibility

- Semantic landmarks (`header`, `nav`, `main`), skip link, page titles per route.
- Modals: focus trap, Esc to close, `aria-modal="true"`, return focus to the trigger.
- Countdown updates use `aria-live="polite"` sparingly; OTP inputs have `inputmode="numeric"` and labels.
- Images have alt text; charts include a text summary/table fallback for screen readers.

---

## 11. Build, Run & Verification

```
cd frontend/food-redistribution-ui
npm install
npm start          # ng serve with proxy -> http://localhost:4200
npm run build      # production build; must succeed before sprint completion
```

- Required runtime packages: `primeng@^18`, `@primeng/themes@^18`, `primeicons`, `animate.css`, `chart.js`, `leaflet`, `@microsoft/signalr`. Do not add Bootstrap or a competing component library.

- Backend must be running on `http://localhost:5163`; proxy forwards `/api` and `/hubs` (WebSocket enabled).
- No `UseHttpsRedirection()` in backend Development; otherwise the proxy receives 307 redirects.
- Never commit `node_modules/`, `.angular/`, `dist/`, or `App_Data/`.
- A sprint is not complete until `npm run build` passes with zero TypeScript errors.
