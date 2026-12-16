/**
 * HospitalBookings DTOs, enums, request and query types — staff module.
 *
 * Source of truth: `HOSPITAL_BOOKINGS_SPEC.md` (verified 2026-12-09
 * against repo backend HEAD 679a664 + real-Jitsi-JWT fix), itself read
 * from `Erp.Modules.HospitalBookings` (`HospitalBookingsDtos.cs`,
 * `Enums/*.cs`, `HospitalDirectoryEndpoints.cs`, `BookingEndpoints.cs`,
 * `VisitAndAnalyticsEndpoints.cs`).
 *
 * Wire conventions (spec §1): property names are camelCase on the wire,
 * enums are strings, all timestamps are `DateTimeOffset` (ISO 8601, UTC
 * in practice — typed here as `string`), all ids are GUID strings.
 * Successful responses are the DTO / paged envelope directly (no
 * `success: true` wrapper). Errors carry the standardized envelope with
 * a machine-readable `code` — the api layer surfaces it via `ApiError`
 * and never swallows 404s/409s (spec §7).
 */

/* ------------------------------------------------------------------ */
/* Enums (spec §2 — exact wire strings)                                */
/* ------------------------------------------------------------------ */

/** `centerType` — default `"Hospital"` when omitted on create. */
export type HospitalCenterType = 'Hospital' | 'MedicalCenter' | 'Clinic';

/**
 * Slot `status`. `Blocked` is never set by any endpoint (no
 * block/unblock endpoint exists); `Held` only arises from the
 * patient-only hold flow and never appears in the slots list.
 */
export type HospitalSlotStatus = 'Available' | 'Held' | 'Booked' | 'Blocked';

export type BookingType = 'Online' | 'WalkIn';

/** `priority` — Normal = 1, Urgent = 2, Emergency = 3. Default `Normal`. */
export type BookingPriority = 'Normal' | 'Urgent' | 'Emergency';

/**
 * Booking `status`. `InProgress` is never set by any endpoint (no
 * start-visit endpoint exists). Walk-ins are created directly as
 * `Confirmed`, never `PendingPayment`.
 */
export type BookingStatus =
  | 'PendingPayment'
  | 'Confirmed'
  | 'CheckedIn'
  | 'InProgress'
  | 'Completed'
  | 'Cancelled'
  | 'NoShow';

/**
 * Backend `BookingPaymentMethod`. Walk-in requests accept only Cash/Card/POS
 * (`OnlineGateway` is online-only). `FreeFollowUp` is never sent: the server
 * stores it when a booking uses the patient's free follow-up (nothing is
 * charged), so it only appears on responses.
 */
export type BookingPaymentMethod = 'OnlineGateway' | 'Cash' | 'Card' | 'POS' | 'FreeFollowUp';

/** The subset of `BookingPaymentMethod` a walk-in booking may use (§6.1). */
export type WalkInPaymentMethod = 'Cash' | 'Card' | 'POS';

export type BookingPaymentStatus = 'Paid' | 'Pending' | 'RefundPending' | 'Refunded' | 'RefundedAtDesk';

/** History `actionType`. `Started` is never recorded (see `BookingStatus`). */
export type BookingHistoryAction =
  | 'Created'
  | 'Rescheduled'
  | 'Swapped'
  | 'CheckedIn'
  | 'Started'
  | 'Completed'
  | 'Cancelled'
  | 'NoShow';

/** Tenant subscription status — drives the §7.6 guard. */
export type SubscriptionStatus = 'Pending' | 'Active' | 'Suspended' | 'Expired';

/* ------------------------------------------------------------------ */
/* Response DTOs (spec §3, §8.5–§8.8)                                  */
/* ------------------------------------------------------------------ */

export interface HospitalCenterResponse {
  id: string;
  /** Null when created by SuperAdmin without a tenant. */
  tenantId: string | null;
  name: string;
  centerType: HospitalCenterType;
  address: string | null;
  phone: string | null;
  /** The reception-permission flag (spec §7.3) — read only via GET /hospitals. */
  allowReceptionRescheduleOrSwap: boolean;
  /** Always `true` in practice — no API can change it. */
  isActive: boolean;
  departments: DepartmentResponse[];
}

export interface DepartmentResponse {
  id: string;
  hospitalCenterId: string;
  name: string;
  /** Free text — must match the slot/booking `specialty` string for filters to line up. */
  specialty: string;
  roomNumber: string | null;
  /** Always `true` — no API can change it. */
  isActive: boolean;
}

export interface ScheduleSlotResponse {
  id: string;
  hospitalCenterId: string;
  departmentId: string;
  /** User id (Core users table), NOT a consultant profile id. */
  doctorUserId: string;
  /** Free text as entered at slot creation. */
  doctorName: string;
  specialty: string;
  startAtUtc: string;
  endAtUtc: string;
  /** EGP. */
  consultationFee: number;
  status: HospitalSlotStatus;
  /** Only set while `Held` (patient flow); `null` otherwise. */
  heldUntilUtc: string | null;
}

/** `DeskRefundRequest` — the code is needed only from Reception in the ReceptionWithApprovalCode refund mode. */
export interface DeskRefundRequest {
  approvalCode?: string;
}

/** 201 body of POST /bookings/{id}/desk-refund/approval-codes. The code is single-use and lives about 5 minutes. */
export interface DeskRefundApprovalCodeResponse {
  codeId: string;
  bookingId: string;
  code: string;
  expiresAtUtc: string;
}

export interface BookingResponse {
  id: string;
  /** Server-generated `"HB-" + yyyyMMdd + "-" + <8 hex>`, opaque — do not parse. */
  bookingNumber: string;
  hospitalCenterId: string;
  hospitalName: string;
  departmentId: string;
  departmentName: string;
  /** `null` for ad-hoc walk-ins (no slot). */
  scheduleSlotId: string | null;
  /** Patient PROFILE id — NOT the patient user id. */
  patientId: string;
  patientName: string | null;
  doctorUserId: string;
  doctorName: string;
  specialty: string;
  bookingType: BookingType;
  priority: BookingPriority;
  status: BookingStatus;
  paymentMethod: BookingPaymentMethod;
  paymentStatus: BookingPaymentStatus;
  /** Walk-in ad-hoc: submitted `fee`, or `0` if omitted. */
  paidAmount: number;
  currency: string;
  /** Set at creation for walk-in/confirmed-online; `null` while `PendingPayment`. */
  paidAtUtc: string | null;
  scheduledStartUtc: string;
  scheduledEndUtc: string;
  bookedAtUtc: string;
  /** Creation time for walk-ins; first check-in wins for online bookings. */
  arrivedAtUtc: string | null;
  /**
   * Per hospital + department + UTC calendar day, counting ALL non-deleted
   * bookings of that day (including cancelled ones), + 1. Never renumbered.
   */
  queueNumber: number;
  referralSourceType: string | null;
  referralReferenceId: string | null;
  referralNotes: string | null;
  cancellationReason: string | null;
  cancelledAtUtc: string | null;
  // Fields the backend returns that older fixtures omit (optional for that reason).
  /** Only filled for the booking's doctor / the patient. */
  patientNotes?: string | null;
  queuePosition?: number | null;
  careTeam?: BookingCareTeamMember[] | null;
  /** Branch-sequential receipt number once paid. */
  receiptNumber?: string | null;
  provisionalReceiptReference?: string | null;
  calledInAtUtc?: string | null;
  attendanceConfirmedAtUtc?: string | null;
  isFreeFollowUp?: boolean;
  followUpOfBookingId?: string | null;
  cashDrawerShiftId?: string | null;
}

/** A nurse assigned to a booking's care team (`CareTeamMemberDto`). */
export interface BookingCareTeamMember {
  assignmentId: string;
  nurseUserId: string;
  nurseName: string | null;
  assignedAtUtc: string;
}

export interface BookingHistoryDto {
  id: string;
  actionType: BookingHistoryAction;
  performedByUserId: string;
  performedByRole: string;
  previousSlotId: string | null;
  newSlotId: string | null;
  previousStartUtc: string | null;
  newStartUtc: string | null;
  swappedWithBookingId: string | null;
  notes: string | null;
  occurredAtUtc: string;
}

/** `GET /bookings/{id}` — booking + history, oldest first (§6.3). */
export interface BookingDetailResponse {
  booking: BookingResponse;
  history: BookingHistoryDto[];
}

export interface VisitPrescriptionItemDto {
  id: string;
  medicationName: string;
  dosage: string;
  frequency: string | null;
  duration: string | null;
  instructions: string | null;
}

export interface VisitPrescriptionDto {
  id: string;
  /** `"RXH-" + yyyyMMdd + "-" + <8 hex>`, opaque. */
  prescriptionNumber: string;
  diagnosisSummary: string;
  generalInstructions: string | null;
  followUpDateUtc: string | null;
  issuedAtUtc: string;
  /** Excludes soft-deleted items. */
  items: VisitPrescriptionItemDto[];
}

export interface ClinicalVisitResponse {
  id: string;
  bookingId: string;
  hospitalCenterId: string;
  departmentId: string;
  patientId: string;
  doctorUserId: string;
  doctorName: string;
  specialty: string;
  chiefComplaint: string | null;
  diagnosis: string;
  clinicalNotes: string | null;
  /** A string containing JSON (or any text) — NOT a nested object (§8.1, A9). */
  vitalsJson: string | null;
  visitedAtUtc: string;
  completedAtUtc: string | null;
  isCompleted: boolean;
  /** Always present after `POST .../visit`, but typed nullable. */
  prescription: VisitPrescriptionDto | null;
}

/**
 * `GET /visits/{visitId}/print` — flat print-ready payload (§8.5).
 * JSON, not a PDF — the UI renders it into a printable view.
 */
export interface VisitPrintResponse {
  visitId: string;
  bookingNumber: string;
  hospitalName: string;
  hospitalAddress: string | null;
  hospitalPhone: string | null;
  departmentName: string;
  roomNumber: string | null;
  doctorName: string;
  specialty: string;
  patientId: string;
  patientName: string | null;
  /** = `visitedAtUtc`. */
  visitDateUtc: string;
  completedAtUtc: string | null;
  chiefComplaint: string | null;
  diagnosis: string;
  clinicalNotes: string | null;
  vitalsJson: string | null;
  /** `null` if no prescription row. */
  prescriptionNumber: string | null;
  generalInstructions: string | null;
  followUpDateUtc: string | null;
  /** `[]` if no prescription; excludes soft-deleted items. */
  prescriptionItems: VisitPrescriptionItemDto[];
}

/** One row of `GET /patients/{patientId}/visits` (§8.6). */
export interface HospitalVisitSummaryResponse {
  visitId: string;
  bookingId: string;
  bookingNumber: string;
  visitDateUtc: string;
  completedAtUtc: string | null;
  hospitalCenterId: string;
  hospitalName: string;
  departmentName: string;
  doctorUserId: string;
  doctorName: string;
  specialty: string;
  diagnosis: string;
  clinicalNotes: string | null;
  /** `null` if no prescription row — normally present. */
  prescription: VisitPrescriptionDto | null;
}

/**
 * One row of `GET /reports/visits` (§8.7) — one row per BOOKING, not per
 * visit; a booking with no visit yet still appears, with `visitId` /
 * `diagnosis` / `completedAtUtc` as `null`. Note: NO `currency`, NO
 * `scheduledEndUtc`, NO queue number (unlike `BookingResponse`).
 */
export interface VisitReportItemResponse {
  bookingId: string;
  bookingNumber: string;
  hospitalCenterId: string;
  hospitalName: string;
  departmentId: string;
  departmentName: string;
  patientId: string;
  patientName: string | null;
  doctorUserId: string;
  doctorName: string;
  specialty: string;
  bookingType: BookingType;
  priority: BookingPriority;
  status: BookingStatus;
  paymentMethod: BookingPaymentMethod;
  paymentStatus: BookingPaymentStatus;
  paidAmount: number;
  scheduledStartUtc: string;
  bookedAtUtc: string;
  visitId: string | null;
  diagnosis: string | null;
  completedAtUtc: string | null;
}

/**
 * `GET /analytics/research` — de-identified aggregate (`HospitalBookingsDtos.cs`).
 * Every count covering fewer than `minimumGroupSize` distinct patients is
 * null (suppressed) and whole groups below it are omitted.
 */
export interface ResearchAnalyticsResponse {
  fromUtc: string;
  toUtc: string;
  minimumGroupSize: number;
  totalBookings: number | null;
  onlineBookingsCount: number | null;
  walkInBookingsCount: number | null;
  completedVisitsCount: number | null;
  cancelledCount: number | null;
  noShowCount: number | null;
  bySpecialty: ResearchAnalyticsBySpecialty[];
  byDiagnosis: ResearchAnalyticsByDiagnosis[];
  byStatus: ResearchAnalyticsByStatus[];
  dailyTrends: ResearchAnalyticsDailyTrend[];
  suppressedGroupsCount: number;
}

export interface ResearchAnalyticsBySpecialty {
  specialty: string;
  bookingsCount: number;
  completedVisitsCount: number | null;
  onlineCount: number | null;
  walkInCount: number | null;
}

export interface ResearchAnalyticsByDiagnosis {
  diagnosisCode: string;
  count: number;
  percentage: number;
}

export interface ResearchAnalyticsByStatus {
  status: string;
  count: number;
}

export interface ResearchAnalyticsDailyTrend {
  /** `"yyyy-MM-dd"`. */
  date: string;
  bookingsCount: number;
  completedVisitsCount: number | null;
  onlineCount: number | null;
  walkInCount: number | null;
}

/** `DELETE /schedules/slots/{slotId}` (§4.6) — the slot is soft-deleted. */
export interface DeleteScheduleSlotResponse {
  id: string;
  deleted: boolean;
}

/* ------------------------------------------------------------------ */
/* Request types (spec §4, §6, §8)                                     */
/* ------------------------------------------------------------------ */

/** `POST /hospitals` (§4.2). */
export interface CreateHospitalRequest {
  /** Required — blank/whitespace → `400 VALIDATION_ERROR`. Trimmed server-side. */
  name: string;
  /** Non-nullable; omitted silently creates a `Hospital`. */
  centerType?: HospitalCenterType;
  address?: string | null;
  phone?: string | null;
  /** Default `false`. */
  allowReceptionRescheduleOrSwap?: boolean;
  tenantId?: string | null;
}

/**
 * `PUT /hospitals/{id}/settings` (§4.3) — the ONLY mutable field on a
 * hospital via the API. `allowReceptionRescheduleOrSwap` is
 * structurally required (non-nullable bool — omitting it sends `false`),
 * so always send the intended value explicitly.
 */
export interface UpdateHospitalSettingsRequest {
  allowReceptionRescheduleOrSwap: boolean;
  /** Stored in the audit log only; not returned in the response. */
  reason?: string | null;
}

/** `POST /hospitals/{id}/departments` (§4.4). */
export interface CreateDepartmentRequest {
  /** Required — blank → `400 VALIDATION_ERROR`. */
  name: string;
  /** Required — blank → `400 VALIDATION_ERROR`. Free text. */
  specialty: string;
  roomNumber?: string | null;
}

/**
 * `POST /schedules/slots` (§4.5). `slotDurationMinutes` omitted → ONE
 * slot `(startAtUtc, endAtUtc)` — the mode Adel's design wants (one slot
 * per range, no splitting). If present, the range is split into
 * back-to-back slots of that length; a leftover tail shorter than the
 * duration is silently dropped.
 */
export interface CreateScheduleSlotRequest {
  hospitalCenterId: string;
  departmentId: string;
  /** Must not be the empty GUID. NOT verified to exist or to be a Doctor (A7). */
  doctorUserId: string;
  doctorName: string;
  specialty: string;
  startAtUtc: string;
  endAtUtc: string;
  /** Must be ≥ 0, else `400 INVALID_AMOUNT`. */
  consultationFee: number;
  slotDurationMinutes?: number | null;
}

/**
 * `POST /bookings/walk-in` (§6.1). If `scheduleSlotId` is present the
 * slot path is used and the ad-hoc fields are ignored; if absent, the
 * ad-hoc path requires `hospitalCenterId` / `departmentId` /
 * `doctorUserId` / `scheduledStartUtc` / `scheduledEndUtc`.
 */
export interface WalkInBookingRequest {
  /** Patient PROFILE id. Unknown id → `404 PATIENT_NOT_FOUND`. */
  patientId: string;
  paymentMethod: WalkInPaymentMethod;
  scheduleSlotId?: string | null;
  hospitalCenterId?: string | null;
  departmentId?: string | null;
  doctorUserId?: string | null;
  /** Ad-hoc: blank → `"Attending Doctor"`. Slot path: ignored. */
  doctorName?: string | null;
  /** Ad-hoc: blank → the department's `specialty`. Slot path: ignored. */
  specialty?: string | null;
  scheduledStartUtc?: string | null;
  scheduledEndUtc?: string | null;
  /**
   * Slot path: `fee ?? slot.consultationFee`. Ad-hoc: `fee ?? the doctor's
   * list price` (no list price → 0). A negative fee is refused with 400
   * `INVALID_AMOUNT`; the UI still checks `fee >= 0` before sending.
   */
  fee?: number | null;
  /** Default `"Normal"`. */
  priority?: BookingPriority;
  /** Default `"EGP"`. */
  currency?: string;
  /** Free-form string, no enum/allowed values defined (A10). */
  referralSourceType?: string | null;
  referralReferenceId?: string | null;
  referralNotes?: string | null;
  /**
   * Client-generated booking id (idempotency): if a booking with this id
   * already exists the server does not create a second one.
   */
  id?: string | null;
  /**
   * Waive the fee as the patient's free follow-up: the server stores payment
   * method `FreeFollowUp`, paid amount 0, or answers 409
   * `FOLLOW_UP_NOT_ELIGIBLE` when the patient is not eligible.
   */
  useFreeFollowUp?: boolean;
  /** A paper receipt number written while offline; the server keeps it next to the issued receipt. */
  provisionalReceiptReference?: string | null;
}

/**
 * `POST /bookings/{id}/cancel` (§6.6). The body itself is optional on
 * the wire, but the effective reason must be non-blank: `cancellationReason`
 * if non-blank else `reason`, else `400 VALIDATION_ERROR`. Always send a reason.
 */
export interface CancelBookingRequest {
  cancellationReason?: string | null;
  reason?: string | null;
}

/** `POST /bookings/{id}/reschedule` (§6.7). */
export interface RescheduleBookingRequest {
  newScheduleSlotId: string;
  /** Required — blank → `400 VALIDATION_ERROR`. */
  reason: string;
}

/** `POST /bookings/swap` (§6.8). */
export interface SwapBookingsRequest {
  firstBookingId: string;
  secondBookingId: string;
  /** Required — blank → `400 VALIDATION_ERROR`. */
  reason: string;
}

/** One prescription item — shared by `CompleteVisitRequest` and §8.2–8.4. */
export interface PrescriptionItemRequest {
  medicationName: string;
  dosage: string;
  frequency?: string | null;
  duration?: string | null;
  instructions?: string | null;
}

/**
 * `POST /bookings/{bookingId}/visit` (§8.1). Always creates one
 * `ClinicalVisit` AND one `VisitPrescription` (even with no items).
 * `vitalsJson` is a JSON-encoded STRING, not a nested object (A9).
 */
export interface CompleteVisitRequest {
  /** Required — blank → `400 VALIDATION_ERROR`. Trimmed. */
  diagnosis: string;
  chiefComplaint?: string | null;
  clinicalNotes?: string | null;
  vitalsJson?: string | null;
  /** Stored on the created prescription. */
  generalInstructions?: string | null;
  /** Stored on the created prescription. */
  followUpDateUtc?: string | null;
  prescriptionItems?: PrescriptionItemRequest[] | null;
}

/* ------------------------------------------------------------------ */
/* Query types (spec §4.7, §6.2, §8.6–§8.8)                            */
/* ------------------------------------------------------------------ */

/**
 * `GET /bookings` (§6.2). `specialty` is NOT a filter here.
 * `doctorUserId` also drives Doctor scoping: a Doctor with NO
 * `doctorUserId` param sees only own bookings.
 */
export interface BookingListQuery {
  pageNumber?: number;
  pageSize?: number;
  hospitalCenterId?: string;
  doctorUserId?: string;
  bookingType?: BookingType;
  status?: BookingStatus;
  /** Exact match on the booking's payment status. */
  paymentStatus?: BookingPaymentStatus;
  /** `scheduledStartUtc >= from`. */
  from?: string;
  /** `scheduledStartUtc <= to`. */
  to?: string;
}

/**
 * `GET /schedules/slots` (§4.7). `specialty` is an exact,
 * case-insensitive match — NOT a substring search (A13). `from` is
 * clamped server-side to `max(from, now)`; only `Available` future
 * slots are ever returned.
 */
export interface ScheduleSlotListQuery {
  pageNumber?: number;
  pageSize?: number;
  hospitalCenterId?: string;
  departmentId?: string;
  doctorUserId?: string;
  specialty?: string;
  from?: string;
  /** Filters `endAtUtc <= to`. */
  to?: string;
}

/** `GET /patients/{patientId}/visits` (§8.6) — paging only. */
export interface PatientVisitsQuery {
  pageNumber?: number;
  pageSize?: number;
}

/**
 * `GET /reports/visits` (§8.7). `specialty` is an exact,
 * case-insensitive match (A13). `doctorUserId` drives Doctor scoping
 * the same way as `BookingListQuery`.
 */
export interface VisitReportQuery {
  pageNumber?: number;
  pageSize?: number;
  from?: string;
  to?: string;
  hospitalCenterId?: string;
  doctorUserId?: string;
  specialty?: string;
  bookingType?: BookingType;
  status?: BookingStatus;
}

/**
 * `GET /analytics/research` — `from` and `to` are BOTH required (≤ 366 days,
 * 400 INVALID_DATE_RANGE otherwise). Other filters are refused by the
 * backend (use the `hospital.research` report instead).
 */
export interface ResearchAnalyticsQuery {
  from: string;
  to: string;
}
