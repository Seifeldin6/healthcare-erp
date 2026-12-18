import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { adminPayoutApi, currentMonthRange, dateRangeToInstants } from './adminPayoutApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);
const id = '77777777-7777-7777-7777-777777777777';

beforeEach(() => {
  vi.clearAllMocks();
  mockApiFetch.mockResolvedValue({});
});

describe('adminPayoutApi — consultant money routes (ConsultantPayoutEndpoints.cs)', () => {
  it('GETs and PUTs the commission by consultant profile id', async () => {
    await adminPayoutApi.getCommission(id);
    expect(mockApiFetch).toHaveBeenCalledWith(`/admin/consultants/${id}/commission`);
    await adminPayoutApi.setCommission(id, { percent: 12.5, effectiveFromUtc: null, reason: 'New contract' });
    expect(mockApiFetch).toHaveBeenLastCalledWith(`/admin/consultants/${id}/commission`, {
      method: 'PUT',
      body: { percent: 12.5, effectiveFromUtc: null, reason: 'New contract' },
    });
  });

  it('places a hold with a JSON reason and releases it with the reason as a query parameter', async () => {
    await adminPayoutApi.placePayoutHold(id, 'Fraud check');
    expect(mockApiFetch).toHaveBeenLastCalledWith(`/admin/consultants/${id}/payout-hold`, {
      method: 'POST',
      body: { reason: 'Fraud check' },
    });
    await adminPayoutApi.releasePayoutHold(id, 'Cleared');
    expect(mockApiFetch).toHaveBeenLastCalledWith(`/admin/consultants/${id}/payout-hold`, {
      method: 'DELETE',
      query: { reason: 'Cleared' },
    });
  });

  it('POSTs a signed ledger adjustment', async () => {
    await adminPayoutApi.addLedgerAdjustment(id, { amount: -50.25, reason: 'Duplicate payout' });
    expect(mockApiFetch).toHaveBeenLastCalledWith(`/admin/consultants/${id}/ledger-adjustments`, {
      method: 'POST',
      body: { amount: -50.25, reason: 'Duplicate payout' },
    });
  });
});

describe('adminPayoutApi — payouts queue and reports', () => {
  it('lists payouts with only the filters that are set, clamping pageSize to 100', async () => {
    await adminPayoutApi.listPayouts({ status: 'RequiresManualReview', pageSize: 500 });
    expect(mockApiFetch).toHaveBeenLastCalledWith('/admin/payouts', {
      query: { pageNumber: 1, pageSize: 100, status: 'RequiresManualReview' },
    });
    await adminPayoutApi.listPayouts({ consultantUserId: id, from: '2026-12-01T00:00:00.000Z', to: '2026-12-02T00:00:00.000Z' });
    expect(mockApiFetch).toHaveBeenLastCalledWith('/admin/payouts', {
      query: { pageNumber: 1, pageSize: 20, consultantUserId: id, from: '2026-12-01T00:00:00.000Z', to: '2026-12-02T00:00:00.000Z' },
    });
  });

  it('resolves a payout with outcome, gateway reference and reason', async () => {
    await adminPayoutApi.resolvePayout(id, { outcome: 'Paid', gatewayReference: 'GW-1', reason: 'Confirmed on gateway' });
    expect(mockApiFetch).toHaveBeenLastCalledWith(`/admin/payouts/${id}/resolve`, {
      method: 'POST',
      body: { outcome: 'Paid', gatewayReference: 'GW-1', reason: 'Confirmed on gateway' },
    });
  });

  it('calls the three report endpoints with the range (and groupBy / paging)', async () => {
    const range = { from: '2026-12-01T00:00:00.000Z', to: '2027-01-01T00:00:00.000Z' };
    await adminPayoutApi.commissionReport({ ...range, groupBy: 'consultant' });
    expect(mockApiFetch).toHaveBeenLastCalledWith('/admin/reports/commission', {
      query: { ...range, groupBy: 'consultant', pageNumber: 1, pageSize: 20 },
    });
    await adminPayoutApi.payoutsReport(range);
    expect(mockApiFetch).toHaveBeenLastCalledWith('/admin/reports/payouts', { query: range });
    await adminPayoutApi.balancesReport({ pageNumber: 3 });
    expect(mockApiFetch).toHaveBeenLastCalledWith('/admin/reports/consultant-balances', {
      query: { pageNumber: 3, pageSize: 20 },
    });
  });
});

describe('dateRangeToInstants', () => {
  it('maps inclusive local dates to [from local midnight, next local midnight)', () => {
    const r = dateRangeToInstants('2026-12-01', '2026-12-31');
    expect(r).toEqual({
      from: new Date(2026, 11, 1).toISOString(),
      to: new Date(2027, 0, 1).toISOString(),
    });
  });

  it('rejects a reversed, missing or longer-than-366-day range (the backend 400s INVALID_DATE_RANGE)', () => {
    expect(dateRangeToInstants('2026-12-10', '2026-12-01')).toBeNull();
    expect(dateRangeToInstants('', '2026-12-01')).toBeNull();
    expect(dateRangeToInstants('2025-01-01', '2026-12-31')).toBeNull();
  });

  it('the default range is this month up to today', () => {
    expect(currentMonthRange(new Date(2026, 11, 12))).toEqual({ from: '2026-12-01', to: '2026-12-12' });
  });
});
