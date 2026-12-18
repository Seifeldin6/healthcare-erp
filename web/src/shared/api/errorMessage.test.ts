import { describe, expect, it } from 'vitest';
import i18n from '@/shared/i18n';
import { apiErrorMessage } from './errorMessage';
import { ApiError, parseRetryAfter } from './errors';
import { contractFixesLocale } from '@/shared/i18n/locales/modules/contractFixes';
import { refundCodesLocale } from '@/shared/i18n/locales/modules/refundCodes';

const t = i18n.t.bind(i18n);

describe('apiErrorMessage 429', () => {
  it('shows the generic wait message when there is no Retry-After', () => {
    expect(apiErrorMessage(new ApiError(429, 'Too many'), t)).toBe(refundCodesLocale.ar.rateLimited);
  });

  it('includes the seconds from Retry-After', () => {
    expect(apiErrorMessage(new ApiError(429, 'Too many', undefined, 15), t)).toBe(
      refundCodesLocale.ar.rateLimitedAfter.replace('{{seconds}}', '15'),
    );
  });
});

describe('apiErrorMessage contract codes', () => {
  it.each([
    ['SESSION_REVOKED', 401, contractFixesLocale.ar.session.revoked],
    ['FORBIDDEN', 403, contractFixesLocale.ar.errors.forbidden],
    ['CONCURRENCY_CONFLICT', 409, contractFixesLocale.ar.errors.concurrency],
    ['DEVICE_KEY_INVALID', 401, contractFixesLocale.ar.device.keyInvalid],
    ['UPLOAD_NOT_RECEIVED', 409, contractFixesLocale.ar.errors.uploadNotReceived],
    ['STORAGE_QUOTA_EXCEEDED', 409, contractFixesLocale.ar.errors.storageQuota],
  ])('%s maps to its own localized message, not the English backend text', (code, status, expected) => {
    expect(apiErrorMessage(new ApiError(status, 'English backend text', { code }), t)).toBe(expected);
  });
});

describe('parseRetryAfter', () => {
  it('reads delta-seconds and HTTP dates, ignores junk, caps at one hour', () => {
    const now = Date.parse('2026-12-10T09:00:00Z');
    expect(parseRetryAfter('30', now)).toBe(30);
    expect(parseRetryAfter('Thu, 10 Dec 2026 09:00:45 GMT', now)).toBe(45);
    expect(parseRetryAfter('soon', now)).toBeUndefined();
    expect(parseRetryAfter(null, now)).toBeUndefined();
    expect(parseRetryAfter('99999', now)).toBe(3600);
  });
});
