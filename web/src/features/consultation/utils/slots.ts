import { DAYS, dayError, type Day, type WeeklyScheduleValue } from '../components/WeeklySchedule';

/**
 * Weekly schedule → concrete backend slots (repo backend 679a664,
 * `ConsultantEndpoints.CreateMySlots`).
 *
 * Design (user decision 2026-12-09): the consultant enters ONLY free
 * time ranges. Each range expands to ONE slot per occurrence over the
 * next 4 weeks, start/end EXACTLY as entered — `slotDurationMinutes`
 * is omitted, so the backend creates one slot per range and a
 * consultation booked on a slot takes the whole slot. There is NO
 * splitting into fixed-length sessions and NO fixed session length.
 * A day may hold several ranges (WeeklySchedule allows up to 3) — each
 * range becomes its own slot per occurrence.
 *
 * Times are entered and shown in Africa/Cairo (the console's pinned
 * time zone) and posted to the backend as UTC (`DateTimeOffset`).
 */

export const EGYPT_TIME_ZONE = 'Africa/Cairo';
export const SLOTS_HORIZON_WEEKS = 4;

export interface DesiredSlot {
  startAtUtc: string;
  endAtUtc: string;
}

/** JS `getUTCDay()` number per schedule day (0 = Sunday … 6 = Saturday). */
const DAY_NUMBERS: Record<Day, number> = { sat: 6, sun: 0, mon: 1, tue: 2, wed: 3, thu: 4, fri: 5 };

const MS_PER_DAY = 24 * 60 * 60 * 1000;

/**
 * The UTC offset of `timeZone` at `date`, in milliseconds — from
 * `Intl.DateTimeFormat`, so it follows the runtime's tz database
 * (including Egypt's DST window) instead of a hard-coded +2/+3.
 */
function timeZoneOffsetMs(timeZone: string, date: Date): number {
  const dtf = new Intl.DateTimeFormat('en-US', {
    timeZone,
    hour12: false,
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  });
  const parts = dtf.formatToParts(date);
  const get = (type: string) => Number(parts.find((p) => p.type === type)?.value ?? 0);
  // `hour12: false` can report midnight as hour 24 in some runtimes.
  const hour = get('hour') === 24 ? 0 : get('hour');
  const asUtc = Date.UTC(get('year'), get('month') - 1, get('day'), hour, get('minute'), get('second'));
  return asUtc - date.getTime();
}

/**
 * A wall-clock time in `timeZone` as a UTC instant. Two offset passes
 * converge across a DST transition (the first guess can land on the
 * wrong side of the switch).
 */
export function wallTimeToUtc(
  timeZone: string,
  year: number,
  month: number,
  day: number,
  hour: number,
  minute: number,
): Date {
  const wallAsUtc = Date.UTC(year, month - 1, day, hour, minute);
  let utcMs = wallAsUtc - timeZoneOffsetMs(timeZone, new Date(wallAsUtc));
  utcMs = wallAsUtc - timeZoneOffsetMs(timeZone, new Date(utcMs));
  return new Date(utcMs);
}

/** Calendar date (Y/M/D) of `date` in the given time zone. */
function zonedDateParts(
  timeZone: string,
  date: Date,
): { year: number; month: number; day: number } {
  const parts = new Intl.DateTimeFormat('en-US', {
    timeZone,
    year: 'numeric',
    month: 'numeric',
    day: 'numeric',
  }).formatToParts(date);
  const get = (type: string) => Number(parts.find((p) => p.type === type)?.value ?? 0);
  return { year: get('year'), month: get('month'), day: get('day') };
}

const toMinutes = (hhmm: string) => {
  const [h, m] = hhmm.split(':').map(Number);
  return { hour: h ?? 0, minute: m ?? 0 };
};

/**
 * Expand a weekly pattern into concrete future slots: every enabled
 * day × every range × every occurrence in the next `weeks` weeks
 * (today included when its range is still in the future). Occurrences
 * that already started are skipped — the backend rejects
 * `start <= now` with 400 `VALIDATION_ERROR`. Days with a validation
 * error (`dayError`) are skipped entirely. Sorted by start, ascending.
 */
export function expandWeeklySchedule(
  value: WeeklyScheduleValue,
  now: Date = new Date(),
  weeks: number = SLOTS_HORIZON_WEEKS,
): DesiredSlot[] {
  const { year, month, day } = zonedDateParts(EGYPT_TIME_ZONE, now);
  const baseDayMs = Date.UTC(year, month - 1, day);
  const horizonEndMs = now.getTime() + weeks * 7 * MS_PER_DAY;
  const out: DesiredSlot[] = [];

  for (let offset = 0; offset < weeks * 7; offset++) {
    const dayDate = new Date(baseDayMs + offset * MS_PER_DAY);
    const dayKey = DAYS.find((d) => DAY_NUMBERS[d] === dayDate.getUTCDay());
    if (!dayKey) continue;
    const daySchedule = value[dayKey];
    if (!daySchedule?.enabled || dayError(daySchedule)) continue;
    for (const range of daySchedule.ranges) {
      const startParts = toMinutes(range.start);
      const endParts = toMinutes(range.end);
      const start = wallTimeToUtc(
        EGYPT_TIME_ZONE,
        dayDate.getUTCFullYear(),
        dayDate.getUTCMonth() + 1,
        dayDate.getUTCDate(),
        startParts.hour,
        startParts.minute,
      );
      const end = wallTimeToUtc(
        EGYPT_TIME_ZONE,
        dayDate.getUTCFullYear(),
        dayDate.getUTCMonth() + 1,
        dayDate.getUTCDate(),
        endParts.hour,
        endParts.minute,
      );
      if (start.getTime() <= now.getTime() || start.getTime() >= horizonEndMs) continue;
      out.push({ startAtUtc: start.toISOString(), endAtUtc: end.toISOString() });
    }
  }

  out.sort((a, b) => a.startAtUtc.localeCompare(b.startAtUtc));
  return out;
}

/**
 * Dedupe key for a slot — exact start+end. Server and client ISO
 * strings can differ in fractional seconds, so both sides are
 * normalized through `Date` first.
 */
export function slotKey(slot: { startAtUtc: string; endAtUtc: string }): string {
  return `${new Date(slot.startAtUtc).toISOString()}|${new Date(slot.endAtUtc).toISOString()}`;
}
