import { useCallback } from 'react';
import { useNavigate } from 'react-router-dom';
import { useAuthStore } from '@/app/store/authStore';
import { authService } from '@/features/auth/api/authService';
import { queryClient } from '@/shared/api/queryClient';

/**
 * Ends the session everywhere: revokes the refresh token server-side
 * (POST /core/auth/logout, best-effort), then clears cached server data,
 * the store (which also clears sessionStorage) and navigates to /login.
 * The logout call never blocks the local sign-out: even if it fails, the
 * local session is still cleared (authService.logout never throws).
 * ProtectedRoute then redirects to /login.
 */
export function useLogout() {
  const navigate = useNavigate();
  return useCallback(() => {
    // Fire-and-forget: logout() itself never throws, but the local
    // sign-out must not depend on the network either.
    void authService.logout(useAuthStore.getState().refreshToken).catch(() => undefined);
    queryClient.clear();
    useAuthStore.getState().clearSession();
    navigate('/login', { replace: true });
  }, [navigate]);
}
