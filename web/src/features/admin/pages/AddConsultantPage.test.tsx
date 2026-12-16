import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import { renderWithProviders } from '@/test/render';
import type { ConsultantResponse } from '@/features/consultation/api/consultantApi';
import { AddConsultantPage } from './AddConsultantPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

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

async function fillValidForm(user: ReturnType<typeof userEvent.setup>) {
  await user.type(screen.getByLabelText(/الاسم بالكامل/), 'Dr. New Consultant');
  await user.type(screen.getByLabelText(/البريد الإلكتروني/), 'new.consultant@example.com');
  await user.type(screen.getByLabelText(/رقم الموبايل/), '+201234567890');
  await user.type(screen.getByLabelText(/كلمة المرور/), 'secret123');
  await user.type(screen.getByLabelText(/رقم ترخيص النقابة/), 'LIC-2026-001');
  const fee = screen.getByLabelText(/رسوم الاستشارة/);
  await user.clear(fee);
  await user.type(fee, '200');
  await user.type(screen.getByLabelText(/عمولة المنصة/), '15');
  await user.type(screen.getByLabelText(/انتهاء الاشتراك/), '2027-12-08');
  await user.type(screen.getByLabelText(/نبذة مهنية/), 'Cardiologist.');
}

describe('AddConsultantPage', () => {
  it('renders the form with all fields and AutoApprove checked by default', async () => {
    renderWithProviders(<AddConsultantPage />);
    expect(await screen.findByText('إضافة استشاري/صيدلي')).toBeTruthy();
    expect(screen.getByLabelText(/الاسم بالكامل/)).toBeTruthy();
    expect(screen.getByLabelText(/البريد الإلكتروني/)).toBeTruthy();
    expect(screen.getByLabelText(/رقم الموبايل/)).toBeTruthy();
    expect(screen.getByLabelText(/كلمة المرور/)).toBeTruthy();
    expect(screen.getByLabelText(/رقم ترخيص النقابة/)).toBeTruthy();
    expect(screen.getByLabelText(/التخصص/)).toBeTruthy();
    expect(screen.getByLabelText(/رسوم الاستشارة/)).toBeTruthy();
    expect(screen.getByLabelText(/حالة الاشتراك/)).toBeTruthy();
    expect(screen.getByLabelText(/انتهاء الاشتراك/)).toBeTruthy();
    expect(screen.getByLabelText(/رابط صورة الترخيص/)).toBeTruthy();
    expect(screen.getByLabelText(/نبذة مهنية/)).toBeTruthy();
    expect(screen.getByLabelText(/سبب الإنشاء/)).toBeTruthy();
    expect((screen.getByRole('checkbox') as HTMLInputElement).checked).toBe(true);
    expect(screen.getByRole('button', { name: 'إنشاء الاستشاري/صيدلي' })).toBeTruthy();
  });

  it('empty submit shows required errors and never calls the backend', async () => {
    const user = userEvent.setup();
    renderWithProviders(<AddConsultantPage />);
    await user.click(await screen.findByRole('button', { name: 'إنشاء الاستشاري/صيدلي' }));

    expect((await screen.findAllByText('الحقل ده مطلوب.')).length).toBeGreaterThan(0);
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('an invalid email is rejected client-side', async () => {
    const user = userEvent.setup();
    renderWithProviders(<AddConsultantPage />);
    await fillValidForm(user);
    const email = screen.getByLabelText(/البريد الإلكتروني/);
    await user.clear(email);
    await user.type(email, 'not-an-email');
    await user.click(screen.getByRole('button', { name: 'إنشاء الاستشاري/صيدلي' }));

    expect(await screen.findByText('اكتب بريدًا إلكترونيًا صحيحًا.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('a password shorter than 6 characters is rejected client-side', async () => {
    const user = userEvent.setup();
    renderWithProviders(<AddConsultantPage />);
    await fillValidForm(user);
    const password = screen.getByLabelText(/كلمة المرور/);
    await user.clear(password);
    await user.type(password, 'abc');
    await user.click(screen.getByRole('button', { name: 'إنشاء الاستشاري/صيدلي' }));

    expect(await screen.findByText('استخدم 6 أحرف على الأقل.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('a negative fee is rejected client-side', async () => {
    const user = userEvent.setup();
    renderWithProviders(<AddConsultantPage />);
    await fillValidForm(user);
    const fee = screen.getByLabelText(/رسوم الاستشارة/);
    await user.clear(fee);
    await user.type(fee, '-5');
    await user.click(screen.getByRole('button', { name: 'إنشاء الاستشاري/صيدلي' }));

    expect(await screen.findByText('أدخل رسومًا صحيحة (0 أو أكثر).')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('a successful submit posts the exact body (tenantId null) and resets the form', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(created);
    renderWithProviders(<AddConsultantPage />);
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء الاستشاري/صيدلي' }));

    expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', {
      method: 'POST',
      body: {
        email: 'new.consultant@example.com',
        phoneNumber: '+201234567890',
        password: 'secret123',
        fullName: 'Dr. New Consultant',
        syndicateLicenseNumber: 'LIC-2026-001',
        specialization: 'GeneralMedicine',
        consultationFee: 200,
        commissionPercent: 15,
        subscriptionStatus: 'Active',
        subscriptionExpiresAtUtc: '2027-12-08T00:00:00.000Z',
        bio: 'Cardiologist.',
        licenseDocumentUrl: null,
        tenantId: null,
        autoApprove: true,
        reason: null,
      },
    });

    // Success state names the created consultant and the form resets.
    expect(await screen.findByText(/تم إنشاء حساب Dr\. New Consultant بنجاح\./)).toBeTruthy();
    expect(screen.getByText(/الملف معتمد والاستشاري\/صيدلي متاح للطلبات فورًا\./)).toBeTruthy();
    expect((screen.getByLabelText(/الاسم بالكامل/) as HTMLInputElement).value).toBe('');
    expect((screen.getByLabelText(/البريد الإلكتروني/) as HTMLInputElement).value).toBe('');
    expect((screen.getByRole('checkbox') as HTMLInputElement).checked).toBe(true);
  });

  it('unchecking AutoApprove sends autoApprove false and the pending note on success', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue({ ...created, verificationStatus: 'PendingReview', isAvailableForRequests: false });
    renderWithProviders(<AddConsultantPage />);
    await fillValidForm(user);
    await user.click(screen.getByRole('checkbox'));
    await user.click(screen.getByRole('button', { name: 'إنشاء الاستشاري/صيدلي' }));

    const options = mockApiFetch.mock.calls[0]?.[1] as { body?: { autoApprove?: boolean } } | undefined;
    expect(options?.body?.autoApprove).toBe(false);
    expect(await screen.findByText(/تم إنشاء حساب Dr\. New Consultant بنجاح\./)).toBeTruthy();
    expect(screen.getByText(/الملف بانتظار الاعتماد — الاستشاري\/صيدلي مش هيستقبل طلبات لحد ما يُعتمد\./)).toBeTruthy();
  });

  it('a 409 EMAIL_ALREADY_EXISTS shows the friendly message, not the raw error', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockRejectedValue(
      new ApiError(409, 'This email address is already registered.', {
        code: 'EMAIL_ALREADY_EXISTS',
        message: 'This email address is already registered.',
      }),
    );
    renderWithProviders(<AddConsultantPage />);
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء الاستشاري/صيدلي' }));

    expect(await screen.findByText('البريد الإلكتروني ده مسجَّل بالفعل لاستشاري/صيدلي تاني.')).toBeTruthy();
    expect(screen.queryByText('This email address is already registered.')).toBeNull();
  });

  it('an unknown error code falls back to the raw backend message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockRejectedValue(
      new ApiError(400, 'Something odd happened.', { code: 'SOMETHING_ELSE', message: 'Something odd happened.' }),
    );
    renderWithProviders(<AddConsultantPage />);
    await fillValidForm(user);
    await user.click(screen.getByRole('button', { name: 'إنشاء الاستشاري/صيدلي' }));

    expect(await screen.findByText('Something odd happened.')).toBeTruthy();
  });
});
