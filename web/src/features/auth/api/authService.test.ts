import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import {
  AccountInactiveError,
  InvalidCredentialsError,
  PatientNotAllowedError,
  authService,
  jwtExpiration,
} from './authService';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const base64Url = (value: string) =>
  btoa(value).replace(/=/g, '').replace(/\+/g, '-').replace(/\//g, '_');
const makeToken = (expSeconds: number) =>
  `header.${base64Url(JSON.stringify({ sub: 'user-1', exp: expSeconds }))}.signature`;
const futureToken = () => makeToken(Math.floor(Date.now() / 1000) + 3600);

const validResponse = () => ({
  token: futureToken(),
  userId: 'user-1',
  role: 'Pharmacist',
  tenantId: 'tenant-1',
  patientId: null,
});

beforeEach(() => {
  sessionStorage.clear();
  vi.clearAllMocks();
});

describe('jwtExpiration', () => {
  it('decodes the exp claim into milliseconds', () => {
    const exp = Math.floor(Date.now() / 1000) + 7200;
    expect(jwtExpiration(makeToken(exp))).toBe(exp * 1000);
  });

  it('rejects malformed tokens and tokens without exp', () => {
    expect(() => jwtExpiration('not-a-jwt')).toThrow('malformed JWT');
    expect(() => jwtExpiration(`header.${base64Url(JSON.stringify({ sub: 'x' }))}.sig`)).toThrow(
      'valid expiration',
    );
  });
});

describe('authService.login', () => {
  it('posts the exact login request and maps the response to a Session', async () => {
    const response = validResponse();
    mockApiFetch.mockResolvedValue(response);
    const session = await authService.login({ emailOrPhone: ' pharmacist@erp.local ', password: 'secret' });

    expect(mockApiFetch).toHaveBeenCalledWith('/core/auth/login', {
      method: 'POST',
      body: { emailOrPhone: 'pharmacist@erp.local', password: 'secret' },
    });
    expect(session).toMatchObject({
      user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
    });
    expect(session.accessToken).toBe(response.token);
    expect(typeof session.expiresAt).toBe('number');
    // The service never persists: the store owns sessionStorage (useLogin).
    expect(sessionStorage.getItem('merp.v2.session')).toBeNull();
  });

  it('maps 401 to InvalidCredentialsError and 403 to AccountInactiveError', async () => {
    mockApiFetch.mockRejectedValueOnce(new ApiError(401, 'Unauthorized'));
    await expect(authService.login({ emailOrPhone: 'a', password: 'b' })).rejects.toBeInstanceOf(
      InvalidCredentialsError,
    );

    mockApiFetch.mockRejectedValueOnce(new ApiError(403, 'Forbidden'));
    await expect(authService.login({ emailOrPhone: 'a', password: 'b' })).rejects.toBeInstanceOf(
      AccountInactiveError,
    );
  });

  it('rethrows network failures untouched', async () => {
    mockApiFetch.mockRejectedValueOnce(new ApiError(0, 'Network request failed.'));
    await expect(authService.login({ emailOrPhone: 'a', password: 'b' })).rejects.toMatchObject({
      status: 0,
    });
  });

  it('rejects a Patient login with PatientNotAllowedError — staff-only console, no session', async () => {
    mockApiFetch.mockResolvedValue({
      ...validResponse(),
      role: 'Patient',
      tenantId: null,
      patientId: '44444444-4444-4444-4444-444444444444',
    });
    await expect(
      authService.login({ emailOrPhone: 'patient@erp.local', password: 'secret' }),
    ).rejects.toBeInstanceOf(PatientNotAllowedError);
    // Nothing was persisted — the service never returns a Session for a patient.
    expect(sessionStorage.getItem('merp.v2.session')).toBeNull();
  });

  it('rejects incomplete responses, malformed tokens and expired tokens', async () => {
    mockApiFetch.mockResolvedValueOnce({ token: futureToken(), userId: 'user-1', role: 'Pharmacist' });
    await expect(authService.login({ emailOrPhone: 'a', password: 'b' })).rejects.toThrow(
      'incomplete login response',
    );

    mockApiFetch.mockResolvedValueOnce({ ...validResponse(), token: 'bad.token' });
    await expect(authService.login({ emailOrPhone: 'a', password: 'b' })).rejects.toThrow(
      'malformed JWT',
    );

    mockApiFetch.mockResolvedValueOnce({
      ...validResponse(),
      token: makeToken(Math.floor(Date.now() / 1000) - 60),
    });
    await expect(authService.login({ emailOrPhone: 'a', password: 'b' })).rejects.toThrow(
      'expired token',
    );
  });
});
