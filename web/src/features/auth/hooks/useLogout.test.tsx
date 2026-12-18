import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import { useAuthStore } from '@/app/store/authStore';
import { authService } from '../api/authService';
import { renderWithProviders } from '@/test/render';
import { useLogout } from './useLogout';

vi.mock('../api/authService', () => ({
  authService: { logout: vi.fn().mockResolvedValue(undefined) },
}));

const mockLogout = vi.mocked(authService.logout);

function Probe() {
  const logout = useLogout();
  return <button onClick={() => logout()}>Log out</button>;
}

function renderApp() {
  return renderWithProviders(
    <Routes>
      <Route path="/" element={<Probe />} />
      <Route path="/login" element={<div>Login page</div>} />
    </Routes>,
    { route: '/' },
  );
}

beforeEach(() => {
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  vi.clearAllMocks();
});

describe('useLogout', () => {
  it('calls POST /core/auth/logout with the stored refresh token, then clears the session and navigates to /login', async () => {
    const user = userEvent.setup();
    useAuthStore.getState().setSession({
      user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
      accessToken: 'token',
      refreshToken: 'refresh-1',
      expiresAt: Date.now() + 3600_000,
    });
    renderApp();

    await user.click(screen.getByRole('button', { name: 'Log out' }));

    expect(mockLogout).toHaveBeenCalledWith('refresh-1');
    expect(useAuthStore.getState().status).toBe('unauthenticated');
    expect(sessionStorage.getItem('merp.v2.session')).toBeNull();
    expect(screen.getByText('Login page')).toBeTruthy();
  });

  it('still clears the session when the logout call fails (best-effort)', async () => {
    const user = userEvent.setup();
    mockLogout.mockRejectedValueOnce(new Error('Network request failed.'));
    useAuthStore.getState().setSession({
      user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
      accessToken: 'token',
      refreshToken: 'refresh-1',
      expiresAt: Date.now() + 3600_000,
    });
    renderApp();

    await user.click(screen.getByRole('button', { name: 'Log out' }));

    expect(mockLogout).toHaveBeenCalledWith('refresh-1');
    expect(useAuthStore.getState().status).toBe('unauthenticated');
    expect(sessionStorage.getItem('merp.v2.session')).toBeNull();
    expect(screen.getByText('Login page')).toBeTruthy();
  });
});
