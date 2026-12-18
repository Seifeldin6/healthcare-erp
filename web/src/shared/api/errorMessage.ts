import type { TFunction } from 'i18next';
import { ApiError } from './errors';

/**
 * Localized message for any API failure. The backend error contract is
 * `{ success, statusCode, code, message, errors, traceId }` and clients must
 * branch on `code`, never on `message` (API_Integration_Guide §3.2). Order:
 * 1. a feature-specific map (`code` → i18n key) passed by the caller;
 * 2. the shared platform codes below;
 * 3. the backend's own (English) `message` — always concise and safe;
 * 4. a generic fallback by HTTP status.
 */
const SHARED_CODES: Record<string, string> = {
  SUBSCRIPTION_INACTIVE: 'ui.errors.subscriptionInactive',
  MODULE_NOT_ENABLED: 'ui.errors.moduleNotEnabled',
  LEGAL_ACCEPTANCE_REQUIRED: 'ui.errors.legalRequired',
  CONSENT_REQUIRED: 'ui.errors.consentRequired',
  CONCURRENCY_CONFLICT: 'contractFixes.errors.concurrency',
  INVALID_STATUS_TRANSITION: 'ui.errors.invalidTransition',
  DUPLICATE_RESOURCE: 'ui.errors.duplicate',
  IDEMPOTENCY_KEY_IN_PROGRESS: 'ui.errors.inProgress',
  SESSION_EXPIRED: 'errors.unauthorized',
  SESSION_REVOKED: 'contractFixes.session.revoked',
  INVALID_REFRESH_TOKEN: 'contractFixes.session.revoked',
  ACCOUNT_DEACTIVATED: 'contractFixes.session.deactivated',
  TENANT_DEACTIVATED: 'contractFixes.session.deactivated',
  FORBIDDEN: 'contractFixes.errors.forbidden',
  DEVICE_KEY_INVALID: 'contractFixes.device.keyInvalid',
  DEVICE_REVOKED: 'contractFixes.errors.deviceRevoked',
  DEVICE_TENANT_MISMATCH: 'contractFixes.device.tenantMismatch',
  DEVICE_NOT_FOR_SIGN_IN: 'contractFixes.device.notForSignIn',
  BRANCH_SWITCH_NOT_ALLOWED: 'contractFixes.errors.branchSwitchNotAllowed',
  BRANCH_NOT_FOUND: 'contractFixes.errors.branchNotFound',
  MODULE_DEPENDENCY_MISSING: 'contractFixes.errors.moduleDependencyMissing',
  MODULE_NOT_AVAILABLE: 'contractFixes.errors.moduleNotAvailable',
  LEGAL_VERSION_OUTDATED: 'contractFixes.errors.legalVersionOutdated',
  UPLOAD_NOT_RECEIVED: 'contractFixes.errors.uploadNotReceived',
  UPLOAD_EXPIRED: 'contractFixes.errors.uploadExpired',
  FILE_TOO_LARGE: 'contractFixes.errors.fileTooLarge',
  INVALID_FILE_TYPE: 'contractFixes.errors.invalidFileType',
  STORAGE_QUOTA_EXCEEDED: 'contractFixes.errors.storageQuota',
  ATTACHMENT_QUOTA_EXCEEDED: 'contractFixes.errors.storageQuota',
  ATTACHMENT_NOT_READY: 'contractFixes.errors.attachmentNotReady',
  IDEMPOTENCY_KEY_INVALID: 'contractFixes.errors.idempotencyInvalid',
  API_VERSION_UNSUPPORTED: 'contractFixes.errors.apiVersion',
  TOO_MANY_REQUESTS: 'errors.tooManyRequests',
  BRANCH_REQUIRED: 'ui.errors.branchRequired',
};

export function apiErrorMessage(
  error: unknown,
  t: TFunction,
  featureCodes: Record<string, string> = {},
): string {
  if (error instanceof ApiError) {
    const code = error.code ?? '';
    if (featureCodes[code]) return t(featureCodes[code]);
    // Per-tenant rate limit: friendly generic wait message; never retried automatically.
    if (error.status === 429) {
      return error.retryAfterSeconds
        ? t('refundCodes.rateLimitedAfter', { seconds: error.retryAfterSeconds })
        : t('refundCodes.rateLimited');
    }
    if (SHARED_CODES[code]) return t(SHARED_CODES[code]);
    if (error.status === 0) return t('errors.network');
    if (error.problem?.message) return error.problem.message;
    if (error.status === 403) return t('ui.errors.forbidden');
    if (error.status === 404) return t('ui.errors.notFound');
    return t('errors.generic');
  }
  return error instanceof Error && error.message ? error.message : t('errors.generic');
}

/** Field errors from a 400 VALIDATION_ERROR (`errors` maps camelCase paths to messages). */
export function fieldErrors(error: unknown): Record<string, string> {
  if (!(error instanceof ApiError) || !error.problem?.errors) return {};
  const out: Record<string, string> = {};
  for (const [k, v] of Object.entries(error.problem.errors)) if (v?.[0]) out[k] = v[0];
  return out;
}
