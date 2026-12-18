import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import { adminDashboardApi, type AdminDashboardResponse } from './adminDashboardApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const dashboard: AdminDashboardResponse = {
  tenants: { total: 5, active: 3, pending: 1, suspended: 0, expired: 1, expiringWithin30Days: 2 },
  consultants: { total: 12, active: 9, pending: 2, suspended: 1, expired: 0, expiringWithin30Days: 1 },
  activeUsers: {
    totalActive: 40,
    superAdmins: 2,
    tenantAdmins: 5,
    doctors: 10,
    receptionists: 6,
    nurses: 8,
    consultants: 9,
    patients: 0,
  },
  generatedAtUtc: '2026-12-09T01:00:00Z',
};

beforeEach(() => {
  vi.clearAllMocks();
});

describe('adminDashboardApi.getDashboard', () => {
  it('GETs /admin/dashboard with no body/query and returns the snapshot', async () => {
    mockApiFetch.mockResolvedValue(dashboard);
    const result = await adminDashboardApi.getDashboard();
    expect(result).toBe(dashboard);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/dashboard');
    expect(mockApiFetch).toHaveBeenCalledTimes(1);
  });

  it('returns all three groups with the backend field names (camelCase)', async () => {
    mockApiFetch.mockResolvedValue(dashboard);
    const result = await adminDashboardApi.getDashboard();
    expect(result.tenants).toEqual({
      total: 5,
      active: 3,
      pending: 1,
      suspended: 0,
      expired: 1,
      expiringWithin30Days: 2,
    });
    expect(result.consultants.total).toBe(12);
    expect(result.activeUsers).toEqual({
      totalActive: 40,
      superAdmins: 2,
      tenantAdmins: 5,
      doctors: 10,
      receptionists: 6,
      nurses: 8,
      consultants: 9,
      patients: 0,
    });
    expect(result.generatedAtUtc).toBe('2026-12-09T01:00:00Z');
  });

  it('a 403 (not a SuperAdmin) propagates as-is — the page shows the error state, it never swallows it', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(403, 'Forbidden.'));
    await expect(adminDashboardApi.getDashboard()).rejects.toMatchObject({ status: 403 });
  });
});
