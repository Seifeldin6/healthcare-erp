import { env } from '@/shared/config/env';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { ApiError, parseRetryAfter, type ProblemDetails } from './errors';
import { authService } from '@/features/auth/api/authService';
import { notifyLegalRequired } from './legalSignal';
import { noticeForCode, setSessionNotice } from './sessionNotice';

interface RequestOptions extends Omit<RequestInit, 'body'> {
  body?: unknown;
  /**
   * A non-JSON body (multipart `FormData` for file uploads) — sent
   * as-is, WITHOUT the `Content-Type: application/json` header (the
   * browser sets the multipart boundary itself). `body` and `rawBody`
   * are mutually exclusive; `rawBody` wins.
   */
  rawBody?: BodyInit;
  query?: Record<string, string | number | boolean | undefined>;
  /**
   * How to read a successful response: `'json'` (default) parses the
   * body, `'blob'` returns the raw bytes — for authenticated downloads
   * (e.g. chat attachments), where a plain `<img>` / `<a>` request
   * would carry no token. Token + 401-refresh handling is identical
   * for both; only the body parsing differs.
   */
  responseType?: 'json' | 'blob';
  /**
   * Idempotency key for a write (POST/PUT/PATCH/DELETE). The backend
   * stores the first final response per key and replays it on a retry
   * (API_Integration_Guide §3.3), so a double-click or a retried request
   * never runs twice. One key is generated per apiFetch call when omitted
   * and reused across the 401-refresh retry. Pass `false` to send none.
   */
  idempotencyKey?: string | false;
}

const WRITE_METHODS = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);

/** Routes whose idempotency header the backend ignores (auth, secrets). */
const NO_IDEMPOTENCY_PREFIXES: readonly string[] = ['/core/auth/'];

export function newIdempotencyKey(): string {
  const c = globalThis.crypto as Crypto | undefined;
  if (c && typeof c.randomUUID === 'function') return c.randomUUID();
  return `k-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 12)}`;
}

/** 401 codes after which a refresh can never help (API_Integration_Guide §1.3). */
const TERMINAL_401_CODES = new Set(['SESSION_REVOKED', 'TENANT_DEACTIVATED']);

const joinUrl = (baseUrl: string, path: string) =>
  `${baseUrl.replace(/\/+$/, '')}/${path.replace(/^\/+/, '')}`;

/**
 * Paths whose 401 must never trigger a refresh attempt: login has no
 * session yet (a 401 there means wrong credentials), and refresh IS the
 * attempt (retrying it would loop).
 */
const NO_REFRESH_PATHS: readonly string[] = ['/core/auth/login', '/core/auth/refresh'];

const isRefreshablePath = (path: string): boolean =>
  !NO_REFRESH_PATHS.some((p) => path === p || path.startsWith(`${p}/`));

/**
 * In-flight refresh, shared so concurrent 401s trigger exactly ONE
 * refresh call (the rotating token must not be spent twice).
 *
 * Returns the fresh Session on success, null when there is nothing to
 * refresh with or the refresh was rejected (caller clears the session).
 * Throws only when the refresh itself is rate-limited (429) — the caller
 * surfaces that instead of the original 401, WITHOUT clearing the
 * session: the user can retry once the window passes.
 */
let refreshPromise: Promise<Session | null> | null = null;

export async function attemptRefresh(): Promise<Session | null> {
  if (useAuthStore.getState().refreshToken === null) return null;
  refreshPromise ??= authService
    .refreshAuth()
    .then((session) => {
      useAuthStore.getState().setSession(session);
      return session;
    })
    .catch((error: unknown) => {
      if (error instanceof ApiError && error.status === 429) throw error;
      // Name the real cause (revoked / reused refresh token, deactivated
      // account) for the login page before the 401 that follows says "expired".
      if (error instanceof ApiError) setSessionNotice(noticeForCode(error.code));
      return null;
    })
    .finally(() => {
      refreshPromise = null;
    });
  return refreshPromise;
}

/**
 * The single HTTP client. Always real — there is no mock fallback in v2.
 * Reads the access token straight from the auth store and clears the session
 * on 401, so an expired token can never leave the app half-logged-in.
 *
 * 401 handling (repo backend 679a664): when a request fails with 401 and a
 * refresh token is stored, the client tries `POST /core/auth/refresh`
 * ONCE and retries the original request with the new token. If the refresh
 * fails (401 INVALID_REFRESH_TOKEN / 403 ACCOUNT_DEACTIVATED) the session
 * is cleared and the user is sent to login, exactly as before.
 */
export async function apiFetch<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const { body, rawBody, query, headers, responseType, idempotencyKey, ...rest } = options;
  const method = (rest.method ?? 'GET').toUpperCase();
  const idemKey =
    idempotencyKey === false || !WRITE_METHODS.has(method) || NO_IDEMPOTENCY_PREFIXES.some((p) => path.startsWith(p))
      ? undefined
      : (idempotencyKey ?? newIdempotencyKey());
  const qs = query
    ? `?${new URLSearchParams(
        Object.entries(query)
          .filter(([, v]) => v !== undefined)
          .map(([k, v]) => [k, String(v)]),
      ).toString()}`
    : '';

  let retried = false;
  for (;;) {
    // Read the token fresh on every attempt — after a refresh it is new.
    const token = useAuthStore.getState().accessToken;

    let res: Response;
    try {
      res = await fetch(`${joinUrl(env.apiBaseUrl, path)}${qs}`, {
        ...rest,
        headers: {
          // No JSON content type for a raw (multipart) body — the
          // browser sets `multipart/form-data; boundary=...` itself.
          ...(rawBody === undefined ? { 'Content-Type': 'application/json' } : {}),
          ...(token ? { Authorization: `Bearer ${token}` } : {}),
          ...(idemKey ? { 'Idempotency-Key': idemKey } : {}),
          ...headers,
        },
        body: rawBody ?? (body === undefined ? undefined : JSON.stringify(body)),
      });
    } catch (e) {
      // Network failure (backend down, DNS, CORS): status 0 so the query
      // client never retries it, and the UI can show "backend unreachable".
      throw new ApiError(0, e instanceof Error ? e.message : 'Network request failed.');
    }

    if (res.ok) {
      if (responseType === 'blob') return (await res.blob()) as T;
      return (res.status === 204 ? undefined : await res.json()) as T;
    }

    let problem: ProblemDetails | undefined;
    const responseText = await res.text();
    try {
      problem = responseText ? (JSON.parse(responseText) as ProblemDetails) : undefined;
    } catch {
      if (responseText) problem = { message: responseText };
    }

    if (res.status === 401 && !retried && isRefreshablePath(path) && !TERMINAL_401_CODES.has(problem?.code ?? '')) {
      retried = true;
      let refreshed: Session | null = null;
      try {
        refreshed = await attemptRefresh();
      } catch (error) {
        // Refresh itself was rate-limited: surface the 429, keep the
        // session (the user can retry once the window passes).
        if (error instanceof ApiError && error.status === 429) throw error;
        refreshed = null;
      }
      if (refreshed) continue;
    }

    const error = new ApiError(
      res.status,
      problem?.message ?? problem?.title ?? res.statusText,
      problem,
      res.status === 429 ? parseRetryAfter(res.headers.get('Retry-After')) : undefined,
    );
    if (res.status === 403 && (problem?.code === 'LEGAL_ACCEPTANCE_REQUIRED' || problem?.code === 'CONSENT_REQUIRED')) {
      notifyLegalRequired();
    }

    if (res.status === 401) {
      // Only a live session ends with a notice; a failed login has none.
      if (token && path !== '/core/auth/logout') setSessionNotice(noticeForCode(problem?.code));
      useAuthStore.getState().clearSession();
    }

    throw error;
  }
}
