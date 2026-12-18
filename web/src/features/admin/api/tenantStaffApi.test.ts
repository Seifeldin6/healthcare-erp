import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import {
  TENANT_STAFF_ROLES,
  tenantStaffApi,
  type CreateTenantStaffRequest,
  type TenantStaffResponse,
} from './tenantStaffApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const staff: TenantStaffResponse = {
  id: '11111111-1111-1111-1111-111111111111',
  tenantId: '22222222-2222-2222-2222-222222222222',
  email: 'doctor@example.com',
  phoneNumber: '+201234567890',
  fullName: 'Dr. Staff Member',
  role: 'Doctor',
  isActive: true,
  createdAtUtc: '2026-12-09T08:00:00Z',
};

const request: CreateTenantStaffRequest = {
  email: 'doctor@example.com',
  phoneNumber: '+201234567890',
  password: 'secret123',
  fullName: 'Dr. Staff Member',
  role: 'Doctor',
  reason: null,
};

beforeEach(() => {
  vi.clearAllMocks();
});

describe('tenant staff roles (repo backend 679a664)', () => {
  it('lists only the three roles a TenantAdmin may provision', () => {
    expect(TENANT_STAFF_ROLES).toEqual(['Doctor', 'Reception', 'Nurse']);
  });
});

describe('tenantStaffApi.listTenantStaff', () => {
  it('GETs /tenant/staff with pageNumber/pageSize and returns the page', async () => {
    const page = { items: [staff], totalCount: 1, pageNumber: 2, pageSize: 20, totalPages: 1 };
    mockApiFetch.mockResolvedValue(page);
    const result = await tenantStaffApi.listTenantStaff({ pageNumber: 2, pageSize: 20 });
    expect(result).toBe(page);
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/staff', {
      query: { pageNumber: 2, pageSize: 20 },
    });
  });

  it('defaults to page 1, size 20 and clamps pageNumber below 1 and pageSize above 50', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await tenantStaffApi.listTenantStaff({ pageNumber: 0, pageSize: 200 });
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/staff', {
      query: { pageNumber: 1, pageSize: 50 },
    });
    await tenantStaffApi.listTenantStaff();
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/staff', {
      query: { pageNumber: 1, pageSize: 20 },
    });
  });

  it('sends the role + isActive filters only when set (server-side filters)', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 });
    await tenantStaffApi.listTenantStaff({ role: 'Nurse', isActive: false });
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/staff', {
      query: { pageNumber: 1, pageSize: 20, role: 'Nurse', isActive: false },
    });
    await tenantStaffApi.listTenantStaff({ role: 'Doctor' });
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/staff', {
      query: { pageNumber: 1, pageSize: 20, role: 'Doctor' },
    });
  });

  it('a 403 (no tenant context — e.g. a SuperAdmin) propagates as-is', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(403, 'Tenant context is missing for this account.', {
        code: 'FORBIDDEN',
        message: 'Tenant context is missing for this account.',
      }),
    );
    await expect(tenantStaffApi.listTenantStaff()).rejects.toMatchObject({
      status: 403,
      code: 'FORBIDDEN',
    });
  });
});

describe('tenantStaffApi.createTenantStaff', () => {
  it('POSTs to /tenant/staff and returns the 201 TenantStaffResponse', async () => {
    mockApiFetch.mockResolvedValue(staff);
    const result = await tenantStaffApi.createTenantStaff(request);
    expect(result).toBe(staff);
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/staff', {
      method: 'POST',
      body: request,
    });
  });

  it('a 409 EMAIL_ALREADY_EXISTS propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'This email address is already registered.', {
        code: 'EMAIL_ALREADY_EXISTS',
        message: 'This email address is already registered.',
      }),
    );
    await expect(tenantStaffApi.createTenantStaff(request)).rejects.toMatchObject({
      status: 409,
      code: 'EMAIL_ALREADY_EXISTS',
    });
  });

  it('a 409 PHONE_ALREADY_EXISTS propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'This phone number is already registered.', {
        code: 'PHONE_ALREADY_EXISTS',
        message: 'This phone number is already registered.',
      }),
    );
    await expect(tenantStaffApi.createTenantStaff(request)).rejects.toMatchObject({
      status: 409,
      code: 'PHONE_ALREADY_EXISTS',
    });
  });

  it('a 400 VALIDATION_ERROR propagates as-is', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(400, 'Email, phone number, password, and full name are required.', {
        code: 'VALIDATION_ERROR',
        message: 'Email, phone number, password, and full name are required.',
      }),
    );
    await expect(tenantStaffApi.createTenantStaff(request)).rejects.toMatchObject({
      status: 400,
      code: 'VALIDATION_ERROR',
    });
  });
});

describe('tenantStaffApi.updateTenantStaffStatus', () => {
  it('PATCHes /tenant/staff/{userId}/status with isActive + reason and returns the updated staff', async () => {
    const deactivated = { ...staff, isActive: false };
    mockApiFetch.mockResolvedValue(deactivated);
    const result = await tenantStaffApi.updateTenantStaffStatus(staff.id, {
      isActive: false,
      reason: 'Left the organization',
    });
    expect(result).toBe(deactivated);
    expect(mockApiFetch).toHaveBeenCalledWith(`/tenant/staff/${staff.id}/status`, {
      method: 'PATCH',
      body: { isActive: false, reason: 'Left the organization' },
    });
  });

  it('a 404 USER_NOT_FOUND propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(404, 'Staff user could not be found.', {
        code: 'USER_NOT_FOUND',
        message: 'Staff user could not be found.',
      }),
    );
    await expect(
      tenantStaffApi.updateTenantStaffStatus(staff.id, { isActive: false, reason: null }),
    ).rejects.toMatchObject({ status: 404, code: 'USER_NOT_FOUND' });
  });

  it('a 403 FORBIDDEN (cross-tenant or privileged role) propagates as-is', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(403, 'You do not have permission to modify this user.', {
        code: 'FORBIDDEN',
        message: 'You do not have permission to modify this user.',
      }),
    );
    await expect(
      tenantStaffApi.updateTenantStaffStatus(staff.id, { isActive: false, reason: null }),
    ).rejects.toMatchObject({ status: 403, code: 'FORBIDDEN' });
  });
});
