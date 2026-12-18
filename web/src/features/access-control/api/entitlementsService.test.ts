import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { entitlementsService } from './entitlementsService';
import { apiFetch } from '@/shared/api/client';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

describe('entitlementsService', () => {
  it('loads /core/me and normalizes module access', async () => {
    mockApiFetch.mockResolvedValue({
      userId: 'u1',
      role: 'ClinicAdmin',
      fullName: 'Dr Test',
      tenantId: 'tenant-1',
      tenantName: 'Example Clinic',
      modules: [{ name: 'Consultations', access: 'Enabled' }],
    });

    const entitlements = await entitlementsService.get();

    expect(mockApiFetch).toHaveBeenCalledWith('/core/me');
    expect(entitlements.tenant).toEqual({ id: 'tenant-1', name: 'Example Clinic' });
    expect(entitlements.modules).toEqual(['consultation']);
    expect(entitlements.moduleAccess?.inpatient).toBe('NotEnabled');
  });

  it('propagates backend errors (no fallback, including 404)', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Internal Server Error'));
    await expect(entitlementsService.get()).rejects.toBeInstanceOf(ApiError);

    mockApiFetch.mockRejectedValue(new ApiError(404, 'Not Found'));
    await expect(entitlementsService.get()).rejects.toBeInstanceOf(ApiError);
  });
});
