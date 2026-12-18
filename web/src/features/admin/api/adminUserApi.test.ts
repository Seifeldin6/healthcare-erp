import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import {
  ADMIN_USER_ROLES,
  adminUserApi,
  type AdminUserResponse,
  type CreateAdminUserRequest,
  type UpdateAdminUserStatusRequest,
} from './adminUserApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const created: AdminUserResponse = {
  id: '33333333-3333-3333-3333-333333333333',
  tenantId: '11111111-1111-1111-1111-111111111111',
  email: 'doctor@hospital.example',
  phoneNumber: '+201234567890',
  fullName: 'Dr. Staff User',
  role: 'Doctor',
  isActive: true,
  createdAtUtc: '2026-12-09T00:00:00Z',
};

const createRequest: CreateAdminUserRequest = {
  tenantId: '11111111-1111-1111-1111-111111111111',
  email: 'doctor@hospital.example',
  phoneNumber: '+201234567890',
  password: 'secret123',
  fullName: 'Dr. Staff User',
  role: 'Doctor',
  reason: 'New doctor onboarding',
};

const statusRequest: UpdateAdminUserStatusRequest = {
  isActive: false,
  reason: 'Left the hospital',
};

beforeEach(() => {
  vi.clearAllMocks();
});

describe('admin user roles (repo backend 679a664)', () => {
  it('lists the four roles CreateStaffUser accepts', () => {
    expect(ADMIN_USER_ROLES).toEqual(['TenantAdmin', 'Doctor', 'Reception', 'Nurse']);
  });
});

describe('adminUserApi.createUser', () => {
  it('POSTs to /admin/users and returns the 201 AdminUserResponse', async () => {
    mockApiFetch.mockResolvedValue(created);
    const result = await adminUserApi.createUser(createRequest);
    expect(result).toBe(created);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/users', {
      method: 'POST',
      body: createRequest,
    });
  });

  it('a 404 TENANT_NOT_FOUND propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(404, 'Tenant could not be found.', {
        code: 'TENANT_NOT_FOUND',
        message: 'Tenant could not be found.',
      }),
    );
    await expect(adminUserApi.createUser(createRequest)).rejects.toMatchObject({
      status: 404,
      code: 'TENANT_NOT_FOUND',
    });
  });

  it('a 409 EMAIL_ALREADY_EXISTS propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'This email address is already registered.', {
        code: 'EMAIL_ALREADY_EXISTS',
        message: 'This email address is already registered.',
      }),
    );
    await expect(adminUserApi.createUser(createRequest)).rejects.toMatchObject({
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
    await expect(adminUserApi.createUser(createRequest)).rejects.toMatchObject({
      status: 409,
      code: 'PHONE_ALREADY_EXISTS',
    });
  });

  it('a 400 VALIDATION_ERROR propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(400, 'Email, phone number, password, and full name are required.', {
        code: 'VALIDATION_ERROR',
        message: 'Email, phone number, password, and full name are required.',
      }),
    );
    await expect(adminUserApi.createUser(createRequest)).rejects.toMatchObject({
      status: 400,
      code: 'VALIDATION_ERROR',
    });
  });
});

describe('adminUserApi.updateUserStatus', () => {
  it('PATCHes /admin/users/{id}/status and returns the 200 AdminUserResponse', async () => {
    const deactivated = { ...created, isActive: false };
    mockApiFetch.mockResolvedValue(deactivated);
    const result = await adminUserApi.updateUserStatus(
      '33333333-3333-3333-3333-333333333333',
      statusRequest,
    );
    expect(result).toBe(deactivated);
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/admin/users/33333333-3333-3333-3333-333333333333/status',
      { method: 'PATCH', body: statusRequest },
    );
  });

  it('a 404 USER_NOT_FOUND propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(404, 'User account could not be found.', {
        code: 'USER_NOT_FOUND',
        message: 'User account could not be found.',
      }),
    );
    await expect(
      adminUserApi.updateUserStatus('33333333-3333-3333-3333-333333333333', statusRequest),
    ).rejects.toMatchObject({ status: 404, code: 'USER_NOT_FOUND' });
  });

  it('a 409 CANNOT_DEACTIVATE_SELF propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'You cannot deactivate your own SuperAdmin account.', {
        code: 'CANNOT_DEACTIVATE_SELF',
        message: 'You cannot deactivate your own SuperAdmin account.',
      }),
    );
    await expect(
      adminUserApi.updateUserStatus('33333333-3333-3333-3333-333333333333', statusRequest),
    ).rejects.toMatchObject({ status: 409, code: 'CANNOT_DEACTIVATE_SELF' });
  });

  it('a 409 LAST_SUPERADMIN_PROTECTED propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'Cannot deactivate the last remaining active SuperAdmin account.', {
        code: 'LAST_SUPERADMIN_PROTECTED',
        message: 'Cannot deactivate the last remaining active SuperAdmin account.',
      }),
    );
    await expect(
      adminUserApi.updateUserStatus('33333333-3333-3333-3333-333333333333', statusRequest),
    ).rejects.toMatchObject({ status: 409, code: 'LAST_SUPERADMIN_PROTECTED' });
  });
});
