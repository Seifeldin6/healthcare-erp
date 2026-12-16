import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '@/shared/api/errors';
import { apiFetch } from '@/shared/api/client';
import { bookingsApi } from './bookingsApi';
import type { WalkInBookingRequest } from './types';

vi.mock('@/shared/api/client', () => ({ apiFetch: vi.fn() }));

const mockApiFetch = vi.mocked(apiFetch);

const booking = {
  id: 'b1',
  bookingNumber: 'HB-20261209-A1B2C3D4',
  hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
  hospitalName: 'GreenLife Specialist Hospital',
  departmentId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
  departmentName: 'Cardiology Clinic',
  scheduleSlotId: 's1',
  patientId: '44444444-4444-4444-4444-444444444444',
  patientName: 'Test Patient',
  doctorUserId: '88888888-8888-8888-8888-888888888888',
  doctorName: 'Dr. Tarek Mansour, MD',
  specialty: 'Cardiology',
  bookingType: 'WalkIn',
  priority: 'Normal',
  status: 'Confirmed',
  paymentMethod: 'Cash',
  paymentStatus: 'Paid',
  paidAmount: 150,
  currency: 'EGP',
  paidAtUtc: '2026-12-09T08:00:00.000Z',
  scheduledStartUtc: '2026-12-10T09:00:00.000Z',
  scheduledEndUtc: '2026-12-10T09:30:00.000Z',
  bookedAtUtc: '2026-12-09T08:00:00.000Z',
  arrivedAtUtc: '2026-12-09T08:00:00.000Z',
  queueNumber: 1,
  referralSourceType: null,
  referralReferenceId: null,
  referralNotes: null,
  cancellationReason: null,
  cancelledAtUtc: null,
};

const slotWalkIn: WalkInBookingRequest = {
  patientId: '44444444-4444-4444-4444-444444444444',
  paymentMethod: 'Cash',
  scheduleSlotId: 's1',
};

const adHocWalkIn: WalkInBookingRequest = {
  patientId: '44444444-4444-4444-4444-444444444444',
  paymentMethod: 'Card',
  hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
  departmentId: 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb',
  doctorUserId: '88888888-8888-8888-8888-888888888888',
  scheduledStartUtc: '2026-12-10T09:00:00.000Z',
  scheduledEndUtc: '2026-12-10T09:30:00.000Z',
  fee: 150,
};

describe('bookingsApi.createWalkIn', () => {
  it('POSTs the slot-path request and returns the Confirmed booking', async () => {
    mockApiFetch.mockResolvedValueOnce(booking);
    await expect(bookingsApi.createWalkIn(slotWalkIn)).resolves.toMatchObject({
      status: 'Confirmed',
      paymentStatus: 'Paid',
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/walk-in', {
      method: 'POST',
      body: slotWalkIn,
    });
  });

  it('POSTs the ad-hoc request (no slot) as-is', async () => {
    mockApiFetch.mockResolvedValueOnce({ ...booking, scheduleSlotId: null });
    await expect(bookingsApi.createWalkIn(adHocWalkIn)).resolves.toMatchObject({
      scheduleSlotId: null,
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/walk-in', {
      method: 'POST',
      body: adHocWalkIn,
    });
  });

  it('a 409 ONLINE_PAID_SLOT_PROTECTED propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(
        409,
        'This slot is reserved by a confirmed and paid online booking and cannot be displaced.',
        {
          code: 'ONLINE_PAID_SLOT_PROTECTED',
          message: 'This slot is reserved by a confirmed and paid online booking and cannot be displaced.',
        },
      ),
    );
    await expect(bookingsApi.createWalkIn(slotWalkIn)).rejects.toMatchObject({
      status: 409,
      code: 'ONLINE_PAID_SLOT_PROTECTED',
    });
  });

  it('a 409 SLOT_UNAVAILABLE propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(409, 'The selected slot is no longer available.', {
        code: 'SLOT_UNAVAILABLE',
        message: 'The selected slot is no longer available.',
      }),
    );
    await expect(bookingsApi.createWalkIn(slotWalkIn)).rejects.toMatchObject({
      status: 409,
      code: 'SLOT_UNAVAILABLE',
    });
  });

  it('a 403 SUBSCRIPTION_INACTIVE propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(403, 'Hospital subscription is inactive or expired.', {
        code: 'SUBSCRIPTION_INACTIVE',
        message: 'Hospital subscription is inactive or expired.',
      }),
    );
    await expect(bookingsApi.createWalkIn(adHocWalkIn)).rejects.toMatchObject({
      status: 403,
      code: 'SUBSCRIPTION_INACTIVE',
    });
  });
});

describe('bookingsApi.listBookings', () => {
  it('passes filters + paging as query params', async () => {
    mockApiFetch.mockResolvedValueOnce({ items: [booking], totalCount: 1, pageNumber: 1, pageSize: 50, totalPages: 1 });
    await bookingsApi.listBookings({
      hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
      status: 'Confirmed',
      from: '2026-12-10T00:00:00.000Z',
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings', {
      query: {
        hospitalCenterId: 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa',
        status: 'Confirmed',
        from: '2026-12-10T00:00:00.000Z',
        pageNumber: 1,
        pageSize: 50,
      },
    });
  });
});

describe('bookingsApi.getBooking', () => {
  it('GETs the booking detail with history', async () => {
    const detail = { booking, history: [] };
    mockApiFetch.mockResolvedValueOnce(detail);
    await expect(bookingsApi.getBooking('b1')).resolves.toEqual(detail);
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/b1');
  });

  it('a 404 BOOKING_NOT_FOUND propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(404, 'Booking not found.', {
        code: 'BOOKING_NOT_FOUND',
        message: 'Booking not found.',
      }),
    );
    await expect(bookingsApi.getBooking('missing')).rejects.toMatchObject({
      status: 404,
      code: 'BOOKING_NOT_FOUND',
    });
  });
});

describe('bookingsApi.checkIn / noShow', () => {
  it('POSTs check-in with no body and returns the CheckedIn booking', async () => {
    mockApiFetch.mockResolvedValueOnce({ ...booking, status: 'CheckedIn' });
    await expect(bookingsApi.checkIn('b1')).resolves.toMatchObject({ status: 'CheckedIn' });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/b1/check-in', {
      method: 'POST',
    });
  });

  it('POSTs no-show with no body and returns the NoShow booking', async () => {
    mockApiFetch.mockResolvedValueOnce({ ...booking, status: 'NoShow' });
    await expect(bookingsApi.noShow('b1')).resolves.toMatchObject({ status: 'NoShow' });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/b1/no-show', {
      method: 'POST',
    });
  });

  it('a 409 INVALID_STATUS_TRANSITION propagates from a terminal status', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(409, "Cannot transition booking in status 'Completed'.", {
        code: 'INVALID_STATUS_TRANSITION',
        message: "Cannot transition booking in status 'Completed'.",
      }),
    );
    await expect(bookingsApi.checkIn('b1')).rejects.toMatchObject({
      status: 409,
      code: 'INVALID_STATUS_TRANSITION',
    });
  });
});

describe('bookingsApi.cancelBooking', () => {
  it('POSTs the reason and returns the Cancelled booking', async () => {
    const request = { cancellationReason: 'Patient requested' };
    mockApiFetch.mockResolvedValueOnce({
      ...booking,
      status: 'Cancelled',
      cancellationReason: 'Patient requested',
      cancelledAtUtc: '2026-12-09T09:00:00.000Z',
    });
    await expect(bookingsApi.cancelBooking('b1', request)).resolves.toMatchObject({
      status: 'Cancelled',
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/b1/cancel', {
      method: 'POST',
      body: request,
    });
  });

  it('a 409 ALREADY_CANCELLED propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(409, 'Booking is already cancelled.', {
        code: 'ALREADY_CANCELLED',
        message: 'Booking is already cancelled.',
      }),
    );
    await expect(
      bookingsApi.cancelBooking('b1', { cancellationReason: 'Again' }),
    ).rejects.toMatchObject({ status: 409, code: 'ALREADY_CANCELLED' });
  });

  it('a 409 CANNOT_CANCEL_COMPLETED propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(409, 'Cannot cancel a completed booking.', {
        code: 'CANNOT_CANCEL_COMPLETED',
        message: 'Cannot cancel a completed booking.',
      }),
    );
    await expect(
      bookingsApi.cancelBooking('b1', { cancellationReason: 'Too late' }),
    ).rejects.toMatchObject({ status: 409, code: 'CANNOT_CANCEL_COMPLETED' });
  });
});

describe('bookingsApi.rescheduleBooking', () => {
  it('POSTs the new slot + reason and returns the booking', async () => {
    const request = { newScheduleSlotId: 's2', reason: 'Doctor running late' };
    mockApiFetch.mockResolvedValueOnce({ ...booking, scheduleSlotId: 's2' });
    await expect(bookingsApi.rescheduleBooking('b1', request)).resolves.toMatchObject({
      scheduleSlotId: 's2',
    });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/b1/reschedule', {
      method: 'POST',
      body: request,
    });
  });

  it('a 403 RECEPTION_PERMISSION_DENIED propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(403, 'Reception staff are not permitted to reschedule or swap bookings for this hospital.', {
        code: 'RECEPTION_PERMISSION_DENIED',
        message: 'Reception staff are not permitted to reschedule or swap bookings for this hospital.',
      }),
    );
    await expect(
      bookingsApi.rescheduleBooking('b1', { newScheduleSlotId: 's2', reason: 'Swap time' }),
    ).rejects.toMatchObject({ status: 403, code: 'RECEPTION_PERMISSION_DENIED' });
  });
});

describe('bookingsApi.swapBookings', () => {
  it('POSTs both ids + reason and returns [first, second] in request order', async () => {
    const request = { firstBookingId: 'b1', secondBookingId: 'b2', reason: 'Patient request' };
    const swapped = [
      { ...booking, id: 'b1', scheduleSlotId: 's2' },
      { ...booking, id: 'b2', scheduleSlotId: 's1' },
    ];
    mockApiFetch.mockResolvedValueOnce(swapped);
    await expect(bookingsApi.swapBookings(request)).resolves.toEqual(swapped);
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/swap', {
      method: 'POST',
      body: request,
    });
  });

  it('a 403 RECEPTION_PERMISSION_DENIED propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(403, 'Reception staff are not permitted to reschedule or swap bookings for this hospital.', {
        code: 'RECEPTION_PERMISSION_DENIED',
        message: 'Reception staff are not permitted to reschedule or swap bookings for this hospital.',
      }),
    );
    await expect(
      bookingsApi.swapBookings({ firstBookingId: 'b1', secondBookingId: 'b2', reason: 'Swap' }),
    ).rejects.toMatchObject({ status: 403, code: 'RECEPTION_PERMISSION_DENIED' });
  });
});

describe('bookingsApi.createWalkIn — free follow-up', () => {
  it('POSTs useFreeFollowUp with the Cash/Card/POS method the validator requires', async () => {
    mockApiFetch.mockResolvedValueOnce({ ...booking, paymentMethod: 'FreeFollowUp', paidAmount: 0 });
    await bookingsApi.createWalkIn({ ...slotWalkIn, useFreeFollowUp: true });
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/walk-in', {
      method: 'POST',
      body: { ...slotWalkIn, useFreeFollowUp: true },
    });
  });

  it('a 409 FOLLOW_UP_NOT_ELIGIBLE propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(new ApiError(409, 'Not eligible.', { code: 'FOLLOW_UP_NOT_ELIGIBLE' }));
    await expect(bookingsApi.createWalkIn({ ...slotWalkIn, useFreeFollowUp: true })).rejects.toMatchObject({
      status: 409,
      code: 'FOLLOW_UP_NOT_ELIGIBLE',
    });
  });
});

describe('bookingsApi.approveDeskRefund', () => {
  it('POSTs desk-refund with no body and returns the RefundedAtDesk booking', async () => {
    const refunded = { ...booking, status: 'Cancelled', paymentStatus: 'RefundedAtDesk' };
    mockApiFetch.mockResolvedValueOnce(refunded);
    await expect(bookingsApi.approveDeskRefund('b1')).resolves.toEqual(refunded);
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/b1/desk-refund', { method: 'POST' });
  });

  it('sends the typed approval code as { approvalCode } (trimmed)', async () => {
    mockApiFetch.mockResolvedValueOnce(booking);
    await bookingsApi.approveDeskRefund('b1', ' 123456 ');
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/b1/desk-refund', {
      method: 'POST',
      body: { approvalCode: '123456' },
    });
  });

  it('a blank code sends no body', async () => {
    mockApiFetch.mockResolvedValueOnce(booking);
    await bookingsApi.approveDeskRefund('b1', '  ');
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/b1/desk-refund', { method: 'POST' });
  });

  it('a 403 INVALID_APPROVAL_CODE propagates with its code', async () => {
    mockApiFetch.mockRejectedValueOnce(new ApiError(403, 'bad', { code: 'INVALID_APPROVAL_CODE' }));
    await expect(bookingsApi.approveDeskRefund('b1', '000000')).rejects.toMatchObject({ status: 403, code: 'INVALID_APPROVAL_CODE' });
  });

  it('a 403 REFUND_APPROVAL_NOT_PERMITTED propagates as an ApiError with the code', async () => {
    mockApiFetch.mockRejectedValueOnce(
      new ApiError(403, 'Refunds for this tenant can only be approved by the tenant admin.', { code: 'REFUND_APPROVAL_NOT_PERMITTED' }),
    );
    await expect(bookingsApi.approveDeskRefund('b1')).rejects.toMatchObject({ status: 403, code: 'REFUND_APPROVAL_NOT_PERMITTED' });
  });
});

describe('bookingsApi.issueDeskRefundApprovalCode', () => {
  it('POSTs the approval-codes route without an idempotency key and returns the code', async () => {
    const issued = { codeId: 'c1', bookingId: 'b1', code: '482913', expiresAtUtc: '2026-12-10T09:05:00Z' };
    mockApiFetch.mockResolvedValueOnce(issued);
    await expect(bookingsApi.issueDeskRefundApprovalCode('b1')).resolves.toEqual(issued);
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/bookings/b1/desk-refund/approval-codes', {
      method: 'POST',
      idempotencyKey: false,
    });
  });
});

describe('bookingsApi.followUpEligibility', () => {
  it('GETs the eligibility for the doctor at the given time', async () => {
    const eligibility = { eligible: true, windowDays: 14, originalBookingId: 'b0', windowEndsAtUtc: '2026-12-20T09:00:00Z' };
    mockApiFetch.mockResolvedValueOnce(eligibility);
    await expect(
      bookingsApi.followUpEligibility('44444444-4444-4444-4444-444444444444', '88888888-8888-8888-8888-888888888888', '2026-12-10T09:00:00Z'),
    ).resolves.toEqual(eligibility);
    expect(mockApiFetch).toHaveBeenCalledWith(
      '/hospital-bookings/patients/44444444-4444-4444-4444-444444444444/follow-up-eligibility',
      { query: { doctorUserId: '88888888-8888-8888-8888-888888888888', at: '2026-12-10T09:00:00Z' } },
    );
  });

  it('omits `at` when none is given (the backend then uses now)', async () => {
    mockApiFetch.mockResolvedValueOnce({ eligible: false, windowDays: 0, originalBookingId: null, windowEndsAtUtc: null });
    await bookingsApi.followUpEligibility('p1', 'd1');
    expect(mockApiFetch).toHaveBeenCalledWith('/hospital-bookings/patients/p1/follow-up-eligibility', {
      query: { doctorUserId: 'd1', at: undefined },
    });
  });
});
