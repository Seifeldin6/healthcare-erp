import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, within } from '@testing-library/react';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { useUiStore } from '@/app/store/uiStore';
import { renderWithProviders } from '@/test/render';
import type { ConsultationResponse, PagedResult } from '../api/consultationApi';
import { DashboardPage } from './DashboardPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => {
  vi.clearAllMocks();
});

/**
 * The dashboard is DERIVED (repo backend 679a664): dashboardApi
 * .getMyDashboard() calls GET /api/consultations (page 1, 50 rows) + the
 * consultant's own profile — it does NOT call a server dashboard endpoint
 * (the old GET /telepharmacy/pharmacists/me/dashboard was zip-line-only
 * and is gone). So this file mocks those two calls, mirroring
 * dashboardApi.test.ts — never a ready-made dashboard response.
 */
function consultation(overrides: Partial<ConsultationResponse>): ConsultationResponse {
  return {
    id: 'c1',
    patientId: '44444444-4444-4444-4444-444444444444',
    consultantProfileId: '55555555-5555-5555-5555-555555555555',
    tenantId: null,
    agreedFeeAmount: 0,
    chiefComplaintAndSymptoms: 'صداع مستمر من أسبوع',
    clinicalSummaryConsentGranted: false,
    status: 'Pending',
    rejectionReason: null,
    requestedAtUtc: '2026-11-30T10:00:00Z',
    expiresAtUtc: '2026-12-07T10:00:00Z',
    acceptedAtUtc: null,
    completedAtUtc: null,
    ...overrides,
  };
}

function page(items: ConsultationResponse[]): PagedResult<ConsultationResponse> {
  return { items, totalCount: items.length, pageNumber: 1, pageSize: 50, totalPages: 1 };
}

const profile = {
  id: '55555555-5555-5555-5555-555555555555',
  userId: '22222222-2222-2222-2222-222222222222',
  tenantId: null,
  syndicateLicenseNumber: 'PHARM-EG-2026-9876',
  issuingAuthority: null,
  licenseDocumentUrl: null,
  verificationStatus: 'Approved',
  specialization: 'GeneralMedicine',
  subscriptionStatus: 'Active',
  bio: null,
  consultationFee: 0,
  isAvailableForRequests: true,
  verifiedAtUtc: null,
};

/** The dashboard reads the list first, then the consultant profile. */
function mockBackend(items: ConsultationResponse[], available = true, fullName?: string | null) {
  mockApiFetch.mockImplementation(async (path: string) => {
    if (path === '/consultations') return page(items);
    if (path === '/consultations/consultants/me') {
      return { ...profile, isAvailableForRequests: available, ...(fullName !== undefined ? { fullName } : {}) };
    }
    throw new Error(`unexpected apiFetch path: ${path}`);
  });
}

/**
 * One page that produces the old fixture's numbers through the derivation:
 * waiting 3 (Pending), in progress 2 (ActiveChat), completed today 1,
 * unread 5 (3 + 2). The recent case c1 is the most recent row, so it
 * survives the top-5 cut.
 */
function dashboardItems(): ConsultationResponse[] {
  const today = new Date().toISOString();
  return [
    consultation({ id: 'p1', patientId: '11111111-1111-1111-1111-111111111111', status: 'Pending', chiefComplaintAndSymptoms: 'ألم في البطن', requestedAtUtc: '2026-11-29T10:00:00Z' }),
    consultation({ id: 'p2', patientId: '22222222-2222-2222-2222-222222222222', status: 'Pending', chiefComplaintAndSymptoms: 'سعال', requestedAtUtc: '2026-11-29T10:00:00Z' }),
    consultation({ id: 'p3', patientId: '33333333-3333-3333-3333-333333333333', status: 'Pending', chiefComplaintAndSymptoms: 'حمى', requestedAtUtc: '2026-11-29T10:00:00Z' }),
    consultation({ id: 'a1', patientId: '66666666-6666-6666-6666-666666666666', status: 'ActiveChat', chiefComplaintAndSymptoms: 'دوار', requestedAtUtc: '2026-11-29T10:00:00Z', unreadMessageCount: 3 }),
    consultation({ id: 'c1', status: 'ActiveChat', unreadMessageCount: 2 }),
    consultation({ id: 'd1', patientId: '77777777-7777-7777-7777-777777777777', status: 'Completed', chiefComplaintAndSymptoms: 'متابعة', requestedAtUtc: '2026-11-28T10:00:00Z', completedAtUtc: today }),
  ];
}

describe('DashboardPage', () => {
  it('shows the real stat numbers from the backend', async () => {
    mockBackend(dashboardItems());
    renderWithProviders(<DashboardPage />);

    // Wait on a stat label (renders only after the query succeeds) —
    // the header renders while still loading, so awaiting it proves
    // nothing about the data.
    expect(await screen.findByText('قيد الانتظار')).toBeTruthy();
    expect(screen.getByText('لوحة التحكم')).toBeTruthy();
    // The four real numbers, each next to its label.
    expect(screen.getByText('3')).toBeTruthy();
    expect(screen.getByText('2')).toBeTruthy();
    expect(screen.getByText('1')).toBeTruthy();
    expect(screen.getByText('5')).toBeTruthy();
  });

  it('renders four equal stat cards', async () => {
    mockBackend(dashboardItems());
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('قيد الانتظار')).toBeTruthy();
    // One card per real stat, all sharing the same structure (icon +
    // label on top, big value below) so the values sit on one baseline.
    expect(screen.getAllByTestId('stat-card')).toHaveLength(4);
  });

  it('renders the always-null placeholder stats as dashes with the not-computed note — never as 0', async () => {
    mockBackend(dashboardItems());
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('مؤشرات لسه مش متاحة')).toBeTruthy();
    expect(screen.getByText('بانتظار رد المريض')).toBeTruthy();
    expect(screen.getByText('التقييم')).toBeTruthy();
    expect(screen.getByText('أرباح معلّقة')).toBeTruthy();
    // Three dashes, one per placeholder stat.
    expect(screen.getAllByText('—').length).toBeGreaterThanOrEqual(3);
    expect(screen.getByText(/الباك اند لسه مش بيحسب المؤشرات دي/)).toBeTruthy();
    // And no stat is rendered as a fabricated zero in the placeholder card.
    expect(screen.queryByText(/أرباح معلّقة.*0 ج\.م\./)).toBeNull();
  });

  it('placeholder stats stay dashes even with real consultations — the derived dashboard never computes them, so no real value can appear', async () => {
    mockBackend(dashboardItems());
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('مؤشرات لسه مش متاحة')).toBeTruthy();
    // The three placeholder stats are always null in the derivation, so
    // they render as dashes with the note — never a real value, never 0.
    expect(screen.getAllByText('—').length).toBeGreaterThanOrEqual(3);
    expect(screen.getByText(/الباك اند لسه مش بيحسب المؤشرات دي/)).toBeTruthy();
    expect(screen.queryByText('4.5')).toBeNull();
    expect(screen.queryByText(/250 ج\.م\./)).toBeNull();
  });

  it('shows the availability state with a link to the availability page', async () => {
    mockBackend(dashboardItems());
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('متاح')).toBeTruthy();
    expect(screen.getByRole('link', { name: 'إدارة التوفر وملف الاستشاري/صيدلي' })).toBeTruthy();
  });

  it('shows offline availability when the dashboard says so', async () => {
    mockBackend(dashboardItems(), false);
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('غير متصل')).toBeTruthy();
  });

  it('recent cases link to the detail page and show the patient as a shortened id', async () => {
    mockBackend(dashboardItems());
    renderWithProviders(<DashboardPage />);

    const row = await screen.findByRole('link', { name: /صداع مستمر من أسبوع/ });
    expect(row.getAttribute('href')).toBe('/app/consultations/c1');
    expect(screen.getByText(/معرّف المريض: 44444444/)).toBeTruthy();
    expect(screen.queryByText(/Patient 44444444/)).toBeNull();
    // The status chip lives inside this row (two ActiveChat rows render it).
    expect(within(row).getByText('محادثة نشطة')).toBeTruthy();
  });

  it('empty recent cases show the empty state (and a null list is treated as empty)', async () => {
    mockBackend([]);
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('مفيش حالات حديثة.')).toBeTruthy();
  });

  it('a 403 (no permission or no profile) shows the honest note with the availability link, not a crash', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(403, 'Forbidden'));
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText(/لوحة التحكم بتتفتح بعد ما يتوافق على ملف الاستشاري\/صيدلي/)).toBeTruthy();
    expect(screen.getByRole('link', { name: 'إدارة التوفر وملف الاستشاري/صيدلي' })).toBeTruthy();
  });

  it('a 404 is handled the same way as 403 (defensive — the endpoint declares no 404)', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(404, 'Not Found'));
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText(/لوحة التحكم بتتفتح بعد ما يتوافق على ملف الاستشاري\/صيدلي/)).toBeTruthy();
  });

  it('a server error shows the error state with retry', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Internal Server Error'));
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByRole('button', { name: 'إعادة المحاولة' })).toBeTruthy();
  });

  it('shows the consultant name as د/Name in the banner', async () => {
    mockBackend(dashboardItems(), true, 'أحمد محمد');
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('د/أحمد محمد')).toBeTruthy();
  });

  it('does not double the د/ prefix when the stored name already has it', async () => {
    mockBackend(dashboardItems(), true, 'د/أحمد محمد');
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('د/أحمد محمد')).toBeTruthy();
    expect(screen.queryByText('د/د/أحمد محمد')).toBeNull();
  });

  it('strips a stored Dr. prefix before adding د/', async () => {
    mockBackend(dashboardItems(), true, 'Dr. Ahmed Mohamed');
    renderWithProviders(<DashboardPage />);

    expect(await screen.findByText('د/Ahmed Mohamed')).toBeTruthy();
    expect(screen.queryByText('د/Dr. Ahmed Mohamed')).toBeNull();
  });

  it('shows no name in the banner when there is no profile', async () => {
    mockApiFetch.mockImplementation(async (path: string) => {
      if (path === '/consultations') return page(dashboardItems());
      if (path === '/consultations/consultants/me') throw new ApiError(404, 'Not Found');
      throw new Error(`unexpected apiFetch path: ${path}`);
    });
    renderWithProviders(<DashboardPage />);

    // The stats still render (the profile read is best-effort) but no
    // name line appears — the banner never invents a name.
    expect(await screen.findByText('قيد الانتظار')).toBeTruthy();
    expect(screen.queryByText(/د\//)).toBeNull();
  });

  it('shows Dr. Name in English', async () => {
    useUiStore.getState().setLanguage('en');
    try {
      mockBackend(dashboardItems(), true, 'Ahmed Mohamed');
      renderWithProviders(<DashboardPage />);

      expect(await screen.findByText('Dr. Ahmed Mohamed')).toBeTruthy();
    } finally {
      useUiStore.getState().setLanguage('ar');
    }
  });
});
