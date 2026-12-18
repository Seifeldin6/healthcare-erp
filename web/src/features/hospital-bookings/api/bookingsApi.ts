import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type {
  BookingDetailResponse,
  BookingListQuery,
  BookingResponse,
  CancelBookingRequest,
  DeskRefundApprovalCodeResponse,
  DeskRefundRequest,
  RescheduleBookingRequest,
  SwapBookingsRequest,
  WalkInBookingRequest,
} from './types';

/**
 * Bookings — staff endpoints of the HospitalBookings module (backend
 * `BookingEndpoints.cs`, `ScheduleRulesEndpoints.cs`).
 *
 * - `POST /bookings/walk-in` → 201 `BookingResponse`, created directly
 *   as `Confirmed` + `Paid` (never `PendingPayment`). Policy
 *   `HospitalFrontDeskWrite` = TenantAdmin, Reception (no SuperAdmin, no
 *   Doctor); refused while the module is read-only. Validator:
 *   `paymentMethod` must be Cash/Card/POS (`OnlineGateway` /
 *   `FreeFollowUp` → 400 `VALIDATION_ERROR`); `fee` must be `>= 0`
 *   (400 `INVALID_AMOUNT`). Slot path: 404 `SLOT_NOT_FOUND`, 409
 *   `ONLINE_PAID_SLOT_PROTECTED` (checked BEFORE `SLOT_UNAVAILABLE`), 409
 *   `SLOT_UNAVAILABLE` (race — re-list and retry); the fee defaults to the
 *   slot's fee. Ad-hoc path: same two 409s on overlap; without a `fee` the
 *   doctor's `OutpatientExamination` list price is charged (no list price
 *   → recorded as Unpriced at 0); a typed fee different from the list
 *   price is an audited price override. `useFreeFollowUp: true` waives the
 *   fee (the server stores payment method `FreeFollowUp`, paid amount 0)
 *   when the patient is eligible, else 409 `FOLLOW_UP_NOT_ELIGIBLE`. A
 *   payment taken at the desk joins the cashier's open drawer shift at the
 *   branch when there is one (no open shift is required).
 * - `GET /bookings` → paged, ordered `scheduledStartUtc` asc, then
 *   `priority` desc (Emergency first), then `bookedAtUtc` asc. Patient →
 *   own only; Doctor → always own only (a `doctorUserId` param cannot
 *   widen it); other staff scoped by the access guard.
 * - `GET /bookings/{id}` → `BookingDetailResponse` (booking + history,
 *   oldest first). 404 `BOOKING_NOT_FOUND`; 403 only for a Patient
 *   reading someone else's booking.
 * - `POST /bookings/{id}/check-in` → 200 `BookingResponse`. Policy
 *   `HospitalFrontDeskWrite`. No body. 409 `INVALID_STATUS_TRANSITION`
 *   only from `Completed`/`Cancelled`/`NoShow`.
 * - `POST /bookings/{id}/no-show` → 200 `BookingResponse`. Same policy
 *   and 409 rule (+ 409 `NO_SHOW_TOO_EARLY`); releases the slot.
 * - `POST /bookings/{id}/cancel` → 200 `BookingResponse`. Policy
 *   `HospitalBookingCancel` = Patient, TenantAdmin, Reception (no
 *   SuperAdmin, never Doctor/Nurse). Always send a reason (blank → 400
 *   `VALIDATION_ERROR`). Status guards: `Cancelled` → 409
 *   `ALREADY_CANCELLED`; `Completed` → 409 `CANNOT_CANCEL_COMPLETED`;
 *   `NoShow` → 409 `INVALID_STATUS_TRANSITION`. Staff cancels are always
 *   refund-eligible: online-gateway + paid → `RefundPending` (tenant
 *   payments page); desk-paid + paid → `RefundedAtDesk`, EXCEPT a
 *   Reception cancel when the tenant's refund approval mode is not
 *   "Reception allowed" → `RefundPending`, handed out later through
 *   `POST /bookings/{id}/desk-refund`.
 * - `POST /bookings/{id}/desk-refund` → 200 `BookingResponse`. Policy
 *   `HospitalFrontDeskWrite`, allowed while read-only. No body. Only a
 *   `Cancelled`, non-`OnlineGateway`, `RefundPending` booking → becomes
 *   `RefundedAtDesk` (else 409 `INVALID_STATUS_TRANSITION`). TenantAdmin
 *   always; Reception only when the tenant's mode is "Reception allowed"
 *   (else 403 `REFUND_APPROVAL_NOT_PERMITTED`). The cash leaves the
 *   caller's open drawer shift at the branch when there is one.
 * - `POST /bookings/{id}/reschedule` → 200 `BookingResponse`. Policy
 *   `HospitalFrontDeskWrite`. Status must be `Confirmed`/`CheckedIn`, else
 *   409 `INVALID_STATUS_TRANSITION`. Reception + hospital flag false →
 *   403 `RECEPTION_PERMISSION_DENIED`. New slot must be same hospital,
 *   `Available`, future — else 409 `SLOT_UNAVAILABLE`; another doctor's
 *   slot → 409 `DOCTOR_MISMATCH`.
 * - `POST /bookings/swap` → 200 `[BookingResponse, BookingResponse]`
 *   in request order. Same policy and reception permission rule. Both
 *   bookings must be `Confirmed`/`CheckedIn` and in the same hospital
 *   (409 `INVALID_STATUS_TRANSITION`) and of the same doctor (409
 *   `DOCTOR_MISMATCH`).
 * - `GET /patients/{patientId}/follow-up-eligibility?doctorUserId=&at=`
 *   → `FollowUpEligibility`. Policy `HospitalFrontDeskWrite`. 404
 *   `DOCTOR_NOT_FOUND` for a doctor outside the caller's tenant.
 *
 * Error codes are surfaced via `ApiError` (status + `code`) and never
 * swallowed — callers branch on `code`, not on `message`.
 */

/**
 * Backend `FollowUpEligibility`: the latest completed visit of the patient
 * with this doctor whose free follow-up window still covers `at` and whose
 * free follow-up was not used yet. `windowDays` 0 = the doctor has no
 * free follow-up window.
 */
export interface FollowUpEligibility {
  eligible: boolean;
  windowDays: number;
  originalBookingId: string | null;
  windowEndsAtUtc: string | null;
}

/** @deprecated `WalkInBookingRequest` now carries every backend field; kept as an alias. */
export type WalkInCreateRequest = WalkInBookingRequest;

export const deskOpsKeys = {
  followUpEligibility: (patientId: string, doctorUserId: string, at: string | null) =>
    ['hospital-bookings', 'follow-up-eligibility', patientId, doctorUserId, at] as const,
};

const base = '/hospital-bookings';

export const bookingsApi = {
  /**
   * POST /bookings/walk-in — slot path (`scheduleSlotId` present) or
   * ad-hoc path (free time window, no slot row is created). 409
   * `ONLINE_PAID_SLOT_PROTECTED` is NOT retryable for that slot/time;
   * 409 `SLOT_UNAVAILABLE` is a race — re-list slots and retry.
   */
  createWalkIn(request: WalkInBookingRequest): Promise<BookingResponse> {
    return apiFetch<BookingResponse>(`${base}/bookings/walk-in`, {
      method: 'POST',
      body: request,
    });
  },

  /**
   * GET /bookings — one page, server order (`scheduledStartUtc` asc,
   * `priority` desc, `bookedAtUtc` asc — spec A15: preserve it, do not
   * re-sort client-side by `queueNumber` alone).
   */
  listBookings(query: BookingListQuery = {}): Promise<PagedResult<BookingResponse>> {
    const { pageNumber = 1, pageSize = 50, ...filters } = query;
    return apiFetch<PagedResult<BookingResponse>>(`${base}/bookings`, {
      query: { ...filters, pageNumber, pageSize },
    });
  },

  /** GET /bookings/{id} — booking + status timeline (`history`). */
  getBooking(bookingId: string): Promise<BookingDetailResponse> {
    return apiFetch<BookingDetailResponse>(`${base}/bookings/${bookingId}`);
  },

  /**
   * POST /bookings/{id}/check-in — no body. 409
   * `INVALID_STATUS_TRANSITION` only from terminal statuses; a repeat
   * check-in succeeds and keeps the original `arrivedAtUtc`.
   */
  checkIn(bookingId: string): Promise<BookingResponse> {
    return apiFetch<BookingResponse>(`${base}/bookings/${bookingId}/check-in`, {
      method: 'POST',
    });
  },

  /** POST /bookings/{id}/no-show — no body; releases the slot. */
  noShow(bookingId: string): Promise<BookingResponse> {
    return apiFetch<BookingResponse>(`${base}/bookings/${bookingId}/no-show`, {
      method: 'POST',
    });
  },

  /**
   * POST /bookings/{id}/cancel — always send a reason. 409s:
   * `ALREADY_CANCELLED`, `CANNOT_CANCEL_COMPLETED`,
   * `INVALID_STATUS_TRANSITION` (from `NoShow`). An online `RefundPending`
   * goes through the tenant payments approve-refund flow; a desk-paid
   * `RefundPending` through `approveDeskRefund`.
   */
  cancelBooking(bookingId: string, request: CancelBookingRequest): Promise<BookingResponse> {
    return apiFetch<BookingResponse>(`${base}/bookings/${bookingId}/cancel`, {
      method: 'POST',
      body: request,
    });
  },

  /**
   * POST /bookings/{id}/desk-refund — body `DeskRefundRequest
   * { approvalCode? }`. Hands out the cash refund of a cancelled desk-paid
   * booking whose refund waits for approval (`RefundPending` →
   * `RefundedAtDesk`). The 6-digit code is needed only from Reception when
   * the tenant mode is ReceptionWithApprovalCode (the body is omitted
   * otherwise). 400 `APPROVAL_CODE_REQUIRED`, 403 `APPROVAL_CODE_LOCKED` /
   * `INVALID_APPROVAL_CODE` / `REFUND_APPROVAL_NOT_PERMITTED`, 409
   * `INVALID_STATUS_TRANSITION` / `CONCURRENCY_CONFLICT`.
   */
  approveDeskRefund(bookingId: string, approvalCode?: string): Promise<BookingResponse> {
    const code = approvalCode?.trim();
    return apiFetch<BookingResponse>(`${base}/bookings/${bookingId}/desk-refund`, {
      method: 'POST',
      ...(code ? { body: { approvalCode: code } satisfies DeskRefundRequest } : {}),
    });
  },

  /**
   * POST /bookings/{id}/desk-refund/approval-codes — 201
   * `DeskRefundApprovalCodeResponse`. Policy `RefundCodeIssuer`: TenantAdmin,
   * or a Doctor/Nurse the admin authorized (else 403 FORBIDDEN). 404
   * `BOOKING_NOT_FOUND`, 409 `INVALID_STATUS_TRANSITION` /
   * `APPROVAL_CODE_NOT_ENABLED`. The plain code is returned only here, so the
   * call carries no Idempotency-Key (the backend does not replay it).
   */
  issueDeskRefundApprovalCode(bookingId: string): Promise<DeskRefundApprovalCodeResponse> {
    return apiFetch<DeskRefundApprovalCodeResponse>(`${base}/bookings/${bookingId}/desk-refund/approval-codes`, {
      method: 'POST',
      idempotencyKey: false,
    });
  },

  /**
   * GET /patients/{patientId}/follow-up-eligibility — whether the patient
   * has a free follow-up with this doctor at `at` (default: now).
   */
  followUpEligibility(patientId: string, doctorUserId: string, at?: string | null): Promise<FollowUpEligibility> {
    return apiFetch<FollowUpEligibility>(`${base}/patients/${patientId}/follow-up-eligibility`, {
      query: { doctorUserId, at: at ?? undefined },
    });
  },

  /**
   * POST /bookings/{id}/reschedule — target must be an existing slot.
   * 403 `RECEPTION_PERMISSION_DENIED` when the caller is Reception and
   * the hospital's `allowReceptionRescheduleOrSwap` is `false`.
   */
  rescheduleBooking(
    bookingId: string,
    request: RescheduleBookingRequest,
  ): Promise<BookingResponse> {
    return apiFetch<BookingResponse>(`${base}/bookings/${bookingId}/reschedule`, {
      method: 'POST',
      body: request,
    });
  },

  /**
   * POST /bookings/swap — returns `[first, second]` in request order.
   * Same reception-permission rule as reschedule.
   */
  swapBookings(request: SwapBookingsRequest): Promise<BookingResponse[]> {
    return apiFetch<BookingResponse[]>(`${base}/bookings/swap`, {
      method: 'POST',
      body: request,
    });
  },
};
