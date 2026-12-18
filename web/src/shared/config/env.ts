/**
 * Centralised runtime configuration. Never put secrets here (client bundle is public).
 *
 * There is intentionally NO mock switch in v2: the app always talks to the
 * backend configured here. Without a running backend, pages that need it say
 * so instead of rendering fake data.
 */
export const env = {
  /** Canonical versioned prefix (the unversioned /api is a permanent alias). Relative in dev (Vite proxies /api to the backend); must be absolute in production. */
  apiBaseUrl: (import.meta.env.VITE_API_BASE_URL as string | undefined) ?? '/api/v1',
  signalRHubUrl: import.meta.env.VITE_SIGNALR_HUB_URL as string | undefined,
  /**
   * Whether the Jitsi client asks the XMPP server for STUN/TURN credentials.
   * The local self-hosted stack has no TURN server, so asking kills the
   * join; a public deployment needs it. Explicit VITE_JITSI_USE_STUN_TURN
   * ('true' / 'false') wins; otherwise off in dev, on in production builds.
   */
  jitsiUseStunTurn: parseFlag(
    import.meta.env.VITE_JITSI_USE_STUN_TURN as string | undefined,
    !import.meta.env.DEV,
  ),
} as const;

function parseFlag(value: string | undefined, fallback: boolean): boolean {
  if (value === undefined || value.trim() === '') return fallback;
  return value.trim().toLowerCase() === 'true';
}
