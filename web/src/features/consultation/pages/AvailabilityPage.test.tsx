import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import type { PharmacistResponse } from '../api/pharmacistApi';
import { AvailabilityPage } from './AvailabilityPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function profile(overrides: Partial<PharmacistResponse>): PharmacistResponse {
  return {
    id: '55555555-5555-5555-5555-555555555555',
    userId: '22222222-2222-2222-2222-222222222222',
    tenantId: '11111111-1111-1111-1111-111111111111',
    syndicateLicenseNumber: 'PHARM-EG-2026-9876',
    issuingAuthority: null,
    licenseDocumentUrl: null,
    verificationStatus: 'Approved',
    specialization: 'HerbalAndComplementaryMedicine',
    bio: null,
    consultationFee: 150,
    isAvailableForRequests: true,
    verifiedAtUtc: '2026-10-17T09:00:00Z',
    ...overrides,
  };
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('AvailabilityPage', () => {
  it('going offline asks for confirmation first, then sends explicit false', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(profile({ isAvailableForRequests: true }));
    renderWithProviders(<AvailabilityPage />);

    expect(await screen.findByText('الحالة الحالية')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'غير متصل' }));

    expect(await screen.findByText('تغيير حالة التوفر؟')).toBeTruthy();
    expect(screen.getByText(/أثناء كونك غير متصل لن تُعيَّن لك أي استشارات جديدة/)).toBeTruthy();
    // Nothing sent yet — the confirm dialog gates the mutation.
    expect(mockApiFetch).toHaveBeenCalledTimes(1);

    await user.click(screen.getByRole('button', { name: 'تغيير الحالة' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me/availability', {
        method: 'PUT',
        body: { isAvailable: false },
      }),
    );
    expect(await screen.findByText('تم تحديث التوفر')).toBeTruthy();
  });

  it('cancelling the confirm dialog sends nothing', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(profile({ isAvailableForRequests: true }));
    renderWithProviders(<AvailabilityPage />);

    await user.click(await screen.findByRole('button', { name: 'غير متصل' }));
    await user.click(await screen.findByRole('button', { name: 'إلغاء' }));

    await waitFor(() => expect(screen.queryByText('تغيير حالة التوفر؟')).toBeNull());
    expect(mockApiFetch).toHaveBeenCalledTimes(1);
  });

  it('going available sends explicit true immediately (no confirmation)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(profile({ isAvailableForRequests: false }));
    renderWithProviders(<AvailabilityPage />);

    await user.click(await screen.findByRole('button', { name: 'متاح' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me/availability', {
        method: 'PUT',
        body: { isAvailable: true },
      }),
    );
    expect(screen.queryByText('تغيير حالة التوفر؟')).toBeNull();
  });

  it('Available is disabled while the profile is not Approved, with the needsApproval warning', async () => {
    mockApiFetch.mockResolvedValue(
      profile({ verificationStatus: 'PendingReview', isAvailableForRequests: false }),
    );
    renderWithProviders(<AvailabilityPage />);

    const availableButton = await screen.findByRole('button', { name: 'متاح' });
    expect((availableButton as HTMLButtonElement).disabled).toBe(true);
    expect(screen.getByText(/ملفك لسه متوافقش عليه/)).toBeTruthy();
    // The weekly schedule card is gone (removed 2026-12-02 until the
    // backend supports weekly slots) and the time zone is pinned to Egypt.
    expect(screen.queryByText('الجدول الأسبوعي')).toBeNull();
    expect(screen.queryByText('لا توجد ساعات توفر بعد')).toBeNull();
    expect(screen.getByText('المنطقة الزمنية')).toBeTruthy();
    expect(screen.getByText(/مصر — Africa\/Cairo:/)).toBeTruthy();
    expect(screen.getByText(/الوقت الحالي في مصر:/)).toBeTruthy();
  });

  it('the Egypt time-zone strip renders for an approved profile, and no weekly schedule card exists', async () => {
    mockApiFetch.mockResolvedValue(profile({ isAvailableForRequests: true }));
    renderWithProviders(<AvailabilityPage />);

    expect(await screen.findByText('الحالة الحالية')).toBeTruthy();
    expect(screen.getByText('المنطقة الزمنية')).toBeTruthy();
    expect(screen.getByText(/مصر — Africa\/Cairo:/)).toBeTruthy();
    expect(screen.getByText(/الوقت الحالي في مصر:/)).toBeTruthy();
    expect(screen.queryByText('الجدول الأسبوعي')).toBeNull();
    expect(screen.queryByText('لا توجد ساعات توفر بعد')).toBeNull();
  });

  it('the time zone stays Egypt even when the device zone is different', async () => {
    // The page never reads the device zone anymore — pinning it to
    // America/New_York must not change anything it shows.
    const resolvedOptionsSpy = vi
      .spyOn(Intl.DateTimeFormat.prototype, 'resolvedOptions')
      .mockReturnValue({
        locale: 'en-US',
        calendar: 'gregory',
        numberingSystem: 'latn',
        timeZone: 'America/New_York',
        year: 'numeric',
        month: 'numeric',
        day: 'numeric',
      } as Intl.ResolvedDateTimeFormatOptions);
    try {
      mockApiFetch.mockResolvedValue(profile({ isAvailableForRequests: true }));
      renderWithProviders(<AvailabilityPage />);

      expect(await screen.findByText('الحالة الحالية')).toBeTruthy();
      expect(screen.getByText(/مصر — Africa\/Cairo:/)).toBeTruthy();
      expect(screen.queryByText(/America\/New_York/)).toBeNull();
    } finally {
      resolvedOptionsSpy.mockRestore();
    }
  });

  it('a 404 renders the create-profile form, not an error screen', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(404, 'Pharmacist profile not found.'));
    renderWithProviders(<AvailabilityPage />);

    expect(await screen.findByText('إنشاء ملف صيدلي')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'غير متصل' })).toBeNull();
    expect(screen.queryByText('إعادة المحاولة')).toBeNull();
  });

  it('a server error renders the error state with retry', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Internal Server Error'));
    renderWithProviders(<AvailabilityPage />);

    expect(await screen.findByRole('button', { name: 'إعادة المحاولة' })).toBeTruthy();
  });
});
