import { apiFetch } from '@/shared/api/client';

/**
 * Consultation DTOs — exact fields from the live swagger.json
 * (`ConsultationResponse`, `ConsultationDetailResponse`, `PaymentCheckout*`,
 * `PatientClinicalSummaryDetailResponse`) and API_CONTRACT.md §6.3/§3.2/§3.3.
 *
 * Two honest-data rules (the old project broke both):
 * - The new backend (679a664) DOES send `patientName` /
 *   `consultantName` on the consultation DTO — show those when present.
 *   When they are absent (older server, or a null value) the UI shows
 *   the patient id shortened (see `shortId` in shared/utils/format),
 *   labelled as an id — never a fabricated name like
 *   `Patient ${patientId.slice(0, 8)}`.
 * - The paged envelope is `{ items, totalCount, pageNumber, pageSize,
 *   totalPages }` ONLY — there is no `hasPreviousPage` / `hasNextPage`
 *   (swagger + contract §4.4, BACKEND_FIXES.md Step 4 notes). "Has a next
 *   page" is `pageNumber < totalPages`.
 *
 * Staff-only console: there is deliberately NO checkout function here.
 * Payment is a patient action — the patient pays from the Flutter
 * mobile app (or via curl in tests, see the README Step 5 E2E). The
 * backend still exposes POST /core/payments/checkout (contract §3.3);
 * this console never calls it. Never call `/mock-pay` either — it is
 * the same handler behind a public duplicate path (BACKEND_FIXES.md #1).
 */
export type ConsultationStatus =
  | 'Pending'
  | 'PendingApproval'
  | 'Rejected'
  | 'Expired'
  | 'AcceptedAwaitingPayment'
  | 'Confirmed'
  | 'ActiveChat'
  | 'InVideoCall'
  | 'Completed'
  | 'Cancelled'
  /**
   * The consultant accepted with a fee different from the one the patient
   * requested; the patient must approve the new fee (POST …/approve-fee)
   * before checkout. Backend enum `ConsultationStatus.AwaitingFeeApproval`.
   */
  | 'AwaitingFeeApproval';

export const CONSULTATION_STATUSES: readonly ConsultationStatus[] = [
  'Pending',
  'PendingApproval',
  'AwaitingFeeApproval',
  'AcceptedAwaitingPayment',
  'Confirmed',
  'ActiveChat',
  'InVideoCall',
  'Completed',
  'Cancelled',
  'Rejected',
  'Expired',
];

/**
 * Statuses whose consultation can have a chat room. The backend creates the
 * room when the chat is activated (after payment, or at once for a free
 * consultation), so Pending / AcceptedAwaitingPayment / Rejected / Expired
 * never have one — asking for their messages only produces a 404.
 */
export const CHAT_STATUSES: readonly ConsultationStatus[] = ['ActiveChat', 'InVideoCall', 'Completed'];

export const hasChatRoom = (status: string | null | undefined): boolean =>
  status != null && (CHAT_STATUSES as readonly string[]).includes(status);

export interface ConsultationResponse {
  id: string;
  patientId: string;
  /** Renamed by the repo backend (679a664): was `pharmacistProfileId`. */
  consultantProfileId: string;
  tenantId: string | null;
  agreedFeeAmount: number;
  chiefComplaintAndSymptoms: string | null;
  clinicalSummaryConsentGranted: boolean;
  /** Plain string in swagger (not the enum) — unknown values must render as-is, never crash. */
  status: string | null;
  rejectionReason: string | null;
  requestedAtUtc: string;
  expiresAtUtc: string;
  acceptedAtUtc: string | null;
  completedAtUtc: string | null;
  /**
   * Intake (BACKEND_FIXES.md #6, guide §3.6) — only present on
   * consultations created after the intake patch, and only on servers
   * that have it applied, so every field is optional: an older server
   * (or an older consultation) simply omits them, never a crash.
   * `intake` is null when the consultation predates mandatory intake.
   * (There are no red-flag fields: the backend has no red-flag
   * detection and no red-flag review endpoint.)
   */
  intake?: ConsultationIntakeResponse | null;
  disclaimerVersion?: string | null;
  /**
   * Unread messages in this consultation's chat room (new-backend field,
   * 679a664; always 0 on the old backend, omitted entirely by older
   * servers). The dashboard sums it for its unread-messages stat.
   */
  unreadMessageCount?: number | null;
  /**
   * New-backend fields (679a664) — all optional: an older server omits
   * them, and the detail page hides a row whose value is absent/null.
   * `patientName` / `consultantName` are REAL names from the backend —
   * never fabricated. `consultantSpecialization` is one of the 18
   * `ConsultationSpecialization` values (plain string here, unknown
   * values pass through).
   */
  patientName?: string | null;
  consultantName?: string | null;
  consultantSpecialization?: string | null;
  /** Concrete slot range the consultation was booked for (slot flow). */
  scheduledStartUtc?: string | null;
  scheduledEndUtc?: string | null;
  /** Set when the consultation was cancelled (status `Cancelled`). */
  cancellationReason?: string | null;
  cancelledAtUtc?: string | null;
  availabilitySlotId?: string | null;
  chatRoomId?: string | null;
  lastMessageAtUtc?: string | null;
}

/**
 * The patient's intake answers, as stored at creation (guide §3.6).
 * The arrays are required by the backend but may be empty — an explicit
 * empty list means "none", which is different from a missing answer.
 * `isPregnantOrBreastfeeding` is always answered explicitly (true/false).
 */
export interface ConsultationIntakeResponse {
  symptomDuration: string;
  /** "Mild" | "Moderate" | "Severe" — plain string, unknown values pass through. */
  symptomSeverity: string;
  allergies: string[];
  currentMedications: string[];
  chronicConditions: string[];
  isPregnantOrBreastfeeding: boolean;
  additionalNotes: string | null;
}

export interface ChatRoomDetailResponse {
  id: string;
  isReadOnly: boolean;
  openedAtUtc: string;
  closedAtUtc: string | null;
}

/**
 * One item of a unified prescription (repo backend 679a664,
 * `CreatePrescriptionItemRequest` / `PrescriptionItemDto`). `itemType`
 * is 'Herb' | 'Medication' (case-insensitive on the server); `herbId`
 * is only meaningful on Herb items and is verified against the catalog
 * when present. `duration` is a free-text STRING (e.g. "7 days") — the
 * old per-row `durationDays` int is gone.
 */
export type PrescriptionItemType = 'Herb' | 'Medication';

export interface PrescriptionItemDto {
  id?: string | null;
  itemType: PrescriptionItemType;
  herbId?: string | null;
  name: string;
  dosage: string;
  frequency?: string | null;
  duration?: string | null;
  instructions?: string | null;
}

/**
 * Unified prescription (repo backend 679a664, `PrescriptionResponse` /
 * `PrescriptionDetailResponse`). The old herbal-only shape is gone:
 * no `prescribedHerbsJson` string, no `drugHerbInteractionWarnings`
 * (now `interactionWarnings`), no per-row `durationDays`. Items are a
 * real array — the detail view reads `items[]` directly, never parses
 * a JSON string.
 */
export interface PrescriptionDetailResponse {
  id: string;
  prescriptionNumber: string | null;
  clinicalDiagnosisSummary: string | null;
  interactionWarnings: string | null;
  dietaryAndLifestyleInstructions: string | null;
  durationDays: number;
  pdfDocumentUrl: string | null;
  issuedAtUtc: string;
  items: PrescriptionItemDto[];
}

export interface VideoSessionDetailResponse {
  videoSessionId: string;
  id: string;
  provider: string | null;
  serverUrl: string | null;
  roomName: string | null;
  joinUrl: string | null;
  /** Display this, not `provider` (contract §8 #12a: provider is hard-coded "Jitsi"). */
  providerType: string | null;
  externalRoomName: string | null;
  sessionStatus: string | null;
  startedAtUtc: string | null;
  endedAtUtc: string | null;
  durationSeconds: number | null;
}

export interface ConsultationDetailResponse {
  consultation: ConsultationResponse;
  chatRoomId: string | null;
  isChatReadOnly: boolean;
  chatRoom: ChatRoomDetailResponse | null;
  prescription: PrescriptionDetailResponse | null;
  videoSession: VideoSessionDetailResponse | null;
  /** New-backend field (679a664) — top-level unread count for the room. */
  unreadMessageCount?: number | null;
}

export interface PagedResult<T> {
  items: T[] | null;
  totalCount: number;
  pageNumber: number;
  pageSize: number;
  totalPages: number;
}

export interface PatientProfileResponse {
  id: string;
  userId: string;
  fullName: string | null;
  email: string | null;
  nationalId: string | null;
  dateOfBirth: string;
  gender: string | null;
  bloodType: string | null;
  weightKg: number;
  heightCm: number;
  emergencyContactName: string | null;
  emergencyContactPhone: string | null;
  /**
   * The patient's own phone, from the linked user account (BACKEND_FIXES.md
   * #24, guide §3.2) — treating pharmacist + consent only; any other
   * pharmacist gets 403 on the whole summary. Null (or absent on an older
   * server) means "not returned" — the UI shows a dash, never a guess.
   */
  phoneNumber?: string | null;
}

export interface PatientClinicalSummaryResponse {
  id: string;
  patientId: string;
  /** Stringified JSON arrays — parse tolerantly (see utils/json). */
  allergiesJson: string | null;
  chronicConditionsJson: string | null;
  activeMedicationsJson: string | null;
  activeHerbalPrescriptionsJson: string | null;
  majorSurgeriesJson: string | null;
  lastUpdatedAtUtc: string;
  /** Concurrency token: the patient-only PUT /core/patients/me/clinical-summary takes it back as `expectedRowVersion`. Staff never write it. */
  rowVersion?: number | null;
}

export interface PatientClinicalSummaryDetailResponse {
  patient: PatientProfileResponse;
  clinicalSummary: PatientClinicalSummaryResponse;
}

/**
 * POST /api/consultations — CreateConsultationRequest (repo backend
 * 679a664). `consultantProfileId` was `pharmacistProfileId`; `availabilitySlotId`
 * is new and optional (booking a concrete slot holds it for 30 min; without
 * it the old flow applies). `chiefComplaintAndSymptoms` stays the required
 * field.
 *
 * Staff-only console: this type documents the patient-side create shape —
 * patients create consultations from the Flutter app, so NO function in
 * this console calls it. It exists so the create payload is typed
 * correctly wherever it is referenced (and so the slot id has a home when
 * the P1 slot-booking UI lands).
 */
export interface CreateConsultationRequest {
  consultantProfileId: string;
  chiefComplaintAndSymptoms: string;
  clinicalSummaryConsentGranted: boolean;
  patientId?: string;
  durationHours?: number;
  availabilitySlotId?: string;
}

export interface ConsultationListQuery {
  status?: ConsultationStatus;
  pageNumber?: number;
  pageSize?: number;
}

export interface ResolvedListQuery {
  status?: ConsultationStatus;
  pageNumber: number;
  pageSize: number;
}

/**
 * One normalization for both the request and the query key, so the key
 * always matches what was actually sent. pageSize is clamped 1–50
 * (contract §4.4 — the server clamps too, but the key must use the
 * clamped value or the cache key and the response disagree).
 */
export function resolveListQuery(query: ConsultationListQuery = {}): ResolvedListQuery {
  return {
    status: query.status,
    pageNumber: Math.max(1, Math.floor(query.pageNumber ?? 1)),
    pageSize: Math.min(50, Math.max(1, Math.floor(query.pageSize ?? 20))),
  };
}

/**
 * Pagination rule (contract §4.4): the envelope carries NO
 * `hasPreviousPage` / `hasNextPage` — a next page exists iff
 * `pageNumber < totalPages`, a previous one iff `pageNumber > 1`.
 */
export function hasNextPage(page: { pageNumber: number; totalPages: number }): boolean {
  return page.pageNumber < page.totalPages;
}

export function hasPreviousPage(page: { pageNumber: number; totalPages: number }): boolean {
  return page.pageNumber > 1;
}

const base = '/consultations';

export const consultationApi = {
  /**
   * GET /consultations — ONLY status + paging are sent.
   * The backend supports no search, no date filter, no sort (contract
   * §3.5); the old `assertSupportedListQuery` threw on those params, so
   * v2 never sends them and never renders those controls.
   * The list is role-filtered by the backend — no client-side role
   * filtering is done here.
   */
  listConsultations(query: ConsultationListQuery = {}): Promise<PagedResult<ConsultationResponse>> {
    const { status, pageNumber, pageSize } = resolveListQuery(query);
    return apiFetch<PagedResult<ConsultationResponse>>(base, {
      query: { pageNumber, pageSize, status },
    });
  },

  /** GET /consultations/{id} — detail + chat room + prescription + video session. */
  getConsultation(id: string): Promise<ConsultationDetailResponse> {
    return apiFetch<ConsultationDetailResponse>(`${base}/${id}`);
  },

  /**
   * POST /{id}/accept — `{ fee }`. The backend accepts ANY fee (zero /
   * negative included, BACKEND_FIXES.md #8), so the UI must enforce
   * fee >= 0 before calling (0 = a free consultation); this function
   * sends exactly what it is given.
   * 409 when the consultation is not Pending — including when it expired:
   * the backend flips it to Expired AND saves before returning 409
   * (fix #10), so callers must invalidate the list on 409 too.
   */
  acceptConsultation(id: string, fee?: number | null): Promise<ConsultationResponse> {
    return apiFetch<ConsultationResponse>(`${base}/${id}/accept`, {
      method: 'POST',
      body: { fee },
    });
  },

  /**
   * POST /{id}/reject — `{ rejectionReason }`. The backend returns 400
   * when the reason is empty, so the UI requires it before calling.
   */
  rejectConsultation(id: string, rejectionReason: string): Promise<ConsultationResponse> {
    return apiFetch<ConsultationResponse>(`${base}/${id}/reject`, {
      method: 'POST',
      body: { rejectionReason },
    });
  },

  /**
   * POST /{id}/cancel — `{ cancellationReason }` (repo backend 679a664,
   * `CancelConsultation`). The backend returns 400 when the reason is
   * empty, so the UI requires it before calling; 409
   * `ALREADY_CANCELLED` / `CANNOT_CANCEL_COMPLETED` /
   * `INVALID_STATUS_TRANSITION` (Rejected/Expired) when the status no
   * longer allows it. Cancelling frees the booked slot (it returns to
   * Available) and notifies the patient. Returns the updated
   * consultation (`status: 'Cancelled'`, `cancellationReason`,
   * `cancelledAtUtc`).
   */
  cancelConsultation(id: string, cancellationReason: string): Promise<ConsultationResponse> {
    return apiFetch<ConsultationResponse>(`${base}/${id}/cancel`, {
      method: 'POST',
      body: { cancellationReason },
    });
  },

  /**
   * GET /core/patients/{patientId}/clinical-summary — ClinicalStaff only,
   * and only when the consultation's consent was granted (403 otherwise,
   * contract §3.2). Audit logging is server-side.
   */
  getClinicalSummary(patientId: string): Promise<PatientClinicalSummaryDetailResponse> {
    return apiFetch<PatientClinicalSummaryDetailResponse>(`/core/patients/${patientId}/clinical-summary`);
  },
};
