/**
 * Centralised runtime configuration. Never put secrets here (client bundle is public).
 *
 * There is intentionally NO mock switch in v2: the app always talks to the
 * backend configured here. Without a running backend, pages that need it say
 * so instead of rendering fake data.
 */
export const env = {
  /** Relative in dev (Vite proxies /api to the backend); must be absolute in production. */
  apiBaseUrl: (import.meta.env.VITE_API_BASE_URL as string | undefined) ?? '/api',
  signalRHubUrl: import.meta.env.VITE_SIGNALR_HUB_URL as string | undefined,
} as const;
