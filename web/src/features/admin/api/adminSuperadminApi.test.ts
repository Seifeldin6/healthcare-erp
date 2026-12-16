import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import {
  adminSuperadminApi,
  resolveSuperadminListQuery,
  type AdminUserResponse,
  type CreateSuperadminRequest,
} from './adminSuperadminApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function superadmin(overrides: Partial<AdminUserResponse> = {}): AdminUserResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    tenantId: null,
    email: 'admin@example.com',
    phoneNumber: '+201234567890',
    fullName: 'First Admin',
    role: 'SuperAdmin',
    isActive: true,
    createdAtUtc: '2026-12-08T20:00:00Z',
    ...overrides,
  };
}

const request: CreateSuperadminRequest = {
  email: 'new.admin@example.com',
  phoneNumber: '+201112223334',
  password: 'secret123',
  fullName: 'New Admin',
  reason: 'Second admin for the platform',
};

beforeEach(() => {
  vi.clearAllMocks();
});

describe('resolveSuperadminListQuery', () => {
  it('defaults to page 1, size 20 and clamps pageNumber below 1 and pageSize above 50', () => {
    expect(resolveSuperadminListQuery()).toEqual({ pageNumber: 1, pageSize: 20 });
    expect(resolveSuperadminListQuery({ pageNumber: 0, pageSize: 200 })).toEqual({
      pageNumber: 1,
      pageSize: 50,
    });
    expect(resolveSuperadminListQuery({ pageNumber: 2, pageSize: 10 })).toEqual({
      pageNumber: 2,
      pageSize: 10,
    });
  });
});

describe('adminSuperadminApi.listSuperadmins', () => {
  it('GETs /admin/superadmins with pageNumber/pageSize and returns the page', async () => {
    const page = { items: [superadmin()], totalCount: 1, pageNumber: 2, pageSize: 20, totalPages: 1 };
    mockApiFetch.mockResolvedValue(page);
    const result = await adminSuperadminApi.listSuperadmins({ pageNumber: 2, pageSize: 20 });
    expect(result).toBe(page);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/superadmins', {
      query: { pageNumber: 2, pageSize: 20 },
    });
  });

  it('defaults to page 1, size 20', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 });
    await adminSuperadminApi.listSuperadmins();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/superadmins', {
      query: { pageNumber: 1, pageSize: 20 },
    });
  });

  it('an error propagates as-is (the page shows the error state, it never swallows it)', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Server error.'));
    await expect(adminSuperadminApi.listSuperadmins()).rejects.toMatchObject({ status: 500 });
  });
});

describe('adminSuperadminApi.createSuperadmin', () => {
  it('POSTs to /admin/superadmins and returns the 201 AdminUserResponse', async () => {
    const created = superadmin({ id: '22222222-2222-2222-2222-222222222222', ...request, tenantId: null });
    mockApiFetch.mockResolvedValue(created);
    const result = await adminSuperadminApi.createSuperadmin(request);
    expect(result).toBe(created);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/superadmins', {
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
    await expect(adminSuperadminApi.createSuperadmin(request)).rejects.toMatchObject({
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
    await expect(adminSuperadminApi.createSuperadmin(request)).rejects.toMatchObject({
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
    await expect(adminSuperadminApi.createSuperadmin(request)).rejects.toMatchObject({
      status: 400,
      code: 'VALIDATION_ERROR',
    });
  });
});

describe('adminSuperadminApi.updateSuperadminStatus', () => {
  it('PATCHes /admin/superadmins/{id}/status with isActive and returns the updated user', async () => {
    const updated = superadmin({ isActive: false });
    mockApiFetch.mockResolvedValue(updated);
    const result = await adminSuperadminApi.updateSuperadminStatus(updated.id, {
      isActive: false,
      reason: null,
    });
    expect(result).toBe(updated);
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/superadmins/${updated.id}/status`, {
      method: 'PATCH',
      body: { isActive: false, reason: null },
    });
  });

  it('a 404 USER_NOT_FOUND propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(404, 'SuperAdmin account could not be found.', {
        code: 'USER_NOT_FOUND',
        message: 'SuperAdmin account could not be found.',
      }),
    );
    await expect(
      adminSuperadminApi.updateSuperadminStatus('11111111-1111-1111-1111-111111111111', {
        isActive: false,
        reason: null,
      }),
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
      adminSuperadminApi.updateSuperadminStatus('11111111-1111-1111-1111-111111111111', {
        isActive: false,
        reason: null,
      }),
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
      adminSuperadminApi.updateSuperadminStatus('11111111-1111-1111-1111-111111111111', {
        isActive: false,
        reason: null,
      }),
    ).rejects.toMatchObject({ status: 409, code: 'LAST_SUPERADMIN_PROTECTED' });
  });
});
