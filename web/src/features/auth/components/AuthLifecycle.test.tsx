import { act } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import { Route, Routes } from 'react-router-dom';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { authService } from '../api/authService';
import { renderWithProviders } from '@/test/render';
import { AuthLifecycle } from './AuthLifecycle';

vi.mock('../api/authService', () => ({
  authService: { refreshAuth: vi.fn() },
}));

const mockRefreshAuth = vi.mocked(authService.refreshAuth);

const sessionWithExpiry = (
  expiresAt: number,
  refreshToken: string | null = null,
  accessToken = 'token',
): Session => ({
  user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
  accessToken,
  refreshToken,
  expiresAt,
});

function renderApp() {
  return renderWithProviders(
    <Routes>
      <Route
        path="/"
        element={
          <>
            <AuthLifecycle />
            <div>Home page</div>
          </>
        }
      />
      <Route path="/login" element={<div>Login page</div>} />
    </Routes>,
    { route: '/' },
  );
}

beforeEach(() => {
  vi.useFakeTimers();
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
});

afterEach(() => {
  vi.useRealTimers();
  vi.clearAllMocks();
});

describe('AuthLifecycle', () => {
  it('ends the session by timer when the JWT expires and redirects to /login', async () => {
    useAuthStore.getState().setSession(sessionWithExpiry(Date.now() + 61_000));
    renderApp();
    expect(screen.getByText('Home page')).toBeTruthy();

    // Expiry is checked REFRESH_LEAD_MS (60s) before the JWT `exp`.
    await act(async () => {
      vi.advanceTimersByTime(1500);
    });

    expect(useAuthStore.getState().status).toBe('unauthenticated');
    expect(sessionStorage.getItem('merp.v2.session')).toBeNull();
    expect(screen.getByText('Login page')).toBeTruthy();
  });

  it('drops a session that already expired before the tab was opened', () => {
    useAuthStore.getState().setSession(sessionWithExpiry(Date.now() - 1000));
    renderApp();

    // The mount effect runs synchronously inside render (act), so the
    // redirect is already visible — findByText would wait on faked timers
    // and time out. getByText is the right assertion here.
    expect(useAuthStore.getState().status).toBe('unauthenticated');
    expect(sessionStorage.getItem('merp.v2.session')).toBeNull();
    expect(screen.getByText('Login page')).toBeTruthy();
  });

  it('leaves a valid session alone', () => {
    useAuthStore.getState().setSession(sessionWithExpiry(Date.now() + 3600_000));
    renderApp();

    expect(useAuthStore.getState().status).toBe('authenticated');
    expect(screen.getByText('Home page')).toBeTruthy();
  });

  it('refreshes instead of logging out when the JWT expires but a refresh token is stored', async () => {
    const fresh = sessionWithExpiry(Date.now() + 3600_000, 'refresh-2', 'token-2');
    mockRefreshAuth.mockResolvedValue(fresh);
    useAuthStore.getState().setSession(sessionWithExpiry(Date.now() - 1000, 'refresh-1'));
    renderApp();

    await act(async () => {});

    expect(mockRefreshAuth).toHaveBeenCalledTimes(1);
    expect(useAuthStore.getState().status).toBe('authenticated');
    expect(useAuthStore.getState().accessToken).toBe('token-2');
    expect(useAuthStore.getState().refreshToken).toBe('refresh-2');
    expect(screen.getByText('Home page')).toBeTruthy();
  });

  it('logs out when the refresh itself is rejected', async () => {
    mockRefreshAuth.mockRejectedValue(new Error('Invalid refresh token.'));
    useAuthStore.getState().setSession(sessionWithExpiry(Date.now() - 1000, 'refresh-1'));
    renderApp();

    await act(async () => {});

    expect(mockRefreshAuth).toHaveBeenCalledTimes(1);
    expect(useAuthStore.getState().status).toBe('unauthenticated');
    expect(sessionStorage.getItem('merp.v2.session')).toBeNull();
    expect(screen.getByText('Login page')).toBeTruthy();
  });
});
