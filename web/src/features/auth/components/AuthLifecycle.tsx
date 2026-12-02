import { useEffect } from 'react';
import { useNavigate } from 'react-router-dom';
import { useAuthStore } from '@/app/store/authStore';
import { queryClient } from '@/shared/api/queryClient';

/** Largest delay setTimeout can hold. */
const MAX_TIMEOUT = 2_147_483_647;

/**
 * Mount once, inside the router (see RootLayout in routes.tsx — it needs
 * useNavigate). Two jobs:
 *
 * 1. On mount, drop a session whose token already expired while the tab was
 *    closed. The store rehydrates from sessionStorage at import time, so
 *    without this a refresh with an expired token would look logged-in.
 * 2. End the session the moment the JWT `exp` passes — by timer, and by
 *    re-checking when the tab becomes visible / focused again (timers are
 *    throttled in background tabs).
 *
 * There is no refresh on the backend (7-day JWT, no refresh/revoke), so
 * expiry means a full logout and the user logs in again.
 */
export function AuthLifecycle() {
  const navigate = useNavigate();
  const status = useAuthStore((s) => s.status);
  const expiresAt = useAuthStore((s) => s.expiresAt);

  useEffect(() => {
    if (status !== 'authenticated') return;
    const expire = () => {
      queryClient.clear();
      useAuthStore.getState().clearSession();
      navigate('/login', { replace: true });
    };
    const check = () => {
      if (expiresAt !== null && Date.now() >= expiresAt) expire();
    };
    // A stored session may already be expired (tab was closed past `exp`).
    check();
    if (expiresAt === null) return;
    const timer = window.setTimeout(check, Math.min(Math.max(expiresAt - Date.now(), 0), MAX_TIMEOUT));
    document.addEventListener('visibilitychange', check);
    window.addEventListener('focus', check);
    return () => {
      window.clearTimeout(timer);
      document.removeEventListener('visibilitychange', check);
      window.removeEventListener('focus', check);
    };
  }, [status, expiresAt, navigate]);

  return null;
}
