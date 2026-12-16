import { Alert, Box } from '@mui/material';
import type { Theme } from '@mui/material/styles';
import { useTranslation } from 'react-i18next';
import { StatusBadge, type IndicatorShape } from '@/shared/components/StatusBadge';
import type { StatusTone } from '@/shared/types/common';
import { numericSx, tokens } from '@/shared/theme/theme';
import type { AdmissionRequestStatus, AdmissionStatus, BedStatus, EarlyWarningBand } from '../api/inpatientApi';

/**
 * Bed states, double-coded: a shape (dot / diamond / ring / square), a fill
 * and an always-visible status word. Every colour is a theme palette path,
 * so the board follows the white and blue themes.
 */
export interface BedStateStyle {
  tone: StatusTone;
  shape: IndicatorShape;
  /** Cell fill on the board ('background.paper' = plain white cell). */
  fill: string;
  /** Hover fill of the cell. */
  hover: string;
  /** Colour of the status word. */
  text: string;
  /** Weight of the status word: free / attention states read stronger. */
  strong: boolean;
}

export const BED_STATE: Record<BedStatus, BedStateStyle> = {
  Occupied: { tone: 'info', shape: 'dot', fill: 'background.paper', hover: 'surface.rowHover', text: 'text.secondary', strong: false },
  Available: { tone: 'success', shape: 'dot', fill: 'status.okFill', hover: 'status.okTint', text: 'status.ok', strong: true },
  Cleaning: { tone: 'warning', shape: 'diamond', fill: 'status.warnFill', hover: 'status.warnTint', text: 'status.warn', strong: true },
  Reserved: { tone: 'info', shape: 'ring', fill: 'status.reservedFill', hover: 'surface.selectedHover', text: 'primary.main', strong: true },
  OutOfService: { tone: 'neutral', shape: 'square', fill: 'status.offFill', hover: 'status.offFill', text: 'text.primary', strong: true },
};

/** The grey diagonal hatch of an out-of-service bed (a pattern, not a decorative gradient). */
export const offServiceHatch = (theme: Theme, stripe = 1.5, gap = 6) => {
  // Optional chaining: the bare MUI theme used in tests has no custom palette.
  const base = theme.palette.status?.offFill ?? theme.palette.action.hover;
  const line = theme.palette.status?.offHatch ?? theme.palette.divider;
  return `repeating-linear-gradient(135deg, ${base} 0 ${gap}px, ${line} ${gap}px ${gap + stripe}px)`;
};

const ADMISSION_TONE: Record<AdmissionStatus, StatusTone> = { Admitted: 'info', DischargeOrdered: 'warning', Discharged: 'success', Cancelled: 'neutral' };
const ADMISSION_SHAPE: Record<AdmissionStatus, IndicatorShape> = { Admitted: 'dot', DischargeOrdered: 'diamond', Discharged: 'dot', Cancelled: 'square' };
const REQUEST_TONE: Record<AdmissionRequestStatus, StatusTone> = { Pending: 'warning', BedReserved: 'info', Admitted: 'success', Cancelled: 'neutral', Expired: 'neutral' };
const REQUEST_SHAPE: Record<AdmissionRequestStatus, IndicatorShape> = { Pending: 'diamond', BedReserved: 'ring', Admitted: 'dot', Cancelled: 'square', Expired: 'square' };

export function AdmissionStatusBadge({ status }: { status: AdmissionStatus }) {
  const { t } = useTranslation();
  return (
    <StatusBadge
      tone={ADMISSION_TONE[status] ?? 'neutral'}
      indicator={ADMISSION_SHAPE[status] ?? 'dot'}
      label={t(`inpatient.admissionStatus.${status}`, { defaultValue: status })}
    />
  );
}

export function RequestStatusBadge({ status }: { status: AdmissionRequestStatus }) {
  const { t } = useTranslation();
  return (
    <StatusBadge
      tone={REQUEST_TONE[status] ?? 'neutral'}
      indicator={REQUEST_SHAPE[status] ?? 'dot'}
      label={t(`inpatient.requestStatus.${status}`, { defaultValue: status })}
    />
  );
}

/** NEWS2 bands in order; the number of filled segments is the band's position (1–4). */
const BANDS: readonly EarlyWarningBand[] = ['Low', 'LowMedium', 'Medium', 'High'];
const BAND_TOKENS: Record<EarlyWarningBand, { text: string; tint: string; line: string; mark: string }> = {
  Low: { text: 'status.ok', tint: 'status.okTint', line: 'status.okTintLine', mark: 'status.ok' },
  LowMedium: { text: 'status.warn', tint: 'status.warnTint', line: 'status.warnLine', mark: 'status.warnDot' },
  Medium: { text: 'status.warn', tint: 'status.warnTint', line: 'status.warnLine', mark: 'status.warnDot' },
  // The server's High band is the only red on the chart.
  High: { text: 'status.alarm', tint: 'status.alarmTint', line: 'status.alarmLine', mark: 'status.alarmSolid' },
};

/** Four segments, one per server band; the filled ones show how far up the scale this band is. */
export function BandSegments({ band, size = 'sm' }: { band: EarlyWarningBand; size?: 'sm' | 'md' }) {
  const filled = BANDS.indexOf(band) + 1;
  const mark = BAND_TOKENS[band]?.mark ?? 'text.disabled';
  const w = size === 'md' ? 7 : 5;
  const h = size === 'md' ? 16 : 12;
  return (
    <Box component="span" aria-hidden sx={{ display: 'inline-flex', gap: '2px', alignItems: 'center', flexShrink: 0 }}>
      {BANDS.map((b, i) => (
        <Box key={b} component="span" sx={{ width: w, height: h, borderRadius: '1px', bgcolor: i < filled ? mark : 'surface.line2' }} />
      ))}
    </Box>
  );
}

/**
 * NEWS2 result: a score box, the four band segments and the band word.
 * Only server-scored data: band and score come from the vitals record.
 */
export function BandBadge({ band, score }: { band: EarlyWarningBand; score?: number | null }) {
  const { t } = useTranslation();
  const tk = BAND_TOKENS[band] ?? BAND_TOKENS.Low;
  const word = t(`inpatient.band.${band}`, { defaultValue: band });
  const hasScore = score !== null && score !== undefined;
  return (
    <Box
      component="span"
      role="img"
      aria-label={hasScore ? t('uiInpatient.vitals.bandAria', { score, band: word }) : word}
      sx={{ display: 'inline-flex', alignItems: 'center', gap: '8px', whiteSpace: 'nowrap', verticalAlign: 'middle' }}
    >
      {hasScore && (
        <Box
          component="span"
          sx={{
            ...numericSx,
            display: 'inline-flex',
            alignItems: 'center',
            justifyContent: 'center',
            minWidth: 22,
            height: 22,
            px: '5px',
            borderRadius: tokens.radiusSm,
            border: '1px solid',
            borderColor: tk.line,
            bgcolor: tk.tint,
            color: tk.text,
            fontSize: 12.5,
            fontWeight: 600,
          }}
        >
          {score}
        </Box>
      )}
      <BandSegments band={band} />
      <Box component="span" sx={{ fontSize: 12.5, fontWeight: 600, color: tk.text }}>
        {word}
      </Box>
    </Box>
  );
}

/** Inpatient error codes → messages (shared codes fall through to apiErrorMessage). */
export const INPATIENT_ERRORS: Record<string, string> = Object.fromEntries(
  [
    'BED_NOT_AVAILABLE', 'WARD_GENDER_MISMATCH', 'ELECTIVE_DEPOSIT_REQUIRED', 'PATIENT_ALREADY_ADMITTED',
    'ADMISSION_CANCEL_NOT_ALLOWED', 'ADMISSION_NOT_OPEN', 'INVALID_STATUS_TRANSITION', 'TRANSFER_NOT_ALLOWED',
    'ADMISSION_SOURCE_INVALID', 'DEPOSIT_REFUND_NOT_ALLOWED', 'DEPOSIT_REFUND_EXCEEDS_BALANCE', 'DEPOSIT_REFUND_UNPAID_CHARGES',
    'BED_IN_USE', 'NURSE_NOT_ELIGIBLE', 'DOCTOR_NOT_FOUND', 'PATIENT_NOT_FOUND', 'DOSE_NOT_SCHEDULED', 'WITNESS_REQUIRED',
    'DOSE_ALREADY_GIVEN', 'PRN_INTERVAL_NOT_REACHED', 'PRN_MAX_DOSES_REACHED', 'MEDICATION_ORDER_NOT_ACTIVE',
    'ALERT_ALREADY_ACKNOWLEDGED', 'SAFETY_FLAG_ALREADY_REVIEWED', 'HANDOVER_ALREADY_ACKNOWLEDGED', 'DUPLICATE_RESOURCE',
    'ROOM_TYPE_NOT_FOUND', 'WARD_NOT_FOUND', 'BRANCH_NOT_FOUND', 'FORBIDDEN', 'INVALID_AMOUNT', 'DISCHARGE_SUMMARY_NOT_FOUND',
  ].map((c) => [c, `inpatient.errors.${c}`]),
);

/** Shown at the top of every inpatient page while the subscription is ReadOnly. */
export function ReadOnlyNotice({ show }: { show: boolean }) {
  const { t } = useTranslation();
  if (!show) return null;
  return (
    <Alert severity="warning" variant="outlined" sx={{ mb: 2, borderRadius: tokens.radius }}>
      {t('inpatient.common.readOnly')}
    </Alert>
  );
}

/** The inpatient pages are branch-scoped: without a session branch there is nothing to show. */
export function NoBranchNotice() {
  const { t } = useTranslation();
  return (
    <Alert severity="info" variant="outlined" sx={{ borderRadius: tokens.radius }}>
      {t('inpatient.common.noBranch')}
    </Alert>
  );
}

/** "YYYY-MM-DD" for a date input, from an ISO timestamp or Date. */
export const toDateInput = (d: Date = new Date()): string => {
  const p = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`;
};

/** Local "YYYY-MM-DDTHH:mm" for a datetime-local input. */
export const toDateTimeInput = (d: Date = new Date()): string => `${toDateInput(d)}T${String(d.getHours()).padStart(2, '0')}:${String(d.getMinutes()).padStart(2, '0')}`;

/** datetime-local value → ISO UTC (null when blank). */
export const fromDateTimeInput = (v: string): string | null => (v ? new Date(v).toISOString() : null);

/** Number from a text input, or null when blank / not a number. */
export const numOrNull = (v: string): number | null => {
  if (v.trim() === '') return null;
  const n = Number(v);
  return Number.isFinite(n) ? n : null;
};

/** Local time "HH:mm" (Western digits, as everywhere else in the app). */
export const formatTime = (iso: string | null | undefined, language: 'ar' | 'en'): string => {
  if (!iso) return '—';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '—';
  return new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG-u-nu-latn' : 'en-GB', { hour: '2-digit', minute: '2-digit', hour12: false }).format(d);
};

/** Local calendar day key "YYYY-MM-DD" of a timestamp (for grouping rows by day). */
export const localDayKey = (iso: string): string => toDateInput(new Date(iso));

/** A human day heading: "Saturday 12 December 2026" with "today" / "yesterday" where it applies. */
export const formatDayHeading = (iso: string, language: 'ar' | 'en', t: (k: string) => string): string => {
  const d = new Date(iso);
  const label = new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG-u-nu-latn' : 'en-GB', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }).format(d);
  const today = toDateInput();
  const yesterday = toDateInput(new Date(Date.now() - 86_400_000));
  const key = toDateInput(d);
  if (key === today) return `${label}${language === 'ar' ? '، ' : ', '}${t('uiInpatient.common.today')}`;
  if (key === yesterday) return `${label}${language === 'ar' ? '، ' : ', '}${t('uiInpatient.common.yesterday')}`;
  return label;
};

export const ICD10 = /^[A-Za-z][0-9][0-9A-Za-z](\.[0-9A-Za-z]{1,4})?$/;
export const CODE_PATTERN = /^[A-Za-z0-9][A-Za-z0-9_.-]{0,49}$/;
