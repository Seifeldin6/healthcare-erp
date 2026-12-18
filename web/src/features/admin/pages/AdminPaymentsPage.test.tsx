import { afterEach, beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import i18n from '@/shared/i18n';
import { platformOpsLocale } from '@/shared/i18n/locales/modules/platformOps';
import { useAuthStore, type Session } from '@/app/store/authStore';
import type { AdminPaymentResponse } from '../api/adminPaymentApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import { AdminPaymentsPage } from './AdminPaymentsPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function payment(overrides: Partial<AdminPaymentResponse> = {}): AdminPaymentResponse {
  return {
    id: '11111111-1111-1111-1111-111111111111',
    patientId: '22222222-2222-2222-2222-222222222222',
    patientName: 'Ahmed Mahmoud',
    tenantId: null,
    providerUserId: '33333333-3333-3333-3333-333333333333',
    referenceEntityId: '44444444-4444-4444-4444-444444444444',
    referenceModule: 'Consultations',
    amount: 150,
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
    user: { id: 'user-1', role, tenantId: null, patientId: null },
    accessToken: 'token',
    refreshToken: null,
    expiresAt: Date.now() + 3600_000,
  };
}

beforeAll(() => {
  // The platformOps namespace is registered by the app's locale index; load it here so the page's own strings render.
  i18n.addResourceBundle('en', 'translation', { platformOps: platformOpsLocale.en }, true, true);
  i18n.addResourceBundle('ar', 'translation', { platformOps: platformOpsLocale.ar }, true, true);
});

beforeEach(() => {
  vi.clearAllMocks();
  useAuthStore.getState().setSession(session('SuperAdmin'));
});

afterEach(() => {
  useAuthStore.getState().clearSession();
});

describe('AdminPaymentsPage (SuperAdmin payments queue)', () => {
  it('renders the queue with no status param by default, the approve note, and the payment rows', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        payment(),
        payment({
          id: '55555555-5555-5555-5555-555555555555',
          patientName: 'Sara Ali',
          amount: 200,
          status: 'RequiresManualReview',
          manualReviewReason: 'المبلغ لا يطابق الاتفاق.',
        }),
      ]),
    );
    renderWithProviders(<AdminPaymentsPage />);

    expect(await screen.findByText('مدفوعات الأدمن')).toBeTruthy();
    // The note says who approves refunds, and that the platform admin records consultation gateway transactions.
    expect(screen.getByText(i18n.t('platformOps.payments.note'))).toBeTruthy();
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.getByText('150 ج.م.')).toBeTruthy();
    expect(screen.getByText('استرداد معلق')).toBeTruthy();
    expect(screen.getByText('Sara Ali')).toBeTruthy();
    expect(screen.getByText('200 ج.م.')).toBeTruthy();
    expect(screen.getByText('يحتاج مراجعة يدوية')).toBeTruthy();
    expect(screen.getByText('سبب المراجعة: المبلغ لا يطابق الاتفاق.')).toBeTruthy();
    expect(screen.getAllByText('Consultations')).toHaveLength(2);
    expect(screen.getAllByText('44444444')).toHaveLength(2);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/payments', {
      query: { pageNumber: 1, pageSize: 20, status: undefined },
    });
  });

  it('shows the refund reason under Refunded rows', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        payment({ status: 'Refunded', refundReason: 'Duplicate charge', refundedAtUtc: '2026-12-09T11:00:00Z' }),
      ]),
    );
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('تم الاسترداد')).toBeTruthy();
    expect(screen.getByText('سبب الاسترداد: Duplicate charge')).toBeTruthy();
  });

  it('has NO approve button (no SuperAdmin approve-refund endpoint exists)', async () => {
    mockApiFetch.mockResolvedValue(page([payment()]));
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.queryByRole('button', { name: 'الموافقة على الاسترداد' })).toBeNull();
  });

  it('offers "record gateway transaction" only on Consultations payments in manual review with no transaction id', async () => {
    mockApiFetch.mockResolvedValue(
      page([
        payment({ status: 'RequiresManualReview', gatewayTransactionId: null }),
        // Already has an id: backend 409 PAYMENT_TRANSACTION_ID_ALREADY_SET.
        payment({ id: '55555555-5555-5555-5555-555555555555', patientName: 'Sara Ali', status: 'RequiresManualReview' }),
        // Booking payments are the organization admin's (tenant gateway account): backend 404 for SuperAdmin.
        payment({
          id: '66666666-6666-6666-6666-666666666666',
          patientName: 'Omar Hassan',
          referenceModule: 'HospitalBookings',
          status: 'RequiresManualReview',
          gatewayTransactionId: null,
        }),
        // Not in manual review: backend 409 INVALID_PAYMENT_STATE.
        payment({ id: '77777777-7777-7777-7777-777777777777', patientName: 'Mona Adel', gatewayTransactionId: null }),
      ]),
    );
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.getAllByRole('button', { name: i18n.t('tenant.payments.recordTransaction') })).toHaveLength(1);
  });

  it('a caller who is not SuperAdmin gets no record button (backend policy "SuperAdmin")', async () => {
    useAuthStore.getState().setSession(session('TenantAdmin'));
    mockApiFetch.mockResolvedValue(page([payment({ status: 'RequiresManualReview', gatewayTransactionId: null })]));
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.queryByRole('button', { name: i18n.t('tenant.payments.recordTransaction') })).toBeNull();
  });

  it('records the gateway transaction (trimmed) and closes the dialog with a success toast', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.endsWith('/gateway-transaction')) {
        return Promise.resolve(payment({ status: 'RequiresManualReview', gatewayTransactionId: 'gw-77' }));
      }
      return Promise.resolve(page([payment({ status: 'RequiresManualReview', gatewayTransactionId: null })]));
    });
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: i18n.t('tenant.payments.recordTransaction') }));
    const dialog = await screen.findByRole('dialog');
    const confirm = within(dialog).getByRole('button', { name: i18n.t('tenant.payments.recordTransactionConfirm') });
    expect((confirm as HTMLButtonElement).disabled).toBe(true);
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(i18n.t('tenant.payments.transactionId')) }), ' gw-77 ');
    expect((confirm as HTMLButtonElement).disabled).toBe(true);
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(i18n.t('tenant.payments.transactionReason')) }), 'Matched gateway report');
    await user.click(confirm);

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/admin/payments/11111111-1111-1111-1111-111111111111/gateway-transaction',
        { method: 'POST', body: { gatewayTransactionId: 'gw-77', reason: 'Matched gateway report' } },
      ),
    );
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(await screen.findByText(i18n.t('tenant.payments.transactionRecorded'))).toBeTruthy();
  });

  it('a duplicate transaction id keeps the dialog open with the mapped error and no success toast', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.endsWith('/gateway-transaction')) {
        return Promise.reject(new ApiError(409, 'Duplicate.', { code: 'DUPLICATE_RESOURCE' }));
      }
      return Promise.resolve(page([payment({ status: 'RequiresManualReview', gatewayTransactionId: null })]));
    });
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: i18n.t('tenant.payments.recordTransaction') }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(i18n.t('tenant.payments.transactionId')) }), 'gw-1');
    await user.type(within(dialog).getByRole('textbox', { name: new RegExp(i18n.t('tenant.payments.transactionReason')) }), 'Matched');
    await user.click(within(dialog).getByRole('button', { name: i18n.t('tenant.payments.recordTransactionConfirm') }));

    expect(await screen.findByText(i18n.t('tenant.payments.errors.transactionIdInUse'))).toBeTruthy();
    expect(screen.getByRole('dialog')).toBeTruthy();
    expect(screen.queryByText(i18n.t('tenant.payments.transactionRecorded'))).toBeNull();
  });

  it('changing the status filter refetches with the explicit status', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([payment()]));
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('combobox'));
    await user.click(screen.getByRole('option', { name: 'مدفوع' }));
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/admin/payments', {
        query: { pageNumber: 1, pageSize: 20, status: 'Paid' },
      }),
    );
  });

  it('choosing several statuses sends them comma-separated; deselecting one keeps the rest', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([payment()]));
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('combobox'));
    await user.click(screen.getByRole('option', { name: 'فشل' }));
    await user.click(screen.getByRole('option', { name: 'مدفوع' }));
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/admin/payments', {
        query: { pageNumber: 1, pageSize: 20, status: 'Paid,Failed' },
      }),
    );

    await user.click(screen.getByRole('option', { name: 'مدفوع' }));
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenLastCalledWith('/admin/payments', {
        query: { pageNumber: 1, pageSize: 20, status: 'Failed' },
      }),
    );
  });

  it('the "all" filter sends every status name, comma-separated', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([payment()]));
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('combobox'));
    await user.click(screen.getByRole('option', { name: 'كل الحالات' }));
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/admin/payments', {
        query: {
          pageNumber: 1,
          pageSize: 20,
          status: 'Pending,Paid,Completed,Failed,RefundPending,Refunding,Refunded,RequiresManualReview',
        },
      }),
    );
  });

  it('an empty queue shows the empty state', async () => {
    mockApiFetch.mockResolvedValue(page([]));
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('مفيش مدفوعات للمراجعة')).toBeTruthy();
    expect(screen.getByText('المدفوعات التي تحتاج استرداد أو مراجعة يدوية هتظهر هنا.')).toBeTruthy();
  });

  it('an error shows the error state and retry refetches', async () => {
    const user = userEvent.setup();
    mockApiFetch
      .mockRejectedValueOnce(new ApiError(500, 'Server error.'))
      .mockResolvedValueOnce(page([payment()]));
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('حدث خطأ ما. تحقق من الاتصال وحاول مرة أخرى.')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: 'إعادة المحاولة' }));
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledTimes(2);
  });

  it('paginates: next fetches page 2, previous fetches page 1 again', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { query?: { pageNumber?: number } }) => {
      const p = options?.query?.pageNumber ?? 1;
      return Promise.resolve(
        page(
          p === 1
            ? [payment()]
            : [payment({ id: '66666666-6666-6666-6666-666666666666', patientName: 'Page Two Patient' })],
          p,
          2,
          2,
        ),
      );
    });
    renderWithProviders(<AdminPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.getByText(/صفحة 1 من 2/)).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'التالية' }));
    expect(await screen.findByText('Page Two Patient')).toBeTruthy();
    expect(screen.getByText(/صفحة 2 من 2/)).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/payments', {
      query: { pageNumber: 2, pageSize: 20, status: undefined },
    });

    await user.click(screen.getByRole('button', { name: 'السابقة' }));
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
  });
});
