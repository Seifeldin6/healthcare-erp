import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

const STORAGE_KEY = 'merp.v2.session';
const session = {
  user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
  accessToken: 'token',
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

    useAuthStore.getState().clearSession();
    expect(sessionStorage.getItem(STORAGE_KEY)).toBeNull();
    expect(useAuthStore.getState().status).toBe('unauthenticated');
  });
});
