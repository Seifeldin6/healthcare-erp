import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import {
  ADMIN_SUBSCRIPTION_STATUSES,
  CONSULTANT_ACCOUNT_STATUSES,
  adminConsultantApi,
  consultantAccountStatusOf,
  type ProvisionConsultantRequest,
} from './adminConsultantApi';
import type { ConsultantResponse } from '@/features/consultation/api/consultantApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const request: ProvisionConsultantRequest = {
  email: 'new.consultant@example.com',
  phoneNumber: '+201234567890',
  password: 'secret123',
  fullName: 'Dr. New Consultant',
  syndicateLicenseNumber: 'LIC-2026-001',
  specialization: 'Cardiology',
  consultationFee: 200,
  subscriptionStatus: 'Active',
  subscriptionExpiresAtUtc: '2027-12-08T00:00:00.000Z',
  bio: 'Cardiologist.',
  licenseDocumentUrl: 'https://example.com/license.pdf',
  tenantId: null,
  autoApprove: true,
  reason: 'New hire',
  commissionPercent: 20,
};

const created: ConsultantResponse = {
  id: '77777777-7777-7777-7777-777777777777',
  userId: '88888888-8888-8888-8888-888888888888',
  tenantId: null,
  syndicateLicenseNumber: 'LIC-2026-001',
  issuingAuthority: null,
  licenseDocumentUrl: 'https://example.com/license.pdf',
  verificationStatus: 'Approved',
  specialization: 'Cardiology',
  subscriptionStatus: 'Active',
  subscriptionExpiresAtUtc: '2027-12-08T00:00:00.000Z',
  bio: 'Cardiologist.',
  consultationFee: 200,
  isAvailableForRequests: true,
  verifiedAtUtc: '2026-12-08T20:00:00Z',
  fullName: 'Dr. New Consultant',
};

beforeEach(() => {
  vi.clearAllMocks();
});

describe('admin subscription statuses (repo backend 679a664)', () => {
  it('lists the four SubscriptionStatus values', () => {
    expect(ADMIN_SUBSCRIPTION_STATUSES).toEqual(['Pending', 'Active', 'Suspended', 'Expired']);
  });
});

describe('consultant account status (ConsultantAccountStatus.cs)', () => {
  it('has exactly Active and Suspended', () => {
    expect(CONSULTANT_ACCOUNT_STATUSES).toEqual(['Active', 'Suspended']);
  });

  it('reads accountStatus, falling back to the legacy field the backend fills with the same value', () => {
    expect(consultantAccountStatusOf({ ...created, accountStatus: 'Suspended' })).toBe('Suspended');
    expect(consultantAccountStatusOf({ ...created, subscriptionStatus: 'Suspended' })).toBe('Suspended');
    expect(consultantAccountStatusOf({ ...created, subscriptionStatus: 'Active' })).toBe('Active');
  });
});

describe('adminConsultantApi.provisionConsultant', () => {
  it('POSTs to /admin/consultants and returns the 201 ConsultantResponse', async () => {
    mockApiFetch.mockResolvedValue(created);
    const result = await adminConsultantApi.provisionConsultant(request);
    expect(result).toBe(created);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', {
      method: 'POST',
      body: request,
    });
  });

  it('always sends tenantId null — SuperAdmin is platform-wide, no tenant picker', async () => {
    mockApiFetch.mockResolvedValue(created);
    await adminConsultantApi.provisionConsultant(request);
    const options = mockApiFetch.mock.calls[0]?.[1] as { body?: ProvisionConsultantRequest } | undefined;
    expect(options?.body?.tenantId).toBeNull();
  });

  it('a 409 EMAIL_ALREADY_EXISTS propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'This email address is already registered.', {
        code: 'EMAIL_ALREADY_EXISTS',
        message: 'This email address is already registered.',
      }),
    );
    await expect(adminConsultantApi.provisionConsultant(request)).rejects.toMatchObject({
      status: 409,
      code: 'EMAIL_ALREADY_EXISTS',
    });
  });
});

describe('adminConsultantApi.listConsultants', () => {
  it('GETs /admin/consultants with pageNumber/pageSize and returns the page', async () => {
    const page = { items: [created], totalCount: 1, pageNumber: 2, pageSize: 20, totalPages: 1 };
    mockApiFetch.mockResolvedValue(page);
    const result = await adminConsultantApi.listConsultants({ pageNumber: 2, pageSize: 20 });
    expect(result).toBe(page);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', { query: { pageNumber: 2, pageSize: 20 } });
  });

  it('defaults to page 1, size 20 and clamps pageNumber below 1 and pageSize above 50', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await adminConsultantApi.listConsultants({ pageNumber: 0, pageSize: 200 });
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', { query: { pageNumber: 1, pageSize: 50 } });
    await adminConsultantApi.listConsultants();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', { query: { pageNumber: 1, pageSize: 20 } });
  });

  it('sends the specialization + accountStatus filters only when set (server-side)', async () => {
    const page = { items: [created], totalCount: 1, pageNumber: 1, pageSize: 20, totalPages: 1 };
    mockApiFetch.mockResolvedValue(page);
    await adminConsultantApi.listConsultants({ specialization: 'Cardiology', accountStatus: 'Suspended' });
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', {
      query: { pageNumber: 1, pageSize: 20, specialization: 'Cardiology', accountStatus: 'Suspended' },
    });
    await adminConsultantApi.listConsultants({ specialization: 'Nutrition' });
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', {
      query: { pageNumber: 1, pageSize: 20, specialization: 'Nutrition' },
    });
  });

  it('an error propagates as-is (the page shows the error state, it never swallows it)', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Server error.'));
    await expect(adminConsultantApi.listConsultants()).rejects.toMatchObject({ status: 500 });
  });
});

describe('adminConsultantApi.updateConsultantStatus', () => {
  it('PATCHes /admin/consultants/{id}/status with status + reason and returns the updated consultant', async () => {
    const updated = { ...created, accountStatus: 'Suspended', subscriptionStatus: 'Suspended', statusReason: 'Complaint' };
    mockApiFetch.mockResolvedValue(updated);
    const result = await adminConsultantApi.updateConsultantStatus(created.id, { status: 'Suspended', reason: 'Complaint' });
    expect(result).toBe(updated);
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/consultants/${created.id}/status`, {
      method: 'PATCH',
      body: { status: 'Suspended', reason: 'Complaint' },
    });
  });

  it('a 404 CONSULTANT_NOT_FOUND propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(404, 'Consultant profile could not be found.', {
        code: 'CONSULTANT_NOT_FOUND',
        message: 'Consultant profile could not be found.',
      }),
    );
    await expect(
      adminConsultantApi.updateConsultantStatus(created.id, { status: 'Active', reason: 'Resolved' }),
    ).rejects.toMatchObject({ status: 404, code: 'CONSULTANT_NOT_FOUND' });
  });
});

describe('adminConsultantApi.updateConsultantSubscription (deprecated backend alias of /status)', () => {
  const update = {
    subscriptionStatus: 'Suspended' as const,
    subscriptionExpiresAtUtc: '2027-06-01T00:00:00.000Z',
    reason: 'Payment overdue',
  };

  it('PATCHes /admin/consultants/{id}/subscription with status + expiry + reason and returns the updated consultant', async () => {
    const updated = { ...created, subscriptionStatus: 'Suspended', subscriptionExpiresAtUtc: '2027-06-01T00:00:00.000Z' };
    mockApiFetch.mockResolvedValue(updated);
    const result = await adminConsultantApi.updateConsultantSubscription(created.id, update);
    expect(result).toBe(updated);
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/consultants/${created.id}/subscription`, {
      method: 'PATCH',
      body: update,
    });
  });

  it('sends a null expiry for a no-expiry update (status + expiry only — never name/fee/specialization)', async () => {
    mockApiFetch.mockResolvedValue({ ...created, subscriptionStatus: 'Active', subscriptionExpiresAtUtc: null });
    await adminConsultantApi.updateConsultantSubscription(created.id, {
      subscriptionStatus: 'Active',
      subscriptionExpiresAtUtc: null,
      reason: 'Lifetime plan',
    });
    const options = mockApiFetch.mock.calls[0]?.[1] as { body?: Record<string, unknown> } | undefined;
    expect(options?.body).toEqual({
      subscriptionStatus: 'Active',
      subscriptionExpiresAtUtc: null,
      reason: 'Lifetime plan',
    });
    expect(options?.body).not.toHaveProperty('fullName');
    expect(options?.body).not.toHaveProperty('consultationFee');
    expect(options?.body).not.toHaveProperty('specialization');
  });

  it('a 404 CONSULTANT_NOT_FOUND propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(404, 'Consultant profile could not be found.', {
        code: 'CONSULTANT_NOT_FOUND',
        message: 'Consultant profile could not be found.',
      }),
    );
    await expect(adminConsultantApi.updateConsultantSubscription(created.id, update)).rejects.toMatchObject({
      status: 404,
      code: 'CONSULTANT_NOT_FOUND',
    });
  });

  it('a 400 VALIDATION_ERROR (empty reason) propagates as-is', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(400, 'A reason is required for subscription updates.', {
        code: 'VALIDATION_ERROR',
        message: 'A reason is required for subscription updates.',
      }),
    );
    await expect(
      adminConsultantApi.updateConsultantSubscription(created.id, { ...update, reason: '' }),
    ).rejects.toMatchObject({ status: 400, code: 'VALIDATION_ERROR' });
  });
});

describe('adminConsultantApi.verifyConsultant', () => {
  it('POSTs approve + reason to the admin verify endpoint (AdminConsultantEndpoints.cs)', async () => {
    mockApiFetch.mockResolvedValue({ ...created, verificationStatus: 'Approved', isAvailableForRequests: true });
    const result = await adminConsultantApi.verifyConsultant(created.id, {
      approve: true,
      reason: 'License valid',
    });
    expect(mockApiFetch).toHaveBeenCalledWith(
      `/admin/consultants/${created.id}/verify`,
      {
        method: 'POST',
        body: { approve: true, reason: 'License valid' },
      },
    );
    expect(result.verificationStatus).toBe('Approved');
  });

  it('POSTs reject with a reason and returns the rejected profile', async () => {
    mockApiFetch.mockResolvedValue({
      ...created,
      verificationStatus: 'Rejected',
      isAvailableForRequests: false,
    });
    const result = await adminConsultantApi.verifyConsultant(created.id, {
      approve: false,
      reason: 'License expired',
    });
    expect(mockApiFetch).toHaveBeenCalledWith(
      `/admin/consultants/${created.id}/verify`,
      {
        method: 'POST',
        body: { approve: false, reason: 'License expired' },
      },
    );
    expect(result.verificationStatus).toBe('Rejected');
    expect(result.isAvailableForRequests).toBe(false);
  });

  it('sends exactly approve + reason (the backend requires a reason for approve too)', async () => {
    mockApiFetch.mockResolvedValue({ ...created, verificationStatus: 'Approved' });
    await adminConsultantApi.verifyConsultant(created.id, { approve: true, reason: 'License checked' });
    const options = mockApiFetch.mock.calls[0]?.[1] as { body?: Record<string, unknown> } | undefined;
    expect(options?.body).toEqual({ approve: true, reason: 'License checked' });
  });

  it('a 404 CONSULTANT_NOT_FOUND propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(404, 'Consultant profile could not be found.', {
        code: 'CONSULTANT_NOT_FOUND',
        message: 'Consultant profile could not be found.',
      }),
    );
    await expect(
      adminConsultantApi.verifyConsultant(created.id, { approve: true, reason: 'License checked' }),
    ).rejects.toMatchObject({ status: 404, code: 'CONSULTANT_NOT_FOUND' });
  });
});
