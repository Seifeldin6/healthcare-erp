import { beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import i18n from '@/shared/i18n';
import { ownerConsoleLocale } from '@/shared/i18n/locales/modules/ownerConsole';
import { renderWithProviders } from '@/test/render';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { TenantResponse } from '../api/adminTenantApi';
import type { AdminUserResponse } from '../api/adminUserApi';
import type { SubscriberRow } from '../api/adminConsoleApi';
import { UsersPage } from './UsersPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const SELF_ID = '99999999-9999-4999-8999-999999999999';
vi.mock('@/features/access-control/hooks/useAccess', () => ({
  useAccess: () => ({ role: 'SuperAdmin', profile: { userId: '99999999-9999-4999-8999-999999999999' } }),
}));

const mockApiFetch = vi.mocked(apiFetch);

const tenantsPage: PagedResult<TenantResponse> = {
  items: [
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
  ],
  totalCount: 2,
  pageNumber: 1,
  pageSize: 50,
  totalPages: 1,
};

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

const CONSULTANT_ID = '55555555-5555-4555-8555-555555555555';

const consultant: SubscriberRow = {
  type: 'Consultant',
  id: CONSULTANT_ID,
  name: 'Dr. Consultant',
  status: 'Active',
  isActive: true,
  createdAtUtc: '2026-11-01T00:00:00Z',
  expiresAtUtc: null,
  lastActivityAtUtc: '2026-12-10T00:00:00Z',
  daysSinceLastActivity: 2,
  contactName: 'Dr. Consultant',
  contactEmail: 'consultant@example.test',
  contactPhone: '+201000000000',
  tenantType: null,
  plan: null,
  modules: null,
  lastPaymentAtUtc: null,
  lastPaymentAmount: null,
  currency: null,
  health: null,
  specialization: 'Cardiology',
  verificationStatus: 'Approved',
  isAvailableForRequests: true,
  affiliatedTenantId: null,
  affiliatedTenantName: null,
  consultationsCompletedLast30Days: 4,
  commissionPercent: 20,
  statusReason: null,
};

const consultantsPage: PagedResult<SubscriberRow> = {
  items: [consultant],
  totalCount: 1,
  pageNumber: 1,
  pageSize: 20,
  totalPages: 1,
};

async function selectOption(user: ReturnType<typeof userEvent.setup>, label: RegExp, option: string) {
  await user.click(screen.getByRole('combobox', { name: label }));
  await user.click(await screen.findByRole('option', { name: option }));
}

beforeAll(() => {
  // The coordinator registers the module under `ownerConsole`; add it here so the test does not depend on that step.
  i18n.addResourceBundle('ar', 'translation', { ownerConsole: ownerConsoleLocale.ar }, true, true);
  i18n.addResourceBundle('en', 'translation', { ownerConsole: ownerConsoleLocale.en }, true, true);
});

beforeEach(() => {
  vi.clearAllMocks();
  mockApiFetch.mockImplementation((path: string, options?: { method?: string; body?: unknown }) => {
    if (path === '/admin/tenants') return Promise.resolve(tenantsPage);
    if (path === '/admin/console/subscribers') return Promise.resolve(consultantsPage);
    if (path.endsWith('/status') && options?.method === 'PATCH') {
      const id = path.split('/')[3]!;
      const { isActive } = options.body as { isActive: boolean };
      const base = id === CONSULTANT_ID
        ? { ...created, id, tenantId: null, fullName: 'Dr. Consultant', email: 'consultant@example.test', role: 'Consultant' }
        : { ...created, id };
      return Promise.resolve({ ...base, isActive });
    }
    return Promise.resolve(created);
  });
});

describe('UsersPage (SuperAdmin users — no users list in the backend)', () => {
  it('explains the limitation and lists consultant accounts from the owner console, never a users list', async () => {
    renderWithProviders(<UsersPage />);
    expect(await screen.findByText('المستخدمون')).toBeTruthy();
    expect(screen.getByText('لا يمكن عرض موظفي المؤسسات هنا')).toBeTruthy();
    expect(await screen.findByText('Dr. Consultant')).toBeTruthy();

    // The tenants query feeds the create dialog's picker (page 1, 50 rows).
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', { query: { pageNumber: 1, pageSize: 50 } });
    // Consultant accounts come from GET /api/admin/console/subscribers?type=Consultant.
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/console/subscribers', {
      query: { type: 'Consultant', sort: '-createdAt', pageNumber: 1, pageSize: 20 },
    });
    // No users list is ever requested: GET /api/admin/users does not exist.
    expect(mockApiFetch).not.toHaveBeenCalledWith('/admin/users', expect.anything());
    expect(mockApiFetch).not.toHaveBeenCalledWith('/admin/users');
  });

  it('creates a user through the dialog, with the tenant picker fed by the tenants list', async () => {
    const user = userEvent.setup();
    renderWithProviders(<UsersPage />);
    expect(await screen.findByText('المستخدمون')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إضافة مستخدم' }));
    await selectOption(user, /المؤسسة/, 'Cairo General Hospital');
    await user.type(screen.getByLabelText(/الاسم الكامل/), 'Dr. Staff User');
    await selectOption(user, /الدور/, 'طبيب');
    await user.type(screen.getByLabelText(/البريد الإلكتروني/), 'doctor@hospital.example');
    await user.type(screen.getByLabelText(/رقم الهاتف/), '+201234567890');
    await user.type(screen.getByLabelText(/كلمة المرور/), 'secret123');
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
    // The 201 response is kept on the page so the new account can be managed.
    expect(screen.getByText('الحسابات المُنشأة في هذه الجلسة')).toBeTruthy();
  });

  it('deactivates a consultant account with the optional reason and toasts only after success', async () => {
    const user = userEvent.setup();
    renderWithProviders(<UsersPage />);
    const row = (await screen.findByText('Dr. Consultant')).closest('tr')!;
    await user.click(within(row).getByRole('button', { name: 'تعطيل' }));

    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('تعطيل الحساب — Dr. Consultant')).toBeTruthy();
    await user.type(within(dialog).getByLabelText('السبب (اختياري)'), 'Left the platform');
    await user.click(within(dialog).getByRole('button', { name: 'تعطيل' }));

    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/users/${CONSULTANT_ID}/status`, {
      method: 'PATCH',
      body: { isActive: false, reason: 'Left the platform' },
    });
    expect(await screen.findByText('تم تعطيل الحساب.')).toBeTruthy();
  });

  it('changes any account by ID: invalid IDs and deactivating yourself are blocked; activation sends a null reason', async () => {
    const user = userEvent.setup();
    renderWithProviders(<UsersPage />);
    expect(await screen.findByText('Dr. Consultant')).toBeTruthy();
    const card = screen.getByText('تغيير حالة حساب بالمعرّف').closest('section') as HTMLElement;
    const input = within(card).getByLabelText('معرّف الحساب');

    await user.type(input, 'not-a-guid');
    expect(within(card).getByText('أدخل معرّف حساب صالحًا.')).toBeTruthy();
    expect((within(card).getByRole('button', { name: 'تفعيل' }) as HTMLButtonElement).disabled).toBe(true);

    await user.clear(input);
    await user.type(input, SELF_ID);
    expect(within(card).getByText('لا يمكنك تعطيل حسابك الخاص.')).toBeTruthy();
    expect((within(card).getByRole('button', { name: 'تعطيل' }) as HTMLButtonElement).disabled).toBe(true);

    await user.clear(input);
    await user.type(input, created.id);
    await user.click(within(card).getByRole('button', { name: 'تفعيل' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'تفعيل' }));

    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/users/${created.id}/status`, {
      method: 'PATCH',
      body: { isActive: true, reason: null },
    });
    expect(await screen.findByText('تم تفعيل الحساب.')).toBeTruthy();
    await waitFor(() => expect(within(card).getByText('آخر حساب تم تحديثه')).toBeTruthy());
  });
});
