import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { act, renderHook } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { I18nextProvider } from 'react-i18next';
import type { ReactNode } from 'react';
import i18n from '@/shared/i18n';
import { ToastProvider } from '@/shared/components/ToastProvider';
import { ApiError } from '@/shared/api/errors';
import { slotsApi, type AvailabilitySlotResponse } from '../api/slotsApi';
import { DAYS, DEFAULT_SCHEDULE, type Day, type DaySchedule, type WeeklyScheduleValue } from '../components/WeeklySchedule';
import { usePublishSlots, type SlotPublishSummary } from './useSlots';

vi.mock('../api/slotsApi', () => ({
  slotsApi: { createSlot: vi.fn(), listAllSlots: vi.fn(), deleteSlot: vi.fn() },
  slotKeys: { all: ['consultation', 'slots'] },
}));

const mockCreateSlot = vi.mocked(slotsApi.createSlot);
const mockListAllSlots = vi.mocked(slotsApi.listAllSlots);
const mockDeleteSlot = vi.mocked(slotsApi.deleteSlot);

function wrapper(client: QueryClient) {
  return function Wrapper({ children }: { children: ReactNode }) {
    return (
      <I18nextProvider i18n={i18n}>
        <QueryClientProvider client={client}>
          <ToastProvider>{children}</ToastProvider>
        </QueryClientProvider>
      </I18nextProvider>
    );
  };
}

function schedule(days: Partial<Record<Day, DaySchedule>>): WeeklyScheduleValue {
  const out = { ...DEFAULT_SCHEDULE };
  for (const d of DAYS) out[d] = { enabled: false, ranges: [{ start: '10:00', end: '12:00' }] };
  for (const [d, v] of Object.entries(days)) out[d as Day] = v as DaySchedule;
  return out;
}

function slot(id: string, startAtUtc: string, endAtUtc: string): AvailabilitySlotResponse {
  return {
    id,
    consultantProfileId: 'profile-1',
    startAtUtc,
    endAtUtc,
    status: 'Available',
    consultationId: null,
    heldUntilUtc: null,
  };
}

// Wednesday 2026-12-09, 10:00 Cairo — Sunday 10:00–12:00 expands to 4 slots.
const SUNDAY_SLOTS = [
  slot('s1', '2026-12-13T08:00:00.000Z', '2026-12-13T10:00:00.000Z'),
  slot('s2', '2026-12-20T08:00:00.000Z', '2026-12-20T10:00:00.000Z'),
  slot('s3', '2026-12-27T08:00:00.000Z', '2026-12-27T10:00:00.000Z'),
  slot('s4', '2027-01-03T08:00:00.000Z', '2027-01-03T10:00:00.000Z'),
];
const SUNDAY_SCHEDULE = schedule({ sun: { enabled: true, ranges: [{ start: '10:00', end: '12:00' }] } });

beforeEach(() => {
  vi.useFakeTimers();
  vi.setSystemTime(new Date('2026-12-09T08:00:00Z'));
  mockCreateSlot.mockReset();
  mockListAllSlots.mockReset();
  mockDeleteSlot.mockReset();
  mockCreateSlot.mockImplementation(async (req) => [slot(`new-${req.startAtUtc}`, req.startAtUtc, req.endAtUtc)]);
  mockDeleteSlot.mockResolvedValue({ id: 'x', deleted: true });
});

afterEach(() => {
  vi.useRealTimers();
});

async function publish(scheduleValue: WeeklyScheduleValue) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  const hook = renderHook(() => usePublishSlots('profile-1'), { wrapper: wrapper(client) });
  let summary: SlotPublishSummary | undefined;
  await act(async () => {
    summary = await hook.result.current.mutateAsync(scheduleValue);
  });
  return summary;
}

describe('usePublishSlots', () => {
  it('posts each missing range once, with no slotDurationMinutes', async () => {
    mockListAllSlots.mockResolvedValueOnce([]);
    const summary = await publish(SUNDAY_SCHEDULE);
    expect(summary).toEqual({ created: 4, removed: 0, skipped: 0, failed: 0, overlap: false });
    expect(mockCreateSlot).toHaveBeenCalledTimes(4);
    for (const call of mockCreateSlot.mock.calls) {
      expect(call[0]).not.toHaveProperty('slotDurationMinutes');
    }
    expect(mockCreateSlot).toHaveBeenCalledWith({
      startAtUtc: '2026-12-13T08:00:00.000Z',
      endAtUtc: '2026-12-13T10:00:00.000Z',
    });
  });

  it('re-publishing an unchanged schedule creates and deletes nothing', async () => {
    mockListAllSlots.mockResolvedValueOnce([...SUNDAY_SLOTS]);
    const summary = await publish(SUNDAY_SCHEDULE);
    expect(summary).toEqual({ created: 0, removed: 0, skipped: 0, failed: 0, overlap: false });
    expect(mockCreateSlot).not.toHaveBeenCalled();
    expect(mockDeleteSlot).not.toHaveBeenCalled();
  });

  it('deletes posted slots the pattern no longer has', async () => {
    const saturday = slot('sat1', '2026-12-12T08:00:00.000Z', '2026-12-12T10:00:00.000Z');
    mockListAllSlots.mockResolvedValueOnce([...SUNDAY_SLOTS, saturday]);
    const summary = await publish(SUNDAY_SCHEDULE);
    expect(summary).toEqual({ created: 0, removed: 1, skipped: 0, failed: 0, overlap: false });
    expect(mockDeleteSlot).toHaveBeenCalledWith('sat1');
    expect(mockCreateSlot).not.toHaveBeenCalled();
  });

  it('counts a 409 delete as skipped, not as a failure', async () => {
    const saturday = slot('sat1', '2026-12-12T08:00:00.000Z', '2026-12-12T10:00:00.000Z');
    mockListAllSlots.mockResolvedValueOnce([saturday]);
    mockDeleteSlot.mockRejectedValueOnce(new ApiError(409, 'Cannot delete a slot that is currently held or booked.'));
    const summary = await publish(SUNDAY_SCHEDULE);
    expect(summary).toEqual({ created: 4, removed: 0, skipped: 1, failed: 0, overlap: false });
  });

  it('counts a SLOT_OVERLAP create as a failed range, and keeps the rest', async () => {
    mockListAllSlots.mockResolvedValueOnce([]);
    mockCreateSlot.mockRejectedValueOnce(
      new ApiError(409, 'One or more requested slots overlap.', { code: 'SLOT_OVERLAP' }),
    );
    const summary = await publish(SUNDAY_SCHEDULE);
    expect(summary).toEqual({ created: 3, removed: 0, skipped: 0, failed: 1, overlap: true });
  });
});
