/**
 * Why the session ended, remembered until the login page shows it once.
 * Kept outside React/zustand so the HTTP client can set it before the
 * redirect to /login. The FIRST reason wins (a failed refresh names the real
 * cause; the 401 that follows it is only the symptom).
 */
export type SessionNotice = 'revoked' | 'expired' | 'deactivated';

let current: SessionNotice | null = null;

/** Maps the backend code of the failing call to a notice kind. */
export function noticeForCode(code: string | undefined): SessionNotice {
  switch (code) {
    case 'SESSION_REVOKED':
    case 'INVALID_REFRESH_TOKEN':
      return 'revoked';
    case 'ACCOUNT_DEACTIVATED':
    case 'TENANT_DEACTIVATED':
      return 'deactivated';
    default:
      return 'expired';
  }
}

export function setSessionNotice(notice: SessionNotice): void {
  current ??= notice;
}

/** Reads the notice without clearing it (render-safe under StrictMode). */
export function peekSessionNotice(): SessionNotice | null {
  return current;
}

export function clearSessionNotice(): void {
  current = null;
}
