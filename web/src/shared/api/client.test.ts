import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from './errors';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { authService } from '@/features/auth/api/authService';
import { apiFetch } from './client';
import { clearSessionNotice, peekSessionNotice } from './sessionNotice';

vi.mock('@/features/auth/api/authService', () => ({
  authService: { refreshAuth: vi.fn() },
}));

const mockRefreshAuth = vi.mocked(authService.refreshAuth);
const mockFetch = vi.fn();

const ok = (body: unknown) =>
  new Response(JSON.stringify(body), { status: 200, headers: { 'Content-Type': 'application/json' } });
const fail = (status: number, body?: unknown) =>
  new Response(body === undefined ? '' : JSON.stringify(body), { status });

const storedSession: Session = {
  user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
  accessToken: 'old-token',
  refreshToken: 'refresh-1',
  expiresAt: Date.now() + 3600_000,
};

const freshSession: Session = {
  ...storedSession,
  accessToken: 'new-token',
  refreshToken: 'refresh-2',
};

const authHeader = (call: unknown[]) => {
  const init = call[1] as { headers?: Record<string, string> };
  return init.headers?.Authorization;
};

beforeEach(() => {
  clearSessionNotice();
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  vi.clearAllMocks();
  mockFetch.mockReset();
  vi.stubGlobal('fetch', mockFetch);
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('apiFetch 401 handling (refresh + retry once)', () => {
  it('sends the stored token and returns the JSON on 200', async () => {
    useAuthStore.getState().setSession(storedSession);
    mockFetch.mockResolvedValueOnce(ok({ hello: 'world' }));

    await expect(apiFetch<{ hello: string }>('/consultations')).resolves.toEqual({ hello: 'world' });
    expect(authHeader(mockFetch.mock.calls[0] ?? [])).toBe('Bearer old-token');
    expect(mockRefreshAuth).not.toHaveBeenCalled();
  });

  it('on 401 refreshes once and retries the original request with the new token', async () => {
    useAuthStore.getState().setSession(storedSession);
    mockFetch.mockResolvedValueOnce(fail(401)).mockResolvedValueOnce(ok({ hello: 'world' }));
    mockRefreshAuth.mockResolvedValue(freshSession);

    await expect(apiFetch<{ hello: string }>('/consultations')).resolves.toEqual({ hello: 'world' });

    expect(mockRefreshAuth).toHaveBeenCalledTimes(1);
    expect(mockFetch).toHaveBeenCalledTimes(2);
    expect(authHeader(mockFetch.mock.calls[0] ?? [])).toBe('Bearer old-token');
    expect(authHeader(mockFetch.mock.calls[1] ?? [])).toBe('Bearer new-token');
    // The rotated tokens are stored (the old refresh token stops working).
    expect(useAuthStore.getState().accessToken).toBe('new-token');
    expect(useAuthStore.getState().refreshToken).toBe('refresh-2');
  });

  it('on 401 with a rejected refresh, clears the session and throws the 401', async () => {
    useAuthStore.getState().setSession(storedSession);
    mockFetch.mockResolvedValueOnce(fail(401));
    mockRefreshAuth.mockRejectedValue(new ApiError(401, 'Unauthorized', { code: 'INVALID_REFRESH_TOKEN' }));

    await expect(apiFetch('/consultations')).rejects.toMatchObject({ status: 401 });
    expect(mockFetch).toHaveBeenCalledTimes(1);
    expect(useAuthStore.getState().status).toBe('unauthenticated');
    expect(sessionStorage.getItem('merp.v2.session')).toBeNull();
  });

  it('on 401 with no stored refresh token, never attempts a refresh', async () => {
    useAuthStore.getState().setSession({ ...storedSession, refreshToken: null });
    mockFetch.mockResolvedValueOnce(fail(401));

    await expect(apiFetch('/consultations')).rejects.toMatchObject({ status: 401 });
    expect(mockRefreshAuth).not.toHaveBeenCalled();
    expect(useAuthStore.getState().status).toBe('unauthenticated');
  });

  it('on 401 from /core/auth/login, never attempts a refresh (wrong credentials, not expiry)', async () => {
    useAuthStore.getState().setSession(storedSession);
    mockFetch.mockResolvedValueOnce(fail(401));

    await expect(
      apiFetch('/core/auth/login', { method: 'POST', body: { emailOrPhone: 'a', password: 'b' } }),
    ).rejects.toMatchObject({ status: 401 });
    expect(mockRefreshAuth).not.toHaveBeenCalled();
    expect(useAuthStore.getState().status).toBe('unauthenticated');
  });

  it('when the refresh itself is rate-limited (429), throws the 429 and KEEPS the session', async () => {
    useAuthStore.getState().setSession(storedSession);
    mockFetch.mockResolvedValueOnce(fail(401));
    mockRefreshAuth.mockRejectedValue(
      new ApiError(429, 'Too many requests.', { code: 'TOO_MANY_REQUESTS' }),
    );

    await expect(apiFetch('/consultations')).rejects.toMatchObject({
      status: 429,
      code: 'TOO_MANY_REQUESTS',
    });
    expect(useAuthStore.getState().status).toBe('authenticated');
  });

  it('retries at most once: a second 401 after a successful refresh clears the session', async () => {
    useAuthStore.getState().setSession(storedSession);
    mockFetch.mockResolvedValueOnce(fail(401)).mockResolvedValueOnce(fail(401));
    mockRefreshAuth.mockResolvedValue(freshSession);

    await expect(apiFetch('/consultations')).rejects.toMatchObject({ status: 401 });
    expect(mockRefreshAuth).toHaveBeenCalledTimes(1);
    expect(mockFetch).toHaveBeenCalledTimes(2);
    expect(useAuthStore.getState().status).toBe('unauthenticated');
  });

  it('passes non-401 errors through untouched (no refresh attempt)', async () => {
    useAuthStore.getState().setSession(storedSession);
    mockFetch.mockResolvedValueOnce(fail(500, { code: 'SOMETHING_BROKE', message: 'Boom.' }));

    await expect(apiFetch('/consultations')).rejects.toMatchObject({ status: 500, code: 'SOMETHING_BROKE' });
    expect(mockRefreshAuth).not.toHaveBeenCalled();
    expect(useAuthStore.getState().status).toBe('authenticated');
  });
});

describe('apiFetch session-end notice', () => {
  it('a revoked session (401 SESSION_REVOKED) skips the refresh, clears the session and records "revoked"', async () => {
    useAuthStore.getState().setSession(storedSession);
    mockFetch.mockResolvedValueOnce(fail(401, { code: 'SESSION_REVOKED', message: 'x' }));
    await expect(apiFetch('/consultations')).rejects.toMatchObject({ status: 401 });
    expect(mockRefreshAuth).not.toHaveBeenCalled();
    expect(useAuthStore.getState().status).toBe('unauthenticated');
    expect(peekSessionNotice()).toBe('revoked');
  });

  it('a rejected refresh (INVALID_REFRESH_TOKEN) names the real cause, not just "expired"', async () => {
    useAuthStore.getState().setSession(storedSession);
    mockFetch.mockResolvedValueOnce(fail(401, { code: 'SESSION_EXPIRED' }));
    mockRefreshAuth.mockRejectedValue(new ApiError(401, 'bad', { code: 'INVALID_REFRESH_TOKEN' }));
    await expect(apiFetch('/consultations')).rejects.toMatchObject({ status: 401 });
    expect(peekSessionNotice()).toBe('revoked');
  });

  it('a failed login (no session) records no notice', async () => {
    mockFetch.mockResolvedValueOnce(fail(401, { code: 'INVALID_CREDENTIALS' }));
    await expect(apiFetch('/core/auth/login', { method: 'POST', body: {} })).rejects.toMatchObject({ status: 401 });
    expect(peekSessionNotice()).toBeNull();
  });
});

describe('apiFetch Idempotency-Key', () => {
  it('sends one valid key on writes, none on reads or auth routes', async () => {
    useAuthStore.getState().setSession(storedSession);
    mockFetch.mockImplementation(() => Promise.resolve(ok({})));
    await apiFetch('/tenant/devices', { method: 'POST', body: {} });
    await apiFetch('/tenant/devices');
    await apiFetch('/core/auth/select-branch', { method: 'POST', body: {} });
    const keyOf = (i: number) => (mockFetch.mock.calls[i]![1] as { headers: Record<string, string> }).headers['Idempotency-Key'];
    expect(keyOf(0)).toMatch(/^[A-Za-z0-9._:-]{8,128}$/);
    expect(keyOf(1)).toBeUndefined();
    expect(keyOf(2)).toBeUndefined();
  });
});

describe('apiFetch 429 (per-tenant rate limit)', () => {
  it('surfaces the 429 with Retry-After seconds and does not retry on its own', async () => {
    mockFetch.mockResolvedValueOnce(
      new Response('', { status: 429, headers: { 'Retry-After': '12' } }),
    );
    await expect(apiFetch('/anything')).rejects.toMatchObject({ status: 429, retryAfterSeconds: 12 });
    expect(mockFetch).toHaveBeenCalledTimes(1);
  });

  it('leaves retryAfterSeconds undefined when the header is missing', async () => {
    mockFetch.mockResolvedValueOnce(fail(429));
    await expect(apiFetch('/anything')).rejects.toMatchObject({ status: 429, retryAfterSeconds: undefined });
  });
});

describe('apiFetch rawBody (multipart uploads)', () => {
  it('sends FormData as-is, without a JSON content type', async () => {
    useAuthStore.getState().setSession(storedSession);
    mockFetch.mockResolvedValueOnce(ok({ attachmentUrl: '/api/x/f.png' }));
    const form = new FormData();
    form.append('file', new File(['bytes'], 'f.png', { type: 'image/png' }));

    await expect(
      apiFetch('/consultations/c1/attachments', { method: 'POST', rawBody: form }),
    ).resolves.toEqual({ attachmentUrl: '/api/x/f.png' });

    const init = mockFetch.mock.calls[0]![1] as { headers?: Record<string, string>; body?: unknown };
    expect(init.headers?.['Content-Type']).toBeUndefined();
    expect(init.headers?.Authorization).toBe('Bearer old-token');
    expect(init.body).toBe(form);
  });
});

describe('apiFetch responseType blob (authenticated downloads)', () => {
  it('returns the raw bytes as a Blob and still sends the stored token', async () => {
    useAuthStore.getState().setSession(storedSession);
    const bytes = new Blob(['fake-png-bytes'], { type: 'image/png' });
    // A plain response object, not `new Response(bytes)`: jsdom's
    // Response stringifies a Blob body to "[object Blob]", so the
    // bytes are stubbed directly on `blob()` instead.
    mockFetch.mockResolvedValueOnce({ ok: true, status: 200, blob: async () => bytes });

    const result = await apiFetch<Blob>('/consultations/c1/attachments/stored.png', {
      responseType: 'blob',
    });
    expect(result).toBe(bytes);

    const init = mockFetch.mock.calls[0]![1] as { headers?: Record<string, string> };
    expect(init.headers?.Authorization).toBe('Bearer old-token');
    expect(mockRefreshAuth).not.toHaveBeenCalled();
  });
});
