import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { entitlementsService } from './entitlementsService';
import { apiFetch } from '@/shared/api/client';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

describe('entitlementsService', () => {
  it('loads entitlements from the backend and normalizes the module name', async () => {
    mockApiFetch.mockResolvedValue({
      tenant: { id: 'tenant-1', name: 'Example Clinic' },
      planName: 'Enterprise',
      subscriptionStatus: 'active',
      modules: ['TelePharmacy'],
      permissions: ['consultation.case.view', 'consultation.case.manage'],
    });

    const entitlements = await entitlementsService.get();

    expect(mockApiFetch).toHaveBeenCalledWith('/core/access/me/entitlements');
    expect(entitlements).toEqual({
      tenant: { id: 'tenant-1', name: 'Example Clinic' },
      planName: 'Enterprise',
      subscriptionStatus: 'active',
      modules: ['consultation'],
      permissions: ['consultation.case.view', 'consultation.case.manage'],
    });
  });

  it('propagates backend errors instead of fabricating fallback entitlements', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Internal Server Error'));

    await expect(entitlementsService.get()).rejects.toBeInstanceOf(ApiError);
  });
});
