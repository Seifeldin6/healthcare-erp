import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { getDeviceKey } from '@/shared/api/deviceKey';
import { useAuthStore, type Session } from '@/app/store/authStore';

/**
 * Real auth service — talks to the backend only, no mocks.
 *
 * Contract (API_CONTRACT.md §2.1, §2.4; repo backend 679a664):
 * - POST /api/core/auth/login, anonymous, body { emailOrPhone, password }
 *   (one field: email OR phone). 200 → { token, userId, role, tenantId,
 *   patientId, accessToken (= token), refreshToken } — field names
 *   confirmed by the integration guide's examples (§3.1), camelCase,
 *   PascalCase role strings. The refresh token is rotating: every refresh
 *   returns a NEW one, and the old one stops working.
 * - POST /api/core/auth/refresh, body { refreshToken } → a fresh login
 *   response (new token + new refresh token). 401 INVALID_REFRESH_TOKEN,
 *   403 ACCOUNT_DEACTIVATED.
 * - POST /api/core/auth/logout, body { refreshToken? } → revokes the
 *   token (or all active tokens when omitted).
 * - 401 = wrong credentials, 403 = account inactive (IsActive == false).
 *   Per the contract (§4.5) both come with NO body; per the guide (§7) they
 *   may carry a standardized envelope with `code` (INVALID_CREDENTIALS /
 *   ACCOUNT_DEACTIVATED). This service maps by HTTP status, which is true
 *   under either shape; ApiError preserves `code` when present so the UI
 *   layer (loginErrorKey) can use it. See BACKEND_FIXES.md #13.
 * - The JWT (HS256, 7 days) carries `exp`; there is no `expiresAt` in the
 *   response, so it is decoded from the token (same atob technique as the
 *   old project's backendMappers.jwtExpiration).
 * - Auth endpoints are rate-limited (10 req/60s per IP → 429
 *   TOO_MANY_REQUESTS). A 429 passes through as an ApiError; the UI maps
 *   it to a friendly "too many attempts" message (loginErrorKey).
 *
 * This service NEVER touches sessionStorage: persistence is owned by
 * useAuthStore (setSession). Login/refresh return a Session; the hook stores it.
 */

export interface LoginInput {
  emailOrPhone: string;
  password: string;
}

export interface LoginResponse {
  token: string;
  userId: string;
  role: string;
  tenantId: string | null;
  patientId: string | null;
  /** Equals `token` on the new backend; absent on older servers. */
  accessToken?: string;
  /** Rotating refresh token; absent on servers without refresh. */
  refreshToken?: string | null;
  accessTokenExpiresAtUtc?: string | null;
}

/** 401 from the backend — wrong email/phone or password. */
export class InvalidCredentialsError extends Error {
  constructor() {
    super('Invalid credentials.');
    this.name = 'InvalidCredentialsError';
  }
}

/** 403 from the backend — the account exists but IsActive == false. */
export class AccountInactiveError extends Error {
  constructor() {
    super('Account is inactive.');
    this.name = 'AccountInactiveError';
  }
}

/**
 * Staff-only console: the backend accepted the credentials and returned
 * role `Patient`, but this web console is for medical staff only — the
 * patient uses the Flutter mobile app. Thrown INSTEAD of a Session so
 * no caller can store a patient session by accident.
 */
export class PatientNotAllowedError extends Error {
  constructor() {
    super('This console is for medical staff only.');
    this.name = 'PatientNotAllowedError';
  }
}

const BACKEND_ROLES = [
  'SuperAdmin',
  'TenantAdmin',
  'Doctor',
  'Pharmacist',
  // New-backend roles (679a664): Consultant replaces Pharmacist for
  // consultants; Reception is the front-desk role.
  'Consultant',
  'Reception',
  'Nurse',
  // Recognized only so login() can reject it with the staff-only error
  // below — a patient must never get a Session in this console.
  'Patient',
] as const;

type BackendRole = (typeof BACKEND_ROLES)[number];

function isBackendRole(value: unknown): value is BackendRole {
  return typeof value === 'string' && (BACKEND_ROLES as readonly string[]).includes(value);
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

/** Decode the JWT `exp` claim (seconds) into a millisecond timestamp. */
export function jwtExpiration(token: string): number {
  const segments = token.split('.');
  const payload = segments[1];
  if (segments.length !== 3 || !payload) throw new Error('Backend returned a malformed JWT.');

  try {
    const base64 = payload.replace(/-/g, '+').replace(/_/g, '/');
    const decoded = atob(base64.padEnd(Math.ceil(base64.length / 4) * 4, '='));
    const claims: unknown = JSON.parse(decoded);
    if (
      typeof claims !== 'object'
      || claims === null
      || !('exp' in claims)
      || typeof claims.exp !== 'number'
      || !Number.isFinite(claims.exp)
    ) {
      throw new Error('Backend JWT does not contain a valid expiration.');
    }
    return claims.exp * 1000;
  } catch (error) {
    if (error instanceof Error && error.message.startsWith('Backend JWT')) throw error;
    throw new Error('Backend returned a malformed JWT payload.');
  }
}

/**
 * Access-token expiry in ms. The backend sends `accessTokenExpiresAtUtc`
 * (15-minute tokens); the JWT `exp` is the fallback and the authority when
 * both exist and disagree (the token itself is what the server checks).
 */
export function tokenExpiry(token: string, expiresAtUtc?: string | null): number {
  try {
    return jwtExpiration(token);
  } catch (error) {
    const parsed = expiresAtUtc ? Date.parse(expiresAtUtc) : NaN;
    if (Number.isFinite(parsed)) return parsed;
    throw error;
  }
}

function parseLoginResponse(value: unknown): LoginResponse {
  if (
    !isRecord(value)
    || typeof value.token !== 'string'
    || !value.token
    || typeof value.userId !== 'string'
    || !value.userId
    || !isBackendRole(value.role)
    || !(typeof value.tenantId === 'string' || value.tenantId === null)
    || !(typeof value.patientId === 'string' || value.patientId === null)
    || !(value.accessToken === undefined || typeof value.accessToken === 'string')
    || !(
      value.refreshToken === undefined
      || value.refreshToken === null
      || typeof value.refreshToken === 'string'
    )
  ) {
    throw new Error('Backend returned an incomplete login response.');
  }
  return {
    token: value.token,
    userId: value.userId,
    role: value.role,
    tenantId: value.tenantId,
    patientId: value.patientId,
    accessToken: value.accessToken as string | undefined,
    refreshToken: (value.refreshToken as string | null | undefined) ?? null,
    accessTokenExpiresAtUtc: typeof value.accessTokenExpiresAtUtc === 'string' ? value.accessTokenExpiresAtUtc : null,
  };
}

export const authService = {
  async login(input: LoginInput): Promise<Session> {
    const emailOrPhone = input.emailOrPhone.trim();
    let response: unknown;
    try {
      response = await apiFetch<unknown>('/core/auth/login', {
        method: 'POST',
        // A registered desk device pins the session to its branch: send the
        // key this browser was enrolled with (Tenant admin > Devices), if any.
        body: { emailOrPhone, password: input.password, ...(getDeviceKey() ? { deviceKey: getDeviceKey() } : {}) },
      });
    } catch (error) {
      // The backend sends 401/403 with NO body, so the status is the only
      // signal — apiFetch preserves it on ApiError (see client.ts).
      // Device / tenant codes carry their own message (loginErrorKey), so
      // they must not be flattened into "wrong password" / "inactive".
      const specific = error instanceof ApiError && Boolean(error.code && /^(DEVICE_|TENANT_DEACTIVATED)/.test(error.code));
      if (!specific && error instanceof ApiError && error.status === 401) throw new InvalidCredentialsError();
      if (!specific && error instanceof ApiError && error.status === 403) throw new AccountInactiveError();
      throw error;
    }

    const login = parseLoginResponse(response);
    // Staff-only console: a Patient's credentials are valid, but the
    // patient belongs to the Flutter mobile app — never return a Session
    // for them (useLogin maps this to the staff-only message).
    if (login.role === 'Patient') throw new PatientNotAllowedError();
    const expiresAt = tokenExpiry(login.accessToken || login.token, login.accessTokenExpiresAtUtc);
    if (expiresAt <= Date.now()) throw new Error('Backend returned an expired token.');
    return {
      user: {
        id: login.userId,
        role: login.role,
        tenantId: login.tenantId,
        patientId: login.patientId,
      },
      accessToken: login.accessToken || login.token,
      // Null on servers without refresh (ported backend) — the store and
      // the 401 path treat null as "no refresh available".
      refreshToken: login.refreshToken ?? null,
      expiresAt,
    };
  },

  /**
   * POST /api/core/auth/refresh — exchanges the stored refresh token for
   * a fresh Session. The token ROTATES: the response carries a NEW
   * refresh token, which the caller must store (setSession) — the old
   * one stops working. Throws when there is no stored refresh token, or
   * when the backend rejects it (401 INVALID_REFRESH_TOKEN / 403
   * ACCOUNT_DEACTIVATED) — the caller then clears the session and sends
   * the user to login. A 429 passes through as an ApiError (rate limit).
   * Like login, this NEVER touches the store: it returns a Session.
   */
  async refreshAuth(): Promise<Session> {
    const refreshToken = useAuthStore.getState().refreshToken;
    if (!refreshToken) throw new Error('No refresh token stored.');
    const response = await apiFetch<unknown>('/core/auth/refresh', {
      method: 'POST',
      body: { refreshToken },
    });
    const login = parseLoginResponse(response);
    // A refresh response MUST carry a new refresh token (rotation) — a
    // response without one means the server does not rotate, and reusing
    // the old token would silently keep a dead session alive.
    if (!login.refreshToken) throw new Error('Backend returned an incomplete refresh response.');
    if (login.role === 'Patient') throw new PatientNotAllowedError();
    const expiresAt = tokenExpiry(login.accessToken || login.token, login.accessTokenExpiresAtUtc);
    if (expiresAt <= Date.now()) throw new Error('Backend returned an expired token.');
    return {
      user: {
        id: login.userId,
        role: login.role,
        tenantId: login.tenantId,
        patientId: login.patientId,
      },
      accessToken: login.accessToken || login.token,
      refreshToken: login.refreshToken,
      expiresAt,
    };
  },

  /**
   * POST /api/core/auth/logout — revokes the refresh token server-side
   * (or all active tokens when no token is passed). Best-effort by
   * design: it NEVER throws — the caller (useLogout) clears the local
   * session either way, so a failed logout must not leave the user
   * logged in locally.
   */
  /**
   * POST /api/core/auth/select-branch (tenant staff) — starts or switches
   * the branch session. Returns a NEW access token; the previous one fails
   * with 401 SESSION_REVOKED from now on, so the caller must store it at
   * once. The refresh token is unchanged (same family). Errors:
   * 404 BRANCH_NOT_FOUND, 409 BRANCH_SWITCH_NOT_ALLOWED (registered device),
   * 403 FORBIDDEN (not tenant staff).
   */
  async selectBranch(branchId: string): Promise<{ accessToken: string; expiresAt: number; branchId: string; branchName: string }> {
    const response = await apiFetch<{
      token: string;
      accessToken?: string;
      accessTokenExpiresAtUtc?: string;
      branchId: string;
      branchName: string;
    }>('/core/auth/select-branch', { method: 'POST', body: { branchId } });
    const accessToken = response.accessToken || response.token;
    return {
      accessToken,
      expiresAt: tokenExpiry(accessToken, response.accessTokenExpiresAtUtc),
      branchId: response.branchId,
      branchName: response.branchName,
    };
  },

  async logout(refreshToken?: string | null): Promise<void> {
    try {
      await apiFetch<unknown>('/core/auth/logout', {
        method: 'POST',
        // No body when there is no token to revoke (revokes all tokens).
        body: refreshToken ? { refreshToken } : undefined,
      });
    } catch {
      // Deliberately swallowed — logout is local-first (see above).
    }
  },
};
