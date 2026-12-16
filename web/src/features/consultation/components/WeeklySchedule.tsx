import { useMemo, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  IconButton,
  Stack,
  Switch,
  TextField,
  Tooltip,
  Typography,
} from '@mui/material';
import AddRounded from '@mui/icons-material/AddRounded';
import CalendarMonthOutlined from '@mui/icons-material/CalendarMonthOutlined';
import ContentCopyOutlined from '@mui/icons-material/ContentCopyOutlined';
import DeleteOutlineRounded from '@mui/icons-material/DeleteOutlineRounded';
import RestartAltRounded from '@mui/icons-material/RestartAltRounded';
import SaveOutlined from '@mui/icons-material/SaveOutlined';
import { useTranslation } from 'react-i18next';
import { useAuthStore } from '@/app/store/authStore';
import type { SlotPublishSummary } from '../hooks/useSlots';
import { SectionCard } from './detailUi';
import { numericSx, tokens } from '@/shared/theme/theme';

/**
 * Weekly schedule — the pharmacist's recurring hours, Saturday → Friday
 * (the Egyptian work week), Egypt time.
 *
 * Backend-backed (P1, 2026-12-09): saving publishes the pattern as
 * concrete slots for the next 4 weeks (`POST /consultations/
 * consultants/me/slots`, one slot per range — see `utils/slots.ts`),
 * and the posted slots are listed in the SlotsCard below this card.
 * A copy is still kept on this device (localStorage, per user) as the
 * draft, so the pattern survives a reload before it is published.
 *
 * A day may hold several ranges (up to 3) — each range becomes its own
 * slot per occurrence. Saving again only posts what is new and deletes
 * posted slots the pattern no longer has (see `usePublishSlots`).
 */

export const DAYS = ['sat', 'sun', 'mon', 'tue', 'wed', 'thu', 'fri'] as const;
export type Day = (typeof DAYS)[number];

export interface TimeRange {
  start: string; // "HH:mm"
  end: string; // "HH:mm"
}
export interface DaySchedule {
  enabled: boolean;
  ranges: TimeRange[];
}
export type WeeklyScheduleValue = Record<Day, DaySchedule>;

const MAX_RANGES = 3;
const STORAGE_PREFIX = 'merp.v2.weeklySchedule.';

export const DEFAULT_SCHEDULE: WeeklyScheduleValue = {
  sat: { enabled: true, ranges: [{ start: '10:00', end: '18:00' }] },
  sun: { enabled: true, ranges: [{ start: '10:00', end: '18:00' }] },
  mon: { enabled: true, ranges: [{ start: '10:00', end: '18:00' }] },
  tue: { enabled: true, ranges: [{ start: '10:00', end: '18:00' }] },
  wed: { enabled: true, ranges: [{ start: '10:00', end: '18:00' }] },
  thu: { enabled: true, ranges: [{ start: '10:00', end: '14:00' }] },
  fri: { enabled: false, ranges: [{ start: '10:00', end: '14:00' }] },
};

const isTime = (v: unknown): v is string => typeof v === 'string' && /^\d{2}:\d{2}$/.test(v);

/** Tolerant load: anything malformed falls back to the default for that day. */
function loadSchedule(userId: string | undefined): WeeklyScheduleValue {
  if (!userId) return DEFAULT_SCHEDULE;
  try {
    const raw = localStorage.getItem(STORAGE_PREFIX + userId);
    if (!raw) return DEFAULT_SCHEDULE;
    const parsed = JSON.parse(raw) as Partial<Record<Day, Partial<DaySchedule>>>;
    const out = { ...DEFAULT_SCHEDULE };
    for (const d of DAYS) {
      const day = parsed[d];
      if (!day || typeof day.enabled !== 'boolean' || !Array.isArray(day.ranges)) continue;
      const ranges = day.ranges.filter((r): r is TimeRange => isTime(r?.start) && isTime(r?.end)).slice(0, MAX_RANGES);
      out[d] = { enabled: day.enabled, ranges: ranges.length ? ranges : DEFAULT_SCHEDULE[d].ranges };
    }
    return out;
  } catch {
    return DEFAULT_SCHEDULE;
  }
}

function saveSchedule(userId: string | undefined, value: WeeklyScheduleValue) {
  if (!userId) return;
  localStorage.setItem(STORAGE_PREFIX + userId, JSON.stringify(value));
}

const toMinutes = (hhmm: string) => {
  const [h, m] = hhmm.split(':').map(Number);
  return (h ?? 0) * 60 + (m ?? 0);
};

/** Per-day validation: each range ends after it starts, and ranges do not overlap. */
export function dayError(day: DaySchedule): 'order' | 'overlap' | null {
  if (!day.enabled) return null;
  if (day.ranges.some((r) => toMinutes(r.end) <= toMinutes(r.start))) return 'order';
  const sorted = [...day.ranges].sort((a, b) => toMinutes(a.start) - toMinutes(b.start));
  for (let i = 1; i < sorted.length; i++) {
    if (toMinutes(sorted[i]!.start) < toMinutes(sorted[i - 1]!.end)) return 'overlap';
  }
  return null;
}

function weeklyHours(value: WeeklyScheduleValue): number {
  let minutes = 0;
  for (const d of DAYS) {
    if (!value[d].enabled || dayError(value[d])) continue;
    for (const r of value[d].ranges) minutes += toMinutes(r.end) - toMinutes(r.start);
  }
  return Math.round((minutes / 60) * 10) / 10;
}

export function WeeklySchedule({
  onPublish,
  publishing = false,
}: {
  /**
   * Publishes the saved pattern as backend slots (AvailabilityPage
   * wires `usePublishSlots` here). The hook toasts the outcome, so
   * this component toasts nothing itself.
   */
  onPublish: (value: WeeklyScheduleValue) => Promise<SlotPublishSummary>;
  publishing?: boolean;
}) {
  const { t } = useTranslation();
  const userId = useAuthStore((s) => s.user?.id);
  const [saved, setSaved] = useState<WeeklyScheduleValue>(() => loadSchedule(userId));
  const [value, setValue] = useState<WeeklyScheduleValue>(saved);

  const dirty = useMemo(() => JSON.stringify(value) !== JSON.stringify(saved), [value, saved]);
  const hasErrors = DAYS.some((d) => dayError(value[d]) !== null);
  const hours = weeklyHours(value);
  const activeDays = DAYS.filter((d) => value[d].enabled).length;

  const updateDay = (d: Day, next: DaySchedule) => setValue((v) => ({ ...v, [d]: next }));

  const copyToAll = (from: Day) =>
    setValue((v) => {
      const out = { ...v };
      for (const d of DAYS) if (v[d].enabled) out[d] = { enabled: true, ranges: v[from].ranges.map((r) => ({ ...r })) };
      return out;
    });

  const save = () => {
    saveSchedule(userId, value);
    setSaved(value);
    void onPublish(value);
  };

  return (
    <SectionCard
      icon={<CalendarMonthOutlined />}
      title={t('consultation.availability.weekly')}
      subtitle={t('consultation.availability.schedule.subtitle')}
      action={
        <Typography variant="body2" sx={{ ...numericSx, fontWeight: 600, color: 'text.secondary' }}>
          {t('consultation.availability.schedule.summary', { hours, days: activeDays })}
        </Typography>
      }
    >
      <Alert severity="info" variant="outlined">
        {t('consultation.availability.schedule.syncedNote')}
      </Alert>

      <Stack>
        {DAYS.map((d) => (
          <DayRow
            key={d}
            day={d}
            value={value[d]}
            onChange={(next) => updateDay(d, next)}
            onCopyToAll={() => copyToAll(d)}
          />
        ))}
      </Stack>

      <Stack direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }}>
        <Button
          variant="contained"
          startIcon={<SaveOutlined />}
          disabled={!dirty || hasErrors || publishing}
          onClick={save}
        >
          {t('consultation.availability.schedule.save')}
        </Button>
        <Button variant="text" startIcon={<RestartAltRounded />} disabled={!dirty} onClick={() => setValue(saved)}>
          {t('consultation.availability.schedule.discard')}
        </Button>
        {hasErrors && (
          <Typography variant="body2" role="alert" sx={{ color: 'error.main' }}>
            {t('consultation.availability.schedule.fixErrors')}
          </Typography>
        )}
      </Stack>
    </SectionCard>
  );
}

function DayRow({
  day,
  value,
  onChange,
  onCopyToAll,
}: {
  day: Day;
  value: DaySchedule;
  onChange: (next: DaySchedule) => void;
  onCopyToAll: () => void;
}) {
  const { t } = useTranslation();
  const dayName = t(`consultation.availability.schedule.days.${day}`);
  const error = dayError(value);

  const setRange = (i: number, patch: Partial<TimeRange>) =>
    onChange({ ...value, ranges: value.ranges.map((r, j) => (j === i ? { ...r, ...patch } : r)) });

  return (
    <Box
      sx={{
        py: 1.25,
        borderBottom: '1px solid',
        borderColor: 'surface.line2',
        '&:last-of-type': { borderBottom: 0 },
      }}
    >
      <Box sx={{ display: 'flex', alignItems: { xs: 'flex-start', md: 'center' }, gap: 2, flexDirection: { xs: 'column', md: 'row' } }}>
        {/* Day + switch */}
        <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, width: { md: 170 }, flexShrink: 0 }}>
          <Switch
            checked={value.enabled}
            onChange={(_, checked) => onChange({ ...value, enabled: checked })}
            slotProps={{ input: { 'aria-label': t('consultation.availability.schedule.toggleDay', { day: dayName }) } }}
          />
          <Typography sx={{ fontWeight: 600, color: value.enabled ? 'text.primary' : 'text.secondary' }}>{dayName}</Typography>
        </Box>

        {/* Ranges, or "day off" */}
        <Box sx={{ flex: 1, minWidth: 0, width: '100%' }}>
          {value.enabled ? (
            <Stack sx={{ gap: 1 }}>
              {value.ranges.map((r, i) => (
                <Box key={i} sx={{ display: 'flex', alignItems: 'center', gap: 1, flexWrap: 'wrap' }}>
                  <TextField
                    type="time"
                    size="small"
                    label={t('consultation.availability.schedule.from')}
                    value={r.start}
                    onChange={(e) => setRange(i, { start: e.target.value })}
                    slotProps={{ inputLabel: { shrink: true }, htmlInput: { step: 900 } }}
                    sx={{ width: 140 }}
                  />
                  <Typography aria-hidden sx={{ color: 'text.secondary' }}>
                    –
                  </Typography>
                  <TextField
                    type="time"
                    size="small"
                    label={t('consultation.availability.schedule.to')}
                    value={r.end}
                    onChange={(e) => setRange(i, { end: e.target.value })}
                    slotProps={{ inputLabel: { shrink: true }, htmlInput: { step: 900 } }}
                    sx={{ width: 140 }}
                  />
                  {value.ranges.length > 1 && (
                    <Tooltip title={t('consultation.availability.schedule.removeRange')}>
                      <IconButton
                        size="small"
                        aria-label={t('consultation.availability.schedule.removeRange')}
                        onClick={() => onChange({ ...value, ranges: value.ranges.filter((_, j) => j !== i) })}
                      >
                        <DeleteOutlineRounded fontSize="small" />
                      </IconButton>
                    </Tooltip>
                  )}
                </Box>
              ))}
              {error && (
                <Typography variant="caption" role="alert" sx={{ color: 'error.main' }}>
                  {t(`consultation.availability.schedule.errors.${error}`)}
                </Typography>
              )}
            </Stack>
          ) : (
            <Typography variant="body2" sx={{ color: 'text.secondary' }}>
              {t('consultation.availability.schedule.dayOff')}
            </Typography>
          )}
        </Box>

        {/* Day actions */}
        {value.enabled && (
          <Stack direction="row" sx={{ gap: 0.5, flexShrink: 0 }}>
            <Tooltip title={t('consultation.availability.schedule.addRange')}>
              <span>
                <IconButton
                  size="small"
                  aria-label={t('consultation.availability.schedule.addRange')}
                  disabled={value.ranges.length >= MAX_RANGES}
                  onClick={() => onChange({ ...value, ranges: [...value.ranges, { start: '18:00', end: '20:00' }] })}
                >
                  <AddRounded fontSize="small" />
                </IconButton>
              </span>
            </Tooltip>
            <Tooltip title={t('consultation.availability.schedule.copyToAll')}>
              <IconButton size="small" aria-label={t('consultation.availability.schedule.copyToAll')} onClick={onCopyToAll}>
                <ContentCopyOutlined fontSize="small" />
              </IconButton>
            </Tooltip>
          </Stack>
        )}
      </Box>

      {/* 24h strip: where the day's hours fall. */}
      {value.enabled && !error && <DayStrip ranges={value.ranges} />}
    </Box>
  );
}

function DayStrip({ ranges }: { ranges: TimeRange[] }) {
  return (
    <Box
      aria-hidden
      sx={{
        position: 'relative',
        height: 6,
        mt: 1.25,
        borderRadius: tokens.radiusXs,
        bgcolor: 'surface.line2',
        overflow: 'hidden',
      }}
    >
      {ranges.map((r, i) => {
        const start = (toMinutes(r.start) / 1440) * 100;
        const width = ((toMinutes(r.end) - toMinutes(r.start)) / 1440) * 100;
        return (
          <Box
            key={i}
            sx={{
              position: 'absolute',
              top: 0,
              bottom: 0,
              // Physical `left`: the RTL plugin mirrors it, so the day runs
              // from the start edge in both languages.
              left: `${start}%`,
              width: `${width}%`,
              borderRadius: tokens.radiusXs,
              bgcolor: 'primary.main',
            }}
          />
        );
      })}
    </Box>
  );
}
