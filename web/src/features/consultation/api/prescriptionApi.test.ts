import { describe, expect, it, vi, beforeEach } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { prescriptionApi, type IssueHerbalPrescriptionRequest } from './prescriptionApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => {
  vi.clearAllMocks();
});

describe('prescriptionApi.issueHerbalPrescription', () => {
  it('POSTs the herbs array (never the JSON string) with the duration', async () => {
    const request: IssueHerbalPrescriptionRequest = {
      herbs: [
        {
          herbId: 'h1',
          herbName: 'Ginger',
          dosage: '1 tsp',
          preparationInstructions: 'Boil in water',
          frequency: 'twice daily',
          durationDays: 7,
        },
      ],
      durationDays: 7,
      clinicalDiagnosisSummary: 'صداع مزمن',
      drugHerbInteractionWarnings: null,
      dietaryAndLifestyleInstructions: null,
    };
    const response = {
      prescriptionId: 'rx1',
      prescriptionNumber: 'RX-20261130-ABC',
      consultationStatus: 'Completed',
      chatRoomClosed: true,
    };
    mockApiFetch.mockResolvedValue(response);
    await expect(prescriptionApi.issueHerbalPrescription('c1', request)).resolves.toEqual(response);
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/consultations/c1/herbal-prescription', {
      method: 'POST',
      body: request,
    });
  });
});
