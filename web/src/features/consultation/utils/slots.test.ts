import { describe, expect, it } from 'vitest';
import { DAYS, DEFAULT_SCHEDULE, type Day, type DaySchedule, type WeeklyScheduleValue } from '../components/WeeklySchedule';
import { expandWeeklySchedule, slotKey, wallTimeToUtc } from './slots';

/** A schedule with every day off, then only the given days on. */
function schedule(days: Partial<Record<Day, DaySchedule>>): WeeklyScheduleValue {
  const out = { ...DEFAULT_SCHEDULE };
  for (const d of DAYS) out[d] = { enabled: false, ranges: [{ start: '10:00', end: '12:00' }] };
  for (const [d, v] of Object.entries(days)) out[d as Day] = v as DaySchedule;
  return out;
}

// Wednesday 2026-12-09, 10:00 Cairo (08:00Z). Cairo is UTC+2 in December.
const NOW = new Date('2026-12-09T08:00:00Z');

describe('wallTimeToUtc', () => {
  it('converts a Cairo wall time to UTC (winter, UTC+2)', () => {
    expect(wallTimeToUtc('Africa/Cairo', 2026, 12, 13, 10, 0).toISOString()).toBe('2026-12-13T08:00:00.000Z');
  });

  it('follows Egypt DST in summer (UTC+3)', () => {
    expect(wallTimeToUtc('Africa/Cairo', 2026, 7, 12, 10, 0).toISOString()).toBe('2026-07-12T07:00:00.000Z');
  });
});

describe('expandWeeklySchedule', () => {
  it('expands one range into one slot per occurrence over 4 weeks', () => {
    const slots = expandWeeklySchedule(schedule({ sun: { enabled: true, ranges: [{ start: '10:00', end: '12:00' }] } }), NOW);
    expect(slots).toEqual([
      { startAtUtc: '2026-12-13T08:00:00.000Z', endAtUtc: '2026-12-13T10:00:00.000Z' },
      { startAtUtc: '2026-12-20T08:00:00.000Z', endAtUtc: '2026-12-20T10:00:00.000Z' },
      { startAtUtc: '2026-12-27T08:00:00.000Z', endAtUtc: '2026-12-27T10:00:00.000Z' },
      { startAtUtc: '2027-01-03T08:00:00.000Z', endAtUtc: '2027-01-03T10:00:00.000Z' },
    ]);
  });

  it('does NOT split a range — the slot keeps the entered start/end', () => {
    const slots = expandWeeklySchedule(schedule({ sun: { enabled: true, ranges: [{ start: '07:00', end: '14:00' }] } }), NOW);
    expect(slots).toHaveLength(4);
    expect(slots[0]).toEqual({ startAtUtc: '2026-12-13T05:00:00.000Z', endAtUtc: '2026-12-13T12:00:00.000Z' });
  });

  it('expands several ranges per day — each range is its own slot', () => {
    const slots = expandWeeklySchedule(
      schedule({
        sun: {
          enabled: true,
          ranges: [
            { start: '07:00', end: '09:00' },
            { start: '11:00', end: '14:00' },
          ],
        },
      }),
      NOW,
    );
    expect(slots).toHaveLength(8);
    expect(slots[0]).toEqual({ startAtUtc: '2026-12-13T05:00:00.000Z', endAtUtc: '2026-12-13T07:00:00.000Z' });
    expect(slots[1]).toEqual({ startAtUtc: '2026-12-13T09:00:00.000Z', endAtUtc: '2026-12-13T12:00:00.000Z' });
  });

  it('skips occurrences that already started, keeps later ones the same day', () => {
    const slots = expandWeeklySchedule(
      schedule({
        wed: {
          enabled: true,
          ranges: [
            { start: '07:00', end: '09:00' }, // 05:00–07:00Z — already over at 08:00Z
            { start: '11:00', end: '12:00' }, // 09:00–10:00Z — still ahead
          ],
        },
      }),
      NOW,
    );
    // The 11:00 range, 4 Wednesdays (Dec 9, 16, 23, 30); the 07:00 range
    // is skipped only on Dec 9 (already over) and kept on Dec 16/23/30.
    expect(slots).toHaveLength(7);
    expect(slots[0]).toEqual({ startAtUtc: '2026-12-09T09:00:00.000Z', endAtUtc: '2026-12-09T10:00:00.000Z' });
    expect(slots[1]).toEqual({ startAtUtc: '2026-12-16T05:00:00.000Z', endAtUtc: '2026-12-16T07:00:00.000Z' });
  });

  it('skips disabled days and days with a validation error', () => {
    const slots = expandWeeklySchedule(
      schedule({
        sun: { enabled: true, ranges: [{ start: '14:00', end: '10:00' }] }, // end before start
        mon: { enabled: false, ranges: [{ start: '10:00', end: '12:00' }] },
      }),
      NOW,
    );
    expect(slots).toEqual([]);
  });

  it('returns slots sorted by start', () => {
    const slots = expandWeeklySchedule(
      schedule({
        sun: { enabled: true, ranges: [{ start: '10:00', end: '12:00' }] },
        sat: { enabled: true, ranges: [{ start: '10:00', end: '12:00' }] },
      }),
      NOW,
    );
    // Saturday Dec 12 comes before Sunday Dec 13.
    expect(slots[0]?.startAtUtc).toBe('2026-12-12T08:00:00.000Z');
    const starts = slots.map((s) => s.startAtUtc);
    expect([...starts].sort()).toEqual(starts);
  });
});

describe('slotKey', () => {
  it('normalizes fractional seconds, so server and client strings match', () => {
    expect(slotKey({ startAtUtc: '2026-12-13T08:00:00Z', endAtUtc: '2026-12-13T10:00:00Z' })).toBe(
      slotKey({ startAtUtc: '2026-12-13T08:00:00.000Z', endAtUtc: '2026-12-13T10:00:00.000Z' }),
    );
  });
});
