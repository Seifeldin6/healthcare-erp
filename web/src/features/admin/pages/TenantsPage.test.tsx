import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Route, Routes } from 'react-router-dom';
import i18n from '@/shared/i18n';
import { adminTenantsXLocale } from '@/shared/i18n/locales/modules/adminTenantsX';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { formatDate } from '@/shared/utils/format';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { TenantResponse } from '../api/adminTenantApi';
import { TenantsPage } from './TenantsPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function tenant(overrides: Partial<TenantResponse> = {}): TenantResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    name: 'Cairo General Hospital',
    tenantType: 'Hospital',
    subscriptionPlan: 'Pro',
    subscriptionStatus: 'Active',
    subscriptionExpiresAtUtc: '2027-06-30T00:00:00.000Z',
    isActive: true,
    createdAtUtc: '2026-12-01T00:00:00Z',
    ...overrides,
  };
}

function page<T>(items: T[], pageNumber = 1, totalPages = 1, totalCount = items.length): PagedResult<T> {
  return { items, totalCount, pageNumber, pageSize: 20, totalPages };
}

async function selectOption(user: ReturnType<typeof userEvent.setup>, label: RegExp, option: string) {
  await user.click(screen.getByRole('combobox', { name: label }));
  await user.click(await screen.findByRole('option', { name: option }));
}

// The coordinator registers the module under `adminTenantsX`; loading it here keeps the Arabic labels resolvable either way.
i18n.addResourceBundle('ar', 'translation', { adminTenantsX: adminTenantsXLocale.ar }, true, true);

beforeEach(() => {
  vi.clearAllMocks();
});

/** GET returns the list page; writes return the given body. */
function mockList(rows: TenantResponse[], writeResult: unknown = {}) {
  mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) =>
    Promise.resolve(options?.method ? writeResult : page(rows)),
  );
}

describe('TenantsPage (SuperAdmin tenant list)', () => {
  it('renders the tenants: name, type, plan, subscription, expiry, status', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        tenant(),
        tenant({
          id: '44444444-4444-4444-4444-444444444444',
          name: 'Downtown Clinic',
          tenantType: 'Clinic',
          subscriptionPlan: 'Basic',
          subscriptionStatus: 'Suspended',
          subscriptionExpiresAtUtc: null,
          isActive: false,
        }),
      ]),
    );
    renderWithProviders(<TenantsPage />);

    // Await a row, not the header: the title renders before the list
    // query resolves, so asserting rows right after it is racy.
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();
    expect(screen.getByText('المؤسسات')).toBeTruthy();
    expect(screen.getByText('مستشفى')).toBeTruthy();
    expect(screen.getByText('احترافية')).toBeTruthy();
    expect(screen.getByText('فعّال')).toBeTruthy();
    expect(screen.getByText(formatDate('2027-06-30T00:00:00.000Z', 'ar'))).toBeTruthy();
    expect(screen.getByText('نشط')).toBeTruthy();
    expect(screen.getByText('Downtown Clinic')).toBeTruthy();
    expect(screen.getByText('عيادة')).toBeTruthy();
    expect(screen.getByText('أساسية')).toBeTruthy();
    expect(screen.getByText('موقوف')).toBeTruthy();
    expect(screen.getByText('غير فعّال')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', {
      query: { pageNumber: 1, pageSize: 20 },
    });
  });

  it('an empty list shows the empty state', async () => {
    mockApiFetch.mockResolvedValue(page([]));
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('لسه مفيش مؤسسات')).toBeTruthy();
    expect(screen.getByText('لما تتضاف مؤسسة جديدة هتظهر هنا.')).toBeTruthy();
  });

  it('an error shows the error state and retry refetches', async () => {
    const user = userEvent.setup();
    mockApiFetch
      .mockRejectedValueOnce(new ApiError(500, 'Server error.'))
      .mockResolvedValueOnce(page([tenant()]));
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('حدث خطأ ما. تحقق من الاتصال وحاول مرة أخرى.')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledTimes(2);
  });

  it('paginates: next fetches page 2, previous fetches page 1 again', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { query?: { pageNumber?: number } }) => {
      const p = options?.query?.pageNumber ?? 1;
      return Promise.resolve(
        page(
          p === 1
            ? [tenant()]
            : [tenant({ id: '55555555-5555-5555-5555-555555555555', name: 'Page Two Pharmacy', tenantType: 'Pharmacy' })],
          p,
          2,
          2,
        ),
      );
    });
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();
    expect(screen.getByText(/صفحة 1 من 2/)).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'التالية' }));
    expect(await screen.findByText('Page Two Pharmacy')).toBeTruthy();
    expect(screen.getByText(/صفحة 2 من 2/)).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', {
      query: { pageNumber: 2, pageSize: 20 },
    });

    await user.click(screen.getByRole('button', { name: 'السابقة' }));
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();
  });

  it('the subscription filter is sent server-side and resets to page 1', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([tenant()]));
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();

    await selectOption(user, /الاشتراك/, 'موقوف');
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', {
      query: { pageNumber: 1, pageSize: 20, subscriptionStatus: 'Suspended' },
    });
  });

  it('the tenant-type filter is sent server-side', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([tenant()]));
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();

    await selectOption(user, /النوع/, 'عيادة');
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants', {
      query: { pageNumber: 1, pageSize: 20, tenantType: 'Clinic' },
    });
  });

  it('the create button opens the create dialog', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([tenant()]));
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إضافة مؤسسة' }));
    expect(screen.getByLabelText(/اسم المؤسسة/)).toBeTruthy();
    expect(screen.getByRole('button', { name: 'إنشاء مؤسسة' })).toBeTruthy();
  });

  it('the per-row edit button opens the subscription dialog for that tenant', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([tenant()]));
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'تعديل الاشتراك' }));
    expect(await screen.findByText('تعديل الاشتراك — Cairo General Hospital')).toBeTruthy();
    expect(screen.getByLabelText(/سبب التغيير/)).toBeTruthy();
  });
});

describe('TenantsPage lifecycle actions (PATCH .../status, POST .../provision)', () => {
  it('a plan code that is not one of the seeded plans is shown as the raw code', async () => {
    mockList([tenant({ subscriptionPlan: 'Gold-2027' as TenantResponse['subscriptionPlan'] })]);
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Gold-2027')).toBeTruthy();
  });

  it('deactivates an active tenant with the required reason', async () => {
    const user = userEvent.setup();
    mockList([tenant()], tenant({ isActive: false }));
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إجراءات أخرى لـ Cairo General Hospital' }));
    await user.click(await screen.findByRole('menuitem', { name: 'إيقاف التفعيل' }));
    const dialog = await screen.findByRole('dialog', { name: 'إيقاف تفعيل Cairo General Hospital' });
    const confirm = within(dialog).getByRole('button', { name: 'إيقاف التفعيل' });
    expect((confirm as HTMLButtonElement).disabled).toBe(true);

    await user.type(within(dialog).getByRole('textbox'), 'Contract ended');
    await user.click(confirm);

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants/11111111-1111-1111-1111-111111111111/status', {
        method: 'PATCH',
        body: { isActive: false, reason: 'Contract ended' },
      }),
    );
    expect(await screen.findByText('تم إيقاف تفعيل المؤسسة.')).toBeTruthy();
  });

  it('an inactive tenant offers activation instead', async () => {
    const user = userEvent.setup();
    mockList([tenant({ isActive: false })], tenant({ isActive: true }));
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إجراءات أخرى لـ Cairo General Hospital' }));
    await user.click(await screen.findByRole('menuitem', { name: 'تفعيل' }));
    const dialog = await screen.findByRole('dialog', { name: 'تفعيل Cairo General Hospital' });
    await user.type(within(dialog).getByRole('textbox'), 'Renewed');
    await user.click(within(dialog).getByRole('button', { name: 'تفعيل' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants/11111111-1111-1111-1111-111111111111/status', {
        method: 'PATCH',
        body: { isActive: true, reason: 'Renewed' },
      }),
    );
    expect(await screen.findByText('تم تفعيل المؤسسة.')).toBeTruthy();
  });

  it('re-runs provisioning for a hospital with the required reason', async () => {
    const user = userEvent.setup();
    mockList([tenant()], { tenantId: '11111111-1111-1111-1111-111111111111', eventId: '99999999-9999-9999-9999-999999999999' });
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إجراءات أخرى لـ Cairo General Hospital' }));
    await user.click(await screen.findByRole('menuitem', { name: 'إعادة التهيئة' }));
    const dialog = await screen.findByRole('dialog', { name: 'إعادة التهيئة — Cairo General Hospital' });
    await user.type(within(dialog).getByRole('textbox'), 'Center missing');
    await user.click(within(dialog).getByRole('button', { name: 'إعادة التهيئة' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/admin/tenants/11111111-1111-1111-1111-111111111111/provision', {
        method: 'POST',
        body: { reason: 'Center missing' },
      }),
    );
    expect(await screen.findByText('تمت إعادة إرسال التهيئة.')).toBeTruthy();
  });

  it('a failed re-provisioning shows the mapped error and no success toast; the dialog stays open', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) =>
      options?.method
        ? Promise.reject(new ApiError(409, 'Only hospital and clinic tenants are provisioned with a center.', { code: 'TENANT_NOT_PROVISIONABLE' }))
        : Promise.resolve(page([tenant()])),
    );
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إجراءات أخرى لـ Cairo General Hospital' }));
    await user.click(await screen.findByRole('menuitem', { name: 'إعادة التهيئة' }));
    const dialog = await screen.findByRole('dialog', { name: 'إعادة التهيئة — Cairo General Hospital' });
    await user.type(within(dialog).getByRole('textbox'), 'Center missing');
    await user.click(within(dialog).getByRole('button', { name: 'إعادة التهيئة' }));

    expect(await screen.findByText('لا يُهيَّأ مركز إلا لمؤسسات المستشفيات والعيادات.')).toBeTruthy();
    expect(screen.queryByText('تمت إعادة إرسال التهيئة.')).toBeNull();
    expect(screen.getByRole('dialog', { name: 'إعادة التهيئة — Cairo General Hospital' })).toBeTruthy();
  });

  it('after a successful status change the next reason dialog starts empty', async () => {
    const user = userEvent.setup();
    mockList([tenant()], tenant({ isActive: false }));
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إجراءات أخرى لـ Cairo General Hospital' }));
    await user.click(await screen.findByRole('menuitem', { name: 'إيقاف التفعيل' }));
    let dialog = await screen.findByRole('dialog', { name: 'إيقاف تفعيل Cairo General Hospital' });
    await user.type(within(dialog).getByRole('textbox'), 'Contract ended');
    await user.click(within(dialog).getByRole('button', { name: 'إيقاف التفعيل' }));
    expect(await screen.findByText('تم إيقاف تفعيل المؤسسة.')).toBeTruthy();
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

    await user.click(screen.getByRole('button', { name: 'إجراءات أخرى لـ Cairo General Hospital' }));
    await user.click(await screen.findByRole('menuitem', { name: 'إعادة التهيئة' }));
    dialog = await screen.findByRole('dialog', { name: 'إعادة التهيئة — Cairo General Hospital' });
    expect((within(dialog).getByRole('textbox') as HTMLTextAreaElement).value).toBe('');
    expect((within(dialog).getByRole('button', { name: 'إعادة التهيئة' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('a pharmacy tenant is never offered re-provisioning (backend: TENANT_NOT_PROVISIONABLE)', async () => {
    const user = userEvent.setup();
    mockList([tenant({ name: 'Nile Pharmacy', tenantType: 'Pharmacy' })]);
    renderWithProviders(<TenantsPage />);
    expect(await screen.findByText('Nile Pharmacy')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'إجراءات أخرى لـ Nile Pharmacy' }));
    expect(await screen.findByRole('menuitem', { name: 'إيقاف التفعيل' })).toBeTruthy();
    expect(screen.queryByRole('menuitem', { name: 'إعادة التهيئة' })).toBeNull();
  });

  it('"Subscription & payments" opens the tenant subscription console', async () => {
    const user = userEvent.setup();
    mockList([tenant()]);
    renderWithProviders(
      <Routes>
        <Route path="/" element={<TenantsPage />} />
        <Route path="/app/admin/tenants/:id/subscription" element={<p>subscription console</p>} />
      </Routes>,
    );
    expect(await screen.findByText('Cairo General Hospital')).toBeTruthy();

    await user.click(screen.getByRole('link', { name: 'الاشتراك والمدفوعات' }));
    expect(await screen.findByText('subscription console')).toBeTruthy();
  });
});
