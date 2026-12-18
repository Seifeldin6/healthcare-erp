import { useEffect, useRef } from 'react';
import { setSessionNotice } from '@/shared/api/sessionNotice';
import { useNavigate } from 'react-router-dom';
import { useAuthStore } from '@/app/store/authStore';
import { attemptRefresh } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { queryClient } from '@/shared/api/queryClient';

/** Largest delay setTimeout can hold. */
const MAX_TIMEOUT = 2_147_483_647;

/**
 * Refresh this long before the access token expires. Access tokens live
 * 15 minutes (API_Integration_Guide §1.3), so waiting for the exact expiry
 * would let in-flight requests fail with 401 first.
 */
const REFRESH_LEAD_MS = 60_000;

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
 * Expiry no longer means an instant logout: when a refresh token is
 * stored, the lifecycle tries `POST /core/auth/refresh` once first (the
 * rotating token gives a fresh 7-day JWT). Only when there is no refresh
 * token, or the refresh is rejected (401 INVALID_REFRESH_TOKEN / 403
 * ACCOUNT_DEACTIVATED), does the session end and the user go to /login.
 * A refresh in flight is never started twice (the visibility/focus
 * re-checks can fire while one is running).
 */
export function AuthLifecycle() {
  const navigate = useNavigate();
  const status = useAuthStore((s) => s.status);
  const expiresAt = useAuthStore((s) => s.expiresAt);
  const refreshingRef = useRef(false);

  useEffect(() => {
    if (status !== 'authenticated') return;
    const expire = () => {
      setSessionNotice('expired');
      queryClient.clear();
      useAuthStore.getState().clearSession();
      navigate('/login', { replace: true });
    };
    const tryRefreshOrExpire = async () => {
      if (refreshingRef.current) return;
      if (useAuthStore.getState().refreshToken === null) {
        expire();
        return;
      }
      refreshingRef.current = true;
      try {
        // The SAME single-flight refresh the HTTP client uses: a rotated
        // refresh token is single use, so two parallel refreshes would make
        // one of them fail (and log the user out) — serialize them.
        const session = await attemptRefresh();
        // attemptRefresh already stored the new tokens (same user, so the
        // query cache is kept; the new expiresAt re-arms this effect).
        if (!session) expire();
      } catch (error) {
        // 429: rate limited — keep the session and try again on the next check.
        if (!(error instanceof ApiError && error.status === 429)) expire();
      } finally {
        refreshingRef.current = false;
      }
    };
    const check = () => {
      if (expiresAt !== null && Date.now() >= expiresAt - REFRESH_LEAD_MS) void tryRefreshOrExpire();
    };
    // A stored session may already be expired (tab was closed past `exp`).
    check();
    if (expiresAt === null) return;
    const timer = window.setTimeout(check, Math.min(Math.max(expiresAt - REFRESH_LEAD_MS - Date.now(), 0), MAX_TIMEOUT));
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
