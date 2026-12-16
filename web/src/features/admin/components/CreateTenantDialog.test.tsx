import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { CreateTenantDialog } from './CreateTenantDialog';
import type { TenantProvisionedResponse } from '../api/adminTenantApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const provisioned: TenantProvisionedResponse = {
  tenant: {
    id: '11111111-1111-1111-1111-111111111111',
    name: 'Cairo General Hospital',
    tenantType: 'Hospital',
    subscriptionPlan: 'Pro',
    subscriptionStatus: 'Active',
    subscriptionExpiresAtUtc: '2027-06-30T00:00:00.000Z',
    isActive: true,
    createdAtUtc: '2026-12-09T00:00:00Z',
  },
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

function renderDialog() {
  renderWithProviders(<CreateTenantDialog open onClose={() => {}} />);
}

async function selectOption(user: ReturnType<typeof userEvent.setup>, label: RegExp, option: string) {
  await user.click(screen.getByRole('combobox', { name: label }));
  await user.click(await screen.findByRole('option', { name: option }));
}

async function fillValidForm(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText(/اسم المؤسسة/), 'Cairo General Hospital');
  await user.type(screen.getByLabelText(/الاسم الكامل للمدير/), 'Hospital Admin');
  await user.type(screen.getByLabelText(/البريد الإلكتروني للمدير/), 'admin@hospital.example');
  await user.type(screen.getByLabelText(/رقم هاتف المدير/), '+201234567890');
  await user.type(screen.getByLabelText(/كلمة مرور المدير/), 'secret123');
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('CreateTenantDialog', () => {
  it('renders the tenant + initial-admin fields with their defaults', () => {
    renderDialog();
    expect(screen.getByLabelText(/اسم المؤسسة/)).toBeTruthy();
    expect(screen.getByLabelText(/نوع المؤسسة/)).toBeTruthy();
    expect(screen.getByLabelText(/خطة الاشتراك/)).toBeTruthy();
    expect(screen.getByLabelText(/الاسم الكامل للمدير/)).toBeTruthy();
    expect(screen.getByLabelText(/البريد الإلكتروني للمدير/)).toBeTruthy();
    expect(screen.getByLabelText(/رقم هاتف المدير/)).toBeTruthy();
    expect(screen.getByLabelText(/كلمة مرور المدير/)).toBeTruthy();
    expect(screen.getByLabelText(/حالة الاشتراك/)).toBeTruthy();
    expect(screen.getByLabelText(/ينتهي الاشتراك في/)).toBeTruthy();
    expect(screen.getByLabelText(/سبب الإنشاء/)).toBeTruthy();
    // Defaults: Hospital / Basic / Active.
    expect(screen.getByRole('combobox', { name: /نوع المؤسسة/ }).textContent).toContain('مستشفى');
    expect(screen.getByRole('combobox', { name: /خطة الاشتراك/ }).textContent).toContain('أساسية');
    expect(screen.getByRole('combobox', { name: /حالة الاشتراك/ }).textContent).toContain('فعّال');
  });

  it('blocks submit on empty fields: required + password length', async () => {
    const user = userEvent.setup();
    renderDialog();
    await user.click(screen.getByRole('button', { name: 'إنشاء مؤسسة' }));
    expect(screen.getAllByText('الحقل ده مطلوب.').length).toBe(4);
    expect(screen.getByText('استخدم 6 أحرف على الأقل.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('rejects an invalid admin email and a short password', async () => {
    const user = userEvent.setup();
    renderDialog();
    await user.type(screen.getByLabelText(/اسم المؤسسة/), 'Cairo General Hospital');
    await user.type(screen.getByLabelText(/البريد الإلكتروني للمدير/), 'not-an-email');
    await user.type(screen.getByLabelText(/كلمة مرور المدير/), '123');
    await user.click(screen.getByRole('button', { name: 'إنشاء مؤسسة' }));
    expect(screen.getByText('دخّل بريد إلكتروني صحيح.')).toBeTruthy();
    expect(screen.getByText('استخدم 6 أحرف على الأقل.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('creates with defaults (Hospital / Basic / Active, no expiry) and shows the created admin', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(provisioned);
    renderDialog();
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء مؤسسة' }));

    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', {
      method: 'POST',
      body: {
        name: 'Cairo General Hospital',
        tenantType: 'Hospital',
        subscriptionPlan: 'Basic',
        adminEmail: 'admin@hospital.example',
        adminPhoneNumber: '+201234567890',
        adminPassword: 'secret123',
        adminFullName: 'Hospital Admin',
        subscriptionStatus: 'Active',
        subscriptionExpiresAtUtc: null,
        enabledModulesJson: null,
        reason: null,
      },
    });
    expect(await screen.findByText('تم إنشاء المؤسسة Cairo General Hospital.')).toBeTruthy();
    expect(screen.getByText('Hospital Admin · admin@hospital.example')).toBeTruthy();
  });

  it('sends the chosen type / plan / status / expiry / reason', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue({
      ...provisioned,
      tenant: { ...provisioned.tenant, tenantType: 'Clinic', subscriptionPlan: 'Enterprise' },
    });
    renderDialog();
    await fillValidForm(user);
    await selectOption(user, /نوع المؤسسة/, 'عيادة');
    await selectOption(user, /خطة الاشتراك/, 'مؤسسات');
    await selectOption(user, /حالة الاشتراك/, 'موقوف');
    await user.type(screen.getByLabelText(/ينتهي الاشتراك في/), '2027-06-30');
    await user.type(screen.getByLabelText(/سبب الإنشاء/), 'New clinic onboarding');
    await user.click(screen.getByRole('button', { name: 'إنشاء مؤسسة' }));

    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', {
      method: 'POST',
      body: expect.objectContaining({
        tenantType: 'Clinic',
        subscriptionPlan: 'Enterprise',
        subscriptionStatus: 'Suspended',
        subscriptionExpiresAtUtc: '2027-06-30T00:00:00.000Z',
        reason: 'New clinic onboarding',
      }),
    });
    expect(await screen.findByText('تم إنشاء المؤسسة Cairo General Hospital.')).toBeTruthy();
  });

  it('maps a 409 EMAIL_ALREADY_EXISTS to the friendly message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'This email address is already registered.', {
        code: 'EMAIL_ALREADY_EXISTS',
        message: 'This email address is already registered.',
      }),
    );
    renderDialog();
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء مؤسسة' }));
    expect(await screen.findByText('البريد الإلكتروني ده مسجَّل قبل كده.')).toBeTruthy();
  });

  it('maps a 409 PHONE_ALREADY_EXISTS to the friendly message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'This phone number is already registered.', {
        code: 'PHONE_ALREADY_EXISTS',
        message: 'This phone number is already registered.',
      }),
    );
    renderDialog();
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء مؤسسة' }));
    expect(await screen.findByText('رقم الهاتف ده مسجَّل قبل كده.')).toBeTruthy();
  });
});
