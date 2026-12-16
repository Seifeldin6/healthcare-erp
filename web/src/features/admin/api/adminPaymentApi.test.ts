import { describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import {
  PAYMENT_STATUSES,
  adminPaymentApi,
  canRecordPlatformTransaction,
  paymentStatusTone,
  resolvePaymentListQuery,
  type AdminPaymentResponse,
} from './adminPaymentApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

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

describe('resolvePaymentListQuery', () => {
  it('defaults to no status (the backend default queue), page 1, size 20', () => {
    expect(resolvePaymentListQuery()).toEqual({ status: undefined, pageNumber: 1, pageSize: 20 });
    expect(resolvePaymentListQuery({})).toEqual({ status: undefined, pageNumber: 1, pageSize: 20 });
  });

  it('maps a single status to its name', () => {
    expect(resolvePaymentListQuery({ statusFilter: 'Paid' })).toEqual({
      status: 'Paid',
      pageNumber: 1,
      pageSize: 20,
    });
  });

  it('maps "all" to every status name, comma-separated', () => {
    expect(resolvePaymentListQuery({ statusFilter: 'all' }).status).toBe(
      PAYMENT_STATUSES.join(','),
    );
  });

  it('clamps pageNumber to >= 1 and pageSize to 1–50', () => {
    expect(resolvePaymentListQuery({ pageNumber: 0, pageSize: 500 })).toEqual({
      status: undefined,
      pageNumber: 1,
      pageSize: 50,
    });
  });
});

describe('adminPaymentApi.listPayments', () => {
  it('sends NO status param by default — the backend answers the RefundPending + RequiresManualReview queue', async () => {
    const page: PagedResult<AdminPaymentResponse> = {
      items: [payment()],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 20,
      totalPages: 1,
    };
    mockApiFetch.mockResolvedValue(page);
    await expect(adminPaymentApi.listPayments()).resolves.toEqual(page);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/payments', {
      query: { pageNumber: 1, pageSize: 20, status: undefined },
    });
  });

  it('sends the explicit status param when a status is chosen', async () => {
    mockApiFetch.mockResolvedValue({
      items: [],
      totalCount: 0,
      pageNumber: 1,
      pageSize: 20,
      totalPages: 0,
    });
    await adminPaymentApi.listPayments({ statusFilter: 'Refunded', pageNumber: 2 });
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/payments', {
      query: { pageNumber: 2, pageSize: 20, status: 'Refunded' },
    });
  });

  it('sends all status names for the "all" filter', async () => {
    mockApiFetch.mockResolvedValue({
      items: [],
      totalCount: 0,
      pageNumber: 1,
      pageSize: 20,
      totalPages: 0,
    });
    await adminPaymentApi.listPayments({ statusFilter: 'all' });
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/payments', {
      query: { pageNumber: 1, pageSize: 20, status: PAYMENT_STATUSES.join(',') },
    });
  });
});

describe('paymentStatusTone', () => {
  it('maps every status to its tone (manual-review + refund-pending warn, refunded/paid/completed ok, failed errors)', () => {
    expect(paymentStatusTone).toEqual({
      Pending: 'neutral',
      Paid: 'success',
      Completed: 'success',
      Failed: 'error',
      RefundPending: 'warning',
      Refunding: 'neutral',
      Refunded: 'success',
      RequiresManualReview: 'warning',
    });
  });
});

describe('adminPaymentApi.recordGatewayTransaction', () => {
  it('POSTs the trimmed id and reason to /admin/payments/{id}/gateway-transaction', async () => {
    const updated = payment({ status: 'RequiresManualReview', gatewayTransactionId: 'gw-9' });
    mockApiFetch.mockResolvedValue(updated);
    await expect(
      adminPaymentApi.recordGatewayTransaction('11111111-1111-1111-1111-111111111111', '  gw-9 ', ' Matched report '),
    ).resolves.toEqual(updated);
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/admin/payments/11111111-1111-1111-1111-111111111111/gateway-transaction',
      { method: 'POST', body: { gatewayTransactionId: 'gw-9', reason: 'Matched report' } },
    );
  });
});

describe('canRecordPlatformTransaction', () => {
  it('is true only for a Consultations payment in RequiresManualReview with no transaction id (backend scope + checks)', () => {
    expect(canRecordPlatformTransaction(payment({ status: 'RequiresManualReview', gatewayTransactionId: null }))).toBe(true);
    expect(canRecordPlatformTransaction(payment({ status: 'RequiresManualReview', gatewayTransactionId: 'txn-1' }))).toBe(false);
    expect(canRecordPlatformTransaction(payment({ status: 'RefundPending', gatewayTransactionId: null }))).toBe(false);
    // Backend checks `GatewayTransactionId is not null`, so even a blank stored id is already set.
    expect(canRecordPlatformTransaction(payment({ status: 'RequiresManualReview', gatewayTransactionId: '' }))).toBe(false);
    expect(
      canRecordPlatformTransaction(
        payment({ referenceModule: 'HospitalBookings', status: 'RequiresManualReview', gatewayTransactionId: null }),
      ),
    ).toBe(false);
  });
});
