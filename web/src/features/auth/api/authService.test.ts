import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { useAuthStore } from '@/app/store/authStore';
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

const validResponse = () => {
  const token = futureToken();
  return {
    token,
    accessToken: token,
    userId: 'user-1',
    role: 'Pharmacist',
    tenantId: 'tenant-1',
    patientId: null,
    refreshToken: 'refresh-1',
  };
};

beforeEach(() => {
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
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
    expect(session.refreshToken).toBe('refresh-1');
    expect(typeof session.expiresAt).toBe('number');
    // The service never persists: the store owns sessionStorage (useLogin).
    expect(sessionStorage.getItem('merp.v2.session')).toBeNull();
  });

  it('stores a null refresh token when the backend sends none (older servers)', async () => {
    const { refreshToken: _dropped, ...response } = validResponse();
    mockApiFetch.mockResolvedValue(response);
    const session = await authService.login({ emailOrPhone: 'pharmacist@erp.local', password: 'secret' });
    expect(session.refreshToken).toBeNull();
  });

  it('accepts the new Consultant role (repo backend 679a664)', async () => {
    mockApiFetch.mockResolvedValue({ ...validResponse(), role: 'Consultant' });
    const session = await authService.login({ emailOrPhone: 'c@erp.local', password: 'secret' });
    expect(session.user.role).toBe('Consultant');
  });

  it('passes a 429 through untouched (the UI maps it to the wait message)', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(429, 'Too many requests.', { code: 'TOO_MANY_REQUESTS' }),
    );
    await expect(authService.login({ emailOrPhone: 'a', password: 'b' })).rejects.toMatchObject({
      status: 429,
      code: 'TOO_MANY_REQUESTS',
    });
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

    mockApiFetch.mockResolvedValueOnce({ ...validResponse(), token: 'bad.token', accessToken: 'bad.token' });
    await expect(authService.login({ emailOrPhone: 'a', password: 'b' })).rejects.toThrow(
      'malformed JWT',
    );

    // accessToken (when present) is the one that is checked, so expire both.
    const expired = makeToken(Math.floor(Date.now() / 1000) - 60);
    mockApiFetch.mockResolvedValueOnce({ ...validResponse(), token: expired, accessToken: expired });
    await expect(authService.login({ emailOrPhone: 'a', password: 'b' })).rejects.toThrow(
      'expired token',
    );
  });
});

describe('authService.login device key', () => {
  it('sends the stored device key and keeps device errors distinct from bad credentials', async () => {
    localStorage.setItem('erp.deviceKey', 'dev-key-123');
    mockApiFetch.mockResolvedValueOnce(validResponse());
    await authService.login({ emailOrPhone: 'a@b.c', password: 'x' });
    expect(mockApiFetch).toHaveBeenLastCalledWith('/core/auth/login', {
      method: 'POST',
      body: { emailOrPhone: 'a@b.c', password: 'x', deviceKey: 'dev-key-123' },
    });
    mockApiFetch.mockRejectedValueOnce(new ApiError(401, 'no', { code: 'DEVICE_KEY_INVALID' }));
    await expect(authService.login({ emailOrPhone: 'a@b.c', password: 'x' })).rejects.toMatchObject({ code: 'DEVICE_KEY_INVALID' });
    mockApiFetch.mockRejectedValueOnce(new ApiError(403, 'no', { code: 'DEVICE_REVOKED' }));
    await expect(authService.login({ emailOrPhone: 'a@b.c', password: 'x' })).rejects.toMatchObject({ code: 'DEVICE_REVOKED' });
    localStorage.removeItem('erp.deviceKey');
  });
});

describe('authService.refreshAuth', () => {
  const storedSession = () => ({
    user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
    accessToken: futureToken(),
    refreshToken: 'old-refresh',
    expiresAt: Date.now() + 3600_000,
  });

  it('POSTs the stored refresh token and returns a Session with the NEW (rotated) token', async () => {
    useAuthStore.getState().setSession(storedSession());
    const response = validResponse();
    mockApiFetch.mockResolvedValue({ ...response, refreshToken: 'new-refresh' });
    const session = await authService.refreshAuth();

    expect(mockApiFetch).toHaveBeenCalledWith('/core/auth/refresh', {
      method: 'POST',
      body: { refreshToken: 'old-refresh' },
    });
    expect(session.accessToken).toBe(response.token);
    expect(session.refreshToken).toBe('new-refresh');
    expect(session.user).toMatchObject({ id: 'user-1', role: 'Pharmacist' });
  });

  it('throws when no refresh token is stored (never calls the backend)', async () => {
    useAuthStore.getState().setSession({ ...storedSession(), refreshToken: null });
    await expect(authService.refreshAuth()).rejects.toThrow('No refresh token stored.');
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('throws when the backend omits the rotated refresh token', async () => {
    useAuthStore.getState().setSession(storedSession());
    const { refreshToken: _dropped, ...response } = validResponse();
    mockApiFetch.mockResolvedValue(response);
    await expect(authService.refreshAuth()).rejects.toThrow('incomplete refresh response');
  });

  it('propagates a 401 from the backend (INVALID_REFRESH_TOKEN)', async () => {
    useAuthStore.getState().setSession(storedSession());
    mockApiFetch.mockRejectedValueOnce(new ApiError(401, 'Unauthorized', { code: 'INVALID_REFRESH_TOKEN' }));
    await expect(authService.refreshAuth()).rejects.toMatchObject({
      status: 401,
      code: 'INVALID_REFRESH_TOKEN',
    });
  });
});

describe('authService.logout', () => {
  it('POSTs the refresh token to /core/auth/logout', async () => {
    mockApiFetch.mockResolvedValue({ success: true, message: 'Logged out.' });
    await authService.logout('refresh-1');
    expect(mockApiFetch).toHaveBeenCalledWith('/core/auth/logout', {
      method: 'POST',
      body: { refreshToken: 'refresh-1' },
    });
  });

  it('sends no body when there is no token to revoke', async () => {
    mockApiFetch.mockResolvedValue({ success: true, message: 'Logged out.' });
    await authService.logout(null);
    expect(mockApiFetch).toHaveBeenCalledWith('/core/auth/logout', {
      method: 'POST',
      body: undefined,
    });
  });

  it('never throws — a failed logout still resolves', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(0, 'Network request failed.'));
    await expect(authService.logout('refresh-1')).resolves.toBeUndefined();
  });
});
