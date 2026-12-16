import { beforeEach, describe, expect, it, vi } from 'vitest';
import { renderHook, screen, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { I18nextProvider } from 'react-i18next';
import type { ReactNode } from 'react';
import i18n from '@/shared/i18n';
import { ToastProvider } from '@/shared/components/ToastProvider';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import {
  consultationKeys,
  consultantProfileKey,
  type ConsultantResponse,
} from '../api/consultantApi';
import {
  usePharmacistProfile,
  useSavePharmacistProfile,
  useUpdateAvailability,
} from './usePharmacistProfile';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const approvedProfile: ConsultantResponse = {
  id: '55555555-5555-5555-5555-555555555555',
  userId: '22222222-2222-2222-2222-222222222222',
  tenantId: '11111111-1111-1111-1111-111111111111',
  syndicateLicenseNumber: 'PHARM-EG-2026-9876',
  issuingAuthority: null,
  licenseDocumentUrl: null,
  verificationStatus: 'Approved',
  specialization: 'HerbalAndComplementaryMedicine',
  subscriptionStatus: 'Active',
  bio: null,
  consultationFee: 150,
  isAvailableForRequests: true,
  verifiedAtUtc: '2026-10-17T09:00:00Z',
};

function createClient() {
  return new QueryClient({
    defaultOptions: { queries: { retry: false }, mutations: { retry: false } },
  });
}

function wrapper(client: QueryClient) {
  return function Wrapper({ children }: { children: ReactNode }) {
    return (
      <I18nextProvider i18n={i18n}>
        <QueryClientProvider client={client}>
          <ToastProvider>{children}</ToastProvider>
        </QueryClientProvider>
      </I18nextProvider>
    );
  };
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('usePharmacistProfile', () => {
  it('returns the profile on success', async () => {
    mockApiFetch.mockResolvedValue(approvedProfile);
    const { result } = renderHook(() => usePharmacistProfile(), { wrapper: wrapper(createClient()) });

    await waitFor(() => expect(result.current.isSuccess).toBe(true));
    expect(result.current.data).toEqual(approvedProfile);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me');
  });

  it('surfaces the 404 (no profile yet) as an ApiError the page can branch on', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(404, 'Pharmacist profile not found.'));
    const { result } = renderHook(() => usePharmacistProfile(), { wrapper: wrapper(createClient()) });

    await waitFor(() => expect(result.current.isError).toBe(true));
    expect(result.current.error).toBeInstanceOf(ApiError);
    expect((result.current.error as ApiError).status).toBe(404);
  });
});

describe('useUpdateAvailability', () => {
  it('sends the explicit value and invalidates the profile AND dashboard queries, then toasts', async () => {
    const client = createClient();
    const invalidateSpy = vi.spyOn(client, 'invalidateQueries');
    mockApiFetch.mockResolvedValue({
      consultantProfileId: approvedProfile.id,
      isAvailableForRequests: false,
      verificationStatus: 'Approved',
    });
    const { result } = renderHook(() => useUpdateAvailability(), { wrapper: wrapper(client) });

    result.current.mutate(false);

    await waitFor(() => expect(result.current.isSuccess).toBe(true));
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me/availability', {
      method: 'PUT',
      body: { isAvailable: false },
    });
    expect(invalidateSpy).toHaveBeenCalledWith({ queryKey: consultantProfileKey });
    expect(invalidateSpy).toHaveBeenCalledWith({ queryKey: consultationKeys.dashboard });
    expect(await screen.findByText('تم تحديث التوفر')).toBeTruthy();
  });

  it('toasts the error message on failure', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(400, 'Only approved pharmacists can set availability to true.'));
    const { result } = renderHook(() => useUpdateAvailability(), { wrapper: wrapper(createClient()) });

    result.current.mutate(true);

    await waitFor(() => expect(result.current.isError).toBe(true));
    expect(await screen.findByText('Only approved pharmacists can set availability to true.')).toBeTruthy();
  });
});

describe('useSavePharmacistProfile', () => {
  it('creates with POST when isCreate and invalidates the profile query', async () => {
    const client = createClient();
    const invalidateSpy = vi.spyOn(client, 'invalidateQueries');
    mockApiFetch.mockResolvedValue(approvedProfile);
    const { result } = renderHook(() => useSavePharmacistProfile(), { wrapper: wrapper(client) });

    result.current.mutate({
      data: { syndicateLicenseNumber: 'PHARM-EG-2026-9876', specialization: 'ClinicalPharmacy', consultationFee: 100 },
      isCreate: true,
    });

    await waitFor(() => expect(result.current.isSuccess).toBe(true));
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me/profile', {
      method: 'POST',
      body: { syndicateLicenseNumber: 'PHARM-EG-2026-9876', specialization: 'ClinicalPharmacy', consultationFee: 100 },
    });
    expect(invalidateSpy).toHaveBeenCalledWith({ queryKey: consultantProfileKey });
    expect(await screen.findByText('تم إنشاء ملف الاستشاري/صيدلي')).toBeTruthy();
  });

  it('updates with PUT when not creating', async () => {
    mockApiFetch.mockResolvedValue(approvedProfile);
    const { result } = renderHook(() => useSavePharmacistProfile(), { wrapper: wrapper(createClient()) });

    result.current.mutate({ data: { bio: 'New bio.' }, isCreate: false });

    await waitFor(() => expect(result.current.isSuccess).toBe(true));
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me/profile', {
      method: 'PUT',
      body: { bio: 'New bio.' },
    });
    expect(await screen.findByText('تم حفظ ملف الاستشاري/صيدلي')).toBeTruthy();
  });
});
