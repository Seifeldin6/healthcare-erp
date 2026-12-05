import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { renderWithProviders } from '@/test/render';
import { formatDateTime } from '@/shared/utils/format';
import type { PharmacistResponse } from '../api/pharmacistApi';
import { PharmacistProfileForm } from './PharmacistProfileForm';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const approvedProfile: PharmacistResponse = {
  id: '55555555-5555-5555-5555-555555555555',
  userId: '22222222-2222-2222-2222-222222222222',
  tenantId: '11111111-1111-1111-1111-111111111111',
  syndicateLicenseNumber: 'PHARM-EG-2026-9876',
  issuingAuthority: 'Egyptian Pharmacists Syndicate',
  licenseDocumentUrl: 'https://example.com/license.pdf',
  verificationStatus: 'Approved',
  specialization: 'HerbalAndComplementaryMedicine',
  bio: 'Herbal pharmacist.',
  consultationFee: 150,
  isAvailableForRequests: true,
  verifiedAtUtc: '2026-10-17T09:00:00Z',
};

const rejectedProfile: PharmacistResponse = {
  ...approvedProfile,
  verificationStatus: 'Rejected',
  isAvailableForRequests: false,
  verifiedAtUtc: null,
};

beforeEach(() => {
  vi.clearAllMocks();
});

describe('PharmacistProfileForm — create mode (no profile)', () => {
  it('renders the create form and requires the license number', async () => {
    const user = userEvent.setup();
    renderWithProviders(<PharmacistProfileForm profile={null} />);

    expect(await screen.findByText('إنشاء ملف صيدلي')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'إنشاء الملف' }));

    expect(await screen.findByText('الحقل ده مطلوب.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('creates with POST, sending the license number and the chosen specialization', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(approvedProfile);
    renderWithProviders(<PharmacistProfileForm profile={null} />);

    await user.type(screen.getByLabelText(/رقم ترخيص النقابة/), 'PHARM-EG-2026-9999');
    await user.click(screen.getByLabelText(/التخصص/));
    await user.click(await screen.findByText('طب الأعشاب والطب التكميلي'));
    const fee = screen.getByLabelText(/رسوم الاستشارة/);
    await user.clear(fee);
    await user.type(fee, '150');
    await user.click(screen.getByRole('button', { name: 'إنشاء الملف' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me/profile', {
        method: 'POST',
        body: expect.objectContaining({
          licenseNumber: 'PHARM-EG-2026-9999',
          specialization: 'HerbalAndComplementaryMedicine',
          consultationFee: 150,
        }),
      }),
    );
    expect(await screen.findByText('تم إنشاء ملف الصيدلي')).toBeTruthy();
  });

  it('rejects a non-http license document URL', async () => {
    const user = userEvent.setup();
    renderWithProviders(<PharmacistProfileForm profile={null} />);

    await user.type(screen.getByLabelText(/رقم ترخيص النقابة/), 'PHARM-EG-2026-9999');
    await user.type(screen.getByLabelText(/رابط مستند الترخيص/), 'ftp://example.com/x.pdf');
    await user.click(screen.getByRole('button', { name: 'إنشاء الملف' }));

    expect(await screen.findByText('لازم يكون رابط يبدأ بـ http:// أو https://.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });
});

describe('PharmacistProfileForm — view + edit mode (profile exists)', () => {
  it('shows the summary with the verification chip and values', async () => {
    renderWithProviders(<PharmacistProfileForm profile={approvedProfile} hideAvailability />);

    expect(await screen.findByText('ملف الصيدلي')).toBeTruthy();
    expect(screen.getByText('معتمد')).toBeTruthy();
    expect(screen.getByText(/رسوم الاستشارة: 150/)).toBeTruthy();
    expect(screen.getByText(/رقم الترخيص: PHARM-EG-2026-9876/)).toBeTruthy();
    expect(screen.getByText('Herbal pharmacist.')).toBeTruthy();
  });

  it('shows the verification date formatted, not the raw ISO timestamp', async () => {
    renderWithProviders(<PharmacistProfileForm profile={approvedProfile} hideAvailability />);

    expect(
      await screen.findByText(`تاريخ التحقق ${formatDateTime('2026-10-17T09:00:00Z', 'ar')}`),
    ).toBeTruthy();
    expect(screen.queryByText(/2026-10-17T09:00:00Z/)).toBeNull();
  });

  it('shows the rejected note when the profile is Rejected (no reason field exists in the DTO)', async () => {
    renderWithProviders(<PharmacistProfileForm profile={rejectedProfile} hideAvailability />);

    expect(await screen.findByText('مرفوض')).toBeTruthy();
    expect(screen.getByText(/تم رفض الملف. تواصل مع الإدارة/)).toBeTruthy();
  });

  it('edits with PUT and does NOT send the license number (the backend ignores it on update)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue({ ...approvedProfile, bio: 'Updated bio.' });
    renderWithProviders(<PharmacistProfileForm profile={approvedProfile} hideAvailability />);

    await user.click(await screen.findByRole('button', { name: 'تعديل الملف' }));

    const license = screen.getByLabelText(/رقم ترخيص النقابة/) as HTMLInputElement;
    expect(license.disabled).toBe(true);
    expect(screen.getByText('رقم الترخيص لا يمكن تغييره بعد الإنشاء.')).toBeTruthy();

    const bio = screen.getByLabelText(/نبذة مهنية/);
    await user.clear(bio);
    await user.type(bio, 'Updated bio.');
    await user.click(screen.getByRole('button', { name: 'حفظ التعديلات' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me/profile', {
        method: 'PUT',
        body: expect.not.objectContaining({ licenseNumber: expect.anything() }),
      }),
    );
    const firstCall = mockApiFetch.mock.calls[0];
    expect(firstCall).toBeDefined();
    const sentBody = (firstCall?.[1] as { body?: Record<string, unknown> } | undefined)?.body;
    expect(sentBody).toMatchObject({ bio: 'Updated bio.' });
    expect(await screen.findByText('تم حفظ ملف الصيدلي')).toBeTruthy();
    // Back to the read-only summary after a successful update (the summary
    // shows the prop's bio here — the page refetches fresh data in the app).
    expect(await screen.findByRole('button', { name: 'تعديل الملف' })).toBeTruthy();
  });

  it('fee 0 is accepted (free by default) and the free hint is shown', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue({ ...approvedProfile, consultationFee: 0 });
    renderWithProviders(<PharmacistProfileForm profile={approvedProfile} hideAvailability />);

    await user.click(await screen.findByRole('button', { name: 'تعديل الملف' }));

    const fee = screen.getByLabelText(/رسوم الاستشارة/);
    // The hint is visible whenever there is no fee error.
    expect(screen.getByText('صفر يعني الاستشارة مجانية افتراضيًا.')).toBeTruthy();
    await user.clear(fee);
    await user.type(fee, '0');
    await user.click(screen.getByRole('button', { name: 'حفظ التعديلات' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me/profile', {
        method: 'PUT',
        body: expect.objectContaining({ consultationFee: 0 }),
      }),
    );
    expect(await screen.findByText('تم حفظ ملف الصيدلي')).toBeTruthy();
  });

  it('a negative fee is blocked', async () => {
    const user = userEvent.setup();
    renderWithProviders(<PharmacistProfileForm profile={approvedProfile} hideAvailability />);

    await user.click(await screen.findByRole('button', { name: 'تعديل الملف' }));

    const fee = screen.getByLabelText(/رسوم الاستشارة/);
    fireEvent.change(fee, { target: { value: '-10' } });
    await user.click(screen.getByRole('button', { name: 'حفظ التعديلات' }));

    expect(await screen.findByText('أدخل رسومًا صحيحة (0 أو أكثر).')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });

  it('cancel returns to the summary without calling the API', async () => {
    const user = userEvent.setup();
    renderWithProviders(<PharmacistProfileForm profile={approvedProfile} hideAvailability />);

    await user.click(await screen.findByRole('button', { name: 'تعديل الملف' }));
    await user.click(screen.getByRole('button', { name: 'إلغاء التعديل' }));

    expect(await screen.findByText('معتمد')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalled();
  });
});

describe('PharmacistProfileForm — availability switch', () => {
  // Note: renderWithProviders inlines the providers into the rendered tree
  // (it does not use RTL's `wrapper` option), so `rerender` would drop the
  // QueryClientProvider. Each case below renders fresh instead.
  it('shows the switch when hideAvailability is false', async () => {
    renderWithProviders(
      <PharmacistProfileForm profile={approvedProfile} hideAvailability={false} />,
    );
    expect(await screen.findByLabelText('استقبال طلبات الاستشارة')).toBeTruthy();
  });

  it('hides the switch when hideAvailability is true', async () => {
    renderWithProviders(<PharmacistProfileForm profile={approvedProfile} hideAvailability />);
    expect(await screen.findByText('ملف الصيدلي')).toBeTruthy();
    expect(screen.queryByLabelText('استقبال طلبات الاستشارة')).toBeNull();
  });

  it('toggling the switch sends the explicit availability value', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue({
      pharmacistProfileId: approvedProfile.id,
      isAvailableForRequests: false,
      verificationStatus: 'Approved',
    });
    renderWithProviders(<PharmacistProfileForm profile={approvedProfile} hideAvailability={false} />);

    await user.click(await screen.findByLabelText('استقبال طلبات الاستشارة'));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me/availability', {
        method: 'PUT',
        body: { isAvailable: false },
      }),
    );
  });
});
