import { act } from 'react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import { Route, Routes } from 'react-router-dom';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { renderWithProviders } from '@/test/render';
import { AuthLifecycle } from './AuthLifecycle';

const sessionWithExpiry = (expiresAt: number): Session => ({
  user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
  accessToken: 'token',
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
    useAuthStore.getState().setSession(sessionWithExpiry(Date.now() + 1000));
    renderApp();
    expect(screen.getByText('Home page')).toBeTruthy();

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
});
