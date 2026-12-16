/**
 * Backend error shapes — TWO sources disagree (BACKEND_FIXES.md #13,
 * unresolved; verify live against a real 401):
 * - API_CONTRACT.md §4.5 (from the .cs source): 400/404/409 return
 *   ErrorResponse `{ "message": "..." }`; 401/403 return NO body at all;
 *   there is NO `code` field anywhere.
 * - API_Integration_Guide.md §7: every error returns a standardized
 *   envelope `{ success, statusCode, code, message, errors, traceId }`
 *   with machine-readable codes (INVALID_CREDENTIALS, SESSION_EXPIRED,
 *   FORBIDDEN, VALIDATION_ERROR, ...).
 * - Framework binding errors (400) may come back as RFC 7807 ProblemDetails.
 *
 * This type covers all three shapes. The client fills `code` from the body
 * when the field exists; error mapping (see loginErrorKey) uses the code
 * when present and falls back to the HTTP status otherwise. Never assume
 * `code` exists, and never ignore it when it does.
 */
export interface ProblemDetails {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  /** Present only if the backend sends the standardized envelope (guide §7). */
  code?: string;
  /** Standardized envelope fields (guide §7). */
  success?: boolean;
  statusCode?: number;
  traceId?: string;
  errors?: Record<string, string[]> | null;
  message?: string;
}

export class ApiError extends Error {
  readonly status: number;
  readonly code?: string;
  readonly problem?: ProblemDetails;
  /** Seconds from the `Retry-After` header of a 429 (per-tenant rate limit); undefined when absent. */
  readonly retryAfterSeconds?: number;

  constructor(status: number, message: string, problem?: ProblemDetails, retryAfterSeconds?: number) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.code = problem?.code;
    this.problem = problem;
    this.retryAfterSeconds = retryAfterSeconds;
  }
}

/**
 * True only when the backend actually sends `code: "module_not_enabled"`.
 * Per the contract (§4.5) the code never sends a `code` at all, but the
 * integration guide (§7) claims every error carries one — unresolved
 * (BACKEND_FIXES.md #13). Until a live response proves otherwise, branch
 * on HTTP status and treat this as a best-effort check.
 */
export const isModuleNotEnabled = (e: unknown): boolean =>
  e instanceof ApiError &&
  (e.status === 403 || e.status === 409) &&
  (e.code === 'MODULE_NOT_ENABLED' || e.code === 'module_not_enabled');

/**
 * Seconds to wait from a `Retry-After` header value (delta-seconds or an
 * HTTP date). Returns undefined when missing or unusable; capped at one
 * hour so a bad header never shows an absurd wait.
 */
export function parseRetryAfter(value: string | null | undefined, now: number = Date.now()): number | undefined {
  if (!value) return undefined;
  const v = value.trim();
  let seconds: number;
  if (/^\d+$/.test(v)) seconds = Number(v);
  else {
    const at = Date.parse(v);
    if (Number.isNaN(at)) return undefined;
    seconds = Math.ceil((at - now) / 1000);
  }
  if (!Number.isFinite(seconds) || seconds <= 0) return undefined;
  return Math.min(seconds, 3600);
}
