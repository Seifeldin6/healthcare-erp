import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { inpatientApi } from './inpatientApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));
const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => vi.clearAllMocks());

describe('inpatientApi deposit refund approval codes', () => {
  it('refundDeposit sends the approvalCode in the body', async () => {
    mockApiFetch.mockResolvedValueOnce({});
    await inpatientApi.refundDeposit('a1', { amount: 100, method: 'Cash', reason: 'discharged', overrideUnpaidCharges: false, approvalCode: '123456' });
    expect(mockApiFetch).toHaveBeenCalledWith(
      expect.stringMatching(/\/admissions\/a1\/deposit-refunds$/),
      expect.objectContaining({ method: 'POST', body: expect.objectContaining({ amount: 100, approvalCode: '123456' }) }),
    );
  });

  it('issueDepositRefundCode posts { amount } without an idempotency key', async () => {
    const issued = { codeId: 'c1', admissionId: 'a1', amount: 100, code: '482913', expiresAtUtc: '2026-12-10T09:05:00Z' };
    mockApiFetch.mockResolvedValueOnce(issued);
    await expect(inpatientApi.issueDepositRefundCode('a1', 100)).resolves.toEqual(issued);
    expect(mockApiFetch).toHaveBeenCalledWith(
      expect.stringMatching(/\/admissions\/a1\/deposit-refunds\/approval-codes$/),
      { method: 'POST', body: { amount: 100 }, idempotencyKey: false },
    );
  });
});
