# Changelog

## 2026-12-12 - 26-fix-review-findings

What changed (fixes for `docs/FINAL_REVIEW.md` H-01, H-02, M-01 to M-07, M-11, L-01 to L-04 and L-06):
- Payments:
  - A pending online booking whose card charge is running cannot be cancelled (`409 PAYMENT_IN_PROGRESS`).
  - A charge captured after the booking ended is always recorded for review with its transaction id.
  - A confirmation failure flags the right payment.
  - Consultation charges use the key `consultation-payment-{paymentId}`.
  - A refund without a transaction id is refused (`409 PAYMENT_TRANSACTION_ID_MISSING`), and the gateway account owner records the id with `POST /api/v1/tenant/payments/{id}/gateway-transaction` (TenantAdmin) or `POST /api/v1/admin/payments/{id}/gateway-transaction` (SuperAdmin, consultation payments).
  - Charge and refund routes answer `503 PAYMENTS_UNAVAILABLE` without a payment gateway.
- Privacy:
  - Inpatient admissions and requests need a file or booking at the tenant.
  - The clinical reason of an admission request is for treating doctors and nurses only.
  - Research analytics are protected against differencing; the engine report is month-aligned and has no `day` grain.
  - Upload links sign the declared size.
  - The discharge summary window applies to doctors.
  - Discharge AMA and death are restricted to clinicians.
  - The consultant brief window runs from the rejection.
  - A booking without a visit grants history only until 24 hours after its slot.
- Cross-tenant history (owner decision M-02): it needs the history-sharing consent and the patient's approval of the tenant. New patient routes `GET/POST /api/v1/core/patients/me/history-access` and `POST .../{tenantId}/revoke`. An online booking the patient made at the tenant, or a file there before this change, counts as approval.
- Booking limit: one shared check for hold, online booking and waitlist offer; upcoming confirmed bookings count.
- New error codes `PAYMENT_IN_PROGRESS`, `PAYMENT_TRANSACTION_ID_MISSING`, `PAYMENT_TRANSACTION_ID_ALREADY_SET`, `PAYMENTS_UNAVAILABLE` and `HISTORY_ACCESS_NOT_FOUND`. Postman has three history-access requests in the legal and consent folder.

Client impact:
- The patient app needs a history-access screen (approve a hospital, list, revoke).
- Clients may now see `409 HOLD_LIMIT_REACHED` on `POST /bookings/online`, `409 PAYMENT_IN_PROGRESS` on cancel, more `null` research figures, and `404 PATIENT_NOT_FOUND` on inpatient admission for patients without a relationship to the tenant.

Migrations:
- Core `20261212084625_TenantHistoryApprovals`: new table `core.patient_tenant_history_approvals`; existing patient files are grandfathered as approvals.
- Consultations `20261212083335_ConsultationRejectedAt`: new column `consultations.RejectedAtUtc`, backfilled from `UpdatedAt`.

Decisions taken: see `tools/autonomous/reports/26-fix-review-findings.md`.

## 2026-12-12 - 20-design-pharmacy-marketplace

What changed (docs only, nothing built):
- Design of `Erp.Modules.PharmacyMarketplace` (schema `pharmacy_marketplace`): `docs/Architecture.md` section 11, `docs/ERD.md` and `docs/Class_Diagram.md` "Planned ... (Pharmacy marketplace design, task 20)", `docs/API_Integration_Guide.md` section 11. Covers partner pharmacies as `Pharmacy` tenants with documents, verification and expiry; branches, hours and delivery radius; new roles `PharmacyOwner`, `PharmacyPharmacist`, `PharmacyAssistant`; the master drug catalog with versioned imports through `IDrugCatalogSource` (development dataset only); offers and own products; orders from a platform prescription, a photo or products with per-pharmacy consent, pharmacist review, substitutions, timers and statuses; controlled medicines blocked everywhere; cash and card; commission; a signed ledger with cash debt, limit and netting; weekly payouts reusing `IPayoutGateway` and `IFieldEncryptor`; statements and reports.
- Slice plan: task 21 (partners, catalog, offers) and task 22 (orders and money), with later slices listed in Architecture 11.0.
- `rules.md` PLANNED DESIGNS names the new planned sections; `docs/OWNER_DECISIONS.md` gains 11 Open entries.

Migrations: none.

Decisions taken: see `tools/autonomous/reports/20-design-pharmacy-marketplace.md`.

## 2026-12-12 - 16b-owner-followups

What changed (owner decisions of 2026-12-12 on family links):
- Booking notifications of a dependent reach every guardian with an open link (`PatientNotificationFanOut`, Core): confirmation, reminder with its signed links, reschedule, swap, cancellation (system cancellations included), no-show, waitlist offer, feedback request and the refund of a hospital booking, in the guardian's own inbox and channels under the guardian's preferences and the type catalog. The child's first name is in the in-app message only; the guardian's copy has `dependentPatientId` in its metadata. Fanned out inside the event's inbox handler (a redelivered event never notifies twice). A link ended by the desk stops delivery at once, including queued external deliveries (`FAMILY_LINK_ENDED`). The patient's own copy is unchanged.
- `POST /api/v1/core/patients/me/dependents` (`PatientOnly`): a guardian adds a new child under 18 and books for the child at once; it reuses the desk's document resolution and duplicate checks; a possible duplicate is `409 DEPENDENT_REQUIRES_DESK_VISIT` without naming the record; the health-data consent is recorded as given by the guardian (`ConsentMethod.GuardianApp`); the link is `CreatedByGuardian` (not verified by desk); audited `AddDependentByGuardian`; client ids and `Idempotency-Key`.
- `GET /api/v1/core/patients/me/dependents` lists app-created children too (`verifiedByDesk`, `createdByGuardian`). `IPatientGuardianshipReader.IsGuardianOfAsync` accepts any open link; the new `IsDeskVerifiedGuardianOfAsync` keeps the Inpatient guardian view on desk-verified links (unchanged behavior).
- New error code `DEPENDENT_REQUIRES_DESK_VISIT`. Postman: two requests in folder "13d".

Migrations:
- Core `20261212060609_AppCreatedDependents`: `patient_guardianships.CreatedByGuardian` (default false) and a nullable `VerifiedAtTenantId`.

Decisions taken: see `tools/autonomous/reports/16b-owner-followups.md`.

## 2026-12-12 - 17-impl-inpatient-core

What changed:
- Design first (owner decisions of 2026-12-12): Architecture section 10 and API section 10 now say that a guardian of a minor sees the live admission status only (no clinical data, bed, bill or deposit), relatives of an adult see nothing of an open admission, the patient's own app shows the discharge summary and medications after discharge, and that deposits are never required by default but a tenant may require one per room type for elective admissions only (`AdmissionType` Elective or Emergency recorded by staff, `409 ELECTIVE_DEPOSIT_REQUIRED`).
- New module `Erp.Modules.Inpatient` (schema `inpatient`, Architecture section 4.7, API section 3.18): room types, wards, rooms and beds; bed states and status changes; admission requests from a checked-in or just-completed booking of the tenant or direct; the admission aggregate (admit with the elective deposit rule and the gender policy, transfer within the branch, attending doctor and care team, discharge order with a versioned summary, discharge with the AMA and death rules, cancellation in error); census stay charges and the admission fee as chargeable items (contract version 2); desk deposits with gapless `DEP-` receipts in the reception cash drawer and refunds by refund approval mode; the bed board; the patient and guardian app view; feeds of beds and admissions; module gating with writes on open admissions allowed while read-only.
- SharedKernel: `IOutpatientEncounterReader`, `ICashDrawerDirectory`, `ICashDrawerCollectionSource`, `IUserLookupService.GetPatientBasicsAsync`, inpatient and deposit integration events, three policies, 19 error codes; `ModuleCatalog` marks `Inpatient` built.
- Core: `modules` on `GET /api/v1/core/me`; inpatient notifications (category `Inpatient`) and file opening on admission; 17 audit actions; `enabledModulesJson` accepts `Inpatient` for hospitals with `HospitalBookings`.
- HospitalBookings: the encounter reader and the drawer directory; cash drawer reports include deposits and deposit refunds.
- Accounting: the deposit consumer fills `patient_account_entries`; the running bill answers for an admission with deposits and no charge yet.
- Postman: folder "14b Inpatient core"; the collection's tenant is created with `Inpatient`.

Migrations:
- `InpatientDbContext` `20261212053425_InitialInpatient` (new schema `inpatient`, 16 tables, sync sequence, the `erp_sync_track()` trigger on 8 tables, the open-admission and open-bed-stay partial unique indexes). No migration for the other contexts (audit actions and notification types are stored as text).

Decisions taken: see `tools/autonomous/reports/17-impl-inpatient-core.md`.

## 2026-12-12 - 19-impl-price-lists

What changed (run before tasks 17 and 18, as the task 16 slice plan requires):
- New module `Erp.Modules.Accounting` (foundation, schema `accounting`, gated by `HospitalBookings`): billable services catalog, payers (structure only), self-pay and payer price lists per tenant or branch with history rows, default list per scope, archive, price history and price quote; `IPriceListReader` (SharedKernel `Billing`) with a per-instance cache (`Billing:PriceCacheSeconds`, 60); the charge items store fed by `ChargeableServiceRenderedIntegrationEvent` and the new `ChargeableServiceVoidedIntegrationEvent` (idempotent per item id, version 1 messages read with defaults, void before item supported); running bills for the desk (procedure and medicine lines as unnamed subtotals) and the patient's own outpatient bill; a patient's charge list; offline price feeds; the `billing.charges` report source. Routes under `/api/v1/billing` (API guide section 3.17, Architecture section 4.6), new policy `BillingDeskRead`.
- `ChargeableServiceRenderedIntegrationEvent` contract version 2 (additive optional fields, `ChargeableServiceContract.Normalize`); `ChargeableServiceTypes` gained the inpatient types. HospitalBookings publishes version 2 items with their price source and publishes the void event when a charged booking's payment is refunded (desk refund at cancellation, approved desk refund, gateway refund).
- HospitalBookings: `POST /schedules/slots` accepts a missing `consultationFee` (the examination price from the list, `409 PRICE_NOT_SET` without one); unscheduled walk-ins without `fee` take the list price, or are recorded at 0 as `Unpriced`; a fee different from the list price is the audited override. The walk-in endpoint flushes its events before answering.
- New error codes: `PRICE_NOT_SET`, `PRICE_LIST_NOT_FOUND`, `PRICE_LIST_IN_USE`, `BILLABLE_SERVICE_NOT_FOUND`, `PAYER_NOT_FOUND`, `ENCOUNTER_NOT_FOUND`. New audit actions: `ChangePrice`, `CreatePriceList`, `ArchivePriceList`, `MakeDefaultPriceList`, `CreateBillableService`, `UpdateBillableService`, `CreatePayer`, `UpdatePayer`.
- Postman collection: new folder "14a Price lists, chargeable items and running bills" (and the day 7 and 8 date variables). Docker: both Dockerfiles copy the new project; the API migrates the new context on startup.
- Docs: planned task 19 parts of Architecture section 10, ERD, Class Diagram and API guide section 10 moved into the regular sections; `rules.md` section 2 (architecture, module map, CHARGEABLE SERVICES, database schemas), CROSS-MODULE CONTRACTS, OFFLINE-READY API, FEE CHANGES, PRICING AND INSURANCE and PLANNED DESIGNS updated.

Migrations:
- Accounting `20261212042623_InitialAccounting`: schema `accounting` with `billable_services`, `payers`, `price_lists`, `price_list_items`, `charge_items`, `charge_item_voids`, `patient_account_entries`, outbox and inbox, `sync_sequence`, the sync trigger function and triggers, and the partial unique default-list index.
- HospitalBookings `20261212042605_SlotFeePriceListSource`: `schedule_slots.FeePriceListItemId`, `FeeServiceCode`, `FeeServiceName` (nullable).

Decisions taken: see `tools/autonomous/reports/19-impl-price-lists.md` (owner decisions of task 16 applied: price lists in the Accounting foundation, unpriced items at 0, unnamed desk subtotals).

## 2026-12-12 - 15b-owner-followups

What changed (owner decisions of 2026-12-12 on tasks 12 to 15):
- Research analytics: the legacy `GET /api/v1/hospital-bookings/analytics/research` takes only `from` and `to`; `hospitalCenterId`, `specialty` and `bookingType` are refused (`400 VALIDATION_ERROR`). The diagnosis split gets complementary suppression against the completed-visit total (shared `SmallCellSuppression`).
- Consultations: a patient's request (direct or for a slot) to a suspended consultant answers `400 CONSULTANT_UNAVAILABLE` with the same message as an unavailable consultant; a suspended, unverified or unavailable consultant's slot calendar is empty for everyone but the consultant. The consultant's own routes keep `403 CONSULTANT_SUSPENDED`.
- Core identity: national ids and passport numbers are stored as `IFieldEncryptor` ciphertext plus an HMAC-SHA256 lookup hash (new required secret `Encryption:LookupHashKey`, checked at startup) and the last four characters. Search, uniqueness and duplicate checks use the hash; only the patient's own profile decrypts. `PatientIdentityBackfill` encrypts plaintext rows at every startup and is safe to re-run. Foreign patients register with `passportNumber` and `nationality` in the app and at the desk (unique per nationality, same duplicate checks); an adult without a document is refused (`IDENTITY_DOCUMENT_REQUIRED`).
- Family links: `core.patient_guardianships`; desk routes `POST/GET /api/v1/tenant/patients/{guardianPatientId}/dependents` and `.../dependents/{dependentPatientId}/end`; `GET /api/v1/core/patients/me/dependents`. A child is registered without a document as a dependent; the guardian holds, books, pays, lists, cancels, prints and reads visits for the dependent with `dependentPatientId` (HospitalBookings `PatientActor` over `IPatientGuardianshipReader`), every action and read audited. Search by the guardian's document lists the dependents.
- Queue display device: `RegisteredDevice.Kind` (`Workstation`, `QueueDisplay`); `GET /api/v1/hospital-bookings/queue-display/device` with `X-Display-Key` (`IQueueDisplayDeviceAuthenticator`, rate limiter `queue-display`); the key works nowhere else and never signs in (`DEVICE_NOT_FOR_SIGN_IN`).
- New error codes: `IDENTITY_DOCUMENT_REQUIRED`, `PASSPORT_ALREADY_EXISTS`, `DEPENDENT_NOT_LINKED`, `GUARDIANSHIP_NOT_ELIGIBLE`, `DEPENDENT_ALREADY_LINKED`, `DEPENDENT_LINK_NOT_FOUND`, `DISPLAY_KEY_INVALID`, `DEVICE_NOT_FOR_SIGN_IN`. New audit actions: `LinkDependent`, `EndDependentLink`, `ReadDependentRecord`, `ActForDependent`.
- Settings: `Encryption:LookupHashKey` (compose `ENCRYPTION_LOOKUP_HASH_KEY`, required), `RateLimiting:QueueDisplayPermitLimit` (`RATE_LIMITING_QUEUE_DISPLAY_PERMIT_LIMIT`). Postman collection: new folder "13d Identity documents, family links and the queue display device"; the replay test now sends the collection's request headers.
- `rules.md`: the two FRONT DESK AND PATIENT EXPERIENCE bullets merged into one; CROSS-MODULE CONTRACTS, SECRETS, PATIENT APP, research analytics and CONSULTANT DETAILS updated.

Migrations:
- Core `20261212034234_PatientIdentityProtectionFamiliesAndDisplays`: new patient identity columns (ciphertext, key id, hash, last four for national id and passport, nationality), `patients.NationalId` nullable without its unique index (legacy plaintext, emptied by the backfill), `core.patient_guardianships`, `registered_devices.Kind` (default `Workstation`).

Decisions taken: see `tools/autonomous/reports/15b-owner-followups.md`; new Open entries in `docs/OWNER_DECISIONS.md`.

## 2026-12-12 - 16-design-inpatient

What changed (design only, no code):
- `docs/Architecture.md` section 10 (planned): the `Inpatient` module (wards, rooms, beds and bed states, admission requests from visits or direct, admission, transfer, discharge, bed management board, stay census charges, deposits, care team and ward shift assignments, clinical access matrix, guardians and dependents, behavior when the module lapses), inpatient clinical records (vitals with a configurable NEWS2-based early warning score and escalation, medication orders and administration record with due, overdue and duplicate-dose rules, procedures, consumables, notes, tasks, SBAR handover, downtime report), offline feeds, notifications, reports, the chargeable-service contract version 2 with the mapping of the existing outpatient event, the void event, per-tenant price lists and payers with `IPriceListReader`, the charge items store and the running bill. Slice plan: real order 19, 17, 18, with binding scope adjustments in section 10.0. Section 1.1 points to it; the stale duplicate row of `ChargeableServiceRenderedIntegrationEvent` in section 3.2 was merged into one row.
- `docs/ERD.md`, `docs/Class_Diagram.md`: planned tables and classes for schemas `inpatient` and `accounting`.
- `docs/API_Integration_Guide.md` section 10: planned routes per slice and planned error codes.
- `rules.md`: CHARGEABLE SERVICES names the version 2 contract rules; PLANNED DESIGNS names the task 16 sections.

Migrations: none.

Decisions taken: see `tools/autonomous/reports/16-design-inpatient.md`; new Open entries in `docs/OWNER_DECISIONS.md` (guardian of an admitted child, where price lists live, stay day counting, deposits and discharge with a balance, medicine charges, procedure and medicine names on the desk's running bill, early warning defaults and sign-off, offline duplicate doses, who admits and inter-branch transfers, what patients see of their admission, services without a price).

## 2026-12-12 - 15-impl-basics-and-patient-experience

What changed:
- Core: `GET /api/v1/core/me` (header profile with the session branch) and profile photos; tenant letterhead and logo (`/api/v1/tenant/branding`, `ITenantBrandingReader`) printed on receipts and queue tickets; patient registry (`docs/Architecture.md` section 8.2): desk registration of patients without an app account with the signed consent and a valid Egyptian national id, per-tenant file numbers (also opened by the first service a tenant renders), duplicate detection, rate-limited and audited search, reversible merge of desk-registered duplicates.
- HospitalBookings (section 6.6): working hours, vacations and holidays block slot creation (bookings inside a new block are kept and the desk and doctor notified); gapless receipt numbers per branch with provisional offline references; cash drawer shifts with server totals, audited closing variance, a printable closing report and a change feed; call-in with the wait-time report ending at the first call-in; a names-free queue display feed; QR self check-in with short-lived booking-bound codes; reminders with signed confirm and cancel links (anonymous, rate-limited) and in-app confirmation; a waitlist that offers released slots under the booking rules; free follow-up windows per doctor (audited as a fee override, no gateway call online); tenant-only feedback.
- New reports `hospital.cash-drawer` and `hospital.feedback`; new notification types `BOOKING_REMINDER`, `WAITLIST_SLOT_OFFERED`, `FEEDBACK_REQUESTED`, `SCHEDULE_BLOCK_CONFLICT`; template placeholders `confirmLink` and `cancelLink`; policies `TenantStaff` and `CashDrawerRead`; rate limiter policies `patient-search` and `booking-links`.
- New error codes: `NATIONAL_ID_INVALID`, `ACTION_TOKEN_INVALID`, `PHOTO_NOT_SUPPORTED`, `PATIENT_MERGE_NOT_FOUND`, `CASH_DRAWER_SHIFT_NOT_FOUND`, `SCHEDULE_BLOCK_NOT_FOUND`, `WAITLIST_ENTRY_NOT_FOUND`, `POSSIBLE_DUPLICATE_PATIENT`, `PATIENT_MERGE_NOT_ALLOWED`, `PATIENT_ALREADY_MERGED`, `SLOT_BLOCKED`, `SLOT_OUTSIDE_WORKING_HOURS`, `CASH_DRAWER_SHIFT_ALREADY_OPEN`, `CASH_DRAWER_SHIFT_CLOSED`, `WAITLIST_ALREADY_JOINED`, `FOLLOW_UP_NOT_ELIGIBLE`, `FEEDBACK_ALREADY_SUBMITTED`, `FEEDBACK_NOT_ALLOWED`, `CHECK_IN_NOT_AVAILABLE`.
- Additive API changes: walk-in `useFreeFollowUp` and `provisionalReceiptReference`, online booking `useFreeFollowUp`; booking responses and the bookings feed gain receipt, call-in, attendance, follow-up and drawer fields; the receipt's document number is the receipt number; `PrintableDocument.letterhead`; `BookingPaymentMethod.FreeFollowUp`.
- New settings: `HospitalBookings:*` (time zone, reminders, waitlist offer, check-in code, `ActionTokenKey`), `Notifications:BookingActionBaseUrl`, `RateLimiting:PatientSearch*` and `BookingLinkPermitLimit` (compose: `HOSPITAL_TIME_ZONE`, `REMINDER_HOURS_BEFORE`, `BOOKING_ACTION_BASE_URL`, `BOOKING_ACTION_TOKEN_KEY`). Postman collection: new folder "13c Front desk basics and patient experience".

Migrations:
- Core `PatientRegistryBrandingAndProfile`: `core.patient_file_numbers`, `core.patient_file_counters`, `core.patient_merges`, `core.tenant_brandings`; columns `users.IsDeskRegistered`, `users.PhotoFileId`, `patients.RegisteredByTenantId`, `patients.MergedIntoPatientId`.
- HospitalBookings `FrontDeskQueueAndPatientExperience`: `cash_drawer_shifts` (sync trigger), `receipt_counters`, `doctor_working_hours`, `schedule_blocks`, `waitlist_entries`, `doctor_follow_up_policies`, `visit_feedback`, `patient_merge_moves`; new booking columns and indexes.

Decisions taken: see `tools/autonomous/reports/15-impl-basics-and-patient-experience.md`; new Open entries in `docs/OWNER_DECISIONS.md` (merge scope, national id handling, reminders over SMS and WhatsApp, bookings inside a new block, free follow-up rules, feedback visibility, queue display, cash drawer rules).

## 2026-12-12 - 14-impl-reporting-engine

What changed:
- Reporting engine (`docs/Architecture.md` section 4.5): SharedKernel `Reporting` contracts (`ReportDefinition`, `IReportSource`, `IReportingDbContextFactory<T>` on `ConnectionStrings:ReportingReplica` or the primary, `SqlReportSpec` and `SqlReportExecutor` with `GROUPING SETS` in a read-only transaction, `SmallCellSuppression`, `ReportPeriods`), Core `ReportEngine`, `ReportJobRunner` and `ReportingBackgroundService`, report sources in Core (platform subscription revenue, churn, tenant usage, commission, payouts; tenant branch activity) and HospitalBookings (bookings, walk-ins, no-shows, refunds, revenue, top services, top diagnoses, slot utilization, wait time, my patients, research).
- Routes `/api/v1/reports/catalog`, `/{reportKey}/run`, `/{reportKey}/drill-down`, `/{reportKey}/exports`, `/exports`, `/exports/{id}`, `/exports/{id}/download`, `/saved` (CRUD), `/schedules` (CRUD); policy `ReportsRead`. Relative periods and period buckets in `Reporting:TimeZone` (`Africa/Cairo`); period comparison; drill-down without patient fields; CSV, XLSX and PDF exports through object storage with short-lived links; schedules delivering `REPORT_READY` links to recipients with their own access.
- Top diagnoses for the TenantAdmin (owner decision): whole months, 5 distinct patients per group, a code hidden for a period when any month is small, totals over shown groups, no drill-down, every read audited (`ReadClinicalAggregateReport`).
- V-15: `GET /analytics/research` widens the range to whole UTC days, applies complementary suppression and computes diagnosis percentages over the shown groups.
- New error codes: `REPORT_NOT_FOUND`, `REPORT_QUERY_INVALID`, `SAVED_REPORT_NOT_FOUND`, `REPORT_EXPORT_NOT_FOUND`, `REPORT_EXPORT_NOT_READY`, `REPORT_SCHEDULE_NOT_FOUND`, `REPORT_RECIPIENT_NOT_ALLOWED` (`EXPORT_TOO_LARGE` widened to report exports). New audit actions: `ReadClinicalAggregateReport`, `ExportReport`, `SaveReport`, `UpdateSavedReport`, `DeleteSavedReport`, `CreateReportSchedule`, `UpdateReportSchedule`, `DeleteReportSchedule`. New notification type `REPORT_READY`.
- New settings: `ConnectionStrings:ReportingReplica`, `Reporting:*` (compose: `REPORTING_REPLICA_CONNECTION`, `REPORTING_TIME_ZONE`). Postman collection: new folder "13b Reporting engine".

Migrations:
- Core `ReportingEngine`: `core.saved_reports`, `core.report_schedules`, `core.report_exports`.
- HospitalBookings `ReportingIndexes`: report indexes on `bookings`, `clinical_visits` and `schedule_slots`.

Decisions taken: see `tools/autonomous/reports/14-impl-reporting-engine.md`; new Open entries in `docs/OWNER_DECISIONS.md` (report time zone, whose access a schedule uses, drill-down content, refund and wait time dating).

## 2026-12-12 - 12-impl-consultant-commission-payouts

What changed:
- Consultant account status (owner decision DD-09): `ConsultantProfile.AccountStatus` (`Active`, `Suspended`, reason, time, actor) replaces the consultant subscription. Slots, availability, requests and acceptance need a verified profile and an active account (`403 CONSULTANT_SUSPENDED`). `PATCH /api/v1/admin/consultants/{id}/status` (audited `UpdateConsultantStatus`, `ConsultantStatusChangedIntegrationEvent`, notification `CONSULTANT_STATUS_UPDATED`). The subscription route, provisioning fields and listing filter stay as deprecated adapters. The public consultant listing has its own `PublicConsultantResponse` (V-19) and hides suspended consultants.
- Commission (Core): rate history per consultant (`PUT/GET /api/v1/admin/consultants/{id}/commission`, never retroactive, audited `ChangeCommissionRate`); provisioning requires `commissionPercent`; checkout refuses with `409 COMMISSION_RATE_NOT_SET` before any gateway call; the rate is frozen on the payment's ledger entries.
- Append-only consultant ledger (`Earning`, `Commission`, `RefundReversal`, `CommissionReversal`, `Payout`, `PayoutReturned`, `Adjustment`; database trigger), balances summed in SQL, release `Payouts:HoldDays` after completion (`ConsultationCompletedIntegrationEvent`) or a cancellation without a refund. Ledger adjustments by SuperAdmin (audited).
- Weekly payouts (`ConsultantPayoutService`, Sunday 06:00 Africa/Cairo): statements per consultant and week, claims under a per-consultant advisory lock and a unique (consultant, week) index, `IPayoutGateway` with the payout id as idempotency key; declined payouts fail and return the money, unknown outcomes go to `RequiresManualReview` (`POST /api/v1/admin/payouts/{id}/resolve`, audited). Payout holds (audited). `MockPayoutGateway` in Development and tests only; `Payouts:Enabled` defaults to false elsewhere and enabling it without a provider stops startup.
- Payout accounts encrypted with `IFieldEncryptor` (AES-256-GCM, `Encryption:FieldKey` required outside Development, key id for rotation); responses show the last 4 characters; changes audited, notified (`PAYOUT_ACCOUNT_CHANGED`) and held 48 hours.
- Consultant routes `/api/v1/consultants/me/earnings`, `/statements`, `/statements/{id}/print`, `/print.pdf`, `/payout-account`. SuperAdmin routes `/api/v1/admin/payouts`, `/api/v1/admin/reports/commission`, `/reports/payouts`, `/reports/consultant-balances`. Owner console: consultant rows show account status, reason and commission rate; the summary adds `consultantPayouts`.
- New notifications: `CONSULTANT_STATUS_UPDATED`, `PAYOUT_PAID`, `PAYOUT_FAILED`, `PAYOUT_ACCOUNT_CHANGED`. `SubscriptionStatusChangedIntegrationEvent` removed.
- New error codes: `CONSULTANT_SUSPENDED`, `COMMISSION_RATE_NOT_SET`, `PAYOUT_NOT_FOUND`, `PAYOUT_NOT_RESOLVABLE`, `STATEMENT_NOT_FOUND`, `PAYOUT_ACCOUNT_NOT_FOUND`. New audit actions: `UpdateConsultantStatus`, `ChangeCommissionRate`, `PlacePayoutHold`, `ReleasePayoutHold`, `AddLedgerAdjustment`, `ResolvePayout`, `ChangePayoutAccount`.
- New settings: `Encryption:FieldKey`, `Encryption:FieldKeyId`, `Encryption:RetiredFieldKeys:<id>`, `Payouts:*`. Postman collection: new folder "12 Consultant commission, ledger and payouts"; the platform owner and versioning folder is now 13.

Migrations:
- Consultations `20261211234246_ConsultantAccountStatus`: adds the account status columns, maps the data (verified, current or pending subscription -> `Active`; otherwise `Suspended` with a review reason), drops `SubscriptionStatus` and `SubscriptionExpiresAtUtc`.
- Core `20261211234314_ConsultantCommissionAndPayouts`: `consultant_commission_rates`, `consultant_ledger_entries` (with the append-only trigger), `consultant_payout_holds`, `consultant_payout_accounts`, `consultant_payouts`, `consultant_statements`, `consultant_payout_runs`.

Decisions taken: see `tools/autonomous/reports/12-impl-consultant-commission-payouts.md`; new Open entries in `docs/OWNER_DECISIONS.md` (minimum payout amount, what a patient sees for a suspended consultant, commission rates of existing consultants).

## 2026-12-12 - 11-impl-owner-console

What changed:
- Platform owner console (Core, SuperAdmin only, `/api/v1/admin/console/*`): summary; subscriber list for tenants (status, plan, modules, expiry, last payment, last activity, health flags) and consultants (current subscription state, verification, specialization, affiliation, consultations completed in 30 days), pharmacies empty until they exist; filters, search, sort and DB-side paging; tenant detail (business contacts, branches, staff counts by role, subscription, payments, 12 months of usage, health, notes); business contacts (audited); append-only internal notes (audited, a database trigger refuses updates and deletes); monthly logo and revenue churn report; CSV and XLSX exports of the subscriber list and the churn report (formula-injection safe, synchronous up to `Console:MaxExportRows`, audited `ExportConsoleData`).
- Activity: sign-in and session refresh set `User.LastSignInAtUtc` (migrated from the newest refresh token for existing users).
- Daily usage snapshot `core.tenant_usage_daily` (`TenantUsageSnapshotService`, hourly check, advisory lock) fed by `ITenantUsageReader` in Core (sign-ins, active staff, storage), HospitalBookings (bookings, visits) and Consultations (completed consultations of tenant consultants).
- New SharedKernel contracts: `IBranchDirectory` (HospitalBookings), `ITenantUsageReader`, `ITabularExporter` (in-house CSV and XLSX writer, no package), `IConsultantMetricsReader.ListConsultantSubscribersAsync`.
- New error codes: `SUBSCRIBER_NOT_FOUND`, `CONTACT_NOT_FOUND`, `EXPORT_TOO_LARGE`. New audit actions: `CreateTenantContact`, `UpdateTenantContact`, `DeleteTenantContact`, `AddSubscriberNote`, `ExportConsoleData`.
- New settings: `Console:ChurnAfterDays`, `Console:MaxExportRows`, `Console:AtRiskTrendPercent`, `Console:AtRiskInactiveDays`, `Console:RenewalDueDays`, `Console:UsageSnapshotIntervalMinutes`, `Console:UsageBackfillDays`.
- Postman collection: new folder "11 Platform owner console"; the platform owner and versioning folder is now 12.

Migrations: `Core` `PlatformOwnerConsole` (tables `tenant_contacts`, `subscriber_notes` with the append-only trigger, `tenant_usage_daily`; `users.LastSignInAtUtc` with backfill; indexes); `HospitalBookings` `ConsoleUsageIndexes`; `Consultations` `ConsoleUsageIndexes`.

Decisions taken (three new Open entries in `docs/OWNER_DECISIONS.md`): exact monthly usage counts (no small-count suppression), UTC day and month boundaries, the at-risk and churn thresholds. Engineering choices are in the task 11 report (churn from current module rows, last activity also on refresh, in-house XLSX writer).

## 2026-12-12 - 10-impl-billing-and-module-gating

What changed:
- Platform billing (Core): module price history (monthly and yearly, yearly below 12 monthly), tenant plans (storage quota, upload rates, reserved size limits), one subscription per tenant with module rows (`Pending`, `Active`, `PastDue`, `Expired`, `Suspended`, `Removed`), subscription payments recorded by the SuperAdmin with list, discount and agreed amounts (client id), voids, suspend, resume, module removal, plan changes; module dependencies (`Inpatient`, `Surgery` need `HospitalBookings`); every mutation audited with its reason.
- Lifecycle job: `PastDue` at the end of the paid period, `Expired` after `Billing:GraceDays` (7); reminders 30, 7 and 1 days before the end. New notifications `SUBSCRIPTION_RENEWAL_DUE`, `SUBSCRIPTION_EXPIRED`; events `TenantModulesChangedIntegrationEvent` (replaces the tenant use of `SubscriptionStatusChangedIntegrationEvent`) and `SubscriptionRenewalDueIntegrationEvent`.
- Module gating: every HospitalBookings and Consultations route (and the tenant refund routes) answers `403 MODULE_NOT_ENABLED` to staff of a tenant without the module, and `403 SUBSCRIPTION_INACTIVE` to new activity while the module is read-only; work on existing bookings and consultations goes on. Patient holds, online bookings and consultation requests are gated by the target's tenant; public lists hide what cannot be booked. SuperAdmin is never gated.
- Reports (SuperAdmin): revenue by month, tenant and module; expected monthly income; upcoming renewals and overdue modules. TenantAdmin reads the own subscription and payments.
- Plan limits: a tenant's storage quota and upload rates come from its plan (`ITenantPlanLimitsReader`).
- Media: HEIC refused by default (`Media:HeicEnabled=false`, also in the worker); patients hide their own documents (`DELETE /api/v1/core/patients/me/documents/{id}`), purged after `Media:HiddenDocumentRetentionDays` (unset: kept); chat files never affected.
- Compatibility: the tenant subscription fields were migrated and dropped; `POST /api/admin/tenants` and `PATCH /api/admin/tenants/{id}/subscription` keep working as adapters, and tenant responses keep `subscriptionPlan`, `subscriptionStatus`, `subscriptionExpiresAtUtc` (computed).
- New error codes: `MODULE_NOT_ENABLED`, `MODULE_DEPENDENCY_MISSING`, `MODULE_NOT_AVAILABLE`, `MODULE_PRICE_NOT_SET`, `MODULE_NOT_SUBSCRIBED`, `SUBSCRIPTION_PAYMENT_NOT_FOUND`, `PAYMENT_ALREADY_VOIDED`, `PLAN_NOT_FOUND`.
- New settings: `Billing:GraceDays`, `Billing:ReminderDays`, `Billing:LifecycleIntervalMinutes`, `Billing:AccessCacheSeconds`, `Media:HiddenDocumentRetentionDays`, `Media:HiddenDocumentPurgeIntervalMinutes`.
- Postman collection: new folder "10 Platform billing, module gating and hiding a patient document"; the platform owner folder is now 11.

Migrations: `Core` `PlatformBillingAndModuleGating`.

Decisions taken (three new Open entries in `docs/OWNER_DECISIONS.md`): a read-only module still allows writes that finish existing work; a renewal inside the grace period continues from the old end; which tenant types each module is sold to. Engineering choices are in the task 10 report (empty plan limits mean the platform default, retention applied at purge time, the gate as a middleware before binding and validation).

## 2026-12-11 - 09-impl-legal-and-consent

What changed:
- Legal documents (Core): versioned per document type and audience in Arabic and English, drafts edited and published by the SuperAdmin (audited, with a reason, notice period and editorial-fix flag), acceptance per user and version, and seeded placeholder texts titled "DRAFT - to be replaced by a lawyer" (published only in Development).
- New-activity gate: `RequireLegalAcceptance()` answers `403 LEGAL_ACCEPTANCE_REQUIRED` or `403 CONSENT_REQUIRED` on patient holds, online bookings, consultation requests, checkout and document uploads, consultant acceptance and slot publishing, and TenantAdmin administrative writes. Doctors, nurses, reception and the SuperAdmin are never blocked.
- Patient consents: health-data processing, platform-wide history sharing and telemedicine, granted and withdrawn from the app or recorded by the front desk from a signed paper form (client id, sync batch), with `IPatientConsentReader`.
- `register-patient` accepts accepted versions, history-sharing consent and locale; register, login and refresh return `pendingLegalDocuments` (additive).
- History access: other tenants' visits, prescriptions and medications are shown to the treating doctor or nurse only with history-sharing consent (history endpoint, clinical feeds with consent-bound cursors, clinical summary with `otherProviderRecordsHidden`). The consultant brief keeps only the medications. `TenantId` added to the two hospital visit events; summary entries store `SourceTenantId`.
- Booking care team: nurses are assigned to a booking by reception, the TenantAdmin or the booking's doctor; only an assigned nurse reads the patient's history (replaces the interim checked-in rule). Booking responses and the bookings feed carry `careTeam`.
- New error codes: `LEGAL_ACCEPTANCE_REQUIRED`, `CONSENT_REQUIRED`, `LEGAL_DOCUMENT_NOT_FOUND`, `LEGAL_VERSION_OUTDATED`, `LEGAL_VERSION_NOT_DRAFT`, `CONSENT_NOT_FOUND`, `NURSE_NOT_ELIGIBLE`, `CARE_ASSIGNMENT_NOT_FOUND`.
- New policies: `PatientConsentDesk`, `HospitalCareTeamWrite`. New setting: `Legal:PublishPlaceholdersInDevelopment` (default `true`, Development only).
- Postman collection: legal acceptance steps for the admin, patient and consultant, and a new folder for legal texts, consents and the care team.

Migrations: `Core` `LegalDocumentsAndPatientConsents`; `HospitalBookings` `BookingCareAssignments`.

## 2026-12-11 - 08-design-phase4

What changed (docs only, no code):
- Phase 4 design, marked "planned, not built":
  - `docs/Architecture.md` section 9;
  - the "Planned tables" diagram in `docs/ERD.md`;
  - the "Planned classes" diagram in `docs/Class_Diagram.md`;
  - `docs/API_Integration_Guide.md` section 9 (routes and planned error codes).
- What the design covers:
  - legal documents and patient consent, which replace the task 03 interim history rules (task 09);
  - per-module platform billing, module gating, plan-based storage limits, and the task 07 media follow-ups (task 10);
  - the owner console and CRM (task 11);
  - consultant commission, ledger and weekly payouts (task 12);
  - registered devices, branch sessions and notification channels (task 13);
  - the reporting engine (task 14);
  - constraints for task 15.
- Slice order, dependencies and scope adjustments: `docs/Architecture.md` section 9.0. The task files are unchanged.
- `rules.md`:
  - new PLANNED DESIGNS rule;
  - the EXTERNAL ADAPTERS exception for `NoOpPushNotificationSender` now names task 13 as the slice that removes it.
- `docs/OWNER_DECISIONS.md`: nine new Open questions.
- `docs/Architecture.md` section 4.1 points to the planned replacement.

Migrations: none.

Decisions taken (owner review in `tools/autonomous/reports/08-design-phase4.md`):
- The notification providers abstraction is built in task 13, together with devices and sessions. The session list with remote sign-out moves from task 15 to task 13.
- `IBranchDirectory` and the CSV/XLSX exporter are built in task 11, their first consumer.
- Existing routes keep working through compatibility adapters, so no `/api/v2` is needed: the tenant subscription patch and the consultant subscription patch.

## 2026-12-11 - 07-file-storage-and-chat-attachments

What changed:
- Storage: `IFileStorageService` now signs direct upload and download links. `S3FileStorageService` (AWSSDK.S3, any S3 API, SeaweedFS by default) in every environment; `LocalFileStorageService` (moved to Core, HMAC-signed `/api/v1/files/local/{token}` links with range support) only in Development and tests. Startup fails outside Development with local storage or a missing or weak S3 secret. The old multipart upload and the streaming download through the API are removed.
- File registry in Core (`core.stored_files`, `IMediaFileService`): upload tickets after type, extension, size, declared duration, consultation, document-space and per-tenant quotas, and per-tenant and per-user upload rates (checked under a per-partition advisory lock); confirm checks the stored size; signed links only for ready files; server-side copies. Per-partition storage prefixes (`tenants/`, `consultants/`, `patients/`) with `quarantine/` and `files/` areas. Storage outages answer `503 STORAGE_UNAVAILABLE` for file operations only.
- Media worker (`backend/src/Erp.MediaWorker`, own container `media-worker`): fair claim from `core.stored_files`, real signature check, ClamAV INSTREAM scan, image re-encoding without metadata with EXIF orientation applied (SkiaSharp), HEIC to JPEG (`heif-convert`), video and voice note duration checks and metadata-free remux (ffprobe/ffmpeg), thumbnails, video poster frames and PDF first-page previews (`pdftoppm`), retries with backoff, Failed after the last attempt, expiry of unconfirmed uploads, heartbeat health check. It raises `StoredFileProcessedIntegrationEvent`; Consultations sends `AttachmentStatusChanged` to the room.
- Chat: shared `ChatService` for the hub and new REST endpoints (`POST /messages` with client-generated ids, `POST /messages/delivered`, `POST /messages/read`, `GET /messages/history` with a cursor); sent, delivered and read states; `StartTyping`/`StopTyping` with `UserTyping`; `MessagesDelivered`; attachments by file reference, own confirmed uploads only, attached once; message type from the file (new `Video`, `VoiceNote`).
- Attachment endpoints: `POST /consultations/{id}/attachments/uploads`, `.../{fileId}/confirm`, `GET .../attachments`, `GET .../attachments/{fileId}` (state and signed links), `POST .../attachments/from-document`, `POST .../attachments/{fileId}/save-to-documents`. Consultation prescription PDFs must be the consultant's own PDF uploads.
- Patient documents (`core.patient_documents`, `IPatientDocumentService`): `POST /api/core/patients/me/documents/uploads`, `/{id}/confirm`, `GET /`, `GET /{id}`.
- New error codes: `MEDIA_DURATION_TOO_LONG`, `STORAGE_LINK_INVALID`, `FILE_NOT_FOUND`, `DOCUMENT_NOT_FOUND`, `ATTACHMENT_QUOTA_EXCEEDED`, `STORAGE_QUOTA_EXCEEDED`, `UPLOAD_NOT_RECEIVED`, `UPLOAD_EXPIRED`, `ATTACHMENT_NOT_READY`, `UPLOAD_RATE_LIMITED`, `STORAGE_UNAVAILABLE`.
- Docker: `seaweedfs`, `clamav`, resource-limited `media-worker` and an always-on `redis` in compose; volumes `seaweed_data` and `clamav_db` replace `uploads_data`; `backend/Dockerfile.mediaworker`; the API image restores the new project.
- Postman collection: the attachment flow (link, direct upload, confirm, message, ready file and download, receipts, history page, save to documents); the replay test runs a media worker pass and supports non-JSON bodies and signed storage URLs.
- rules.md: the local-storage exception is removed (S3 adapter shipped), FILE STORAGE and CHAT ATTACHMENTS describe the enforced behavior, new contracts `IMediaFileService` and `IPatientDocumentService`, S3 secret validation, client-generated ids for chat and files, compose services and volumes.

Migrations:
- Core `20261211201705_MediaFilesAndPatientDocuments` (tables `core.stored_files` and `core.patient_documents` with their indexes).
- Consultations `20261211201716_ChatMessageReceiptsAndAttachments` (columns `AttachmentFileId`, `DeliveredAtUtc`, `ReadAtUtc` on `consultations.chat_messages`, unique filtered index on `AttachmentFileId`, history index on `(ChatRoomId, SentAtUtc, Id)`).

Decisions taken (owner review in `tools/autonomous/reports/07-file-storage-and-chat-attachments.md`; open ones in `docs/OWNER_DECISIONS.md`): quota and rate defaults, HEIC conversion with a switch, no patient document delete yet; a file still being scanned may be sent in chat; the stored size is checked at confirm because a pre-signed PUT cannot cap the size.

## 2026-12-11 - 06-video-jitsi

What changed:
- Real Jitsi JWTs behind `IVideoProvider` (finishes verification finding V-03). `Video:Provider` selects self-hosted Jitsi (`JitsiVideoProvider`: HS256 with `Jitsi:AppSecret`, or RS256 with `Jitsi:PrivateKey` and `Jitsi:KeyId`) or JaaS (`JaasVideoProvider`: RS256 with the JaaS app id, key id and private key, rooms under `<app id>/`). Each token names one participant (user id, display name), one room (random 128-bit name), carries the moderator flag for the consultant, disables recording, live streaming, transcription and dial-out, and expires after `Video:TokenLifetimeMinutes` (default 10, at most 60).
- New `POST /api/v1/consultations/{id}/join-video`: the consultation's patient or consultant gets its own token while the call is active (`409 VIDEO_CALL_NOT_ACTIVE` otherwise; `403` for anyone else, SuperAdmin included). `start-video` returns `VideoJoinResponse` (adds `tokenExpiresAtUtc` and `isModerator`; replaces `StartVideoResponse`).
- `VideoCallStarted` and `IncomingVideoCall` no longer carry `serverUrl`, `roomName`, `joinUrl` or `token`; `VideoCallEnded` is now also sent on restart, cancellation and prescription issue.
- Server-side end of call: `VideoCallService` ends sessions in the caller's transaction and, after commit, closes the room on a self-hosted Jitsi through prosody `mod_muc_end_meeting` (`Jitsi:EndMeeting:*`, RS256 system token) and broadcasts `VideoCallEnded`; failures are logged, never surfaced.
- `Consultation.StartVideo` guards its states and always writes the row, so concurrent starts end in `409 CONCURRENCY_CONFLICT` instead of two active sessions.
- Audit actions `StartVideoCall`, `JoinVideoCall`, `EndVideoCall` (tokens are never audited).
- Startup validation (`VideoConfiguration`): outside Development the selected mode needs a valid key (secret of 32+ characters, RSA of 2048+ bits), `https`, and not public `meet.jit.si`; in Development a missing secret becomes a random per-process secret. `docker-compose.yml` no longer requires `JITSI_APP_SECRET` unconditionally; the API checks the selected mode instead.
- Docs: new `docs/JITSI_SELF_HOSTING.md` (docker-jitsi-meet with JWT, coturn TURN server, peer to peer, end-meeting); Docker guide, `.env.example`, API guide, SignalR contract, error catalog, Architecture, Class diagram, README, rules.md VIDEO and SECRETS, Postman collection (join-video, join after end).

Migrations: none (`AuditActionType` gained three values, stored as strings; no schema change).

Decisions taken: see `docs/OWNER_DECISIONS.md` (no recording of calls, display name in the token, token lifetime) and the task report.

## 2026-12-11 - 05-api-contract-readiness

What changed:
- API versioning: canonical `/api/v1/...` routes; the unversioned `/api/...` routes stay as permanent aliases (the prefix is removed before routing, so sync, idempotency and batch paths work with both). `Api-Version: v1` header; unknown versions answer `404 API_VERSION_UNSUPPORTED`. Policy in `docs/API_Integration_Guide.md` section 1.4.
- OpenAPI: summaries, authorization text, `Idempotency-Key` header, examples for every request and response object, and per-status error codes on every operation (`ErrorCatalog`, `.WithErrorCodes(...)`).
- New docs: `docs/API_Error_Catalog.md`, `docs/SignalR_Contract.md`, `docs/api-collection/Healthcare-ERP.postman_collection.json`, `docs/OWNER_DECISIONS.md`; guide sections 1.4, 1.5 and 8 (client types).
- Printable documents as JSON (with a thermal layout) and server-rendered PDF: queue ticket and receipt (new, `HospitalTicketRead` and `HospitalReceiptRead`), visit report PDF, prescription JSON and PDF (audited `PrintVisitPrescription`). New `409 RECEIPT_NOT_AVAILABLE`.
- CORS exposes `Idempotent-Replayed`, `Api-Version`, `Location`, `Content-Disposition`, `Retry-After`.
- Tests: end-to-end SignalR tests with the real client package (`Microsoft.AspNetCore.SignalR.Client` 9.0.23, MIT), contract tests (versioning, OpenAPI, error catalog against the source), document tests, and a replay of the whole Postman collection.

Migrations: none (`AuditActionType` gained `PrintVisitPrescription`, stored as a string).

Decisions taken: see `docs/OWNER_DECISIONS.md` (Arabic in server PDFs, invoice document, who prints receipts, meaning of the unversioned routes).


## 2026-12-11 - 01-batch6-cleanup (audit batch 6)

What changed:
- Request validation: FluentValidation validators for every request body and the research analytics query, run by one shared endpoint filter after authorization; `400` `ErrorResponse` with per-field `errors`. Stronger rules on registration (email format, password of 8+ characters with a letter and a digit, phone format, date of birth, weight and height).
- Emails are unique ignoring case through `User.NormalizedEmail`; login accepts any case.
- All entity and DTO timestamps are `DateTimeOffset`.
- `Roles`, `ModuleNames` and new `Policies` constants replace string literals; typed flags on `ConsultationPaymentTarget` and a typed `ProvisionUserFailure` replace status and code string comparisons.
- Dead code removed: `IRegulatoryService`, `BookingStatus.InProgress`, `BookingHistoryAction.Started`, `HospitalSlotStatus.Blocked`, `SlotStatus.Blocked`, the unused `Block()` and `UpdateClinicalDetails` methods. `EnabledModulesJson` is validated on write.
- Patient visit history and visit reports are projected in SQL before paging.
- Research analytics: required date range (at most 366 days), own tenant only for non-SuperAdmin, SQL aggregation, counts covering fewer than 5 distinct patients suppressed, no revenue, diagnoses grouped by the new optional ICD-10 `ClinicalVisit.DiagnosisCode` (doctor callers only).

Migrations:
- Core `20261211170938_NormalizedUserEmail` (adds and back-fills `core.users.NormalizedEmail`, moves the unique index from `Email` to it).
- HospitalBookings `20261211170941_ClinicalVisitDiagnosisCode` (adds indexed `hospital_bookings.clinical_visits.DiagnosisCode`).

Decisions taken:
- Validation failures return `400` (not `422`), keeping the existing contract and specific codes such as `INVALID_AMOUNT`.
- The research minimum group size counts distinct patients and applies to every reported count, not only to whole groups.
- `diagnosisCode` is optional so existing clients keep working; visits without a code are left out of the diagnosis breakdown.
- Module gating by `EnabledModulesJson` is left to the platform billing task.


## 2026-12-11 - 03-fix-verification-findings

What changed:
- Payments: charges no longer stop on client disconnect; a gateway error or timeout during capture goes to `RequiresManualReview` (consultation checkout) or cancels the online booking, releases its slot and records the payment for manual review in Core. Stale pending charges are swept into manual review (`Payments:PendingChargeTimeoutMinutes`, default 15). Core records unconfirmed hospital charges directly as `RequiresManualReview`; cancellation and confirmation-failed handlers retry while the payment is not recorded yet.
- Sessions: hub connections close on token expiry and on user or tenant revocation (registry plus periodic revalidation); SignalR Redis backplane when `Cache:Provider` is Redis (package `Microsoft.AspNetCore.SignalR.StackExchangeRedis` 9.0.23).
- Clinical access: history shows only the caller's tenant's visits; Nurse access only while the patient is checked in; consultants get the brief patient profile; hospital prescription edits update the Core clinical summary (`HospitalPrescriptionChangedIntegrationEvent`).
- Consultations: unanswered requests expire at `ExpiresAtUtc` (job, consent reader, checkout `409 CONSULTATION_EXPIRED`); request, accept (fee change) and reject notifications; reject and prescription issue audited; prescription PDF must be an uploaded attachment; unapproved herbs cannot be prescribed; herb creation is SuperAdmin-only and audited; uploads only while the consultation is in progress, with file signature checks; clients cannot send `SystemNotice`; consultant slot creation is locked per consultant; cancel and prescription end active video sessions.
- Video (interim for task 06): random room names per call, no token in room broadcasts, no room details for SuperAdmin, `Jitsi:AppSecret` required outside Development.
- Hospital: desk refunds follow the refund approval mode (`POST /bookings/{id}/desk-refund`, `paymentStatus` filter on `GET /bookings`, new `IRefundApprovalPolicyReader`); `ChargeableServiceRenderedIntegrationEvent` for walk-ins and online confirmations; audit rows for department, slot, check-in, reschedule, swap and report diagnosis reads; `Created` history row for pending online bookings and `PaymentConfirmed` on confirmation; aggregate state guards; doctor schedule locks cover every day of a range; slot doctor name from the account.
- SuperAdmin responses carry no patient personal or clinical data (bookings, reports, consultations, payments, patient account status).
- Hardening: outbox `LastError` stores exception type names only; approval code attempts reserved atomically; bootstrap SuperAdmin password checked outside Development; PostgreSQL published on 127.0.0.1 in compose; shared constants for subscription target types and the unknown actor role.

Migrations: none (new enum values are stored as strings; `has-pending-model-changes` clean for all contexts).

Decisions taken (owner review in `tools/autonomous/reports/03-fix-verification-findings.md`):
- Owner decisions: consultants pay no subscription but the existing guard stays until task 12; SuperAdmin never receives patient personal or clinical data.
- Interim fixes for video (task 06), storage (task 07) and history-sharing consent (task 09) instead of the full features.

## 2026-12-11 - 04-offline-sync-foundation

What changed:
- Idempotency: `IdempotencyMiddleware` (after authentication, authorization and rate limiting) honors `Idempotency-Key` on every authenticated `POST`/`PUT`/`PATCH`/`DELETE`: per-user claim in the new `core.idempotency_records` table (contract `IIdempotencyStore`, implemented in Core), replay of the stored final response with `Idempotent-Replayed: true`, `422 IDEMPOTENCY_KEY_REUSED`, `409 IDEMPOTENCY_KEY_IN_PROGRESS`, `400 IDEMPOTENCY_KEY_INVALID`; 5xx, 401, 408, 429 and exceptions release the key; `IdempotencyRecordCleanupService` purges after `Idempotency:RetentionHours` (24). Auth endpoints, refund approval-code issue and start-video opt out (`.WithoutIdempotency()`).
- Change feeds: `GET /api/hospital-bookings/sync/hospital-centers`, `/departments`, `/schedule-slots`, `/bookings` (policy `HospitalSyncRead`: TenantAdmin, Reception, Doctor, Nurse; optional `hospitalCenterId`; slots and bookings within `Sync:OperationalWindowDays`, default 30) and `/patients/{patientId}/clinical-visits`, `/visit-prescriptions` (Doctor or Nurse with an active care relationship, own tenant only, audited `SyncClinicalHistory`). Opaque cursors bound to caller, collection and scope (`400 SYNC_CURSOR_INVALID`), tombstones for soft-deleted records, server `createdAt`/`updatedAt`.
- Database change tracking: `SyncTxId`/`SyncSeq` columns and the `erp_sync_track` trigger on six `hospital_bookings` tables; feeds read below the oldest running transaction, so late commits are never skipped. The trigger also sets `UpdatedAt` when a write did not.
- Batch: `POST /api/sync/batch` runs 1 to 100 queued operations in order through the full pipeline with per-operation results (`Applied`, `Duplicate`, `Conflict`, `Rejected`, `Failed`); endpoints that opt out of idempotency return `BATCH_OPERATION_NOT_SUPPORTED`. The pipeline now calls `UseRouting()` explicitly so batch operations are routed like direct requests.
- Client-generated ids on walk-in bookings (`id`), clinical visits (`visitId`) and prescription items (`id`); existing ids return `409 DUPLICATE_RESOURCE`. Prescription item changes touch the prescription so it moves in the feed.
- rules.md: new OFFLINE-READY API rule; `IIdempotencyStore` added to the contract list.

Migrations:
- Core `20261211183504_IdempotencyRecords` (table `core.idempotency_records`).
- HospitalBookings `20261211183514_OfflineSyncTracking` (sequence `hospital_bookings.sync_sequence`, `SyncTxId`/`SyncSeq` columns and indexes on six tables, function `erp_sync_track()` and its triggers).

Decisions taken (owner review in `tools/autonomous/reports/04-offline-sync-foundation.md`):
- `Idempotency-Key` stays optional on direct calls (required in batches) so existing clients keep working.
- Feeds exist for `HospitalBookings` only; Consultations is not an offline feature, and Core directories are follow-ups.
- Clinical feed pages that return no records are not audited.
