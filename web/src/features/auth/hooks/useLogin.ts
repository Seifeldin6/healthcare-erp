import { useMutation } from '@tanstack/react-query';
import { useLocation, useNavigate } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { useAuthStore } from '@/app/store/authStore';
import { ApiError } from '@/shared/api/errors';
import { clearSessionNotice } from '@/shared/api/sessionNotice';
import { clearDeviceKey, DEAD_DEVICE_KEY_CODES } from '@/shared/api/deviceKey';
import { useToast } from '@/shared/components/toastContext';
import {
  AccountInactiveError,
  InvalidCredentialsError,
  PatientNotAllowedError,
  authService,
  type LoginInput,
} from '../api/authService';

/**
 * Map a login failure to the i18n key the form shows inline.
 *
 * Two sources disagree about the error shape, so this maps BOTH (see
 * BACKEND_FIXES.md #13 — unresolved, verify live against a real 401):
 * - API_CONTRACT.md §4.5 (from the .cs source): errors are `{ message }`
 *   only, and 401/403 have NO body — the HTTP status is the only signal.
 * - API_Integration_Guide.md §7: every error carries a standardized
 *   envelope `{ success, statusCode, code, message, errors, traceId }`.
 *
 * Rule: a `code` wins when present (it is more specific); otherwise fall
 * back to the HTTP status. `code` is read from ApiError.code, which the
 * client fills from the response body when the field exists.
 */
export function loginErrorKey(error: unknown): string {
  if (error instanceof InvalidCredentialsError) return 'auth.login.invalidCredentials';
  if (error instanceof AccountInactiveError) return 'auth.login.accountInactive';
  if (error instanceof PatientNotAllowedError) return 'auth.login.staffOnly';
  if (error instanceof ApiError) {
    switch (error.code) {
      case 'INVALID_CREDENTIALS':
        return 'auth.login.invalidCredentials';
      case 'SESSION_EXPIRED':
        return 'errors.unauthorized';
      case 'DEVICE_KEY_INVALID':
        return 'contractFixes.device.keyInvalid';
      case 'DEVICE_REVOKED':
        return 'contractFixes.device.revoked';
      case 'DEVICE_TENANT_MISMATCH':
        return 'contractFixes.device.tenantMismatch';
      case 'DEVICE_NOT_FOR_SIGN_IN':
        return 'contractFixes.device.notForSignIn';
      case 'TENANT_DEACTIVATED':
        return 'contractFixes.session.deactivated';
      case 'FORBIDDEN':
      case 'ACCOUNT_DEACTIVATED':
        // In the login flow a 403 has exactly one meaning per the contract:
        // the account exists but IsActive == false.
        return 'auth.login.accountInactive';
      case 'TOO_MANY_REQUESTS':
        // Auth rate limit (10 req/60s per IP): a friendly wait message,
        // not a generic error.
        return 'errors.tooManyRequests';
      case 'VALIDATION_ERROR':
        return 'errors.generic';
      default:
        break;
    }
    if (error.status === 0) return 'errors.network';
    if (error.status === 401) return 'auth.login.invalidCredentials';
    if (error.status === 403) return 'auth.login.accountInactive';
    if (error.status === 429) return 'errors.tooManyRequests';
  }
  return 'errors.generic';
}

export function useLogin() {
  const navigate = useNavigate();
  const location = useLocation();
  const { notify } = useToast();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: (input: LoginInput) => authService.login(input),
    onSuccess: (session) => {
      // Navigate FIRST, then store the session, so the post-login render
      // already happens at the destination (the /login loader bounces an
      // authenticated user home, and storing first could let that bounce
      // fire before the `from` navigation lands).
      // Staff-only console: everyone lands on /app (the dashboard is
      // pharmacist-only, other staff roles see their own denial there
      // until Step 9 gives them a home). An explicit `from` still wins.
      const from =
        (location.state as { from?: { pathname?: string } } | null)?.from?.pathname ?? '/app';
      clearSessionNotice();
      navigate(from, { replace: true });
      useAuthStore.getState().setSession(session);
    },
    onError: (error) => {
      // A stored device key the backend rejects can never work: forget it so the next sign-in goes through.
      if (error instanceof ApiError && error.code && DEAD_DEVICE_KEY_CODES.has(error.code)) clearDeviceKey();
      notify(t(loginErrorKey(error)), 'error');
    },
  });
}
