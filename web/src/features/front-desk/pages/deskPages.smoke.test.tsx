import type { ReactElement } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useLocation } from 'react-router-dom';
import { apiFetch } from '@/shared/api/client';
import { renderWithProviders } from '@/test/render';
import { AccessContext, type AccessContextValue } from '@/features/access-control/hooks/useAccess';
import { CashDrawerPage } from './CashDrawerPage';
import { QueuePage } from './QueuePage';
import { ScheduleRulesPage } from './ScheduleRulesPage';
import { FeedbackPage, WaitlistPage } from './WaitlistFeedbackPages';
import { PatientRegistryPage } from '@/features/patients/pages/PatientRegistryPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));
const mockApiFetch = vi.mocked(apiFetch);

const BRANCH = '11111111-1111-1111-1111-111111111111';
const DEPT = '22222222-2222-2222-2222-222222222222';
const page = <T,>(items: T[]) => ({ items, totalCount: items.length, pageNumber: 1, pageSize: 20, totalPages: 1 });

function access(role: string): AccessContextValue {
  return {
    status: 'ready',
    entitlements: undefined,
    role,
    refresh: async () => {},
    check: () => ({ allowed: true }),
    hasModule: () => true,
    isReadOnly: () => false,
    can: () => true,
    profile: { userId: 'u-1', fullName: 'سارة محمود', branchId: BRANCH, branchName: 'فرع المعادي' },
  } as unknown as AccessContextValue;
}

const calls: { path: string; query?: Record<string, unknown> }[] = [];

function Search() {
  return <output data-testid="search">{useLocation().search}</output>;
}

function render(ui: ReactElement, role = 'TenantAdmin', route = '/x') {
  return renderWithProviders(
    <AccessContext.Provider value={access(role)}>
      {ui}
      <Search />
    </AccessContext.Provider>,
    { route },
  );
}

beforeEach(() => {
  calls.length = 0;
  mockApiFetch.mockReset();
  mockApiFetch.mockImplementation(async (path: string, options?: { query?: Record<string, unknown> }) => {
    calls.push({ path, query: options?.query });
    if (path.endsWith('/cash-drawer/shifts/current')) {
      return {
        shift: { id: 's-1', status: 'Open', openingBalance: 500, currency: 'EGP', openedAtUtc: '2026-12-12T08:00:00Z', cashierUserId: 'u-1' },
        cashCollected: 1200, cashRefunded: 0, nonCashCollected: 300, expectedCash: 1700,
        collections: [{ paymentMethod: 'Cash', count: 3, amount: 1200 }], refunds: [], deposits: null, depositRefunds: null,
      };
    }
    if (path.endsWith('/cash-drawer/shifts')) {
      return page([{ id: 's-2', status: 'Closed', openingBalance: 100, currency: 'EGP', openedAtUtc: '2026-12-11T08:00:00Z', closedAtUtc: '2026-12-11T16:00:00Z', cashierUserId: 'u-1', expectedCash: 900, countedCash: 880, variance: -20 }]);
    }
    if (path === '/tenant/staff') return page([{ id: 'r-1', fullName: 'منى علي', role: 'Reception', isActive: true }]);
    if (path.endsWith('/queue-display')) {
      return {
        hospitalCenterId: BRANCH, hospitalName: 'x', generatedAtUtc: '2026-12-12T09:00:00Z',
        departments: [{ departmentId: DEPT, departmentName: 'الباطنة', roomNumber: '12', nowServing: [{ queueNumber: 7, doctorName: 'د. أحمد', calledAtUtc: null }], waiting: [{ queueNumber: 8, doctorName: 'د. أحمد', calledAtUtc: null }], waitingCount: 1 }],
      };
    }
    if (path.endsWith('/hospitals')) {
      return page([{ id: BRANCH, name: 'فرع المعادي', departments: [{ id: DEPT, hospitalCenterId: BRANCH, name: 'الباطنة', specialty: 'x', roomNumber: '12', isActive: true }] }]);
    }
    if (path.endsWith('/bookings')) return page([]);
    if (path.includes('/schedule-blocks')) return page([]);
    if (path.endsWith('/waitlist')) return page([]);
    if (path.endsWith('/feedback')) return page([{ id: 'f-1', rating: 4, doctorName: 'د. أحمد', departmentName: 'الباطنة', comment: 'جيد', submittedAtUtc: '2026-12-10T10:00:00Z' }]);
    if (path.endsWith('/duplicates')) return page([]);
    if (path.includes('/schedules/slots')) return page([]);
    return page([]);
  });
});

describe('front-desk pages (smoke)', () => {
  it('cash drawer: shows the open shift readouts and sends the new shift-history filters', async () => {
    const user = userEvent.setup();
    render(<CashDrawerPage />, 'TenantAdmin', '/x?from=2026-12-01&to=2026-12-11&cashier=r-1');
    expect(await screen.findByRole('heading', { level: 1 })).toBeTruthy();
    await waitFor(() => expect(calls.some((c) => c.path.endsWith('/cash-drawer/shifts') && c.query?.cashierUserId === 'r-1' && typeof c.query?.from === 'string' && typeof c.query?.to === 'string')).toBe(true));
    expect(await screen.findAllByText('1,700.00')).toBeTruthy();
    await user.click(screen.getByRole('button', { name: /مغلقة|Closed/ }));
    await waitFor(() => expect(screen.getByTestId('search').textContent).toContain('status=Closed'));
  });

  it('cash drawer: Reception never sends cashierUserId', async () => {
    render(<CashDrawerPage />, 'Reception', '/x?cashier=r-1');
    await waitFor(() => expect(calls.some((c) => c.path.endsWith('/cash-drawer/shifts'))).toBe(true));
    expect(calls.filter((c) => c.path.endsWith('/cash-drawer/shifts')).every((c) => c.query?.cashierUserId === undefined)).toBe(true);
  });

  it('queue: passes the department from the URL to the queue board', async () => {
    render(<QueuePage />, 'Reception', `/x?department=${DEPT}`);
    await waitFor(() => expect(calls.some((c) => c.path.endsWith('/queue-display') && c.query?.departmentId === DEPT)).toBe(true));
    expect(await screen.findByRole('heading', { level: 3, name: 'الباطنة' })).toBeTruthy();
  });

  it('schedule rules: from/to dates reach the blocks query (past allowed)', async () => {
    render(<ScheduleRulesPage />, 'TenantAdmin', '/x?from=2025-01-01&to=2025-01-31');
    await waitFor(() => expect(calls.some((c) => c.path.includes('/schedule-blocks') && typeof c.query?.to === 'string')).toBe(true));
    const q = calls.find((c) => c.path.includes('/schedule-blocks'))!.query!;
    expect(new Date(String(q.from)).getFullYear()).toBe(2025);
    expect(new Date(String(q.to)).getTime()).toBeGreaterThan(new Date(String(q.from)).getTime());
  });

  it('waitlist and feedback render with their filter rows', async () => {
    render(<WaitlistPage />, 'Reception', '/x?status=Offered');
    await waitFor(() => expect(calls.some((c) => c.path.endsWith('/waitlist') && c.query?.status === 'Offered')).toBe(true));
    render(<FeedbackPage />, 'TenantAdmin');
    expect(await screen.findByText('جيد')).toBeTruthy();
  });

  it('patient registry renders the faceplate tabs and the search prompt', async () => {
    render(<PatientRegistryPage />, 'Reception', '/x?tab=search');
    expect(await screen.findAllByRole('tab')).toHaveLength(3);
    expect(screen.getByRole('tabpanel')).toBeTruthy();
  });
});
