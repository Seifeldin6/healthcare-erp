# Medical ERP Web v2 — Step 8 (pharmacist dashboard)

A from-scratch rebuild of the React frontend, built against the real .NET
backend (see `../API_CONTRACT.md`). There are intentionally **no mocks** in
this project: no `VITE_USE_MOCKS`, no mock repositories, no fake accounts.
If the backend is not running, the home page says the backend is
unreachable instead of rendering fake data.

## Scope decision — STAFF-ONLY console (no patient in React)

**The patient does NOT use this web console.** The patient lives in
the Flutter mobile app (a teammate's app), not in React. This console
is for medical staff only (Pharmacist, Doctor, TenantAdmin,
SuperAdmin):

- **Login:** `POST /core/auth/login` returning role `Patient` is
  rejected in `authService` with `PatientNotAllowedError` — **no
  session is stored** — and the form shows a staff-only message
  (`auth.login.staffOnly`): "هذه المنصة للطاقم الطبي فقط — المريض
  يستخدم تطبيق الموبايل." The login form itself stays for staff.
- **Routes:** `/app/consultations` and `/app/consultations/:id`
  require the `consultation` module + a staff role (`STAFF_ROLES` in
  `policy.ts`); a patient token that somehow reached them gets
  `/unauthorized`. The dashboard stays pharmacist-only. There is no
  patient rule in `evaluateAccess` any more.
- **No Pay UI:** payment is a patient action — the patient pays from
  Flutter (or via curl in tests). The console never calls
  `POST /core/payments/checkout` (and never `/mock-pay`).
- **No patient video join:** the `IncomingVideoCall` event is for the
  patient only; this console ignores it — no incoming-call notice, no
  join button. The pharmacist starts/ends/rejoins calls from here.
- **What stays:** the `ChatPanel` (the pharmacist reads the patient's
  messages there), the staff-only clinical summary, and the shortened
  patient-id display in lists/details.
- **Testing patient actions:** via curl (see the Step 5 E2E — create
  consultation + pay) or the Flutter app. The backend is UNCHANGED —
  it still supports patients for Flutter (see `../API_CONTRACT.md`);
  this is a frontend-only scope decision, not a backend fix.
- **Check after this change:** `npm run check` fully green — typecheck
  (strict) + lint 0 warnings + **232 tests** (36 files, was 231) +
  build.

## Free consultations (fee = 0)

The pharmacist can do a consultation for free — set the fee to **0**
either as the profile's default fee (in the profile form, where the
hint says 0 means free by default) or per consultation in the accept
dialog (the fee field prefills with the agreed fee; 0 shows a
"استشارة مجانية" label). A negative fee is still blocked in both
places. On the detail page a 0-fee consultation shows the free label
next to the fee and the free note ("استشارة مجانية — المحادثة بتتفتح من
غير دفع") instead of "chat opens after payment".

**Honest dependency — the backend fix is still required:** the UI
above describes the intended behaviour, but today's backend traps a
0-fee consultation: `Consultation.Accept` always sets
`AcceptedAwaitingPayment` no matter the fee, and checkout rejects
`Amount <= 0` with 400, so the chat never opens and there is no
complete/cancel endpoint to escape. See `../BACKEND_FIXES.md` **#21**
— until the backend team ships it (accept with fee 0 → `ActivateChat()`
+ create the ChatRoom, mirroring `ConsultationPaidHandler`), a free
consultation stays stuck at "AcceptedAwaitingPayment" end-to-end even
though the UI accepts 0.

## Design — old-project look: teal + navy, dark mode (2026-11-30 redesign)

The console was restyled to look like the OLD project (the design-v2
blue pass is superseded and was never applied). Same spacing discipline
as before — uniform 20px card padding, one spacing scale, equal-height
cards — with the old colours and component feel:

- **Palette** — primary teal `#0E8C99` (dark mode: teal light
  `#3DB8C4`), dark navy sidebar `#0B2545` (dark mode `#08182E`), white
  top bar, light page background `#F4F7FA` (dark `#0A1424`). Status
  semantics stay MUI: success green `#1E8E5A`, warning amber `#B7791F`,
  error red `#C0392B`, info blue `#2467B3`. Status chips are the old
  outlined badges: a coloured dot + label (`StatusBadge`).
- **Fonts** — IBM Plex Sans / IBM Plex Sans Arabic (the old project's
  families), loaded from Google Fonts in `index.html`
  (`theme-color` is now the navy `#0B2545`).
- **Dark mode restored** — `ThemeMode` light/dark in `uiStore`
  (persisted in localStorage under `merp.theme`, same key as the old
  project), toggle in the navbar (moon/sun). Light is the default.
  The old project's `createAppTheme(mode, direction)` signature is back.
- **Shell** — flat navy sidebar (no gradient), teal logo box, active
  nav item tinted `rgba(61,184,196,0.18)` with a teal edge + bold
  label; white top bar titled **وحدة الصيدلي** with a language
  switcher, the dark-mode toggle, and a navy user avatar. Nav order:
  لوحة التحكم، الحالات، الرسائل، التوفر، الأرباح، السجل. Tenant + plan
  name stay in the sidebar footer. No "نسخة تجريبية" footer and no
  mock-data banner anywhere — this app is real data.
- **Cards & controls** — cards are outlined, 12px rounded; buttons/
  inputs 8px rounded; teal focus rings; page titles have no accent
  bar (`PageHeader`). Tables use the old style: 14px cells, 14px
  vertical padding, grey header row.
- **Login** — the old two-column grid (`5fr 6fr`): flat navy brand
  panel (teal logo box + app name + tagline) beside a plain form (no
  card) with a show/hide password toggle; language switcher +
  dark-mode toggle at the top of the form side; compact teal brand bar
  on mobile. The form logic (fields, validation, submit, errors) is
  unchanged.
- **Chat** — own bubbles solid teal, others paper cards on the page
  background; empty states (list, chat) get an icon + text.
- **Cases list** — the old table (الحالة | المريض | الشكوى الرئيسية |
  وقت الاستلام | الحالة): status filter chips + pagination stay real;
  the search box and the received-column sort are **client-side over
  the loaded page only** (they never pretend to search/sort the
  server). No priority column, no red-flag badges (no backend data),
  no date-range filter (no backend support); the fee stays on the
  detail page. On narrow screens the rows fall back to the shared
  `ConsultationRow` cards.
- **Case detail → tabs** — the top bar (back, title + patient id,
  status chip, prominent video button, accept/reject buttons) stays;
  below it three tabs (in the URL as `?tab=`): **نظرة عامة** (patient
  basics from the clinical summary, case-info card with the assigned
  pharmacist, and a timeline built ONLY from real timestamps),
  **المحادثة** (the existing chat panel), **التوصية** (the issued
  prescription, or "لم تصدر وصفة بعد").
- **Messages** (`/app/messages`) — the old inbox layout: conversation
  list (search filters the loaded list client-side) + chat panel for
  the selected consultation. Last-message previews come from each
  consultation's messages endpoint (N+1 — the list DTO has no
  `latestMessage`; see `../BACKEND_FIXES.md`, "Design reference (old
  project)"); a consultation with no messages yet shows its complaint
  as the preview. The unread dot appears only when the fetched
  messages prove an unread message exists. `?caseId=<id>` deep-links.
- **History** (`/app/history`) — closed consultations (status filter
  Completed + pagination): الحالة | المريض | ملخص التوصية | وقت
  الإغلاق | المدة | الحالة. Summary and duration come from each
  visible row's detail endpoint; the duration is the chat-room open
  duration (`closedAtUtc - openedAtUtc`), else the video
  `durationSeconds`, else "—". Never fabricated.
- **Earnings** (`/app/earnings`) — an honest "not computed yet" note:
  the backend has no earnings endpoint and the dashboard
  `pendingEarnings` is always null.
- **Availability** — the real toggle + profile form are unchanged. The
  old weekly-schedule table and time-zone dropdown are shown as honest
  "not yet available" empty states (the schedule card + a device
  time-zone card) — a fake schedule would be a mock.

**Where to tweak:** everything lives in `src/shared/theme/theme.ts`
(`tokens` at the top, palette + component overrides in `createAppTheme`).
Per-page accents live in the page files (`LoginPage` brand panel,
`ChatPanel` bubbles, `AvailabilityPage` status hero).
NOTE: `shape.borderRadius` stays 8 on purpose — numeric `borderRadius`
values in `sx` are multiplied by it, so changing it would silently
re-round every existing component; card radii are set explicitly
in px in the theme overrides instead.

## What the old-style redesign changed (test it live)

1. Log in as `pharmacist@erp.local` → the sidebar is navy with the
   teal logo, titled **وحدة الصيدلي**, nav order لوحة التحكم، الحالات،
   الرسائل، التوفر، الأرباح، السجل. The moon icon in the top bar
   switches to dark mode (and back); the choice persists after reload.
2. **الحالات** — the old table: short case id (link) | patient id |
   complaint | received time | status chip. Type in the search box:
   it filters the loaded page only (no new network call). Click the
   "وقت الاستلام" header: the loaded page re-sorts newest ↔ oldest.
3. Open a case → three tabs. **نظرة عامة** shows the patient basics,
   the case info (incl. the assigned pharmacist id) and the timeline
   (received → accepted → chat opened → video → prescription →
   completed, only the events that really happened). **المحادثة** is
   the chat. **التوصية** shows the prescription (or "لم تصدر وصفة
   بعد"). The URL carries `?tab=conversation` / `?tab=recommendation`.
4. **الرسائل** — the conversation list (preview = last message, or the
   complaint when there are no messages yet) + chat. Open a
   conversation and send a message; the unread dot appears only on
   rows with a genuinely unread message.
5. **السجل** — completed consultations with the recommendation summary
   and the honest duration (chat-room time, else video time, else "—").
6. **الأرباح** — the "backend does not compute earnings yet" note.
7. **التوفر** — the real toggle is unchanged; below the profile form
   the weekly-schedule card says there are no hours yet (no backend
   endpoint), and the time-zone card shows your device zone.
8. The herb fix is included: a completed consultation's prescription
   shows "زنجبيل · 4" (not raw JSON) on the **التوصية** tab.

## What Step 8 built (pharmacist dashboard)

- `src/features/consultation/api/dashboardApi.ts` — `getMyDashboard()`
  (`GET /telepharmacy/pharmacists/me/dashboard` — PharmacistOnly +
  `consultation.dashboard.view`). Types mirror the live swagger
  (`PharmacistDashboardResponse` / `PharmacistDashboardStats` /
  `PharmacistDashboardCase`): `stats` (waiting, inProgress,
  awaitingPatient?, completedToday, rating?, unreadMessages,
  pendingEarnings?), `recentCases` (last 5, nullable — treated as `[]`),
  `isAvailableForRequests`. The 3 placeholder stats are typed nullable
  because the backend ALWAYS returns null for them (contract §3.7).
- `src/features/consultation/hooks/useDashboard.ts` — `useDashboard()` on
  the shared `consultationKeys.dashboard` key — the SAME key the
  availability toggle invalidates on success (usePharmacistProfile), so
  flipping availability refetches the dashboard (covered by the
  invalidation test in `usePharmacistProfile.test.tsx`).
- `src/features/consultation/pages/DashboardPage.tsx` — the console home
  at `/app` (replaces the Step 3 Soon placeholder):
  - **4 real stat cards** (waiting, inProgress, completedToday,
    unreadMessages) with the backend's numbers as-is.
  - **"Metrics not available yet" card** for the 3 always-null stats
    (awaitingPatient, rating, pendingEarnings): each renders as "—" with
    a note that the backend does not compute them yet — NEVER as 0 and
    NEVER hidden. If the backend ever returns a real value it is shown
    instead (rating with one decimal, pendingEarnings as a fee) and the
    note disappears once all three are real.
  - **Availability card**: current state (Available/Offline, same hero
    as the availability page) + a button to `/app/availability`.
  - **Recent cases**: rows linking to `/app/consultations/:id` with the
    status chip (reused `ConsultationStatusChip`), the complaint, the
    **patient id shortened** (same honesty rule as the list — no
    fabricated name) and the requested date; empty state when there are
    none.
  - **Errors**: a 403 (no permission OR no profile — the endpoint
    returns `Forbid` with no body for both, contract §3.7, and declares
    no 404 in the live swagger) shows one honest note covering both
    cases + a link to the availability page, not a crash screen. Other
    errors get the standard error state with retry.
- **Access (registry): the dashboard is pharmacist-only** — module +
  role Pharmacist + `consultation.dashboard.view` (only a verified
  pharmacist holds it). The sidebar hides the entry from everyone else,
  and `RouteGuard` renders the in-shell denial at `/app`.
  **Post-login landing is /app for everyone** — an explicit
  `location.state.from` still wins (`useLogin` + the `/login` loader).
  Other roles (Doctor/Admin) land on `/app` too — they have no console
  home yet (Step 9 territory) and see the denial there.
- Tests: dashboardApi (path, null placeholders passed through, real
  values passed through, null recentCases), DashboardPage (real numbers,
  dashes + note for nulls, real values when present, availability
  on/offline, recent-case rows + short id, empty cases, 403/404 note, 500
  retry), router tests (pharmacist bounce to the real dashboard, patient
  bounce to /app + denial, patient denied at `/app/consultations`,
  pharmacist without the permission denied at `/app`). **Total: 231 tests, all passing (36 files, up from 214 / 34).**

## Test Step 8 live

Prerequisites: backend running on http://localhost:5201
(Development), `.env` with
`VITE_API_PROXY_TARGET=http://localhost:5201` — **not 5000** (see the
Step 7 live-test note). `npm install`, `npm run dev`.

1. Log in as `pharmacist@erp.local` → you land on **/app** — the
   dashboard: 4 stat cards, the availability card, the "metrics not
   available yet" card (3 dashes + note), and "No recent cases." if the
   DB is fresh.
2. Make the numbers non-empty first (Step 5 E2E): patient creates a
   consultation via curl → pharmacist accepts in the app → patient pays
   via curl. Now the dashboard shows the case under "Recent cases"
   (in progress: 1) — click it, it opens the detail page.
3. Check the 3 placeholder stats show as **"—"**, not 0 — with the note
   that the backend does not compute them yet.
4. Toggle availability on `/app/availability` (Available ↔ Offline) →
   go back to `/app`: the availability card updates without a manual
   refresh (the toggle invalidates the dashboard query).
5. Log out, log in as `patient@erp.local` → the staff-only message
   ("هذه المنصة للطاقم الطبي فقط — المريض يستخدم تطبيق الموبايل.")
   and NO session is stored — you stay on the login page. The patient
   uses the Flutter app, not this console.
6. (Optional) Register a fresh pharmacist (the register-pharmacist curl
   in the Step 4 live-test section, seeded tenant id) and log in → `/app`
   shows the access-denied message (no `dashboard.view` permission yet)
   and the sidebar has no dashboard entry; `/app/availability` shows the
   create-profile form. Once an admin verifies the profile, the
   dashboard opens. (The page's own 403 note is for the rarer case where
   the guard passes but the API still refuses — e.g. the profile was
   removed after login.)

## What Step 7 built (video — Jitsi — + herbal prescription)

- `src/features/consultation/api/videoApi.ts` — the video client:
  `startVideo(id)` (`POST .../consultations/{id}/start-video`, no body —
  pharmacist only, ActiveChat only, 409 otherwise), `fetchVideoToken(id)`
  (`POST .../{id}/video-token`, no body — only during InVideoCall, 409
  otherwise; the pharmacist's rejoin — the patient fetches their own
  token from Flutter), `endVideo(id)` (`POST .../{id}/end-video`, no body — returns
  the consultation to ActiveChat, 409 otherwise). `getJitsiDomain(serverUrl)`
  parses the Jitsi domain from the server's `serverUrl` — **no Jitsi
  domain is hardcoded anywhere** (not `meet.jit.si`, not any other). If
  `serverUrl` is missing/invalid, or the token is missing/expired, the
  panel shows an error instead of opening a dead room.
  `videoSessionUsable(token, expiresAtUtc)` guards the join: a missing
  token, a token already expired, or an expiry ≤ 60s away is rejected.
  (The old `isIncomingVideoCallPayload` guard is gone with the patient:
  the console ignores the `IncomingVideoCall` event entirely — its shape
  is still documented in `../API_CONTRACT.md` §3.5 for the Flutter app.)
- `src/features/consultation/api/herbApi.ts` — `listHerbs(query)` (`GET
  /telepharmacy/herbs` — any authenticated) always sends
  `isApprovedForPrescription=true` + paging, plus the optional `search`
  text; `resolveHerbQuery` clamps pageSize 1–50. The herb list is the
  prescription form's source of truth — no herb is typed freehand.
- `src/features/consultation/api/prescriptionApi.ts` —
  `issueHerbalPrescription(id, request)` (`POST
  .../consultations/{id}/herbal-prescription` — assigned pharmacist only,
  ActiveChat or InVideoCall, 400 on durationDays ≤ 0 / no herbs / invalid
  JSON, 409 otherwise). The body is the **herbs array** (`herbs:
  PrescribedHerbItem[]` — array wins over `prescribedHerbsJson` in the
  backend); the UI never sends the JSON string. `PrescribedHerbItem` =
  `{ herbId?, herbName, dosage, preparationInstructions, frequency?,
  durationDays? }`.
- `src/features/consultation/hooks/useVideoCallSignal.ts` — a small hook
  that subscribes to the hub room (the same `chatSignalR` service as
  Step 6) and tracks only the end of a call (`VideoCallEnded` — closes
  any open frame). The `IncomingVideoCall` event is deliberately
  ignored: it is for the patient only, and the patient joins from
  Flutter. No subscription without a `chatRoomId`.
- `src/features/consultation/components/JitsiMeetingFrame.tsx` — the
  Jitsi frame (adapted from the old project's `JitsiMeetingFrame`):
  `@jitsi/react-sdk` `JitsiMeeting`, `prejoin` enabled, muted start
  (`configOverwrite.startWithAudioMuted / startWithVideoMuted`), domain
  + roomName + jwt from the API response only, 30s load timeout, camera /
  mic errors shown as a friendly alert, `dispose()` on unmount, and the
  frame never renders without a usable session.
- `src/features/consultation/components/VideoCallPanel.tsx` — the video
  card on the detail page:
  - **Pharmacist** on ActiveChat (with `consultation.case.manage`): a
    "بدء مكالمة فيديو" button → `start-video` → the frame opens with the
    **pharmacist's token** from that response. The button is absent
    without `case.manage` (the prescription gate is the same key — see
    below).
  - **Pharmacist rejoin** on InVideoCall: an "الانضمام للمكالمة" button
    → `video-token` fetched on demand (e.g. after reloading the page
    mid-call) → the frame opens. A 409 from `video-token` (call not
    InVideoCall anymore) shows a friendly "انتهت المكالمة أو لم تبدأ
    بعد.". The patient joins from Flutter — there is no patient join
    button here, and an `IncomingVideoCall` event shows no banner.
  - **End:** the pharmacist ends from the dialog (or by leaving from
    inside Jitsi) → `end-video` → the consultation returns to
    ActiveChat and the detail refetches. A `VideoCallEnded` event closes any open frame live.
  - **Minimize:** the dialog stays mounted (`keepMounted`) and the
    "تصغير" button hides it while the call keeps running; a "العودة
    للمكالمة" button reopens it. Ending while minimized still works.
  - The frame only ever opens with a session the API just issued; a
    stale/expired token is never used.
- `src/features/consultation/components/HerbalPrescriptionDialog.tsx` —
  the prescription form (RHF + `useFieldArray` + Zod, `noValidate` so
  native validation never swallows a submit before RHF runs — same
  lesson as Step 4's profile form):
  - Server-side herb search (debounced Autocomplete against
    `GET /telepharmacy/herbs?search=…&isApprovedForPrescription=true`),
    approved herbs only, **duplicate herbs blocked**.
  - Per herb: `dosage` + `preparationInstructions` required,
    `frequency` and per-item `durationDays` optional (empty duration
    stays `null`, never `NaN` — `setValueAs` is used, NOT `valueAsNumber`,
    because RHF ignores `setValueAs` when `valueAsNumber` is set).
  - `durationDays` (overall) required, integer, > 0 (default 30);
    optional `diagnosis`, `drugHerbInteractionWarnings`,
    `lifestyleRecommendations`.
  - A visible note: **the backend does NOT check drug–herb
    interactions** — `drugHerbInteractionWarnings` is free text the
    pharmacist writes himself. A second note: issuing closes the chat
    and completes the consultation (confirm step before submit).
  - Validation: at least one herb, duration > 0 — the submit button
    stays disabled until the form is valid.
- Detail page (`ConsultationDetailPage.tsx`): renders
  `<VideoCallPanel>` after the chat card, a "إصدار وصفة عشبية" button
  for a pharmacist with `consultation.case.manage` on ActiveChat /
  InVideoCall **with no prescription yet**, and the
  `<HerbalPrescriptionDialog>` on demand. The video-session summary
  (status + room, from the detail response) and the prescription summary
  (RX number, herbs from `prescribedHerbsJson` parsed tolerantly, as
  Step 5 did) render when present. After a successful issue: the
  detail + list invalidate, a toast confirms the RX number, the
  consultation shows Completed, and the open `ChatPanel` becomes
  read-only live — Step 6's `PrescriptionIssued` handling was verified
  end to end in `ConsultationDetailPage.test.tsx` (the fake hub emits
  the event → the composer disables immediately, before any refetch).
- **The prescription gate is `consultation.case.manage`, NOT
  `consultation.recommendation.issue`.** The old project's
  `recommendation.issue` key does not exist in the backend at all (Step
  3 discovery, `../BACKEND_FIXES.md` #19) — the backend's
  `herbal-prescription` endpoint requires `case.manage`.

### Step 7 deviations / findings (deliberate)

- **One confirmed note in `../BACKEND_FIXES.md` § Step 7 (not a fix):**
  `IncomingVideoCallResponse` has **no schema in the live swagger** —
  its shape comes from `../API_CONTRACT.md` §3.5 only. The console no
  longer type-guards it at runtime (it ignores the event entirely — the
  patient joins from Flutter); the note stays for the Flutter team.
  No other backend contradiction was found in Step 7.
- **The detail test's chat mock was upgraded:** Step 6's
  `ConsultationDetailPage.test.tsx` mocked `chatSignalR` with a noop
  subscribe; Step 7 replaces it with the listener-recording fake (the
  same one `ChatPanel.test.tsx` / `VideoCallPanel.test.tsx` use) so the
  prescription-read-only flow can be tested on the
  page itself. The real service is still never opened in jsdom.
- **A pre-existing lint warning fixed:** Step 6's
  `ChatPanel.test.tsx` fake (`[...(listeners.get(roomId) ?? [])]`)
  tripped `unicorn/no-useless-spread` in this step's lint run — one line
  changed to iterate the Set directly, behaviour identical.

## Test Step 7 live (pharmacist in the app + patient in Flutter, one ActiveChat consultation)

Prerequisites: backend running on http://localhost:5201
(Development), `.env` with
`VITE_API_PROXY_TARGET=http://localhost:5201` — **not 5000**: the
Docker backend on port 5000 has its own database and its seeded
password is unknown, so a 401 on login almost always means the proxy
is pointing at 5000 (confirmed 2026-11-30). `npm install`,
`npm run dev`. Start from an **ActiveChat** consultation — the Step 5
E2E (patient creates via curl → pharmacist accepts in the app → patient
pays via curl). The seeded DB has no consultations, so do that first
if you have not already.

The patient side is the **Flutter app** — the patient joins the call
there. The steps below drive the pharmacist side in this console; the
patient-join step is marked Flutter.

**Video:**
1. Log in as `pharmacist@erp.local` → **الحالات** →
   open the ActiveChat consultation. The video card shows "بدء مكالمة
   فيديو".
2. Click "بدء مكالمة فيديو" as the pharmacist → the Jitsi prejoin
   screen appears (domain comes from the API's `serverUrl`, check
   DevTools → Network: `POST .../consultations/<id>/start-video`).
   Join the call.
3. (Flutter) The patient joins from the mobile app — the
   `IncomingVideoCall` event carries no token; the app fetches its own
   via `POST .../consultations/<id>/video-token`. Both see each other
   in Jitsi. This console shows NO incoming banner for it.
4. (Rejoin check, pharmacist side) Reload the page mid-call → the
   video card now shows "الانضمام للمكالمة" → click it → you rejoin
   the same call (DevTools: `POST .../consultations/<id>/video-token`).
5. Click "تصغير" as the pharmacist → the dialog hides but the call
   keeps running; "العودة للمكالمة" reopens it.
6. Click "إنهاء المكالمة" as the pharmacist → the call ends and the
   consultation returns to ActiveChat (DevTools: `POST
   .../consultations/<id>/end-video`). If the pharmacist instead leaves
   from inside Jitsi, the same end-video call runs.

**Prescription (do this LAST — it closes the chat and completes the
consultation):**
7. Back on the ActiveChat consultation as the pharmacist, click "إصدار
   وصفة عشبية" → pick at least one herb from the search (approved
   herbs only — type part of a name), fill dosage + preparation
   instructions, keep duration 30 → confirm. The dialog warns that
   issuing closes the chat and completes the consultation.
8. **Watch the chat composer: it disables immediately** (read-only
   notice) — no reload needed. The session shows a toast with the RX
   number, and the consultation status becomes Completed with the
   prescription summary (RX number, herbs, duration) on the detail
   page. (The patient's side sees the same read-only state in Flutter.)
9. Reload → the consultation stays Completed and the chat
   stays read-only.

## What Step 6 built (consultation chat — SignalR + history + read marking)

- `src/features/consultation/api/chatApi.ts` — the REST half of the chat
  (`../API_CONTRACT.md` §3.5/§6.5, live swagger):
  - `chatApi.listMessages(consultationId, { pageNumber, pageSize })`
    (`GET /telepharmacy/consultations/{id}/messages`) — sends ONLY
    pageNumber + pageSize (pageSize clamped 1–50, default 50 — the server
    default is 10, but a chat wants a whole conversation in one page).
  - `chatApi.markMessagesRead(consultationId)` (`POST
    /{id}/messages/read`) — NO body; marks as read the unread messages
    NOT sent by the current user and returns `markedReadCount`.
  - `MAX_MESSAGE_LENGTH = 4000` (contract §5.4 rule 6) — the UI enforces
    it before anything is sent. There is NO REST send endpoint — sending
    is SignalR-only (contract §5.4).
- `src/features/consultation/api/chatSignalR.ts` — the live half
  (contract §5), a singleton adapted from the old project's
  `signalRService` (no mock mode — the old file was read for inspiration
  only):
  - Hub `/hubs/consultation` (the `/hubs` proxy with `ws: true` forwards
    it in dev; `VITE_SIGNALR_HUB_URL` overrides it), token via
    `?access_token=` through `accessTokenFactory`.
  - `subscribe(chatRoomId, listener)` — starts the connection and
    `JoinRoom(chatRoomId)` on first subscribe; `LeaveRoom(chatRoomId)` +
    `stop()` when the last listener unsubscribes (navigating away).
    **`JoinRoom` takes the chatRoomId, never the consultationId**
    (contract §5.2).
  - `sendMessage(chatRoomId, content)` — invokes `SendMessage` with
    `(chatRoomId, content, 'Text', null)`. **Attachments are never
    sent** — the backend rejects any non-null `attachmentUrl` (contract
    §5.4 rule 7, `../BACKEND_FIXES.md` #14), so there is no attachment
    UI anywhere. A HubException (empty / > 4000 chars / read-only room /
    rate limit / not joined) is thrown to the caller — no retry loop,
    because the hub has no idempotency key and a retry would duplicate
    the message.
  - Server events forwarded to listeners: `JoinedRoom` (with
    `isReadOnly`), `ReceiveMessage` (deduped by id — the sender gets its
    own message back via the broadcast; the seen set is capped at 1000),
    `VideoCallStarted` / `IncomingVideoCall` / `VideoCallEnded`
    (surfaced as notices — the video UI itself lands in Step 7),
    `PrescriptionIssued` (closes the chat live).
  - Reconnect: `withAutomaticReconnect()`; on reconnect the room is
    re-joined. If the server still has the connection in the room (same
    connection id survives a transport reconnect), `JoinRoom` throws
    "already joining or joined" — that is treated as connected, not as
    a failure.
- `src/features/consultation/hooks/useChat.ts` — `useChat(consultationId,
  chatRoomId, isChatReadOnly)`:
  - History: the messages endpoint returns pages ordered by `SentAtUtc`
    ASCENDING, so the LAST page holds the newest messages. The query
    fetches page 1 first only to learn `totalPages`, then the last page.
    "Load older" fetches the page before the oldest loaded one and
    prepends it (button disappears at page 1). History + live messages
    are merged and deduped by id, sorted by `sentAtUtc`.
  - Live: appends `ReceiveMessage` events; video/prescription events
    invalidate the detail query (the consultation status changed
    server-side) and update local state.
  - Read marking: `POST .../messages/read` fires when the history loaded
    AND the room is joined, and again on every live message received
    while viewing. Failures are silent — marking read must never alarm
    the user.
  - Read-only is the detail's `isChatReadOnly` OR the live
    `JoinedRoom.isReadOnly` OR a `PrescriptionIssued` received while
    open — whichever closes the room first locks the composer.
  - `send(content)` returns `false` on failure (the panel restores the
    draft); the failure is classified by the HubException message —
    rate limit → friendly "too many messages" text (there is no HTTP
    status on the hub, see `../BACKEND_FIXES.md` § Step 6), read-only →
    locks the composer immediately.
- `src/features/consultation/components/ChatPanel.tsx` — the chat UI,
  rendered inside the detail page when a `chatRoomId` exists:
  - Message list (max height, auto-scrolls to the bottom while you are
    near it, stays put while you read older messages): own messages
    align to the flex-end side, others to flex-start; the sender is
    labelled by role (أنت / الصيدلي / المريض / النظام), never by a
    fabricated name; system notices are centered, un-bubbled.
  - Connection banners: connecting / reconnecting / failed (with a
    retry button that re-subscribes); video-call notices and the
    prescription-issued notice.
  - Composer: multiline field (Enter sends, Shift+Enter adds a line),
    live `n / 4000` counter, inline error over 4000 chars, send button
    disabled while not connected / empty / over the limit / sending.
    When the room is read-only the composer is disabled with a clear
    note — never a send into a closed room. A failed send shows a
    friendly error and restores the draft.
- `src/features/consultation/pages/ConsultationDetailPage.tsx` — the
  chat card now renders the real `<ChatPanel>` instead of the Step 5
  "chat coming" placeholder (the `chatComing` i18n key was removed from
  both locales; the room id + read-only chip above the panel stay).
- i18n: `consultation.chat.*` added to both `ar.ts` and `en.ts` (parity
  test still green).
- Tests: chatApi (only paging params sent; pageSize clamp; mark-read
  POSTs with no body), chatSignalR (mocked `@microsoft/signalr`:
  subscribe starts + joins by chatRoomId; ReceiveMessage deduped by id
  and never leaks across rooms; send invokes `('Text', null)` and never
  a file; HubException surfaces without retry; unsubscribe leaves the
  room and stops; re-join on reconnect; "already joining or joined"
  counts as connected; video + prescription events forwarded),
  ChatPanel (latest-page load + load-older through 3 pages; empty state;
  history error + retry; mark-read on open and on live message; send
  clears the draft; 4000-char limit + counter; rate-limit failure shows
  the friendly message, restores the draft, sends once; read-only
  disables the composer; prescription issued live closes the chat;
  reconnecting/failed + retry re-subscribes; unmount leaves the room),
  plus the detail test updated (mocked SignalR module; the chat test
  now asserts the real panel instead of the placeholder text).
  **Total: 178 tests, all passing (27 files, up from 151 / 24).**

### Rules the UI enforces (backend gaps it works around)

- **Room identity:** `JoinRoom` / `SendMessage` / `LeaveRoom` always
  take the `chatRoomId` from the detail response — the consultation id
  is never passed to the hub (contract §5.2).
- **Text only, 4000 chars:** the composer enforces the limit before
  sending (contract §5.4 rule 6); there is no image/file picker
  anywhere, because the backend rejects attachments (fix #14).
- **Rate limit (30/min):** the limit surfaces as a HubException
  message, not an HTTP 429 — the UI matches the message text and shows
  a friendly notice. It never retries a send (no idempotency key).
- **Read-only rooms:** a prescription closes the room (`IsReadOnly =
  true`) and completes the consultation (contract §3.5) — the composer
  disables and the panel keeps showing history.
- **History paging:** the newest messages live on the LAST page
  (`pageNumber === totalPages`); the hook fetches page 1 to learn the
  page count, then the last page. `items: null` renders as empty.

### Step 6 deviations / findings (deliberate)

- **No new backend fixes.** One clarification recorded in
  `../BACKEND_FIXES.md` § Step 6 (not a fix): the 30 msg/min limit
  returns a HubException message, not an HTTP 429 — the brief's "show a
  friendly error on 429" wording does not apply over the hub, so the UI
  matches the message text instead.
- **The detail test's chat mock:** the real SignalR service is mocked
  in `ConsultationDetailPage.test.tsx` (subscribe returns a noop
  unsubscribe) — the detail tests must never open a WebSocket in jsdom;
  the live behaviour is covered in `ChatPanel.test.tsx` with the fake
  service.

## Test Step 6 live (pharmacist in the app + patient in Flutter, one ActiveChat consultation)

Prerequisites: backend running on http://localhost:5201
(Development), `.env` with the matching `VITE_API_PROXY_TARGET` (see the
port section below), `npm install`, `npm run dev`. Start from an
**ActiveChat** consultation — the Step 5 E2E (patient creates via curl →
pharmacist accepts in the app → patient pays via curl). The seeded DB
has no consultations, so do that first if you have not already.

The patient sends from the **Flutter app**; the pharmacist reads and
replies from this console. (There is no REST send endpoint — sending
is SignalR-only — so the patient cannot send via curl.)

1. Log in as `pharmacist@erp.local` → **الحالات** → open the
   ActiveChat consultation. The chat card shows "جارٍ الاتصال
   بالمحادثة…" briefly, then the empty state + composer.
2. Send a message as the pharmacist → it appears in your own list
   (the broadcast reaches the sender) with your name shown as "أنت".
3. (Flutter) The patient sends a message → it appears in the
   pharmacist's session within a second, labelled "المريض". Reply as
   the pharmacist → it appears in the patient's app.
4. Reload → the exchanged messages are still there
   (history from `GET .../messages`, latest page). DevTools → Network:
   the history call is `GET
   /api/telepharmacy/consultations/<id>/messages?pageNumber=1&pageSize=50`
   followed by the last page when there are several.
5. DevTools → Network → WS: one WebSocket to `/hubs/consultation`
   with `?access_token=...`. Messages never appear as `/api` calls —
   there is no REST send endpoint.
6. Paste a text longer than 4000 characters → the inline error
   "الرسالة مش ممكن تتعدى 4000 حرف." appears and nothing is sent.
   (The 30 msg/min limit: send more than 30 messages in a minute → the
   friendly "بعت رسائل كتير بسرعة…" message, no retry, no duplicate.)
7. Read-only state is covered by tests in Step 6; the live check comes
   with Step 7's prescription flow (issuing a prescription closes the
   room, and an open chat must lock its composer immediately).

## What Step 5 built (consultations list + detail + accept/reject + clinical summary)

- `src/features/consultation/api/consultationApi.ts` — the consultation
  client (object style, shared with Step 4's `pharmacistApi`):
  - `consultationApi.listConsultations(query)` (`GET
    /telepharmacy/consultations`) — sends ONLY `status` + `pageNumber` +
    `pageSize` (via the `query` option of `apiFetch`). No search, no date
    filter, no sort: the backend supports none of them, and the old
    project's `assertSupportedListQuery` threw on those params in real
    mode — so v2 never sends them and never renders those controls.
    `resolveListQuery()` normalizes once (pageNumber ≥ 1, pageSize clamped
    1–50, default 20) and the same resolved object goes into the query
    key, so the key always matches what was actually sent.
  - `getConsultation(id)` (`GET /{id}`) →
    `ConsultationDetailResponse` (`{ consultation, chatRoomId,
    isChatReadOnly, chatRoom, prescription, videoSession }`).
  - `acceptConsultation(id, fee)` (`POST /{id}/accept`, `{ fee }`),
    `rejectConsultation(id, rejectionReason)` (`POST /{id}/reject`,
    `{ rejectionReason }`).
  - **No checkout function here on purpose:** payment is a patient
    action — the patient pays from the Flutter app (or via curl in
    tests, see §4 below). The backend's `POST /core/payments/checkout`
    still exists (contract §3.3); this console never calls it — and
    **`/mock-pay` is never called** either: it is the same handler
    behind a public duplicate path (`../BACKEND_FIXES.md` #1).
  - `getClinicalSummary(patientId)` (`GET
    /core/patients/{patientId}/clinical-summary`).
  - `hasNextPage(page)` / `hasPreviousPage(page)` — see the pagination
    rule below.
  - Types are the exact swagger DTOs (`ConsultationResponse`,
    `ConsultationDetailResponse`, `HerbalPrescriptionDetailResponse`,
    `VideoSessionDetailResponse`,
    `PatientClinicalSummaryDetailResponse`,
    generic `PagedResult<T>` with `items: T[] | null`).
- `src/features/consultation/hooks/useConsultations.ts` —
  `useConsultationList(query)` (query key `[...consultationKeys.list,
  resolved]`), `useConsultationDetail(id)`, `useClinicalSummary(patientId,
  enabled)`, `useAcceptConsultation()` / `useRejectConsultation()`
  (each invalidates the list prefix + the detail on success AND on 409 — see #10 below — and toasts; each accepts
  an optional `onSuccess` callback, used by the detail page to close its
  dialogs). Query keys live in `pharmacistApi.ts`
  (`consultationKeys.list/detail/clinicalSummary/dashboard`); Step 8
  reuses the dashboard key for the dashboard page.
- `src/features/consultation/pages/ConsultationsPage.tsx` — the real list
  at `/app/consultations` (replaces the Step 3 Soon placeholder): status
  filter chips for all 7 statuses + All; pagination; the old-project
  table (short case id | patient id shortened | chief complaint |
  received time | status chip) with a client-side search box and a
  received-column sort over the loaded page only — the fee stays on the
  detail page; loading / empty / error states; a pharmacist without a
  profile gets a 404 from the list itself and sees a "create your
  profile" note instead of an error screen; clicking a row opens the
  detail. On narrow screens the rows fall back to the shared
  `ConsultationRow` cards.
- `src/features/consultation/pages/ConsultationDetailPage.tsx` —
  `/app/consultations/:id` (registry entry, module `consultation` +
  staff roles — the patient lives in Flutter): status chip, complaint, agreed fee,
  requested/accepted/completed/expires dates, `rejectionReason` when
  present, the `chatRoomId` (shown as "Chat room id" — Step 6 needs it)
  + read-only state, a video-session summary when present, and the
  prescription summary when present (`prescribedHerbsJson` is a JSON
  string — parsed into a herb list, tolerating malformed JSON by
  rendering the raw string).
  - **Pharmacist (assigned) on Pending:** Accept dialog (fee prefilled
    with `agreedFeeAmount`, must be >= 0 — 0 = a free consultation, the
    UI blocks negative fees only, `../BACKEND_FIXES.md` #8) and Reject
    dialog (reason required — the backend returns 400 on an empty
    reason). Success invalidates list + detail and toasts.
  - **No Pay UI:** payment is a patient action in Flutter (or curl in
    tests, §4 below) — the detail page shows no pay card and never
    calls checkout. The chat note ("غرفة المحادثة بتتفتح بعد الدفع")
    still applies: the room opens once the patient pays, wherever
    they pay from.
  - Everyone else sees a read-only detail.
  - **409 with an expired consultation (accept attempt):** the error is
    toasted AND the list is invalidated, because the backend flips the
    consultation to `Expired` and saves before returning 409
    (`../BACKEND_FIXES.md` #10) — otherwise the UI keeps showing the
    stale Pending status.
- `src/features/consultation/components/ClinicalSummaryCard.tsx` —
  inside the detail page, staff-only (Pharmacist/Doctor) and only when
  `clinicalSummaryConsentGranted` is true: fetches and renders allergies
  / chronic conditions / medications / active herbal prescriptions /
  major surgeries (the JSON-string fields, parsed tolerantly). Consent
  false → a short note, and the endpoint is NOT called. A 403 from the
  endpoint renders as the same "unavailable" note, not a crash.
- `src/features/consultation/components/ConsultationStatusChip.tsx`,
  `AcceptConsultationDialog.tsx`, `RejectConsultationDialog.tsx` —
  status chip (unknown statuses render as "حالة غير معروفة", never crash)
  and the two RHF + Zod dialogs (`noValidate` so native validation never
  swallows the submit, same as the Step 4 profile form).
- `src/features/consultation/utils/json.ts` — `parseJsonArray` +
  `isString` / `isPrescribedHerb` guards (used for the JSON-string
  fields in the summary and the prescription).
- i18n: `consultation.status.*`, `consultation.list.*`,
  `consultation.detail.*`, `consultation.accept.*`,
  `consultation.reject.*` added to both `ar.ts`
  and `en.ts` (parity test still green). **Status keys are PascalCase
  (`Pending`, `AcceptedAwaitingPayment`, …)** — they mirror the backend
  `ConsultationStatus` enum values exactly, because
  `` t(`consultation.status.${status}`) `` looks the value up verbatim
  and i18next keys are case-sensitive (a camelCase set rendered the raw
  key in the UI — caught by a failing test in Step 5).
- Tests: consultationApi (only supported params sent; pageSize clamp;
  accept `{fee}`; reject `{rejectionReason}`;
  pagination helpers), json utils, list page (status filter changes the
  query; next-page disabled on the last page per `pageNumber <
  totalPages`; patient shown as id, never a fabricated name; row links to
  the detail; empty state; 404-no-profile note), detail page (accept flow
  incl. fee ≤ 0 blocked; reject requires a reason; 409 expired invalidates
  the list query; NO pay UI on `AcceptedAwaitingPayment` and no checkout
  call; clinical summary only with consent, hidden
  without it, 403 → "unavailable"; herbs parsed from the JSON string;
  malformed herbs JSON tolerated), plus the routes test updated (the Step
  5 placeholder is gone — a patient opening `/app/consultations` gets
  the unauthorized message; staff see the real list). **Total: 151 tests, all passing.**

### Rules the UI enforces (backend gaps it works around)

- **Pagination (contract §4.4):** the envelope is `{ items, totalCount,
  pageNumber, pageSize, totalPages }` — there is NO `hasPreviousPage` /
  `hasNextPage` (confirmed in the live swagger). "Next page exists" is
  `pageNumber < totalPages` (`hasNextPage()` in `consultationApi.ts`),
  "previous" is `pageNumber > 1`. The page number shown comes from the
  RESPONSE, not local state — the server is the authority on which page
  this is. `items` is nullable in swagger, so `null` renders as an empty
  list.
- **Fee rules:** accept — the pharmacist sets the fee; the UI allows 0
  (a free consultation, with the free label/note) and blocks negative
  fees only (backend accepts any fee, #8). A 0-fee consultation shows
  the free label on the detail page — but see **#21**: the backend
  currently traps it in `AcceptedAwaitingPayment` until the backend fix
  lands, so the chat does not actually open end-to-end yet. Pay — the
  patient pays the agreed fee from Flutter (or via curl in tests, §4
  below); the amount sent is the agreed fee, never editable (backend
  never compares it to the agreed fee, #1). Never call `/mock-pay` —
  same handler, public duplicate path.
- **Patient-name honesty:** no consultation DTO carries a patient (or
  pharmacist) name. The list shows the patient id shortened
  (`44444444`) and labels it as an id. The old project fabricated
  `Patient ${patientId.slice(0, 8)}` as a name — v2 never does that. The
  only place a real patient name appears is inside the staff-only
  clinical-summary card, where it comes from the summary endpoint
  itself.
- **No client-side role filtering on the list:** the list is role-filtered
  by the backend; the UI adds nothing beyond the status filter.

### Step 5 deviations / fixes found while implementing (deliberate)

- **One `toast` block per locale:** Step 5 first added a second
  `consultation.toast` block in `ar.ts`/`en.ts` next to Step 4's — a
  duplicate object key, so Step 4's block silently overwrote it and the
  accept/reject/pay toasts rendered the raw key. The three Step 5 keys
  were merged into the single existing block (caught by the failing
  accept test, not by lint or the parity test — both files had the same
  duplicate).
- **The list shows the server's page number:** the displayed "page X of
  Y" comes from the response, not from local state, so a list whose
  filter shrank can never show a page the server did not return.

## Test Step 5 live (end-to-end: create → accept → pay → ActiveChat)

Prerequisites: backend running on http://localhost:5201
(Development), `.env` with the matching `VITE_API_PROXY_TARGET` (see the
port section below), `npm install`, `npm run dev`. The seeded DB has **no
consultations yet** — create one first with curl, then drive the rest:
accept in the app (pharmacist), pay via curl (patient), and check the
result in the app. The patient never acts in the app — this is a
staff-only console; the patient's side is curl here, Flutter in
production.

Seeded accounts: `pharmacist@erp.local` and `patient@erp.local`
(password in `../API_Integration_Guide.md` §1.2 — replace `<password>`
below with it; never paste it in chat or commit it).

### 1. Log in as the patient and save the token

```bash
curl -X POST http://localhost:5201/api/core/auth/login \
  -H "Content-Type: application/json" \
  -d '{"emailOrPhone": "patient@erp.local", "password": "<password>"}'
```

Copy the `token` value from the JSON response and export it
(PowerShell: `$env:TOKEN = "<token>"`; bash: `TOKEN="<token>"`). The
examples below use `$TOKEN` — in PowerShell write `$env:TOKEN`.

### 2. Create a consultation as the patient

```bash
curl -X POST http://localhost:5201/api/telepharmacy/consultations \
  -H "Authorization: Bearer $TOKEN" \
  -H "Content-Type: application/json" \
  -d '{
    "pharmacistProfileId": "55555555-5555-5555-5555-555555555555",
    "chiefComplaintAndSymptoms": "صداع مستمر من أسبوع",
    "clinicalSummaryConsentGranted": true
  }'
```

Expect **201** with the consultation (`status: "Pending"`,
`agreedFeeAmount: 150` — the pharmacist's fee). Copy its `id`
(`CONSULTATION_ID`). Do NOT send `patientId` — the server takes it from
the token (sending a different one returns 403). `durationHours` is
optional (default 24 — after that the request expires).

### 3. Accept it as the pharmacist (in the app)

1. Log in to the v2 app as `pharmacist@erp.local` → sidebar →
   **الحالات**. The table shows the new consultation as **بانتظار
   القبول** with the complaint.
2. Open it → the detail page shows the complaint, the fee, the chat note
   ("غرفة المحادثة بتتفتح بعد الدفع"), and the **قبول** / **رفض** buttons.
3. Click **قبول** → the dialog prefills the fee with 150. Try 0: the
   "استشارة مجانية" label appears — this is a free consultation. Cancel
   the dialog for now: a 0-fee acceptance is trapped by the backend
   (`../BACKEND_FIXES.md` #21 — it stays `AcceptedAwaitingPayment` and
   the chat never opens until the backend fix), so the paid E2E below
   needs a fee > 0. Set 200 and confirm → toast "تم قبول الاستشارة" and
   the status chip becomes **مقبولة — بانتظار الدفع**.
4. (Optional) Reject path: create a second consultation, open it, click
   **رفض** → submitting empty shows "سبب الرفض مطلوب."; with a reason it
   posts and the status becomes **مرفوضة** with the reason shown on the
   detail page.

### 4. Pay as the patient (via curl — there is no Pay UI in this staff-only console)

The patient pays from the Flutter app. Until it is ready, the same
checkout via curl (patient token from step 1) — this is what the
Flutter app calls:

```bash
curl -X POST http://localhost:5201/api/core/payments/checkout \
  -H "Authorization: Bearer $TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"consultationId": "<CONSULTATION_ID>", "amount": 200, "currency": "EGP"}'
```

Expect **200** with `{ paymentId, status: "Paid", gatewayTransactionId }`.
Send the **agreed fee** as `amount` (200 here — the fee the pharmacist
set in step 3); the backend never compares it to the agreed fee
(`../BACKEND_FIXES.md` #1), so there is nothing to "get wrong" — but
sending the agreed fee is the honest value. Never call `/mock-pay` —
it is the same handler behind a public duplicate path.

After payment the consultation is **ActiveChat**: refresh the detail
page in the app (as the pharmacist) — the status chip becomes
**محادثة نشطة** and the chat room id is now shown (the chat UI itself
lands in Step 6).

### 5. What to check in the list

- Filter chips: **بانتظار القبول** / **مقبولة — بانتظار الدفع** /
  **محادثة نشطة** / … — each re-queries with that status only (DevTools
  → Network → `GET
  /api/telepharmacy/consultations?pageNumber=1&pageSize=20&status=Pending`
  — no search/date/sort params ever).
- The patient is shown as **معرّف المريض: 44444444** — an id, never a
  name.
- The clinical summary: the consultation was created with consent
  granted, so as the pharmacist you see the summary card on the detail
  page (the seeded patient's summary is empty). Create a consultation
  with `"clinicalSummaryConsentGranted": false` and the card becomes the
  "المريض موافقش على مشاركة ملخصه السريري." note, with no summary
  request in the Network tab.

## What Step 4 built (pharmacist profile + availability)

- `src/features/consultation/api/pharmacistApi.ts` — `getMyProfile()` (`GET
  /telepharmacy/pharmacists/me`), `createProfile()` (`POST /me/profile`),
  `updateProfile()` (`PUT /me/profile`), `updateMyAvailability(isAvailable)`
  (`PUT /me/availability`). **Availability always sends an explicit
  `{ isAvailable: true/false }`** — never an empty body, because the backend
  reads an empty body as a *toggle* (`BACKEND_FIXES.md` #9), so a retried
  request could flip the state twice. Types from the contract
  (`PharmacistResponse`, `UpsertPharmacistProfileRequest`,
  `PharmacistAvailabilityResponse`, `PharmacistSpecialization`,
  `VerificationStatus`). Query keys live in one shared place:
  `pharmacistProfileKey = ['pharmacist', 'profile']` and
  `consultationKeys.dashboard = ['consultation', 'dashboard']` — Step 8
  reuses it: the dashboard page queries it, and the availability toggle
  invalidates it.
- `src/features/consultation/hooks/usePharmacistProfile.ts` —
  `usePharmacistProfile()` (a 404 means "no profile yet", not an error),
  `useUpdateAvailability()` (on success invalidates the profile query AND
  the dashboard query, toasts `consultation.toast.availabilityUpdated`),
  `useSavePharmacistProfile()` (POST when creating, PUT when updating;
  invalidates the profile query; toasts created/saved).
- `src/features/consultation/pages/AvailabilityPage.tsx` — the real page at
  `/app/availability` (replaces the Step 3 Soon placeholder):
  - Available/Offline `ToggleButtonGroup` wired to
    `updateMyAvailability`; going **Offline asks for confirmation first**
    (`ConfirmDialog`, ported from the old project).
  - **Approval gate:** the Available button is **disabled while
    `verificationStatus !== 'Approved'`** (and currently offline), with the
    `needsApproval` warning: "ملفك لسه متوافقش عليه — مش هتقدر تستقبل
    طلبات جديدة لحد ما الإدارة توافق على ملف الصيدلي."
  - **No weekly slots / timezone:** the weekly-schedule section is an
    honest empty state ("لا توجد ساعات توفر بعد" + a note that the
    backend has no weekly-slots endpoint) and the time-zone card shows
    the device zone with a note that the backend has no time-zone
    setting — the old project's `AvailabilityStatusControl`
    (slots/timezone UI) was **not** ported as functional controls — it
    was mock-only.
  - **404 → create-profile form**, not an error screen.
  - The profile form stays on the same page below the toggle (the profile
    page has no route of its own), with its own availability control hidden
    via the `hideAvailability` prop (ported from the prepared
    `availability-signalr-fix`).
- `src/features/consultation/components/PharmacistProfileForm.tsx` —
  create/edit form (RHF + Zod), fields exactly per the contract:
  syndicate license number, issuing authority, specialization
  (`ClinicalPharmacy` | `HerbalAndComplementaryMedicine`), bio,
  consultation fee, `licenseDocumentUrl` as **plain text** — the backend
  has no file upload anywhere, so there is no upload UI; paste the link.
  Create uses POST when there is no profile, update uses PUT when one
  exists. The verification status shows as a Chip (PendingReview /
  Approved / Rejected / Suspended); when Rejected a note says to contact
  an administrator — **the DTO has no rejection-reason field** (contract
  §6.2), so no reason can be shown and none is invented.
  - **License number rules (verified in the backend handler, Step 4):**
    the request carries BOTH `licenseNumber` and `syndicateLicenseNumber`
    (swagger confirms both, neither required in the schema). The handler
    takes `licenseNumber` first and falls back to `syndicateLicenseNumber`,
    stores the value as `syndicateLicenseNumber`, and **ignores both on
    update** — so the form sends `licenseNumber` on create only, and in
    edit mode the license field is disabled with a "cannot be changed
    after creation" note and omitted from the PUT body. See
    `../BACKEND_FIXES.md` #20 (docs-gap: the precedence is undocumented
    in the guide).
  - Validation: license required on create (backend returns 400
    "License number is required" otherwise); issuing authority ≤ 256,
    document URL ≤ 2048 and http(s) only (the backend enforces the same);
    fee ≥ 0. The form has `noValidate` so the browser's native HTML5
    validation (the `required` attribute) never blocks the submit before
    RHF/Zod runs — without it, submitting with an empty license silently
    did nothing (caught by a failing test in Step 4).
- `src/shared/components/ConfirmDialog.tsx` — ported from the old project
  (same props: open/title/message/confirmLabel/cancelLabel/destructive/
  loading/onConfirm/onClose).
- Routing: the registry entry for `/app/availability` now has
  `component: AvailabilityPage` (`comingInStep: 4` removed). It is
  **pharmacist-only** (role restriction in the registry + `RouteGuard`):
  a patient never sees it in the nav (Step 3 filtering) and a direct
  visit as a patient renders the access-denied page.
- i18n: `consultation.availability.*`, `consultation.profile.*`,
  `consultation.toast.*` added to both `ar.ts` and `en.ts` (parity test
  still green), plus `common.save` / `common.cancel` / `common.confirm`.
- Tests: pharmacistApi (get/create/update profile, availability sends
  explicit `{isAvailable}` true AND false, 404 on getMyProfile),
  AvailabilityPage (toggle calls the API with the right value, offline
  asks for confirmation first, Available disabled when not Approved +
  needsApproval shown, 404 renders the create form, success invalidates
  profile+dashboard queries), profile form (validation errors, create vs
  update path, license omitted on PUT, cancel), ConfirmDialog, plus two
  router tests (pharmacist sees the toggle; pharmacist without profile
  sees the create form on 404). **Total: 109 tests, all passing.**

### Step 4 deviations from the prepared fix (deliberate)

- The old page wrapped the toggle in `<Can
  permission={consultationAvailabilityManage}>` — that permission **does
  not exist in the backend**; the v2 catalogue is exactly the 4
  backend-issued keys (`../BACKEND_FIXES.md` #19). The toggle is gated on
  module + role only, and the backend enforces PharmacistOnly +
  Approved-for-true.
- The old profile page was display-only + switch — v2 adds a real edit
  mode with PUT, because the brief requires it.
- Fee field uses `z.number()` + `register(..., { valueAsNumber: true })`
  instead of `z.coerce.number()`, so the resolver input/output types match
  under strict TS.

## Test Step 4 live (profile + availability)

Prerequisites: backend running (see the port section above), `.env` with
the matching `VITE_API_PROXY_TARGET`, `npm run dev`.

### A. Seeded pharmacist — toggle + update (no new account needed)

The seeded pharmacist (`pharmacist@erp.local`, password in the
integration guide §1.2) is already **Approved + Available**, fee 150 EGP:

1. Log in as the pharmacist → sidebar → **Availability**. You see the
   toggle on **Available**, the status chip **Approved**, and the profile
   form below with the current values (license, specialization
   HerbalAndComplementaryMedicine, fee 150).
2. Toggle to **Offline** → a confirmation dialog appears → confirm. The
   toggle switches, a success toast shows, and the change persists:
   reload the page — it is still Offline. (DevTools → Network →
   `PUT /api/telepharmacy/pharmacists/me/availability` with body
   `{"isAvailable": false}` — never an empty body.)
3. Toggle back to **Available** — no confirmation this time, it goes
   straight through. Reload again — still Available.
4. **Update the profile:** change the fee (e.g. 150 → 200) and/or the bio,
   save — the summary shows the new values. The license field is disabled
   in edit mode: it cannot change after creation (the backend ignores it
   on PUT). Reload — the new fee persists.
5. **Approval gate (cannot trigger with the seeded account):** the gate is
   covered by unit tests. To see it live you need a pharmacist whose
   profile is PendingReview — register one as in section B, log in, and
   the Available button is disabled with the "ملفك لسه متوافقش عليه"
   warning until an admin approves the profile.

### B. Fresh pharmacist — the create flow

The create form only appears when the account has **no profile yet**.
Register a new pharmacist via the API (there are no registration pages
yet), then log in with it and open `/app/availability`:

```bash
curl -X POST http://localhost:5201/api/core/auth/register-pharmacist \
  -H "Content-Type: application/json" \
  -d '{
    "email": "fresh.pharmacist@example.com",
    "phoneNumber": "+201012345679",
    "password": "ChangeMe123!",
    "fullName": "Fresh Pharmacist",
    "tenantId": "11111111-1111-1111-1111-111111111111"
  }'
```

(Use the seed tenant id above, or any existing tenant id. Replace the
password and personal fields with your own.)

Then:

1. Log in with the new account → open `/app/availability`. Instead of the
   toggle you see the **create-profile form** ("إنشاء ملف صيدلي") with an
   info alert that there are no weekly slots/timezone in the backend.
2. Submit with the license empty → the inline error "الحقل ده مطلوب."
   appears and nothing is sent. Fill the license number, specialization,
   fee, and (optionally) a document URL starting with `http://` or
   `https://` — an `ftp://` URL is rejected inline. Submit → the profile
   is created (POST, 200 even on create) and the page switches to the
   toggle + summary view.
3. The new profile is **PendingReview**, so the Available button is
   disabled with the needsApproval warning. The toggle shows Offline.
   (Approving it needs the admin verify endpoint — backend-side, see
   `../BACKEND_FIXES.md` #5: a SuperAdmin with `TenantId = null` cannot
   verify anyone yet.)

## What Step 3 built (entitlements + shell)

- `src/features/access-control/api/entitlementsService.ts` — `get()` calls
  `apiFetch` `GET /core/access/me/entitlements` (contract §3.4, §6.1) and
  normalizes the response. No fallback entitlements are fabricated on
  error — a failed fetch surfaces as an error screen (see the provider).
- `src/features/access-control/api/normalizeEntitlements.ts` — maps the
  wire format to the app model: `"TelePharmacy"` → `"consultation"`,
  `"Core"` and unknown names dropped; `subscriptionStatus` only ever
  `active | expired | suspended` — anything else (including the old
  frontend-only `grace_period`) maps to `null`.
- `src/features/access-control/types.ts` + `permissions.ts` + `policy.ts` —
  the app model: `ModuleKey` is **only** `'consultation'` (the contract
  proves the backend can never return anything else), and `PERMISSIONS`
  holds **exactly the 4 keys the backend issues**
  (`consultation.dashboard.view`, `consultation.case.view`,
  `consultation.case.manage`, `consultation.message.send`).
  `evaluateAccess(entitlements, role, { module?, permission?, anyPermission?, roles? })`
  checks role → module → permission and returns `{ allowed }` or
  `{ allowed: false, reason: 'module' | 'permission' }`. Role is
  checked first on purpose, so a non-staff role reports "no permission"
  instead of the misleading "module not in your plan".
- **Staff-only console — there is NO patient rule any more:** the
  patient lives in the Flutter mobile app, not here. A Patient can
  never log in (`authService` rejects them with a staff-only message
  and stores no session), and the consultations routes require a staff
  role (`STAFF_ROLES` in `policy.ts`: Pharmacist, Doctor, TenantAdmin,
  SuperAdmin). The backend still authorizes patients for Flutter
  (contract §2.5) — that is a backend fact, not a console rule.
- **Subscription enforcement (product decision):** `subscriptionStatus`
  `'expired'` or `'suspended'` (with a tenant present) replaces the whole
  console with a notice page naming the plan, with retry + sign-out —
  never a silent lockout, never a fake login. Implemented in
  `SubscriptionGate`, which wraps the `/app` shell. Staff without a
  tenant (SuperAdmin / TenantAdmin) have `tenant: null` and are never
  blocked by it. `evaluateAccess` deliberately does NOT check subscription
  (the gate owns it). Note: the backend empties `modules` itself when the
  subscription is not active (contract §2.5.4), so the notice is what the
  user sees instead of a misleading "module not enabled".
- `src/features/access-control/components/EntitlementsProvider.tsx` —
  TanStack Query (`['entitlements']`, `staleTime` 60s,
  `refetchOnWindowFocus: true`), mounted in `AppProviders`, fetching only
  while a session exists (`enabled: status === 'authenticated'`). While
  loading — or on error — it replaces the whole app with a loading/error
  screen (retry + sign-out on error; a failed fetch such as the 500 from a
  corrupt `EnabledModulesJson`, `BACKEND_FIXES.md` #7, shows a clear error
  instead of a white page). Provides `{ status, entitlements, role,
  refresh, check, hasModule, can }` via `useAccess()`.
- `ModuleGate` / `Can` / `RouteGuard` / `AccessDenied` — ported from the
  old project. `RouteGuard` wraps every `/app` child route; routes are
  registered statically (v2 uses a static `createBrowserRouter` table,
  unlike the old project's dynamically-built console routes) and the guard
  is what keeps a denied user out — including when entitlements change
  while a page is mounted.
- Shell + registry: `src/app/layouts/AppShell.tsx` (sidebar + navbar,
  language switcher, theme toggle, user menu with role + logout) with
  `Sidebar.tsx` (nav generated from the registry, **filtered by access** —
  a user never sees an entry they cannot open; the availability entry is
  pharmacist-only) and `Navbar.tsx`. `src/app/router/routeRegistry.tsx`
  is the single source of truth: `/app` (real dashboard since Step 8),
  `/app/consultations` (real list + detail since Step 5),
  `/app/consultations/:id` (detail, hidden from the nav),
  `/app/availability` (real page since Step 4, pharmacist only). Entries without a component render the `SoonPage` placeholder
  ("coming in Step N") and stay clickable in the nav (with a "Soon" chip)
  — unlike the old project, where they were disabled buttons.
  `/module-not-enabled` and `/unauthorized` exist as standalone pages too.
- Everyone lands on `/app` after login (`useLogin` + the `/login`
  loader; `location.state.from` still wins). The home page stays public and shows a
  "Console" button when logged in.
- Tests: normalize (TelePharmacy→consultation, grace_period→null, object
  form, throws), entitlementsService (path + normalize + error
  propagation), policy (module/permission/role/anyPermission + NO
  patient rule — a patient is denied the module and the staff roles +
  subscription NOT enforced here), EntitlementsProvider (ready /
  loading / error + retry / idle when logged out), ModuleGate/Can/
  RouteGuard (incl. a patient denied by the gate), router tests
  (login bounce to /app, /app → /login when logged out, pharmacist nav,
  patient denied at `/app` and `/app/consultations` with no nav entries,
  expired subscription notice, entitlements-error screen, in-shell 404) — plus all
  existing tests (LoginPage success now lands on /app; a patient login
  is rejected with the staff-only message and no session).

### Old-project gaps fixed in Step 3 (not repeated silently)

- **Admin routes had `permission` only, no `module`.** v2 has no admin
  routes at all yet — the backend has no tenants/plans/subscriptions/
  complaints endpoints (contract §7), so admin screens would have nothing
  to call. Step 9, after the backend grows them. Every future admin entry
  gets a module AND a permission.
- **Hospital routes had no component ("Soon").** v2 has no hospital
  entries either — no hospital modules exist in the backend. The three
  Soon entries that do exist are honest placeholders with the step that
  builds them.
- **Permissions catalog was PROVISIONAL** except
  `consultation.recommendation.issue`. That key does NOT exist in the
  backend — no endpoint checks it and it is never returned. The old
  frontend gated the prescription feature on a permission that could never
  be granted; the prescription endpoint actually requires
  `consultation.case.manage`, so Step 7 gates on that. The v2 catalogue is
  exactly the 4 backend-verified keys. (Backend side: there are no
  permission keys at all for admin/doctor supervision — see
  `../BACKEND_FIXES.md` #19.)
- **`subscriptionStatus` was read but never enforced.** It is now
  enforced by `SubscriptionGate` (expired/suspended → notice page), and
  `grace_period` is gone (the backend never returns it).

## What Step 2 wired (real login)

- `src/features/auth/api/authService.ts` — `login({ emailOrPhone, password })`
  calls `apiFetch` `POST /core/auth/login` (exact path/fields from the
  contract, confirmed by the integration guide §3.1) and returns a `Session`
  `{ user: { id, role, tenantId, patientId }, accessToken, expiresAt }`,
  with `expiresAt` decoded from the JWT `exp` claim (atob, ported from the
  old `backendMappers.jwtExpiration`). 401 → `InvalidCredentialsError`,
  403 → `AccountInactiveError`; network failures pass through as `ApiError`
  status 0. **A `Patient` role is rejected with `PatientNotAllowedError`
  instead of a Session** — this console is staff-only; the patient uses
  the Flutter app (see the scope section at the top). The service never
  touches storage — the store owns persistence.
  `logout()` is local-only: the backend has no logout endpoint.
- `src/features/auth/hooks/useLogin.ts` — `useMutation` around the service:
  on success it navigates to `location.state.from` (or `/app`) **first**, then
  stores the session; on error it toasts the mapped message. `loginErrorKey`
  maps failures by error **`code` when present** (integration guide §7
  envelope: `INVALID_CREDENTIALS`, `SESSION_EXPIRED`, `FORBIDDEN`,
  `ACCOUNT_DEACTIVATED`, `VALIDATION_ERROR`) and falls back to the HTTP
  status when there is no code/body (contract §4.5: 401/403 have no body).
  The two sources disagreed — the **live `swagger.json` (2026-11-30)
  settled it in favor of the contract**: `ErrorResponse` is `{ message }`
  only and every 401 is declared with no body, so the guide's §7 envelope
  does not exist (see `../BACKEND_FIXES.md` #13, resolved). The dual-shape
  handling stays as harmless defense.
- `src/features/auth/hooks/useLogout.ts` — clears the query cache + session
  and navigates to `/login`.
- `src/features/auth/components/AuthLifecycle.tsx` — mounted in the root
  layout: drops an already-expired stored session on load, runs a timer to
  the JWT `exp` (capped at `MAX_TIMEOUT`), and re-checks on window
  focus/`visibilitychange`. On expiry it clears the session and redirects
  to `/login`.
- `src/features/auth/components/ProtectedRoute.tsx` — redirects to `/login`
  (preserving `location.state.from`) when there is no session or it is
  expired. **Not applied to any route yet** — there are no consoles yet;
  Step 3 applies it.
- `LoginPage` — submit is wired to `useLogin` (the Step 1 placeholder is
  gone). RHF + Zod validation kept; loading state on the button; on failure
  an inline error Alert **and** an error toast show the same message.
  A logged-in user who lands on `/login` is bounced home by the **route
  loader** in `src/app/router/routes.tsx` — not inside the page: a redirect
  inside `LoginPage` races the post-login navigation to `from` and was
  caught by a failing test before this change.
- `HomePage` — when logged in it shows the session card (role, user id,
  session expiry, logout button); when logged out it keeps the
  backend-connectivity status + link to `/login`.
- Session restore: `authStore` rehydrates from `sessionStorage`
  (`merp.v2.session`) at module import, so a refresh keeps the user logged
  in while the token is still valid.
- Tests: `authService` unit tests (success/401/403/network/malformed/
  expired token/**patient login rejected with `PatientNotAllowedError`
  and no session**), `loginErrorKey` tests (code-first, then status fallback),
  `LoginPage` integration (success → home, `from` → back, 401/403/network
  errors, **patient login → staff-only message, no session**), `ProtectedRoute` (redirect/render/expired), `AuthLifecycle`
  (timer expiry, already-expired, valid session), `authStore` rehydration,
  route-loader bounce test — plus the existing smoke + i18n parity tests.

## Backend port — 5201 vs 5000 (read this first)

The backend does **not** always run on port 5000:

- **Docker / production:** port **5000** (Dockerfile, integration guide §1.1).
- **Visual Studio F5 / `dotnet run --project Erp.Api`:** port **5201** —
  the repo's own `src/Erp.Api/Properties/launchSettings.json`, `"http"`
  profile (`applicationUrl http://localhost:5201`; `"https"` adds 7225).

The Vite dev proxy target is configurable: `vite.config.ts` reads
`VITE_API_PROXY_TARGET` (from `.env`, via `loadEnv`) with fallback
`http://localhost:5000`, and applies it to **both** `/api` and `/hubs`.
The app itself keeps using the relative `/api` base URL — only the
dev-server proxy target changes. If you run the backend with dotnet run /
VS, set in `.env`:

```bash
VITE_API_PROXY_TARGET=http://localhost:5201
```

**Before testing login, confirm the port from the backend console line
`Now listening on: ...`** — that line is the truth, not this README.
The swagger UI and JSON live at the same origin, e.g.
`http://localhost:5201/swagger` and
`http://localhost:5201/swagger/v1/swagger.json` when on 5201.

## Run it

```bash
npm install
npm run dev        # http://localhost:5173 (Vite proxies /api + /hubs to VITE_API_PROXY_TARGET)
npm run check      # typecheck + lint + tests + build
```

Environment (copy `.env.example` to `.env`):

```bash
VITE_API_BASE_URL=/api   # dev default; production MUST set the real API origin
VITE_API_PROXY_TARGET=http://localhost:5000   # 5201 if you run the backend via dotnet run / VS
# VITE_SIGNALR_HUB_URL=http://localhost:5000/hubs/consultation  # only if the API runs elsewhere
```

To see the "backend reachable" state, run the backend first
(`dotnet run` on `Erp.Api` — port 5201 — Postgres + Redis up). Without it
the home page correctly reports the backend as unreachable.

## Test login live (against your running backend)

You need an **existing** account — there are no registration pages yet.
The Development database seeds two verified accounts (integration guide
§1.2 — the password is in that table, it is **not** repeated here):

- **Pharmacist:** `pharmacist@erp.local` — UserId
  `22222222-2222-2222-2222-222222222222`, ProfileId
  `55555555-5555-5555-5555-555555555555`, TenantId
  `11111111-1111-1111-1111-111111111111`, specialization
  `HerbalAndComplementaryMedicine`, fee **150 EGP**, status **Approved +
  Available** (useful for Steps 4–7).
- **Patient:** `patient@erp.local` — UserId
  `33333333-3333-3333-3333-333333333333`, PatientId
  `44444444-4444-4444-4444-444444444444`, NationalId `29001011234567`,
  Male, blood type APositive.

Seed accounts exist only when the backend started in Development with the
seed enabled (it seeds on startup). The **patient account is for curl /
Flutter only** — it can never log in to this staff-only console (see the
scope section at the top). If login says "invalid credentials"
for the pharmacist, the seed didn't run — register a patient directly via the API:

```bash
curl -X POST http://localhost:5201/api/core/auth/register-patient \
  -H "Content-Type: application/json" \
  -d '{
    "email": "test.patient@example.com",
    "phoneNumber": "+201012345678",
    "password": "ChangeMe123!",
    "fullName": "Test Patient",
    "nationalId": "29801011234568",
    "dateOfBirth": "1998-05-20",
    "gender": "Female",
    "bloodType": "OPositive",
    "weightKg": 62.5,
    "heightCm": 168.0,
    "emergencyContactName": "Ali Hassan",
    "emergencyContactPhone": "+201087654321"
  }'
```

(Replace the password and personal fields with your own. The response
contains a token — use it for curl (the patient actions in the Step 5
E2E). The new patient still can't log in to the console — patients use
Flutter.)

Steps:

1. Confirm the backend port from its console (`Now listening on: ...`) and
   set `VITE_API_PROXY_TARGET` in `.env` to match (5201 for dotnet run /
   VS, 5000 for Docker). Restart `npm run dev` after changing `.env`.
2. Open `http://localhost:5173` — the home page should say the backend is
   reachable. If it says unreachable, the proxy target port is wrong.
3. Log in as the pharmacist. The home page session card should show the
   right role and user id, and the expiry time (~7 days from now).
4. Log out, then try logging in as the patient (`patient@erp.local`).
   **The staff-only check:** the form shows "هذه المنصة للطاقم الطبي
   فقط — المريض يستخدم تطبيق الموبايل." and no session is stored — you
   stay on the login page (`sessionStorage` key `merp.v2.session` stays
   empty). The patient uses the Flutter app, not this console.
5. Refresh the page while logged in as the pharmacist — you must stay logged in.
6. Log out from the session card — you return to the login page and the
   session is gone (check `sessionStorage` key `merp.v2.session` is empty).
6. ~~Live check for the error-shape contradiction (`BACKEND_FIXES.md` #13)
   — **done, resolved 2026-11-30:** the live `swagger.json` proves the
   contract shape (`ErrorResponse` = `{ message }` only, 401 with no body);
   the guide's §7 envelope does not exist. No action needed.~~
7. Open the swagger JSON at
   `http://localhost:5201/swagger/v1/swagger.json` (or `:5000` if on
   Docker) and confirm the login schema matches the contract (camelCase
   fields, PascalCase role strings).

## Known limits (Step 2)

- **JWT 7 days, no refresh** — the backend issues 7-day tokens with no
  refresh/logout endpoint (contract §4.2, `BACKEND_FIXES.md` #3). The
  session simply ends at `exp`; the user logs in again. Refresh/revoke is
  a backend fix to request.
- **No OTP, no 2FA.**
- **No rate limiting or lockout on login** on the backend
  (`BACKEND_FIXES.md` #4) — the UI validation (required email-or-phone +
  password) is cosmetic only.
- **Registration pages do not exist yet** — see the curl above.
- **The login 401/403 error body is resolved** — the live swagger.json
  (2026-11-30) confirms the contract shape (`{ message }` only, no body
  on 401/403); the guide's §7 envelope does not exist
  (`BACKEND_FIXES.md` #13, resolved). The client still handles both
  shapes as harmless defense.

## What Step 1 contained

- Vite + React 19 + TypeScript (strict) + MUI 9 + TanStack Query 5 + Zustand 5
  + React Router 7 + React Hook Form + Zod + i18next (Arabic-first, RTL) +
  SignalR 10 + Jitsi SDK (installed for later steps, not used yet).
- Dev proxies: `/api` and `/hubs` → the backend (see the port section
  above), `/hubs` with `ws: true`, so SignalR works in dev.
- Real API client (`src/shared/api/client.ts`): JSON, Bearer token from the
  auth store, ProblemDetails errors as `ApiError`, session cleared on 401.
- Minimal auth store (`src/app/store/authStore.ts`): session persisted in
  `sessionStorage` under `merp.v2.session`.
- Home page (`/`): app name, live backend-connectivity status (probes
  `GET /core/access/me/entitlements` without credentials — any HTTP response
  means "up"), language toggle, link to `/login`.
- Shared UI: theme (Cairo), RTL emotion cache, toast, `PageHeader`,
  `LoadingState`, `ErrorState`.
- Tests: app smoke test + i18n parity test (ar/en keys must match exactly).

## Test Step 3 live (entitlements + shell)

Prerequisites: backend running (see the port section above), `.env` with
the matching `VITE_API_PROXY_TARGET`, `npm run dev`.

1. Log in as the **seeded pharmacist** (`pharmacist@erp.local`, password
   in the integration guide §1.2). You land on `/app` — the sidebar shows
   **Dashboard, Consultations, Availability**, each a "coming in Step N"
   placeholder. The sidebar footer shows the tenant name + plan.
2. Log out, log in as the **seeded patient** (`patient@erp.local`).
   **The staff-only check:** the login form shows "هذه المنصة للطاقم
   الطبي فقط — المريض يستخدم تطبيق الموبايل." and **no session is
   stored** — you stay on the login page and the console never opens.
   The patient belongs to the Flutter app. (The old "patient-trap"
   check — a patient seeing consultations with empty entitlements —
   is gone with the patient: there is no patient rule any more.)
3. Log in as the pharmacist, then open `/module-not-enabled` and
   `/unauthorized` directly — both render their standalone pages with a
   back-to-home button.
4. **Expired-subscription notice:** this needs a tenant whose
   `SubscriptionEndsAtUtc` is in the past — the seed tenant is active, so
   you cannot trigger it with the seeded accounts. It is covered by unit
   tests; ask the backend team for an expired-tenant test account (or set
   the seed tenant's `SubscriptionEndsAtUtc` back in the DB) if you want to
   see it live. Expected: the whole console is replaced by the "subscription
   expired" notice naming the plan, with retry + sign-out.
5. **Entitlements-error screen:** stop the backend, log in (the session
   is still valid — the token lives 7 days), and open `/app`: the provider
   shows "could not load your access" with retry. Start the backend again
   and hit retry — the console loads.
6. **Still open from Step 3:** the expired-subscription live check needs
   an expired-tenant account (see "Test Step 3 live" §4). The error-shape
   check is done — resolved via live swagger.json, see #13.

## Conventions ported from the old project

- Same dependency versions and npm scripts as `medical-erp-web`.
- Same strict tsconfigs, `@` alias, vitest setup (jsdom, one worker), and
  query-client defaults (30s staleTime, retry twice on 5xx only).
- Same RTL setup (emotion cache + `stylis-plugin-rtl`), toast API
  (`notify(message, severity?)`), and i18n parity test.

## Deliberate deviations

- **No `BrowserRouter` in `AppProviders`.** The draft listed it, but the
  router lives in `App.tsx` (`createBrowserRouter` + `RouterProvider`, as in
  the old project); nesting a second router would warn and break routing.
- **Cairo font instead of IBM Plex Sans.** v2 is Arabic-first; Cairo covers
  Arabic + Latin in one family (loaded in `index.html`, used in the theme).
- **Default language is Arabic (RTL)**, not English. Saved preference in
  `localStorage` still wins on reload.
- **Theme lives in `src/shared/theme/`** (not `src/app/theme/`).
- **`apiFetch` reads the token directly from `useAuthStore`** instead of the
  old handler-registration indirection, and clears the session on 401 itself.
- **`ErrorState` is self-contained** (the old one depended on a separate
  `StateMessage` component).
- **The `/login` bounce for logged-in users lives in the route loader**
  (`routes.tsx`), not in `LoginPage` — a redirect inside the page races the
  post-login navigation to `from`.
- **Error handling is dual-shape** (code when present, HTTP status otherwise).
  The integration guide (§7) and the contract (§4.5) disagreed about the
  error envelope; the live `swagger.json` (2026-11-30) settled it in
  favor of the contract — `ErrorResponse` is `{ message }` only, 401/403
  have no body (see `../BACKEND_FIXES.md` #13, resolved). The dual-shape
  code stays as harmless defense.
