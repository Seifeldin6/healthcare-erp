import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import {
  CONSULTANT_SPECIALIZATIONS,
  DEFAULT_CONSULTANT_SPECIALIZATION,
  consultantApi,
  type ConsultantResponse,
} from './consultantApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const profile: ConsultantResponse = {
  id: '55555555-5555-5555-5555-555555555555',
  userId: '22222222-2222-2222-2222-222222222222',
  tenantId: '11111111-1111-1111-1111-111111111111',
  syndicateLicenseNumber: 'PHARM-EG-2026-9876',
  issuingAuthority: 'Egyptian Pharmacists Syndicate',
  licenseDocumentUrl: 'https://example.com/license.pdf',
  verificationStatus: 'Approved',
  specialization: 'HerbalAndComplementaryMedicine',
  subscriptionStatus: 'Active',
  subscriptionExpiresAtUtc: '2027-10-17T09:00:00Z',
  bio: 'Herbal pharmacist.',
  consultationFee: 150,
  isAvailableForRequests: true,
  verifiedAtUtc: '2026-10-17T09:00:00Z',
  fullName: 'Dr. Example',
};

beforeEach(() => {
  vi.clearAllMocks();
});

describe('consultant specializations (repo backend 679a664)', () => {
  it('lists all 18 specializations, default GeneralMedicine', () => {
    expect(CONSULTANT_SPECIALIZATIONS).toHaveLength(18);
    expect(CONSULTANT_SPECIALIZATIONS).toEqual([
      'GeneralMedicine',
      'Nutrition',
      'Orthopedics',
      'Cardiology',
      'Pulmonology',
      'Dermatology',
      'Pediatrics',
      'InternalMedicine',
      'Neurology',
      'Psychiatry',
      'Gynecology',
      'Ophthalmology',
      'ENT',
      'Urology',
      'ClinicalPharmacy',
      'HerbalAndComplementaryMedicine',
      'HerbalMedicine',
      'GeneralPractice',
    ]);
    expect(DEFAULT_CONSULTANT_SPECIALIZATION).toBe('GeneralMedicine');
  });
});

describe('consultantApi', () => {
  it('getMyProfile calls GET /consultations/consultants/me', async () => {
    mockApiFetch.mockResolvedValue(profile);
    const result = await consultantApi.getMyProfile();
    expect(result).toBe(profile);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me');
  });

  it('getMyProfile returns the new shape (subscriptionStatus / subscriptionExpiresAtUtc)', async () => {
    mockApiFetch.mockResolvedValue(profile);
    const result = await consultantApi.getMyProfile();
    expect(result.subscriptionStatus).toBe('Active');
    expect(result.subscriptionExpiresAtUtc).toBe('2027-10-17T09:00:00Z');
    expect(result.fullName).toBe('Dr. Example');
  });

  it('createProfile POSTs to /me/profile (200 even on create, contract §3.6)', async () => {
    mockApiFetch.mockResolvedValue(profile);
    await consultantApi.createProfile({
      syndicateLicenseNumber: 'PHARM-EG-2026-9876',
      specialization: 'HerbalAndComplementaryMedicine',
      consultationFee: 150,
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me/profile', {
      method: 'POST',
      body: {
        syndicateLicenseNumber: 'PHARM-EG-2026-9876',
        specialization: 'HerbalAndComplementaryMedicine',
        consultationFee: 150,
      },
    });
  });

  it('updateProfile PUTs to the same path', async () => {
    mockApiFetch.mockResolvedValue(profile);
    await consultantApi.updateProfile({ bio: 'Updated bio.', consultationFee: 200 });
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me/profile', {
      method: 'PUT',
      body: { bio: 'Updated bio.', consultationFee: 200 },
    });
  });

  it('updateMyAvailability sends the EXPLICIT value true', async () => {
    mockApiFetch.mockResolvedValue({
      consultantProfileId: profile.id,
      isAvailableForRequests: true,
      verificationStatus: 'Approved',
    });
    await consultantApi.updateMyAvailability(true);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me/availability', {
      method: 'PUT',
      body: { isAvailable: true },
    });
  });

  it('updateMyAvailability sends the EXPLICIT value false — never an empty body (BACKEND_FIXES.md #9)', async () => {
    mockApiFetch.mockResolvedValue({
      consultantProfileId: profile.id,
      isAvailableForRequests: false,
      verificationStatus: 'Approved',
    });
    await consultantApi.updateMyAvailability(false);
    expect(mockApiFetch).toHaveBeenCalledWith('/consultations/consultants/me/availability', {
      method: 'PUT',
      body: { isAvailable: false },
    });
    // And never with an undefined/absent body (which the backend reads as a toggle).
    const calls = mockApiFetch.mock.calls;
    expect(calls).toHaveLength(1);
    const options = calls[0]?.[1] as { body?: unknown } | undefined;
    expect(options?.body).toEqual({ isAvailable: false });
  });
});
