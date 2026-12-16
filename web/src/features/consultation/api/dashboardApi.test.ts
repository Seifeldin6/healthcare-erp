import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { ApiError } from '@/shared/api/errors';
import { dashboardApi } from './dashboardApi';
import type { ConsultationResponse, PagedResult } from './consultationApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => {
  vi.clearAllMocks();
});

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
function mockBackend(items: ConsultationResponse[], profileValue: unknown = profile) {
  mockApiFetch.mockImplementation(async (path: string) => {
    if (path === '/consultations') return page(items);
    if (path === '/consultations/consultants/me') {
      if (profileValue instanceof Error) throw profileValue;
      return profileValue;
    }
    throw new Error(`unexpected apiFetch path: ${path}`);
  });
}

describe('dashboardApi (derived — no server dashboard endpoint on the pure repo backend)', () => {
  it('never calls the dead /me/dashboard endpoint', async () => {
    mockBackend([]);
    await dashboardApi.getMyDashboard();
    expect(mockApiFetch.mock.calls.map(([p]) => p)).not.toContain(
      '/telepharmacy/pharmacists/me/dashboard',
    );
    expect(mockApiFetch.mock.calls.map(([p]) => p)).not.toContain(
      '/consultations/consultants/me/dashboard',
    );
  });

  it('derives waiting / inProgress / completedToday / unreadMessages from GET /api/consultations', async () => {
    const today = new Date().toISOString();
    const yesterday = new Date(Date.now() - 86_400_000).toISOString();
    mockBackend([
      consultation({ id: 'c1', status: 'Pending' }),
      consultation({ id: 'c2', status: 'PendingApproval' }),
      consultation({ id: 'c3', status: 'ActiveChat', unreadMessageCount: 2 }),
      consultation({ id: 'c4', status: 'InVideoCall', unreadMessageCount: 3 }),
      consultation({ id: 'c5', status: 'Confirmed' }),
      consultation({ id: 'c6', status: 'Completed', completedAtUtc: today }),
      consultation({ id: 'c7', status: 'Completed', completedAtUtc: yesterday }),
      consultation({ id: 'c8', status: 'Rejected' }),
    ]);
    const data = await dashboardApi.getMyDashboard();

    expect(mockApiFetch).toHaveBeenCalledWith('/consultations', {
      query: { pageNumber: 1, pageSize: 50 },
    });
    expect(data.stats.waiting).toBe(2);
    expect(data.stats.inProgress).toBe(3);
    expect(data.stats.completedToday).toBe(1);
    expect(data.stats.unreadMessages).toBe(5);
    expect(data.isAvailableForRequests).toBe(true);
  });

  it('returns the 5 most recent consultations by requestedAtUtc desc', async () => {
    mockBackend([
      consultation({ id: 'c1', requestedAtUtc: '2026-11-28T10:00:00Z' }),
      consultation({ id: 'c2', requestedAtUtc: '2026-12-01T10:00:00Z' }),
      consultation({ id: 'c3', requestedAtUtc: '2026-11-29T10:00:00Z' }),
      consultation({ id: 'c4', requestedAtUtc: '2026-12-02T10:00:00Z' }),
      consultation({ id: 'c5', requestedAtUtc: '2026-11-27T10:00:00Z' }),
      consultation({ id: 'c6', requestedAtUtc: '2026-12-03T10:00:00Z' }),
    ]);
    const data = await dashboardApi.getMyDashboard();
    expect(data.recentCases?.map((c) => c.id)).toEqual(['c6', 'c4', 'c2', 'c3', 'c1']);
    expect(data.recentCases?.[0]).toMatchObject({
      id: 'c6',
      patientId: '44444444-4444-4444-4444-444444444444',
      status: 'Pending',
      requestedAtUtc: '2026-12-03T10:00:00Z',
      chiefComplaintAndSymptoms: 'صداع مستمر من أسبوع',
    });
  });

  it('keeps the always-null placeholder stats null (the page renders them as unavailable, never as 0)', async () => {
    mockBackend([]);
    const data = await dashboardApi.getMyDashboard();
    expect(data.stats.awaitingPatient).toBeNull();
    expect(data.stats.rating).toBeNull();
    // the earnings call is not mocked here, so it fails and stays null (not 0)
    expect(data.stats.pendingEarnings).toBeNull();
  });

  it('shows the real pending ledger balance from the earnings API as pendingEarnings', async () => {
    mockApiFetch.mockImplementation(async (path: string) => {
      if (path === '/consultations') return page([]);
      if (path === '/consultations/consultants/me') return profile;
      if (path === '/consultants/me/earnings') {
        return {
          currency: 'EGP',
          pendingAmount: 350,
          availableAmount: 0,
          onPayoutHold: false,
          commissionPercent: null,
          minimumPayoutAmount: 0,
          nextPayoutRunAtUtc: '',
          entries: page([]),
        };
      }
      throw new Error(`unexpected apiFetch path: ${path}`);
    });
    const data = await dashboardApi.getMyDashboard();
    expect(data.stats.pendingEarnings).toBe(350);
  });

  it('reports not-available when there is no consultant profile (404), without failing', async () => {
    mockBackend([], new ApiError(404, 'Not Found'));
    const data = await dashboardApi.getMyDashboard();
    expect(data.isAvailableForRequests).toBe(false);
    expect(data.stats.waiting).toBe(0);
    expect(data.recentCases).toEqual([]);
  });

  it('surfaces the consultant fullName from the profile', async () => {
    mockBackend([], { ...profile, fullName: 'أحمد محمد' });
    const data = await dashboardApi.getMyDashboard();
    expect(data.fullName).toBe('أحمد محمد');
  });

  it('fullName is null when there is no profile (the banner shows no name, never an invented one)', async () => {
    mockBackend([], new ApiError(404, 'Not Found'));
    const data = await dashboardApi.getMyDashboard();
    expect(data.fullName).toBeNull();
  });

  it('returns zeros and an empty recent list when there are no consultations', async () => {
    mockBackend([]);
    const data = await dashboardApi.getMyDashboard();
    expect(data.stats).toEqual({
      waiting: 0,
      inProgress: 0,
      awaitingPatient: null,
      completedToday: 0,
      rating: null,
      unreadMessages: 0,
      pendingEarnings: null,
    });
    expect(data.recentCases).toEqual([]);
  });
});
