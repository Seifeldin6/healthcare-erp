import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import {
  consultationApi,
  hasNextPage,
  hasPreviousPage,
  resolveListQuery,
  type CreateConsultationRequest,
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
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations', {
      query: { pageNumber: 2, pageSize: 20, status: 'Pending' },
    });
    // 'all' omits the status param entirely.
    await consultationApi.listConsultations();
    expect(mockApiFetch).toHaveBeenLastCalledWith('/consultations', {
      query: { pageNumber: 1, pageSize: 20, status: undefined },
    });
  });

  it('listConsultations clamps pageSize to 50 before sending', async () => {
    mockApiFetch.mockResolvedValue({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await consultationApi.listConsultations({ pageSize: 999 });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations', {
      query: { pageNumber: 1, pageSize: 50, status: undefined },
    });
  });

  it('getConsultation calls GET /consultations/{id}', async () => {
    mockApiFetch.mockResolvedValue({ consultation: { id: 'c1' } });
    await consultationApi.getConsultation('c1');
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1');
  });

  it('acceptConsultation POSTs { fee } to /{id}/accept', async () => {
    mockApiFetch.mockResolvedValue({ id: 'c1', status: 'AcceptedAwaitingPayment' });
    await consultationApi.acceptConsultation('c1', 200);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/accept', {
      method: 'POST',
      body: { fee: 200 },
    });
  });

  it('rejectConsultation POSTs { rejectionReason } to /{id}/reject', async () => {
    mockApiFetch.mockResolvedValue({ id: 'c1', status: 'Rejected' });
    await consultationApi.rejectConsultation('c1', 'Outside my specialization.');
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/reject', {
      method: 'POST',
      body: { rejectionReason: 'Outside my specialization.' },
    });
  });

  it('cancelConsultation POSTs { cancellationReason } to /{id}/cancel', async () => {
    mockApiFetch.mockResolvedValue({ id: 'c1', status: 'Cancelled' });
    await consultationApi.cancelConsultation('c1', 'Patient asked to cancel.');
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/cancel', {
      method: 'POST',
      body: { cancellationReason: 'Patient asked to cancel.' },
    });
  });

  it('getClinicalSummary calls GET /core/patients/{patientId}/clinical-summary', async () => {
    mockApiFetch.mockResolvedValue({ patient: { id: 'p1' }, clinicalSummary: { id: 's1' } });
    await consultationApi.getClinicalSummary('p1');
    expect(mockApiFetch).toHaveBeenCalledWith('/core/patients/p1/clinical-summary');
  });

  it('has no red-flag review call — the backend has no POST /consultations/{id}/red-flag-review', () => {
    expect('reviewRedFlag' in consultationApi).toBe(false);
  });
});

describe('CreateConsultationRequest (new-backend create shape)', () => {
  it('uses consultantProfileId (not pharmacistProfileId) and keeps chiefComplaintAndSymptoms required', () => {
    // Compile-time: chiefComplaintAndSymptoms and consultantProfileId are
    // required, availabilitySlotId is optional — a request without a slot
    // is valid (the old no-slot flow).
    const withoutSlot: CreateConsultationRequest = {
      consultantProfileId: '55555555-5555-5555-5555-555555555555',
      chiefComplaintAndSymptoms: 'صداع مستمر من أسبوع',
      clinicalSummaryConsentGranted: true,
    };
    const withSlot: CreateConsultationRequest = {
      ...withoutSlot,
      availabilitySlotId: 'slot-1',
    };
    expect(withSlot.consultantProfileId).toBe('55555555-5555-5555-5555-555555555555');
    expect(withSlot.chiefComplaintAndSymptoms).toBe('صداع مستمر من أسبوع');
    expect(withSlot.availabilitySlotId).toBe('slot-1');
    expect(withoutSlot.availabilitySlotId).toBeUndefined();
  });
});
