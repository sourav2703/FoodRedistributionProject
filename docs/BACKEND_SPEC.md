# Backend Specification — Food Redistribution Portal

Production blueprint for the ASP.NET Core 8.0 backend. Read this file only for backend sprints.

---

## 1. Scope & Dependency Rule

- Clean Architecture with strict dependency inversion.
- `Domain` has **zero** external package references (no EF Core, no ASP.NET Core).
- `Application` depends on `Domain` only; it owns interfaces, DTOs, validators, and use-case services.
- `Infrastructure` depends on `Application` + `Domain`; it implements persistence, identity, storage, realtime, and background jobs.
- `API` depends on `Application` + `Infrastructure`; it owns controllers, hubs, middleware, and composition root.
- Tests may reference all projects.

```
API ──▶ Infrastructure ──▶ Application ──▶ Domain
 └──────────────▶ Application ─────────────▶ Domain
```

---

## 2. Solution & Folder Tree

```
backend/
├── FoodRedistribution.sln
├── src/
│   ├── FoodRedistribution.Domain/
│   │   ├── Common/
│   │   │   ├── BaseEntity.cs              # Guid Id, CreatedAtUtc, UpdatedAtUtc
│   │   │   └── DomainException.cs
│   │   ├── Entities/
│   │   │   ├── User.cs
│   │   │   ├── VerificationDocument.cs
│   │   │   ├── FoodListing.cs
│   │   │   ├── Reservation.cs
│   │   │   ├── RefreshToken.cs
│   │   │   └── AuditLog.cs
│   │   └── Enums/
│   │       ├── UserRole.cs
│   │       ├── VerificationStatus.cs
│   │       ├── FoodCategory.cs
│   │       ├── StorageCondition.cs
│   │       ├── ListingStatus.cs
│   │       └── ReservationStatus.cs
│   ├── FoodRedistribution.Application/
│   │   ├── Common/
│   │   │   ├── Interfaces/
│   │   │   │   ├── IAppDbContext.cs
│   │   │   │   ├── IJwtTokenService.cs
│   │   │   │   ├── IPasswordHasher.cs
│   │   │   │   ├── IKycStorage.cs
│   │   │   │   ├── ICurrentUserService.cs
│   │   │   │   ├── IDateTimeProvider.cs
│   │   │   │   ├── IOtpGenerator.cs
│   │   │   │   ├── IAuditWriter.cs
│   │   │   │   └── IRealtimePublisher.cs
│   │   │   ├── Models/
│   │   │   │   ├── PagedResult.cs
│   │   │   │   └── Result.cs
│   │   │   └── Exceptions/
│   │   │       ├── NotFoundException.cs
│   │   │       ├── ConflictException.cs
│   │   │       └── ForbiddenException.cs
│   │   ├── DTOs/
│   │   │   ├── Auth/
│   │   │   ├── Listings/
│   │   │   ├── Reservations/
│   │   │   └── Admin/
│   │   ├── Features/
│   │   │   ├── Auth/
│   │   │   ├── Listings/
│   │   │   ├── Reservations/
│   │   │   └── Admin/
│   │   ├── Validators/                    # FluentValidation rules per request DTO
│   │   └── DependencyInjection.cs
│   ├── FoodRedistribution.Infrastructure/
│   │   ├── Persistence/
│   │   │   ├── AppDbContext.cs
│   │   │   ├── Configurations/            # IEntityTypeConfiguration per entity
│   │   │   ├── Migrations/
│   │   │   └── DbInitializer.cs
│   │   ├── Identity/
│   │   │   ├── JwtTokenService.cs
│   │   │   └── BcryptPasswordHasher.cs
│   │   ├── Storage/
│   │   │   └── LocalKycStorage.cs
│   │   ├── Realtime/
│   │   │   └── SignalRRealtimePublisher.cs
│   │   ├── Services/
│   │   │   ├── OtpGenerator.cs
│   │   │   └── ListingExpiryBackgroundService.cs
│   │   └── DependencyInjection.cs
│   └── FoodRedistribution.API/
│       ├── Controllers/
│       │   ├── AuthController.cs
│       │   ├── ListingsController.cs
│       │   ├── ReservationsController.cs
│       │   └── AdminController.cs
│       ├── Hubs/
│       │   └── FoodRescueHub.cs
│       ├── Middleware/
│       │   ├── ExceptionHandlingMiddleware.cs
│       │   └── SecurityHeadersMiddleware.cs
│       ├── Extensions/
│       │   ├── ClaimsPrincipalExtensions.cs
│       │   └── ServiceCollectionExtensions.cs
│       ├── Program.cs
│       ├── appsettings.json
│       └── appsettings.Development.json
└── tests/
    └── FoodRedistribution.Tests/
        ├── Unit/
        │   ├── Reservations/
        │   ├── Auth/
        │   └── Listings/
        ├── Integration/
        │   ├── ApiFactory.cs
        │   └── Endpoints/
        └── FoodRedistribution.Tests.csproj
```

### Package boundaries

| Project | Key packages |
|---|---|
| Domain | none |
| Application | FluentValidation, Microsoft.Extensions.DependencyInjection.Abstractions |
| Infrastructure | Microsoft.EntityFrameworkCore.SqlServer, Microsoft.EntityFrameworkCore.Design, BCrypt.Net-Next, Microsoft.Extensions.Hosting.Abstractions |
| API | Microsoft.AspNetCore.Authentication.JwtBearer, Serilog.AspNetCore, Swashbuckle.AspNetCore, FluentValidation.AspNetCore |
| Tests | xunit, FluentAssertions, NSubstitute, Microsoft.AspNetCore.Mvc.Testing, Microsoft.EntityFrameworkCore.Sqlite |

---

## 3. Enums (serialized as strings globally)

```csharp
public enum UserRole { FoodDonor, VerifiedNGO, Admin }

public enum VerificationStatus { Pending, Approved, Rejected }

public enum FoodCategory { CookedMeals, Bakery, RawProduce, Packaged }

public enum StorageCondition { HotPacked, Refrigerated, Ambient }

public enum ListingStatus { Available, PartiallyReserved, Reserved, Completed, Expired }

public enum ReservationStatus { Reserved, PickedUp, Cancelled, RejectedStale }
```

- `JsonStringEnumConverter` is registered in `Program.cs` `AddControllers().AddJsonOptions(...)` and applied to SignalR payloads too.
- Enums are never stored or transmitted as integers.

---

## 4. Entity Schemas

All timestamps are `DateTime` in UTC (`datetime2`, suffix `Utc`). All `Guid` PKs are client-side generated.

### 4.1 BaseEntity

```csharp
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
}
```

### 4.2 User

```csharp
public class User : BaseEntity
{
    public string FullName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;              // unique, normalized lowercase
    public string PasswordHash { get; set; } = string.Empty;       // BCrypt, work factor 12
    public string PhoneNumber { get; set; } = string.Empty;
    public UserRole Role { get; set; }
    public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.Pending;
    public string? FssaiLicenseNumber { get; set; }                // FoodDonor
    public string? TradeOrGstNumber { get; set; }                  // FoodDonor
    public string? NgoRegistrationNumber { get; set; }             // VerifiedNGO (Darpan)
    public string? DistributingAgencyName { get; set; }            // VerifiedNGO
    public int? MaxServingCapacity { get; set; }                   // VerifiedNGO, >= 1
    public decimal HygieneScore { get; set; } = 100m;              // 0..100, decimal(5,2)
    public bool IsActive { get; set; } = true;
    public double? Latitude { get; set; }                          // decimal(9,6)
    public double? Longitude { get; set; }                         // decimal(9,6)
    public string? RejectionReason { get; set; }
}
```

Rules:
- Role-specific required fields are enforced by `RegisterDonorValidator` / `RegisterNgoValidator`, not by nullable columns.
- `Email` has a unique index. `HygieneScore` is clamped to `[0, 100]`.
- `Admin` accounts are seeded only; public registration rejects `Admin`.

### 4.3 VerificationDocument

```csharp
public class VerificationDocument : BaseEntity
{
    public Guid UserId { get; set; }                    // FK -> User
    public string OriginalFileName { get; set; } = string.Empty;
    public string StoredFileName { get; set; } = string.Empty;  // GUID + validated extension
    public string ContentType { get; set; } = string.Empty;     // application/pdf, image/jpeg, image/png
    public long FileSizeBytes { get; set; }                     // <= 5 * 1024 * 1024
    public string Sha256Hash { get; set; } = string.Empty;      // integrity fingerprint
    public User User { get; set; } = null!;
}
```

Storage rules:
- Physical path: `App_Data/kyc-documents/{StoredFileName}` — never under `wwwroot`, never statically served.
- Accept only `.pdf`, `.jpg`, `.jpeg`, `.png`; validate **magic bytes**, not just extension/MIME.
- Max 5 MB per file; reject empty files; sanitize the original name for display only.
- Streamed only by `GET /api/admin/users/{id}/documents/{documentId}` after role check; response uses `FileStreamResult` with `Content-Disposition: attachment` (or inline for preview) and `Cache-Control: no-store`.
- Delete physical files when a user is deleted or documents are replaced during resubmission.

### 4.4 FoodListing

```csharp
public class FoodListing : BaseEntity
{
    public Guid DonorId { get; set; }                        // FK -> User (FoodDonor)
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public FoodCategory FoodCategory { get; set; }
    public int TotalServings { get; set; }                   // > 0
    public int RemainingServings { get; set; }               // 0..TotalServings
    public StorageCondition StorageCondition { get; set; }
    public bool HygieneConfirmed { get; set; }               // must be true
    public DateTime PreparedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }               // > PreparedAtUtc
    public string PickupAddress { get; set; } = string.Empty;
    public double Latitude { get; set; }                     // decimal(9,6)
    public double Longitude { get; set; }                    // decimal(9,6)
    public ListingStatus Status { get; set; } = ListingStatus.Available;
    [Timestamp] public byte[] RowVersion { get; set; } = Array.Empty<byte>();
    public User Donor { get; set; } = null!;
    public ICollection<Reservation> Reservations { get; set; } = new List<Reservation>();
}
```

Indexes: `(Status, ExpiresAtUtc)`, `(DonorId, CreatedAtUtc)`, `(Latitude, Longitude)` for bounding-box prefilter.

### 4.5 Reservation

```csharp
public class Reservation : BaseEntity
{
    public Guid ListingId { get; set; }                       // FK -> FoodListing
    public Guid NgoId { get; set; }                           // FK -> User (VerifiedNGO)
    public int ClaimedServings { get; set; }                  // >= 1
    public string AssignedVolunteerName { get; set; } = string.Empty;
    public string PickupOtpCode { get; set; } = string.Empty; // exactly 6 digits, never listed to donors
    public ReservationStatus Status { get; set; } = ReservationStatus.Reserved;
    public bool? FreshnessVerified { get; set; }              // set at handover
    public string? QualityRemarks { get; set; }
    public DateTime ClaimedAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
    public FoodListing Listing { get; set; } = null!;
    public User Ngo { get; set; } = null!;
}
```

Indexes: `(ListingId, Status)`, `(NgoId, Status)`. Filtered unique index on `(ListingId, NgoId)` where `Status = 'Reserved'` prevents duplicate active claims by the same NGO.

### 4.6 RefreshToken

```csharp
public class RefreshToken : BaseEntity
{
    public Guid UserId { get; set; }
    public string TokenHash { get; set; } = string.Empty;     // SHA-256 of the opaque token
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public string? ReplacedByTokenHash { get; set; }
    public string? CreatedByIp { get; set; }
    public string? RevokedByIp { get; set; }
    public bool IsActive => RevokedAtUtc is null && ExpiresAtUtc > DateTime.UtcNow;
}
```

### 4.7 AuditLog (append-only)

```csharp
public class AuditLog
{
    public long Id { get; set; }                              // identity
    public Guid? ActorUserId { get; set; }
    public string? ActorRole { get; set; }
    public string Action { get; set; } = string.Empty;        // e.g. UserApproved, StaleFoodRejected
    public string EntityType { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public string? DetailsJson { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
```

- No update/delete APIs or EF `SaveChanges` paths may modify `AuditLogs`.
- `AppDbContext.SaveChangesAsync` throws if any `AuditLog` entry is `Modified` or `Deleted`.
- Never log passwords, tokens, OTPs, or raw KYC bytes.

---

## 5. Capacity-Based Multi-NGO Split

### Claim transaction (`POST /api/reservations`)

1. Authenticate; require `Role == VerifiedNGO`, `VerificationStatus == Approved`, `IsActive`.
2. Load listing; reject if `Status` not in `{Available, PartiallyReserved}` or `ExpiresAtUtc <= UtcNow` → `409 Conflict`.
3. `requestedServings` must be `1 <= requested <= min(RemainingServings, Ngo.MaxServingCapacity)`; otherwise `409` (over-capacity) or `400` (invalid).
4. Open an explicit SQL Server transaction (ReadCommitted) and re-validate capacity inside it.
5. `RemainingServings -= requestedServings`; derive status:
   - `RemainingServings > 0` → `PartiallyReserved`
   - `RemainingServings == 0` → `Reserved`
6. Insert `Reservation` with a freshly generated 6-digit OTP, `Status = Reserved`, `ClaimedAtUtc = UtcNow`.
7. `SaveChangesAsync` using the listing's original `RowVersion`.
8. `DbUpdateConcurrencyException` → rollback → `409 Conflict` with `ProblemDetails` code `LISTING_CONCURRENCY_CONFLICT`.
9. Commit, then publish `ListingUpdated` (post-commit only).

`TotalServings` is immutable after creation. `RemainingServings` is only changed by claim, cancel, and stale rejection paths.

### Cancellation (`POST /api/reservations/{id}/cancel`)

- Allowed only for the owning NGO while `Status == Reserved` and before handover.
- Lock the listing row; restore `RemainingServings += ClaimedServings` (capped at `TotalServings`).
- Recompute listing status: `Available` if fully restored, else `PartiallyReserved`; never revive an `Expired`/`Completed` listing.
- Set reservation `Cancelled`; commit; publish `ListingUpdated`.

### Invariants

- `0 <= RemainingServings <= TotalServings` always.
- `Sum(active claims) + RemainingServings == TotalServings`.
- `ListingStatus.Completed` only when all servings are claimed and every reservation is terminal (`PickedUp`, `RejectedStale`, `Cancelled`) with at least one `PickedUp`.
- `ListingStatus.Expired` is terminal; no claims or revivals.

---

## 6. Freshness & OTP Handover

- OTP: `RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6")` (leading zeros preserved).
- Returned only in the owning NGO's reservation DTO (`GET /api/reservations/mine`). Never in listing responses, never logged.
- Handover: `POST /api/reservations/{id}/handover` with `{ otpCode, freshnessVerified, qualityRemarks }`.
- Authorization: owning donor only; reservation must be `Reserved`.
- OTP comparison uses fixed-time equality; mismatch → `400` (do not reveal expected value).
- Fresh (`freshnessVerified == true`):
  - `Status = PickedUp`, `FreshnessVerified = true`, `CompletedAtUtc = UtcNow`.
  - If all servings claimed and all reservations terminal → listing `Completed`.
- Stale (`freshnessVerified == false`):
  - `Status = RejectedStale`, `FreshnessVerified = false`; `QualityRemarks` required.
  - Donor `HygieneScore = max(0, score - 10)` (penalty configurable via `Quality:HygienePenalty`).
  - Write append-only audit entry `StaleFoodRejected`; broadcast `QualityAlertLogged` to `Admins` and the donor's user group.
  - Listing servings are **not** restored (food was rejected); listing status is recomputed only for completion/expiry.
- All writes commit before SignalR events are dispatched.

---

## 7. SignalR

- Hub route: `/hubs/food-rescue`.
- JWT via `access_token` query string for WebSocket; `OnMessageReceived` reads it when the path starts with `/hubs`.
- Groups on connect:
  - `VerifiedNGOs` — approved, active NGOs.
  - `Admins` — admin accounts.
  - `user:{userId}` — every authenticated user (donor-specific updates).
- Hub methods are read-only; clients cannot trigger server mutations through the hub.
- Event contracts (camelCase JSON, enums as strings):

| Event | Payload |
|---|---|
| `NewListingAvailable` | `{ listingId, title, foodCategory, totalServings, remainingServings, storageCondition, expiresAtUtc, pickupAddress, latitude, longitude }` |
| `ListingUpdated` | `{ listingId, remainingServings, status, expiresAtUtc }` |
| `ListingExpired` | `{ listingId, expiredAtUtc }` |
| `QualityAlertLogged` | `{ reservationId, listingId, donorId, ngoId, hygieneScore, qualityRemarks, loggedAtUtc }` |

- Publish strictly **after** `SaveChangesAsync` succeeds, via `IHubContext<FoodRescueHub>` behind `IRealtimePublisher`.
- `NewListingAvailable` → `VerifiedNGOs`; `ListingUpdated` → `VerifiedNGOs` + `user:{donorId}`; `QualityAlertLogged` → `Admins` + `user:{donorId}` + `user:{ngoId}`.

---

## 8. Background Worker

`ListingExpiryBackgroundService : BackgroundService`
- Runs every 30 seconds aligned to UTC boundaries (`DateTime.UtcNow.Second < 30` delay adjustment).
- Creates a scope per tick; loads listings with `Status in {Available, PartiallyReserved, Reserved}` and `ExpiresAtUtc <= UtcNow`.
- Marks them `Expired`, cancels still-`Reserved` reservations as `Cancelled` **without** restoring servings (expired food is not re-listed), writes audit entries, publishes `ListingExpired`.
- Idempotent: concurrent instances must not double-expire (`RowVersion` + status predicate in `ExecuteUpdate`).
- Failures are logged with Serilog and never crash the host.

---

## 9. REST API Endpoint Map

| Method | Route | Access | Purpose |
|---|---|---|---|
| POST | `/api/auth/register` | Anonymous | Multipart donor/NGO registration + KYC upload |
| POST | `/api/auth/login` | Anonymous | Access + refresh token pair |
| POST | `/api/auth/refresh` | Refresh token | Rotate token pair (reuse detection revokes family) |
| POST | `/api/auth/logout` | Authenticated | Revoke current refresh token |
| GET | `/api/auth/me` | Authenticated | Profile, role, verification status |
| POST | `/api/auth/resubmit-kyc` | Pending/Rejected | Replace KYC documents, reset to `Pending` |
| GET | `/api/listings` | Approved NGO/Admin | Available feed; `lat`, `lng`, `radiusKm`, `category`, `sort=nearest\|expiring`; returns `distanceKm` |
| GET | `/api/listings/{id}` | Authenticated | Listing detail |
| GET | `/api/listings/mine` | FoodDonor | Donor's listings + reservations |
| POST | `/api/listings` | Approved FoodDonor | Create listing |
| PUT | `/api/listings/{id}` | Owning FoodDonor | Update while zero reservations |
| DELETE | `/api/listings/{id}` | Owning FoodDonor | Cancel listing while zero reservations |
| POST | `/api/reservations` | Approved NGO | Atomic capacity claim (`409` on conflict/over-capacity) |
| GET | `/api/reservations/mine` | Approved NGO | Claims incl. `pickupOtpCode` |
| POST | `/api/reservations/{id}/cancel` | Owning NGO | Cancel claim, restore servings |
| GET | `/api/listings/{id}/reservations` | Owning FoodDonor | Split reservations per NGO |
| POST | `/api/reservations/{id}/handover` | Owning FoodDonor | OTP + freshness verification |
| GET | `/api/admin/users` | Admin | `status`, `role`, `search`, paging |
| GET | `/api/admin/users/{id}` | Admin | Profile + document metadata |
| GET | `/api/admin/users/{id}/documents/{documentId}` | Admin | Stream KYC file |
| POST | `/api/admin/users/{id}/approve` | Admin | Approve account |
| POST | `/api/admin/users/{id}/reject` | Admin | Reject with reason |
| POST | `/api/admin/users/{id}/deactivate` | Admin | Deactivate account |
| GET | `/api/admin/analytics/waste` | Admin | Rescued servings, mitigation %, stale count, timeline |
| GET | `/api/admin/audit-logs` | Admin | Searchable, paged, read-only |

Conventions: pagination `page`/`pageSize` (max 100) → `PagedResult<T>`; errors as RFC 7807 `ProblemDetails` with `traceId`; dates ISO 8601 UTC (`Z`); enums as strings.

### Haversine distance

- Accept `lat`, `lng`, optional `radiusKm` (default 25, max 100).
- Prefilter with a bounding box on `(Latitude, Longitude)`, then compute Haversine (`R = 6371 km`) for `distanceKm` and sorting.
- Listings without coordinates are excluded from distance-sorted results but remain visible in the admin view.

---

## 10. Auth & Security

- Access token: JWT HS256, 15-minute lifetime; claims `sub`, `email`, `role`, `verification_status`, `name`, `jti`.
- Refresh token: opaque 256-bit random, SHA-256 hashed at rest, 7-day lifetime, rotation on use; reuse of a rotated token revokes the whole family and logs an audit event.
- BCrypt work factor 12; password min 8 chars with upper/lower/digit; never echo hashes.
- Login returns generic `401` for unknown email or bad password; account `Pending`/`Rejected`/inactive returns `403` with a clear ProblemDetails code.
- KYC endpoints accept multipart form data; limit request body to ~20 MB and per-file 5 MB; magic-byte validation.
- CORS in Development: `http://localhost:4200` only, credentials allowed, SignalR headers permitted.
- Rate limiting: `/api/auth/*` fixed window (10/min/IP); other endpoints standard.
- Security headers: `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: no-referrer`, restrictive CSP for API responses.
- Swagger enabled only in Development.

---

## 11. Validation, Errors & Serialization

- FluentValidation validators live in `Application/Validators`; API runs them automatically and maps failures to `400` `ValidationProblemDetails`.
- Global exception middleware maps:
  - `ValidationException` → 400
  - `NotFoundException` → 404
  - `ForbiddenException` → 403
  - `ConflictException` / `DbUpdateConcurrencyException` → 409
  - unhandled → 500 (generic message + `traceId`; details only in logs)
- `ProblemDetails` codes: `LISTING_CONCURRENCY_CONFLICT`, `LISTING_OVER_CAPACITY`, `LISTING_EXPIRED`, `INVALID_OTP`, `ACCOUNT_PENDING`, `ACCOUNT_REJECTED`, `ACCOUNT_INACTIVE`.
- `JsonStringEnumConverter` global; `DateTime` values are UTC and serialized with `Z`.
- Serilog: console + rolling file (`logs/`), request logging with method/path/status/elapsed, no PII or secrets.

---

## 12. Persistence, Migrations & Kolkata Seed Data

- Connection string in `appsettings.Development.json`: SQL Server LocalDB (`Server=(localdb)\\MSSQLLocalDB;Database=FoodRedistributionDb;Trusted_Connection=True;MultipleActiveResultSets=true`).
- Migrations live in `Infrastructure/Persistence/Migrations`; apply with:
  ```
  dotnet ef migrations add <Name> -p backend/src/FoodRedistribution.Infrastructure -s backend/src/FoodRedistribution.API
  dotnet ef database update -p backend/src/FoodRedistribution.Infrastructure -s backend/src/FoodRedistribution.API
  ```
- `DbInitializer` runs in Development only, is idempotent, and seeds the local demo accounts with fixed Development passwords (`Admin@123`, `Donor@123`, `Ngo@123`); existing demo accounts are re-hashed in place if their stored hash does not match.
- Seed accounts: 1 `Admin`, 2 `FoodDonor` (approved + pending), 3 `VerifiedNGO` (approved, approved, pending) with `MaxServingCapacity` 40–150.
- Seed listings (8–12) around Kolkata: Salt Lake Sector V (22.5867, 88.4172), Park Street (22.5535, 88.3520), Ballygunge (22.5240, 88.3650), New Town (22.5800, 88.4600), Gariahat (22.5170, 88.3660), Shyambazar (22.6000, 88.3700), Howrah (22.5839, 88.3425), Behala (22.4980, 88.3150).
- Mix of statuses (`Available`, `PartiallyReserved`, `Reserved`, `Expired`), storage conditions, categories, and expiry windows (2–24 h). Seed 5–8 reservations covering `Reserved`, `PickedUp`, `RejectedStale` (with a hygiene-score reduction and audit entry).
- Seed `AuditLogs` for approvals and stale rejections so the admin console is populated on first run.

---

## 13. Testing Strategy

- Unit (xUnit + FluentAssertions + NSubstitute):
  - Capacity split: exact fit, partial, over-capacity, race (`DbUpdateConcurrencyException` → 409), duplicate active claim by same NGO.
  - Cancellation restores servings and recomputes status; expired listings never revive.
  - Handover: valid OTP/fresh, invalid OTP, stale path reduces hygiene score and writes audit.
  - OTP generator returns exactly 6 digits (including leading zeros).
  - Expiry worker marks only due listings and is idempotent.
- Integration (`WebApplicationFactory` + SQLite in-memory or LocalDB):
  - Register → admin approve → login → post listing → NGO claim → handover.
  - 409 conflict under simulated concurrency.
  - KYC upload magic-byte rejection and 5 MB limit.
  - Authorization matrix per role and verification status.
- Run `dotnet test` before declaring any backend sprint complete.

---

## 14. Sprint Verification

```
dotnet build backend/FoodRedistribution.sln
dotnet test  backend/FoodRedistribution.sln
```

- No `UseHttpsRedirection()` in Development.
- No secrets, LocalDB files, or `App_Data/kyc-documents/` committed.
