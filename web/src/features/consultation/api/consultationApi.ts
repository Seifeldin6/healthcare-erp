import { apiFetch } from '@/shared/api/client';

/**
 * Consultation DTOs — exact fields from the live swagger.json
 * (`ConsultationResponse`, `ConsultationDetailResponse`, `PaymentCheckout*`,
 * `PatientClinicalSummaryDetailResponse`) and API_CONTRACT.md §6.3/§3.2/§3.3.
 *
 * Two honest-data rules (the old project broke both):
 * - There is NO patient name or pharmacist name in ANY consultation DTO.
 *   The UI must show the patient id shortened (see `shortId` in
 *   shared/utils/format), labelled as an id — never a fabricated name
 *   like `Patient ${patientId.slice(0, 8)}`.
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
  | 'Rejected'
  | 'Expired'
  | 'AcceptedAwaitingPayment'
  | 'ActiveChat'
  | 'InVideoCall'
  | 'Completed';

export const CONSULTATION_STATUSES: readonly ConsultationStatus[] = [
  'Pending',
  'AcceptedAwaitingPayment',
  'ActiveChat',
  'InVideoCall',
  'Completed',
  'Rejected',
  'Expired',
];

export interface ConsultationResponse {
  id: string;
  patientId: string;
  pharmacistProfileId: string;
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
   * Intake + red flags (BACKEND_FIXES.md #6, guide §3.6) — only present
   * on consultations created after the intake patch, and only on servers
   * that have it applied, so every field is optional: an older server
   * (or an older consultation) simply omits them, never a crash.
   * `intake` is null when the consultation predates mandatory intake.
   * `redFlags` is the list of rule codes (e.g. "chest-pain"); an empty
   * array means "checked, none found".
   */
  intake?: ConsultationIntakeResponse | null;
  hasRedFlags?: boolean;
  redFlags?: string[] | null;
  redFlagDetectedAtUtc?: string | null;
  redFlagReviewedAtUtc?: string | null;
  /** "Cleared" | "EmergencyReferral" — plain string, unknown values pass through. */
  redFlagReviewDecision?: string | null;
  regulatoryReportReference?: string | null;
  disclaimerVersion?: string | null;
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

/** POST /{id}/red-flag-review — `decision` only; `notes` is optional (guide §3.6). */
export type RedFlagReviewDecision = 'Cleared' | 'EmergencyReferral';

export interface ChatRoomDetailResponse {
  id: string;
  isReadOnly: boolean;
  openedAtUtc: string;
  closedAtUtc: string | null;
}

export interface PrescribedHerbItem {
  herbId: string | null;
  herbName: string | null;
  dosage: string | null;
  preparationInstructions: string | null;
  frequency: string | null;
  durationDays: number | null;
}

export interface HerbalPrescriptionDetailResponse {
  id: string;
  prescriptionNumber: string | null;
  clinicalDiagnosisSummary: string | null;
  /** Stringified JSON array of PrescribedHerbItem — parse tolerantly, never assume valid. */
  prescribedHerbsJson: string | null;
  drugHerbInteractionWarnings: string | null;
  dietaryAndLifestyleInstructions: string | null;
  durationDays: number;
  pdfDocumentUrl: string | null;
  issuedAtUtc: string;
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
  prescription: HerbalPrescriptionDetailResponse | null;
  videoSession: VideoSessionDetailResponse | null;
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
}

export interface PatientClinicalSummaryDetailResponse {
  patient: PatientProfileResponse;
  clinicalSummary: PatientClinicalSummaryResponse;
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

/**
 * A red flag is "unreviewed" while it has never been reviewed — the exact
 * server rule (`HasUnreviewedRedFlag => HasRedFlags && RedFlagReviewedAtUtc
 * is null`, guide §3.6). While unreviewed, accept and prescribe are
 * blocked server-side (409), so the detail page disables those buttons.
 */
export function hasUnreviewedRedFlag(c: ConsultationResponse): boolean {
  return Boolean(c.hasRedFlags) && !c.redFlagReviewedAtUtc;
}

export function hasPreviousPage(page: { pageNumber: number; totalPages: number }): boolean {
  return page.pageNumber > 1;
}

const base = '/telepharmacy/consultations';

export const consultationApi = {
  /**
   * GET /telepharmacy/consultations — ONLY status + paging are sent.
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

  /** GET /telepharmacy/consultations/{id} — detail + chat room + prescription + video session. */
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
   * POST /{id}/red-flag-review — `{ decision, notes }` (guide §3.6).
   * Assigned pharmacist only (`consultation.case.manage`); 409 when the
   * consultation is not Pending, when there is no unreviewed flag, or on
   * a second review; 403 for a different pharmacist. `notes` is optional
   * — sent as null when empty (the server defaults an empty referral
   * reason to "Red flag - emergency referral."). `Cleared` unblocks
   * accept/prescribe (the flag stays on the record); `EmergencyReferral`
   * rejects the consultation with the documented reason. Returns the
   * updated consultation.
   */
  reviewRedFlag(
    id: string,
    decision: RedFlagReviewDecision,
    notes?: string | null,
  ): Promise<ConsultationResponse> {
    return apiFetch<ConsultationResponse>(`${base}/${id}/red-flag-review`, {
      method: 'POST',
      body: { decision, notes: notes?.trim() ? notes.trim() : null },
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
