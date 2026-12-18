import { describe, expect, it } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { AccountInactiveError, InvalidCredentialsError, PatientNotAllowedError } from '../api/authService';
import { loginErrorKey } from './useLogin';

const codeError = (status: number, code: string) =>
  new ApiError(status, 'error', { code, message: 'error' });

describe('loginErrorKey', () => {
  it('maps the typed errors from authService', () => {
    expect(loginErrorKey(new InvalidCredentialsError())).toBe('auth.login.invalidCredentials');
    expect(loginErrorKey(new AccountInactiveError())).toBe('auth.login.accountInactive');
    expect(loginErrorKey(new PatientNotAllowedError())).toBe('auth.login.staffOnly');
  });

  it('maps a machine-readable code when present (integration guide §7 shape)', () => {
    expect(loginErrorKey(codeError(401, 'INVALID_CREDENTIALS'))).toBe('auth.login.invalidCredentials');
    expect(loginErrorKey(codeError(401, 'SESSION_EXPIRED'))).toBe('errors.unauthorized');
    expect(loginErrorKey(codeError(403, 'FORBIDDEN'))).toBe('auth.login.accountInactive');
    expect(loginErrorKey(codeError(403, 'ACCOUNT_DEACTIVATED'))).toBe('auth.login.accountInactive');
    expect(loginErrorKey(codeError(400, 'VALIDATION_ERROR'))).toBe('errors.generic');
  });

  it('falls back to HTTP status when there is no code (contract §4.5 shape)', () => {
    expect(loginErrorKey(new ApiError(401, 'Unauthorized'))).toBe('auth.login.invalidCredentials');
    expect(loginErrorKey(new ApiError(403, 'Forbidden'))).toBe('auth.login.accountInactive');
    expect(loginErrorKey(new ApiError(0, 'Network request failed.'))).toBe('errors.network');
    expect(loginErrorKey(new ApiError(500, 'Internal Server Error'))).toBe('errors.generic');
  });

  it('maps a 429 (auth rate limit) to the friendly wait message', () => {
    expect(loginErrorKey(codeError(429, 'TOO_MANY_REQUESTS'))).toBe('errors.tooManyRequests');
    expect(loginErrorKey(new ApiError(429, 'Too many requests.'))).toBe('errors.tooManyRequests');
  });

  it('falls back to the generic key for anything else', () => {
    expect(loginErrorKey(new Error('boom'))).toBe('errors.generic');
    expect(loginErrorKey(undefined)).toBe('errors.generic');
  });
});
