import { beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { adminPayoutsLocale } from '@/shared/i18n/locales/modules/adminPayouts';
import type { AdminConsultantResponse } from '../api/adminConsultantApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import { AdminHistoryPage } from './AdminHistoryPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);
const L = adminPayoutsLocale.ar;

// The coordinator registers the module under `adminPayouts`; register it here
// too so the assertions read the real Arabic strings.
beforeAll(() => {
  i18n.addResourceBundle('ar', 'translation', { adminPayouts: adminPayoutsLocale.ar }, true, false);
});

function consultant(overrides: Partial<AdminConsultantResponse> = {}): AdminConsultantResponse {
  return {
    id: '77777777-7777-7777-7777-777777777777',
    userId: '88888888-8888-8888-8888-888888888888',
    tenantId: null,
    syndicateLicenseNumber: 'LIC-2026-001',
    issuingAuthority: null,
    licenseDocumentUrl: null,
    verificationStatus: 'Approved',
    specialization: 'Cardiology',
    subscriptionStatus: 'Active',
    subscriptionExpiresAtUtc: null,
    bio: null,
    consultationFee: 200,
    isAvailableForRequests: true,
    verifiedAtUtc: '2026-12-08T20:00:00Z',
    fullName: 'Dr. New Consultant',
    accountStatus: 'Active',
    statusReason: null,
    statusChangedAtUtc: null,
    ...overrides,
  };
}

function page<T>(items: T[], pageNumber = 1, totalPages = 1, totalCount = items.length): PagedResult<T> {
  return { items, totalCount, pageNumber, pageSize: 20, totalPages };
}

beforeEach(() => {
  vi.clearAllMocks();
});

describe('AdminHistoryPage (SuperAdmin record of added consultants)', () => {
  it('renders the consultants: name, license, specialization, fee, account status, verification, availability', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        consultant(),
        consultant({
          id: '66666666-6666-6666-6666-666666666666',
          fullName: 'Dr. Second Consultant',
          syndicateLicenseNumber: 'LIC-2026-002',
          specialization: 'GeneralMedicine',
          subscriptionStatus: 'Suspended',
          accountStatus: 'Suspended',
          statusReason: 'Repeated complaints',
          verificationStatus: 'PendingReview',
          consultationFee: 0,
          isAvailableForRequests: false,
        }),
      ]),
    );
    renderWithProviders(<AdminHistoryPage />);

    expect(await screen.findByText('اشتراكات الاستشاريين')).toBeTruthy();
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
    expect(screen.getByText('LIC-2026-001')).toBeTruthy();
    expect(screen.getByText('أمراض القلب')).toBeTruthy();
    expect(screen.getByText('200 ج.م.')).toBeTruthy();
    expect(screen.getByText(L.accountStatus.Active)).toBeTruthy();
    expect(screen.getByText('معتمد')).toBeTruthy();
    expect(screen.getByText('متاح للطلبات')).toBeTruthy();
    expect(screen.getByText('Dr. Second Consultant')).toBeTruthy();
    expect(screen.getByText('الطب العام')).toBeTruthy();
    expect(screen.getByText(L.accountStatus.Suspended)).toBeTruthy();
    expect(screen.getByText('Repeated complaints')).toBeTruthy();
    expect(screen.getByText('بانتظار المراجعة')).toBeTruthy();
    expect(screen.getByText('غير متاح')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', { query: { pageNumber: 1, pageSize: 20 } });
  });

  it('an empty list shows the empty state (no consultants added yet)', async () => {
    mockApiFetch.mockResolvedValue(page([]));
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('لسه مفيش استشاريين/صيادلة مضافين')).toBeTruthy();
    expect(screen.getByText('لما مدير المنصة يضيف استشاري/صيدلي جديد هيظهر هنا.')).toBeTruthy();
  });

  it('an error shows the error state and retry refetches', async () => {
    const user = userEvent.setup();
    mockApiFetch
      .mockRejectedValueOnce(new ApiError(500, 'Server error.'))
      .mockResolvedValueOnce(page([consultant()]));
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('حدث خطأ ما. تحقق من الاتصال وحاول مرة أخرى.')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledTimes(2);
  });

  it('paginates: next fetches page 2, previous fetches page 1 again', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { query?: { pageNumber?: number } }) => {
      const p = options?.query?.pageNumber ?? 1;
      return Promise.resolve(
        page(
          p === 1
            ? [consultant()]
            : [consultant({ id: '55555555-5555-5555-5555-555555555555', fullName: 'Dr. Page Two' })],
          p,
          2,
          2,
        ),
      );
    });
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
    // The page line joins page + total in one <p> ("صفحة 1 من 2 · الإجمالي: 2"),
    // so only a regex matches the page part.
    expect(screen.getByText(/صفحة 1 من 2/)).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'التالية' }));
    expect(await screen.findByText('Dr. Page Two')).toBeTruthy();
    expect(screen.getByText(/صفحة 2 من 2/)).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', { query: { pageNumber: 2, pageSize: 20 } });

    await user.click(screen.getByRole('button', { name: 'السابقة' }));
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
  });

  it('specialization filter sends the specialization server-side', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([consultant()]));
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();

    await user.click(screen.getByRole('combobox', { name: 'التخصص' }));
    await user.click(screen.getByRole('option', { name: 'أمراض القلب' }));
    await vi.waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', {
        query: { pageNumber: 1, pageSize: 20, specialization: 'Cardiology' },
      });
    });
  });

  it('account status filter sends accountStatus server-side (never the deprecated subscriptionStatus)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([consultant()]));
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();

    await user.click(screen.getByRole('combobox', { name: L.history.accountStatus }));
    await user.click(screen.getByRole('option', { name: L.accountStatus.Suspended }));
    await vi.waitFor(() => {
      expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', {
        query: { pageNumber: 1, pageSize: 20, accountStatus: 'Suspended' },
      });
    });
  });

  it('changing a filter resets to page 1', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { query?: { pageNumber?: number } }) => {
      const p = options?.query?.pageNumber ?? 1;
      return Promise.resolve(
        page(
          p === 1
            ? [consultant()]
            : [consultant({ id: '55555555-5555-5555-5555-555555555555', fullName: 'Dr. Page Two' })],
          p,
          2,
          2,
        ),
      );
    });
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'التالية' }));
    expect(await screen.findByText('Dr. Page Two')).toBeTruthy();

    await user.click(screen.getByRole('combobox', { name: 'التخصص' }));
    await user.click(screen.getByRole('option', { name: 'أمراض القلب' }));
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/consultants', {
      query: { pageNumber: 1, pageSize: 20, specialization: 'Cardiology' },
    });
  });

  it('status flow: per-row button opens the dialog, submit PATCHes /status with status + reason, toasts and refreshes', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'PATCH') {
        return Promise.resolve(consultant({ accountStatus: 'Suspended', subscriptionStatus: 'Suspended' }));
      }
      return Promise.resolve(page([consultant()]));
    });
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: L.history.changeStatus }));
    expect(screen.getByRole('dialog')).toBeTruthy();
    // "Change status" pre-selects the other status (Active -> Suspended).
    expect(screen.getByRole('combobox', { name: L.status.status }).textContent).toContain(L.accountStatus.Suspended);
    await user.type(screen.getByLabelText(new RegExp(L.status.reason)), 'Repeated complaints');
    await user.click(screen.getByRole('button', { name: L.status.submit }));

    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/consultants/${consultant().id}/status`, {
      method: 'PATCH',
      body: { status: 'Suspended', reason: 'Repeated complaints' },
    });
    expect(mockApiFetch).not.toHaveBeenCalledWith(expect.stringContaining('/subscription'), expect.anything());
    expect(await screen.findByText(L.status.success)).toBeTruthy();
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).toBeNull();
    });
    // The list refetched after the update (initial load + refetch).
    expect(mockApiFetch.mock.calls.filter(([p, o]) => p === '/admin/consultants' && !o?.method).length).toBe(2);
  });

  it('the status dialog edits the account status only — no name, fee or specialization fields', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([consultant()]));
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: L.history.changeStatus }));
    const dialog = screen.getByRole('dialog');
    // Scoped to the dialog: the page table itself has a fee column header.
    expect(within(dialog).queryByLabelText(/الاسم الكامل/)).toBeNull();
    expect(within(dialog).queryByText('رسوم الاستشارة')).toBeNull();
    expect(within(dialog).queryByText('التخصص')).toBeNull();
  });

  it('a 404 on submit toasts the not-found message and keeps the dialog open (no success toast)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'PATCH') {
        return Promise.reject(
          new ApiError(404, 'Consultant profile could not be found.', {
            code: 'CONSULTANT_NOT_FOUND',
          }),
        );
      }
      return Promise.resolve(page([consultant()]));
    });
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: L.history.changeStatus }));
    await user.type(screen.getByLabelText(new RegExp(L.status.reason)), 'Repeated complaints');
    await user.click(screen.getByRole('button', { name: L.status.submit }));
    expect(await screen.findByText('الاستشاري غير موجود.')).toBeTruthy();
    expect(screen.queryByText(L.status.success)).toBeNull();
    expect(screen.getByRole('dialog')).toBeTruthy();
  });

  it('verify button shows for PendingReview but not for Approved', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        consultant({ verificationStatus: 'PendingReview' }),
        consultant({
          id: '66666666-6666-6666-6666-666666666666',
          fullName: 'Dr. Second Consultant',
          verificationStatus: 'Approved',
        }),
      ]),
    );
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
    // One verify button (the PendingReview row); the Approved row has none.
    expect(screen.getAllByRole('button', { name: 'توثيق الرخصة' })).toHaveLength(1);
    expect(screen.getAllByRole('button', { name: L.history.changeStatus })).toHaveLength(2);
  });

  it('verify flow: approve (with the required reason) POSTs to the admin verify endpoint, toasts and refreshes', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'POST') {
        return Promise.resolve({
          ...consultant({ verificationStatus: 'Approved' }),
          isAvailableForRequests: true,
        });
      }
      return Promise.resolve(page([consultant({ verificationStatus: 'PendingReview' })]));
    });
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'توثيق الرخصة' }));
    const dialog = screen.getByRole('dialog');
    expect(dialog).toBeTruthy();
    await user.type(screen.getByLabelText(/سبب القرار/), 'رخصة سارية');
    await user.click(screen.getByRole('button', { name: 'تأكيد القرار' }));

    expect(mockApiFetch).toHaveBeenCalledWith(
      `/admin/consultants/${consultant().id}/verify`,
      {
        method: 'POST',
        body: { approve: true, reason: 'رخصة سارية' },
      },
    );
    expect(await screen.findByText('تم توثيق الرخصة — الاستشاري/صيدلي متاح للطلبات الآن.')).toBeTruthy();
    await waitFor(() => {
      expect(screen.queryByRole('dialog')).toBeNull();
    });
    expect(mockApiFetch.mock.calls.filter(([p, o]) => p === '/admin/consultants' && !o?.method).length).toBe(2);
  });

  it('verify flow: reject requires a reason, then POSTs approve false', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'POST') {
        return Promise.resolve({
          ...consultant({ verificationStatus: 'Rejected' }),
          isAvailableForRequests: false,
        });
      }
      return Promise.resolve(page([consultant({ verificationStatus: 'PendingReview' })]));
    });
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'توثيق الرخصة' }));
    await user.click(screen.getByRole('combobox', { name: 'القرار' }));
    await user.click(await screen.findByRole('option', { name: 'رفض' }));
    await user.click(screen.getByRole('button', { name: 'تأكيد القرار' }));
    expect(await screen.findByText('سبب القرار مطلوب.')).toBeTruthy();
    expect(mockApiFetch).not.toHaveBeenCalledWith(
      expect.stringContaining('/verify'),
      expect.anything(),
    );

    await user.type(screen.getByLabelText(/سبب القرار/), 'الرخصة منتهية');
    await user.click(screen.getByRole('button', { name: 'تأكيد القرار' }));
    expect(mockApiFetch).toHaveBeenCalledWith(
      `/admin/consultants/${consultant().id}/verify`,
      {
        method: 'POST',
        body: { approve: false, reason: 'الرخصة منتهية' },
      },
    );
    expect(await screen.findByText('تم رفض الرخصة.')).toBeTruthy();
  });

  it('a 404 on verify toasts the not-found message and keeps the dialog open', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'POST') {
        return Promise.reject(
          new ApiError(404, 'Consultant profile could not be found.', {
            code: 'CONSULTANT_NOT_FOUND',
          }),
        );
      }
      return Promise.resolve(page([consultant({ verificationStatus: 'PendingReview' })]));
    });
    renderWithProviders(<AdminHistoryPage />);
    expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'توثيق الرخصة' }));
    await user.type(screen.getByLabelText(/سبب القرار/), 'رخصة سارية');
    await user.click(screen.getByRole('button', { name: 'تأكيد القرار' }));
    expect(await screen.findByText('الاستشاري غير موجود.')).toBeTruthy();
    expect(screen.getByRole('dialog')).toBeTruthy();
  });

  describe('per-consultant money actions (row menu)', () => {
    const c = consultant();
    const history = {
      consultantProfileId: c.id,
      consultantUserId: c.userId,
      currentPercent: null,
      rates: [],
    };

    async function openMenuItem(user: ReturnType<typeof userEvent.setup>, label: string) {
      await user.click(screen.getByRole('button', { name: i18n.t('adminPayouts.history.moreActions', { name: 'Dr. New Consultant' }) }));
      await user.click(await screen.findByRole('menuitem', { name: label }));
    }

    it('commission: shows "no rate" and PUTs a new rate with reason, toasting only after success', async () => {
      const user = userEvent.setup();
      mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
        if (path === `/admin/consultants/${c.id}/commission` && options?.method === 'PUT') {
          return Promise.resolve({ ...history, currentPercent: 15, rates: [{ id: 'r1', percent: 15, effectiveFromUtc: '2026-12-12T10:00:00Z', setByUserId: null, reason: 'Contract', createdAtUtc: '2026-12-12T10:00:00Z' }] });
        }
        if (path === `/admin/consultants/${c.id}/commission`) return Promise.resolve(history);
        return Promise.resolve(page([c]));
      });
      renderWithProviders(<AdminHistoryPage />);
      expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
      await openMenuItem(user, L.history.commission);
      expect(await screen.findByText(L.commission.notSet)).toBeTruthy();

      const save = screen.getByRole('button', { name: L.commission.submit });
      expect((save as HTMLButtonElement).disabled).toBe(true);
      await user.type(screen.getByLabelText(L.commission.percent, { exact: false }), '15.5');
      await user.type(screen.getByLabelText(new RegExp(L.common.reason)), 'Contract');
      expect(screen.queryByText(L.commission.success)).toBeNull();
      await user.click(save);
      expect(mockApiFetch).toHaveBeenCalledWith(`/admin/consultants/${c.id}/commission`, {
        method: 'PUT',
        body: { percent: 15.5, effectiveFromUtc: null, reason: 'Contract' },
      });
      expect(await screen.findByText(L.commission.success)).toBeTruthy();
    });

    it('commission: a percent above 100 or with three decimals cannot be saved', async () => {
      const user = userEvent.setup();
      mockApiFetch.mockImplementation((path: string) =>
        Promise.resolve(path.endsWith('/commission') ? history : page([c])),
      );
      renderWithProviders(<AdminHistoryPage />);
      expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
      await openMenuItem(user, L.history.commission);
      await screen.findByText(L.commission.notSet);
      const percent = screen.getByLabelText(L.commission.percent, { exact: false });
      await user.type(screen.getByLabelText(new RegExp(L.common.reason)), 'Contract');
      await user.type(percent, '100.5');
      expect(screen.getByText(L.commission.percentInvalid)).toBeTruthy();
      expect((screen.getByRole('button', { name: L.commission.submit }) as HTMLButtonElement).disabled).toBe(true);
      await user.clear(percent);
      await user.type(percent, '10.125');
      expect((screen.getByRole('button', { name: L.commission.submit }) as HTMLButtonElement).disabled).toBe(true);
    });

    it('commission: a 409 DUPLICATE_RESOURCE (a rate at the same instant) shows the commission message, not the success toast', async () => {
      const user = userEvent.setup();
      mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
        if (path.endsWith('/commission') && options?.method === 'PUT') {
          return Promise.reject(new ApiError(409, 'A resource with the same unique value already exists.', { code: 'DUPLICATE_RESOURCE' }));
        }
        return Promise.resolve(path.endsWith('/commission') ? history : page([c]));
      });
      renderWithProviders(<AdminHistoryPage />);
      expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
      await openMenuItem(user, L.history.commission);
      await screen.findByText(L.commission.notSet);
      await user.type(screen.getByLabelText(L.commission.percent, { exact: false }), '12');
      await user.type(screen.getByLabelText(new RegExp(L.common.reason)), 'Contract');
      await user.click(screen.getByRole('button', { name: L.commission.submit }));
      expect(await screen.findByText(L.commission.duplicate)).toBeTruthy();
      expect(screen.queryByText(L.commission.success)).toBeNull();
    });

    it('payout hold: release sends DELETE with the reason as a query parameter and shows the returned state', async () => {
      const user = userEvent.setup();
      mockApiFetch.mockImplementation((path: string, options?: { method?: string }) => {
        if (path.endsWith('/payout-hold')) {
          return Promise.resolve({
            consultantProfileId: c.id,
            consultantUserId: c.userId,
            onHold: options?.method === 'POST',
            reason: options?.method === 'POST' ? 'Fraud check' : null,
            placedAtUtc: options?.method === 'POST' ? '2026-12-12T10:00:00Z' : null,
            placedByUserId: null,
          });
        }
        return Promise.resolve(page([c]));
      });
      renderWithProviders(<AdminHistoryPage />);
      expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
      await openMenuItem(user, L.history.payoutHold);

      await user.type(screen.getByLabelText(new RegExp(L.common.reason)), 'Fraud check');
      await user.click(screen.getByRole('button', { name: L.hold.place }));
      expect(mockApiFetch).toHaveBeenCalledWith(`/admin/consultants/${c.id}/payout-hold`, {
        method: 'POST',
        body: { reason: 'Fraud check' },
      });
      expect(await screen.findByText(L.hold.placed)).toBeTruthy();
      expect(screen.getByText(L.hold.onHold)).toBeTruthy();

      await user.type(screen.getByLabelText(new RegExp(L.common.reason)), 'Cleared');
      await user.click(screen.getByRole('button', { name: L.hold.release }));
      expect(mockApiFetch).toHaveBeenCalledWith(`/admin/consultants/${c.id}/payout-hold`, {
        method: 'DELETE',
        query: { reason: 'Cleared' },
      });
      expect(await screen.findByText(L.hold.notOnHold)).toBeTruthy();
    });

    it('ledger adjustment: a debit POSTs a negative amount with the reason', async () => {
      const user = userEvent.setup();
      mockApiFetch.mockImplementation((path: string) => {
        if (path.endsWith('/ledger-adjustments')) {
          return Promise.resolve({ id: 'e1', entryType: 'Adjustment', amount: -50.25, commissionPercent: null, consultationId: null, paymentId: null, payoutId: null, state: 'Available', availableAtUtc: '2026-12-12T10:00:00Z', createdAtUtc: '2026-12-12T10:00:00Z', reason: 'Duplicate payout' });
        }
        return Promise.resolve(page([c]));
      });
      renderWithProviders(<AdminHistoryPage />);
      expect(await screen.findByText('Dr. New Consultant')).toBeTruthy();
      await openMenuItem(user, L.history.adjustment);

      await user.click(screen.getByRole('combobox', { name: L.adjustment.direction }));
      await user.click(await screen.findByRole('option', { name: L.adjustment.debit }));
      await user.type(screen.getByLabelText(new RegExp(L.adjustment.amount)), '50.25');
      await user.type(screen.getByLabelText(new RegExp(L.common.reason)), 'Duplicate payout');
      await user.click(screen.getByRole('button', { name: L.adjustment.submit }));
      expect(mockApiFetch).toHaveBeenCalledWith(`/admin/consultants/${c.id}/ledger-adjustments`, {
        method: 'POST',
        body: { amount: -50.25, reason: 'Duplicate payout' },
      });
      expect(await screen.findByText(L.adjustment.success)).toBeTruthy();
    });
  });
});
