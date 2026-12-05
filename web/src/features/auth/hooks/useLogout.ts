import { useCallback } from 'react';
import { useNavigate } from 'react-router-dom';
import { useAuthStore } from '@/app/store/authStore';
import { queryClient } from '@/shared/api/queryClient';

/**
 * Ends the session everywhere: cached server data, then the store (which
 * also clears sessionStorage). There is no backend logout endpoint, so this
 * is local-only — the JWT stays valid server-side until it expires
 * (API_CONTRACT.md §2.2). ProtectedRoute then redirects to /login.
 */
export function useLogout() {
  const navigate = useNavigate();
  return useCallback(() => {
    queryClient.clear();
    useAuthStore.getState().clearSession();
    navigate('/login', { replace: true });
  }, [navigate]);
}
