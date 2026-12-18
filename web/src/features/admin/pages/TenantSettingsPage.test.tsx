import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { useAuthStore, type Session } from '@/app/store/authStore';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { HospitalCenterResponse } from '../api/tenantSettingsApi';
import { TenantSettingsPage } from './TenantSettingsPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const TENANT_ID = 'tenant-1';

const tenantSession: Session = {
  user: { id: 'admin-1', role: 'TenantAdmin', tenantId: TENANT_ID, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

function center(overrides: Partial<HospitalCenterResponse> = {}): HospitalCenterResponse {
  return {
    id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    tenantId: TENANT_ID,
    name: 'Central Hospital',
    centerType: 'Hospital',
    address: '1 Main St',
    phone: '+201234567890',
    allowReceptionRescheduleOrSwap: false,
    isActive: true,
    departments: [
      {
        id: 'dddddddd-dddd-dddd-dddd-dddddddddddd',
        hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
        name: 'Cardiology',
        specialty: 'Cardiology',
        roomNumber: null,
        isActive: true,
      },
    ],
    ...overrides,
  };
}

function page<T>(items: T[]): PagedResult<T> {
  return { items, totalCount: items.length, pageNumber: 1, pageSize: 100, totalPages: 1 };
}

beforeEach(() => {
  vi.clearAllMocks();
  sessionStorage.clear();
  useAuthStore.getState().clearSession();
  useAuthStore.getState().setSession(tenantSession);
});

describe('TenantSettingsPage', () => {
  it('lists only the tenant’s own centers with their current value and fetches the global hospitals list', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        center(),
        center({
          id: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
          tenantId: 'other-tenant',
          name: 'Other Tenant Hospital',
          allowReceptionRescheduleOrSwap: true,
        }),
        center({
          id: 'cccccccc-cccc-cccc-cccc-cccccccccccc',
          name: 'North Branch',
          allowReceptionRescheduleOrSwap: true,
        }),
      ]),
    );
    renderWithProviders(<TenantSettingsPage />);

    expect(await screen.findByText('إعدادات المؤسسة')).toBeTruthy();
    expect(await screen.findByText('Central Hospital')).toBeTruthy();
    expect(screen.getByText('North Branch')).toBeTruthy();
    expect(screen.queryByText('Other Tenant Hospital')).toBeNull();
    // Current-value badges: one disabled, one enabled.
    expect(screen.getByText('القيمة الحالية: غير مفعّل')).toBeTruthy();
    expect(screen.getByText('القيمة الحالية: مفعّل')).toBeTruthy();
    // Two centers → the applies-to-all note shows.
    expect(screen.getByText('سيتم تطبيق التغيير على كل مراكز مؤسستك (2).')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/hospitals', {
      query: { pageNumber: 1, pageSize: 100 },
    });
  });

  it('single center: toggling on and submitting PATCHes with that center id and a null reason', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'PATCH') {
        return Promise.resolve(center({ allowReceptionRescheduleOrSwap: true }));
      }
      return Promise.resolve(page([center()]));
    });
    renderWithProviders(<TenantSettingsPage />);
    expect(await screen.findByText('Central Hospital')).toBeTruthy();

    // The switch starts off (the center's current value is false).
    // No jest-dom matchers in this project — read `.checked` directly.
    const toggle = screen.getByRole('switch') as HTMLInputElement;
    expect(toggle.checked).toBe(false);
    await user.click(toggle);
    expect(toggle.checked).toBe(true);

    await user.click(screen.getByRole('button', { name: 'حفظ الإعدادات' }));

    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/settings', {
      method: 'PATCH',
      body: {
        allowReceptionRescheduleOrSwap: true,
        hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
        reason: null,
      },
    });
    expect(await screen.findByText('تم حفظ الإعدادات.')).toBeTruthy();
  });

  it('multiple centers: submitting PATCHes with a null center id (all centers) and the typed reason', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'PATCH') {
        return Promise.resolve(center({ allowReceptionRescheduleOrSwap: true }));
      }
      return Promise.resolve(
        page([
          center(),
          center({ id: 'cccccccc-cccc-cccc-cccc-cccccccccccc', name: 'North Branch' }),
        ]),
      );
    });
    renderWithProviders(<TenantSettingsPage />);
    expect(await screen.findByText('North Branch')).toBeTruthy();

    await user.type(screen.getByLabelText('سبب التغيير'), 'Reception asked for it');
    await user.click(screen.getByRole('button', { name: 'حفظ الإعدادات' }));

    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/settings', {
      method: 'PATCH',
      body: {
        allowReceptionRescheduleOrSwap: false,
        hospitalCenterId: null,
        reason: 'Reception asked for it',
      },
    });
    expect(await screen.findByText('تم حفظ الإعدادات.')).toBeTruthy();
  });

  it('no centers for the tenant shows the no-centers empty state and no form', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        center({ tenantId: 'other-tenant', name: 'Other Tenant Hospital' }),
      ]),
    );
    renderWithProviders(<TenantSettingsPage />);

    expect(await screen.findByText('لا توجد مراكز مستشفى بعد')).toBeTruthy();
    expect(
      screen.getByText('مؤسستك ليس لها مراكز مستشفى مسجلة — لا توجد إعدادات لتغييرها.'),
    ).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'حفظ الإعدادات' })).toBeNull();
  });

  it('a 403 on submit toasts the friendly forbidden message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'PATCH') {
        return Promise.reject(
          new ApiError(403, 'You do not have permission.', { code: 'FORBIDDEN' }),
        );
      }
      return Promise.resolve(page([center()]));
    });
    renderWithProviders(<TenantSettingsPage />);
    expect(await screen.findByText('Central Hospital')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'حفظ الإعدادات' }));
    expect(await screen.findByText('ليس لديك صلاحية لتغيير هذه الإعدادات.')).toBeTruthy();
  });

  it('a 404 on submit toasts the not-found message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'PATCH') {
        return Promise.reject(
          new ApiError(404, 'No hospital found.', { code: 'HOSPITAL_NOT_FOUND' }),
        );
      }
      return Promise.resolve(page([center()]));
    });
    renderWithProviders(<TenantSettingsPage />);
    expect(await screen.findByText('Central Hospital')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'حفظ الإعدادات' }));
    expect(await screen.findByText('لا يوجد مركز مستشفى لمؤسستك.')).toBeTruthy();
    // The centers list refetches after the failed submit? No — only
    // success invalidates, so the list was fetched exactly once.
    await waitFor(() => {
      expect(
        mockApiFetch.mock.calls.filter(([p, o]) => p === '/hospital-bookings/hospitals' && !o?.method).length,
      ).toBe(1);
    });
  });
});
