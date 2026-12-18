import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { useAuthStore, type Session } from '@/app/store/authStore';
import type { AdminPaymentResponse } from '@/features/admin/api/adminPaymentApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import { TenantPaymentsPage } from './TenantPaymentsPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function payment(overrides: Partial<AdminPaymentResponse> = {}): AdminPaymentResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    patientId: '22222222-2222-2222-2222-222222222222',
    patientName: 'Ahmed Mahmoud',
    tenantId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
    providerUserId: '33333333-3333-3333-3333-333333333333',
    referenceEntityId: '44444444-4444-4444-4444-444444444444',
    referenceModule: 'HospitalBookings',
    amount: 500,
    currency: 'EGP',
    gatewayProvider: 'MockGateway',
    gatewayTransactionId: 'txn-1',
    status: 'RefundPending',
    refundReferenceId: null,
    refundReason: null,
    refundedAtUtc: null,
    refundApprovedByUserId: null,
    manualReviewReason: null,
    createdAtUtc: '2026-12-09T10:00:00Z',
    paidAtUtc: '2026-12-09T10:05:00Z',
    ...overrides,
  };
}

function page<T>(items: T[], pageNumber = 1, totalPages = 1, totalCount = items.length): PagedResult<T> {
  return { items, totalCount, pageNumber, pageSize: 20, totalPages };
}

function session(role: string): Session {
  return {
    user: { id: 'user-1', role, tenantId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };
}

beforeEach(() => {
  vi.clearAllMocks();
  // The page gates its row actions by role (backend policies): default to the TenantAdmin.
  useAuthStore.getState().setSession(session('TenantAdmin'));
});

afterEach(() => {
  useAuthStore.getState().clearSession();
});

describe('TenantPaymentsPage (tenant HospitalBookings payments + refund approval)', () => {
  it('renders the tenant payments queue with no status param by default', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        payment(),
        payment({
          id: '55555555-5555-5555-5555-555555555555',
          patientName: 'Sara Ali',
          amount: 750,
          status: 'RequiresManualReview',
          manualReviewReason: 'المبلغ لا يطابق الاتفاق.',
        }),
      ]),
    );
    renderWithProviders(<TenantPaymentsPage />);

    expect(await screen.findByText('مدفوعات المؤسسة')).toBeTruthy();
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.getByText('500 ج.م.')).toBeTruthy();
    expect(screen.getByText('استرداد معلق')).toBeTruthy();
    expect(screen.getByText('Sara Ali')).toBeTruthy();
    expect(screen.getByText('يحتاج مراجعة يدوية')).toBeTruthy();
    expect(screen.getByText('سبب المراجعة: المبلغ لا يطابق الاتفاق.')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/payments', {
      query: { pageNumber: 1, pageSize: 20, status: undefined },
    });
  });

  it('shows the approve button ONLY on RefundPending / RequiresManualReview rows', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        payment(),
        payment({ id: '55555555-5555-5555-5555-555555555555', patientName: 'Sara Ali', status: 'RequiresManualReview' }),
        payment({ id: '66666666-6666-6666-6666-666666666666', patientName: 'Omar Hassan', status: 'Paid' }),
        payment({ id: '77777777-7777-7777-7777-777777777777', patientName: 'Laila Nasser', status: 'Refunded', refundReason: 'Done' }),
        payment({ id: '88888888-8888-8888-8888-888888888888', patientName: 'Karim Adel', status: 'Pending' }),
      ]),
    );
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.getAllByRole('button', { name: 'الموافقة على الاسترداد' })).toHaveLength(2);
  });

  it('changing the status filter refetches with the explicit status', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([payment()]));
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('combobox'));
    await user.click(screen.getByRole('option', { name: 'يحتاج مراجعة يدوية' }));
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/tenant/payments', {
        query: { pageNumber: 1, pageSize: 20, status: 'RequiresManualReview' },
      }),
    );
  });

  it('approving a refund posts with no reason, toasts success, closes the dialog and refetches the list', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.includes('approve-refund')) {
        return Promise.resolve(payment({ status: 'Refunded', refundReason: null }));
      }
      return Promise.resolve(page([payment()]));
    });
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'الموافقة على الاسترداد' }));
    const dialog = await screen.findByRole('dialog');
    expect(
      within(dialog).getByText('سيتم استرداد 500 ج.م. للمريض عبر بوابة الدفع. لا يمكن التراجع عن هذا الإجراء.'),
    ).toBeTruthy();
    await user.click(within(dialog).getByRole('button', { name: 'الموافقة على الاسترداد' }));

    expect(await screen.findByText('تمت الموافقة على الاسترداد.')).toBeTruthy();
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/tenant/payments/11111111-1111-1111-1111-111111111111/approve-refund',
      { method: 'POST', body: { reason: null } },
    );
    // The success invalidated the list: it was fetched again.
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/tenant/payments').length).toBeGreaterThan(1);
  });

  it('a 409 already-refunded error toasts the friendly message and keeps the dialog open', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.includes('approve-refund')) {
        return Promise.reject(
          new ApiError(409, 'Already refunded.', { code: 'PAYMENT_ALREADY_REFUNDED' }),
        );
      }
      return Promise.resolve(page([payment()]));
    });
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'الموافقة على الاسترداد' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'الموافقة على الاسترداد' }));

    expect(await screen.findByText('تم استرداد هذه الدفعة من قبل.')).toBeTruthy();
    expect(screen.getByRole('dialog')).toBeTruthy();
  });

  it('an empty queue shows the empty state', async () => {
    mockApiFetch.mockResolvedValue(page([]));
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('مفيش مدفوعات للمراجعة')).toBeTruthy();
    expect(screen.getByText('المدفوعات التي تحتاج استرداد أو مراجعة يدوية هتظهر هنا.')).toBeTruthy();
  });

  it('TenantAdmin: the approve dialog has no approval-code field (the admin never needs a code)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([payment()]));
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'الموافقة على الاسترداد' }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).queryByLabelText(i18n.t('tenant.payments.approvalCode'))).toBeNull();
  });

  it('Reception: sees only the approve action and can send an optional approval code', async () => {
    useAuthStore.getState().setSession(session('Reception'));
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.includes('approve-refund')) {
        return Promise.resolve(payment({ status: 'Refunded' }));
      }
      return Promise.resolve(
        page([payment(), payment({ id: '55555555-5555-5555-5555-555555555555', patientName: 'Sara Ali', status: 'RequiresManualReview', gatewayTransactionId: null })]),
      );
    });
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.queryByRole('button', { name: i18n.t('tenant.payments.issueCode') })).toBeNull();
    expect(screen.queryByRole('button', { name: i18n.t('tenant.payments.recordTransaction') })).toBeNull();

    await user.click(screen.getAllByRole('button', { name: 'الموافقة على الاسترداد' })[0] as HTMLElement);
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByLabelText(i18n.t('tenant.payments.approvalCode')), ' 482 913 ');
    await user.click(within(dialog).getByRole('button', { name: 'الموافقة على الاسترداد' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/tenant/payments/11111111-1111-1111-1111-111111111111/approve-refund',
        { method: 'POST', body: { reason: null, approvalCode: '482913' } },
      ),
    );
  });

  it('Reception: a wrong approval code shows the mapped message and keeps the dialog open', async () => {
    useAuthStore.getState().setSession(session('Reception'));
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.includes('approve-refund')) {
        return Promise.reject(new ApiError(403, 'Invalid code.', { code: 'INVALID_APPROVAL_CODE' }));
      }
      return Promise.resolve(page([payment()]));
    });
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'الموافقة على الاسترداد' }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByLabelText(i18n.t('tenant.payments.approvalCode')), '000000');
    await user.click(within(dialog).getByRole('button', { name: 'الموافقة على الاسترداد' }));

    expect(await screen.findByText(i18n.t('tenant.payments.errors.invalidApprovalCode'))).toBeTruthy();
    expect(screen.getByRole('dialog')).toBeTruthy();
  });

  it('approve is disabled while the payment has no gateway transaction id', async () => {
    mockApiFetch.mockResolvedValue(
      page([payment({ status: 'RequiresManualReview', gatewayTransactionId: null })]),
    );
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(
      (screen.getByRole('button', { name: 'الموافقة على الاسترداد' }) as HTMLButtonElement).disabled,
    ).toBe(true);
  });

  it('TenantAdmin: issuing an approval code posts and shows the code once with its expiry', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.endsWith('/approval-codes')) {
        return Promise.resolve({
          codeId: '99999999-9999-9999-9999-999999999999',
          paymentId: '11111111-1111-1111-1111-111111111111',
          code: '482913',
          expiresAtUtc: '2026-12-09T10:10:00Z',
        });
      }
      return Promise.resolve(page([payment()]));
    });
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: i18n.t('tenant.payments.issueCode') }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: i18n.t('tenant.payments.issueCodeConfirm') }));

    expect(await screen.findByText('482913')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/tenant/payments/11111111-1111-1111-1111-111111111111/approval-codes',
      { method: 'POST' },
    );
  });

  it('TenantAdmin: APPROVAL_CODE_NOT_ENABLED explains the required refund mode', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.endsWith('/approval-codes')) {
        return Promise.reject(new ApiError(409, 'Not enabled.', { code: 'APPROVAL_CODE_NOT_ENABLED' }));
      }
      return Promise.resolve(page([payment()]));
    });
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: i18n.t('tenant.payments.issueCode') }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: i18n.t('tenant.payments.issueCodeConfirm') }));

    expect(
      await within(dialog).findByText(
        i18n.t('tenant.payments.codeNotEnabledHint', { mode: i18n.t('tenantAdmin.refunds.ReceptionWithApprovalCode') }),
      ),
    ).toBeTruthy();
  });

  it('TenantAdmin: records the gateway transaction on a manual-review payment without one', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.endsWith('/gateway-transaction')) {
        return Promise.resolve(payment({ status: 'RequiresManualReview', gatewayTransactionId: 'gw-77' }));
      }
      return Promise.resolve(
        page([
          payment({ status: 'RequiresManualReview', gatewayTransactionId: null }),
          payment({ id: '55555555-5555-5555-5555-555555555555', patientName: 'Sara Ali', status: 'RequiresManualReview' }),
        ]),
      );
    });
    renderWithProviders(<TenantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    // Only the row with no transaction id offers it.
    expect(screen.getAllByRole('button', { name: i18n.t('tenant.payments.recordTransaction') })).toHaveLength(1);
    // A code is useless until the transaction id exists (approve 409s first): only the other row offers it.
    expect(screen.getAllByRole('button', { name: i18n.t('tenant.payments.issueCode') })).toHaveLength(1);

    await user.click(screen.getByRole('button', { name: i18n.t('tenant.payments.recordTransaction') }));
    const dialog = await screen.findByRole('dialog');
    const confirm = within(dialog).getByRole('button', { name: i18n.t('tenant.payments.recordTransactionConfirm') });
    expect((confirm as HTMLButtonElement).disabled).toBe(true);
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(i18n.t('tenant.payments.transactionId')) }), ' gw-77 ');
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(i18n.t('tenant.payments.transactionReason')) }), 'Matched gateway report');
    await user.click(confirm);

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/tenant/payments/11111111-1111-1111-1111-111111111111/gateway-transaction',
        { method: 'POST', body: { gatewayTransactionId: 'gw-77', reason: 'Matched gateway report' } },
      ),
    );
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });
});
