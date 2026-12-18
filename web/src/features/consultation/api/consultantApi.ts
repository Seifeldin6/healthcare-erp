import { apiFetch } from '@/shared/api/client';

/**
 * ConsultantSpecialization (repo backend 679a664, `ConsultationSpecialization`,
 * 18 values). The old `PharmacistSpecialization` had only ClinicalPharmacy +
 * HerbalAndComplementaryMedicine; the upsert default is now GeneralMedicine.
 * The list lives HERE (the API layer) as `CONSULTANT_SPECIALIZATIONS` — the
 * profile form / register page still render their own two-option UI lists
 * (Wave 2 wires them to this list).
 */
export type ConsultantSpecialization =
  | 'GeneralMedicine'
  | 'Nutrition'
  | 'Orthopedics'
  | 'Cardiology'
  | 'Pulmonology'
  | 'Dermatology'
  | 'Pediatrics'
  | 'InternalMedicine'
  | 'Neurology'
  | 'Psychiatry'
  | 'Gynecology'
  | 'Ophthalmology'
  | 'ENT'
  | 'Urology'
  | 'ClinicalPharmacy'
  | 'HerbalAndComplementaryMedicine'
  | 'HerbalMedicine'
  | 'GeneralPractice';

export const CONSULTANT_SPECIALIZATIONS: readonly ConsultantSpecialization[] = [
  'GeneralMedicine',
  'Nutrition',
  'Orthopedics',
  'Cardiology',
  'Pulmonology',
  'Dermatology',
  'Pediatrics',
  'InternalMedicine',
  'Neurology',
  'Psychiatry',
  'Gynecology',
  'Ophthalmology',
  'ENT',
  'Urology',
  'ClinicalPharmacy',
  'HerbalAndComplementaryMedicine',
  'HerbalMedicine',
  'GeneralPractice',
] as const;

/** Upsert default (repo backend 679a664) — was ClinicalPharmacy. */
export const DEFAULT_CONSULTANT_SPECIALIZATION: ConsultantSpecialization = 'GeneralMedicine';

export type VerificationStatus = 'PendingReview' | 'Approved' | 'Rejected' | 'Suspended';

/**
 * ConsultantResponse (ConsultantDto) — repo backend 679a664, exact fields.
 * Renamed from PharmacistResponse. New vs the old shape: `subscriptionStatus`
 * (plain string — the backend's subscription enum is not spelled out in the
 * report; 'Active' is the provisioned default, and the availability toggle
 * 403s SUBSCRIPTION_INACTIVE without one) and `subscriptionExpiresAtUtc`.
 * NOTE: there is NO rejection-reason field on this DTO. When a profile is
 * Rejected the UI cannot show why — it can only point at an admin. Do not
 * invent a field for it.
 */
export interface ConsultantResponse {
  id: string;
  userId: string;
  tenantId: string | null;
  syndicateLicenseNumber: string;
  issuingAuthority: string | null;
  licenseDocumentUrl: string | null;
  verificationStatus: VerificationStatus;
  specialization: ConsultantSpecialization;
  /** Plain string ('Active' when provisioned); the toggle needs an active subscription. */
  subscriptionStatus: string;
  subscriptionExpiresAtUtc?: string | null;
  bio: string | null;
  consultationFee: number;
  isAvailableForRequests: boolean;
  verifiedAtUtc: string | null;
  fullName?: string | null;
}

/**
 * UpsertConsultantProfileRequest (`ConsultantEndpoints.cs`):
 * `syndicateLicenseNumber` is required on create (400 VALIDATION_ERROR
 * when blank) and ignored on update; `licenseDocumentUrl` must be http(s)
 * or empty; `specialization` defaults to GeneralMedicine; fee defaults to 0.
 */
export interface UpsertConsultantProfileRequest {
  syndicateLicenseNumber?: string | null;
  licenseDocumentUrl?: string | null;
  specialization?: ConsultantSpecialization;
  bio?: string | null;
  consultationFee?: number;
}

export interface ConsultantAvailabilityResponse {
  consultantProfileId: string;
  isAvailableForRequests: boolean;
  verificationStatus: VerificationStatus;
}

/** Single query key for the current consultant's profile — the availability page and the profile form share it. */
export const consultantProfileKey = ['consultant', 'profile'] as const;

/**
 * Consultation query keys, defined here so Step 8's dashboard reuses the
 * same key the availability toggle invalidates. Step 5 adds the list /
 * detail / clinical-summary keys — invalidation uses the `list` PREFIX, so
 * every status/page variant of the list is invalidated at once.
 */
export const consultationKeys = {
  dashboard: ['consultation', 'dashboard'],
  list: ['consultation', 'list'],
  detail: (id: string) => ['consultation', 'detail', id],
  clinicalSummary: (patientId: string) => ['consultation', 'clinical-summary', patientId],
  /** Latest-page history query for one consultation's chat (Step 6). */
  messages: (id: string) => ['consultation', 'messages', id],
  /** Herbs catalog query for the prescription picker (Step 7). */
  herbs: ['consultation', 'herbs'],
} as const;

const base = '/consultations/consultants';

export const consultantApi = {
  /** GET /consultations/consultants/me — 404 "Consultant profile not found." when there is no profile yet. */
  getMyProfile(): Promise<ConsultantResponse> {
    return apiFetch<ConsultantResponse>(`${base}/me`);
  },

  /**
   * POST /consultations/consultants/me/profile — create. Both POST and PUT
   * return 200 (even on create) and share the handler (contract §3.6,
   * BACKEND_FIXES.md #12b). 400 when the license number is missing, the
   * URL is not http(s), or a text exceeds its limit; 409 when the license
   * number is already registered.
   */
  createProfile(request: UpsertConsultantProfileRequest): Promise<ConsultantResponse> {
    return apiFetch<ConsultantResponse>(`${base}/me/profile`, { method: 'POST', body: request });
  },

  /**
   * PUT /consultations/consultants/me/profile — update. The backend does NOT
   * change the license number on update (UpdateDetails takes bio / fee /
   * specialization / url / authority only), so callers omit `licenseNumber`
   * here; an empty `licenseDocumentUrl` or null `issuingAuthority` keeps the
   * old value (contract §3.6).
   */
  updateProfile(request: UpsertConsultantProfileRequest): Promise<ConsultantResponse> {
    return apiFetch<ConsultantResponse>(`${base}/me/profile`, { method: 'PUT', body: request });
  },

  /**
   * PUT /consultations/consultants/me/availability — ALWAYS send the explicit
   * value. An empty body (or a missing `isAvailable`) TOGGLES the current
   * state (contract §3.6, BACKEND_FIXES.md #9) — a retried request could
   * flip it twice, and there is no idempotency. Setting `true` requires
   * VerificationStatus == Approved AND an active subscription, otherwise
   * 400 CONSULTANT_NOT_APPROVED / 403 SUBSCRIPTION_INACTIVE.
   */
  updateMyAvailability(isAvailable: boolean): Promise<ConsultantAvailabilityResponse> {
    return apiFetch<ConsultantAvailabilityResponse>(`${base}/me/availability`, {
      method: 'PUT',
      body: { isAvailable },
    });
  },
};
