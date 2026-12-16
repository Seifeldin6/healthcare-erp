import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import type { AdminUserResponse } from '../api/adminSuperadminApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import { SuperadminsPage } from './SuperadminsPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function superadmin(overrides: Partial<AdminUserResponse> = {}): AdminUserResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    tenantId: null,
    email: 'admin@example.com',
    phoneNumber: '+201234567890',
    fullName: 'First Admin',
    role: 'SuperAdmin',
    isActive: true,
    createdAtUtc: '2026-12-08T20:00:00Z',
    ...overrides,
  };
}

const second = superadmin({
  id: '33333333-3333-3333-3333-333333333333',
  email: 'second@example.com',
  phoneNumber: '+201998887776',
  fullName: 'Second Admin',
  isActive: false,
  createdAtUtc: '2026-12-07T10:00:00Z',
});

const created = superadmin({
  id: '22222222-2222-2222-2222-222222222222',
  email: 'new.admin@example.com',
  phoneNumber: '+201112223334',
  fullName: 'New Admin',
});

function page<T>(items: T[], pageNumber = 1, totalPages = 1, totalCount = items.length): PagedResult<T> {
  return { items, totalCount, pageNumber, pageSize: 20, totalPages };
}

/** Routes apiFetch by method: list GET, create POST, status PATCH. */
function mockBackend() {
  mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
    if (options?.method === 'POST') return Promise.resolve(created);
    if (options?.method === 'PATCH') {
      const id = path.split('/')[3];
      const target = [superadmin(), second].find((u) => u.id === id) ?? superadmin();
      return Promise.resolve({ ...target, isActive: !target.isActive });
    }
    return Promise.resolve(page([superadmin(), second]));
  });
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('SuperadminsPage', () => {
  it('renders the accounts: name + email, phone, status badge, created date, action button', async () => {
    mockBackend();
    renderWithProviders(<SuperadminsPage />);

    expect(await screen.findByText('السوبر أدمنز')).toBeTruthy();
    expect(screen.getByText('السوبر أدمنز في المنصة — الأحدث أولًا.')).toBeTruthy();
    // Await a row first: the query resolves after the header renders
    // (same rule as the history-page tests).
    expect(await screen.findByText('First Admin')).toBeTruthy();
    expect(screen.getByText('admin@example.com')).toBeTruthy();
    expect(screen.getByText('+201234567890')).toBeTruthy();
    expect(screen.getByText('نشط')).toBeTruthy();
    expect(screen.getByText('Second Admin')).toBeTruthy();
    expect(screen.getByText('second@example.com')).toBeTruthy();
    expect(screen.getByText('غير فعّال')).toBeTruthy();
    // Created dates (ar-EG medium date renders numerically here,
    // e.g. ٠٨‏/١٢‏/٢٠٢٦) — the year in Arabic-Indic digits is enough.
    expect(screen.getAllByText(/٢٠٢٦/)).toHaveLength(2);
    expect(screen.getByRole('button', { name: 'إيقاف' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'تفعيل' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'إضافة سوبر أدمن' })).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/superadmins', {
      query: { pageNumber: 1, pageSize: 20 },
    });
  });

  it('an empty list shows the empty state', async () => {
    mockApiFetch.mockResolvedValue(page([]));
    renderWithProviders(<SuperadminsPage />);
    expect(await screen.findByText('لسه مفيش سوبر أدمنز')).toBeTruthy();
    expect(screen.getByText('لما يتضاف سوبر أدمن جديد هيظهر هنا.')).toBeTruthy();
  });

  it('an error shows the error state and retry refetches', async () => {
    const user = userEvent.setup();
    mockApiFetch
      .mockRejectedValueOnce(new ApiError(500, 'Server error.'))
      .mockResolvedValueOnce(page([superadmin()]));
    renderWithProviders(<SuperadminsPage />);
    expect(await screen.findByText('حدث خطأ ما. تحقق من الاتصال وحاول مرة أخرى.')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByText('First Admin')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledTimes(2);
  });

  it('paginates: next fetches page 2, previous fetches page 1 again', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { query?: { pageNumber?: number } }) => {
      const p = options?.query?.pageNumber ?? 1;
      return Promise.resolve(
        page(
          p === 1
            ? [superadmin()]
            : [superadmin({ id: '55555555-5555-5555-5555-555555555555', fullName: 'Page Two Admin' })],
          p,
          2,
          2,
        ),
      );
    });
    renderWithProviders(<SuperadminsPage />);
    expect(await screen.findByText('First Admin')).toBeTruthy();
    expect(screen.getByText(/صفحة 1 من 2/)).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'التالية' }));
    expect(await screen.findByText('Page Two Admin')).toBeTruthy();
    expect(screen.getByText(/صفحة 2 من 2/)).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/superadmins', {
      query: { pageNumber: 2, pageSize: 20 },
    });

    await user.click(screen.getByRole('button', { name: 'السابقة' }));
    expect(await screen.findByText('First Admin')).toBeTruthy();
  });

  it('create flow: dialog opens, submit creates the account, success shows and the list refetches', async () => {
    const user = userEvent.setup();
    mockBackend();
    renderWithProviders(<SuperadminsPage />);
    expect(await screen.findByText('First Admin')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إضافة سوبر أدمن' }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByLabelText(/الاسم الكامل/), 'New Admin');
    await user.type(within(dialog).getByLabelText(/البريد الإلكتروني/), 'new.admin@example.com');
    await user.type(within(dialog).getByLabelText(/رقم الهاتف/), '+201112223334');
    await user.type(within(dialog).getByLabelText(/كلمة المرور/), 'secret123');
    await user.click(within(dialog).getByRole('button', { name: 'إنشاء سوبر أدمن' }));

    expect(await screen.findByText('تم إنشاء حساب سوبر أدمن لـ New Admin.')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/superadmins', {
      method: 'POST',
      body: {
        email: 'new.admin@example.com',
        phoneNumber: '+201112223334',
        password: 'secret123',
        fullName: 'New Admin',
        reason: null,
      },
    });
    // The list refetched after the create (initial GET + refetch).
    const listCalls = mockApiFetch.mock.calls.filter(
      (c) => c[0] === '/admin/superadmins' && (c[1] as { method?: string } | undefined)?.method === undefined,
    );
    expect(listCalls.length).toBe(2);
  });

  it('deactivate flow: confirm dialog names the account, PATCH sends isActive false, success shows', async () => {
    const user = userEvent.setup();
    mockBackend();
    renderWithProviders(<SuperadminsPage />);
    expect(await screen.findByText('First Admin')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إيقاف' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByRole('heading', { name: 'إيقاف' })).toBeTruthy();
    expect(within(dialog).getByText('First Admin — admin@example.com')).toBeTruthy();
    await user.click(within(dialog).getByRole('button', { name: 'إيقاف' }));

    await vi.waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/admin/superadmins/11111111-1111-1111-1111-111111111111/status',
        { method: 'PATCH', body: { isActive: false, reason: null } },
      ),
    );
    expect(await screen.findByText('تم تحديث الحالة.')).toBeTruthy();
  });

  it('activate flow: an inactive account PATCHes isActive true', async () => {
    const user = userEvent.setup();
    mockBackend();
    renderWithProviders(<SuperadminsPage />);
    expect(await screen.findByText('Second Admin')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'تفعيل' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'تفعيل' }));

    await vi.waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/admin/superadmins/33333333-3333-3333-3333-333333333333/status',
        { method: 'PATCH', body: { isActive: true, reason: null } },
      ),
    );
    expect(await screen.findByText('تم تحديث الحالة.')).toBeTruthy();
  });

  it('409 CANNOT_DEACTIVATE_SELF shows the friendly message', async () => {
    const user = userEvent.setup();
    mockBackend();
    renderWithProviders(<SuperadminsPage />);
    expect(await screen.findByText('First Admin')).toBeTruthy();

    // Queue the rejection AFTER the list resolved, so it lands on the
    // PATCH — not on the list GET.
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(409, 'You cannot deactivate your own SuperAdmin account.', {
        code: 'CANNOT_DEACTIVATE_SELF',
        message: 'You cannot deactivate your own SuperAdmin account.',
      }),
    );

    await user.click(screen.getByRole('button', { name: 'إيقاف' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'إيقاف' }));
    expect(await screen.findByText('لا يمكنك إيقاف حسابك الخاص.')).toBeTruthy();
  });

  it('409 LAST_SUPERADMIN_PROTECTED shows the friendly message', async () => {
    const user = userEvent.setup();
    mockBackend();
    renderWithProviders(<SuperadminsPage />);
    expect(await screen.findByText('First Admin')).toBeTruthy();

    // Queue the rejection AFTER the list resolved, so it lands on the
    // PATCH — not on the list GET.
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(409, 'Cannot deactivate the last remaining active SuperAdmin account.', {
        code: 'LAST_SUPERADMIN_PROTECTED',
        message: 'Cannot deactivate the last remaining active SuperAdmin account.',
      }),
    );

    await user.click(screen.getByRole('button', { name: 'إيقاف' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'إيقاف' }));
    expect(await screen.findByText('لا يمكن إيقاف آخر سوبر أدمن نشط.')).toBeTruthy();
  });

  it('404 USER_NOT_FOUND shows the friendly message and the list refetches (stale row dropped)', async () => {
    const user = userEvent.setup();
    mockBackend();
    renderWithProviders(<SuperadminsPage />);
    expect(await screen.findByText('First Admin')).toBeTruthy();

    // Queue the rejection AFTER the list resolved, so it lands on the
    // PATCH — not on the list GET.
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(404, 'SuperAdmin account could not be found.', {
        code: 'USER_NOT_FOUND',
        message: 'SuperAdmin account could not be found.',
      }),
    );

    await user.click(screen.getByRole('button', { name: 'إيقاف' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'إيقاف' }));
    expect(await screen.findByText('الحساب غير موجود.')).toBeTruthy();
    // The 404 invalidates the list, so the GET runs again.
    await vi.waitFor(() =>
      expect(
        mockApiFetch.mock.calls.filter(
          (c) =>
            c[0] === '/admin/superadmins' &&
            (c[1] as { method?: string } | undefined)?.method === undefined,
        ).length,
      ).toBeGreaterThan(1),
    );
  });
});
