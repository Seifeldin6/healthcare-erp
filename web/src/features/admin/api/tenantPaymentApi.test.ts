import { describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { tenantPaymentApi } from './tenantPaymentApi';
import type { AdminPaymentResponse } from '@/features/admin/api/adminPaymentApi';
import type { PagedResult } from '@/features/consultation/api/consultationApi';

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

describe('tenantPaymentApi.listPayments', () => {
  it('sends NO status param by default — the backend answers the RefundPending + RequiresManualReview queue', async () => {
    const page: PagedResult<AdminPaymentResponse> = {
      items: [payment()],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 20,
      totalPages: 1,
    };
    mockApiFetch.mockResolvedValue(page);
    await expect(tenantPaymentApi.listPayments()).resolves.toEqual(page);
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/payments', {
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
    await tenantPaymentApi.listPayments({ statusFilter: 'RequiresManualReview' });
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/payments', {
      query: { pageNumber: 1, pageSize: 20, status: 'RequiresManualReview' },
    });
  });

  it('sends all statuses comma-separated for the all filter', async () => {
    mockApiFetch.mockResolvedValue({
      items: [],
      totalCount: 0,
      pageNumber: 1,
      pageSize: 20,
      totalPages: 0,
    });
    await tenantPaymentApi.listPayments({ statusFilter: 'all' });
    expect(mockApiFetch).toHaveBeenCalledWith('/tenant/payments', {
      query: {
        pageNumber: 1,
        pageSize: 20,
        status: 'Pending,Paid,Completed,Failed,RefundPending,Refunding,Refunded,RequiresManualReview',
      },
    });
  });
});

describe('tenantPaymentApi.approveRefund', () => {
  it('posts the trimmed reason to the tenant approve-refund endpoint and returns the updated payment', async () => {
    const refunded = payment({ status: 'Refunded', refundReason: 'Patient request' });
    mockApiFetch.mockResolvedValue(refunded);
    await expect(
      tenantPaymentApi.approveRefund('11111111-1111-1111-1111-111111111111', '  Patient request  '),
    ).resolves.toEqual(refunded);
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/tenant/payments/11111111-1111-1111-1111-111111111111/approve-refund',
      { method: 'POST', body: { reason: 'Patient request' } },
    );
  });

  it('sends reason null when no reason is given, so the backend falls back to the payment reason', async () => {
    mockApiFetch.mockResolvedValue(payment({ status: 'Refunded' }));
    await tenantPaymentApi.approveRefund('11111111-1111-1111-1111-111111111111');
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/tenant/payments/11111111-1111-1111-1111-111111111111/approve-refund',
      { method: 'POST', body: { reason: null } },
    );
  });

  it('sends reason null for a blank reason', async () => {
    mockApiFetch.mockResolvedValue(payment({ status: 'Refunded' }));
    await tenantPaymentApi.approveRefund('11111111-1111-1111-1111-111111111111', '   ');
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/tenant/payments/11111111-1111-1111-1111-111111111111/approve-refund',
      { method: 'POST', body: { reason: null } },
    );
  });
});

describe('tenantPaymentApi.approveRefund with an approval code', () => {
  it('sends the trimmed approval code only when one is given', async () => {
    mockApiFetch.mockResolvedValue(payment({ status: 'Refunded' }));
    await tenantPaymentApi.approveRefund('11111111-1111-1111-1111-111111111111', undefined, ' 482913 ');
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/tenant/payments/11111111-1111-1111-1111-111111111111/approve-refund',
      { method: 'POST', body: { reason: null, approvalCode: '482913' } },
    );
  });

  it('omits a blank approval code', async () => {
    mockApiFetch.mockResolvedValue(payment({ status: 'Refunded' }));
    await tenantPaymentApi.approveRefund('11111111-1111-1111-1111-111111111111', 'x', '   ');
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/tenant/payments/11111111-1111-1111-1111-111111111111/approve-refund',
      { method: 'POST', body: { reason: 'x' } },
    );
  });
});

describe('tenantPaymentApi.issueApprovalCode', () => {
  it('posts with no body to the approval-codes endpoint', async () => {
    const issued = {
      codeId: '99999999-9999-9999-9999-999999999999',
      paymentId: '11111111-1111-1111-1111-111111111111',
      code: '482913',
      expiresAtUtc: '2026-12-09T10:10:00Z',
    };
    mockApiFetch.mockResolvedValue(issued);
    await expect(tenantPaymentApi.issueApprovalCode('11111111-1111-1111-1111-111111111111')).resolves.toEqual(issued);
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/tenant/payments/11111111-1111-1111-1111-111111111111/approval-codes',
      { method: 'POST' },
    );
  });
});

describe('tenantPaymentApi.recordGatewayTransaction', () => {
  it('posts the trimmed transaction id and reason', async () => {
    mockApiFetch.mockResolvedValue(payment({ status: 'RequiresManualReview', gatewayTransactionId: 'gw-77' }));
    await tenantPaymentApi.recordGatewayTransaction('11111111-1111-1111-1111-111111111111', ' gw-77 ', ' Matched report ');
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/tenant/payments/11111111-1111-1111-1111-111111111111/gateway-transaction',
      { method: 'POST', body: { gatewayTransactionId: 'gw-77', reason: 'Matched report' } },
    );
  });
});
