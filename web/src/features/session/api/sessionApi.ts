import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { HospitalCenterResponse } from '@/features/hospital-bookings/api/types';

/**
 * Session-level APIs: branches (a tenant's hospital centers are its
 * branches — `BranchDirectory.cs`), legal acceptance and the caller's own
 * sign-in sessions. Backend: `AuthEndpoints.cs`, `LegalEndpoints.cs`,
 * `SessionEndpoints.cs`.
 */

export interface PendingLegalDocument {
  documentId: string;
  documentType: string;
  audience: string;
  documentVersionId: string;
  versionNumber: number;
  titleAr: string;
  titleEn: string;
  effectiveAtUtc: string;
  /** `Acceptance` or `Consent`. */
  kind: string;
  consentType: string | null;
  /** `NewActivity` or `ConsultationRequest`. */
  requiredFor: string;
}

export interface LegalPendingResponse {
  documentVersionIds: string[];
  documents: PendingLegalDocument[];
}

export interface LegalVersionResponse {
  versionId: string;
  documentId: string;
  versionNumber: number;
  status: string;
  titleAr: string;
  titleEn: string;
  bodyAr: string;
  bodyEn: string;
  isPlaceholder: boolean;
  effectiveAtUtc: string | null;
}

export interface SessionResponse {
  id: string;
  branchId: string | null;
  branchName: string | null;
  deviceId: string | null;
  deviceName: string | null;
  branchSource: string;
  signedInAtUtc: string;
  lastSeenAtUtc: string | null;
  signedOutAtUtc: string | null;
  endReason: string | null;
  isOpen: boolean;
  isCurrent: boolean;
}

export const sessionKeys = {
  branches: (tenantId: string | null) => ['session', 'branches', tenantId] as const,
  legalPending: ['session', 'legal', 'pending'] as const,
  mySessions: (includeEnded: boolean) => ['session', 'me', 'sessions', includeEnded] as const,
};

export const sessionApi = {
  /**
   * The caller's branches: GET /hospital-bookings/hospitals also lists other
   * tenants' bookable centers (it doubles as the public directory), so the
   * list is filtered to the caller's own tenant here.
   */
  async listBranches(tenantId: string): Promise<HospitalCenterResponse[]> {
    const page = await apiFetch<PagedResult<HospitalCenterResponse>>('/hospital-bookings/hospitals', {
      query: { pageNumber: 1, pageSize: 100 },
    });
    return (page.items ?? []).filter((h) => h.tenantId === tenantId && h.isActive);
  },

  getLegalPending: () => apiFetch<LegalPendingResponse>('/legal/me/pending'),

  getLegalVersion: (documentId: string, versionNumber: number) =>
    apiFetch<LegalVersionResponse>(`/legal/documents/${documentId}/versions/${versionNumber}`),

  acceptLegal: (documentVersionIds: string[], locale: 'ar' | 'en') =>
    apiFetch<{ pending: LegalPendingResponse }>('/legal/acceptances', {
      method: 'POST',
      body: { documentVersionIds, channel: 'WebPortal', locale },
    }),

  listMySessions: (includeEnded: boolean) =>
    apiFetch<PagedResult<SessionResponse> | SessionResponse[]>('/core/me/sessions', {
      query: { includeEnded, pageNumber: 1, pageSize: 50 },
    }),

  signOutMySession: (sessionId: string) =>
    apiFetch<unknown>(`/core/me/sessions/${sessionId}/sign-out`, { method: 'POST' }),
};
