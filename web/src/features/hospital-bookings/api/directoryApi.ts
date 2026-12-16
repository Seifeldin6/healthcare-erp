import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type {
  CreateDepartmentRequest,
  CreateHospitalRequest,
  CreateScheduleSlotRequest,
  DeleteScheduleSlotResponse,
  DepartmentResponse,
  HospitalCenterResponse,
  ScheduleSlotListQuery,
  ScheduleSlotResponse,
  UpdateHospitalSettingsRequest,
} from './types';

/**
 * Hospital directory + schedule slots — staff endpoints of the
 * HospitalBookings module (repo backend 679a664,
 * `HospitalDirectoryEndpoints.cs`).
 *
 * - `GET /hospitals` → paged, ordered by name; any authenticated user;
 *   NO tenant scoping (spec §4.1, A8). This is the ONLY read for the
 *   reception-permission flag `allowReceptionRescheduleOrSwap` — there
 *   is no settings GET endpoint (§7.8).
 * - `POST /hospitals` → 201 `HospitalCenterResponse` (departments: []).
 *   Policy `HospitalAdmin`. Blank name → 400 `VALIDATION_ERROR`;
 *   TenantAdmin creating for another tenant → 403 `FORBIDDEN`.
 * - `PUT /hospitals/{id}/settings` → 200 `HospitalCenterResponse`.
 *   Policy `HospitalAdmin`. The ONLY mutable hospital field;
 *   `allowReceptionRescheduleOrSwap` must always be sent explicitly
 *   (omitting it sends `false`). 404 `HOSPITAL_NOT_FOUND`.
 * - `POST /hospitals/{id}/departments` → 201 `DepartmentResponse`.
 *   Policy `HospitalAdmin`. Blank name/specialty → 400
 *   `VALIDATION_ERROR`; 404 `HOSPITAL_NOT_FOUND`.
 * - `POST /schedules/slots` → 201 `ScheduleSlotResponse[]` (one per
 *   generated slot). Policy: SuperAdmin / TenantAdmin / Reception /
 *   Doctor. Omitting `slotDurationMinutes` creates ONE slot per range
 *   (Adel's design — no splitting). Errors: 403
 *   `SUBSCRIPTION_INACTIVE`, 404 `HOSPITAL_NOT_FOUND` /
 *   `DEPARTMENT_NOT_FOUND`, 400 `VALIDATION_ERROR` / `INVALID_AMOUNT`,
 *   409 `SLOT_OVERLAP` (same doctor, any hospital/department, any
 *   status; back-to-back is OK; whole request fails atomically).
 * - `DELETE /schedules/slots/{slotId}` → 200 `{ id, deleted: true }`
 *   (soft delete). Policy `HospitalFrontDesk` — Doctor cannot delete
 *   slots. 404 `SLOT_NOT_FOUND`; 409 `INVALID_STATUS_TRANSITION` only
 *   when the slot is `Booked`.
 * - `GET /schedules/slots` → paged, `Available` + future only, ordered
 *   by start. Any authenticated user. Held/Booked slots are NEVER
 *   listed here.
 */
const base = '/hospital-bookings';

/** Query keys — mutations invalidate the `all` prefix (same pattern as `slotKeys`). */
export const hospitalBookingsKeys = {
  all: ['hospital-bookings'],
  hospitals: () => [...hospitalBookingsKeys.all, 'hospitals'] as const,
  hospital: (hospitalId: string) => [...hospitalBookingsKeys.all, 'hospitals', hospitalId] as const,
  slots: (query: ScheduleSlotListQuery) => [...hospitalBookingsKeys.all, 'slots', query] as const,
  bookings: () => [...hospitalBookingsKeys.all, 'bookings'] as const,
  booking: (bookingId: string) => [...hospitalBookingsKeys.all, 'bookings', bookingId] as const,
} as const;

export const directoryApi = {
  /**
   * GET /hospitals — one page, ordered by name, departments embedded.
   * No filters exist (no name search, no tenant filter). With no
   * query the server defaults apply (page 1, size 10); pass
   * `{ pageNumber: 1, pageSize: 100 }` when the caller needs the whole
   * directory (the tenant-settings precedent:
   * `tenantSettingsApi.listCenters`).
   */
  listHospitals(query?: { pageNumber?: number; pageSize?: number }): Promise<PagedResult<HospitalCenterResponse>> {
    if (!query) return apiFetch<PagedResult<HospitalCenterResponse>>(`${base}/hospitals`);
    const { pageNumber = 1, pageSize = 100 } = query;
    return apiFetch<PagedResult<HospitalCenterResponse>>(`${base}/hospitals`, {
      query: { pageNumber, pageSize },
    });
  },

  /** POST /hospitals — 201, `HospitalCenterResponse` with `departments: []`. */
  createHospital(request: CreateHospitalRequest): Promise<HospitalCenterResponse> {
    return apiFetch<HospitalCenterResponse>(`${base}/hospitals`, {
      method: 'POST',
      body: request,
    });
  },

  /**
   * PUT /hospitals/{id}/settings — the only hospital write besides
   * create. Always send `allowReceptionRescheduleOrSwap` explicitly.
   */
  updateHospitalSettings(
    hospitalId: string,
    request: UpdateHospitalSettingsRequest,
  ): Promise<HospitalCenterResponse> {
    return apiFetch<HospitalCenterResponse>(`${base}/hospitals/${hospitalId}/settings`, {
      method: 'PUT',
      body: request,
    });
  },

  /** POST /hospitals/{id}/departments — 201 `DepartmentResponse`. */
  createDepartment(
    hospitalId: string,
    request: CreateDepartmentRequest,
  ): Promise<DepartmentResponse> {
    return apiFetch<DepartmentResponse>(`${base}/hospitals/${hospitalId}/departments`, {
      method: 'POST',
      body: request,
    });
  },

  /**
   * GET /schedules/slots — one page, `Available` + future only, ordered
   * by `startAtUtc`. `specialty` is an exact case-insensitive match,
   * not a substring search (spec A13).
   */
  listSlots(query: ScheduleSlotListQuery = {}): Promise<PagedResult<ScheduleSlotResponse>> {
    const { pageNumber = 1, pageSize = 50, ...filters } = query;
    return apiFetch<PagedResult<ScheduleSlotResponse>>(`${base}/schedules/slots`, {
      query: { ...filters, pageNumber, pageSize },
    });
  },

  /**
   * POST /schedules/slots — returns the created slots (a one-element
   * list when `slotDurationMinutes` is omitted). 409 `SLOT_OVERLAP`
   * when any candidate interval overlaps an existing slot of the same
   * doctor; 403 `SUBSCRIPTION_INACTIVE` when the hospital's tenant
   * subscription is not active.
   */
  createSlot(request: CreateScheduleSlotRequest): Promise<ScheduleSlotResponse[]> {
    return apiFetch<ScheduleSlotResponse[]>(`${base}/schedules/slots`, {
      method: 'POST',
      body: request,
    });
  },

  /**
   * DELETE /schedules/slots/{slotId} — soft delete. 409
   * `INVALID_STATUS_TRANSITION` only when the slot is `Booked`;
   * `Available`/`Held`/`Blocked` delete with 200. Never offer delete
   * on a `Held` slot — it orphans the hold's `PendingPayment` booking
   * (spec A6).
   */
  deleteSlot(slotId: string): Promise<DeleteScheduleSlotResponse> {
    return apiFetch<DeleteScheduleSlotResponse>(`${base}/schedules/slots/${slotId}`, {
      method: 'DELETE',
    });
  },
};
