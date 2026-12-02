import { apiFetch } from '@/shared/api/client';

export type PharmacistSpecialization = 'ClinicalPharmacy' | 'HerbalAndComplementaryMedicine';
export type VerificationStatus = 'PendingReview' | 'Approved' | 'Rejected' | 'Suspended';

/**
 * PharmacistResponse (PharmacistDto) — API_CONTRACT.md §6.2, exact fields.
 * NOTE: there is NO rejection-reason field on this DTO. When a profile is
 * Rejected the UI cannot show why — it can only point at an admin. Do not
 * invent a field for it.
 */
export interface PharmacistResponse {
  id: string;
  userId: string;
  tenantId: string | null;
  syndicateLicenseNumber: string;
  issuingAuthority: string | null;
  licenseDocumentUrl: string | null;
  verificationStatus: VerificationStatus;
  specialization: PharmacistSpecialization;
  bio: string | null;
  consultationFee: number;
  isAvailableForRequests: boolean;
  verifiedAtUtc: string | null;
}

/**
 * UpsertPharmacistProfileRequest (API_CONTRACT.md §3.6). Either
 * `licenseNumber` or `syndicateLicenseNumber` suffices on create
 * (`licenseNumber` wins); `licenseDocumentUrl` must be http(s) or empty
 * (max 2048 chars); `issuingAuthority` max 256 chars; `specialization`
 * defaults to ClinicalPharmacy; `consultationFee` defaults to 0.
 */
export interface UpsertPharmacistProfileRequest {
  licenseNumber?: string | null;
  syndicateLicenseNumber?: string | null;
  issuingAuthority?: string | null;
  licenseDocumentUrl?: string | null;
  specialization?: PharmacistSpecialization;
  bio?: string | null;
  consultationFee?: number;
}

export interface PharmacistAvailabilityResponse {
  pharmacistProfileId: string;
  isAvailableForRequests: boolean;
  verificationStatus: VerificationStatus;
}

/** Single query key for the current pharmacist's profile — the availability page and the profile form share it. */
export const pharmacistProfileKey = ['pharmacist', 'profile'] as const;

/**
 * Consultation query keys, defined here so Step 8's dashboard reuses the
 * same key the availability toggle invalidates (contract §3.7:
 * GET /api/telepharmacy/pharmacists/me/dashboard). Step 5 adds the list /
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

const base = '/telepharmacy/pharmacists';

export const pharmacistApi = {
  /** GET /telepharmacy/pharmacists/me — 404 "Pharmacist profile not found." when there is no profile yet. */
  getMyProfile(): Promise<PharmacistResponse> {
    return apiFetch<PharmacistResponse>(`${base}/me`);
  },

  /**
   * POST /telepharmacy/pharmacists/me/profile — create. Both POST and PUT
   * return 200 (even on create) and share the handler (contract §3.6,
   * BACKEND_FIXES.md #12b). 400 when the license number is missing, the
   * URL is not http(s), or a text exceeds its limit; 409 when the license
   * number is already registered.
   */
  createProfile(request: UpsertPharmacistProfileRequest): Promise<PharmacistResponse> {
    return apiFetch<PharmacistResponse>(`${base}/me/profile`, { method: 'POST', body: request });
  },

  /**
   * PUT /telepharmacy/pharmacists/me/profile — update. The backend does NOT
   * change the license number on update (UpdateDetails takes bio / fee /
   * specialization / url / authority only), so callers omit `licenseNumber`
   * here; an empty `licenseDocumentUrl` or null `issuingAuthority` keeps the
   * old value (contract §3.6).
   */
  updateProfile(request: UpsertPharmacistProfileRequest): Promise<PharmacistResponse> {
    return apiFetch<PharmacistResponse>(`${base}/me/profile`, { method: 'PUT', body: request });
  },

  /**
   * PUT /telepharmacy/pharmacists/me/availability — ALWAYS send the explicit
   * value. An empty body (or a missing `isAvailable`) TOGGLES the current
   * state (contract §3.6, BACKEND_FIXES.md #9) — a retried request could
   * flip it twice, and there is no idempotency. Setting `true` requires
   * VerificationStatus == Approved, otherwise 400.
   */
  updateMyAvailability(isAvailable: boolean): Promise<PharmacistAvailabilityResponse> {
    return apiFetch<PharmacistAvailabilityResponse>(`${base}/me/availability`, {
      method: 'PUT',
      body: { isAvailable },
    });
  },
};
