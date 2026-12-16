import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { BookingResponse } from '@/features/hospital-bookings/api/types';

/*
 * Front-desk operations of the HospitalBookings module (backend
 * CashDrawerEndpoints, DocumentEndpoints, QueueEndpoints,
 * PatientExperienceEndpoints, ScheduleRulesEndpoints, CareTeamEndpoints).
 * Branch = hospitalCenterId, always passed explicitly.
 */

export type CashDrawerShiftStatus = 'Open' | 'Closed';
export interface CashDrawerShiftResponse {
  id: string; tenantId: string; hospitalCenterId: string; cashierUserId: string; status: CashDrawerShiftStatus;
  openingBalance: number; currency: string; openedAtUtc: string; openedOnDeviceAtUtc: string | null;
  closedAtUtc: string | null; closedByUserId: string | null;
  cashCollected: number | null; cashRefunded: number | null; nonCashCollected: number | null;
  expectedCash: number | null; countedCash: number | null; variance: number | null; closingNotes: string | null;
}
export interface CashDrawerMethodLine { paymentMethod: string; count: number; amount: number }
export interface CashDrawerShiftReport {
  shift: CashDrawerShiftResponse; cashCollected: number; cashRefunded: number; nonCashCollected: number; expectedCash: number;
  collections: CashDrawerMethodLine[]; refunds: CashDrawerMethodLine[];
  deposits: CashDrawerMethodLine[] | null; depositRefunds: CashDrawerMethodLine[] | null;
}

export interface QueueDisplayNumber { queueNumber: number; doctorName: string; calledAtUtc: string | null }
export interface QueueDisplayDepartment {
  departmentId: string; departmentName: string; roomNumber: string | null;
  nowServing: QueueDisplayNumber[]; waiting: QueueDisplayNumber[]; waitingCount: number;
}
export interface QueueDisplayResponse { hospitalCenterId: string; hospitalName: string; generatedAtUtc: string; departments: QueueDisplayDepartment[] }

export type WaitlistStatus = 'Waiting' | 'Offered' | 'Booked' | 'Expired' | 'Cancelled';
export const WAITLIST_STATUSES: readonly WaitlistStatus[] = ['Waiting', 'Offered', 'Booked', 'Expired', 'Cancelled'];
export interface WaitlistEntryResponse {
  id: string; hospitalCenterId: string; doctorUserId: string; patientId: string; patientName: string | null;
  preferredDate: string; status: WaitlistStatus; offeredSlotId: string | null; offeredBookingId: string | null;
  offerExpiresAtUtc: string | null; createdAtUtc: string;
}

export interface VisitFeedbackResponse {
  id: string; hospitalCenterId: string; departmentId: string; departmentName: string | null;
  doctorUserId: string; doctorName: string; rating: number; comment: string | null; submittedAtUtc: string;
}

export type DayOfWeek = 'Sunday' | 'Monday' | 'Tuesday' | 'Wednesday' | 'Thursday' | 'Friday' | 'Saturday';
export const DAYS_OF_WEEK: readonly DayOfWeek[] = ['Saturday', 'Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday'];
export interface WorkingHoursDay { dayOfWeek: DayOfWeek; start: string; end: string }
export interface DoctorWorkingHoursResponse { doctorUserId: string; hospitalCenterId: string; timeZone: string; days: WorkingHoursDay[] }
export interface FollowUpPolicyResponse { doctorUserId: string; freeFollowUpDays: number }

export type ScheduleBlockKind = 'Vacation' | 'Holiday';
export interface ScheduleBlockResponse {
  id: string; kind: ScheduleBlockKind; hospitalCenterId: string | null; doctorUserId: string | null;
  startUtc: string; endUtc: string; reason: string; createdByUserId: string; createdAtUtc: string;
}
export interface ScheduleBlockCreatedResponse { block: ScheduleBlockResponse; withdrawnSlotIds: string[]; affectedBookingIds: string[] }

export const frontDeskKeys = {
  all: ['front-desk'] as const,
  currentShift: (branchId: string | null) => ['front-desk', 'shift', 'current', branchId] as const,
  shifts: (q: object) => ['front-desk', 'shifts', q] as const,
  shift: (id: string) => ['front-desk', 'shift', id] as const,
  queue: (branchId: string | null, departmentId: string) => ['front-desk', 'queue', branchId, departmentId] as const,
  arrived: (branchId: string | null) => ['front-desk', 'arrived', branchId] as const,
  waitlist: (q: object) => ['front-desk', 'waitlist', q] as const,
  feedback: (q: object) => ['front-desk', 'feedback', q] as const,
  workingHours: (doctorId: string, branchId: string) => ['front-desk', 'working-hours', doctorId, branchId] as const,
  followUp: (doctorId: string) => ['front-desk', 'follow-up', doctorId] as const,
  blocks: (q: object) => ['front-desk', 'blocks', q] as const,
};

const HB = '/hospital-bookings';

export const frontDeskApi = {
  // cash drawer
  currentShift: (hospitalCenterId: string) =>
    apiFetch<CashDrawerShiftReport>(`${HB}/cash-drawer/shifts/current`, { query: { hospitalCenterId } }),
  openShift: (hospitalCenterId: string, openingBalance: number) =>
    apiFetch<CashDrawerShiftReport>(`${HB}/cash-drawer/shifts`, {
      method: 'POST', body: { hospitalCenterId, openingBalance, id: crypto.randomUUID(), openedOnDeviceAtUtc: new Date().toISOString() },
    }),
  closeShift: (shiftId: string, countedCash: number, notes: string | null) =>
    apiFetch<CashDrawerShiftReport>(`${HB}/cash-drawer/shifts/${shiftId}/close`, { method: 'POST', body: { countedCash, notes } }),
  /** from/to bound OpenedAtUtc (inclusive); cashierUserId is ignored for Reception (the backend pins it to the caller). */
  listShifts: (q: {
    pageNumber?: number; pageSize?: number; hospitalCenterId?: string; status?: CashDrawerShiftStatus;
    cashierUserId?: string; from?: string; to?: string;
  }) =>
    apiFetch<PagedResult<CashDrawerShiftResponse>>(`${HB}/cash-drawer/shifts`, { query: { ...q } }),
  getShift: (shiftId: string) => apiFetch<CashDrawerShiftReport>(`${HB}/cash-drawer/shifts/${shiftId}`),
  shiftPdf: (shiftId: string) => apiFetch<Blob>(`${HB}/cash-drawer/shifts/${shiftId}/report.pdf`, { responseType: 'blob' }),

  // booking documents
  queueTicketPdf: (bookingId: string) => apiFetch<Blob>(`${HB}/bookings/${bookingId}/queue-ticket.pdf`, { responseType: 'blob' }),
  receiptPdf: (bookingId: string) => apiFetch<Blob>(`${HB}/bookings/${bookingId}/receipt.pdf`, { responseType: 'blob' }),

  // queue
  callIn: (bookingId: string) => apiFetch<BookingResponse>(`${HB}/bookings/${bookingId}/call-in`, { method: 'POST' }),
  queueDisplay: (hospitalCenterId: string, departmentId?: string) =>
    apiFetch<QueueDisplayResponse>(`${HB}/queue-display`, { query: { hospitalCenterId, departmentId: departmentId || undefined } }),
  qrCheckIn: (token: string) => apiFetch<BookingResponse>(`${HB}/check-in/qr`, { method: 'POST', body: { token } }),

  // booking care team (nurses)
  assignNurse: (bookingId: string, nurseUserId: string) =>
    apiFetch<BookingResponse>(`${HB}/bookings/${bookingId}/care-team`, { method: 'POST', body: { nurseUserId, id: crypto.randomUUID() } }),
  unassignNurse: (bookingId: string, assignmentId: string) =>
    apiFetch<BookingResponse>(`${HB}/bookings/${bookingId}/care-team/${assignmentId}`, { method: 'DELETE' }),

  // patient experience
  waitlist: (q: { hospitalCenterId: string; doctorUserId?: string; date?: string; status?: WaitlistStatus; pageNumber?: number; pageSize?: number }) =>
    apiFetch<PagedResult<WaitlistEntryResponse>>(`${HB}/waitlist`, { query: { ...q } }),
  feedback: (q: { pageNumber?: number; pageSize?: number; hospitalCenterId?: string; doctorUserId?: string; from?: string; to?: string }) =>
    apiFetch<PagedResult<VisitFeedbackResponse>>(`${HB}/feedback`, { query: { ...q } }),

  // schedule rules
  workingHours: (doctorUserId: string, hospitalCenterId: string) =>
    apiFetch<DoctorWorkingHoursResponse>(`${HB}/doctors/${doctorUserId}/working-hours`, { query: { hospitalCenterId } }),
  setWorkingHours: (doctorUserId: string, hospitalCenterId: string, days: WorkingHoursDay[]) =>
    apiFetch<DoctorWorkingHoursResponse>(`${HB}/doctors/${doctorUserId}/working-hours`, { method: 'PUT', body: { hospitalCenterId, days } }),
  followUpPolicy: (doctorUserId: string) => apiFetch<FollowUpPolicyResponse>(`${HB}/doctors/${doctorUserId}/follow-up-policy`),
  setFollowUpPolicy: (doctorUserId: string, freeFollowUpDays: number) =>
    apiFetch<FollowUpPolicyResponse>(`${HB}/doctors/${doctorUserId}/follow-up-policy`, { method: 'PUT', body: { freeFollowUpDays } }),
  listBlocks: (q: { pageNumber?: number; pageSize?: number; hospitalCenterId?: string; doctorUserId?: string; from?: string; to?: string }) =>
    apiFetch<PagedResult<ScheduleBlockResponse>>(`${HB}/schedule-blocks`, { query: { ...q } }),
  createBlock: (b: { kind: ScheduleBlockKind; startUtc: string; endUtc: string; reason: string; doctorUserId: string | null; hospitalCenterId: string | null }) =>
    apiFetch<ScheduleBlockCreatedResponse>(`${HB}/schedule-blocks`, { method: 'POST', body: b }),
  deleteBlock: (blockId: string) => apiFetch<void>(`${HB}/schedule-blocks/${blockId}`, { method: 'DELETE' }),
};
