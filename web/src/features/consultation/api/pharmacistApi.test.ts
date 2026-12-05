import { beforeEach, describe, expect, it, vi } from 'vitest';
import { apiFetch } from '@/shared/api/client';
import { pharmacistApi, type PharmacistResponse } from './pharmacistApi';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const profile: PharmacistResponse = {
  id: '55555555-5555-5555-5555-555555555555',
  userId: '22222222-2222-2222-2222-222222222222',
  tenantId: '11111111-1111-1111-1111-111111111111',
  syndicateLicenseNumber: 'PHARM-EG-2026-9876',
  issuingAuthority: 'Egyptian Pharmacists Syndicate',
  licenseDocumentUrl: 'https://example.com/license.pdf',
  verificationStatus: 'Approved',
  specialization: 'HerbalAndComplementaryMedicine',
  bio: 'Herbal pharmacist.',
  consultationFee: 150,
  isAvailableForRequests: true,
  verifiedAtUtc: '2026-10-17T09:00:00Z',
};

beforeEach(() => {
  vi.clearAllMocks();
});

describe('pharmacistApi', () => {
  it('getMyProfile calls GET /telepharmacy/pharmacists/me', async () => {
    mockApiFetch.mockResolvedValue(profile);
    const result = await pharmacistApi.getMyProfile();
    expect(result).toBe(profile);
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me');
  });

  it('createProfile POSTs to /me/profile (200 even on create, contract §3.6)', async () => {
    mockApiFetch.mockResolvedValue(profile);
    await pharmacistApi.createProfile({
      licenseNumber: 'PHARM-EG-2026-9876',
      specialization: 'HerbalAndComplementaryMedicine',
      consultationFee: 150,
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me/profile', {
      method: 'POST',
      body: {
        licenseNumber: 'PHARM-EG-2026-9876',
        specialization: 'HerbalAndComplementaryMedicine',
        consultationFee: 150,
      },
    });
  });

  it('updateProfile PUTs to the same path', async () => {
    mockApiFetch.mockResolvedValue(profile);
    await pharmacistApi.updateProfile({ bio: 'Updated bio.', consultationFee: 200 });
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me/profile', {
      method: 'PUT',
      body: { bio: 'Updated bio.', consultationFee: 200 },
    });
  });

  it('updateMyAvailability sends the EXPLICIT value true', async () => {
    mockApiFetch.mockResolvedValue({
      pharmacistProfileId: profile.id,
      isAvailableForRequests: true,
      verificationStatus: 'Approved',
    });
    await pharmacistApi.updateMyAvailability(true);
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me/availability', {
      method: 'PUT',
      body: { isAvailable: true },
    });
  });

  it('updateMyAvailability sends the EXPLICIT value false — never an empty body (BACKEND_FIXES.md #9)', async () => {
    mockApiFetch.mockResolvedValue({
      pharmacistProfileId: profile.id,
      isAvailableForRequests: false,
      verificationStatus: 'Approved',
    });
    await pharmacistApi.updateMyAvailability(false);
    expect(mockApiFetch).toHaveBeenCalledWith('/telepharmacy/pharmacists/me/availability', {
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
