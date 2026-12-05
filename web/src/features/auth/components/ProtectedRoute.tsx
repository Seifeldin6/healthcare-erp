import type { ReactNode } from 'react';
import { Navigate, useLocation } from 'react-router-dom';
import { useAuthStore } from '@/app/store/authStore';

/**
 * Route guard (Step 3 will apply it to the consoles; it is written and
 * tested now so Step 3 just uses it). Redirects to /login, remembering
 * where the user was headed so useLogin can send them back after login.
 *
 * An expired token counts as logged out even if the store still says
 * "authenticated" (AuthLifecycle clears it, but the guard never renders
 * protected content on an expired token in between).
 *
 * This is UX only — never a security boundary. Real authorization is
 * enforced by the backend on every request.
 */
export function ProtectedRoute({ children }: { children: ReactNode }) {
  const location = useLocation();
  const status = useAuthStore((s) => s.status);
  const expiresAt = useAuthStore((s) => s.expiresAt);

  const expired = expiresAt !== null && Date.now() >= expiresAt;
  if (status !== 'authenticated' || expired) {
    return <Navigate to="/login" state={{ from: location }} replace />;
  }
  return <>{children}</>;
}
