import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import { Route, Routes } from 'react-router-dom';
import { useAuthStore, type Session } from '@/app/store/authStore';
import { renderWithProviders } from '@/test/render';
import { ProtectedRoute } from './ProtectedRoute';

const validSession: Session = {
  user: { id: 'user-1', role: 'Pharmacist', tenantId: 'tenant-1', patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

function renderSecret() {
  return renderWithProviders(
    <Routes>
      <Route path="/login" element={<div>Login page</div>} />
      <Route
        path="/secret"
        element={
          <ProtectedRoute>
            <div>Secret page</div>
          </ProtectedRoute>
        }
      />
    </Routes>,
    { route: '/secret' },
  );
}

beforeEach(() => {
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  vi.clearAllMocks();
});

describe('ProtectedRoute', () => {
  it('redirects to /login when logged out', async () => {
    renderSecret();
    expect(await screen.findByText('Login page')).toBeTruthy();
  });

  it('renders the protected content when logged in', async () => {
    useAuthStore.getState().setSession(validSession);
    renderSecret();
    expect(await screen.findByText('Secret page')).toBeTruthy();
  });

  it('redirects to /login when the token already expired', async () => {
    useAuthStore.getState().setSession({ ...validSession, expiresAt: Date.now() - 1000 });
    renderSecret();
    expect(await screen.findByText('Login page')).toBeTruthy();
  });
});
