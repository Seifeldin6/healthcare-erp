import { beforeAll, beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import i18n from '@/shared/i18n';
import { adminPayoutsLocale } from '@/shared/i18n/locales/modules/adminPayouts';
import { renderWithProviders } from '@/test/render';
import type { PayoutResponse } from '../api/adminPayoutApi';
import { ConsultantPayoutsPage } from './ConsultantPayoutsPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);
const L = adminPayoutsLocale.ar;

beforeAll(() => {
  i18n.addResourceBundle('ar', 'translation', { adminPayouts: adminPayoutsLocale.ar }, true, false);
});

function payout(overrides: Partial<PayoutResponse> = {}): PayoutResponse {
  return {
    id: 'p1',
    consultantUserId: 'u1',
    consultantName: 'Dr. Payee',
    periodStartUtc: '2026-12-01T00:00:00Z',
    periodEndUtc: '2026-12-08T00:00:00Z',
    amount: 1500,
    currency: 'EGP',
    status: 'RequiresManualReview',
    method: 'BankAccount',
    accountMaskedSuffix: '4321',
    gatewayProvider: 'Mock',
    gatewayPayoutId: null,
    failureCode: 'GATEWAY_TIMEOUT',
    createdAtUtc: '2026-12-08T03:00:00Z',
    paidAtUtc: null,
    failedAtUtc: null,
    resolvedByUserId: null,
    resolutionReason: null,
    ...overrides,
  };
}

const page = <T,>(items: T[]) => ({ items, totalCount: items.length, pageNumber: 1, pageSize: 20, totalPages: 1 });

beforeEach(() => {
  vi.clearAllMocks();
});

describe('ConsultantPayoutsPage', () => {
  it('lists payouts and offers Resolve only for a payout in manual review', async () => {
    mockApiFetch.mockResolvedValue(page([payout(), payout({ id: 'p2', status: 'Paid', failureCode: null })]));
    renderWithProviders(<ConsultantPayoutsPage />);
    expect(await screen.findAllByText('Dr. Payee')).toHaveLength(2);
    expect(screen.getAllByRole('button', { name: L.payouts.resolve })).toHaveLength(1);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/payouts', { query: { pageNumber: 1, pageSize: 20 } });
  });

  it('pre-filters by ?consultantUserId= from the consultants list', async () => {
    mockApiFetch.mockResolvedValue(page([payout()]));
    renderWithProviders(<ConsultantPayoutsPage />, { route: '/app/admin/payouts?consultantUserId=u1' });
    await screen.findByText('Dr. Payee');
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/payouts', { query: { pageNumber: 1, pageSize: 20, consultantUserId: 'u1' } });
  });

  it('resolve as Failed POSTs outcome + reason (no gateway reference) and toasts after success', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'POST') return Promise.resolve(payout({ status: 'Failed' }));
      return Promise.resolve(page([payout()]));
    });
    renderWithProviders(<ConsultantPayoutsPage />);
    await user.click(await screen.findByRole('button', { name: L.payouts.resolve }));
    const submit = screen.getByRole('button', { name: L.payouts.resolveSubmit });
    expect((submit as HTMLButtonElement).disabled).toBe(true);
    await user.click(screen.getByLabelText(L.payouts.outcomeFailed));
    expect(screen.queryByLabelText(L.payouts.gatewayReference, { exact: false })).toBeNull();
    await user.type(screen.getByLabelText(new RegExp(L.common.reason)), 'Gateway shows rejected');
    await user.click(submit);
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/payouts/p1/resolve', {
      method: 'POST',
      body: { outcome: 'Failed', gatewayReference: null, reason: 'Gateway shows rejected' },
    });
    expect(await screen.findByText(L.payouts.resolvedFailed)).toBeTruthy();
    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  });

  it('a 409 PAYOUT_NOT_RESOLVABLE shows its message and no success toast', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((_path: string, options?: { method?: string }) => {
      if (options?.method === 'POST') {
        return Promise.reject(new ApiError(409, 'Only a payout in RequiresManualReview can be resolved.', { code: 'PAYOUT_NOT_RESOLVABLE' }));
      }
      return Promise.resolve(page([payout()]));
    });
    renderWithProviders(<ConsultantPayoutsPage />);
    await user.click(await screen.findByRole('button', { name: L.payouts.resolve }));
    await user.type(screen.getByLabelText(L.payouts.gatewayReference, { exact: false }), 'GW-9');
    await user.type(screen.getByLabelText(new RegExp(L.common.reason)), 'Confirmed');
    await user.click(screen.getByRole('button', { name: L.payouts.resolveSubmit }));
    expect(mockApiFetch).toHaveBeenCalledWith('/admin/payouts/p1/resolve', {
      method: 'POST',
      body: { outcome: 'Paid', gatewayReference: 'GW-9', reason: 'Confirmed' },
    });
    expect(await screen.findByText(L.errors.PAYOUT_NOT_RESOLVABLE)).toBeTruthy();
    expect(screen.queryByText(L.payouts.resolvedPaid)).toBeNull();
    // The row is stale: the queue is refetched so it shows the real status.
    await waitFor(() =>
      expect(mockApiFetch.mock.calls.filter(([p, o]) => p === '/admin/payouts' && !o?.method).length).toBe(2),
    );
  });

  it('the payouts report requests the default month range and lists every status', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string) => {
      if (path === '/admin/reports/payouts') {
        return Promise.resolve({
          fromUtc: '', toUtc: '', currency: 'EGP',
          byStatus: [
            { status: 'Pending', count: 0, amount: 0 },
            { status: 'Processing', count: 0, amount: 0 },
            { status: 'Paid', count: 3, amount: 4500 },
            { status: 'Failed', count: 1, amount: 700 },
            { status: 'RequiresManualReview', count: 0, amount: 0 },
          ],
        });
      }
      return Promise.resolve(page([]));
    });
    renderWithProviders(<ConsultantPayoutsPage />);
    await user.click(screen.getByRole('tab', { name: L.payouts.tabs.payouts }));
    expect(await screen.findByText(L.payouts.statuses.Paid)).toBeTruthy();
    const call = mockApiFetch.mock.calls.find(([p]) => p === '/admin/reports/payouts');
    expect(call).toBeDefined();
    const query = (call?.[1] as { query: { from: string; to: string } } | undefined)?.query ?? { from: '', to: '' };
    expect(new Date(query.to).getTime()).toBeGreaterThan(new Date(query.from).getTime());
  });
});
