import { beforeEach, describe, expect, it, vi } from 'vitest';
import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { renderWithProviders } from '@/test/render';
import { evaluateAccess } from '@/features/access-control/policy';
import { PERMISSIONS as P } from '@/features/access-control/permissions';
import type { Entitlements } from '@/features/access-control/types';
import { AccessContext, type AccessContextValue } from '@/features/access-control/hooks/useAccess';
import type { ConsultationResponse, PagedResult } from '../api/consultationApi';
import { ConsultationsPage } from './ConsultationsPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const pharmacistEnt: Entitlements = {
  tenant: { id: 't', name: 'T' },
  planName: 'Pro',
  subscriptionStatus: 'active',
  modules: ['consultation'],
  permissions: [P.consultationCaseView, P.consultationCaseManage, P.consultationMessageSend],
};

function accessValue(ent: Entitlements, role: string | null): AccessContextValue {
  return {
    status: 'ready',
    entitlements: ent,
    role,
    refresh: async () => {},
    check: (req) => evaluateAccess(ent, role, req),
    hasModule: (m) => evaluateAccess(ent, role, { module: m }).allowed,
    can: (p) => evaluateAccess(ent, role, { permission: p }).allowed,
  };
}

function consultation(overrides: Partial<ConsultationResponse> = {}): ConsultationResponse {
  return {
    id: 'c1',
    patientId: '44444444-4444-4444-4444-444444444444',
    consultantProfileId: '55555555-5555-5555-5555-555555555555',
    tenantId: '11111111-1111-1111-1111-111111111111',
    agreedFeeAmount: 150,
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

function page(
  items: ConsultationResponse[],
  pageNumber = 1,
  totalPages = 1,
  totalCount = items.length,
): PagedResult<ConsultationResponse> {
  return { items, totalCount, pageNumber, pageSize: 20, totalPages };
}

beforeEach(() => {
  vi.clearAllMocks();
});

function renderList(ent: Entitlements, role: string | null) {
  return renderWithProviders(
    <AccessContext.Provider value={accessValue(ent, role)}>
      <ConsultationsPage />
    </AccessContext.Provider>,
  );
}

describe('ConsultationsPage', () => {
  it('status filter changes the query to that status (and resets to page 1)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([consultation()]));
    renderList(pharmacistEnt, 'Pharmacist');

    await screen.findByText('صداع مستمر من أسبوع');

    // The initial fetch has no status param.
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations', {
      query: { pageNumber: 1, pageSize: 20, status: undefined },
    });

    await user.click(screen.getByRole('button', { name: 'بانتظار القبول' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations', {
        query: { pageNumber: 1, pageSize: 20, status: 'Pending' },
      }),
    );
  });

  it('the new statuses (PendingApproval / Confirmed / Cancelled) are real filter chips', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(page([consultation()]));
    renderList(pharmacistEnt, 'Pharmacist');

    await screen.findByText('صداع مستمر من أسبوع');
    expect(screen.getByRole('button', { name: 'بانتظار الموافقة' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'مؤكدة' })).toBeTruthy();
    expect(screen.getByRole('button', { name: 'ملغاة' })).toBeTruthy();

    await user.click(screen.getByRole('button', { name: 'مؤكدة' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations', {
        query: { pageNumber: 1, pageSize: 20, status: 'Confirmed' },
      }),
    );
  });

  it('next-page button is disabled on the last page (pageNumber < totalPages rule)', async () => {
    mockApiFetch.mockResolvedValue(page([consultation()], 2, 2, 21));
    renderList(pharmacistEnt, 'Pharmacist');

    await screen.findByText(/صفحة 2 من 2/);
    expect((screen.getByRole('button', { name: 'التالية' }) as HTMLButtonElement).disabled).toBe(true);
    expect((screen.getByRole('button', { name: 'السابقة' }) as HTMLButtonElement).disabled).toBe(false);
  });

  it('next-page button fetches the next page when one exists', async () => {
    const user = userEvent.setup();
    mockApiFetch
      .mockResolvedValueOnce(page([consultation()], 1, 2, 21))
      .mockResolvedValueOnce(page([consultation({ id: 'c2' })], 2, 2, 21));
    renderList(pharmacistEnt, 'Pharmacist');

    await screen.findByText(/صفحة 1 من 2/);
    await user.click(screen.getByRole('button', { name: 'التالية' }));

    await waitFor(() =>
      expect(mockApiFetch).toHaveBeenCalledWith('/consultations', {
        query: { pageNumber: 2, pageSize: 20, status: undefined },
      }),
    );
    expect(await screen.findByText(/صفحة 2 من 2/)).toBeTruthy();
  });

  it('the patient is shown as a shortened id, never a fabricated name', async () => {
    mockApiFetch.mockResolvedValue(page([consultation()]));
    renderList(pharmacistEnt, 'Pharmacist');

    await screen.findByText('صداع مستمر من أسبوع');
    // Honest label + first 8 chars of the id.
    expect(screen.getByText(/معرّف المريض: 44444444/)).toBeTruthy();
    // The old project fabricated `Patient ${patientId.slice(0, 8)}` as a name.
    expect(screen.queryByText(/Patient 44444444/)).toBeNull();
    expect(screen.queryByText(/مريض 44444444/)).toBeNull();
    // The old-design table columns — and the fee stays on the detail
    // page, not in the table.
    expect(screen.getByText('الشكوى الرئيسية')).toBeTruthy();
    expect(screen.getByText('وقت الاستلام')).toBeTruthy();
    expect(screen.queryByText(/الرسوم:/)).toBeNull();
  });

  it('rows render as a table with the old columns', async () => {
    mockApiFetch.mockResolvedValue(
      page([consultation(), consultation({ id: 'c2', chiefComplaintAndSymptoms: 'ألم في المعدة' })]),
    );
    renderList(pharmacistEnt, 'Pharmacist');

    await screen.findByText('صداع مستمر من أسبوع');
    expect(screen.getByText('ألم في المعدة')).toBeTruthy();
    // Header row + two data rows.
    expect(screen.getAllByRole('row')).toHaveLength(3);
    // 'الحالة' is both the id column and the status column (old design).
    expect(screen.getAllByText('الحالة').length).toBeGreaterThanOrEqual(2);
  });

  it('on narrow screens the rows fall back to the shared consultation cards', async () => {
    const originalMatchMedia = window.matchMedia;
    window.matchMedia = ((query: string) => ({
      matches: query.includes('max-width'),
      media: query,
      onchange: null,
      addListener() {},
      removeListener() {},
      addEventListener() {},
      removeEventListener() {},
      dispatchEvent: () => false,
    })) as unknown as typeof window.matchMedia;
    try {
      mockApiFetch.mockResolvedValue(
        page([consultation(), consultation({ id: 'c2', chiefComplaintAndSymptoms: 'ألم في المعدة' })]),
      );
      renderList(pharmacistEnt, 'Pharmacist');

      await screen.findByText('صداع مستمر من أسبوع');
      expect(screen.getByText('ألم في المعدة')).toBeTruthy();
      expect(screen.getAllByTestId('consultation-row')).toHaveLength(2);
      // The fee and the requested date live on the mobile card — both
      // loaded rows render one, so assert the count, not a single match.
      expect(screen.getAllByText(/الرسوم: 150 ج\.م\./)).toHaveLength(2);
    } finally {
      window.matchMedia = originalMatchMedia;
    }
  });

  it('a row links to the consultation detail', async () => {
    mockApiFetch.mockResolvedValue(page([consultation()]));
    renderList(pharmacistEnt, 'Pharmacist');

    const link = await screen.findByRole('link', { name: 'فتح الحالة c1' });
    expect(link.getAttribute('href')).toBe('/app/consultations/c1');
  });

  it('the search box filters the loaded page client-side (complaint or id)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(
      page([consultation(), consultation({ id: 'c2', chiefComplaintAndSymptoms: 'ألم في المعدة' })]),
    );
    renderList(pharmacistEnt, 'Pharmacist');

    await screen.findByText('صداع مستمر من أسبوع');
    await user.type(screen.getByLabelText('بحث'), 'معدة');

    await waitFor(() => expect(screen.queryByText('صداع مستمر من أسبوع')).toBeNull());
    expect(screen.getByText('ألم في المعدة')).toBeTruthy();
    // No server call for the search — it filters the loaded page only.
    expect(mockApiFetch).toHaveBeenCalledTimes(1);

    await user.clear(screen.getByLabelText('بحث'));
    expect(await screen.findByText('صداع مستمر من أسبوع')).toBeTruthy();
  });

  it('the received column sorts the loaded page (default desc, toggle to asc)', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockResolvedValue(
      page([
        consultation({ id: 'c-old', requestedAtUtc: '2026-11-29T10:00:00Z', chiefComplaintAndSymptoms: 'قديمة' }),
        consultation({ id: 'c-new', requestedAtUtc: '2026-11-30T10:00:00Z', chiefComplaintAndSymptoms: 'جديدة' }),
      ]),
    );
    renderList(pharmacistEnt, 'Pharmacist');

    await screen.findByText('قديمة');
    const rows = () => screen.getAllByRole('row').slice(1);
    // Default desc: newest first.
    expect(rows()[0]?.textContent).toContain('جديدة');
    expect(rows()[1]?.textContent).toContain('قديمة');

    await user.click(screen.getByRole('button', { name: 'وقت الاستلام' }));
    // Asc: oldest first.
    expect(rows()[0]?.textContent).toContain('قديمة');
    expect(rows()[1]?.textContent).toContain('جديدة');
  });

  it('empty list shows the empty state', async () => {
    mockApiFetch.mockResolvedValue(page([]));
    renderList(pharmacistEnt, 'Pharmacist');

    expect(await screen.findByText('مفيش استشارات بالحالة دي.')).toBeTruthy();
  });

  it('a 404 for a pharmacist without a profile points at profile creation', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(404, 'Pharmacist profile not found.'));
    renderList(pharmacistEnt, 'Pharmacist');

    expect(await screen.findByText(/معندكش ملف استشاري\/صيدلي لسه/)).toBeTruthy();
    expect(screen.getByRole('link', { name: 'إنشاء ملف الاستشاري/صيدلي' })).toBeTruthy();
  });

  it('a server error shows the error state with retry', async () => {
    mockApiFetch.mockRejectedValue(new ApiError(500, 'Internal Server Error'));
    renderList(pharmacistEnt, 'Pharmacist');

    expect(await screen.findByRole('button', { name: 'إعادة المحاولة' })).toBeTruthy();
  });
});
