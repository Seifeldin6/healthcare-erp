import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { earningsApi, validatePayoutAccount, type PayoutAccountResponse } from './earningsApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => mockApiFetch.mockReset());

const account: PayoutAccountResponse = {
  method: 'BankAccount',
  holderName: 'Sara Ali',
  bankName: 'National Bank',
  maskedSuffix: '4321',
  changedAtUtc: '2026-11-01T10:00:00Z',
  usableFromUtc: '2026-11-03T10:00:00Z',
};

describe('earningsApi — consultant self-service routes', () => {
  it('reads earnings and statements with paging', async () => {
    mockApiFetch.mockResolvedValue({});
    await earningsApi.getEarnings(2);
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultants/me/earnings', { query: { pageNumber: 2, pageSize: 20 } });
    await earningsApi.getStatements(3);
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultants/me/statements', { query: { pageNumber: 3, pageSize: 10 } });
  });

  it('loads the statement document with a column count, and the PDF as a blob', async () => {
    mockApiFetch.mockResolvedValue({});
    await earningsApi.statementDocument('s1', 32);
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultants/me/statements/s1/print', { query: { columns: 32 } });
    await earningsApi.statementPdf('s1');
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultants/me/statements/s1/print.pdf', { responseType: 'blob' });
  });

  it('returns the payout account, or null on 404 PAYOUT_ACCOUNT_NOT_FOUND', async () => {
    mockApiFetch.mockResolvedValueOnce(account);
    await expect(earningsApi.getPayoutAccount()).resolves.toEqual(account);
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultants/me/payout-account');

    mockApiFetch.mockRejectedValueOnce(new ApiError(404, 'No payout account is set yet.', { code: 'PAYOUT_ACCOUNT_NOT_FOUND' }));
    await expect(earningsApi.getPayoutAccount()).resolves.toBeNull();
  });

  it('rethrows any other payout-account failure', async () => {
    const err = new ApiError(403, 'Forbidden');
    mockApiFetch.mockRejectedValueOnce(err);
    await expect(earningsApi.getPayoutAccount()).rejects.toBe(err);
  });

  it('PUTs the payout account with trimmed text, compacted number and a null empty bank name', async () => {
    mockApiFetch.mockResolvedValue(account);
    await earningsApi.setPayoutAccount({ method: 'MobileWallet', holderName: '  Sara Ali ', accountNumber: '+20 100 123 4567', bankName: '  ' });
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultants/me/payout-account', {
      method: 'PUT',
      body: { method: 'MobileWallet', holderName: 'Sara Ali', accountNumber: '+201001234567', bankName: null },
    });
  });

  it('sends Arabic-Indic digits as ASCII digits (the validator accepts ASCII only)', async () => {
    mockApiFetch.mockResolvedValue(account);
    await earningsApi.setPayoutAccount({ method: 'MobileWallet', holderName: 'Sara Ali', accountNumber: '٠١٠٠ ١٢٣ ۴۵۶۷' });
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultants/me/payout-account', {
      method: 'PUT',
      body: { method: 'MobileWallet', holderName: 'Sara Ali', accountNumber: '01001234567', bankName: null },
    });
  });
});

describe('validatePayoutAccount (mirrors SetPayoutAccountRequestValidator)', () => {
  const base = { method: 'BankAccount' as const, holderName: 'Sara Ali', accountNumber: 'EG380019000500000000263180002', bankName: 'National Bank' };

  it('accepts a complete bank account (IBAN-style letters and digits)', () => {
    expect(validatePayoutAccount(base)).toEqual({});
  });

  it('requires holder name, and bank name only for a bank account', () => {
    expect(validatePayoutAccount({ ...base, holderName: ' ', bankName: '' })).toEqual({ holderName: 'required', bankName: 'required' });
    expect(validatePayoutAccount({ ...base, method: 'MobileWallet', bankName: null, accountNumber: '01001234567' })).toEqual({});
  });

  it('limits holder and bank names to 200 characters', () => {
    expect(validatePayoutAccount({ ...base, holderName: 'a'.repeat(201), bankName: 'b'.repeat(201) })).toEqual({ holderName: 'tooLong', bankName: 'tooLong' });
    // Checked on the trimmed text that is actually sent.
    expect(validatePayoutAccount({ ...base, holderName: ` ${'a'.repeat(200)} `, bankName: ` ${'b'.repeat(200)} ` })).toEqual({});
  });

  it('checks the account number length (6–64 without spaces) and characters', () => {
    expect(validatePayoutAccount({ ...base, accountNumber: '' }).accountNumber).toBe('required');
    expect(validatePayoutAccount({ ...base, accountNumber: '12 34 5' }).accountNumber).toBe('length');
    expect(validatePayoutAccount({ ...base, accountNumber: '1'.repeat(65) }).accountNumber).toBe('length');
    expect(validatePayoutAccount({ ...base, accountNumber: '123456#' }).accountNumber).toBe('characters');
    expect(validatePayoutAccount({ ...base, accountNumber: '12 34 56' }).accountNumber).toBeUndefined();
  });

  it('requires 7–15 digits (optional leading +) for a mobile wallet', () => {
    const wallet = { ...base, method: 'MobileWallet' as const };
    expect(validatePayoutAccount({ ...wallet, accountNumber: '+201001234567' }).accountNumber).toBeUndefined();
    expect(validatePayoutAccount({ ...wallet, accountNumber: 'ABC-1234' }).accountNumber).toBe('wallet');
    expect(validatePayoutAccount({ ...wallet, accountNumber: '1234567890123456' }).accountNumber).toBe('wallet');
    expect(validatePayoutAccount({ ...wallet, accountNumber: '٠١٠٠١٢٣٤٥٦٧' }).accountNumber).toBeUndefined();
  });
});
