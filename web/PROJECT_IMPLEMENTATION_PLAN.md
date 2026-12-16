# Healthcare ERP – React Frontend Implementation Plan

Date: 2026-12-12. Scope: this folder only (`medical-erp-web2/medical-erp-web`). The backend
(`healthcare-erp-backend/backend`) was read but never changed. Only `docs/` on the
`backend-update` branch was read from GitHub. Docker files were not opened.

Rule for every conflict below: **the backend source wins over the docs and over the existing frontend.**

---

## 1. Current frontend architecture

| Area | What exists |
|---|---|
| Stack | Vite 8, React 19, TypeScript 6, MUI 9 (+ RTL via stylis), TanStack Query 5, Zustand 5, react-router 7, react-hook-form + zod, i18next (Arabic default), SignalR, Jitsi SDK |
| Tooling | `tsc -b`, `oxlint`, `vitest` + Testing Library + jsdom. No Playwright. |
| Routing | `src/app/router/routeRegistry.tsx` is the single source for routes **and** the sidebar. Each entry has `access` (roles / module / permission) checked by `RouteGuard`. |
| Layout | `AppShell` (navbar + sidebar + outlet), `AuthLayout` for login. |
| API | `src/shared/api/client.ts` (`apiFetch`, `/api` base, refresh on 401, ApiError with backend `code`). One `*Api.ts` per feature plus query-key factories and hooks. |
| Shared UI | PageHeader/HeroBanner, DataTable (table + mobile cards), FilterBar, StatusBadge, ConfirmDialog, EmptyState, ErrorState, LoadingState, StatCard, Toast. |
| i18n | `src/shared/i18n/locales/{ar,en}.ts` + module files under `locales/modules/`, parity test keeps both languages identical in keys. |
| Features | access-control, admin, auth, consultation, hospital-bookings, notifications (+ new: session, inpatient, registry, frontdesk, reports, tenant-admin). |

## 2. Backend summary (what the UI must follow)

- Modular monolith: Core, Consultations, HospitalBookings, Inpatient, Accounting (foundation). Surgery, Pharmacy, HR, Laboratory have **no endpoints** → no UI.
- JSON camelCase; enums are PascalCase strings; error envelope `{success,statusCode,code,message,errors,traceId}`; paging `PagedResult<T>` with `pageNumber`/`pageSize` ≤ 100.
- Auth: 15-minute JWT + rotating refresh token. 401 `SESSION_EXPIRED` is refreshable; `SESSION_REVOKED` / `TENANT_DEACTIVATED` are terminal.
- Authorization is **role policies only** — the backend issues no permission keys. Tenant module gate answers 403 `MODULE_NOT_ENABLED` / `SUBSCRIPTION_INACTIVE`; ReadOnly modules allow reads only.
- Multi-institution: one user belongs to one tenant. Inside the tenant, staff work in a **branch** (hospital center) chosen per session (`POST /core/auth/select-branch`). There is no tenant switching.
- Legal gate: TenantAdmin (and patients) get 403 `LEGAL_ACCEPTANCE_REQUIRED` on many writes until pending legal documents are accepted.
- `Idempotency-Key` is optional; recommended on all create / money writes.

## 3. Coverage matrix (backend capability → frontend status)

| Backend area | Before this work | Plan |
|---|---|---|
| Login / refresh / logout | Works, refresh at expiry, double-refresh race | **Fixed**: shared single-flight refresh 60 s early, terminal 401 handling |
| Profile `/core/me`, modules | Called non-existent `/core/access/me/entitlements` (fell back to "allow everything") | **Fixed**: real `/core/me`, module access levels, read-only banner |
| Branch selection / switch | Missing | **Added**: forced selection dialog + navbar switcher |
| Legal acceptance | Missing (TenantAdmin blocked silently) | **Added**: pending-documents dialog, auto-reopens on 403 |
| Consultations (cases, chat, video, slots, payments, herbs) | Mostly works; 6 broken calls (see §4) | Fix calls |
| SuperAdmin console (consultants, tenants, users, payments) | Works; provision/verify requests always fail | Fix request bodies |
| Hospital directory, slots, bookings, visits | Works; enum/type drift | Fix drift |
| Revenue page | Calls non-existent `/hospital-bookings/revenue/*` | Rebuild on reports engine `hospital.revenue` |
| Tenant staff page | Calls non-existent `/hospital-bookings/staff/*` | Rebuild on `/tenant/staff` |
| Inpatient (beds, admissions, nursing, meds, handover…) | **No UI** | **New module** |
| Patient registry (search, register, merge, dependents, consents) | No UI | New pages |
| Front desk ops (cash drawer, queue/call-in, receipts, waitlist, feedback) | No UI | New pages / actions |
| Schedule rules (working hours, blocks, follow-up policy) | No UI | New page |
| Reports engine (catalog, run, export, saved) | No UI (old ReportsPage uses visit report only) | New page |
| Tenant admin (devices, sessions, branding, refund settings, legal status, subscription) | No UI | New pages |
| My account (sessions, notification preferences) | No UI | New page |
| Accounting `/api/billing/*` (services, payers, price lists, running bills) | No UI | **Decision needed** (Billing restriction) |
| Nurse role | Could log in but had no home page | Nurse home = Inpatient ward work |

## 4. Broken integrations found (all verified against backend source)

| # | Frontend call | Backend reality | Fix |
|---|---|---|---|
| 1 | `POST /consultations/{id}/video-token` | `POST /consultations/{id}/join-video` (`tokenExpiresAtUtc`, `isModerator`) | Switch |
| 2 | multipart `POST /consultations/{id}/attachments` | ticket flow: `attachments/uploads` → upload bytes → `/confirm` | Rewrite |
| 3 | attachment download as blob | returns JSON with signed `links.url` | Rewrite |
| 4 | `POST /consultations/{id}/red-flag-review` | no equivalent | Remove UI |
| 5 | `GET /consultations/earnings/summary` | `GET /consultants/me/earnings` (ledger + balances) | Rebuild page |
| 6 | `POST /consultations/consultants/{id}/verify` | `POST /admin/consultants/{id}/verify`, reason required | Fix path + reason |
| 7 | `/hospital-bookings/revenue/*` | report `hospital.revenue` | Rebuild |
| 8 | `/hospital-bookings/staff/*` | `/tenant/staff`; no per-doctor fee; no reception→hospital assignment | Rebuild / remove |
| 9 | provision consultant without `commissionPercent` | required 0–100 | Add field |
| 10 | profile upsert sends `licenseNumber` | needs `syndicateLicenseNumber` | Fix |
| 11 | video response `expiresAtUtc` | `tokenExpiresAtUtc` | Fix |
| 12 | research analytics optional `from`/`to` + 3 extra filters | both required, filters rejected | Fix |
| 13 | `tenantSettingsApi` departments as strings | objects | Fix type |

## 5. Pages to build (route → backend)

All under `/app`. Access = backend policy roles; module = tenant module gate.

**Inpatient** (module `inpatient`)
- `inpatient/bed-board` – `GET /inpatient/bed-board?branchId` (+ bed actions mark-clean / out-of-service / back-in-service). Roles: TenantStaff.
- `inpatient/admission-requests` – list/create/cancel. TenantStaff read; create TenantAdmin/Reception/Doctor.
- `inpatient/admissions` – list, admit. `inpatient/admissions/:id` – detail with tabs: overview & history, care team, transfer, deposits (desk), vitals + NEWS2 alerts, medication orders / schedule / administration, notes, tasks, procedures & consumables, discharge order / discharge / cancel.
- `inpatient/handover` – Nurse only: ward draft, start, give, acknowledge.
- `inpatient/setup` – TenantAdmin: room types, wards, rooms, beds, settings.

**Hospital front desk / registry** (module `hospitalBookings`)
- `registry/patients` + `registry/patients/:id` – search, register, duplicates, merge/undo, dependents, consents.
- `front-desk/cash-drawer` – open/current/close shifts, shift list.
- `front-desk/queue` – queue display and call-in.
- `front-desk/waitlist`, `front-desk/feedback`.
- `hospital-bookings/schedule-rules` – working hours, follow-up policy, schedule blocks.
- Booking detail gets: receipt / queue-ticket prints, desk refund, care team.

**Reports** – `reports` – catalog, run with period/group/measures, CSV export (async), saved reports.

**Tenant admin** – `tenant/devices`, `tenant/sessions` (staff sessions + branch activity), `tenant/branding`, `tenant/refund-settings`, `tenant/legal-status`, `tenant/subscription` (read-only).

**My account** – `account` – my sessions (sign out), notification preferences.

## 6. Authentication & authorization approach

- Single source: `/core/me` → role, tenant, branch, modules. Route access = roles + module (no invented permissions).
- Read-only modules: banner + write buttons disabled where the endpoint is not `AllowWhenModuleReadOnly`.
- Every write maps backend error codes to localized messages (`shared/api/errorMessage.ts`). No success toast without a 2xx.
- Buttons are hidden when the role can never succeed; per-record rules the backend decides (e.g. "attending doctor only") are left to the backend and surfaced as clear errors.

## 7. Multi-institution

- Tenant = institution (fixed per user). Branch = hospital center, selected per session.
- Branch-scoped screens (bed board, wards, cash drawer, queue) default to the session branch and let the user pick another branch of the same tenant only where the backend accepts a `branchId` parameter.
- After a branch switch all queries are dropped and refetched with the new token.

## 8. Localization & RTL

- Arabic default, English available; every new string goes into module locale files for both languages; parity test enforces equal keys.
- Layout uses MUI logical props so RTL/LTR mirror correctly. Dates/numbers through `shared/utils/format.ts`.

## 9. UI/UX direction

- Keep the existing medical blue (#2563EB) / white / navy sidebar system; dense, calm, data-first tables; status chips with consistent tones; tablet/mobile card layouts through `DataTable.renderCard`.
- Clinical safety cues: NEWS2 band colors, high-alert medication markers, overdue dose highlighting.

## 10. Testing strategy

- Keep `tsc -b`, `oxlint`, `vitest run`, `vite build` green.
- Update tests broken by the foundation changes (entitlements now from `/core/me`, refresh, idempotency).
- Add unit tests for new API mappers and key flows (error mapping, bed board grouping, admission actions visibility).
- No Playwright (not installed; would need approval).

## 11. Risks and backend gaps (documented, not fixed)

- No room/bed list endpoint – bed setup relies on the bed board.
- Bed reservation / admission-request expiry never triggered (Reserved / Expired states unreachable).
- Early-warning exclusion state is not returned by any endpoint.
- `GET /inpatient/handovers` returns `entries: []`; details need `GET /handovers/{id}`.
- Some boolean/enum request fields default silently when omitted – the UI always sends them.
- Malformed body error code differs by environment (`BAD_REQUEST` vs `INVALID_DATA_FORMAT`).
- No per-doctor consultation fee and no reception→hospital assignment exist anymore.
- `planName` / subscription status are not on `/core/me`; read `/tenant/subscription` instead.

## 12. Phases

1. Foundation (done): access via `/core/me`, refresh, idempotency, branch, legal, read-only banner, shared error/pager/mutation helpers.
2. Fix broken integrations (§4).
3. Inpatient module.
4. Registry + front desk + schedule rules.
5. Reports engine + revenue rebuild.
6. Tenant admin + my account.
7. Tests, lint, type check, build, responsive/RTL review, final report.

## 13. Open decisions for the product owner

1. **Accounting / Billing UI** – backend has `/api/billing/*` (services, payers, price lists, running bills). The brief forbids new Billing pages not already present. Default: **no new Billing pages**; doctor fees stay per-slot `consultationFee`.
2. **Skills / Playwright** – evaluated only; nothing installed.
