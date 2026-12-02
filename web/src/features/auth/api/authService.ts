import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import type { Session } from '@/app/store/authStore';

/**
 * Real auth service — talks to the backend only, no mocks.
 *
 * Contract (API_CONTRACT.md §2.1, §2.4):
 * - POST /api/core/auth/login, anonymous, body { emailOrPhone, password }
 *   (one field: email OR phone). 200 → { token, userId, role, tenantId,
 *   patientId } — field names confirmed by the integration guide's examples
 *   (§3.1), camelCase, PascalCase role strings.
 * - 401 = wrong credentials, 403 = account inactive (IsActive == false).
 *   Per the contract (§4.5) both come with NO body; per the guide (§7) they
 *   may carry a standardized envelope with `code` (INVALID_CREDENTIALS /
 *   ACCOUNT_DEACTIVATED). This service maps by HTTP status, which is true
 *   under either shape; ApiError preserves `code` when present so the UI
 *   layer (loginErrorKey) can use it. See BACKEND_FIXES.md #13.
 * - The JWT (HS256, 7 days) carries `exp`; there is no `expiresAt` in the
 *   response, so it is decoded from the token (same atob technique as the
 *   old project's backendMappers.jwtExpiration).
 * - There is NO refresh / logout / OTP endpoint on the backend. Logout is
 *   local only: the token stays valid server-side until it expires.
 *
 * This service NEVER touches sessionStorage: persistence is owned by
 * useAuthStore (setSession). Login returns a Session; the hook stores it.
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
  ) {
    throw new Error('Backend returned an incomplete login response.');
  }
  return {
    token: value.token,
    userId: value.userId,
    role: value.role,
    tenantId: value.tenantId,
    patientId: value.patientId,
  };
}

export const authService = {
  async login(input: LoginInput): Promise<Session> {
    const emailOrPhone = input.emailOrPhone.trim();
    let response: unknown;
    try {
      response = await apiFetch<unknown>('/core/auth/login', {
        method: 'POST',
        body: { emailOrPhone, password: input.password },
      });
    } catch (error) {
      // The backend sends 401/403 with NO body, so the status is the only
      // signal — apiFetch preserves it on ApiError (see client.ts).
      if (error instanceof ApiError && error.status === 401) throw new InvalidCredentialsError();
      if (error instanceof ApiError && error.status === 403) throw new AccountInactiveError();
      throw error;
    }

    const login = parseLoginResponse(response);
    // Staff-only console: a Patient's credentials are valid, but the
    // patient belongs to the Flutter mobile app — never return a Session
    // for them (useLogin maps this to the staff-only message).
    if (login.role === 'Patient') throw new PatientNotAllowedError();
    const expiresAt = jwtExpiration(login.token);
    if (expiresAt <= Date.now()) throw new Error('Backend returned an expired token.');
    return {
      user: {
        id: login.userId,
        role: login.role,
        tenantId: login.tenantId,
        patientId: login.patientId,
      },
      accessToken: login.token,
      expiresAt,
    };
  },

  /** Local-only: the backend has no logout endpoint, so the token stays
   *  valid server-side until it expires. Kept for symmetry with the old
   *  project; useLogout clears the store and the query cache instead. */
  async logout(): Promise<void> {
    // Intentionally empty.
  },
};
