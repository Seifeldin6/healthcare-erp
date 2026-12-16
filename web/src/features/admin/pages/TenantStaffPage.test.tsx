import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { formatDateTime } from '@/shared/utils/format';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { TenantStaffResponse } from '../api/tenantStaffApi';
import { TenantStaffPage } from './TenantStaffPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function staff(overrides: Partial<TenantStaffResponse> = {}): TenantStaffResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    tenantId: '22222222-2222-2222-2222-222222222222',
    email: 'doctor@example.com',
    phoneNumber: '+201234567890',
    fullName: 'Dr. Staff Member',
    role: 'Doctor',
    isActive: true,
    createdAtUtc: '2026-12-09T08:00:00Z',
    ...overrides,
  };
}

function page<T>(items: T[], pageNumber = 1, totalPages = 1, totalCount = items.length): PagedResult<T> {
  return { items, totalCount, pageNumber, pageSize: 20, totalPages };
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('TenantStaffPage', () => {
  it('renders the tenant staff: name + email, phone, role, status, created', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        staff(),
        staff({
          id: '33333333-3333-3333-3333-333333333333',
          fullName: 'Nurse Second',
          email: 'nurse@example.com',
          phoneNumber: '+201111111111',
          role: 'Nurse',
          isActive: false,
          createdAtUtc: '2026-12-08T09:30:00Z',
        }),
      ]),
    );
    renderWithProviders(<TenantStaffPage />);

    expect(await screen.findByText('موظفي المؤسسة')).toBeTruthy();
    // The rows arrive with the async query — wait for the first one.
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();
    expect(screen.getByText('doctor@example.com')).toBeTruthy();
    expect(screen.getByText('+201234567890')).toBeTruthy();
    expect(screen.getByText('طبيب')).toBeTruthy();
    expect(screen.getByText('فعّال')).toBeTruthy();
    expect(screen.getByText(formatDateTime('2026-12-09T08:00:00Z', 'ar'))).toBeTruthy();
    expect(screen.getByText('Nurse Second')).toBeTruthy();
    expect(screen.getByText('ممرض')).toBeTruthy();
    expect(screen.getByText('غير فعّال')).toBeTruthy();
    // Per-row action: deactivate the active row, activate the inactive one.
    expect(screen.getByRole('button', { name: 'إيقاف' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'تفعيل' })).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/staff', {
      query: { pageNumber: 1, pageSize: 20 },
    });
  });

  it('an empty list shows the empty state', async () => {
    mockApiFetch.mockResolvedValue(page([]));
    renderWithProviders(<TenantStaffPage />);
    expect(await screen.findByText('لسه مفيش موظفين')).toBeTruthy();
    expect(screen.getByText('لما يتضاف موظفون لمؤسستك هيظهروا هنا.')).toBeTruthy();
  });

  it('a 403 (no tenant context — e.g. a SuperAdmin) shows the error state and retry refetches', async () => {
    const user = userEvent.setup();
    let staffCalls = 0;
    mockApiFetch.mockImplementation((path: string) => {
      if (path === '/tenant/staff') {
        staffCalls += 1;
        return staffCalls === 1
          ? Promise.reject(new ApiError(403, 'Tenant context is missing for this account.', { code: 'FORBIDDEN' }))
          : Promise.resolve(page([staff()]));
      }
      return Promise.resolve(page([]));
    });
    renderWithProviders(<TenantStaffPage />);
    expect(await screen.findByText('حدث خطأ ما. تحقق من الاتصال وحاول مرة أخرى.')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();
    expect(staffCalls).toBe(2);
  });

  it('paginates: next fetches page 2, previous fetches page 1 again', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { query?: { pageNumber?: number } }) => {
      const p = options?.query?.pageNumber ?? 1;
      return Promise.resolve(
        page(
          p === 1
            ? [staff()]
            : [staff({ id: '44444444-4444-4444-4444-444444444444', fullName: 'Dr. Page Two' })],
          p,
          2,
          2,
        ),
      );
    });
    renderWithProviders(<TenantStaffPage />);
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();
    expect(screen.getByText(/صفحة 1 من 2/)).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'التالية' }));
    expect(await screen.findByText('Dr. Page Two')).toBeTruthy();
    expect(screen.getByText(/صفحة 2 من 2/)).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/staff', {
      query: { pageNumber: 2, pageSize: 20 },
    });

    await user.click(screen.getByRole('button', { name: 'السابقة' }));
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();
  });

  it('role filter sends the role server-side and resets to page 1', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { query?: { pageNumber?: number; role?: string } }) => {
      const p = options?.query?.pageNumber ?? 1;
      return Promise.resolve(
        page(
          p === 1
            ? [staff()]
            : [staff({ id: '44444444-4444-4444-4444-444444444444', fullName: 'Dr. Page Two' })],
          p,
          2,
          2,
        ),
      );
    });
    renderWithProviders(<TenantStaffPage />);
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'التالية' }));
    expect(await screen.findByText('Dr. Page Two')).toBeTruthy();

    await user.click(screen.getByRole('combobox', { name: 'الدور' }));
    await user.click(screen.getByRole('option', { name: 'ممرض' }));
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/staff', {
      query: { pageNumber: 1, pageSize: 20, role: 'Nurse' },
    });
  });

  it('status filter sends isActive server-side', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([staff()]));
    renderWithProviders(<TenantStaffPage />);
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();

    await user.click(screen.getByRole('combobox', { name: 'الحالة' }));
    await user.click(screen.getByRole('option', { name: 'غير فعّال' }));
    await vi.waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/tenant/staff', {
        query: { pageNumber: 1, pageSize: 20, isActive: false },
      });
    });
  });

  it('create flow: dialog submit POSTs, toasts success, closes the dialog and refreshes the list', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'POST') return Promise.resolve(staff());
      return Promise.resolve(page([staff()]));
    });
    renderWithProviders(<TenantStaffPage />);
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إضافة ممرض' }));
    await user.type(screen.getByLabelText(/الاسم الكامل/), 'Dr. New Staff');
    await user.type(screen.getByLabelText(/البريد الإلكتروني/), 'new@example.com');
    await user.type(screen.getByLabelText(/رقم الهاتف/), '+201234567890');
    await user.type(screen.getByLabelText(/كلمة المرور/), 'secret123');
    await user.click(screen.getByRole('button', { name: 'إنشاء حساب موظف' }));

    expect(await screen.findByText('تم إنشاء حساب موظف لـ Dr. Staff Member.')).toBeTruthy();
    // The dialog unmounts after its exit transition — wait for it.
    await waitFor(() => {
      expect(screen.queryByRole('button', { name: 'إنشاء حساب موظف' })).toBeNull();
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/staff', {
      method: 'POST',
      body: {
        email: 'new@example.com',
        phoneNumber: '+201234567890',
        password: 'secret123',
        fullName: 'Dr. New Staff',
        role: 'Nurse',
        reason: null,
      },
    });
    // The list refetched after the create (initial load + refetch).
    expect(mockApiFetch.mock.calls.filter(([p, o]) => p === '/tenant/staff' && !o?.method).length).toBe(2);
  });

  it('a 409 EMAIL_ALREADY_EXISTS on create toasts the friendly message and keeps the dialog open', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'POST') {
        return Promise.reject(
          new ApiError(409, 'This email address is already registered.', {
            code: 'EMAIL_ALREADY_EXISTS',
          }),
        );
      }
      return Promise.resolve(page([staff()]));
    });
    renderWithProviders(<TenantStaffPage />);
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إضافة ممرض' }));
    await user.type(screen.getByLabelText(/الاسم الكامل/), 'Dr. New Staff');
    await user.type(screen.getByLabelText(/البريد الإلكتروني/), 'doctor@example.com');
    await user.type(screen.getByLabelText(/رقم الهاتف/), '+201234567890');
    await user.type(screen.getByLabelText(/كلمة المرور/), 'secret123');
    await user.click(screen.getByRole('button', { name: 'إنشاء حساب موظف' }));

    expect(await screen.findByText('البريد الإلكتروني ده مسجَّل قبل كده.')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'إنشاء حساب موظف' })).toBeTruthy();
  });

  it('deactivate flow: confirm dialog → PATCH → success toast', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'PATCH') return Promise.resolve({ ...staff(), isActive: false });
      return Promise.resolve(page([staff()]));
    });
    renderWithProviders(<TenantStaffPage />);
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إيقاف' }));
    const dialog = screen.getByRole('dialog');
    expect(within(dialog).getByText('Dr. Staff Member — doctor@example.com')).toBeTruthy();
    await user.click(within(dialog).getByRole('button', { name: 'إيقاف' }));

    expect(mockApiFetch).toHaveBeenCalledWith(`/tenant/staff/${staff().id}/status`, {
      method: 'PATCH',
      body: { isActive: false, reason: null },
    });
    expect(await screen.findByText('تم تحديث الحالة.')).toBeTruthy();
  });

  it('a 403 on status change toasts the forbidden message', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'PATCH') {
        return Promise.reject(
          new ApiError(403, 'You do not have permission to modify this user.', { code: 'FORBIDDEN' }),
        );
      }
      return Promise.resolve(page([staff()]));
    });
    renderWithProviders(<TenantStaffPage />);
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إيقاف' }));
    const dialog = screen.getByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'إيقاف' }));
    expect(await screen.findByText('ليس لديك صلاحية لإدارة هذا الحساب.')).toBeTruthy();
  });

  it('offers three add buttons: doctor, reception and nurse', async () => {
    mockApiFetch.mockResolvedValue(page([staff()]));
    renderWithProviders(<TenantStaffPage />);
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();
    expect(screen.getByRole('button', { name: 'إضافة دكتور' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'إضافة موظف استقبال' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'إضافة ممرض' })).toBeTruthy();
  });

  it('deactivating a doctor only patches the tenant staff account (no hospital-profile call)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'PATCH') return Promise.resolve({ ...staff(), isActive: false });
      return Promise.resolve(page([staff()]));
    });
    renderWithProviders(<TenantStaffPage />);
    expect(await screen.findByText('Dr. Staff Member')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'إيقاف' }));
    await user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'إيقاف' }));
    expect(await screen.findByText('تم تحديث الحالة.')).toBeTruthy();
    expect(mockApiFetch.mock.calls.some(([p]) => String(p).startsWith('/hospital-bookings/staff'))).toBe(false);
  });
});
