import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { CreateUserDialog } from './CreateUserDialog';
import type { TenantResponse } from '../api/adminTenantApi';
import type { AdminUserResponse } from '../api/adminUserApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const tenants: TenantResponse[] = [
  {
    id: '11111111-1111-1111-1111-111111111111',
    name: 'Cairo General Hospital',
    tenantType: 'Hospital',
    subscriptionPlan: 'Pro',
    subscriptionStatus: 'Active',
    subscriptionExpiresAtUtc: null,
    isActive: true,
    createdAtUtc: '2026-12-09T00:00:00Z',
  },
  {
    id: '44444444-4444-4444-4444-444444444444',
    name: 'Downtown Clinic',
    tenantType: 'Clinic',
    subscriptionPlan: 'Basic',
    subscriptionStatus: 'Active',
    subscriptionExpiresAtUtc: null,
    isActive: true,
    createdAtUtc: '2026-12-09T00:00:00Z',
  },
];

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

function renderDialog() {
  renderWithProviders(<CreateUserDialog open tenants={tenants} onClose={() => {}} />);
}

async function selectOption(user: ReturnType<typeof userEvent.setup>, label: RegExp, option: string) {
  await user.click(screen.getByRole('combobox', { name: label }));
  await user.click(await screen.findByRole('option', { name: option }));
}

async function fillValidForm(user: ReturnType<typeof userEvent.setup>) {
  await selectOption(user, /المؤسسة/, 'Cairo General Hospital');
  await user.type(screen.getByLabelText(/الاسم الكامل/), 'Dr. Staff User');
  await user.type(screen.getByLabelText(/البريد الإلكتروني/), 'doctor@hospital.example');
  await user.type(screen.getByLabelText(/رقم الهاتف/), '+201234567890');
  await user.type(screen.getByLabelText(/كلمة المرور/), 'secret123');
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('CreateUserDialog', () => {
  it('renders the tenant + role pickers and the user fields', async () => {
    const user = userEvent.setup();
    renderDialog();
    expect(screen.getByLabelText(/المؤسسة/)).toBeTruthy();
    expect(screen.getByLabelText(/الاسم الكامل/)).toBeTruthy();
    expect(screen.getByLabelText(/البريد الإلكتروني/)).toBeTruthy();
    expect(screen.getByLabelText(/رقم الهاتف/)).toBeTruthy();
    expect(screen.getByLabelText(/كلمة المرور/)).toBeTruthy();
    expect(screen.getByLabelText(/الدور/)).toBeTruthy();
    expect(screen.getByLabelText(/سبب الإنشاء/)).toBeTruthy();
    // Role defaults to TenantAdmin; the tenant picker lists both tenants.
    expect(screen.getByRole('combobox', { name: /الدور/ }).textContent).toContain('مدير مؤسسة');
    await selectOption(user, /المؤسسة/, 'Downtown Clinic');
    expect(screen.getByRole('combobox', { name: /المؤسسة/ }).textContent).toContain('Downtown Clinic');
  });

  it('blocks submit on empty fields: required + password length', async () => {
    const user = userEvent.setup();
    renderDialog();
    await user.click(screen.getByRole('button', { name: 'إنشاء مستخدم' }));
    expect(screen.getAllByText('الحقل ده مطلوب.').length).toBe(4);
    expect(screen.getByText('استخدم 6 أحرف على الأقل.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('rejects an invalid email and a short password', async () => {
    const user = userEvent.setup();
    renderDialog();
    await user.type(screen.getByLabelText(/البريد الإلكتروني/), 'not-an-email');
    await user.type(screen.getByLabelText(/كلمة المرور/), '123');
    await user.click(screen.getByRole('button', { name: 'إنشاء مستخدم' }));
    expect(screen.getByText('دخّل بريد إلكتروني صحيح.')).toBeTruthy();
    expect(screen.getByText('استخدم 6 أحرف على الأقل.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('creates a user with the picked tenant + role and shows success', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(created);
    renderDialog();
    await fillValidForm(user);
    await selectOption(user, /الدور/, 'طبيب');
    await user.click(screen.getByRole('button', { name: 'إنشاء مستخدم' }));

    expect(mockApiFetch).toHaveBeenCalledWith('/admin/users', {
      method: 'POST',
      body: {
        tenantId: '11111111-1111-1111-1111-111111111111',
        email: 'doctor@hospital.example',
        phoneNumber: '+201234567890',
        password: 'secret123',
        fullName: 'Dr. Staff User',
        role: 'Doctor',
        reason: null,
      },
    });
    expect(await screen.findByText('تم إنشاء حساب المستخدم Dr. Staff User.')).toBeTruthy();
    expect(screen.getByText('doctor@hospital.example · طبيب')).toBeTruthy();
  });

  it('maps a 404 TENANT_NOT_FOUND to the friendly message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockRejectedValue(
      new ApiError(404, 'Tenant could not be found.', {
        code: 'TENANT_NOT_FOUND',
        message: 'Tenant could not be found.',
      }),
    );
    renderDialog();
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء مستخدم' }));
    expect(await screen.findByText('المؤسسة غير موجودة.')).toBeTruthy();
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
    await user.click(screen.getByRole('button', { name: 'إنشاء مستخدم' }));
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
    await user.click(screen.getByRole('button', { name: 'إنشاء مستخدم' }));
    expect(await screen.findByText('رقم الهاتف ده مسجَّل قبل كده.')).toBeTruthy();
  });
});
