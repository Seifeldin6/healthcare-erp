import { FormDialogHeader, FormDialogNote, FormSectionRow } from '@/shared/components/FormDialogParts';
import EventNoteOutlined from '@mui/icons-material/EventNoteOutlined';
import { useEffect, useMemo, useRef, useState } from 'react';
import { Controller, useFieldArray, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslation } from 'react-i18next';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import type { TFunction } from 'i18next';
import { z } from 'zod';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  FormControl,
  FormHelperText,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '@/shared/api/errors';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { FilterBar } from '@/shared/components/FilterBar';
import { PageHeader } from '@/shared/components/PageHeader';
import { numericSx } from '@/shared/theme/theme';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { useToast } from '@/shared/components/toastContext';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatFee, shortId } from '@/shared/utils/format';
import { useTenantStaff } from '@/features/admin/hooks/useTenantStaff';
import type { TenantStaffResponse } from '@/features/admin/api/tenantStaffApi';
import {
  directoryApi,
  hospitalBookingsKeys,
} from '../api/directoryApi';
import { fetchAllBookings } from './BookingsPage';
import { firstTenantHospital, tenantHospitals } from '../api/hospitalScope';
/** Fixed slot defaults for a doctor, when known. The backend keeps no per-doctor profile, so none is passed today. */
type SlotDefaults = { departmentName: string | null; specialty: string | null; consultationFee: number };
import { doctorsFromSlots } from './BookingsPage';
import type {
  BookingListQuery,
  BookingResponse,
  BookingStatus,
  DepartmentResponse,
  HospitalCenterResponse,
  HospitalSlotStatus,
  ScheduleSlotListQuery,
  ScheduleSlotResponse,
} from '../api/types';
import { useHospitals } from './HospitalsPage';

/**
 * Booked slots stay visible (Adel, 2026-12-09: "خلي المواعيد بس مثل
 * الي اتاخد اكتب تم الحجز"): GET /schedules/slots returns Available
 * slots only, so a slot that gets booked vanishes from this list.
 * The page therefore merges the already-scoped bookings into the
 * rows — every ACTIVE booking (Confirmed / CheckedIn) renders as a
 * slot row for its time range, marked "تم الحجز". Cancelled and
 * NoShow bookings are excluded: both release the slot server-side
 * (BookingEndpoints.cs: TransitionBookingStatusAsync calls
 * slot.Release() for NoShow/Cancelled, and CancelBooking sets it
 * Available), so the freed slot reappears as an Available row —
 * rendering the booking too would duplicate it. Completed bookings
 * are excluded as well (a completed visit is in the past), and
 * PendingPayment holds are transient (≤30 min): the slot returns to
 * Available when the hold lapses, or the booking becomes Confirmed
 * and renders here. `InProgress` is never set by any endpoint.
 */
export const ACTIVE_BOOKED_STATUSES: readonly BookingStatus[] = ['Confirmed', 'CheckedIn'];

/**
 * One merged table row: a real Available slot, or a booked row built
 * from an active booking. The booked row reuses the slot shape so
 * the table, sorting and the create dialog's overlap pre-check all
 * work unchanged; `bookedBooking` marks it read-only (no delete).
 * The row id is prefixed so it can never collide with a real slot
 * id. Fee comes from `paidAmount` — the only money field on a
 * booking (for a slot-path walk-in it is the submitted fee).
 */
export type SlotRow = ScheduleSlotResponse & { bookedBooking?: BookingResponse };

export function bookedSlotRow(booking: BookingResponse): SlotRow {
  return {
    id: `booked-${booking.id}`,
    hospitalCenterId: booking.hospitalCenterId,
    departmentId: booking.departmentId,
    doctorUserId: booking.doctorUserId,
    doctorName: booking.doctorName,
    specialty: booking.specialty,
    startAtUtc: booking.scheduledStartUtc,
    endAtUtc: booking.scheduledEndUtc,
    consultationFee: booking.paidAmount,
    status: 'Booked',
    heldUntilUtc: null,
    bookedBooking: booking,
  };
}

/**
 * Active bookings → booked rows, applying the filters the bookings
 * endpoint cannot (GET /bookings takes no departmentId/specialty).
 * Department is an exact id match; specialty is the same exact
 * case-insensitive match the slots endpoint applies server-side.
 */
export function toBookedRows(
  bookings: readonly BookingResponse[],
  departmentId: string,
  specialty: string,
): SlotRow[] {
  return bookings
    .filter((b) => ACTIVE_BOOKED_STATUSES.includes(b.status))
    .filter((b) => departmentId === '' || b.departmentId === departmentId)
    .filter(
      (b) =>
        specialty === '' || b.specialty.toLowerCase() === specialty.toLowerCase(),
    )
    .map(bookedSlotRow);
}

const PAGE_SIZE = 20;

/** Egypt is the product's market — times are entered and shown in Cairo, posted as UTC (spec §1). */
const EGYPT_TIME_ZONE = 'Africa/Cairo';

/**
 * Cairo wall time → UTC. Same algorithm as `wallTimeToUtc` in
 * `features/consultation/utils/slots.ts` (Intl offset, two passes so
 * it converges across a DST transition) — copied here so this page
 * does not pull the consultation WeeklySchedule component in.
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
  const hour = get('hour') === 24 ? 0 : get('hour');
  const asUtc = Date.UTC(get('year'), get('month') - 1, get('day'), hour, get('minute'), get('second'));
  return asUtc - date.getTime();
}

export function cairoWallToUtc(
  year: number,
  month: number,
  day: number,
  hour: number,
  minute: number,
): Date {
  const wallAsUtc = Date.UTC(year, month - 1, day, hour, minute);
  let utcMs = wallAsUtc - timeZoneOffsetMs(EGYPT_TIME_ZONE, new Date(wallAsUtc));
  utcMs = wallAsUtc - timeZoneOffsetMs(EGYPT_TIME_ZONE, new Date(utcMs));
  return new Date(utcMs);
}

/** A `datetime-local` value ('YYYY-MM-DDTHH:mm') read as Cairo wall time. */
function parseDateTimeLocal(value: string): Date | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})/.exec(value);
  if (!match) return null;
  const [, y, mo, d, h, mi] = match;
  return cairoWallToUtc(Number(y), Number(mo), Number(d), Number(h), Number(mi));
}

/** A `date` input value as the start of that Cairo day, in UTC. */
function cairoDayStartToUtc(date: string): string {
  const [y, mo, d] = date.split('-').map(Number);
  return cairoWallToUtc(y ?? 1970, mo ?? 1, d ?? 1, 0, 0).toISOString();
}

/** A `date` input value as the end of that Cairo day (23:59), in UTC. */
function cairoDayEndToUtc(date: string): string {
  const [y, mo, d] = date.split('-').map(Number);
  return cairoWallToUtc(y ?? 1970, mo ?? 1, d ?? 1, 23, 59).toISOString();
}

/** Today's date ('YYYY-MM-DD') in Cairo — the batch form's default day. */
function todayCairoDate(): string {
  return new Date().toLocaleDateString('en-CA', { timeZone: EGYPT_TIME_ZONE });
}

/**
 * UI-only create gate for Reception (Adel, 2026-12-09: she sees
 * the doctors' slots but never creates them — creating slots is the
 * Doctor's/TenantAdmin's job). Delete was opened to her the same day
 * (Adel: "والاستقبال يمسح عادي") — the backend DELETE already allows
 * her via HospitalFrontDesk; the UI was the only thing hiding it.
 * Neither gate is server-enforced — if Adel later wants it
 * server-locked, that is a backend change.
 */
// The doctor publishes his OWN availability (his name, specialty, department and fee come
// from the profile his tenant admin wrote — the server ignores anything typed here).
// Reception only reads availability and books it; she can no longer create or delete slots.
const SLOT_CREATE_ROLES: readonly string[] = ['Doctor'];
const SLOT_DELETE_ROLES: readonly string[] = ['SuperAdmin', 'TenantAdmin', 'Doctor'];

/**
 * Live updates for the Doctor (Adel, 2026-12-09: Reception's changes
 * must show up on the Doctor's already-open pages without a manual
 * refresh). Only the Doctor's lists refetch on this interval —
 * Reception makes the change herself, and TenantAdmin/SuperAdmin are
 * not part of the live loop.
 */
const DOCTOR_LIVE_REFETCH_MS = 30_000;

const slotStatusKey: Record<HospitalSlotStatus, string> = {
  Available: 'hospitalBookings.slots.status.Available',
  Held: 'hospitalBookings.slots.status.Held',
  Booked: 'hospitalBookings.slots.status.Booked',
  Blocked: 'hospitalBookings.slots.status.Blocked',
};

/** Same error mapping as the directory page (see HospitalsPage). */
function directoryErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.code === 'VALIDATION_ERROR') return 'hospitalBookings.errors.validation';
    if (e.code === 'SLOT_OVERLAP') return 'hospitalBookings.slots.errors.overlap';
    if (e.code === 'SUBSCRIPTION_INACTIVE')
      return 'hospitalBookings.slots.errors.subscriptionInactive';
    if (e.code === 'INVALID_AMOUNT') return 'hospitalBookings.slots.errors.invalidAmount';
    if (e.code === 'DOCTOR_PROFILE_MISSING') return 'hospitalBookings.slots.errors.doctorProfileMissing';
    if (e.code === 'DOCTOR_NOT_IN_DEPARTMENT') return 'hospitalBookings.slots.errors.doctorNotInDepartment';
    if (e.code === 'INVALID_STATUS_TRANSITION')
      return 'hospitalBookings.slots.errors.slotBooked';
    if (e.status === 403) return 'hospitalBookings.errors.forbidden';
    if (e.status === 404) return 'hospitalBookings.errors.notFound';
  }
  return null;
}

const FETCH_ALL_PAGE_SIZE = 100;

/**
 * Fetch-all-pages for one hospital — the per-hospital leg of the
 * "all my hospitals" merge (the BookingsPage precedent: the slots
 * endpoint takes a single hospitalCenterId, so there is no
 * server-side "all my hospitals"). The caller merges the legs and
 * re-applies the server order (startAtUtc asc) client-side.
 */
export async function fetchAllSlots(
  query: ScheduleSlotListQuery,
): Promise<ScheduleSlotResponse[]> {
  const rows: ScheduleSlotResponse[] = [];
  let pageNumber = 1;
  let totalPages = 1;
  let totalCount = 0;
  do {
    const page = await directoryApi.listSlots({
      ...query,
      pageNumber,
      pageSize: FETCH_ALL_PAGE_SIZE,
    });
    rows.push(...(page.items ?? []));
    totalPages = page.totalPages;
    totalCount = page.totalCount;
    pageNumber += 1;
  } while (pageNumber <= totalPages && rows.length < totalCount);
  return rows;
}

/**
 * DELETE /schedules/slots/{id} — soft delete. Doctor (his own slots),
 * TenantAdmin (his tenant) and SuperAdmin; Reception can no longer delete. 409 INVALID_STATUS_TRANSITION only
 * when the slot is Booked; Available slots delete with 200. The
 * list only ever shows Available slots, so the 409 is a race (the
 * slot was booked between list and delete).
 */
function useDeleteSlot() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: (slotId: string) => directoryApi.deleteSlot(slotId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: hospitalBookingsKeys.all });
      notify(t('hospitalBookings.slots.deleted'));
    },
    onError: (e) => {
      const key = directoryErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}

/**
 * Doctor batch create — "my periods for the day" (Adel, 2026-12-09):
 * the Doctor picks one day and his FREE windows for it, the
 * appointment length and the gap between bookings (both his choice;
 * 30/30 are only the prefilled defaults), and optionally repeats
 * the same weekday for up to 8 weeks. The React generates the slots
 * client-side — appointment, gap, appointment… inside each window —
 * and previews them before saving; one POST /schedules/slots per
 * slot, one fee for the whole batch. His name and specialty are
 * fixed, not typed: the name is prefilled from his existing slots
 * (the only name the session can know — login/JWT carry no display
 * name and the staff list is TenantAdmin-only) and the field is
 * disabled; with no slots yet there is no name to prefill and the
 * field stays editable. The specialty always comes from the picked
 * department and is disabled. No backend change: one slot per call,
 * no slotDurationMinutes splitting. A partial failure keeps the
 * failed slots in the preview (with their errors) and drops the
 * created ones — the created slots are already in the list behind
 * the dialog. Before any POST, the generated slots are checked
 * against his visible slots — an overlapping one is blocked with
 * its time named, never posted.
 */
interface FreeWindow {
  startTime: string;
  endTime: string;
}

interface BatchCreateFormValues {
  hospitalCenterId: string;
  departmentName: string;
  doctorUserId: string;
  doctorName: string;
  specialty: string;
  consultationFee: number;
  dayLocal: string;
  windows: FreeWindow[];
  appointmentMinutes: number;
  gapMinutes: number;
  repeatWeeks: number;
}

/** A UTC instant as Cairo wall-clock "HH:MM" (24-hour). */
function formatCairoTime(iso: string): string {
  return new Date(iso).toLocaleTimeString('en-GB', {
    timeZone: EGYPT_TIME_ZONE,
    hour: '2-digit',
    minute: '2-digit',
    hour12: false,
  });
}

/** A 'YYYY-MM-DD' date plus N calendar days, as 'YYYY-MM-DD'. */
function addDaysLocal(date: string, days: number): string {
  const [y, m, d] = date.split('-').map(Number);
  const shifted = new Date(Date.UTC(y ?? 1970, (m ?? 1) - 1, (d ?? 1) + days));
  return shifted.toISOString().slice(0, 10);
}

interface GeneratedSlot {
  startAtUtc: string;
  endAtUtc: string;
  /** Cairo "HH:MM" labels for the preview. */
  startLabel: string;
  endLabel: string;
}

/**
 * Client-side slot generation (Adel, 2026-12-09): inside each free
 * window, appointment, gap, appointment, gap… — a trailing piece
 * that cannot fit a full appointment is dropped, never a short
 * slot. `weeks` repeats the same weekday and times for the
 * following weeks (calendar days in Cairo, not +7×24h — Egypt
 * observes DST, so a raw ms shift would move the wall time). The
 * backend's slotDurationMinutes bulk-split is NOT used: it splits a
 * range into EQUAL CONSECUTIVE chunks with no gap parameter, so it
 * cannot express a gap.
 */
function generateSlots(
  dayLocal: string,
  windows: FreeWindow[],
  appointmentMinutes: number,
  gapMinutes: number,
  weeks: number,
): GeneratedSlot[] {
  const out: GeneratedSlot[] = [];
  const apptMs = appointmentMinutes * 60_000;
  const gapMs = gapMinutes * 60_000;
  for (let w = 0; w < weeks; w++) {
    const day = addDaysLocal(dayLocal, w * 7);
    for (const win of windows) {
      const start = parseDateTimeLocal(`${day}T${win.startTime}`);
      const end = parseDateTimeLocal(`${day}T${win.endTime}`);
      if (!start || !end) continue;
      let cursor = start.getTime();
      const endMs = end.getTime();
      while (cursor + apptMs <= endMs) {
        const s = new Date(cursor);
        const e = new Date(cursor + apptMs);
        out.push({
          startAtUtc: s.toISOString(),
          endAtUtc: e.toISOString(),
          startLabel: formatCairoTime(s.toISOString()),
          endLabel: formatCairoTime(e.toISOString()),
        });
        cursor += apptMs + gapMs;
      }
    }
  }
  return out;
}

/**
 * Client-side overlap pre-check (Adel, 2026-12-09): compare a
 * candidate range against the page's currently loaded (visible)
 * slots for the same doctor. Returns the first conflicting slot, or
 * null. Honest limit: it only catches overlaps with visible future
 * Available slots — past/booked overlaps still surface as the
 * backend 409, which stays as the fallback.
 */
function findOverlappingSlot(
  existing: ScheduleSlotResponse[],
  doctorUserId: string,
  startMs: number,
  endMs: number,
): ScheduleSlotResponse | null {
  return (
    existing.find((s) => {
      if (s.doctorUserId !== doctorUserId) return false;
      const sStart = new Date(s.startAtUtc).getTime();
      const sEnd = new Date(s.endAtUtc).getTime();
      return startMs < sEnd && endMs > sStart;
    }) ?? null
  );
}

function batchCreateFormSchema(t: TFunction) {
  return z
    .object({
      hospitalCenterId: z.string().min(1, t('hospitalBookings.slots.validation.required')),
      departmentName: z.string().trim().min(1, t('hospitalBookings.slots.validation.required')),
      doctorUserId: z.string().min(1, t('hospitalBookings.slots.validation.required')),
      doctorName: z.string().trim().min(1, t('hospitalBookings.slots.validation.required')),
      specialty: z.string().trim().min(1, t('hospitalBookings.slots.validation.required')),
      consultationFee: z
        .number({ error: t('hospitalBookings.slots.validation.required') })
        .min(0, t('hospitalBookings.slots.validation.feeNegative')),
      dayLocal: z.string().min(1, t('hospitalBookings.slots.validation.required')),
      windows: z
        .array(
          z.object({
            startTime: z.string().min(1, t('hospitalBookings.slots.validation.required')),
            endTime: z.string().min(1, t('hospitalBookings.slots.validation.required')),
          }),
        )
        .min(1),
      // The examination length is the Doctor's own choice (Adel,
      // 2026-12-09) — 30 is only the prefilled default, never a
      // hardcoded duration. The backend accepts 5–480 minutes.
      appointmentMinutes: z
        .number({ error: t('hospitalBookings.slots.validation.required') })
        .int(t('hospitalBookings.slots.validation.wholeMinutes'))
        .min(5, t('hospitalBookings.slots.validation.appointmentRange'))
        .max(480, t('hospitalBookings.slots.validation.appointmentRange')),
      gapMinutes: z
        .number({ error: t('hospitalBookings.slots.validation.required') })
        .int(t('hospitalBookings.slots.validation.wholeMinutes'))
        .min(0, t('hospitalBookings.slots.validation.gapNegative')),
      repeatWeeks: z
        .number({ error: t('hospitalBookings.slots.validation.required') })
        .int(t('hospitalBookings.slots.validation.wholeMinutes'))
        .min(1, t('hospitalBookings.slots.validation.repeatRange'))
        .max(8, t('hospitalBookings.slots.validation.repeatRange')),
    })
    .superRefine((v, ctx) => {
      v.windows.forEach((w, i) => {
        const start = parseDateTimeLocal(`${v.dayLocal}T${w.startTime}`);
        const end = parseDateTimeLocal(`${v.dayLocal}T${w.endTime}`);
        if (start && end && end.getTime() <= start.getTime()) {
          ctx.addIssue({
            code: 'custom',
            message: t('hospitalBookings.slots.validation.endAfterStart'),
            path: ['windows', i, 'endTime'],
          });
        }
        if (start && start.getTime() <= Date.now()) {
          ctx.addIssue({
            code: 'custom',
            message: t('hospitalBookings.slots.validation.startFuture'),
            path: ['windows', i, 'startTime'],
          });
        }
        // The window must fit at least one full appointment — a
        // trailing piece that cannot fit is dropped, but a window
        // shorter than one appointment generates nothing. (Only
        // when end > start, so a reversed window reports just the
        // end-after-start error.)
        if (
          start &&
          end &&
          end.getTime() > start.getTime() &&
          end.getTime() - start.getTime() < v.appointmentMinutes * 60_000
        ) {
          ctx.addIssue({
            code: 'custom',
            message: t('hospitalBookings.slots.validation.windowShort'),
            path: ['windows', i, 'endTime'],
          });
        }
      });
    });
}

function DoctorBatchCreateDialog({
  open,
  onClose,
  doctorNamePrefill,
  hospitalPrefill,
  existingSlots,
  profile,
}: {
  open: boolean;
  onClose: () => void;
  doctorNamePrefill: string | null;
  hospitalPrefill: string | null;
  existingSlots: ScheduleSlotResponse[];
  /** His hospital profile (written by his tenant admin). When present, identity, department,
   *  specialty and fee are locked to it. Null only for an old account with no profile. */
  profile: SlotDefaults | null;
}) {
  const { t } = useTranslation();
  const sessionUserId = useAuthStore((s) => s.user?.id);
  const tenantId = useAuthStore((s) => s.user?.tenantId);
  const hospitals = useHospitals();
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const [submitting, setSubmitting] = useState(false);
  // Errors from the last POST attempt, keyed by the generated
  // slot's startAtUtc — shown under that slot in the preview.
  const [slotErrors, setSlotErrors] = useState<Record<string, string>>({});
  // Slots blocked by the client-side overlap pre-check (never
  // posted) — shown in the error alert and under their preview row.
  const [precheckConflicts, setPrecheckConflicts] = useState<
    { startAtUtc: string; message: string }[]
  >([]);
  // Starts (ISO) already created in this dialog session — they
  // leave the preview and are never posted again on retry.
  const [completedStarts, setCompletedStarts] = useState<string[]>([]);
  const [lastBatch, setLastBatch] = useState<{ succeeded: number; failed: number } | null>(null);
  const wasOpenRef = useRef(false);

  // Fixed name: prefilled from his slots; editable only when there
  // is no name to prefill (no slots yet).
  const doctorNameFixed = doctorNamePrefill !== null && doctorNamePrefill.trim() !== '';
  // Fixed hospital (§20.4): the TenantAdmin who added him defined
  // it, and every one of his slots carries it — so with slots the
  // hospital field is locked to his slots' hospital, no dropdown.
  // With no slots yet there is nothing to lock to and the dropdown
  // stays (his first slot defines it).
  const hospitalFixed = hospitalPrefill !== null && hospitalPrefill.trim() !== '';
  // With a profile everything about him is fixed by his tenant admin.
  const profileLocked = profile !== null;
  const initialValues = (): BatchCreateFormValues => ({
    hospitalCenterId: hospitalPrefill ?? '',
    departmentName: profile?.departmentName ?? '',
    doctorUserId: sessionUserId ?? '',
    doctorName: doctorNamePrefill ?? '',
    specialty: profile?.specialty ?? '',
    consultationFee: profile?.consultationFee ?? 0,
    dayLocal: todayCairoDate(),
    windows: [{ startTime: '', endTime: '' }],
    appointmentMinutes: 30,
    gapMinutes: 30,
    repeatWeeks: 1,
  });

  const {
    register,
    control,
    handleSubmit,
    reset,
    setValue,
    setError,
    clearErrors,
    watch,
    formState: { errors },
  } = useForm<BatchCreateFormValues>({
    resolver: zodResolver(batchCreateFormSchema(t)),
    defaultValues: initialValues(),
  });
  const {
    fields: windowFields,
    append,
    remove,
  } = useFieldArray({ control, name: 'windows' });

  const selectedHospitalId = watch('hospitalCenterId');
  const hospitalList = hospitals.data?.items ?? [];
  // A Doctor creates slots only at his own tenant's hospitals —
  // GET /hospital-bookings/hospitals has no server-side tenant filter.
  const dialogHospitalList = tenantHospitals(hospitalList, tenantId);
  const selectedHospital = dialogHospitalList.find((h) => h.id === selectedHospitalId) ?? null;
  const departments: DepartmentResponse[] = selectedHospital?.departments ?? [];
  // Department and specialty are picked from what the hospital's
  // tenant admin defined (Hospitals page) — never typed. A locked
  // profile value outside the list is kept so it still shows.
  const activeDepartments = departments.filter((d) => d.isActive);
  const withCurrent = (list: string[], current: string) =>
    current && !list.includes(current) ? [current, ...list] : list;
  const departmentOptions = withCurrent(
    [...new Set(activeDepartments.map((d) => d.name))],
    watch('departmentName'),
  );
  const specialtyOptions = withCurrent(
    [...new Set(activeDepartments.map((d) => d.specialty).filter(Boolean))],
    watch('specialty'),
  );

  // Fresh batch on every open (the day defaults to today in Cairo;
  // the name/id are what get posted). Only on the closed → open
  // transition — a slots refetch while the dialog is open must not
  // wipe what the Doctor already entered.
  useEffect(() => {
    if (open && !wasOpenRef.current) {
      reset(initialValues());
      setSlotErrors({});
      setPrecheckConflicts([]);
      setCompletedStarts([]);
      setLastBatch(null);
    }
    wasOpenRef.current = open;
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, sessionUserId, doctorNamePrefill, hospitalPrefill, profile, reset]);

  // The live preview of the slots to be created (first week only —
  // the repeat adds the same weekday in the following weeks).
  // Computed inline on every render, not memoized: `watch('windows')`
  // keeps its array reference when a window time is edited in place,
  // so a useMemo keyed on it would go stale and show an old preview.
  const dayLocal = watch('dayLocal');
  const windows = watch('windows');
  const appointmentMinutes = watch('appointmentMinutes');
  const gapMinutes = watch('gapMinutes');
  const repeatWeeks = watch('repeatWeeks');
  const previewSlots = generateSlots(dayLocal, windows, appointmentMinutes, gapMinutes, 1).filter(
    (s) => !completedStarts.includes(s.startAtUtc),
  );

  // Editing the schedule clears the previous attempt's errors —
  // they name slots that may no longer be generated. The windows
  // key is serialized for the same in-place-mutation reason.
  const windowsKey = windows.map((w) => `${w.startTime}-${w.endTime}`).join('|');
  useEffect(() => {
    setSlotErrors({});
    setPrecheckConflicts([]);
  }, [dayLocal, windowsKey, appointmentMinutes, gapMinutes, repeatWeeks]);

  const handleClose = () => {
    setSlotErrors({});
    setPrecheckConflicts([]);
    setCompletedStarts([]);
    setLastBatch(null);
    onClose();
  };

  const appendWindowRow = () => {
    append({ startTime: '', endTime: '' });
  };

  const removeWindowRow = (index: number) => {
    remove(index);
  };

  const onSubmit = async (values: BatchCreateFormValues) => {
    // The Doctor types the department name as free text (Adel,
    // 2026-12-09) — it must name a real department in this hospital:
    // DepartmentId is required on a slot (backend
    // PractitionerScheduleSlotConfiguration), so a name that matches
    // nothing is blocked here with an inline error, never posted.
    const department = departments.find(
      (d) => d.name.trim().toLowerCase() === values.departmentName.trim().toLowerCase(),
    );
    if (!department) {
      setError('departmentName', { message: t('hospitalBookings.slots.departmentNotFound') });
      return;
    }

    // The slots to create: the generated slots for all weeks, minus
    // the ones already created in this dialog session.
    const candidates = generateSlots(
      values.dayLocal,
      values.windows,
      values.appointmentMinutes,
      values.gapMinutes,
      values.repeatWeeks,
    ).filter((s) => !completedStarts.includes(s.startAtUtc));

    // Client-side overlap pre-check: a generated slot that overlaps
    // one of his visible slots is blocked and never posted. The
    // backend 409 stays as the fallback for invisible (past/booked
    // or not-loaded) overlaps.
    const conflicts = candidates
      .map((s) => {
        const clash = findOverlappingSlot(
          existingSlots,
          values.doctorUserId,
          new Date(s.startAtUtc).getTime(),
          new Date(s.endAtUtc).getTime(),
        );
        return clash
          ? {
              startAtUtc: s.startAtUtc,
              message: t('hospitalBookings.slots.overlapPrecheckMine', {
                start: formatCairoTime(clash.startAtUtc),
                end: formatCairoTime(clash.endAtUtc),
              }),
            }
          : null;
      })
      .filter((c): c is { startAtUtc: string; message: string } => c !== null);
    if (conflicts.length > 0) {
      setSlotErrors(Object.fromEntries(conflicts.map((c) => [c.startAtUtc, c.message])));
      setPrecheckConflicts(conflicts);
      return;
    }

    setSubmitting(true);
    setSlotErrors({});
    setPrecheckConflicts([]);
    setLastBatch(null);
    const base = {
      hospitalCenterId: values.hospitalCenterId,
      departmentId: department.id,
      doctorUserId: values.doctorUserId,
      doctorName: values.doctorName.trim(),
      specialty: values.specialty.trim(),
      consultationFee: values.consultationFee,
    };
    const results = await Promise.allSettled(
      candidates.map((s) =>
        directoryApi.createSlot({
          ...base,
          startAtUtc: s.startAtUtc,
          endAtUtc: s.endAtUtc,
        }),
      ),
    );
    const succeeded = candidates.filter((_, i) => results[i]?.status === 'fulfilled');
    const failed = candidates.filter((_, i) => results[i]?.status === 'rejected');
    if (succeeded.length > 0) {
      await queryClient.invalidateQueries({ queryKey: hospitalBookingsKeys.all });
      notify(t('hospitalBookings.slots.created', { count: succeeded.length }));
      setCompletedStarts((prev) => [...prev, ...succeeded.map((s) => s.startAtUtc)]);
    }
    if (failed.length === 0) {
      setSubmitting(false);
      onClose();
      return;
    }
    // Partial failure: the failed slots stay in the preview (with
    // their errors) so the Doctor can fix and retry them; the
    // created ones leave the preview and are never re-posted.
    const remainingErrors: Record<string, string> = {};
    results.forEach((r, i) => {
      if (r.status !== 'rejected') return;
      const key = directoryErrorKey(r.reason);
      remainingErrors[candidates[i]?.startAtUtc ?? ''] = key
        ? t(key)
        : r.reason instanceof Error
          ? r.reason.message
          : t('errors.generic');
    });
    setSlotErrors(remainingErrors);
    setLastBatch({ succeeded: succeeded.length, failed: failed.length });
    setSubmitting(false);
  };

  return (
    <Dialog open={open} onClose={submitting ? undefined : handleClose} fullWidth maxWidth="md">
      <FormDialogHeader
        icon={<EventNoteOutlined />}
        title={t('hospitalBookings.slots.createDialog.titleDoctor')}
        subtitle={t('hospitalBookings.slots.createDialog.timezoneHint', { zone: EGYPT_TIME_ZONE })}
        onClose={submitting ? undefined : handleClose}
      />
      <DialogContent>
        <Stack
          component="form"
          id="create-slot-batch-form"
          noValidate
          onSubmit={(e) => void handleSubmit(onSubmit)(e)}
          sx={{ gap: 0 }}
        >
          {lastBatch && lastBatch.failed > 0 && (
            <Alert severity="warning">
              {t('hospitalBookings.slots.batchPartial', {
                succeeded: lastBatch.succeeded,
                failed: lastBatch.failed,
              })}
            </Alert>
          )}
          {precheckConflicts.length > 0 && (
            <Alert severity="error">
              {precheckConflicts.map((c) => (
                <Typography key={c.startAtUtc} variant="body2">
                  {c.message}
                </Typography>
              ))}
            </Alert>
          )}
          <FormSectionRow first title={t('uiBookings.slotForm.doctorTitle')} hint={t('uiBookings.slotForm.doctorHint')}>
              <Controller
                name="hospitalCenterId"
                control={control}
                render={({ field }) => (
                  <FormControl fullWidth error={Boolean(errors.hospitalCenterId)} sx={{ gridColumn: '1 / -1' }}>
                    <InputLabel id="create-slot-batch-hospital">
                      {t('hospitalBookings.slots.fields.hospital')}
                    </InputLabel>
                    <Select
                      labelId="create-slot-batch-hospital"
                      label={t('hospitalBookings.slots.fields.hospital')}
                      {...field}
                      disabled={hospitalFixed}
                      onChange={(e) => {
                        field.onChange(e);
                        // The typed department belongs to the old
                        // hospital — clear it (and its error) so a
                        // stale name is never resolved against the
                        // new hospital's departments, and so does
                        // the specialty.
                        setValue('departmentName', '');
                        setValue('specialty', '');
                        clearErrors('departmentName');
                      }}
                    >
                      {dialogHospitalList.map((h: HospitalCenterResponse) => (
                        <MenuItem key={h.id} value={h.id}>
                          {h.name}
                        </MenuItem>
                      ))}
                    </Select>
                    {hospitalFixed && (
                      <FormHelperText>{t('hospitalBookings.slots.hospitalLocked')}</FormHelperText>
                    )}
                  </FormControl>
                )}
              />
              <Controller
                name="departmentName"
                control={control}
                render={({ field }) => (
                  <TextField
                    select
                    fullWidth
                    label={t('hospitalBookings.slots.fields.department')}
                    required
                    disabled={!selectedHospital || profileLocked}
                    error={Boolean(errors.departmentName)}
                    helperText={
                      errors.departmentName?.message ??
                      (selectedHospital && departments.length === 0
                        ? t('hospitalBookings.slots.noDepartments')
                        : undefined)
                    }
                    value={field.value}
                    onBlur={field.onBlur}
                    inputRef={field.ref}
                    onChange={(e) => {
                      field.onChange(e.target.value);
                      // A department carries its specialty — fill it in.
                      const dept = departments.find((d) => d.name === e.target.value);
                      if (dept) {
                        setValue('specialty', dept.specialty);
                        clearErrors('specialty');
                      }
                    }}
                    slotProps={{ htmlInput: { 'data-testid': 'slot-department' } }}
                  >
                    {departmentOptions.map((name) => (
                      <MenuItem key={name} value={name}>
                        {name}
                      </MenuItem>
                    ))}
                  </TextField>
                )}
              />
              <TextField
                fullWidth
                label={t('hospitalBookings.slots.fields.doctorName')}
                required
                disabled={doctorNameFixed || profileLocked}
                error={Boolean(errors.doctorName)}
                helperText={errors.doctorName?.message}
                {...register('doctorName')}
              />
              <Controller
                name="specialty"
                control={control}
                render={({ field }) => (
                  <TextField
                    select
                    fullWidth
                    label={t('hospitalBookings.slots.fields.specialty')}
                    required
                    disabled={!selectedHospital || profileLocked}
                    error={Boolean(errors.specialty)}
                    helperText={errors.specialty?.message}
                    value={field.value}
                    onBlur={field.onBlur}
                    inputRef={field.ref}
                    onChange={(e) => field.onChange(e.target.value)}
                    slotProps={{ htmlInput: { 'data-testid': 'slot-specialty' } }}
                  >
                    {specialtyOptions.map((name) => (
                      <MenuItem key={name} value={name}>
                        {name}
                      </MenuItem>
                    ))}
                  </TextField>
                )}
              />
              <TextField
                fullWidth
                label={t('hospitalBookings.slots.fields.fee')}
                type="number"
                required
                disabled={profileLocked}
                error={Boolean(errors.consultationFee)}
                helperText={
                  errors.consultationFee?.message ??
                  t(profileLocked ? 'hospitalBookings.slots.feeFromProfile' : 'hospitalBookings.slots.feeBatchHint')
                }
                slotProps={{ htmlInput: { min: 0, step: 1 } }}
                {...register('consultationFee', { valueAsNumber: true })}
              />
          </FormSectionRow>
          <FormSectionRow title={t('uiBookings.slotForm.dayTitle')} hint={t('uiBookings.slotForm.dayHint')}>
              <TextField
                fullWidth
                sx={{ gridColumn: '1 / -1' }}
                label={t('hospitalBookings.slots.fields.day')}
                type="date"
                required
                error={Boolean(errors.dayLocal)}
                helperText={errors.dayLocal?.message}
                slotProps={{ inputLabel: { shrink: true } }}
                {...register('dayLocal')}
              />
            {windowFields.map((row, i) => (
              <Box key={row.id}>
                <Typography variant="subtitle2" sx={{ mb: 1 }}>
                  {t('hospitalBookings.slots.windowLabel', { n: i + 1 })}
                </Typography>
                <Stack direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5 }}>
                  <TextField
                    fullWidth
                    label={t('hospitalBookings.slots.fields.start')}
                    type="time"
                    required
                    error={Boolean(errors.windows?.[i]?.startTime)}
                    helperText={errors.windows?.[i]?.startTime?.message}
                    slotProps={{ inputLabel: { shrink: true } }}
                    {...register(`windows.${i}.startTime`)}
                  />
                  <TextField
                    fullWidth
                    label={t('hospitalBookings.slots.fields.end')}
                    type="time"
                    required
                    error={Boolean(errors.windows?.[i]?.endTime)}
                    helperText={errors.windows?.[i]?.endTime?.message}
                    slotProps={{ inputLabel: { shrink: true } }}
                    {...register(`windows.${i}.endTime`)}
                  />
                  {windowFields.length > 1 && (
                    <Button
                      variant="outlined"
                      size="small"
                      color="error"
                      onClick={() => removeWindowRow(i)}
                      sx={{ alignSelf: { sm: 'center' } }}
                    >
                      {t('hospitalBookings.slots.removeWindow')}
                    </Button>
                  )}
                </Stack>
              </Box>
            ))}
              <Button variant="outlined" onClick={appendWindowRow}>
                {t('hospitalBookings.slots.addWindow')}
              </Button>
          </FormSectionRow>
          <FormSectionRow title={t('uiBookings.slotForm.lengthTitle')} hint={t('uiBookings.slotForm.lengthHint')}>
              <TextField
                fullWidth
                label={t('hospitalBookings.slots.fields.appointmentMinutes')}
                type="number"
                required
                error={Boolean(errors.appointmentMinutes)}
                helperText={errors.appointmentMinutes?.message}
                slotProps={{ htmlInput: { min: 5, max: 480, step: 1 } }}
                {...register('appointmentMinutes', { valueAsNumber: true })}
              />
              <TextField
                fullWidth
                label={t('hospitalBookings.slots.fields.gapMinutes')}
                type="number"
                required
                error={Boolean(errors.gapMinutes)}
                helperText={errors.gapMinutes?.message}
                slotProps={{ htmlInput: { min: 0, step: 1 } }}
                {...register('gapMinutes', { valueAsNumber: true })}
              />
              <TextField
                fullWidth
                label={t('hospitalBookings.slots.fields.repeatWeeks')}
                type="number"
                required
                error={Boolean(errors.repeatWeeks)}
                helperText={errors.repeatWeeks?.message}
                slotProps={{ htmlInput: { min: 1, max: 8, step: 1 } }}
                {...register('repeatWeeks', { valueAsNumber: true })}
              />
          </FormSectionRow>
          <FormSectionRow title={t('hospitalBookings.slots.previewTitle', { count: previewSlots.length })} hint={t('uiBookings.slotForm.previewHint')}>
              <Box>
              {repeatWeeks > 1 && (
                <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
                  {t('hospitalBookings.slots.repeatNote', { count: repeatWeeks })}
                </Typography>
              )}
              {previewSlots.length === 0 ? (
                <Typography variant="body2" color="text.secondary">
                  {t('hospitalBookings.slots.previewEmpty')}
                </Typography>
              ) : (
                <Box sx={{ display: 'flex', flexWrap: 'wrap', gap: 1 }}>
                  {previewSlots.map((s) => (
                    <Box key={s.startAtUtc} sx={{ px: 1.25, py: 0.75, border: '1px solid', borderColor: slotErrors[s.startAtUtc] ? 'error.main' : 'divider', borderRadius: '6px', bgcolor: 'surface.sunk' }}>
                      <Typography variant="body2" sx={{ fontVariantNumeric: 'tabular-nums', direction: 'ltr', unicodeBidi: 'isolate' }}>
                        {s.startLabel} - {s.endLabel}
                      </Typography>
                      {slotErrors[s.startAtUtc] && (
                        <Typography variant="body2" color="error">
                          {slotErrors[s.startAtUtc]}
                        </Typography>
                      )}
                    </Box>
                  ))}
                </Box>
              )}
              </Box>
          </FormSectionRow>
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, py: 1.75 }}>
        <FormDialogNote>{t('uiCommon.requiredNote')}</FormDialogNote>
        <Button variant="outlined" onClick={handleClose} disabled={submitting}>
          {t('common.cancel')}
        </Button>
        <Button
          type="submit"
          form="create-slot-batch-form"
          variant="contained"
          disabled={submitting}
        >
          {submitting
            ? t('hospitalBookings.slots.submitting')
            : t('hospitalBookings.slots.submitBatch')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/**
 * Create-slot dialog: a Doctor gets the batch form ("my periods for
 * the day"); everyone else keeps the single-period form.
 */
function CreateSlotDialog({
  open,
  onClose,
  doctorNamePrefill,
  hospitalPrefill,
  existingSlots,
  profile,
}: {
  open: boolean;
  onClose: () => void;
  doctorNamePrefill: string | null;
  hospitalPrefill: string | null;
  existingSlots: ScheduleSlotResponse[];
  profile: SlotDefaults | null;
}) {
  return (
    <DoctorBatchCreateDialog
      open={open}
      onClose={onClose}
      doctorNamePrefill={doctorNamePrefill}
      hospitalPrefill={hospitalPrefill}
      existingSlots={existingSlots}
      profile={profile}
    />
  );
}

/**
 * Doctor filter for a TenantAdmin. Its own component so the
 * TenantAdmin-only staff list (GET /api/tenant/staff) is never fetched
 * for a Doctor — he only ever sees his own slots, so there is nothing
 * for him to pick — nor for Reception (she gets 403 there; her
 * filter comes from slots instead, see ReceptionDoctorFilterField).
 */
function DoctorFilterField({
  value,
  onChange,
}: {
  value: string;
  onChange: (value: string) => void;
}) {
  const { t } = useTranslation();
  const doctors = useTenantStaff({ role: 'Doctor', isActive: true, pageSize: 50 });
  const doctorList: TenantStaffResponse[] = doctors.data?.items ?? [];
  if (!doctors.isSuccess || doctorList.length === 0) return null;
  return (
    <FormControl size="small" sx={{ minWidth: 200 }}>
      <InputLabel id="slots-filter-doctor">
        {t('hospitalBookings.slots.filters.doctor')}
      </InputLabel>
      <Select
        labelId="slots-filter-doctor"
        label={t('hospitalBookings.slots.filters.doctor')}
        value={value}
        onChange={(e) => onChange(e.target.value)}
      >
        <MenuItem value="">{t('hospitalBookings.slots.filters.all')}</MenuItem>
        {doctorList.map((d) => (
          <MenuItem key={d.id} value={d.id}>
            {d.fullName}
          </MenuItem>
        ))}
      </Select>
    </FormControl>
  );
}

/**
 * Doctor filter for Reception — presentational: the doctors come
 * from the Available slots of her hospital (`doctorsFromSlots`,
 * same source as her bookings doctor list in BookingsPage), never
 * from the TenantAdmin-only staff list (Reception gets 403 there).
 * Only doctors with a future Available slot appear, so a doctor
 * whose slots are all booked or past cannot be picked. The list is
 * fetched by the parent (a separate unfiltered slots query — the
 * page list itself is doctor-filtered, so it cannot be its own
 * source) and passed in; an empty list leaves just the "all" option.
 */
function ReceptionDoctorFilterField({
  value,
  onChange,
  doctors,
  loading,
}: {
  value: string;
  onChange: (value: string) => void;
  doctors: { id: string; name: string; specialty: string }[];
  loading: boolean;
}) {
  const { t } = useTranslation();
  return (
    <FormControl size="small" sx={{ minWidth: 200 }}>
      <InputLabel id="slots-filter-doctor">
        {t('hospitalBookings.slots.filters.doctor')}
      </InputLabel>
      <Select
        labelId="slots-filter-doctor"
        label={t('hospitalBookings.slots.filters.doctor')}
        value={value}
        onChange={(e) => onChange(e.target.value)}
        disabled={loading}
      >
        <MenuItem value="">{t('hospitalBookings.slots.filters.all')}</MenuItem>
        {doctors.map((d) => (
          <MenuItem key={d.id} value={d.id}>
            {`${d.name} — ${d.specialty}`}
          </MenuItem>
        ))}
      </Select>
    </FormControl>
  );
}

/**
 * Schedule slots — the Available future slots (GET /schedules/slots)
 * with server-side filters (hospital, department, doctor, specialty
 * exact-match, from/to) and create/delete. Create is
 * SuperAdmin/TenantAdmin/Doctor; delete is SuperAdmin/TenantAdmin/
 * Reception (Doctor cannot delete, spec §4.5–4.6). Reception has no
 * create button but CAN delete (Adel, 2026-12-09 — UI-gated only;
 * the backend POST allows Reception and DELETE is HospitalFrontDesk;
 * see SLOT_CREATE_ROLES / SLOT_DELETE_ROLES). Times display in
 * Cairo, post as UTC; one slot per range. The Doctor's list
 * refetches every DOCTOR_LIVE_REFETCH_MS so Reception's slot
 * deletions show up live on his already-open page; no other role
 * polls.
 * A Doctor is scoped to himself and his tenant's hospitals: the list
 * query always carries his own id and stays pinned to his first
 * tenant hospital by state — there is no hospital filter control for
 * him (he cannot change it) — and slot creation posts his id
 * with no doctor picker and no staff-list dependency. The page is
 * his own: the header shows his name (from his slot rows — the
 * session has no display name), there is no doctor column and no
 * specialty filter for him, and the empty state speaks to him
 * (Adel, 2026-12-09). Reception is
 * scoped the same way for hospitals — her tenant's hospitals only,
 * no "all", defaulting to the first one, and the list query stays
 * disabled until the hospital is pinned (an unscoped query would
 * leak other tenants' slots) — but her doctor filter is a dropdown
 * of her hospital's doctors derived from its Available slots
 * (`doctorsFromSlots`, the staff list is TenantAdmin-only).
 * A TenantAdmin is scoped the same way: his hospitals only, no
 * "all tenants" option, and the list query stays disabled until the
 * scope resolves. Exactly one hospital → pinned to it; several →
 * "all my hospitals" (the default), which fetches every page of each
 * of his hospitals (pageSize 100, the BookingsPage precedent) and
 * merges the rows client-side in server order (startAtUtc asc), with
 * client-side pagination. Omitting the id and filtering client-side
 * was rejected: it would pull every tenant's slots across the wire.
 * A tenant with no hospitals makes no slots call at all and shows
 * the no-tenant note.
 * Free vs taken: GET /schedules/slots hard-filters server-side to
 * `Available` + future only (HospitalDirectoryEndpoints.cs:
 * `!IsDeleted && Status == Available && StartAtUtc >= max(from,
 * now)`), so the slots endpoint alone can never show a taken slot.
 * Booked rows therefore come from GET /bookings in the same scope
 * (Adel, 2026-12-09): every active booking (Confirmed / CheckedIn)
 * renders as a row marked "تم الحجز", merged with the Available
 * slots in start-time order. Cancelled/NoShow bookings are excluded
 * — both release the slot, which reappears as Available.
 */
export function SlotsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const role = useAuthStore((s) => s.user?.role);
  const sessionUserId = useAuthStore((s) => s.user?.id);
  const tenantId = useAuthStore((s) => s.user?.tenantId);
  const isDoctor = role === 'Doctor';
  const isReception = role === 'Reception';
  const isTenantAdmin = role === 'TenantAdmin';
  // Doctor, Reception and TenantAdmin only ever see their own
  // tenant's hospitals — the directory endpoint has no tenant filter.
  const isScoped = isDoctor || isReception || isTenantAdmin;
  const canCreate = role !== null && role !== undefined && SLOT_CREATE_ROLES.includes(role);
  const canDelete = role !== null && role !== undefined && SLOT_DELETE_ROLES.includes(role);

  const [pageNumber, setPageNumber] = useState(1);
  const [hospitalId, setHospitalId] = useState('');
  const [departmentId, setDepartmentId] = useState('');
  const [doctorId, setDoctorId] = useState('');
  const [specialty, setSpecialty] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [createOpen, setCreateOpen] = useState(false);
  const [deleting, setDeleting] = useState<ScheduleSlotResponse | null>(null);

  const hospitals = useHospitals();

  const hospitalList = hospitals.data?.items ?? [];
  // GET /hospital-bookings/hospitals has no server-side tenant filter,
  // so a Doctor's hospital options are scoped client-side to his tenant.
  const doctorHospitalList = useMemo(
    () => tenantHospitals(hospitalList, tenantId),
    [hospitalList, tenantId],
  );

  // Scoped default: once the directory loads, a Doctor/Reception
  // pins to the first tenant hospital; a TenantAdmin pins to it when
  // it is the only one, and keeps 'all' — "all MY hospitals" — when
  // there are several. A tenant with no hospitals leaves hospitalId
  // at '' and the list stays unfetched (see listReady below).
  useEffect(() => {
    if (!isScoped || !hospitals.isSuccess || hospitalId !== '') return;
    if (isTenantAdmin && doctorHospitalList.length > 1) {
      setHospitalId('all');
    } else {
      const first = firstTenantHospital(hospitalList, tenantId);
      if (first) setHospitalId(first.id);
    }
  }, [isScoped, isTenantAdmin, hospitalId, hospitalList, hospitals.isSuccess, doctorHospitalList, tenantId]);

  const scopeHospitalList = isScoped ? doctorHospitalList : hospitalList;
  const selectedHospital = scopeHospitalList.find((h) => h.id === hospitalId) ?? null;
  const filterDepartments: DepartmentResponse[] = selectedHospital
    ? selectedHospital.departments
    : scopeHospitalList.flatMap((h) => h.departments);
  const specialtyOptions = useMemo(
    () => Array.from(new Set(filterDepartments.map((d) => d.specialty))).sort(),
    [filterDepartments],
  );

  const hasFilters =
    hospitalId !== '' ||
    departmentId !== '' ||
    doctorId !== '' ||
    specialty !== '' ||
    fromDate !== '' ||
    toDate !== '';

  // "All my hospitals" is a real selection (not "unscoped"): the
  // endpoint takes a single hospitalCenterId, so it resolves to one
  // merged fetch per hospital below. A Doctor/Reception never gets
  // it — their default stays the first hospital.
  const isMultiHospital =
    isTenantAdmin && hospitalId === 'all' && doctorHospitalList.length > 1;
  const myHospitalIds = doctorHospitalList.map((h) => h.id);

  // The list must never query unscoped: a Doctor is safe from mount
  // (the query always carries his own id), every other scoped role
  // waits until the directory resolves to at least one tenant
  // hospital AND the default has settled — with exactly one hospital
  // the pin effect runs one render after the directory loads, and a
  // query in that gap would carry no hospitalCenterId. With several
  // hospitals 'all' IS the settled default. While the directory is
  // still loading the page shows the loading state; once it loads
  // with no tenant hospitals the query stays disabled and the
  // no-tenant note shows instead of the table.
  const listReady =
    isDoctor ||
    (isReception
      ? hospitalId !== ''
      : isTenantAdmin
        ? hospitals.isSuccess && doctorHospitalList.length > 0 && hospitalId !== ''
        : true);
  const scopedUnscoped =
    (isReception || isTenantAdmin) &&
    hospitals.isSuccess &&
    doctorHospitalList.length === 0;

  // Reception's doctor filter comes from the Available slots of the
  // selected hospital — the staff list is TenantAdmin-only, so this
  // is the only Reception-readable doctor source (same pattern as
  // BookingsPage). A separate unfiltered query: the page list itself
  // is doctor-filtered, so it cannot be its own source. Only doctors
  // with a future Available slot appear.
  const receptionSlots = useQuery({
    queryKey: [
      ...hospitalBookingsKeys.slots({ hospitalCenterId: hospitalId }),
      'reception-doctor-filter',
    ],
    queryFn: () =>
      directoryApi.listSlots({
        hospitalCenterId: hospitalId,
        from: new Date().toISOString(),
        pageSize: 100,
      }),
    enabled: isReception && hospitalId !== '',
  });
  const receptionDoctors = doctorsFromSlots(receptionSlots.data?.items ?? []);

  // A Doctor only ever sees his own slots — the query always carries
  // his session id, and there is no doctor picker or hospital filter
  // for him (hospitalId stays pinned to his first tenant hospital by
  // the effect above).
  const effectiveDoctorId = isDoctor ? (sessionUserId ?? '') : doctorId;

  // Filter state shared by the slots legs and the bookings legs
  // (no pagination — both sides fetch all pages and merge below).
  const slotBaseQuery: Omit<ScheduleSlotListQuery, 'pageNumber' | 'pageSize'> = {
    ...(departmentId ? { departmentId } : {}),
    ...(effectiveDoctorId ? { doctorUserId: effectiveDoctorId } : {}),
    ...(specialty ? { specialty } : {}),
    ...(fromDate ? { from: cairoDayStartToUtc(fromDate) } : {}),
    ...(toDate ? { to: cairoDayEndToUtc(toDate) } : {}),
  };
  const bookingBaseQuery: Omit<BookingListQuery, 'pageNumber' | 'pageSize'> = {
    ...(effectiveDoctorId ? { doctorUserId: effectiveDoctorId } : {}),
    ...(fromDate ? { from: cairoDayStartToUtc(fromDate) } : {}),
    ...(toDate ? { to: cairoDayEndToUtc(toDate) } : {}),
  };
  // One merge leg per hospital in scope — one pinned hospital, or
  // every tenant hospital for "all my hospitals". The endpoints take
  // a single hospitalCenterId, so there is no server-side "all my
  // hospitals" and no unscoped leg: a TenantAdmin/Reception with no
  // tenant hospitals gets no legs and the query stays disabled. A
  // Doctor with no tenant hospitals keeps the old behaviour — one
  // leg with no hospitalCenterId, safe because his rows stay forced
  // to his own id.
  const mergeLegs: (string | undefined)[] = isMultiHospital
    ? myHospitalIds
    : hospitalId && hospitalId !== 'all'
      ? [hospitalId]
      : isDoctor
        ? [undefined]
        : [];
  // One combined query: Available slots + booked rows from the same
  // scope, merged and sorted by start time, paginated client-side
  // (a booked row must interleave with the slots in time order,
  // which server pagination cannot do). The key sits under the
  // bookings key so walk-in / check-in / no-show / cancel
  // invalidations refetch this list too (the slots mutations
  // invalidate `hospitalBookingsKeys.all`, which covers it as well).
  // The Doctor's list refetches every DOCTOR_LIVE_REFETCH_MS so
  // Reception's changes show up live; no other role polls.
  const combinedList = useQuery({
    queryKey: [
      ...hospitalBookingsKeys.bookings(),
      'slots-with-booked-rows',
      slotBaseQuery,
      bookingBaseQuery,
      mergeLegs,
    ],
    queryFn: async (): Promise<SlotRow[]> => {
      const rows: SlotRow[] = [];
      for (const hospitalCenterId of mergeLegs) {
        const slotQuery: ScheduleSlotListQuery = {
          ...slotBaseQuery,
          ...(hospitalCenterId ? { hospitalCenterId } : {}),
        };
        const bookingQuery: BookingListQuery = {
          ...bookingBaseQuery,
          ...(hospitalCenterId ? { hospitalCenterId } : {}),
        };
        rows.push(...(await fetchAllSlots(slotQuery)));
        rows.push(
          ...toBookedRows(
            await fetchAllBookings(bookingQuery),
            departmentId,
            specialty,
          ),
        );
      }
      rows.sort(
        (a, b) =>
          new Date(a.startAtUtc).getTime() - new Date(b.startAtUtc).getTime() ||
          a.id.localeCompare(b.id),
      );
      return rows;
    },
    enabled: listReady && mergeLegs.length > 0,
    refetchInterval: isDoctor ? DOCTOR_LIVE_REFETCH_MS : false,
  });

  const activeList = combinedList;
  const deleteSlot = useDeleteSlot();
  const allRows: SlotRow[] = combinedList.data ?? [];
  const items: SlotRow[] = allRows.slice(
    (pageNumber - 1) * PAGE_SIZE,
    pageNumber * PAGE_SIZE,
  );
  const totalCount = allRows.length;
  const totalPages = Math.ceil(allRows.length / PAGE_SIZE);
  const displayPage = pageNumber;
  const hasNext = displayPage < totalPages;
  const hasPrev = displayPage > 1;

  // A Doctor's page is his own: the session carries no display name
  // (login returns id/role/tenant only, the JWT has no name claim,
  // and there is no /me endpoint), so his name comes from his own
  // rows — slots and booked rows alike carry the doctorName. The
  // full merged list is searched, not just the visible page, so the
  // name is stable across pages. With no rows yet there is no name
  // to show and the title falls back to "مواعيدي" (Adel, 2026-12-09).
  // His session identity and branch (`/core/me`).
  const { profile: me } = useAccess();

  const doctorDisplayName = isDoctor
    ? (allRows.find((s) => s.doctorName.trim() !== '')?.doctorName ?? null)
    : null;
  // His hospital is fixed the same way: the TenantAdmin who added
  // him defined it, and every one of his rows carries it — slots
  // and booked rows alike. The full merged list is searched, not
  // just the visible page, so the lock is stable across pages.
  // With no rows yet there is nothing to lock to and the dropdown
  // stays (his first slot defines it) (Adel, 2026-12-09).
  const doctorHospitalId = isDoctor
    ? (allRows.find((s) => s.hospitalCenterId.trim() !== '')?.hospitalCenterId ?? null)
    : null;
  const slotsTitle = isDoctor
    ? doctorDisplayName
      ? t('hospitalBookings.slots.myTitleNamed', { name: doctorDisplayName })
      : t('hospitalBookings.slots.myTitle')
    : t('hospitalBookings.slots.title');
  // The pinned hospital is not a user-chosen filter for a Doctor —
  // his empty state must not claim "no slots match the filters"
  // when he simply has no slots yet.
  const hasUserFilters =
    departmentId !== '' ||
    doctorId !== '' ||
    specialty !== '' ||
    fromDate !== '' ||
    toDate !== '';

  const hospitalNameById = new Map(hospitalList.map((h) => [h.id, h.name]));
  const departmentNameById = new Map(
    hospitalList.flatMap((h) => h.departments.map((d) => [d.id, d.name])),
  );

  const scopedDefaultHospitalId = () => {
    if (isDoctor || isReception) {
      return firstTenantHospital(hospitalList, tenantId)?.id ?? '';
    }
    // TenantAdmin: one hospital → pin it; several → "all my hospitals".
    return doctorHospitalList.length === 1
      ? (doctorHospitalList[0]?.id ?? '')
      : 'all';
  };

  const resetFilters = () => {
    // A scoped role's hospital filter has no "all tenants": reset
    // restores the scoped default instead of clearing it.
    setHospitalId(isScoped ? scopedDefaultHospitalId() : '');
    setDepartmentId('');
    setDoctorId('');
    setSpecialty('');
    setFromDate('');
    setToDate('');
    setPageNumber(1);
  };

  const columns: Column<SlotRow>[] = [
    {
      id: 'start',
      header: t('hospitalBookings.slots.columns.start'),
      nowrap: true,
      sortValue: (s) => new Date(s.startAtUtc).getTime(),
      render: (s) => <Box component="span" sx={numericSx}>{formatDateTime(s.startAtUtc, language, EGYPT_TIME_ZONE)}</Box>,
    },
    {
      id: 'end',
      header: t('hospitalBookings.slots.columns.end'),
      nowrap: true,
      render: (s) => <Box component="span" sx={numericSx}>{formatDateTime(s.endAtUtc, language, EGYPT_TIME_ZONE)}</Box>,
    },
    {
      id: 'hospital',
      header: t('hospitalBookings.slots.columns.hospital'),
      render: (s) => hospitalNameById.get(s.hospitalCenterId) ?? s.hospitalCenterId.slice(0, 8),
    },
    {
      id: 'department',
      header: t('hospitalBookings.slots.columns.department'),
      render: (s) => departmentNameById.get(s.departmentId) ?? s.departmentId.slice(0, 8),
    },
    // A Doctor never sees a doctor column — every row here is his
    // own, so it would repeat his name on every row (Adel, 2026-12-09).
    ...(isDoctor
      ? []
      : [
          {
            id: 'doctor',
            header: t('hospitalBookings.slots.columns.doctor'),
            render: (s) => (
              <Stack spacing={0.25}>
                <Typography sx={{ fontWeight: 600 }}>{s.doctorName}</Typography>
                <Typography variant="body2" color="text.secondary" sx={{ fontSize: 12.5 }}>
                  {s.specialty}
                </Typography>
              </Stack>
            ),
          } as Column<SlotRow>,
        ]),
    // A booked row names its patient (Adel: the name must be
    // everywhere) — a dedicated column, because the Doctor has no
    // doctor column to hang the name under. Available rows have no
    // patient yet.
    {
      id: 'patient',
      header: t('hospitalBookings.slots.columns.patient'),
      render: (s) =>
        s.bookedBooking
          ? (s.bookedBooking.patientName ?? shortId(s.bookedBooking.patientId))
          : '—',
    },
    {
      id: 'fee',
      header: t('hospitalBookings.slots.columns.fee'),
      nowrap: true,
      numeric: true,
      render: (s) => formatFee(s.consultationFee, language),
    },
    {
      id: 'status',
      header: t('hospitalBookings.slots.columns.status'),
      render: (s) =>
        s.bookedBooking ? (
          <StatusBadge tone="info" indicator="dot" label={t('hospitalBookings.slots.bookedBadge')} />
        ) : (
          <StatusBadge
            tone={s.status === 'Available' ? 'success' : 'neutral'}
            indicator={s.status === 'Available' ? 'ring' : 'square'}
            label={t(slotStatusKey[s.status])}
          />
        ),
    },
    ...(canDelete
      ? [
          {
            id: 'actions',
            header: '',
            // A booked row is read-only: there is no slot to delete
            // (the booking owns the time; cancelling it from the
            // bookings page frees the slot again).
            render: (s: SlotRow) =>
              s.bookedBooking ? null : (
                <Button variant="outlined" size="small" color="error" onClick={() => setDeleting(s)}>
                  {t('hospitalBookings.slots.delete')}
                </Button>
              ),
            nowrap: true,
          } as Column<SlotRow>,
        ]
      : []),
  ];

  const pagination = activeList.isSuccess && totalPages > 0 && (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: { xs: 1, sm: 2 } }}>
      <Button
        variant="outlined"
        size="small"
        disabled={!hasPrev || activeList.isFetching}
        onClick={() => setPageNumber((p) => Math.max(1, p - 1))}
      >
        {t('consultation.list.previous')}
      </Button>
      <Typography
        variant="body2"
        aria-live="polite"
        sx={{ ...numericSx, color: 'text.secondary', fontSize: 13, flex: 1, minWidth: 0, display: 'flex', flexWrap: 'wrap', justifyContent: 'center', columnGap: 2 }}
      >
        <span>{t('consultation.list.pageOf', { page: displayPage, pages: totalPages })}</span>
        <span>{t('consultation.list.total', { count: totalCount })}</span>
      </Typography>
      <Button
        variant="outlined"
        size="small"
        disabled={!hasNext || activeList.isFetching}
        onClick={() => setPageNumber((p) => p + 1)}
      >
        {t('consultation.list.next')}
      </Button>
    </Box>
  );

  return (
    <>
      <PageHeader
        title={slotsTitle}
        subtitle={t('hospitalBookings.slots.subtitle')}
        actions={
          canCreate ? (
            <Button variant="contained" onClick={() => setCreateOpen(true)}>
              {t('hospitalBookings.slots.create')}
            </Button>
          ) : undefined
        }
      />
      <FilterBar
        direction={{ xs: 'column', sm: 'row' }}
        sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: { sm: 'flex-start' } }}
        onClear={resetFilters}
        canClear={hasFilters}
        clearLabel={t('hospitalBookings.slots.filters.reset')}
      >
        {/* A Doctor has no hospital filter — the query stays pinned to
            his first tenant hospital by state (see the pin effect);
            a control he cannot change is clutter (Adel, 2026-12-09). */}
        {!isDoctor && (
          <FormControl size="small" sx={{ minWidth: 200 }}>
            <InputLabel id="slots-filter-hospital">
              {t('hospitalBookings.slots.filters.hospital')}
            </InputLabel>
            <Select
              labelId="slots-filter-hospital"
              label={t('hospitalBookings.slots.filters.hospital')}
              value={hospitalId}
              onChange={(e) => {
                setHospitalId(e.target.value);
                setDepartmentId('');
                setSpecialty('');
                // Reception's doctor list follows the selected hospital.
                if (isReception) setDoctorId('');
                setPageNumber(1);
              }}
            >
              {!isScoped && (
                <MenuItem value="">{t('hospitalBookings.slots.filters.all')}</MenuItem>
              )}
              {isTenantAdmin && doctorHospitalList.length > 1 && (
                <MenuItem value="all">
                  {t('hospitalBookings.reports.filters.allHospitals')}
                </MenuItem>
              )}
              {(isScoped ? doctorHospitalList : hospitalList).map((h) => (
                <MenuItem key={h.id} value={h.id}>
                  {h.name}
                </MenuItem>
              ))}
            </Select>
          </FormControl>
        )}
        <FormControl size="small" sx={{ minWidth: 200 }}>
          <InputLabel id="slots-filter-department">
            {t('hospitalBookings.slots.filters.department')}
          </InputLabel>
          <Select
            labelId="slots-filter-department"
            label={t('hospitalBookings.slots.filters.department')}
            value={departmentId}
            onChange={(e) => {
              setDepartmentId(e.target.value);
              setPageNumber(1);
            }}
          >
            <MenuItem value="">{t('hospitalBookings.slots.filters.all')}</MenuItem>
            {filterDepartments.map((d) => (
              <MenuItem key={d.id} value={d.id}>
                {d.name}
              </MenuItem>
            ))}
          </Select>
        </FormControl>
        {isReception ? (
          <ReceptionDoctorFilterField
            value={doctorId}
            onChange={(value) => {
              setDoctorId(value);
              setPageNumber(1);
            }}
            doctors={receptionDoctors}
            loading={receptionSlots.isPending}
          />
        ) : (
          !isDoctor && (
            <DoctorFilterField
              value={doctorId}
              onChange={(value) => {
                setDoctorId(value);
                setPageNumber(1);
              }}
            />
          )
        )}
        {/* A Doctor has no specialty filter — these are his own slots,
            so his specialty is the only one here (Adel, 2026-12-09). */}
        {!isDoctor && (
          <FormControl size="small" sx={{ minWidth: 180 }}>
            <InputLabel id="slots-filter-specialty">
              {t('hospitalBookings.slots.filters.specialty')}
            </InputLabel>
            <Select
              labelId="slots-filter-specialty"
              label={t('hospitalBookings.slots.filters.specialty')}
              value={specialty}
              onChange={(e) => {
                setSpecialty(e.target.value);
                setPageNumber(1);
              }}
            >
              <MenuItem value="">{t('hospitalBookings.slots.filters.all')}</MenuItem>
              {specialtyOptions.map((s) => (
                <MenuItem key={s} value={s}>
                  {s}
                </MenuItem>
              ))}
            </Select>
          </FormControl>
        )}
        <TextField
          size="small"
          label={t('hospitalBookings.slots.filters.from')}
          type="date"
          value={fromDate}
          onChange={(e) => {
            setFromDate(e.target.value);
            setPageNumber(1);
          }}
          slotProps={{ inputLabel: { shrink: true } }}
          sx={{ minWidth: 180 }}
        />
        <TextField
          size="small"
          label={t('hospitalBookings.slots.filters.to')}
          type="date"
          value={toDate}
          onChange={(e) => {
            setToDate(e.target.value);
            setPageNumber(1);
          }}
          slotProps={{ inputLabel: { shrink: true } }}
          sx={{ minWidth: 180 }}
        />
      </FilterBar>

      {!listReady && scopedUnscoped && (
        <Alert severity="info" data-testid="slots-no-tenant">
          {t('hospitalBookings.dashboards.reception.noTenant')}
        </Alert>
      )}
      {!listReady && !scopedUnscoped && (
        hospitals.isError ? (
          <ErrorState onRetry={() => void hospitals.refetch()} />
        ) : (
          <LoadingState minHeight={220} />
        )
      )}
      {listReady && activeList.isPending && <LoadingState minHeight={220} />}
      {listReady && activeList.isError && <ErrorState onRetry={() => void activeList.refetch()} />}
      {listReady && activeList.isSuccess && (
        <DataTable
          columns={columns}
          rows={items}
          getRowId={(s) => s.id}
          fetching={activeList.isFetching}
          caption={slotsTitle}
          footer={pagination}
          emptyTitle={
            isDoctor
              ? hasUserFilters
                ? t('hospitalBookings.slots.emptyFilteredTitle')
                : t('hospitalBookings.slots.myEmptyTitle')
              : hasFilters
                ? t('hospitalBookings.slots.emptyFilteredTitle')
                : t('hospitalBookings.slots.emptyTitle')
          }
          emptyDescription={
            isDoctor
              ? hasUserFilters
                ? t('hospitalBookings.slots.emptyFilteredBody')
                : t('hospitalBookings.slots.myEmptyBody')
              : hasFilters
                ? t('hospitalBookings.slots.emptyFilteredBody')
                : undefined
          }
          renderCard={(s) => (
            <Stack spacing={0.5}>
              <Typography sx={{ fontWeight: 600, ...(isDoctor ? numericSx : {}) }}>
                {isDoctor
                  ? `${formatDateTime(s.startAtUtc, language, EGYPT_TIME_ZONE)} – ${formatDateTime(s.endAtUtc, language, EGYPT_TIME_ZONE)}`
                  : s.doctorName}
              </Typography>
              {!isDoctor && (
                <Typography variant="body2" sx={{ ...numericSx, color: 'text.secondary' }}>
                  {formatDateTime(s.startAtUtc, language, EGYPT_TIME_ZONE)}
                  {' – '}
                  {formatDateTime(s.endAtUtc, language, EGYPT_TIME_ZONE)}
                </Typography>
              )}
              <Typography variant="body2" sx={{ color: 'text.secondary', display: 'flex', flexWrap: 'wrap', columnGap: 1.5 }}>
                <span>{hospitalNameById.get(s.hospitalCenterId) ?? ''}</span>
                <span>{departmentNameById.get(s.departmentId) ?? ''}</span>
                <Box component="span" sx={numericSx}>{formatFee(s.consultationFee, language)}</Box>
              </Typography>
              {s.bookedBooking && (
                <>
                  <Typography variant="body2" color="text.secondary">
                    {t('hospitalBookings.slots.bookedPatient', {
                      name:
                        s.bookedBooking.patientName ??
                        shortId(s.bookedBooking.patientId),
                    })}
                  </Typography>
                  <Box>
                    <StatusBadge tone="info" indicator="dot" label={t('hospitalBookings.slots.bookedBadge')} />
                  </Box>
                </>
              )}
              {canDelete && !s.bookedBooking && (
                <Box>
                  <Button
                    variant="outlined"
                    size="small"
                    color="error"
                    onClick={() => setDeleting(s)}
                  >
                    {t('hospitalBookings.slots.delete')}
                  </Button>
                </Box>
              )}
            </Stack>
          )}
        />
      )}
      <CreateSlotDialog
        open={createOpen}
        onClose={() => setCreateOpen(false)}
        doctorNamePrefill={(isDoctor ? me?.fullName : null) ?? doctorDisplayName}
        hospitalPrefill={(isDoctor ? me?.branchId : null) ?? doctorHospitalId}
        existingSlots={items}
        profile={null}
      />
      <ConfirmDialog
        open={deleting !== null}
        title={t('hospitalBookings.slots.deleteTitle')}
        message={
          deleting
            ? t('hospitalBookings.slots.deleteMessage', {
                doctor: deleting.doctorName,
                start: formatDateTime(deleting.startAtUtc, language, EGYPT_TIME_ZONE),
              })
            : ''
        }
        confirmLabel={t('hospitalBookings.slots.delete')}
        destructive
        loading={deleteSlot.isPending}
        onClose={() => setDeleting(null)}
        onConfirm={() => {
          if (!deleting) return;
          const id = deleting.id;
          setDeleting(null);
          deleteSlot.mutate(id);
        }}
      />
    </>
  );
}
