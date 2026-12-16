import { describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import {
  approveRefundErrorKey,
  consultantPaymentApi,
} from './consultantPaymentApi';
import type { AdminPaymentResponse } from '@/features/admin/api/adminPaymentApi';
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

describe('consultantPaymentApi.listPayments', () => {
  it('sends NO status param by default — the backend answers the RefundPending + RequiresManualReview queue', async () => {
    const page: PagedResult<AdminPaymentResponse> = {
      items: [payment()],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 20,
      totalPages: 1,
    };
    mockApiFetch.mockResolvedValue(page);
    await expect(consultantPaymentApi.listPayments()).resolves.toEqual(page);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/payments', {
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
    await consultantPaymentApi.listPayments({ statusFilter: 'RequiresManualReview' });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/payments', {
      query: { pageNumber: 1, pageSize: 20, status: 'RequiresManualReview' },
    });
  });
});

describe('consultantPaymentApi.approveRefund', () => {
  it('posts the trimmed reason to the approve-refund endpoint and returns the updated payment', async () => {
    const refunded = payment({ status: 'Refunded', refundReason: 'Patient request' });
    mockApiFetch.mockResolvedValue(refunded);
    await expect(
      consultantPaymentApi.approveRefund('11111111-1111-1111-1111-111111111111', '  Patient request  '),
    ).resolves.toEqual(refunded);
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/consultations/payments/11111111-1111-1111-1111-111111111111/approve-refund',
      { method: 'POST', body: { reason: 'Patient request' } },
    );
  });

  it('sends reason null when no reason is given, so the backend falls back to the payment reason', async () => {
    mockApiFetch.mockResolvedValue(payment({ status: 'Refunded' }));
    await consultantPaymentApi.approveRefund('11111111-1111-1111-1111-111111111111');
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/consultations/payments/11111111-1111-1111-1111-111111111111/approve-refund',
      { method: 'POST', body: { reason: null } },
    );
  });

  it('sends reason null for a blank reason', async () => {
    mockApiFetch.mockResolvedValue(payment({ status: 'Refunded' }));
    await consultantPaymentApi.approveRefund('11111111-1111-1111-1111-111111111111', '   ');
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/consultations/payments/11111111-1111-1111-1111-111111111111/approve-refund',
      { method: 'POST', body: { reason: null } },
    );
  });
});

describe('approveRefundErrorKey', () => {
  it('maps 404 to notFound and 403 to forbidden', () => {
    expect(approveRefundErrorKey(new ApiError(404, 'Not found.'))).toBe(
      'consultation.payments.errors.notFound',
    );
    expect(approveRefundErrorKey(new ApiError(403, 'Forbidden.'))).toBe(
      'consultation.payments.errors.forbidden',
    );
  });

  it('maps each 409 code to its key', () => {
    expect(
      approveRefundErrorKey(
        new ApiError(409, 'Already refunded.', { code: 'PAYMENT_ALREADY_REFUNDED' }),
      ),
    ).toBe('consultation.payments.errors.alreadyRefunded');
    expect(
      approveRefundErrorKey(
        new ApiError(409, 'Bad state.', { code: 'INVALID_PAYMENT_STATE' }),
      ),
    ).toBe('consultation.payments.errors.invalidState');
    expect(
      approveRefundErrorKey(
        new ApiError(409, 'Gateway failed.', { code: 'REFUND_GATEWAY_FAILED' }),
      ),
    ).toBe('consultation.payments.errors.gatewayFailed');
  });

  it('returns null for unmapped errors (401 session expiry, unknown codes) so the raw message is shown', () => {
    expect(approveRefundErrorKey(new ApiError(401, 'Session expired.'))).toBeNull();
    expect(approveRefundErrorKey(new ApiError(409, 'Other.', { code: 'SOMETHING_ELSE' }))).toBeNull();
    expect(approveRefundErrorKey(new Error('boom'))).toBeNull();
  });
});
