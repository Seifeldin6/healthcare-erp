/**
 * Custom report ranges are whole days in the reporting time zone
 * (`GET /reports/catalog` → timeZone, e.g. Africa/Cairo). The backend takes
 * UTC instants, snaps them to that zone's day boundaries
 * (`ReportPeriods.Align`) and filters `>= from AND < to`. So the range
 * [day A, day B] is sent as: start of A in the zone → start of the day
 * after B in the zone (exclusive end). Sending `B T23:59:59Z` instead
 * would, east of UTC, land on the next local day and add a day.
 */

const DAY = /^\d{4}-\d{2}-\d{2}$/;

/** Offset (ms) of `tz` from UTC at the given instant. Throws on an unknown zone. */
function offsetMs(instant: number, tz: string): number {
  const dtf = new Intl.DateTimeFormat('en-US', {
    timeZone: tz, hourCycle: 'h23', year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit', second: '2-digit',
  });
  const p = Object.fromEntries(dtf.formatToParts(new Date(instant)).map((x) => [x.type, x.value]));
  const wall = Date.UTC(Number(p.year), Number(p.month) - 1, Number(p.day), Number(p.hour) % 24, Number(p.minute), Number(p.second));
  return wall - Math.floor(instant / 1000) * 1000;
}

/** Start (00:00) of a yyyy-MM-dd day in `tz` as an ISO instant; null for an invalid day. Falls back to the device zone. */
export function zonedDayStartIso(day: string, tz: string): string | null {
  if (!DAY.test(day)) return null;
  const [y, m, d] = day.split('-').map(Number) as [number, number, number];
  const guess = Date.UTC(y, m - 1, d);
  if (Number.isNaN(guess)) return null;
  try {
    // Two passes settle the offset across a DST change.
    let ts = guess - offsetMs(guess, tz);
    ts = guess - offsetMs(ts, tz);
    return new Date(ts).toISOString();
  } catch {
    const local = new Date(y, m - 1, d);
    return Number.isNaN(local.getTime()) ? null : local.toISOString();
  }
}

/** The day after a yyyy-MM-dd day. */
export function nextDay(day: string): string {
  const [y, m, d] = day.split('-').map(Number) as [number, number, number];
  return new Date(Date.UTC(y, m - 1, d + 1)).toISOString().slice(0, 10);
}

/** Days covered by an inclusive [from, to] day range. */
export function daySpan(from: string, to: string): number {
  return Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86_400_000) + 1;
}

/** yyyy-MM-dd of an instant in `tz` (device zone if the zone is unknown). */
function dayIn(instant: number, tz: string): string {
  try {
    return new Intl.DateTimeFormat('en-CA', { timeZone: tz, year: 'numeric', month: '2-digit', day: '2-digit' }).format(new Date(instant));
  } catch {
    const d = new Date(instant);
    return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
  }
}

/**
 * Back from a stored query to the picker's days. Queries saved by the old
 * client used `dayT00:00:00Z` / `dayT23:59:59Z`; those keep their written day.
 */
export function storedToDays(from: string | null | undefined, to: string | null | undefined, tz: string): { from: string; to: string } {
  const legacyFrom = (v: string) => /T00:00:00(\.0+)?(Z|[+-]00:00)$/.test(v);
  const legacyTo = (v: string) => /T23:59:59(\.\d+)?(Z|[+-]00:00)$/.test(v);
  const f = !from ? '' : legacyFrom(from) ? from.slice(0, 10) : Number.isNaN(Date.parse(from)) ? '' : dayIn(Date.parse(from), tz);
  // The stored end is exclusive (start of the next day): the last day shown is the one just before it.
  const t = !to ? '' : legacyTo(to) ? to.slice(0, 10) : Number.isNaN(Date.parse(to)) ? '' : dayIn(Date.parse(to) - 1, tz);
  return { from: f, to: t };
}
