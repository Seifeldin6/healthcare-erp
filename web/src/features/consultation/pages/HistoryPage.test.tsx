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
import type { ConsultationDetailResponse, ConsultationResponse, PagedResult } from '../api/consultationApi';
import { HistoryPage } from './HistoryPage';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const PATIENT_ID = '44444444-4444-4444-4444-444444444444';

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
    patientId: PATIENT_ID,
    consultantProfileId: '55555555-5555-5555-5555-555555555555',
    tenantId: '11111111-1111-1111-1111-111111111111',
    agreedFeeAmount: 150,
    chiefComplaintAndSymptoms: 'صداع مستمر من أسبوع',
    clinicalSummaryConsentGranted: false,
    status: 'Completed',
    rejectionReason: null,
    requestedAtUtc: '2026-11-30T10:00:00Z',
    expiresAtUtc: '2026-12-07T10:00:00Z',
    acceptedAtUtc: '2026-11-30T10:30:00Z',
    completedAtUtc: '2026-11-30T12:30:00Z',
    ...overrides,
  };
}

function detail(overrides: Partial<ConsultationDetailResponse> = {}): ConsultationDetailResponse {
  return {
    consultation: consultation(),
    chatRoomId: 'room-1',
    isChatReadOnly: true,
    chatRoom: { id: 'room-1', isReadOnly: true, openedAtUtc: '2026-11-30T11:00:00Z', closedAtUtc: '2026-11-30T12:30:00Z' },
    prescription: {
      id: 'rx1',
      prescriptionNumber: 'RX-1',
      clinicalDiagnosisSummary: 'صداع مزمن',
      interactionWarnings: null,
      dietaryAndLifestyleInstructions: null,
      durationDays: 7,
      pdfDocumentUrl: null,
      issuedAtUtc: '2026-11-30T12:00:00Z',
      items: [],
    },
    videoSession: null,
    ...overrides,
  };
}

function page<T>(items: T[], pageNumber = 1, totalPages = 1, totalCount = items.length): PagedResult<T> {
  return { items, totalCount, pageNumber, pageSize: 20, totalPages };
}

beforeEach(() => {
  vi.clearAllMocks();
});

function renderHistory() {
  return renderWithProviders(
    <AccessContext.Provider value={accessValue(pharmacistEnt, 'Pharmacist')}>
      <HistoryPage />
    </AccessContext.Provider>,
  );
}

describe('HistoryPage', () => {
  it('shows the recommendation summary and the honest duration per row', async () => {
    mockApiFetch.mockImplementation((path: string, options?: { query?: Record<string, unknown> }) => {
      if (path === '/consultations') {
        // The default "closed" view also fetches Cancelled in parallel.
        if (options?.query?.status === 'Cancelled') return Promise.resolve(page([]));
        return Promise.resolve(
          page([
            consultation(),
            consultation({
              id: 'c2',
              chiefComplaintAndSymptoms: 'ألم في المعدة',
              completedAtUtc: '2026-11-30T13:00:00Z',
            }),
          ]),
        );
      }
      if (path.includes('/consultations/c1')) return Promise.resolve(detail());
      if (path.includes('/consultations/c2')) {
        // No prescription, no chat room — the duration falls back to the
        // video duration (600s = 10 minutes).
        return Promise.resolve(
          detail({
            consultation: consultation({ id: 'c2', chiefComplaintAndSymptoms: 'ألم في المعدة', completedAtUtc: '2026-11-30T13:00:00Z' }),
            chatRoomId: null,
            chatRoom: null,
            prescription: null,
            videoSession: {
              videoSessionId: 'vs1',
              id: 'vs1',
              provider: 'Jitsi',
              serverUrl: null,
              roomName: null,
              joinUrl: null,
              providerType: 'Jitsi',
              externalRoomName: null,
              sessionStatus: 'Completed',
              startedAtUtc: '2026-11-30T12:00:00Z',
              endedAtUtc: '2026-11-30T12:10:00Z',
              durationSeconds: 600,
            },
          }),
        );
      }
      return Promise.reject(new ApiError(404, 'Not found.'));
    });
    renderHistory();

    // c1: summary from the prescription, duration from the chat room
    // (11:00 → 12:30 = 90 minutes).
    expect(await screen.findByText('صداع مزمن')).toBeTruthy();
    expect(screen.getByText('90 دقيقة')).toBeTruthy();
    // c2: no recommendation recorded, duration from the video (10 min).
    expect(screen.getByText('لم تُسجَّل توصية')).toBeTruthy();
    expect(screen.getByText('10 دقائق')).toBeTruthy();
    // Both rows are completed (2 row chips + the Completed filter chip).
    expect(screen.getAllByText('مكتملة')).toHaveLength(3);
    // The list is fetched with the Completed status filter, and the
    // default "closed" view also fetches Cancelled in parallel.
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations', {
      query: { pageNumber: 1, pageSize: 20, status: 'Completed' },
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations', {
      query: { pageNumber: 1, pageSize: 20, status: 'Cancelled' },
    });
  });

  it('a row links to the consultation detail', async () => {
    mockApiFetch.mockImplementation((path: string, options?: { query?: Record<string, unknown> }) => {
      if (path === '/consultations') {
        if (options?.query?.status === 'Cancelled') return Promise.resolve(page([]));
        return Promise.resolve(page([consultation()]));
      }
      return Promise.resolve(detail());
    });
    renderHistory();

    const link = await screen.findByRole('link', { name: 'فتح الحالة c1' });
    expect(link.getAttribute('href')).toBe('/app/consultations/c1');
  });

  it('the search box filters the loaded page client-side', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string, options?: { query?: Record<string, unknown> }) => {
      if (path === '/consultations') {
        if (options?.query?.status === 'Cancelled') return Promise.resolve(page([]));
        return Promise.resolve(
          page([
            consultation(),
            consultation({ id: 'c2', chiefComplaintAndSymptoms: 'ألم في المعدة' }),
          ]),
        );
      }
      if (path.includes('/consultations/c2')) {
        return Promise.resolve(
          detail({
            consultation: consultation({ id: 'c2', chiefComplaintAndSymptoms: 'ألم في المعدة' }),
            chatRoomId: null,
            chatRoom: null,
            prescription: null,
            videoSession: null,
          }),
        );
      }
      return Promise.resolve(detail());
    });
    renderHistory();

    await screen.findByText('صداع مزمن');
    await user.type(screen.getByLabelText('بحث'), 'معدة');

    await waitFor(() => expect(screen.queryByText('صداع مزمن')).toBeNull());
    expect(screen.getByText('لم تُسجَّل توصية')).toBeTruthy();
    // Typing in the search box refetches nothing: the two list calls
    // are the initial Completed + Cancelled fetches of the closed view.
    expect(mockApiFetch.mock.calls.filter(([p]) => p === '/consultations')).toHaveLength(2);
  });

  it('an empty list shows the empty state', async () => {
    mockApiFetch.mockResolvedValue(page([]));
    renderHistory();

    expect(await screen.findByText('لا توجد استشارات مغلقة بعد')).toBeTruthy();
    expect(screen.getByText('تظهر هنا الحالات المكتملة والملغاة.')).toBeTruthy();
  });

  it('the default closed view shows cancelled consultations too', async () => {
    mockApiFetch.mockImplementation((path: string, options?: { query?: Record<string, unknown> }) => {
      if (path === '/consultations') {
        if (options?.query?.status === 'Cancelled') {
          return Promise.resolve(
            page([
              consultation({
                id: 'c3',
                status: 'Cancelled',
                chiefComplaintAndSymptoms: 'طلب إلغاء',
                completedAtUtc: null,
                cancelledAtUtc: '2026-11-30T14:00:00Z',
              }),
            ]),
          );
        }
        return Promise.resolve(page([consultation()]));
      }
      if (path.includes('/consultations/c3')) {
        return Promise.resolve(
          detail({
            consultation: consultation({
              id: 'c3',
              status: 'Cancelled',
              chiefComplaintAndSymptoms: 'طلب إلغاء',
              completedAtUtc: null,
              cancelledAtUtc: '2026-11-30T14:00:00Z',
            }),
            chatRoomId: null,
            chatRoom: null,
            prescription: null,
            videoSession: null,
          }),
        );
      }
      return Promise.resolve(detail());
    });
    renderHistory();

    // Both the completed row and the cancelled row are visible by default.
    expect(await screen.findByRole('link', { name: 'فتح الحالة c1' })).toBeTruthy();
    expect(screen.getByRole('link', { name: 'فتح الحالة c3' })).toBeTruthy();
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations', {
      query: { pageNumber: 1, pageSize: 20, status: 'Completed' },
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations', {
      query: { pageNumber: 1, pageSize: 20, status: 'Cancelled' },
    });
  });

  it('the status filter switches between closed, completed and cancelled', async () => {
    const user = userEvent.setup();
    mockApiFetch.mockImplementation((path: string, options?: { query?: Record<string, unknown> }) => {
      if (path === '/consultations') {
        if (options?.query?.status === 'Cancelled') {
          return Promise.resolve(
            page([
              consultation({
                id: 'c3',
                status: 'Cancelled',
                chiefComplaintAndSymptoms: 'طلب إلغاء',
                completedAtUtc: null,
                cancelledAtUtc: '2026-11-30T14:00:00Z',
              }),
            ]),
          );
        }
        return Promise.resolve(page([consultation()]));
      }
      if (path.includes('/consultations/c3')) {
        return Promise.resolve(
          detail({
            consultation: consultation({
              id: 'c3',
              status: 'Cancelled',
              chiefComplaintAndSymptoms: 'طلب إلغاء',
              completedAtUtc: null,
              cancelledAtUtc: '2026-11-30T14:00:00Z',
            }),
            chatRoomId: null,
            chatRoom: null,
            prescription: null,
            videoSession: null,
          }),
        );
      }
      return Promise.resolve(detail());
    });
    renderHistory();

    await screen.findByRole('link', { name: 'فتح الحالة c1' });
    expect(screen.getByRole('link', { name: 'فتح الحالة c3' })).toBeTruthy();

    // Completed only: the cancelled row disappears.
    await user.click(screen.getByRole('button', { name: 'مكتملة' }));
    await waitFor(() => expect(screen.queryByRole('link', { name: 'فتح الحالة c3' })).toBeNull());
    expect(screen.getByRole('link', { name: 'فتح الحالة c1' })).toBeTruthy();

    // Cancelled only: the completed row disappears.
    await user.click(screen.getByRole('button', { name: 'ملغاة' }));
    await waitFor(() => expect(screen.queryByRole('link', { name: 'فتح الحالة c1' })).toBeNull());
    expect(screen.getByRole('link', { name: 'فتح الحالة c3' })).toBeTruthy();
  });
});
