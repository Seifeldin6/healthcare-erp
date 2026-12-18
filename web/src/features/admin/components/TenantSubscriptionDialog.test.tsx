import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { TenantSubscriptionDialog } from './TenantSubscriptionDialog';
import type { TenantResponse } from '../api/adminTenantApi';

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

function renderDialog(t: TenantResponse) {
  renderWithProviders(<TenantSubscriptionDialog open tenant={t} onClose={() => {}} />);
}

async function selectOption(user: ReturnType<typeof userEvent.setup>, label: RegExp, option: string) {
  await user.click(screen.getByRole('combobox', { name: label }));
  await user.click(await screen.findByRole('option', { name: option }));
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('TenantSubscriptionDialog', () => {
  it('prefills the tenant’s current status, plan and expiry', () => {
    renderDialog(tenant());
    expect(screen.getByText('تعديل الاشتراك — Cairo General Hospital')).toBeTruthy();
    expect(screen.getByRole('combobox', { name: /حالة الاشتراك/ }).textContent).toContain('فعّال');
    expect(screen.getByRole('combobox', { name: /خطة الاشتراك/ }).textContent).toContain('احترافية');
    expect((screen.getByLabelText(/ينتهي الاشتراك في/) as HTMLInputElement).value).toBe('2027-06-30');
    // Has an expiry, so "no expiry" starts unchecked.
    expect((screen.getByLabelText(/بدون تاريخ انتهاء/) as HTMLInputElement).checked).toBe(false);
  });

  it('prefills "no expiry" checked when the tenant has no expiry', () => {
    renderDialog(tenant({ subscriptionExpiresAtUtc: null }));
    expect((screen.getByLabelText(/بدون تاريخ انتهاء/) as HTMLInputElement).checked).toBe(true);
    expect((screen.getByLabelText(/ينتهي الاشتراك في/) as HTMLInputElement).value).toBe('');
  });

  it('blocks submit when the reason is empty (the backend requires it)', async () => {
    const user = userEvent.setup();
    renderDialog(tenant());
    await user.click(screen.getByRole('button', { name: 'حفظ الاشتراك' }));
    expect(screen.getByText('سبب التغيير مطلوب لتحديث الاشتراك.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('PATCHes the subscription with status + plan + expiry + reason and shows success', async () => {
    const user = userEvent.setup();
    const updated = tenant({ subscriptionStatus: 'Suspended', subscriptionPlan: 'Enterprise' });
    mockApiFetch.mockResolvedValue(updated);
    renderDialog(tenant());
    await selectOption(user, /حالة الاشتراك/, 'موقوف');
    await selectOption(user, /خطة الاشتراك/, 'مؤسسات');
    await user.type(screen.getByLabelText(/سبب التغيير/), 'Payment overdue');
    await user.click(screen.getByRole('button', { name: 'حفظ الاشتراك' }));

    expect(mockApiFetch).toHaveBeenCalledWith(
      '/admin/tenants/11111111-1111-1111-1111-111111111111/subscription',
      {
        method: 'PATCH',
        body: {
          subscriptionStatus: 'Suspended',
          subscriptionPlan: 'Enterprise',
          subscriptionExpiresAtUtc: '2027-06-30T00:00:00.000Z',
          reason: 'Payment overdue',
        },
      },
    );
    expect(await screen.findByText('تم تحديث الاشتراك.')).toBeTruthy();
  });

  it('sends a null expiry when "no expiry" is checked', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(tenant({ subscriptionExpiresAtUtc: null }));
    renderDialog(tenant());
    await user.click(screen.getByLabelText(/بدون تاريخ انتهاء/));
    await user.type(screen.getByLabelText(/سبب التغيير/), 'Open-ended contract');
    await user.click(screen.getByRole('button', { name: 'حفظ الاشتراك' }));

    expect(mockApiFetch).toHaveBeenCalledWith(
      '/admin/tenants/11111111-1111-1111-1111-111111111111/subscription',
      {
        method: 'PATCH',
        body: expect.objectContaining({ subscriptionExpiresAtUtc: null }),
      },
    );
    expect(await screen.findByText('تم تحديث الاشتراك.')).toBeTruthy();
  });

  it('maps a 404 TENANT_NOT_FOUND to the friendly message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockRejectedValue(
      new ApiError(404, 'Tenant could not be found.', {
        code: 'TENANT_NOT_FOUND',
        message: 'Tenant could not be found.',
      }),
    );
    renderDialog(tenant());
    await user.type(screen.getByLabelText(/سبب التغيير/), 'Payment overdue');
    await user.click(screen.getByRole('button', { name: 'حفظ الاشتراك' }));
    expect(await screen.findByText('المؤسسة غير موجودة.')).toBeTruthy();
  });

  it('maps a 400 VALIDATION_ERROR (empty reason, server-side) to the friendly message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockRejectedValue(
      new ApiError(400, 'A reason is required for subscription updates.', {
        code: 'VALIDATION_ERROR',
        message: 'A reason is required for subscription updates.',
      }),
    );
    renderDialog(tenant());
    await user.type(screen.getByLabelText(/سبب التغيير/), 'Payment overdue');
    await user.click(screen.getByRole('button', { name: 'حفظ الاشتراك' }));
    expect(await screen.findByText('سبب التغيير مطلوب لتحديث الاشتراك.')).toBeTruthy();
  });
});
