import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import { directoryApi, hospitalBookingsKeys } from './directoryApi';
import type { CreateHospitalRequest, CreateScheduleSlotRequest } from './types';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const hospital = {
  id: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
  tenantId: '11111111-1111-1111-1111-111111111111',
  name: 'GreenLife Specialist Hospital',
  centerType: 'Hospital',
  address: '15 El-Tahrir St, Cairo',
  phone: '+20225550100',
  allowReceptionRescheduleOrSwap: false,
  isActive: true,
  departments: [],
};

const slotRequest: CreateScheduleSlotRequest = {
  hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
  departmentId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
  doctorUserId: '88888888-8888-8888-8888-888888888888',
  doctorName: 'Dr. Tarek Mansour, MD',
  specialty: 'Cardiology',
  startAtUtc: '2026-12-10T09:00:00.000Z',
  endAtUtc: '2026-12-10T10:00:00.000Z',
  consultationFee: 150,
};

describe('directoryApi.listHospitals', () => {
  it('GETs /hospitals and returns the paged envelope', async () => {
    mockApiFetch.mockResolvedValueOnce({
      items: [hospital],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 10,
      totalPages: 1,
    });
    await expect(directoryApi.listHospitals()).resolves.toEqual({
      items: [hospital],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 10,
      totalPages: 1,
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/hospitals');
  });

  it('passes an explicit { pageNumber, pageSize } query (pickers fetch the whole directory)', async () => {
    mockApiFetch.mockResolvedValueOnce({
      items: [hospital],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 100,
      totalPages: 1,
    });
    await directoryApi.listHospitals({ pageNumber: 1, pageSize: 100 });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/hospitals', {
      query: { pageNumber: 1, pageSize: 100 },
    });
  });

  it('defaults an explicit query to page 1, size 100', async () => {
    mockApiFetch.mockResolvedValueOnce({
      items: [hospital],
      totalCount: 1,
      pageNumber: 1,
      pageSize: 100,
      totalPages: 1,
    });
    await directoryApi.listHospitals({});
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/hospitals', {
      query: { pageNumber: 1, pageSize: 100 },
    });
  });
});

describe('directoryApi.createHospital', () => {
  it('POSTs the request and returns the created hospital', async () => {
    const request: CreateHospitalRequest = { name: 'New Clinic', centerType: 'Clinic' };
    mockApiFetch.mockResolvedValueOnce({ ...hospital, id: 'h2', name: 'New Clinic', centerType: 'Clinic' });
    await expect(directoryApi.createHospital(request)).resolves.toMatchObject({ name: 'New Clinic' });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/hospitals', {
      method: 'POST',
      body: request,
    });
  });

  it('a 400 VALIDATION_ERROR propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(400, 'Hospital or center name is required.', {
        code: 'VALIDATION_ERROR',
        message: 'Hospital or center name is required.',
      }),
    );
    await expect(directoryApi.createHospital({ name: '   ' })).rejects.toMatchObject({
      status: 400,
      code: 'VALIDATION_ERROR',
    });
  });
});

describe('directoryApi.updateHospitalSettings', () => {
  it('PUTs the flag + reason to /hospitals/{id}/settings', async () => {
    const request = { allowReceptionRescheduleOrSwap: true, reason: 'Allow front desk swaps' };
    mockApiFetch.mockResolvedValueOnce({ ...hospital, allowReceptionRescheduleOrSwap: true });
    await expect(
      directoryApi.updateHospitalSettings('aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', request),
    ).resolves.toMatchObject({ allowReceptionRescheduleOrSwap: true });
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/hospitals/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/settings',
      { method: 'PUT', body: request },
    );
  });

  it('a 404 HOSPITAL_NOT_FOUND propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(404, 'Hospital not found.', {
        code: 'HOSPITAL_NOT_FOUND',
        message: 'Hospital not found.',
      }),
    );
    await expect(
      directoryApi.updateHospitalSettings('00000000-0000-0000-0000-000000000000', {
        allowReceptionRescheduleOrSwap: true,
      }),
    ).rejects.toMatchObject({ status: 404, code: 'HOSPITAL_NOT_FOUND' });
  });
});

describe('directoryApi.createDepartment', () => {
  it('POSTs to /hospitals/{id}/departments and returns the department', async () => {
    const request = { name: 'Cardiology Clinic', specialty: 'Cardiology', roomNumber: 'C-101' };
    mockApiFetch.mockResolvedValueOnce({
      id: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
      hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
      name: 'Cardiology Clinic',
      specialty: 'Cardiology',
      roomNumber: 'C-101',
      isActive: true,
    });
    await expect(
      directoryApi.createDepartment('aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa', request),
    ).resolves.toMatchObject({ name: 'Cardiology Clinic', specialty: 'Cardiology' });
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/hospitals/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/departments',
      { method: 'POST', body: request },
    );
  });
});

describe('directoryApi.listSlots', () => {
  it('passes filters + paging (pageSize defaults to 50) as query params', async () => {
    mockApiFetch.mockResolvedValueOnce({ items: [], totalCount: 0, pageNumber: 1, pageSize: 50, totalPages: 0 });
    await directoryApi.listSlots({
      hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
      specialty: 'Cardiology',
      from: '2026-12-10T00:00:00.000Z',
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/schedules/slots', {
      query: {
        hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
        specialty: 'Cardiology',
        from: '2026-12-10T00:00:00.000Z',
        pageNumber: 1,
        pageSize: 50,
      },
    });
  });
});

describe('directoryApi.createSlot', () => {
  it('POSTs one range with no slotDurationMinutes and returns the created slots', async () => {
    mockApiFetch.mockResolvedValueOnce([{ ...slotRequest, id: 's1', status: 'Available', heldUntilUtc: null }]);
    await expect(directoryApi.createSlot(slotRequest)).resolves.toHaveLength(1);
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/schedules/slots', {
      method: 'POST',
      body: slotRequest,
    });
  });

  it('a 409 SLOT_OVERLAP propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(409, 'The requested time overlaps an existing slot.', {
        code: 'SLOT_OVERLAP',
        message: 'The requested time overlaps an existing slot.',
      }),
    );
    await expect(directoryApi.createSlot(slotRequest)).rejects.toMatchObject({
      status: 409,
      code: 'SLOT_OVERLAP',
    });
  });

  it('a 403 SUBSCRIPTION_INACTIVE propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(403, 'Hospital subscription is inactive or expired.', {
        code: 'SUBSCRIPTION_INACTIVE',
        message: 'Hospital subscription is inactive or expired.',
      }),
    );
    await expect(directoryApi.createSlot(slotRequest)).rejects.toMatchObject({
      status: 403,
      code: 'SUBSCRIPTION_INACTIVE',
    });
  });
});

describe('directoryApi.deleteSlot', () => {
  it('DELETEs the slot and returns { id, deleted: true }', async () => {
    mockApiFetch.mockResolvedValueOnce({ id: 's1', deleted: true });
    await expect(directoryApi.deleteSlot('s1')).resolves.toEqual({ id: 's1', deleted: true });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/schedules/slots/s1', {
      method: 'DELETE',
    });
  });

  it('a 409 INVALID_STATUS_TRANSITION propagates when the slot is Booked', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(409, 'Cannot delete a slot that is currently booked.', {
        code: 'INVALID_STATUS_TRANSITION',
        message: 'Cannot delete a slot that is currently booked.',
      }),
    );
    await expect(directoryApi.deleteSlot('s1')).rejects.toMatchObject({
      status: 409,
      code: 'INVALID_STATUS_TRANSITION',
    });
  });
});

describe('hospitalBookingsKeys', () => {
  it('builds stable, namespaced keys', () => {
    expect(hospitalBookingsKeys.all).toEqual(['hospital-bookings']);
    expect(hospitalBookingsKeys.hospitals()).toEqual(['hospital-bookings', 'hospitals']);
    expect(hospitalBookingsKeys.slots({ hospitalCenterId: 'h1' })).toEqual([
      'hospital-bookings',
      'slots',
      { hospitalCenterId: 'h1' },
    ]);
  });
});
