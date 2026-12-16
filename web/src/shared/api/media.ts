import { ApiError } from './errors';

/**
 * Generic direct-upload media flow (`Erp.SharedKernel/Media/MediaContracts.cs`):
 * 1. request a ticket from the owning resource (`.../uploads`),
 * 2. PUT the raw bytes to the signed `uploadUrl` (no Authorization header —
 *    the signed URL is the authorization),
 * 3. confirm through the owning resource (`.../{fileId}/confirm`).
 * Download links exist only for `Ready` files and expire after ~5 minutes.
 */
export interface MediaFileInfo {
  id: string;
  scopeType: string;
  scopeId: string;
  uploadedByUserId: string;
  kind: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  /** PendingUpload | Queued | Processing | Ready | Rejected | Failed | Expired */
  status: string;
  rejectionCode: string | null;
  durationSeconds: number | null;
  width: number | null;
  height: number | null;
  hasThumbnail: boolean;
  hasPreview: boolean;
  createdAtUtc: string;
  readyAtUtc: string | null;
}

export interface MediaFileLinks {
  url: string;
  thumbnailUrl: string | null;
  previewUrl: string | null;
  expiresAtUtc: string;
}

export interface MediaUploadTicket {
  fileId: string;
  uploadUrl: string;
  uploadMethod: string;
  uploadHeaders: Record<string, string> | null;
  uploadExpiresAtUtc: string;
  maxSizeBytes: number;
  file: MediaFileInfo;
}

/** Image/PDF limits from `MediaOptions` defaults (deployments may lower them; the server decides). */
export const MEDIA_LIMITS: Readonly<Record<string, { extensions: readonly string[]; maxBytes: number }>> = {
  'image/jpeg': { extensions: ['.jpg', '.jpeg'], maxBytes: 10 * 1024 * 1024 },
  'image/png': { extensions: ['.png'], maxBytes: 10 * 1024 * 1024 },
  'image/webp': { extensions: ['.webp'], maxBytes: 10 * 1024 * 1024 },
  'application/pdf': { extensions: ['.pdf'], maxBytes: 15 * 1024 * 1024 },
};

export type MediaValidation = 'ok' | 'tooLarge' | 'badType';

export function validateMediaFile(file: File, allowedTypes: readonly string[] = Object.keys(MEDIA_LIMITS)): MediaValidation {
  const limit = MEDIA_LIMITS[file.type];
  if (!limit || !allowedTypes.includes(file.type)) return 'badType';
  const name = file.name.toLowerCase();
  if (!limit.extensions.some((ext) => name.endsWith(ext))) return 'badType';
  if (file.size > limit.maxBytes) return 'tooLarge';
  return 'ok';
}

/** Step 2: PUT the bytes to the signed URL exactly as the ticket says. */
export async function putToUploadTicket(ticket: MediaUploadTicket, file: Blob): Promise<void> {
  const res = await fetch(ticket.uploadUrl, {
    method: ticket.uploadMethod || 'PUT',
    headers: ticket.uploadHeaders ?? { 'Content-Type': file.type },
    body: file,
  });
  if (!res.ok) {
    let code: string | undefined;
    let message = res.statusText || 'Upload failed';
    try {
      const problem = (await res.json()) as { code?: string; message?: string };
      code = problem.code;
      message = problem.message ?? message;
    } catch {
      /* storage providers may answer without JSON */
    }
    throw new ApiError(res.status, message, { code });
  }
}

/** Fetches a signed download link (no Authorization header) as a Blob. */
export async function fetchSignedLink(url: string): Promise<Blob> {
  const res = await fetch(url);
  if (!res.ok) throw new ApiError(res.status, res.statusText || 'Download failed');
  return res.blob();
}
