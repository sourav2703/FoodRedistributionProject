# Food Redistribution Portal — Constitution

## Project
- **Real-Time Dynamic Food Redistribution and Surplus Waste Mitigation Web Portal** (BITS Pilani M.Tech Dissertation).
- Repository root: `E:\FoodRedistributionProject`.

## Stack
- Backend: ASP.NET Core 8.0 Web API (C# 12, EF Core 8, SQL Server LocalDB, SignalR, FluentValidation, Serilog, xUnit).
- Frontend: Angular 18+ (Standalone, Signals, RxJS, PrimeNG 18 Aura + primeicons, custom CSS3 — no Bootstrap, `@angular/animations` + animate.css, Chart.js, Leaflet + OpenStreetMap, `@microsoft/signalr`).

## Local Ports & Dev Rules
- Backend HTTP `http://localhost:5163`; frontend `http://localhost:4200`.
- NEVER enable `UseHttpsRedirection()` in Development so the Angular dev proxy avoids CORS 307 redirects.
- Global `JsonStringEnumConverter` for all enums; strict UTC timestamps everywhere.
- RFC 7807 `ProblemDetails` global exception middleware; BCrypt password hashing.
- JWT Access + revocable Refresh tokens; append-only `AuditLogs`.

## Modular Spec Pointers
- Read `docs/BACKEND_SPEC.md` ONLY when working on backend sprints.
- Read `docs/FRONTEND_SPEC.md` ONLY when working on frontend sprints.

## Strict Token-Saving & Agent Rules
- Never scan `bin/`, `obj/`, `node_modules/`, or `package-lock.json`. Read only files required for the current sprint.
- Make surgical edits; do not refactor untouched files or invent unrequested features.
- Keep chat responses under 6 short bullets (changed files + build/test result only; no full code dumps).
- Verification: `dotnet build`, `dotnet test` (backend); `npm run build` (frontend).
