import { describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import {
  tenantSettingsApi,
  tenantSettingsErrorKey,
  type HospitalCenterResponse,
} from './tenantSettingsApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function center(overrides: Partial<HospitalCenterResponse> = {}): HospitalCenterResponse {
  return {
    id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    tenantId: 'tenant-1',
    name: 'Central Hospital',
    centerType: 'Hospital',
    address: '1 Main St',
    phone: '+201234567890',
    allowReceptionRescheduleOrSwap: false,
    isActive: true,
    departments: [
      { id: 'dep-1', hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', name: 'Cardiology', specialty: 'Cardiology', roomNumber: null, isActive: true },
    ],
    ...overrides,
  };
}

describe('tenantSettingsApi.listCenters', () => {
  it('fetches page 1 with pageSize 100 from the global hospitals list — there is no tenant settings GET', async () => {
    const page: PagedResult<HospitalCenterResponse> = {
      items: [center()],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 100,
      totalPages: 1,
    };
    mockApiFetch.mockResolvedValue(page);
    await expect(tenantSettingsApi.listCenters()).resolves.toEqual(page);
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/hospitals', {
      query: { pageNumber: 1, pageSize: 100 },
    });
  });
});

describe('tenantSettingsApi.updateSettings', () => {
  it('PATCHes the single-center body with the center id and the reason', async () => {
    const updated = center({ allowReceptionRescheduleOrSwap: true });
    mockApiFetch.mockResolvedValue(updated);
    await expect(
      tenantSettingsApi.updateSettings({
        allowReceptionRescheduleOrSwap: true,
        hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
        reason: 'Reception asked for it',
      }),
    ).resolves.toEqual(updated);
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/settings', {
      method: 'PATCH',
      body: {
        allowReceptionRescheduleOrSwap: true,
        hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
        reason: 'Reception asked for it',
      },
    });
  });

  it('PATCHes a null center id (all centers) with a null reason when none is given', async () => {
    const updated = center({ allowReceptionRescheduleOrSwap: false });
    mockApiFetch.mockResolvedValue(updated);
    await tenantSettingsApi.updateSettings({
      allowReceptionRescheduleOrSwap: false,
      hospitalCenterId: null,
      reason: null,
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/settings', {
      method: 'PATCH',
      body: {
        allowReceptionRescheduleOrSwap: false,
        hospitalCenterId: null,
        reason: null,
      },
    });
  });
});

describe('tenantSettingsErrorKey', () => {
  it('maps 404 to notFound, 403 to forbidden and 400 to validation', () => {
    expect(tenantSettingsErrorKey(new ApiError(404, 'Not found.'))).toBe(
      'tenant.settings.errors.notFound',
    );
    expect(tenantSettingsErrorKey(new ApiError(403, 'Forbidden.'))).toBe(
      'tenant.settings.errors.forbidden',
    );
    expect(
      tenantSettingsErrorKey(
        new ApiError(400, 'Validation failed.', { code: 'VALIDATION_ERROR' }),
      ),
    ).toBe('tenant.settings.errors.validation');
  });

  it('returns null for unmapped errors (401 session expiry, unknown codes) so the raw message is shown', () => {
    expect(tenantSettingsErrorKey(new ApiError(401, 'Session expired.'))).toBeNull();
    expect(tenantSettingsErrorKey(new Error('boom'))).toBeNull();
  });
});
