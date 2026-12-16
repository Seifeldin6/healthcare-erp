import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import type { AdminPaymentResponse } from '@/features/admin/api/adminPaymentApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import { ConsultantPaymentsPage } from './ConsultantPaymentsPage';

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

beforeEach(() => {
  vi.clearAllMocks();
});

describe('ConsultantPaymentsPage (own payments + refund approval)', () => {
  it('renders the own-payments queue with no status param by default', async () => {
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
    renderWithProviders(<ConsultantPaymentsPage />);

    expect(await screen.findByText('مدفوعاتي')).toBeTruthy();
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.getByText('150 ج.م.')).toBeTruthy();
    expect(screen.getByText('استرداد معلق')).toBeTruthy();
    expect(screen.getByText('Sara Ali')).toBeTruthy();
    expect(screen.getByText('يحتاج مراجعة يدوية')).toBeTruthy();
    expect(screen.getByText('سبب المراجعة: المبلغ لا يطابق الاتفاق.')).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/payments', {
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
    renderWithProviders(<ConsultantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();
    expect(screen.getAllByRole('button', { name: 'الموافقة على الاسترداد' })).toHaveLength(2);
  });

  it('changing the status filter refetches with the explicit status', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([payment()]));
    renderWithProviders(<ConsultantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('combobox'));
    await user.click(screen.getByRole('option', { name: 'يحتاج مراجعة يدوية' }));
    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations/payments', {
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
    renderWithProviders(<ConsultantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'الموافقة على الاسترداد' }));
    const dialog = await screen.findByRole('dialog');
    expect(
      within(dialog).getByText('سيتم استرداد 150 ج.م. للمريض عبر بوابة الدفع. لا يمكن التراجع عن هذا الإجراء.'),
    ).toBeTruthy();
    await user.click(within(dialog).getByRole('button', { name: 'الموافقة على الاسترداد' }));

    expect(await screen.findByText('تمت الموافقة على الاسترداد.')).toBeTruthy();
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/consultations/payments/11111111-1111-1111-1111-111111111111/approve-refund',
      { method: 'POST', body: { reason: null } },
    );
    // The success invalidated the list: it was fetched again.
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/consultations/payments').length).toBeGreaterThan(1);
  });

  it('approving with a typed reason posts that reason', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path.includes('approve-refund')) {
        return Promise.resolve(payment({ status: 'Refunded' }));
      }
      return Promise.resolve(page([payment()]));
    });
    renderWithProviders(<ConsultantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'الموافقة على الاسترداد' }));
    const dialog = await screen.findByRole('dialog');
    await user.type(within(dialog).getByLabelText('سبب الاسترداد'), 'Duplicate charge');
    await user.click(within(dialog).getByRole('button', { name: 'الموافقة على الاسترداد' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith(
        '/consultations/payments/11111111-1111-1111-1111-111111111111/approve-refund',
        { method: 'POST', body: { reason: 'Duplicate charge' } },
      ),
    );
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
    renderWithProviders(<ConsultantPaymentsPage />);
    expect(await screen.findByText('Ahmed Mahmoud')).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'الموافقة على الاسترداد' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'الموافقة على الاسترداد' }));

    expect(await screen.findByText('تم استرداد هذه الدفعة من قبل.')).toBeTruthy();
    expect(screen.getByRole('dialog')).toBeTruthy();
  });

  it('an empty queue shows the empty state', async () => {
    mockApiFetch.mockResolvedValue(page([]));
    renderWithProviders(<ConsultantPaymentsPage />);
    expect(await screen.findByText('مفيش مدفوعات للمراجعة')).toBeTruthy();
    expect(screen.getByText('المدفوعات التي تحتاج استرداد أو مراجعة يدوية هتظهر هنا.')).toBeTruthy();
  });
});
