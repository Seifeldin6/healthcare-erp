import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const STORAGE_KEY = 'merp.v2.session';
const session = {
  user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
  accessToken: 'token',
  refreshToken: 'refresh-token',
  expiresAt: Date.now() + 3600_000,
};
const storedSession = JSON.stringify(session);

beforeEach(() => {
  sessionStorage.clear();
  vi.resetModules();
});

afterEach(() => {
  sessionStorage.clear();
  vi.resetModules();
});

describe('authStore session restore', () => {
  it('rehydrates a stored session on import, so a refresh keeps the user logged in', async () => {
    sessionStorage.setItem(STORAGE_KEY, storedSession);
    const { useAuthStore } = await import('./authStore');
    const state = useAuthStore.getState();
    expect(state.status).toBe('authenticated');
    expect(state.user).toMatchObject({ id: 'user-1', role: 'Pharmacist' });
    expect(state.accessToken).toBe('token');
    expect(state.refreshToken).toBe('refresh-token');
  });

  it('rehydrates an old stored session without a refresh token as null (never crashes)', async () => {
    const { accessToken, expiresAt, user } = session;
    sessionStorage.setItem(
      STORAGE_KEY,
      JSON.stringify({ user, accessToken, expiresAt }),
    );
    const { useAuthStore } = await import('./authStore');
    expect(useAuthStore.getState().status).toBe('authenticated');
    expect(useAuthStore.getState().refreshToken).toBeNull();
  });

  it('starts logged out when nothing (or garbage) is stored', async () => {
    const { useAuthStore } = await import('./authStore');
    expect(useAuthStore.getState().status).toBe('unauthenticated');

    sessionStorage.setItem(STORAGE_KEY, '{not json');
    vi.resetModules();
    const { useAuthStore: freshStore } = await import('./authStore');
    expect(freshStore.getState().status).toBe('unauthenticated');
  });

  it('setSession persists and clearSession wipes storage', async () => {
    const { useAuthStore } = await import('./authStore');
    useAuthStore.getState().setSession(session);
    expect(sessionStorage.getItem(STORAGE_KEY)).not.toBeNull();
    expect(useAuthStore.getState().status).toBe('authenticated');
    expect(useAuthStore.getState().refreshToken).toBe('refresh-token');
    expect(JSON.parse(sessionStorage.getItem(STORAGE_KEY) ?? '{}').refreshToken).toBe('refresh-token');

    useAuthStore.getState().clearSession();
    expect(sessionStorage.getItem(STORAGE_KEY)).toBeNull();
    expect(useAuthStore.getState().status).toBe('unauthenticated');
    expect(useAuthStore.getState().refreshToken).toBeNull();
  });
});

describe('authStore never leaks cached server data between users', () => {
  it('clearSession (logout, expiry, or a 401 from apiFetch) drops the query cache', async () => {
    const { useAuthStore } = await import('./authStore');
    const { queryClient } = await import('@/shared/api/queryClient');
    useAuthStore.getState().setSession(session);
    queryClient.setQueryData(['consultation', 'list'], ['case of user-1']);

    useAuthStore.getState().clearSession();
    expect(queryClient.getQueryData(['consultation', 'list'])).toBeUndefined();
  });

  it('a different user logging in on the same tab starts with an empty cache', async () => {
    const { useAuthStore } = await import('./authStore');
    const { queryClient } = await import('@/shared/api/queryClient');
    useAuthStore.getState().setSession(session);
    queryClient.setQueryData(['entitlements'], { permissions: ['consultation.case.manage'] });

    useAuthStore.getState().setSession({ ...session, user: { ...session.user, id: 'user-2' } });
    expect(queryClient.getQueryData(['entitlements'])).toBeUndefined();
  });

  it('re-storing the same user (e.g. a refreshed session) keeps the cache', async () => {
    const { useAuthStore } = await import('./authStore');
    const { queryClient } = await import('@/shared/api/queryClient');
    useAuthStore.getState().setSession(session);
    queryClient.setQueryData(['consultation', 'list'], ['case of user-1']);

    useAuthStore.getState().setSession({ ...session, accessToken: 'token-2' });
    expect(queryClient.getQueryData(['consultation', 'list'])).toEqual(['case of user-1']);
  });
});
