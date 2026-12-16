import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

/*
 * Tenant patient registry — `/api/tenant/patients/*` and
 * `/api/tenant/patient-merges/*` (backend `PatientRegistryEndpoints.cs`).
 * Search/card: TenantStaff. Register, merge, dependents, consents:
 * TenantAdmin + Reception (PatientConsentDesk). Undo merge: TenantAdmin.
 */

export type Gender = 'Male' | 'Female';
export type GuardianRelationship = 'Parent' | 'LegalGuardian';
export type ConsentType = 'HealthDataProcessing' | 'HistorySharing' | 'Telemedicine';

export interface PatientRegistryCard {
  patientId: string;
  fullName: string;
  fileNumber: number | null;
  phone: string | null;
  maskedNationalId: string | null;
  dateOfBirth: string;
  gender: Gender;
  knownToTenant: boolean;
  hasAppAccount: boolean;
  registeredByThisTenant: boolean;
  mergedIntoPatientId: string | null;
  nationality: string | null;
  maskedPassportNumber: string | null;
  guardianPatientIds: string[] | null;
}

export interface DeskConsentInput {
  documentVersionId: string;
  paperReference?: string | null;
  signedFormFileId?: string | null;
}

export interface RegisterDeskPatientRequest {
  fullName: string;
  phoneNumber: string;
  nationalId?: string | null;
  dateOfBirth: string;
  gender: Gender;
  healthDataConsent: DeskConsentInput;
  historySharingConsent?: DeskConsentInput | null;
  email?: string | null;
  emergencyContactName?: string | null;
  emergencyContactPhone?: string | null;
  preferredLocale?: 'ar' | 'en' | null;
  confirmNotDuplicate?: boolean;
  passportNumber?: string | null;
  nationality?: string | null;
}

export interface RegisteredPatientResponse { patient: PatientRegistryCard; created: boolean; linkedExisting: boolean }

export interface DuplicatePatientGroup { matchReason: string; patients: PatientRegistryCard[] }

export interface PatientMergeResponse {
  id: string; sourcePatientId: string; targetPatientId: string; reason: string; mergedByUserId: string; mergedAtUtc: string;
  undoneByUserId: string | null; undoneAtUtc: string | null; undoReason: string | null; isActive: boolean;
}

export interface DependentLinkResponse {
  id: string; guardianPatientId: string; dependentPatientId: string; relationship: GuardianRelationship;
  verifiedByDesk: boolean; verifiedAtUtc: string; endedAtUtc: string | null; endReason: string | null;
  dependent: PatientRegistryCard | null;
}

export interface NewDependentInput {
  fullName: string; dateOfBirth: string; gender: Gender; healthDataConsent: DeskConsentInput;
  historySharingConsent?: DeskConsentInput | null; nationalId?: string | null; passportNumber?: string | null;
  nationality?: string | null; confirmNotDuplicate?: boolean;
}

export interface ConsentState { active: boolean; grantedAtUtc: string | null; method: string | null }
export interface ConsentStatusResponse {
  patientId: string; healthDataProcessing: ConsentState; historySharing: ConsentState; telemedicine: ConsentState;
}

/** Published legal document (`GET /api/legal/documents?audience=Patient`). */
export interface LegalDocumentSummary {
  documentId: string;
  documentType: string;
  audience: string;
  current: { versionId: string; versionNumber: number; titleAr: string; titleEn: string; bodyAr: string; bodyEn: string } | null;
}

export const patientKeys = {
  all: ['patients'] as const,
  search: (q: string, nationality: string, page: number) => ['patients', 'search', q, nationality, page] as const,
  card: (id: string) => ['patients', 'card', id] as const,
  duplicates: (page: number) => ['patients', 'duplicates', page] as const,
  merges: (page: number) => ['patients', 'merges', page] as const,
  dependents: (id: string) => ['patients', 'dependents', id] as const,
  consent: (id: string) => ['patients', 'consent', id] as const,
  consentDocs: ['patients', 'consent-docs'] as const,
};

const T = '/tenant/patients';

export const patientRegistryApi = {
  search: (q: string, opts: { nationality?: string; pageNumber?: number; pageSize?: number } = {}) =>
    apiFetch<PagedResult<PatientRegistryCard>>(`${T}/search`, {
      query: { q, nationality: opts.nationality || undefined, pageNumber: opts.pageNumber ?? 1, pageSize: opts.pageSize ?? 20 },
    }),
  getCard: (patientId: string) => apiFetch<PatientRegistryCard>(`${T}/${patientId}`),
  register: (body: RegisterDeskPatientRequest) => apiFetch<RegisteredPatientResponse>(T, { method: 'POST', body }),
  duplicates: (pageNumber: number) =>
    apiFetch<PagedResult<DuplicatePatientGroup>>(`${T}/duplicates`, { query: { pageNumber, pageSize: 20 } }),
  merge: (targetPatientId: string, body: { sourcePatientId: string; reason: string }) =>
    apiFetch<PatientMergeResponse>(`${T}/${targetPatientId}/merge`, { method: 'POST', body }),
  listMerges: (pageNumber: number) =>
    apiFetch<PagedResult<PatientMergeResponse>>('/tenant/patient-merges', { query: { pageNumber, pageSize: 20 } }),
  undoMerge: (mergeId: string, reason: string) =>
    apiFetch<PatientMergeResponse>(`/tenant/patient-merges/${mergeId}/undo`, { method: 'POST', body: { reason } }),
  dependents: (guardianId: string) => apiFetch<DependentLinkResponse[]>(`${T}/${guardianId}/dependents`),
  linkDependent: (
    guardianId: string,
    body: { relationship: GuardianRelationship; dependentPatientId?: string | null; newDependent?: NewDependentInput | null },
  ) => apiFetch<DependentLinkResponse>(`${T}/${guardianId}/dependents`, { method: 'POST', body }),
  endDependent: (guardianId: string, dependentId: string, reason: string) =>
    apiFetch<DependentLinkResponse>(`${T}/${guardianId}/dependents/${dependentId}/end`, { method: 'POST', body: { reason } }),
  consentStatus: (patientId: string) => apiFetch<ConsentStatusResponse>(`${T}/${patientId}/consent-status`),
  recordConsent: (
    patientId: string,
    body: { consentType: Exclude<ConsentType, 'Telemedicine'>; documentVersionId: string; paperReference: string | null },
  ) => apiFetch<unknown>(`${T}/${patientId}/consents`, { method: 'POST', body }),
  /** Patient-audience legal documents; the consent texts carry the version id a desk consent must cite. */
  patientLegalDocuments: () => apiFetch<LegalDocumentSummary[]>('/legal/documents', { query: { audience: 'Patient' } }),
};

/** Version id currently in force for a consent text, or null when none is published. */
export function consentVersionId(docs: readonly LegalDocumentSummary[] | undefined, documentType: string): string | null {
  return docs?.find((d) => d.documentType === documentType)?.current?.versionId ?? null;
}
