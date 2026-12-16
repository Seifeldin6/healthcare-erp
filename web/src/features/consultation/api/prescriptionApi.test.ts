import { describe, expect, it, vi, beforeEach } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { prescriptionApi, type IssuePrescriptionRequest } from './prescriptionApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

beforeEach(() => {
  vi.clearAllMocks();
});

describe('prescriptionApi.issuePrescription', () => {
  it('POSTs the unified items[] payload to /prescriptions (never the old herbal-prescription route)', async () => {
    const request: IssuePrescriptionRequest = {
      items: [
        {
          itemType: 'Herb',
          herbId: 'h1',
          name: 'Ginger',
          dosage: '1 tsp',
          frequency: 'twice daily',
          duration: '7 days',
          instructions: 'Boil in water',
        },
        {
          itemType: 'Medication',
          herbId: null,
          name: 'Paracetamol 500mg',
          dosage: '1 tablet',
          frequency: 'three times daily',
          duration: '5 days',
          instructions: 'After meals',
        },
      ],
      durationDays: 7,
      clinicalDiagnosisSummary: 'صداع مزمن',
      interactionWarnings: null,
      dietaryAndLifestyleInstructions: null,
    };
    const response = {
      prescriptionId: 'rx1',
      prescriptionNumber: 'RX-20261130-ABC',
      consultationId: 'c1',
      patientId: '44444444-4444-4444-4444-444444444444',
      consultantProfileId: '55555555-5555-5555-5555-555555555555',
      consultationStatus: 'Completed',
      chatRoomClosed: true,
      durationDays: 7,
      issuedAtUtc: '2026-11-30T12:00:00Z',
      items: [
        {
          id: 'i1',
          itemType: 'Herb',
          herbId: 'h1',
          name: 'Ginger',
          dosage: '1 tsp',
          frequency: 'twice daily',
          duration: '7 days',
          instructions: 'Boil in water',
        },
      ],
    };
    mockApiFetch.mockResolvedValue(response);
    await expect(prescriptionApi.issuePrescription('c1', request)).resolves.toEqual(response);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/c1/prescriptions', {
      method: 'POST',
      body: request,
    });
    // The old shape is gone: no herbs[] array, no prescribedHerbsJson,
    // no preparationInstructions, no drugHerbInteractionWarnings.
    const sentBody = mockApiFetch.mock.calls[0]?.[1] as { body?: Record<string, unknown> };
    expect(sentBody.body).not.toHaveProperty('herbs');
    expect(sentBody.body).not.toHaveProperty('prescribedHerbsJson');
    expect(sentBody.body).not.toHaveProperty('drugHerbInteractionWarnings');
    expect(sentBody.body).toHaveProperty('items');
  });
});
