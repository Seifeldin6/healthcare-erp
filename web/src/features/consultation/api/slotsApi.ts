import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from './consultationApi';

/**
 * Consultant calendar slots — concrete `DateTimeOffset` ranges (repo
 * backend 679a664, `ConsultantEndpoints.cs`).
 *
 * - `POST /consultations/consultants/me/slots` `{ startAtUtc, endAtUtc,
 *   slotDurationMinutes? }` → 201, a LIST of created slots. Omitting
 *   `slotDurationMinutes` creates ONE slot per range (the design in
 *   `utils/slots.ts` — free ranges as single slots, no splitting).
 *   Errors: 403 `SUBSCRIPTION_INACTIVE`, 400 `CONSULTANT_NOT_APPROVED`,
 *   409 `SLOT_OVERLAP`, 400 `VALIDATION_ERROR` (past range, > 200 slots).
 * - `GET /consultations/consultants/{profileId}/slots?from&to` →
 *   paged, Available + future only, ordered by start. A slot that
 *   becomes Booked/Held disappears from this list (the server filters
 *   `Status == Available`) — it still exists, it just cannot be listed
 *   or deleted from here.
 * - `DELETE /consultations/consultants/me/slots/{slotId}` →
 *   `{ id, deleted }`. 409 `INVALID_STATUS_TRANSITION` for Held/Booked,
 *   403 `FORBIDDEN` for someone else's slot.
 */
export type SlotStatus = 'Available' | 'Booked' | 'Held';

export interface AvailabilitySlotResponse {
  id: string;
  consultantProfileId: string;
  startAtUtc: string;
  endAtUtc: string;
  status: SlotStatus;
  consultationId: string | null;
  heldUntilUtc: string | null;
}

export interface CreateSlotRequest {
  startAtUtc: string;
  endAtUtc: string;
  /** Deliberately omitted by the publish flow — one slot per range (see above). */
  slotDurationMinutes?: number;
}

export interface DeleteSlotResponse {
  id: string;
  deleted: boolean;
}

export interface SlotListQuery {
  from?: string;
  to?: string;
  pageNumber?: number;
  pageSize?: number;
}

/** Slot query keys — the publish/delete mutations invalidate the `all` prefix. */
export const slotKeys = {
  all: ['consultation', 'slots'],
  mine: (profileId: string, from: string, to: string) => ['consultation', 'slots', profileId, from, to],
} as const;

const base = '/consultations/consultants';

export const slotsApi = {
  /**
   * POST /me/slots — one range, no `slotDurationMinutes` (one slot).
   * Returns the created slots (a one-element list in this flow).
   */
  createSlot(request: CreateSlotRequest): Promise<AvailabilitySlotResponse[]> {
    return apiFetch<AvailabilitySlotResponse[]>(`${base}/me/slots`, {
      method: 'POST',
      body: request,
    });
  },

  /** GET /{profileId}/slots — one page, Available + future only. */
  listSlots(
    consultantProfileId: string,
    query: SlotListQuery = {},
  ): Promise<PagedResult<AvailabilitySlotResponse>> {
    const { from, to, pageNumber = 1, pageSize = 50 } = query;
    return apiFetch<PagedResult<AvailabilitySlotResponse>>(`${base}/${consultantProfileId}/slots`, {
      query: { from, to, pageNumber, pageSize },
    });
  },

  /** All pages of the list, in start order (the server orders by start). */
  async listAllSlots(
    consultantProfileId: string,
    from: string,
    to: string,
  ): Promise<AvailabilitySlotResponse[]> {
    const items: AvailabilitySlotResponse[] = [];
    let pageNumber = 1;
    for (;;) {
      const page = await slotsApi.listSlots(consultantProfileId, { from, to, pageNumber, pageSize: 50 });
      items.push(...(page.items ?? []));
      // A page without a finite totalPages is malformed — stop instead
      // of paging forever on a server that never says "last page".
      if (!Number.isFinite(page.totalPages) || pageNumber >= page.totalPages) break;
      pageNumber += 1;
    }
    return items;
  },

  /** DELETE /me/slots/{slotId} — 409 when the slot is Held/Booked. */
  deleteSlot(slotId: string): Promise<DeleteSlotResponse> {
    return apiFetch<DeleteSlotResponse>(`${base}/me/slots/${slotId}`, { method: 'DELETE' });
  },
};
