import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from './consultationApi';
import type { MediaFileInfo } from '@/shared/api/media';
import type { AttachmentResponse } from './chatApi';

/**
 * Consultation files — `GET /api/consultations/{id}/attachments`
 * (`ConsultationChatEndpoints.cs` → `ListAttachments`). Every file shared
 * in the consultation's chat, newest first; files still awaiting their
 * upload and expired files are left out server-side. Each item carries
 * `links` only while its status is `Ready`, and those signed links expire
 * within minutes, so a download re-signs through
 * `chatApi.downloadAttachment(item.attachmentUrl)` instead of reusing them.
 *
 * Participants only: the route policy is Patient / Consultant /
 * Pharmacist / Doctor (every admin role, SuperAdmin included, gets 403),
 * and the handler additionally 403s a caller who is not one of this
 * consultation's two participants. 404 CONSULTATION_NOT_FOUND, 503
 * STORAGE_UNAVAILABLE. A read — allowed while the module is read-only.
 *
 * The upload / confirm / single-file calls live in `chatApi.ts` (the chat
 * owns sending files); this module only adds the list.
 */
export interface AttachmentListQuery {
  pageNumber?: number;
  pageSize?: number;
}

export interface ResolvedAttachmentQuery {
  pageNumber: number;
  pageSize: number;
}

/** Server paging (`PagedRequest`): pageNumber >= 1, pageSize 1–100, default 20 like the server. */
export function resolveAttachmentQuery(query: AttachmentListQuery = {}): ResolvedAttachmentQuery {
  return {
    pageNumber: Math.max(1, Math.floor(query.pageNumber ?? 1)),
    pageSize: Math.min(100, Math.max(1, Math.floor(query.pageSize ?? 20))),
  };
}

/** Error codes the list and the download can answer → consultExtra i18n keys. */
export const ATTACHMENT_ERRORS: Record<string, string> = {
  ATTACHMENT_NOT_READY: 'consultExtra.files.errors.notReady',
  FILE_NOT_FOUND: 'consultExtra.files.errors.notFound',
  CONSULTATION_NOT_FOUND: 'consultExtra.files.errors.consultationNotFound',
  STORAGE_UNAVAILABLE: 'consultExtra.files.errors.storageUnavailable',
};

/**
 * `SaveAttachmentToDocumentsRequest` — `documentId` names the caller's own
 * copy, `dependentDocumentId` the child's copy (used only in a dependent's
 * consultation). Both are client-chosen ids so a retry stays idempotent.
 */
export interface SaveAttachmentToDocumentsRequest {
  title?: string | null;
  documentId?: string | null;
  dependentDocumentId?: string | null;
}

/** A saved patient document (`PatientDocumentInfo`). */
export interface SavedPatientDocument {
  id: string;
  patientId: string;
  title: string;
  source: string;
  sourceConsultationId: string | null;
  file: MediaFileInfo;
  createdAtUtc: string;
}

/** 201 `SavedConsultationDocumentResponse`: the caller's document plus, for a dependent's consultation, the child's copy. */
export interface SavedConsultationDocumentResponse extends SavedPatientDocument {
  dependentCopy: SavedPatientDocument | null;
}

export const attachmentKeys = {
  all: ['consultation', 'attachments'] as const,
  list: (consultationId: string, query: ResolvedAttachmentQuery) =>
    ['consultation', 'attachments', consultationId, query] as const,
};

export const attachmentsApi = {
  /** GET /consultations/{id}/attachments — `PagedResult<AttachmentResponse>`. */
  listAttachments(consultationId: string, query: AttachmentListQuery = {}): Promise<PagedResult<AttachmentResponse>> {
    return apiFetch<PagedResult<AttachmentResponse>>(`/consultations/${consultationId}/attachments`, {
      query: { ...resolveAttachmentQuery(query) },
    });
  },

  /**
   * POST /consultations/{id}/attachments/{fileId}/save-to-documents — 201
   * `SavedConsultationDocumentResponse` (patient only). In a dependent's
   * consultation the file is also saved to the child's documents
   * (`dependentCopy`).
   */
  saveToDocuments(
    consultationId: string,
    fileId: string,
    request: SaveAttachmentToDocumentsRequest = {},
  ): Promise<SavedConsultationDocumentResponse> {
    return apiFetch<SavedConsultationDocumentResponse>(
      `/consultations/${consultationId}/attachments/${fileId}/save-to-documents`,
      { method: 'POST', body: request },
    );
  },
};
