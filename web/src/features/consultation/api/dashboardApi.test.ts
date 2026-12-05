import { describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { dashboardApi, type PharmacistDashboardResponse } from './dashboardApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

function response(overrides: Partial<PharmacistDashboardResponse> = {}): PharmacistDashboardResponse {
  return {
    stats: {
      waiting: 3,
      inProgress: 2,
      awaitingPatient: null,
      completedToday: 1,
      rating: null,
      unreadMessages: 5,
      pendingEarnings: null,
    },
    recentCases: [
      {
        id: 'c1',
        patientId: '44444444-4444-4444-4444-444444444444',
        status: 'ActiveChat',
        requestedAtUtc: '2026-11-30T10:00:00Z',
        chiefComplaintAndSymptoms: 'صداع مستمر من أسبوع',
      },
    ],
    isAvailableForRequests: true,
    ...overrides,
  };
}

describe('dashboardApi', () => {
  it('fetches the pharmacist dashboard from the right path, no params', async () => {
    mockApiFetch.mockResolvedValue(response());
    const data = await dashboardApi.getMyDashboard();

    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me/dashboard');
    expect(data.stats.waiting).toBe(3);
    expect(data.isAvailableForRequests).toBe(true);
  });

  it('passes the always-null placeholder stats through untouched (the page renders them as unavailable, never as 0)', async () => {
    mockApiFetch.mockResolvedValue(response());
    const data = await dashboardApi.getMyDashboard();

    expect(data.stats.awaitingPatient).toBeNull();
    expect(data.stats.rating).toBeNull();
    expect(data.stats.pendingEarnings).toBeNull();
  });

  it('passes real placeholder values through when the backend ever returns them', async () => {
    mockApiFetch.mockResolvedValue(
      response({
        stats: {
          waiting: 0,
          inProgress: 0,
          awaitingPatient: 2,
          completedToday: 0,
          rating: 4.5,
          unreadMessages: 0,
          pendingEarnings: 250,
        },
      }),
    );
    const data = await dashboardApi.getMyDashboard();

    expect(data.stats.awaitingPatient).toBe(2);
    expect(data.stats.rating).toBe(4.5);
    expect(data.stats.pendingEarnings).toBe(250);
  });

  it('passes a null recentCases list through (the page treats it as empty)', async () => {
    mockApiFetch.mockResolvedValue(response({ recentCases: null }));
    const data = await dashboardApi.getMyDashboard();

    expect(data.recentCases).toBeNull();
  });
});
