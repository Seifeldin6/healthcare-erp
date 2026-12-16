import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { useAuthStore, type Session } from '@/app/store/authStore';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { TenantResponse } from '@/features/admin/api/adminTenantApi';
import type {
  DepartmentResponse,
  HospitalCenterResponse,
} from '../api/types';
import { HospitalsPage } from './HospitalsPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const TENANT_ID = 'tenant-1';

const tenantAdminSession: Session = {
  user: { id: 'admin-1', role: 'TenantAdmin', tenantId: TENANT_ID, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

const superAdminSession: Session = {
  user: { id: 'super-1', role: 'SuperAdmin', tenantId: null, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

const receptionSession: Session = {
  user: { id: 'rec-1', role: 'Reception', tenantId: TENANT_ID, patientId: null },
  accessToken: 'token',
  refreshToken: null,
  expiresAt: Date.now() + 3600_000,
};

function department(overrides: Partial<DepartmentResponse> = {}): DepartmentResponse {
  return {
    id: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
    hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    name: 'Cardiology Clinic',
    specialty: 'Cardiology',
    roomNumber: 'C-101',
    isActive: true,
    ...overrides,
  };
}

function hospital(overrides: Partial<HospitalCenterResponse> = {}): HospitalCenterResponse {
  return {
    id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    tenantId: TENANT_ID,
    name: 'GreenLife Specialist Hospital',
    centerType: 'Hospital',
    address: '15 El-Tahrir St, Cairo',
    phone: '+20225550100',
    allowReceptionRescheduleOrSwap: false,
    isActive: true,
    departments: [department()],
    ...overrides,
  };
}

function otherTenantHospital(): HospitalCenterResponse {
  return hospital({
    id: 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee',
    tenantId: 'tenant-2',
    name: 'Other Tenant Hospital',
    address: '99 Elsewhere Ave',
    phone: '+20225550999',
    allowReceptionRescheduleOrSwap: true,
    departments: [
      department({
        id: 'ffffffff-ffff-ffff-ffff-ffffffffffff',
        hospitalCenterId: 'eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee',
        name: 'Oncology Clinic',
        specialty: 'Oncology',
        roomNumber: 'O-101',
      }),
    ],
  });
}

function tenant(overrides: Partial<TenantResponse> = {}): TenantResponse {
  return {
    id: TENANT_ID,
    name: 'GreenLife Healthcare',
    tenantType: 'Hospital',
    subscriptionPlan: 'Enterprise',
    subscriptionStatus: 'Active',
    subscriptionExpiresAtUtc: '2027-12-09T00:00:00Z',
    isActive: true,
    createdAtUtc: '2026-01-01T00:00:00Z',
    ...overrides,
  };
}

function page<T>(items: T[], totalCount = items.length): PagedResult<T> {
  return {
    items,
    totalCount,
    pageNumber: 1,
    pageSize: 10,
    totalPages: Math.max(1, Math.ceil(totalCount / 10)),
  };
}

function setSession(session: Session) {
  useAuthStore.getState().clearSession();
  useAuthStore.getState().setSession(session);
}

beforeEach(() => {
  vi.clearAllMocks();
  sessionStorage.clear();
  setSession(tenantAdminSession);
});

describe('HospitalsPage', () => {
  it('lists hospitals with type, departments and the reception flag, and notes a partial first page', async () => {
    mockApiFetch.mockResolvedValue(
      page(
        [
          hospital(),
          hospital({
            id: 'cccccccc-cccc-cccc-cccc-cccccccccccc',
            name: 'North Clinic',
            centerType: 'Clinic',
            address: null,
            phone: null,
            allowReceptionRescheduleOrSwap: true,
            departments: [],
          }),
        ],
        25,
      ),
    );
    renderWithProviders(<HospitalsPage />);

    expect(await screen.findByText('المستشفيات والمراكز')).toBeTruthy();
    expect(await screen.findByText('GreenLife Specialist Hospital')).toBeTruthy();
    expect(screen.getByText('North Clinic')).toBeTruthy();
    expect(screen.getByText('مستشفى')).toBeTruthy();
    expect(screen.getByText('عيادة')).toBeTruthy();
    expect(screen.getByText('Cardiology Clinic')).toBeTruthy();
    expect(screen.getByText('لا توجد أقسام')).toBeTruthy();
    expect(screen.getByText('غير مسموح للاستقبال')).toBeTruthy();
    expect(screen.getByText('مسموح للاستقبال')).toBeTruthy();
    // useHospitals() fetches pageSize 100, so the note only shows
    // when the tenant has more than 100 hospitals.
    expect(
      screen.getByText('يُعرض أول 2 من أصل 25 مستشفى — القائمة تعرض الصفحة الأولى فقط.'),
    ).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/hospitals', {
      query: { pageNumber: 1, pageSize: 100 },
    });
  });

  it('TenantAdmin sees only his own tenant hospitals — another tenant hospital, its departments and its toggle never render', async () => {
    mockApiFetch.mockResolvedValue(page([hospital(), otherTenantHospital()]));
    renderWithProviders(<HospitalsPage />);

    expect(await screen.findByText('GreenLife Specialist Hospital')).toBeTruthy();
    // Nothing of the other tenant's hospital renders: not its name,
    // address or phone, not its departments, not its reception badge.
    expect(screen.queryByText('Other Tenant Hospital')).toBeNull();
    expect(screen.queryByText(/99 Elsewhere Ave/)).toBeNull();
    expect(screen.queryByText('Oncology Clinic')).toBeNull();
    expect(screen.queryByText('مسموح للاستقبال')).toBeNull();
    // Only the own hospital's reception switch and departments
    // button render — the other hospital's toggle is gone with it.
    expect(screen.getAllByRole('switch')).toHaveLength(1);
    expect(screen.getAllByRole('button', { name: 'الأقسام' })).toHaveLength(1);
  });

  it('SuperAdmin still sees the full directory, including other tenants hospitals', async () => {
    setSession(superAdminSession);
    mockApiFetch.mockResolvedValue(page([hospital(), otherTenantHospital()]));
    renderWithProviders(<HospitalsPage />);

    expect(await screen.findByText('GreenLife Specialist Hospital')).toBeTruthy();
    expect(screen.getByText('Other Tenant Hospital')).toBeTruthy();
    expect(screen.getByText('Oncology Clinic')).toBeTruthy();
    expect(screen.getByText('مسموح للاستقبال')).toBeTruthy();
    expect(screen.getAllByRole('switch')).toHaveLength(2);
  });

  it('TenantAdmin with no hospitals of his own sees the empty state, not the other tenant directory', async () => {
    mockApiFetch.mockResolvedValue(page([otherTenantHospital()]));
    renderWithProviders(<HospitalsPage />);

    expect(await screen.findByText('لا توجد مستشفيات بعد')).toBeTruthy();
    expect(screen.getByText('عند إضافة مستشفى ستظهر هنا مع أقسامها.')).toBeTruthy();
    expect(screen.queryByText('Other Tenant Hospital')).toBeNull();
    expect(screen.queryByText('Oncology Clinic')).toBeNull();
    expect(screen.queryByRole('switch')).toBeNull();
    expect(screen.queryByRole('button', { name: 'الأقسام' })).toBeNull();
  });

  it('toggling the reception switch PUTs the new value explicitly', async () => {
    const user = userEvent.setup();
    let current = hospital();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string; body?: unknown }) => {
      if (options?.method === 'PUT') {
        current = { ...current, ...(options.body as { allowReceptionRescheduleOrSwap: boolean }) };
        return Promise.resolve(current);
      }
      return Promise.resolve(page([current]));
    });
    renderWithProviders(<HospitalsPage />);
    expect(await screen.findByText('GreenLife Specialist Hospital')).toBeTruthy();

    const toggle = screen.getByRole('switch') as HTMLInputElement;
    expect(toggle.checked).toBe(false);
    await user.click(toggle);

    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/hospitals/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/settings',
      {
        method: 'PUT',
        body: { allowReceptionRescheduleOrSwap: true, reason: null },
      },
    );
    expect(await screen.findByText('تم حفظ الإعدادات.')).toBeTruthy();
    await waitFor(() => expect(toggle.checked).toBe(true));
  });

  it('a 403 on the settings toggle toasts the friendly forbidden message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'PUT') {
        return Promise.reject(new ApiError(403, 'Forbidden.', { code: 'FORBIDDEN' }));
      }
      return Promise.resolve(page([hospital()]));
    });
    renderWithProviders(<HospitalsPage />);
    expect(await screen.findByText('GreenLife Specialist Hospital')).toBeTruthy();

    await user.click(screen.getByRole('switch'));
    expect(
      await screen.findByText('ليس لديك صلاحية لتنفيذ هذا الإجراء.'),
    ).toBeTruthy();
  });

  it('TenantAdmin sees the hospitals page but NO create button (hospital creation is SuperAdmin-only)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([hospital()]));
    renderWithProviders(<HospitalsPage />);
    expect(await screen.findByText('GreenLife Specialist Hospital')).toBeTruthy();

    // No create button — and so no way to open the create dialog.
    expect(
      screen.queryByRole('button', { name: 'إضافة مستشفى' }),
    ).toBeNull();
    // Everything else a TenantAdmin manages stays: the reception
    // toggle and the departments dialog (with its create form).
    expect(screen.getByRole('switch')).toBeTruthy();
    await user.click(
      screen.getByRole('button', { name: 'الأقسام' }),
    );
    expect(
      await screen.findByRole('textbox', { name: 'اسم القسم' }),
    ).toBeTruthy();
    expect(
      mockApiFetch.mock.calls.filter(([, o]) => o?.method === 'POST').length,
    ).toBe(0);
  });

  it('SuperAdmin creating a hospital can pick a tenant, which is sent as tenantId', async () => {
    const user = userEvent.setup();
    setSession(superAdminSession);
    mockApiFetch.mockImplementation((path: string, options?: { method?: string; body?: unknown }) => {
      if (path === '/admin/tenants') return Promise.resolve(page([tenant()]));
      if (options?.method === 'POST') {
        return Promise.resolve(hospital({ name: 'Tenant Hospital', tenantId: TENANT_ID }));
      }
      return Promise.resolve(page([hospital()]));
    });
    renderWithProviders(<HospitalsPage />);
    expect(await screen.findByText('GreenLife Specialist Hospital')).toBeTruthy();

    await user.click(
      screen.getByRole('button', { name: 'إضافة مستشفى' }),
    );
    await user.type(
      screen.getByRole('textbox', { name: 'اسم المستشفى' }),
      'Tenant Hospital',
    );
    await user.click(
      screen.getByRole('combobox', { name: 'المؤسسة' }),
    );
    await user.click(screen.getByRole('option', { name: 'GreenLife Healthcare' }));
    await user.click(
      screen.getByRole('button', { name: 'حفظ' }),
    );

    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/hospitals',
      expect.objectContaining({
        method: 'POST',
        body: expect.objectContaining({
          name: 'Tenant Hospital',
          tenantId: TENANT_ID,
          // New hospitals default the reception permission ON.
          allowReceptionRescheduleOrSwap: true,
        }),
      }),
    );
  });

  it('create dialog defaults the reception permission ON, and it can still be turned off', async () => {
    const user = userEvent.setup();
    setSession(superAdminSession);
    mockApiFetch.mockImplementation((path: string, options?: { method?: string; body?: unknown }) => {
      if (path === '/admin/tenants') return Promise.resolve(page([tenant()]));
      if (options?.method === 'POST') {
        return Promise.resolve(hospital({ name: 'Opt-out Hospital', tenantId: TENANT_ID }));
      }
      return Promise.resolve(page([hospital()]));
    });
    renderWithProviders(<HospitalsPage />);
    expect(await screen.findByText('GreenLife Specialist Hospital')).toBeTruthy();

    await user.click(
      screen.getByRole('button', { name: 'إضافة مستشفى' }),
    );
    const dialog = screen.getByRole('dialog');
    const toggle = within(dialog).getByRole('switch') as HTMLInputElement;
    // Default ON for new hospitals.
    expect(toggle.checked).toBe(true);
    expect(toggle.disabled).toBe(false);

    await user.type(
      screen.getByRole('textbox', { name: 'اسم المستشفى' }),
      'Opt-out Hospital',
    );
    // SuperAdmin can still turn it off per hospital when creating.
    await user.click(toggle);
    expect(toggle.checked).toBe(false);
    await user.click(
      screen.getByRole('button', { name: 'حفظ' }),
    );

    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/hospitals',
      expect.objectContaining({
        method: 'POST',
        body: expect.objectContaining({
          name: 'Opt-out Hospital',
          allowReceptionRescheduleOrSwap: false,
        }),
      }),
    );
  });

  it('departments dialog lists departments and creates one', async () => {
    const user = userEvent.setup();
    let current = hospital();
    mockApiFetch.mockImplementation((path: string, options?: { method?: string; body?: unknown }) => {
      if (options?.method === 'POST' && path.includes('/departments')) {
        const created = department({
          id: 'dddddddd-dddd-dddd-dddd-dddddddddddd',
          name: 'Orthopedics Clinic',
          specialty: 'Orthopedics',
          roomNumber: 'O-204',
        });
        current = { ...current, departments: [...current.departments, created] };
        return Promise.resolve(created);
      }
      return Promise.resolve(page([current]));
    });
    renderWithProviders(<HospitalsPage />);
    expect(await screen.findByText('GreenLife Specialist Hospital')).toBeTruthy();

    await user.click(
      screen.getByRole('button', { name: 'الأقسام' }),
    );
    const dialog = screen.getByRole('dialog');
    expect(await within(dialog).findByText('Cardiology Clinic')).toBeTruthy();

    await user.type(
      screen.getByRole('textbox', { name: 'اسم القسم' }),
      'Orthopedics Clinic',
    );
    await user.type(
      screen.getByRole('textbox', { name: 'التخصص' }),
      'Orthopedics',
    );
    await user.click(
      screen.getByRole('button', { name: 'إضافة قسم' }),
    );

    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/hospitals/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/departments',
      {
        method: 'POST',
        body: { name: 'Orthopedics Clinic', specialty: 'Orthopedics', roomNumber: null },
      },
    );
    expect(
      await screen.findByText('تمت إضافة القسم Orthopedics Clinic.'),
    ).toBeTruthy();
    expect(await within(dialog).findByText('Orthopedics Clinic')).toBeTruthy();
  });

  it('a non-admin role sees no create button and no settings switch', async () => {
    setSession(receptionSession);
    mockApiFetch.mockResolvedValue(page([hospital()]));
    renderWithProviders(<HospitalsPage />);

    expect(await screen.findByText('GreenLife Specialist Hospital')).toBeTruthy();
    expect(
      screen.queryByRole('button', { name: 'إضافة مستشفى' }),
    ).toBeNull();
    expect(screen.queryByRole('switch')).toBeNull();
    // Reading and the departments dialog stay available.
    expect(
      screen.getByRole('button', { name: 'الأقسام' }),
    ).toBeTruthy();
  });

  it('blank hospital name blocks submit with the required message', async () => {
    const user = userEvent.setup();
    // Only SuperAdmin can open the create dialog now.
    setSession(superAdminSession);
    mockApiFetch.mockResolvedValue(page([hospital()]));
    renderWithProviders(<HospitalsPage />);
    expect(await screen.findByText('GreenLife Specialist Hospital')).toBeTruthy();

    await user.click(
      screen.getByRole('button', { name: 'إضافة مستشفى' }),
    );
    await user.click(
      screen.getByRole('button', { name: 'حفظ' }),
    );

    expect(await screen.findByText('هذا الحقل مطلوب.')).toBeTruthy();
    expect(
      mockApiFetch.mock.calls.filter(([, o]) => o?.method === 'POST').length,
    ).toBe(0);
  });
});
