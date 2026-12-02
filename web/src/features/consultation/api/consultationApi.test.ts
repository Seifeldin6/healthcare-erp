import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import {
  consultationApi,
  hasNextPage,
  hasPreviousPage,
  hasUnreviewedRedFlag,
  resolveListQuery,
  type ConsultationResponse,
} from './consultationApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => {
  vi.clearAllMocks();
});

describe('resolveListQuery', () => {
  it('defaults to page 1, size 20, no status', () => {
    expect(resolveListQuery()).toEqual({ status: undefined, pageNumber: 1, pageSize: 20 });
  });

  it('clamps pageSize to 1–50 and pageNumber to >= 1', () => {
    expect(resolveListQuery({ pageNumber: 0, pageSize: 500 }).pageNumber).toBe(1);
    expect(resolveListQuery({ pageNumber: 0, pageSize: 500 }).pageSize).toBe(50);
    expect(resolveListQuery({ pageNumber: -3, pageSize: 0 }).pageSize).toBe(1);
  });
});

describe('hasNextPage / hasPreviousPage', () => {
  // The envelope has no hasPreviousPage/hasNextPage (swagger, contract
  // §4.4) — the rule is pageNumber < totalPages / pageNumber > 1.
  it('next exists iff pageNumber < totalPages', () => {
    expect(hasNextPage({ pageNumber: 1, totalPages: 2 })).toBe(true);
    expect(hasNextPage({ pageNumber: 2, totalPages: 2 })).toBe(false);
    expect(hasNextPage({ pageNumber: 1, totalPages: 0 })).toBe(false);
    expect(hasNextPage({ pageNumber: 1, totalPages: 1 })).toBe(false);
  });

  it('previous exists iff pageNumber > 1', () => {
    expect(hasPreviousPage({ pageNumber: 1, totalPages: 3 })).toBe(false);
    expect(hasPreviousPage({ pageNumber: 2, totalPages: 3 })).toBe(true);
  });
});

describe('consultationApi', () => {
  it('listConsultations sends ONLY status + paging (no search/date/sort params)', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 20, totalPages: 0 });
    await consultationApi.listConsultations({ status: 'Pending', pageNumber: 2 });
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations', {
      query: { pageNumber: 2, pageSize: 20, status: 'Pending' },
    });
    // 'all' omits the status param entirely.
    await consultationApi.listConsultations();
    expect(mockApiFetch).toHaveBeenLastCalledWith('/telepharmacy/consultations', {
      query: { pageNumber: 1, pageSize: 20, status: undefined },
    });
  });

  it('listConsultations clamps pageSize to 50 before sending', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await consultationApi.listConsultations({ pageSize: 999 });
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations', {
      query: { pageNumber: 1, pageSize: 50, status: undefined },
    });
  });

  it('getConsultation calls GET /telepharmacy/consultations/{id}', async () => {
    mockApiFetch.mockResolvedValue({ consultation: { id: 'c1' } });
    await consultationApi.getConsultation('c1');
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1');
  });

  it('acceptConsultation POSTs { fee } to /{id}/accept', async () => {
    mockApiFetch.mockResolvedValue({ id: 'c1', status: 'AcceptedAwaitingPayment' });
    await consultationApi.acceptConsultation('c1', 200);
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/accept', {
      method: 'POST',
      body: { fee: 200 },
    });
  });

  it('rejectConsultation POSTs { rejectionReason } to /{id}/reject', async () => {
    mockApiFetch.mockResolvedValue({ id: 'c1', status: 'Rejected' });
    await consultationApi.rejectConsultation('c1', 'Outside my specialization.');
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/reject', {
      method: 'POST',
      body: { rejectionReason: 'Outside my specialization.' },
    });
  });

  it('getClinicalSummary calls GET /core/patients/{patientId}/clinical-summary', async () => {
    mockApiFetch.mockResolvedValue({ patient: { id: 'p1' }, clinicalSummary: { id: 's1' } });
    await consultationApi.getClinicalSummary('p1');
    expect(mockApiFetch).toHaveBeenCalledWith('/core/patients/p1/clinical-summary');
  });

  it('reviewRedFlag POSTs { decision, notes } to /{id}/red-flag-review', async () => {
    mockApiFetch.mockResolvedValue({ id: 'c1', status: 'Pending' });
    await consultationApi.reviewRedFlag('c1', 'Cleared', 'Re-assessed, non-cardiac.');
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/red-flag-review', {
      method: 'POST',
      body: { decision: 'Cleared', notes: 'Re-assessed, non-cardiac.' },
    });
  });

  it('reviewRedFlag sends notes: null when no notes are given (the API field is optional)', async () => {
    mockApiFetch.mockResolvedValue({ id: 'c1', status: 'Pending' });
    await consultationApi.reviewRedFlag('c1', 'EmergencyReferral');
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/red-flag-review', {
      method: 'POST',
      body: { decision: 'EmergencyReferral', notes: null },
    });
    // Whitespace-only notes are also sent as null, never as blank text.
    await consultationApi.reviewRedFlag('c1', 'Cleared', '   ');
    expect(mockApiFetch).toHaveBeenLastCalledWith('/telepharmacy/consultations/c1/red-flag-review', {
      method: 'POST',
      body: { decision: 'Cleared', notes: null },
    });
  });
});

describe('hasUnreviewedRedFlag', () => {
  // The exact server rule: HasRedFlags && RedFlagReviewedAtUtc is null (guide §3.6).
  const base: ConsultationResponse = {
    id: 'c1',
    patientId: 'p1',
    pharmacistProfileId: 'ph1',
    tenantId: null,
    agreedFeeAmount: 0,
    chiefComplaintAndSymptoms: null,
    clinicalSummaryConsentGranted: false,
    status: 'Pending',
    rejectionReason: null,
    requestedAtUtc: '2026-11-30T10:00:00Z',
    expiresAtUtc: '2026-12-07T10:00:00Z',
    acceptedAtUtc: null,
    completedAtUtc: null,
  };

  it('true only while flagged and never reviewed', () => {
    expect(hasUnreviewedRedFlag({ ...base, hasRedFlags: true, redFlagReviewedAtUtc: null })).toBe(true);
  });

  it('false once reviewed — the flag stays on the record but no longer blocks', () => {
    expect(
      hasUnreviewedRedFlag({
        ...base,
        hasRedFlags: true,
        redFlagReviewedAtUtc: '2026-11-30T11:00:00Z',
        redFlagReviewDecision: 'Cleared',
      }),
    ).toBe(false);
  });

  it('false when never flagged, and on old servers that omit the fields', () => {
    expect(hasUnreviewedRedFlag({ ...base, hasRedFlags: false })).toBe(false);
    expect(hasUnreviewedRedFlag(base)).toBe(false);
  });
});
