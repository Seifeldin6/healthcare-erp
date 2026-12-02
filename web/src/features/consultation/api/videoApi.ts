import { apiFetch } from '@/shared/api/client';

/**
 * Video calls — API_CONTRACT.md §3.5 (endpoints) + §6.4 (DTOs), live
 * swagger: `StartVideoResponse` / `VideoTokenResponse` / `EndVideoResponse`.
 *
 * - `start-video` is PharmacistOnly + `consultation.case.manage`, from
 *   `ActiveChat` only; it returns the PHARMACIST's Jitsi token.
 * - `video-token` is for the pharmacist's (re)join, only while
 *   `InVideoCall`; the patient fetches their own token from the Flutter
 *   app after the `IncomingVideoCall` event — the event carries NO token
 *   (contract §3.5). This console never handles that event.
 * - `end-video` is PharmacistOnly + `case.manage`, from `InVideoCall`
 *   only, and returns the consultation to `ActiveChat`.
 * - `serverUrl` / `roomName` / `joinUrl` / `token` / `expiresAtUtc`
 *   ALWAYS come from the API responses — the UI never hardcodes a Jitsi
 *   domain (no `meet.jit.si` anywhere). The domain the Jitsi SDK needs
 *   is parsed out of `serverUrl` (`getJitsiDomain`).
 */
export interface StartVideoResponse {
  videoSessionId: string;
  consultationId: string;
  provider: string | null;
  serverUrl: string | null;
  roomName: string | null;
  joinUrl: string | null;
  /** The pharmacist's Jitsi JWT (15 min by default, contract §6.4). */
  token: string | null;
  status: string | null;
  startedAtUtc: string | null;
  expiresAtUtc: string;
}

export interface VideoTokenResponse {
  videoSessionId: string;
  consultationId: string;
  provider: string | null;
  serverUrl: string | null;
  roomName: string | null;
  joinUrl: string | null;
  /** The caller's own Jitsi JWT (pharmacist = moderator, patient = not). */
  token: string | null;
  expiresAtUtc: string;
}

export interface EndVideoResponse {
  consultationId: string;
  videoSessionId: string | null;
  /** "ActiveChat" after the call ends. */
  status: string | null;
  endedAtUtc: string | null;
  durationSeconds: number | null;
}

/**
 * The Jitsi SDK takes a bare domain, not a URL. The backend's
 * `serverUrl` is the only source — an unsupported scheme (or an empty
 * value) throws instead of silently falling back to a public server.
 */
export function getJitsiDomain(serverUrl: string | null | undefined): string {
  if (!serverUrl) throw new Error('Backend returned no Jitsi server URL.');
  const parsed = new URL(serverUrl);
  if (parsed.protocol !== 'https:' && parsed.protocol !== 'http:') {
    throw new Error('Backend returned an unsupported Jitsi server URL.');
  }
  return parsed.host;
}

/**
 * A token response is only usable when it actually carries a token whose
 * session has not expired yet. The panel checks this before opening the
 * frame — a stale response must show an error, never a dead room.
 */
export function videoSessionUsable(
  token: string | null | undefined,
  expiresAtUtc: string | null | undefined,
): boolean {
  if (!token) return false;
  if (!expiresAtUtc) return false;
  const expiresAt = Date.parse(expiresAtUtc);
  return Number.isFinite(expiresAt) && expiresAt > Date.now();
}

const base = '/telepharmacy/consultations';

export const videoApi = {
  /**
   * POST /{id}/start-video — NO body. 409 when the consultation is not
   * ActiveChat (the caller must invalidate the detail on 409 — the
   * server-side state changed, fix #10 pattern).
   */
  startVideo(id: string): Promise<StartVideoResponse> {
    return apiFetch<StartVideoResponse>(`${base}/${id}/start-video`, { method: 'POST' });
  },

  /**
   * POST /{id}/video-token — NO body. 409 when the consultation is not
   * InVideoCall or there is no active session.
   */
  getVideoToken(id: string): Promise<VideoTokenResponse> {
    return apiFetch<VideoTokenResponse>(`${base}/${id}/video-token`, { method: 'POST' });
  },

  /**
   * POST /{id}/end-video — NO body. 409 when the consultation is not
   * InVideoCall (the 409 is not declared in the swagger Produces, but
   * the code returns it — contract §3.5).
   */
  endVideo(id: string): Promise<EndVideoResponse> {
    return apiFetch<EndVideoResponse>(`${base}/${id}/end-video`, { method: 'POST' });
  },
};
