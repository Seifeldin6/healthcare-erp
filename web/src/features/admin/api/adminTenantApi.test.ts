import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import {
  BILLING_PERIODS,
  SUBSCRIPTION_PAYMENT_METHODS,
  SUBSCRIPTION_PLANS,
  TENANT_TYPES,
  adminTenantApi,
  type CreateTenantRequest,
  type RecordSubscriptionPaymentRequest,
  type TenantProvisionedResponse,
  type TenantResponse,
  type UpdateTenantSubscriptionRequest,
} from './adminTenantApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function tenant(overrides: Partial<TenantResponse> = {}): TenantResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    name: 'Cairo General Hospital',
    tenantType: 'Hospital',
    subscriptionPlan: 'Pro',
    subscriptionStatus: 'Active',
    subscriptionExpiresAtUtc: '2027-06-30T00:00:00.000Z',
    isActive: true,
    createdAtUtc: '2026-12-09T00:00:00Z',
    ...overrides,
  };
}

const provisioned: TenantProvisionedResponse = {
  tenant: tenant(),
  adminUser: {
    id: '22222222-2222-2222-2222-222222222222',
    tenantId: '11111111-1111-1111-1111-111111111111',
    email: 'admin@hospital.example',
    phoneNumber: '+201234567890',
    fullName: 'Hospital Admin',
    role: 'TenantAdmin',
    isActive: true,
    createdAtUtc: '2026-12-09T00:00:00Z',
  },
};

const createRequest: CreateTenantRequest = {
  name: 'Cairo General Hospital',
  tenantType: 'Hospital',
  subscriptionPlan: 'Pro',
  adminEmail: 'admin@hospital.example',
  adminPhoneNumber: '+201234567890',
  adminPassword: 'secret123',
  adminFullName: 'Hospital Admin',
  subscriptionStatus: 'Active',
  subscriptionExpiresAtUtc: '2027-06-30T00:00:00.000Z',
  enabledModulesJson: null,
  reason: 'New hospital onboarding',
};

const subscriptionRequest: UpdateTenantSubscriptionRequest = {
  subscriptionStatus: 'Suspended',
  subscriptionPlan: 'Enterprise',
  subscriptionExpiresAtUtc: null,
  reason: 'Payment overdue',
};

beforeEach(() => {
  vi.clearAllMocks();
});

describe('tenant enums', () => {
  it('lists the three TenantType values', () => {
    expect(TENANT_TYPES).toEqual(['Hospital', 'Clinic', 'Pharmacy']);
  });

  it('lists the three SubscriptionPlan values', () => {
    expect(SUBSCRIPTION_PLANS).toEqual(['Basic', 'Pro', 'Enterprise']);
  });

  it('lists the BillingPeriod and SubscriptionPaymentMethod values (BillingEnums.cs)', () => {
    expect(BILLING_PERIODS).toEqual(['Monthly', 'Yearly']);
    expect(SUBSCRIPTION_PAYMENT_METHODS).toEqual(['Cash', 'BankTransfer', 'Cheque', 'Other']);
  });
});

describe('adminTenantApi.listTenants', () => {
  it('GETs /admin/tenants with pageNumber/pageSize and returns the page', async () => {
    const page = { items: [tenant()], totalCount: 1, pageNumber: 1, pageSize: 20, totalPages: 1 };
    mockApiFetch.mockResolvedValue(page);
    const result = await adminTenantApi.listTenants({ pageNumber: 1, pageSize: 20 });
    expect(result).toBe(page);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', {
      query: { pageNumber: 1, pageSize: 20 },
    });
  });

  it('passes the subscription-status and tenant-type filters as query params', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 });
    await adminTenantApi.listTenants({
      pageNumber: 2,
      subscriptionStatus: 'Suspended',
      tenantType: 'Clinic',
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', {
      query: { pageNumber: 2, pageSize: 20, subscriptionStatus: 'Suspended', tenantType: 'Clinic' },
    });
  });

  it('defaults to page 1, size 20 and clamps pageNumber below 1 and pageSize above 50', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await adminTenantApi.listTenants({ pageNumber: 0, pageSize: 200 });
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', {
      query: { pageNumber: 1, pageSize: 50 },
    });
    await adminTenantApi.listTenants();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', {
      query: { pageNumber: 1, pageSize: 20 },
    });
  });

  it('an error propagates as-is (the page shows the error state, it never swallows it)', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Server error.'));
    await expect(adminTenantApi.listTenants()).rejects.toMatchObject({ status: 500 });
  });
});

describe('adminTenantApi.createTenant', () => {
  it('POSTs to /admin/tenants and returns the 201 TenantProvisionedResponse', async () => {
    mockApiFetch.mockResolvedValue(provisioned);
    const result = await adminTenantApi.createTenant(createRequest);
    expect(result).toBe(provisioned);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', {
      method: 'POST',
      body: createRequest,
    });
  });

  it('a 409 EMAIL_ALREADY_EXISTS propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'This email address is already registered.', {
        code: 'EMAIL_ALREADY_EXISTS',
        message: 'This email address is already registered.',
      }),
    );
    await expect(adminTenantApi.createTenant(createRequest)).rejects.toMatchObject({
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
    await expect(adminTenantApi.createTenant(createRequest)).rejects.toMatchObject({
      status: 409,
      code: 'PHONE_ALREADY_EXISTS',
    });
  });
});

describe('adminTenantApi.updateTenantSubscription', () => {
  it('PATCHes /admin/tenants/{id}/subscription and returns the 200 TenantResponse', async () => {
    const updated = tenant({ subscriptionStatus: 'Suspended', subscriptionPlan: 'Enterprise' });
    mockApiFetch.mockResolvedValue(updated);
    const result = await adminTenantApi.updateTenantSubscription(
      '11111111-1111-1111-1111-111111111111',
      subscriptionRequest,
    );
    expect(result).toBe(updated);
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/admin/tenants/11111111-1111-1111-1111-111111111111/subscription',
      { method: 'PATCH', body: subscriptionRequest },
    );
  });

  it('a 404 TENANT_NOT_FOUND propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(404, 'Tenant could not be found.', {
        code: 'TENANT_NOT_FOUND',
        message: 'Tenant could not be found.',
      }),
    );
    await expect(
      adminTenantApi.updateTenantSubscription('11111111-1111-1111-1111-111111111111', subscriptionRequest),
    ).rejects.toMatchObject({ status: 404, code: 'TENANT_NOT_FOUND' });
  });

  it('a 400 VALIDATION_ERROR (empty reason) propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(400, 'A reason is required for subscription updates.', {
        code: 'VALIDATION_ERROR',
        message: 'A reason is required for subscription updates.',
      }),
    );
    await expect(
      adminTenantApi.updateTenantSubscription('11111111-1111-1111-1111-111111111111', subscriptionRequest),
    ).rejects.toMatchObject({ status: 400, code: 'VALIDATION_ERROR' });
  });
});

const TENANT_ID = '11111111-1111-1111-1111-111111111111';

describe('adminTenantApi lifecycle', () => {
  it('PATCHes /admin/tenants/{id}/status with isActive and the reason', async () => {
    const updated = tenant({ isActive: false });
    mockApiFetch.mockResolvedValue(updated);
    const result = await adminTenantApi.updateTenantStatus(TENANT_ID, { isActive: false, reason: 'Contract ended' });
    expect(result).toBe(updated);
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}/status`, {
      method: 'PATCH',
      body: { isActive: false, reason: 'Contract ended' },
    });
  });

  it('POSTs /admin/tenants/{id}/provision with the reason', async () => {
    mockApiFetch.mockResolvedValue({ tenantId: TENANT_ID, eventId: 'e' });
    await adminTenantApi.reprovisionTenant(TENANT_ID, 'Center missing');
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}/provision`, {
      method: 'POST',
      body: { reason: 'Center missing' },
    });
  });

  it('a 409 TENANT_NOT_PROVISIONABLE propagates with its code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'Only hospital and clinic tenants are provisioned with a center.', {
        code: 'TENANT_NOT_PROVISIONABLE',
        message: 'Only hospital and clinic tenants are provisioned with a center.',
      }),
    );
    await expect(adminTenantApi.reprovisionTenant(TENANT_ID, 'x')).rejects.toMatchObject({ status: 409, code: 'TENANT_NOT_PROVISIONABLE' });
  });
});

describe('adminTenantApi subscription (billing routes)', () => {
  it('GETs the subscription and the payments page', async () => {
    mockApiFetch.mockResolvedValue({});
    await adminTenantApi.getSubscription(TENANT_ID);
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}/subscription`);
    await adminTenantApi.listPayments(TENANT_ID, 3);
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}/subscription/payments`, {
      query: { pageNumber: 3, pageSize: 20 },
    });
  });

  it('POSTs a payment with its lines', async () => {
    const request: RecordSubscriptionPaymentRequest = {
      amountReceived: 2700,
      method: 'BankTransfer',
      receivedAtUtc: '2026-12-01T10:00:00.000Z',
      lines: [{ module: 'HospitalBookings', billingPeriod: 'Monthly', periodsCount: 3, discountAmount: 300 }],
      reference: 'TRX-1',
      notes: null,
      reason: null,
    };
    mockApiFetch.mockResolvedValue({ payment: {}, subscription: {} });
    await adminTenantApi.recordPayment(TENANT_ID, request);
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}/subscription/payments`, { method: 'POST', body: request });
  });

  it('voids a payment, suspends, resumes and removes a module with the reason', async () => {
    mockApiFetch.mockResolvedValue({});
    await adminTenantApi.voidPayment(TENANT_ID, 'p1', 'Bounced cheque');
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}/subscription/payments/p1/void`, {
      method: 'POST',
      body: { reason: 'Bounced cheque' },
    });
    await adminTenantApi.suspendSubscription(TENANT_ID, 'Overdue');
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}/subscription/suspend`, { method: 'POST', body: { reason: 'Overdue' } });
    await adminTenantApi.resumeSubscription(TENANT_ID, 'Paid');
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}/subscription/resume`, { method: 'POST', body: { reason: 'Paid' } });
    await adminTenantApi.removeModule(TENANT_ID, 'Inpatient', 'Not used');
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}/subscription/modules/Inpatient/remove`, {
      method: 'POST',
      body: { reason: 'Not used' },
    });
  });

  it('PUTs the plan change and reads plans / module prices', async () => {
    mockApiFetch.mockResolvedValue({});
    await adminTenantApi.changePlan(TENANT_ID, 'plan-2', 'Upgrade');
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/tenants/${TENANT_ID}/plan`, { method: 'PUT', body: { planId: 'plan-2', reason: 'Upgrade' } });
    await adminTenantApi.listPlans();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/billing/plans', { query: { pageNumber: 1, pageSize: 100 } });
    await adminTenantApi.getModulePrices();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/billing/module-prices');
  });

  it('a 409 PAYMENT_ALREADY_VOIDED propagates with its code', async () => {
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'This payment is already voided.', { code: 'PAYMENT_ALREADY_VOIDED', message: 'This payment is already voided.' }),
    );
    await expect(adminTenantApi.voidPayment(TENANT_ID, 'p1', 'x')).rejects.toMatchObject({ status: 409, code: 'PAYMENT_ALREADY_VOIDED' });
  });
});
