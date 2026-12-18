import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useMemo, useState, type MouseEvent } from 'react';
import { useFieldArray, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { z } from 'zod';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Grid,
  IconButton,
  ListItemIcon,
  ListItemText,
  Menu,
  MenuItem,
  Stack,
  TextField,
  Typography,
  useTheme,
} from '@mui/material';
import { Link as RouterLink, useParams } from 'react-router-dom';
import ArrowDropDown from '@mui/icons-material/ArrowDropDown';
import DeleteOutlined from '@mui/icons-material/DeleteOutlined';
import EditOutlined from '@mui/icons-material/EditOutlined';
import LocalPrintshopOutlined from '@mui/icons-material/LocalPrintshopOutlined';
import MedicalInformationOutlined from '@mui/icons-material/MedicalInformationOutlined';
import MedicationOutlined from '@mui/icons-material/MedicationOutlined';
import PictureAsPdfOutlined from '@mui/icons-material/PictureAsPdfOutlined';
import ReceiptLongOutlined from '@mui/icons-material/ReceiptLongOutlined';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader, type PageHeaderMetaItem } from '@/shared/components/PageHeader';
import { EmptyState } from '@/shared/components/EmptyState';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { numericSx, tokens } from '@/shared/theme/theme';
import { WorkSection } from '../components/WorkSection';
import { BookingStatusChip, PaymentStatusBadge } from './BookingsPage';
import { PrintableDocumentDialog } from '@/shared/components/PrintableDocumentView';
import { useToast } from '@/shared/components/toastContext';
import { ApiError } from '@/shared/api/errors';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime } from '@/shared/utils/format';
import { saveBlob } from '@/features/reports/api/reportsApi';
import { bookingsApi } from '@/features/hospital-bookings/api/bookingsApi';
import { visitsApi } from '@/features/hospital-bookings/api/visitsApi';
import type {
  BookingPaymentStatus,
  BookingStatus,
  ClinicalVisitResponse,
  CompleteVisitRequest,
  HospitalVisitSummaryResponse,
  PrescriptionItemRequest,
  VisitPrescriptionDto,
  VisitPrescriptionItemDto,
} from '@/features/hospital-bookings/api/types';

/**
 * Complete a hospital visit on a booking (spec §8.1–8.5).
 *
 * Who (backend `HospitalClinicalWrite` = Doctor only, and the handler
 * admits only the booking's own doctor): the form, the prescription
 * item actions and the print actions are offered ONLY when the caller
 * is a Doctor AND `booking.doctorUserId` is his id. Anyone else (another
 * doctor; TenantAdmin / Reception / Nurse, who the route no longer
 * admits) sees an explanation and no action that would 403.
 *
 * Status gate (handler, mirrored exactly): a visit can be recorded for
 * a `CheckedIn` booking, or for a `Confirmed` walk-in already paid at
 * the desk (`WalkIn` + `Paid`). Any other `Confirmed` booking must be
 * checked in first; Cancelled / NoShow / PendingPayment cannot be
 * completed; Completed already has its visit (one visit per booking,
 * 409 CONFLICT).
 *
 * The visit form sends diagnosis (required), chief complaint, clinical
 * notes, vitals as a JSON string (A9 — fixed shape, see buildVitalsJson),
 * general instructions, a follow-up date, and prescription items.
 * Items MAY be empty (A19 — the backend always creates a prescription,
 * even with items: []). After the visit is created, its prescription
 * items can be added / edited / deleted (§8.2–8.4 — full replace on
 * edit, soft delete on delete; each call returns the full refreshed
 * prescription). These clinical writes stay allowed while the module is
 * read-only (`AllowWhenModuleReadOnly`), so no read-only gate applies.
 *
 * Printing (`HospitalVisitPrint`, treating doctor only): the visit
 * report as an on-screen sheet (GET /visits/{id}/print) or a server
 * PDF (/print.pdf), and the prescription through the shared
 * PrintableDocument preview (GET /visits/{id}/prescription/print —
 * A4 page or the server's 58 / 80 mm thermal lines) or a server PDF
 * (/prescription/print.pdf).
 *
 * A booking that is already Completed: its visit is found in the
 * patient's clinical history (GET /patients/{patientId}/visits — the
 * treating doctor keeps an active care relationship until 30 days after
 * the visit). That summary carries the prescription with its item ids,
 * so the doctor can still print it AND amend its items (the item
 * endpoints have no time limit, only the own-visit rule). Once the
 * history answers 403 (window over), the visit id is found through
 * GET /reports/visits (Doctor-scoped to his own bookings) and only
 * printing is offered — no endpoint lists the items any more.
 *
 * There is NO endpoint to edit or delete a visit (A14) — this page
 * never offers either.
 */
export type VisitPrintData = Awaited<ReturnType<typeof visitsApi.printVisit>>;

/** Booking fields this page needs, from either shape of getBooking. */
interface BookingLike {
  id: string;
  bookingNumber?: string | null;
  status?: string | null;
  patientId?: string | null;
  patientName?: string | null;
  doctorUserId?: string | null;
  doctorName?: string | null;
  specialty?: string | null;
  hospitalName?: string | null;
  departmentName?: string | null;
  scheduledStartUtc?: string | null;
  paymentStatus?: string | null;
  bookingType?: string | null;
}

/**
 * getBooking returns the booking detail `{ booking, history }` (spec
 * §6.3); accept a bare booking too so the page does not depend on the
 * wrapper shape.
 */
function extractBooking(data: unknown): BookingLike | null {
  if (!data || typeof data !== 'object') return null;
  const raw =
    'booking' in data && data.booking && typeof data.booking === 'object'
      ? (data.booking as Record<string, unknown>)
      : (data as Record<string, unknown>);
  if (typeof raw.id !== 'string') return null;
  return {
    id: raw.id,
    bookingNumber: typeof raw.bookingNumber === 'string' ? raw.bookingNumber : null,
    status: typeof raw.status === 'string' ? raw.status : null,
    patientId: typeof raw.patientId === 'string' ? raw.patientId : null,
    patientName: typeof raw.patientName === 'string' ? raw.patientName : null,
    doctorUserId: typeof raw.doctorUserId === 'string' ? raw.doctorUserId : null,
    doctorName: typeof raw.doctorName === 'string' ? raw.doctorName : null,
    specialty: typeof raw.specialty === 'string' ? raw.specialty : null,
    hospitalName: typeof raw.hospitalName === 'string' ? raw.hospitalName : null,
    departmentName: typeof raw.departmentName === 'string' ? raw.departmentName : null,
    scheduledStartUtc: typeof raw.scheduledStartUtc === 'string' ? raw.scheduledStartUtc : null,
    paymentStatus: typeof raw.paymentStatus === 'string' ? raw.paymentStatus : null,
    bookingType: typeof raw.bookingType === 'string' ? raw.bookingType : null,
  };
}

/**
 * Mirrors the CompleteVisit handler: a `CheckedIn` booking, or a
 * `Confirmed` walk-in already paid at the desk. Unpaid holds never
 * qualify.
 */
export function canRecordVisit(b: Pick<BookingLike, 'status' | 'bookingType' | 'paymentStatus'>): boolean {
  if (b.status === 'CheckedIn') return true;
  return b.status === 'Confirmed' && b.bookingType === 'WalkIn' && b.paymentStatus === 'Paid';
}

/** Backend validator limits (CompleteVisitRequestValidator / PrescriptionItemInputValidator). */
const LIMITS = {
  diagnosis: 1024,
  chiefComplaint: 2048,
  clinicalNotes: 8000,
  generalInstructions: 2048,
  medicationName: 256,
  dosage: 256,
  frequency: 256,
  duration: 128,
  instructions: 1024,
  /** Items in the CompleteVisit request (the item endpoints have no cap). */
  items: 50,
} as const;

/** Visit shown after it exists: created in this session, or found in the clinical history. */
interface RecordedVisit {
  id: string;
  doctorUserId: string;
  diagnosis: string;
  visitedAtUtc: string;
  chiefComplaint: string | null;
  clinicalNotes: string | null;
  prescription: VisitPrescriptionDto | null;
}

/** The visit of a Completed booking; `summary` is null when only the report row was reachable. */
interface CompletedVisitLookup {
  visitId: string;
  bookingNumber: string | null;
  summary: HospitalVisitSummaryResponse | null;
}

/** Backend max page size (`PagedRequest.MaxPageSize`). */
const LOOKUP_PAGE_SIZE = 100;

/**
 * Finds the visit recorded for a Completed booking of the signed-in
 * doctor. First the patient's clinical history (carries the
 * prescription with its item ids); a 403 there means the care
 * relationship window is over, so fall back to the Doctor-scoped visit
 * report (visit id only), narrowed to the booking's start time and
 * matched by bookingId (the report has no bookingId filter).
 */
async function findVisitOfBooking(
  bookingId: string,
  patientId: string | null,
  doctorUserId: string,
  scheduledStartUtc: string,
): Promise<CompletedVisitLookup | null> {
  if (patientId) {
    try {
      for (let pageNumber = 1; ; pageNumber += 1) {
        const page = await visitsApi.listPatientVisits(patientId, {
          pageNumber,
          pageSize: LOOKUP_PAGE_SIZE,
        });
        const hit = (page.items ?? []).find((v) => v.bookingId === bookingId);
        if (hit) return { visitId: hit.visitId, bookingNumber: hit.bookingNumber || null, summary: hit };
        if (pageNumber >= page.totalPages) break;
      }
    } catch (e) {
      if (!(e instanceof ApiError && e.status === 403)) throw e;
    }
  }
  const start = Date.parse(scheduledStartUtc);
  const report = await visitsApi.listVisitReports({
    doctorUserId,
    status: 'Completed',
    from: new Date(start - 60_000).toISOString(),
    to: new Date(start + 60_000).toISOString(),
    pageNumber: 1,
    pageSize: LOOKUP_PAGE_SIZE,
  });
  const row = (report.items ?? []).find((r) => r.bookingId === bookingId && r.visitId);
  return row?.visitId
    ? { visitId: row.visitId, bookingNumber: row.bookingNumber || null, summary: null }
    : null;
}

/** Feature error codes of the visit print endpoints. */
const PRINT_ERROR_CODES: Record<string, string> = {
  VISIT_NOT_FOUND: 'visitsExtra.errors.visitNotFound',
  RESOURCE_NOT_FOUND: 'visitsExtra.errors.prescriptionNotFound',
};

/** Feature error codes of the prescription item endpoints. */
const ITEM_ERROR_CODES: Record<string, string> = {
  VISIT_NOT_FOUND: 'visitsExtra.errors.visitNotFound',
  RESOURCE_NOT_FOUND: 'visitsExtra.errors.itemNotFound',
  FORBIDDEN: 'visitsExtra.errors.forbidden',
};

/**
 * vitalsJson shape (A9 — the backend stores a free-form string, so this
 * page adopts the fixed shape the spec proposes):
 * `{"bp":"120/80","pulseBpm":72,"tempC":37.0,"weightKg":null,
 *   "heightCm":null,"spo2":98,"notes":""}` — all fields optional,
 * nulls omitted. Returns null when every field is blank.
 */
export interface VitalsForm {
  bp: string;
  pulseBpm: string;
  tempC: string;
  weightKg: string;
  heightCm: string;
  spo2: string;
  notes: string;
}

export function buildVitalsJson(vitals: VitalsForm): string | null {
  const num = (v: string): number | undefined => {
    const n = Number(v.trim());
    return v.trim() === '' || !Number.isFinite(n) ? undefined : n;
  };
  const out: Record<string, string | number> = {};
  if (vitals.bp.trim() !== '') out.bp = vitals.bp.trim();
  const pulse = num(vitals.pulseBpm);
  if (pulse !== undefined) out.pulseBpm = pulse;
  const temp = num(vitals.tempC);
  if (temp !== undefined) out.tempC = temp;
  const weight = num(vitals.weightKg);
  if (weight !== undefined) out.weightKg = weight;
  const height = num(vitals.heightCm);
  if (height !== undefined) out.heightCm = height;
  const spo2 = num(vitals.spo2);
  if (spo2 !== undefined) out.spo2 = spo2;
  if (vitals.notes.trim() !== '') out.notes = vitals.notes.trim();
  return Object.keys(out).length === 0 ? null : JSON.stringify(out);
}

/** Parse a stored vitalsJson for display; null when it is not JSON. */
function parseVitalsJson(raw: string | null | undefined): Record<string, unknown> | null {
  if (!raw) return null;
  try {
    const parsed: unknown = JSON.parse(raw);
    return parsed && typeof parsed === 'object' && !Array.isArray(parsed)
      ? (parsed as Record<string, unknown>)
      : null;
  } catch {
    return null;
  }
}

const VITALS_LABELS: Record<string, string> = {
  bp: 'hospitalBookings.visits.vitals.bp',
  pulseBpm: 'hospitalBookings.visits.vitals.pulseBpm',
  tempC: 'hospitalBookings.visits.vitals.tempC',
  weightKg: 'hospitalBookings.visits.vitals.weightKg',
  heightCm: 'hospitalBookings.visits.vitals.heightCm',
  spo2: 'hospitalBookings.visits.vitals.spo2',
  notes: 'hospitalBookings.visits.vitals.notes',
};

function itemRowSchema(t: TFunction) {
  return z.object({
    medicationName: z
      .string()
      .trim()
      .min(1, { error: t('hospitalBookings.visits.items.medicationNameRequired') }),
    dosage: z.string().trim().min(1, { error: t('hospitalBookings.visits.items.dosageRequired') }),
    frequency: z.string().optional(),
    duration: z.string().optional(),
    instructions: z.string().optional(),
  });
}

function visitSchema(t: TFunction) {
  return z.object({
    diagnosis: z.string().trim().min(1, { error: t('hospitalBookings.visits.diagnosisRequired') }),
    chiefComplaint: z.string().optional(),
    clinicalNotes: z.string().optional(),
    vitals: z.object({
      bp: z.string(),
      pulseBpm: z.string(),
      tempC: z.string(),
      weightKg: z.string(),
      heightCm: z.string(),
      spo2: z.string(),
      notes: z.string(),
    }),
    generalInstructions: z.string().optional(),
    followUpDate: z.string(),
    // Items may be empty (A19) — the backend still creates a prescription.
    items: z.array(itemRowSchema(t)),
  });
}

type VisitFormValues = z.infer<ReturnType<typeof visitSchema>>;

function completeVisitErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.status === 409 && e.code === 'CONFLICT') return 'hospitalBookings.visits.alreadyRecorded';
    if (e.status === 409) return 'hospitalBookings.visits.invalidStatus';
    if (e.status === 404) return 'hospitalBookings.visits.bookingNotFound';
    if (e.status === 403) return 'hospitalBookings.visits.forbidden';
    if (e.status === 400) return 'hospitalBookings.visits.validationError';
  }
  return null;
}

export function VisitPage() {
  const { id: bookingId = '' } = useParams();
  // Keyed by booking: the visit / prescription state never leaks from one
  // booking to the next when the route param changes in place.
  return <VisitPageContent key={bookingId} bookingId={bookingId} />;
}

function VisitPageContent({ bookingId }: { bookingId: string }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const user = useAuthStore((s) => s.user);

  const [visit, setVisit] = useState<ClinicalVisitResponse | null>(null);
  // The latest prescription returned by the server (create / item calls);
  // null = use the one of the visit as loaded.
  const [prescriptionOverride, setPrescriptionOverride] = useState<VisitPrescriptionDto | null>(null);
  const [itemDialog, setItemDialog] = useState<
    { mode: 'add' } | { mode: 'edit'; item: VisitPrescriptionItemDto } | null
  >(null);
  const [deleteItem, setDeleteItem] = useState<VisitPrescriptionItemDto | null>(null);

  const bookingQuery = useQuery({
    queryKey: ['hospital-bookings', 'booking', bookingId],
    queryFn: () => bookingsApi.getBooking(bookingId),
    enabled: Boolean(bookingId),
  });
  const booking = useMemo(() => extractBooking(bookingQuery.data), [bookingQuery.data]);
  // HospitalClinicalWrite is Doctor-only and the handler admits only the
  // booking's own doctor — the same rule gates print (HospitalVisitPrint).
  const isTreatingDoctor =
    user?.role === 'Doctor' &&
    booking !== null &&
    booking.doctorUserId != null &&
    booking.doctorUserId === user.id;
  const canComplete = booking !== null && isTreatingDoctor && canRecordVisit(booking);

  // A Completed booking already has its visit: find it (clinical history,
  // else the Doctor-scoped visit report) so the treating doctor can print
  // it and, while the history is open to him, amend its prescription.
  // Not needed when the visit was just recorded on this page.
  const scheduledStartUtc = booking?.scheduledStartUtc ?? null;
  const completedVisitQuery = useQuery({
    queryKey: ['hospital-bookings', 'visit-of-booking', bookingId, user?.id ?? ''],
    queryFn: () =>
      findVisitOfBooking(bookingId, booking?.patientId ?? null, user?.id ?? '', scheduledStartUtc ?? ''),
    enabled:
      visit === null &&
      isTreatingDoctor &&
      booking?.status === 'Completed' &&
      scheduledStartUtc !== null &&
      !Number.isNaN(Date.parse(scheduledStartUtc)),
  });
  const historyVisit = visit === null ? (completedVisitQuery.data?.summary ?? null) : null;
  const recorded: RecordedVisit | null = visit
    ? {
        id: visit.id,
        doctorUserId: visit.doctorUserId,
        diagnosis: visit.diagnosis,
        visitedAtUtc: visit.visitedAtUtc,
        chiefComplaint: visit.chiefComplaint,
        clinicalNotes: visit.clinicalNotes,
        prescription: visit.prescription,
      }
    : historyVisit
      ? {
          id: historyVisit.visitId,
          doctorUserId: historyVisit.doctorUserId,
          diagnosis: historyVisit.diagnosis,
          visitedAtUtc: historyVisit.visitDateUtc,
          chiefComplaint: null,
          clinicalNotes: historyVisit.clinicalNotes,
          prescription: historyVisit.prescription,
        }
      : null;
  const recordedVisitId = recorded?.id ?? '';
  const prescription = prescriptionOverride ?? recorded?.prescription ?? null;

  const {
    register,
    control,
    handleSubmit,
    formState: { errors },
  } = useForm<VisitFormValues>({
    resolver: zodResolver(visitSchema(t)),
    defaultValues: {
      diagnosis: '',
      chiefComplaint: '',
      clinicalNotes: '',
      vitals: { bp: '', pulseBpm: '', tempC: '', weightKg: '', heightCm: '', spo2: '', notes: '' },
      generalInstructions: '',
      followUpDate: '',
      items: [],
    },
  });
  const { fields, append, remove } = useFieldArray({ control, name: 'items' });

  const completeVisit = useMutation({
    mutationFn: (request: CompleteVisitRequest) => visitsApi.completeVisit(bookingId, request),
    onSuccess: (data) => {
      setVisit(data);
      setPrescriptionOverride(data.prescription ?? null);
      void queryClient.invalidateQueries({ queryKey: ['hospital-bookings', 'booking', bookingId] });
      notify(t('hospitalBookings.visits.toast.completed'));
    },
    onError: (e) => {
      const key = completeVisitErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
      // Recorded meanwhile (another tab / device): reload the booking so
      // the page switches to the Completed view of that visit.
      if (e instanceof ApiError && e.status === 409 && e.code === 'CONFLICT') {
        void queryClient.invalidateQueries({ queryKey: ['hospital-bookings', 'booking', bookingId] });
      }
    },
  });

  const applyPrescription = (next: VisitPrescriptionDto) => setPrescriptionOverride(next);
  // Lists that show this prescription: the clinical history pages.
  const prescriptionViews = [
    ['hospital-bookings', 'patient-visits'],
    ['hospital-bookings', 'patient-visits-all'],
  ];

  const addItem = useApiMutation<PrescriptionItemRequest, VisitPrescriptionDto>({
    mutationFn: (request) => visitsApi.addPrescriptionItem(recordedVisitId, request),
    invalidate: prescriptionViews,
    success: 'hospitalBookings.visits.toast.itemAdded',
    errorCodes: ITEM_ERROR_CODES,
    onSuccess: (data) => {
      applyPrescription(data);
      setItemDialog(null);
    },
  });

  const updateItem = useApiMutation<
    { itemId: string; request: PrescriptionItemRequest },
    VisitPrescriptionDto
  >({
    mutationFn: ({ itemId, request }) =>
      visitsApi.updatePrescriptionItem(recordedVisitId, itemId, request),
    invalidate: prescriptionViews,
    success: 'hospitalBookings.visits.toast.itemUpdated',
    errorCodes: ITEM_ERROR_CODES,
    onSuccess: (data) => {
      applyPrescription(data);
      setItemDialog(null);
    },
  });

  const removeItem = useApiMutation<string, VisitPrescriptionDto>({
    mutationFn: (itemId) => visitsApi.deletePrescriptionItem(recordedVisitId, itemId),
    invalidate: prescriptionViews,
    success: 'hospitalBookings.visits.toast.itemDeleted',
    errorCodes: ITEM_ERROR_CODES,
    onSuccess: (data) => {
      applyPrescription(data);
      setDeleteItem(null);
    },
  });

  const submit = (values: VisitFormValues) => {
    completeVisit.mutate({
      diagnosis: values.diagnosis.trim(),
      chiefComplaint: values.chiefComplaint?.trim() || null,
      clinicalNotes: values.clinicalNotes?.trim() || null,
      vitalsJson: buildVitalsJson(values.vitals),
      generalInstructions: values.generalInstructions?.trim() || null,
      followUpDateUtc: values.followUpDate ? new Date(values.followUpDate).toISOString() : null,
      prescriptionItems: values.items.map((item) => ({
        medicationName: item.medicationName.trim(),
        dosage: item.dosage.trim(),
        frequency: item.frequency?.trim() || null,
        duration: item.duration?.trim() || null,
        instructions: item.instructions?.trim() || null,
      })),
    });
  };

  const backTo = { to: '/app/hospital-bookings/bookings', label: t('hospitalBookings.visits.back') };

  if (bookingQuery.isLoading) {
    return (
      <>
        <PageHeader back={backTo} title={t('hospitalBookings.visits.title')} />
        <LoadingState minHeight={320} />
      </>
    );
  }
  if (bookingQuery.isError) {
    return (
      <>
        <PageHeader back={backTo} title={t('hospitalBookings.visits.title')} />
        <ErrorState onRetry={() => void bookingQuery.refetch()} />
      </>
    );
  }
  if (!booking) {
    return (
      <>
        <PageHeader back={backTo} title={t('hospitalBookings.visits.title')} />
        <EmptyState
          title={t('hospitalBookings.visits.bookingNotFound', { id: bookingId })}
          action={
            <Button component={RouterLink} to="/app/hospital-bookings/bookings" variant="outlined">
              {t('hospitalBookings.visits.back')}
            </Button>
          }
        />
      </>
    );
  }

  const items = prescription?.items ?? [];
  // Only the doctor who recorded the visit may change its prescription
  // (own-visit rule of the item endpoints) or print it.
  const canEditPrescription =
    recorded !== null && user?.role === 'Doctor' && recorded.doctorUserId === user.id;
  const completedVisit = completedVisitQuery.data ?? null;

  // The booking the visit is recorded against: the faceplate ID band.
  const bookingMeta: PageHeaderMetaItem[] = [
    { id: 'patient', emphasis: true, label: t('hospitalBookings.visits.booking.patient'), value: booking.patientName ?? '—' },
    { id: 'doctor', label: t('hospitalBookings.visits.booking.doctor'), value: booking.doctorName ?? '—' },
    {
      id: 'hospital',
      label: t('hospitalBookings.visits.booking.hospital'),
      value: [booking.hospitalName, booking.departmentName].filter(Boolean).join(' — ') || '—',
    },
    {
      id: 'scheduled',
      label: t('hospitalBookings.visits.booking.scheduledAt'),
      value: <Box component="span" sx={numericSx}>{formatDateTime(booking.scheduledStartUtc, language)}</Box>,
    },
    {
      id: 'status',
      label: t('hospitalBookings.visits.booking.status'),
      value: booking.status ? <BookingStatusChip status={booking.status as BookingStatus} /> : '—',
    },
    {
      id: 'payment',
      label: t('hospitalBookings.visits.booking.payment'),
      value: booking.paymentStatus ? <PaymentStatusBadge status={booking.paymentStatus as BookingPaymentStatus} /> : '—',
    },
  ];

  return (
    <>
      <PageHeader
        back={backTo}
        title={t('hospitalBookings.visits.title')}
        subtitle={t('hospitalBookings.visits.subtitle', {
          booking: booking.bookingNumber ?? booking.id,
        })}
        meta={bookingMeta}
      />

      {/* Role gate: only the booking's treating doctor records, edits or
          prints its visit (HospitalClinicalWrite / HospitalVisitPrint). */}
      {!recorded && !isTreatingDoctor && (
        <Alert severity="info" variant="outlined" sx={{ mb: tokens.sectionGap }}>
          {t('visitsExtra.visit.treatingDoctorOnly')}
        </Alert>
      )}

      {/* Status gate: the form is only offered from CheckedIn, or a
          Confirmed walk-in already paid. Every other status explains why. */}
      {!visit && isTreatingDoctor && !canComplete && booking.status === 'Confirmed' && (
        <Alert severity="info" variant="outlined" sx={{ mb: tokens.sectionGap }}>
          {t('hospitalBookings.visits.mustCheckInFirst')}
        </Alert>
      )}
      {!visit && isTreatingDoctor && booking.status === 'Completed' && (
        <Box sx={{ mb: tokens.sectionGap, pb: 2, borderBottom: '1px solid', borderColor: 'divider' }}>
            <Stack sx={{ gap: 1.5 }}>
              <Typography variant="body2">{t('hospitalBookings.visits.alreadyCompleted')}</Typography>
              {completedVisitQuery.isLoading && <LoadingState minHeight={80} />}
              {completedVisitQuery.isError && (
                <ErrorState
                  minHeight={120}
                  title={t('visitsExtra.visit.visitLookupFailed')}
                  description={apiErrorMessage(completedVisitQuery.error, t)}
                  onRetry={() => void completedVisitQuery.refetch()}
                />
              )}
              {completedVisitQuery.isSuccess && completedVisit === null && (
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {t('visitsExtra.visit.visitNotListed')}
                </Typography>
              )}
              {/* Clinical history no longer open to him: the visit id comes
                  from the report, so only printing is possible. */}
              {completedVisit && completedVisit.summary === null && (
                <Stack
                  direction={{ xs: 'column', sm: 'row' }}
                  sx={{ gap: 1.5, alignItems: { sm: 'center' }, justifyContent: 'space-between' }}
                >
                  <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                    {t('visitsExtra.visit.printOnlyHint')}
                  </Typography>
                  <VisitPrintMenu
                    visitId={completedVisit.visitId}
                    bookingNumber={completedVisit.bookingNumber ?? booking.bookingNumber ?? null}
                  />
                </Stack>
              )}
            </Stack>
        </Box>
      )}
      {!visit &&
        isTreatingDoctor &&
        !canComplete &&
        (booking.status === 'Cancelled' || booking.status === 'NoShow') && (
          <Alert severity="warning" variant="outlined" sx={{ mb: tokens.sectionGap }}>
            {t('hospitalBookings.visits.cannotCompleteTerminal')}
          </Alert>
        )}
      {!visit && isTreatingDoctor && booking.status === 'PendingPayment' && (
        <Alert severity="info" variant="outlined" sx={{ mb: tokens.sectionGap }}>
          {t('hospitalBookings.visits.pendingPaymentNote')}
        </Alert>
      )}

      {!visit && canComplete && (
        <WorkSection title={t('hospitalBookings.visits.form.title')} sx={{ mb: tokens.sectionGap }}>
            <form noValidate onSubmit={(e) => void handleSubmit(submit)(e)}>
              <Stack sx={{ gap: 2, pt: 1, maxWidth: 960 }}>
                <TextField
                  label={t('hospitalBookings.visits.form.diagnosis')}
                  required
                  fullWidth
                  multiline
                  minRows={2}
                  slotProps={{ htmlInput: { maxLength: LIMITS.diagnosis, dir: 'auto' } }}
                  {...register('diagnosis')}
                  error={Boolean(errors.diagnosis)}
                  helperText={errors.diagnosis?.message}
                />
                <TextField
                  label={t('hospitalBookings.visits.form.chiefComplaint')}
                  fullWidth
                  multiline
                  minRows={2}
                  slotProps={{ htmlInput: { maxLength: LIMITS.chiefComplaint, dir: 'auto' } }}
                  {...register('chiefComplaint')}
                />
                <TextField
                  label={t('hospitalBookings.visits.form.clinicalNotes')}
                  fullWidth
                  multiline
                  minRows={3}
                  slotProps={{ htmlInput: { maxLength: LIMITS.clinicalNotes, dir: 'auto' } }}
                  {...register('clinicalNotes')}
                />

                <SubHeading>{t('hospitalBookings.visits.vitals.title')}</SubHeading>
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {t('hospitalBookings.visits.vitals.hint')}
                </Typography>
                <Grid container spacing={1.5}>
                  <Grid size={{ xs: 6, sm: 4 }}>
                    <TextField
                      label={t('hospitalBookings.visits.vitals.bp')}
                      fullWidth
                      placeholder="120/80"
                      {...register('vitals.bp')}
                    />
                  </Grid>
                  <Grid size={{ xs: 6, sm: 4 }}>
                    <TextField
                      label={t('hospitalBookings.visits.vitals.pulseBpm')}
                      fullWidth
                      type="number"
                      {...register('vitals.pulseBpm')}
                    />
                  </Grid>
                  <Grid size={{ xs: 6, sm: 4 }}>
                    <TextField
                      label={t('hospitalBookings.visits.vitals.tempC')}
                      fullWidth
                      type="number"
                      slotProps={{ htmlInput: { step: '0.1' } }}
                      {...register('vitals.tempC')}
                    />
                  </Grid>
                  <Grid size={{ xs: 6, sm: 4 }}>
                    <TextField
                      label={t('hospitalBookings.visits.vitals.weightKg')}
                      fullWidth
                      type="number"
                      slotProps={{ htmlInput: { step: '0.1' } }}
                      {...register('vitals.weightKg')}
                    />
                  </Grid>
                  <Grid size={{ xs: 6, sm: 4 }}>
                    <TextField
                      label={t('hospitalBookings.visits.vitals.heightCm')}
                      fullWidth
                      type="number"
                      {...register('vitals.heightCm')}
                    />
                  </Grid>
                  <Grid size={{ xs: 6, sm: 4 }}>
                    <TextField
                      label={t('hospitalBookings.visits.vitals.spo2')}
                      fullWidth
                      type="number"
                      {...register('vitals.spo2')}
                    />
                  </Grid>
                  <Grid size={{ xs: 12 }}>
                    <TextField
                      label={t('hospitalBookings.visits.vitals.notes')}
                      fullWidth
                      {...register('vitals.notes')}
                    />
                  </Grid>
                </Grid>

                <TextField
                  label={t('hospitalBookings.visits.form.generalInstructions')}
                  fullWidth
                  multiline
                  minRows={2}
                  slotProps={{ htmlInput: { maxLength: LIMITS.generalInstructions, dir: 'auto' } }}
                  {...register('generalInstructions')}
                />
                <TextField
                  label={t('hospitalBookings.visits.form.followUpDate')}
                  fullWidth
                  type="datetime-local"
                  slotProps={{ inputLabel: { shrink: true } }}
                  {...register('followUpDate')}
                />

                <SubHeading>{t('hospitalBookings.visits.items.title')}</SubHeading>
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {t('hospitalBookings.visits.items.hint')}
                </Typography>
                {errors.items?.message && <Alert severity="error">{errors.items.message}</Alert>}
                <Stack sx={{ gap: 0.5, alignItems: 'flex-start' }}>
                  <Button
                    variant="outlined"
                    size="small"
                    disabled={fields.length >= LIMITS.items}
                    onClick={() =>
                      append({
                        medicationName: '',
                        dosage: '',
                        frequency: '',
                        duration: '',
                        instructions: '',
                      })
                    }
                  >
                    {t('hospitalBookings.visits.items.add')}
                  </Button>
                </Stack>
                {fields.map((field, index) => (
                  <Stack
                    key={field.id}
                    sx={{ gap: 1.5, py: 1.5, borderTop: '1px solid', borderColor: 'surface.line2' }}
                  >
                    <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
                      <Typography variant="body2" sx={{ ...numericSx, color: 'text.secondary' }}>{index + 1}</Typography>
                      <IconButton
                        size="small"
                        color="error"
                        aria-label={t('hospitalBookings.visits.items.remove')}
                        onClick={() => remove(index)}
                      >
                        <DeleteOutlined />
                      </IconButton>
                    </Stack>
                    <Stack direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5 }}>
                      <TextField
                        label={t('hospitalBookings.visits.items.medicationName')}
                        required
                        fullWidth
                        slotProps={{ htmlInput: { maxLength: LIMITS.medicationName, dir: 'auto' } }}
                        {...register(`items.${index}.medicationName`)}
                        error={Boolean(errors.items?.[index]?.medicationName)}
                        helperText={errors.items?.[index]?.medicationName?.message}
                      />
                      <TextField
                        label={t('hospitalBookings.visits.items.dosage')}
                        required
                        fullWidth
                        slotProps={{ htmlInput: { maxLength: LIMITS.dosage, dir: 'auto' } }}
                        {...register(`items.${index}.dosage`)}
                        error={Boolean(errors.items?.[index]?.dosage)}
                        helperText={errors.items?.[index]?.dosage?.message}
                      />
                    </Stack>
                    <Stack direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5 }}>
                      <TextField
                        label={t('hospitalBookings.visits.items.frequency')}
                        fullWidth
                        slotProps={{ htmlInput: { maxLength: LIMITS.frequency, dir: 'auto' } }}
                        {...register(`items.${index}.frequency`)}
                      />
                      <TextField
                        label={t('hospitalBookings.visits.items.duration')}
                        fullWidth
                        slotProps={{ htmlInput: { maxLength: LIMITS.duration, dir: 'auto' } }}
                        {...register(`items.${index}.duration`)}
                      />
                      <TextField
                        label={t('hospitalBookings.visits.items.instructions')}
                        fullWidth
                        slotProps={{ htmlInput: { maxLength: LIMITS.instructions, dir: 'auto' } }}
                        {...register(`items.${index}.instructions`)}
                      />
                    </Stack>
                  </Stack>
                ))}

                <Stack direction="row" sx={{ gap: 1, justifyContent: 'flex-end' }}>
                  <Button type="submit" variant="contained" disabled={completeVisit.isPending}>
                    {t('hospitalBookings.visits.form.submit')}
                  </Button>
                </Stack>
              </Stack>
            </form>
        </WorkSection>
      )}

      {/* After the visit exists: summary + prescription management. */}
      {recorded && (
        <WorkSection
          title={
            <Box component="span" sx={{ display: 'inline-flex', alignItems: 'center', gap: 1, flexWrap: 'wrap' }}>
              {t('hospitalBookings.visits.completed.title')}
              <StatusBadge tone="success" indicator="dot" label={t('hospitalBookings.visits.completed.completedChip')} />
            </Box>
          }
          action={
            canEditPrescription ? (
              <VisitPrintMenu
                visitId={recorded.id}
                bookingNumber={booking.bookingNumber ?? null}
                prescriptionNumber={prescription?.prescriptionNumber ?? null}
              />
            ) : undefined
          }
          sx={{ mb: tokens.sectionGap }}
        >
            <Stack sx={{ gap: 2, pt: 1 }}>
              <Grid container spacing={2}>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <Field label={t('hospitalBookings.visits.completed.diagnosis')} value={recorded.diagnosis} />
                </Grid>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <Field
                    label={t('hospitalBookings.visits.completed.visitedAt')}
                    value={formatDateTime(recorded.visitedAtUtc, language)}
                    numeric
                  />
                </Grid>
                {recorded.chiefComplaint && (
                  <Grid size={{ xs: 12 }}>
                    <Field
                      label={t('hospitalBookings.visits.completed.chiefComplaint')}
                      value={recorded.chiefComplaint}
                    />
                  </Grid>
                )}
                {recorded.clinicalNotes && (
                  <Grid size={{ xs: 12 }}>
                    <Field
                      label={t('hospitalBookings.visits.completed.clinicalNotes')}
                      value={recorded.clinicalNotes}
                    />
                  </Grid>
                )}
                {prescription && (
                  <Grid size={{ xs: 12, sm: 6 }}>
                    <Field
                      label={t('hospitalBookings.visits.completed.prescriptionNumber')}
                      value={prescription.prescriptionNumber}
                      numeric
                    />
                  </Grid>
                )}
              </Grid>

              <SubHeading>{t('hospitalBookings.visits.items.title')}</SubHeading>
              {items.length === 0 ? (
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {t('hospitalBookings.visits.items.empty')}
                </Typography>
              ) : (
                <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
                  {items.map((item) => (
                    <Box component="li" key={item.id} sx={{ py: 1.25, borderBottom: '1px solid', borderColor: 'surface.line2', '&:last-of-type': { borderBottom: 0 } }}>
                        <Stack direction="row" sx={{ gap: 1, alignItems: 'center' }}>
                          <Box sx={{ flex: 1, minWidth: 0 }}>
                            <Typography variant="body2" dir="auto" sx={{ fontWeight: 600 }}>
                              {item.medicationName}
                            </Typography>
                            <Typography variant="body2" dir="auto" sx={{ color: 'text.secondary' }}>
                              {[item.dosage, item.frequency, item.duration, item.instructions]
                                .filter(Boolean)
                                .join(' · ')}
                            </Typography>
                          </Box>
                          {canEditPrescription && (
                            <>
                              <IconButton
                                size="small"
                                aria-label={t('hospitalBookings.visits.items.edit')}
                                onClick={() => setItemDialog({ mode: 'edit', item })}
                              >
                                <EditOutlined />
                              </IconButton>
                              <IconButton
                                size="small"
                                color="error"
                                aria-label={t('hospitalBookings.visits.items.delete')}
                                onClick={() => setDeleteItem(item)}
                              >
                                <DeleteOutlined />
                              </IconButton>
                            </>
                          )}
                        </Stack>
                    </Box>
                  ))}
                </Box>
              )}
              {canEditPrescription && (
                <Stack direction="row">
                  <Button
                    variant="outlined"
                    size="small"
                    disabled={addItem.isPending}
                    onClick={() => setItemDialog({ mode: 'add' })}
                  >
                    {t('hospitalBookings.visits.items.add')}
                  </Button>
                </Stack>
              )}
            </Stack>
        </WorkSection>
      )}

      {itemDialog && recorded && canEditPrescription && (
        <PrescriptionItemDialog
          open
          loading={addItem.isPending || updateItem.isPending}
          initial={itemDialog.mode === 'edit' ? itemDialog.item : null}
          onClose={() => setItemDialog(null)}
          onConfirm={(request) => {
            if (itemDialog.mode === 'edit') {
              updateItem.mutate({ itemId: itemDialog.item.id, request });
            } else {
              addItem.mutate(request);
            }
          }}
        />
      )}
      {deleteItem && (
        <ConfirmDialog
          open
          title={t('hospitalBookings.visits.items.deleteTitle')}
          message={t('hospitalBookings.visits.items.deleteMessage', {
            name: deleteItem.medicationName,
          })}
          destructive
          loading={removeItem.isPending}
          onClose={() => setDeleteItem(null)}
          onConfirm={() => removeItem.mutate(deleteItem.id)}
        />
      )}
    </>
  );
}

function Field({ label, value, numeric = false }: { label: string; value: string; numeric?: boolean }) {
  return (
    <Box>
      <Typography variant="caption" sx={{ color: 'text.secondary' }}>
        {label}
      </Typography>
      <Typography variant="body2" dir="auto" sx={{ mt: 0.5, whiteSpace: 'pre-line', overflowWrap: 'anywhere', ...(numeric ? numericSx : {}) }}>
        {value}
      </Typography>
    </Box>
  );
}

/** A heading inside a work section (vitals, medicines): sentence case over a hairline. */
function SubHeading({ children }: { children: string }) {
  return (
    <Typography
      component="h3"
      variant="subtitle2"
      sx={{ fontWeight: 600, pt: 1.5, borderTop: '1px solid', borderColor: 'divider' }}
    >
      {children}
    </Typography>
  );
}

/**
 * Add / edit one prescription item. Hospital items have no type flag
 * (unlike consultation items) — plain medication rows: name + dosage
 * required, frequency / duration / instructions optional. Edit is a
 * FULL replace (§8.3): omitting an optional field clears it.
 */
function PrescriptionItemDialog({
  open,
  loading,
  initial,
  onClose,
  onConfirm,
}: {
  open: boolean;
  loading: boolean;
  initial: VisitPrescriptionItemDto | null;
  onClose: () => void;
  onConfirm: (request: PrescriptionItemRequest) => void;
}) {
  const { t } = useTranslation();
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<z.infer<ReturnType<typeof itemRowSchema>>>({
    resolver: zodResolver(itemRowSchema(t)),
    defaultValues: {
      medicationName: initial?.medicationName ?? '',
      dosage: initial?.dosage ?? '',
      frequency: initial?.frequency ?? '',
      duration: initial?.duration ?? '',
      instructions: initial?.instructions ?? '',
    },
  });
  const submit = (values: z.infer<ReturnType<typeof itemRowSchema>>) => {
    onConfirm({
      medicationName: values.medicationName.trim(),
      dosage: values.dosage.trim(),
      frequency: values.frequency?.trim() || null,
      duration: values.duration?.trim() || null,
      instructions: values.instructions?.trim() || null,
    });
  };
  return (
    <Dialog open={open} onClose={loading ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {initial
          ? t('hospitalBookings.visits.items.editTitle')
          : t('hospitalBookings.visits.items.addTitle')}
      </DialogTitle>
      <form noValidate onSubmit={(e) => void handleSubmit(submit)(e)}>
        <DialogContent>
          <Stack sx={{ gap: 2, pt: 0.5 }}>
            <TextField
              label={t('hospitalBookings.visits.items.medicationName')}
              required
              fullWidth
              slotProps={{ htmlInput: { maxLength: LIMITS.medicationName, dir: 'auto' } }}
              {...register('medicationName')}
              error={Boolean(errors.medicationName)}
              helperText={errors.medicationName?.message}
            />
            <TextField
              label={t('hospitalBookings.visits.items.dosage')}
              required
              fullWidth
              slotProps={{ htmlInput: { maxLength: LIMITS.dosage, dir: 'auto' } }}
              {...register('dosage')}
              error={Boolean(errors.dosage)}
              helperText={errors.dosage?.message}
            />
            <TextField
              label={t('hospitalBookings.visits.items.frequency')}
              fullWidth
              slotProps={{ htmlInput: { maxLength: LIMITS.frequency, dir: 'auto' } }}
              {...register('frequency')}
            />
            <TextField
              label={t('hospitalBookings.visits.items.duration')}
              fullWidth
              slotProps={{ htmlInput: { maxLength: LIMITS.duration, dir: 'auto' } }}
              {...register('duration')}
            />
            <TextField
              label={t('hospitalBookings.visits.items.instructions')}
              fullWidth
              multiline
              minRows={2}
              slotProps={{ htmlInput: { maxLength: LIMITS.instructions, dir: 'auto' } }}
              {...register('instructions')}
            />
          </Stack>
        </DialogContent>
        <DialogActions sx={{ px: 3, pb: 2 }}>
          <Button variant="outlined" onClick={onClose} disabled={loading}>
            {t('common.cancel')}
          </Button>
          <Button type="submit" variant="contained" disabled={loading}>
            {t('common.save')}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}

/**
 * Print-friendly rendering of the printVisit JSON payload (§8.5) —
 * the on-screen print view (window.print hides everything outside
 * #visit-print-sheet). The server also renders the same visit as a PDF
 * (GET /visits/{id}/print.pdf, the "Download visit report" action).
 * Used by VisitPrintMenu (VisitPage and PatientVisitsPage).
 */
export function VisitPrintSheet({ data }: { data: VisitPrintData }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const theme = useTheme();
  const vitals = parseVitalsJson(data.vitalsJson);
  const ink = theme.palette.common.black;
  const paper = theme.palette.common.white;
  return (
    <Box id="visit-print-sheet">
      {/* Paper is printed black on white whatever the screen theme (the
          deep-blue theme's light text would vanish on white paper). */}
      <style>
        {`@media print {
          body * { visibility: hidden !important; }
          #visit-print-sheet, #visit-print-sheet * { visibility: visible !important; color: ${ink} !important; }
          #visit-print-sheet { position: absolute; inset: 0; padding: 16px; background-color: ${paper} !important; }
        }`}
      </style>
      <Stack sx={{ gap: 2 }}>
        <Box sx={{ display: 'flex', gap: 1, alignItems: 'center' }}>
          <MedicalInformationOutlined color="primary" />
          <Typography variant="h6" sx={{ flex: 1 }}>
            {data.hospitalName || t('hospitalBookings.visits.print.title')}
          </Typography>
        </Box>
        <Grid container spacing={2}>
          <Grid size={{ xs: 12, sm: 6 }}>
            <Field
              label={t('hospitalBookings.visits.print.hospital')}
              value={[data.hospitalName, data.hospitalAddress].filter(Boolean).join(' — ') || '—'}
            />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <Field
              label={t('hospitalBookings.visits.print.hospitalPhone')}
              value={data.hospitalPhone ?? '—'}
            />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <Field
              label={t('hospitalBookings.visits.print.department')}
              value={[data.departmentName, data.roomNumber].filter(Boolean).join(' — ') || '—'}
            />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <Field label={t('hospitalBookings.visits.print.doctor')} value={data.doctorName} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <Field
              label={t('hospitalBookings.visits.print.patient')}
              value={data.patientName ?? '—'}
            />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <Field
              label={t('hospitalBookings.visits.print.bookingNumber')}
              value={data.bookingNumber || '—'}
            />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <Field
              label={t('hospitalBookings.visits.print.visitDate')}
              value={formatDateTime(data.visitDateUtc, language)}
            />
          </Grid>
          {data.completedAtUtc && (
            <Grid size={{ xs: 12, sm: 6 }}>
              <Field
                label={t('hospitalBookings.visits.print.completedAt')}
                value={formatDateTime(data.completedAtUtc, language)}
              />
            </Grid>
          )}
        </Grid>
        {data.chiefComplaint && (
          <Field
            label={t('hospitalBookings.visits.print.chiefComplaint')}
            value={data.chiefComplaint}
          />
        )}
        <Field label={t('hospitalBookings.visits.print.diagnosis')} value={data.diagnosis} />
        {data.clinicalNotes && (
          <Field
            label={t('hospitalBookings.visits.print.clinicalNotes')}
            value={data.clinicalNotes}
          />
        )}
        {vitals ? (
          <Box>
            <Typography variant="caption" sx={{ color: 'text.secondary' }}>
              {t('hospitalBookings.visits.vitals.title')}
            </Typography>
            <Stack sx={{ gap: 0.5, mt: 0.5 }}>
              {Object.entries(vitals).map(([key, value]) => (
                <Typography key={key} variant="body2">
                  {t(VITALS_LABELS[key] ?? 'hospitalBookings.visits.vitals.notes')}:{' '}
                  {typeof value === 'string' || typeof value === 'number' ? String(value) : '—'}
                </Typography>
              ))}
            </Stack>
          </Box>
        ) : (
          data.vitalsJson && (
            <Field
              label={t('hospitalBookings.visits.vitals.title')}
              value={data.vitalsJson}
            />
          )
        )}
        {data.prescriptionNumber && (
          <Field
            label={t('hospitalBookings.visits.print.prescriptionNumber')}
            value={data.prescriptionNumber}
          />
        )}
        <Box>
          <Typography variant="caption" sx={{ color: 'text.secondary' }}>
            {t('hospitalBookings.visits.print.prescriptionItems')}
          </Typography>
          {(data.prescriptionItems ?? []).length > 0 ? (
            <Box component="ul" sx={{ m: 0, mt: 0.5, ps: 2.5 }}>
              {(data.prescriptionItems ?? []).map((item, i) => (
                <Typography key={item.id ?? `${item.medicationName}-${i}`} component="li" variant="body2">
                  {[item.medicationName, item.dosage, item.frequency, item.duration, item.instructions]
                    .filter(Boolean)
                    .join(' · ')}
                </Typography>
              ))}
            </Box>
          ) : (
            <Typography variant="body2" sx={{ color: 'text.secondary', mt: 0.5 }}>
              {t('hospitalBookings.visits.items.empty')}
            </Typography>
          )}
        </Box>
        {data.generalInstructions && (
          <Field
            label={t('hospitalBookings.visits.print.generalInstructions')}
            value={data.generalInstructions}
          />
        )}
        {data.followUpDateUtc && (
          <Field
            label={t('hospitalBookings.visits.print.followUpDate')}
            value={formatDate(data.followUpDateUtc, language)}
          />
        )}
        <Box sx={{ display: 'flex', alignItems: 'center', gap: 1 }}>
          <MedicationOutlined color="primary" />
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>
            {t('hospitalBookings.visits.print.footer')}
          </Typography>
        </Box>
      </Stack>
    </Box>
  );
}

/**
 * Print actions for one visit (policy `HospitalVisitPrint`; the handler
 * serves only the visit's treating doctor — render this only for him).
 * One "Print" button opens a menu: the visit report as an on-screen
 * sheet or a server PDF, and the prescription in the shared
 * PrintableDocument preview (A4 page or 58 / 80 mm thermal roll) or a
 * server PDF. `prescriptionNumber === null` means the visit has no
 * prescription (the two prescription entries are hidden); `undefined`
 * means it is not known here (entries shown, a missing prescription
 * answers 404 RESOURCE_NOT_FOUND).
 *
 * Every print is audited by the server, and a prescription item may
 * have changed since the last look, so nothing printed is served from
 * the cache.
 *
 * Shared with PatientVisitsPage.
 */
export function VisitPrintMenu({
  visitId,
  bookingNumber,
  prescriptionNumber,
}: {
  visitId: string;
  bookingNumber: string | null;
  prescriptionNumber?: string | null;
}) {
  const { t } = useTranslation();
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const [dialog, setDialog] = useState<'visit' | 'prescription' | null>(null);
  const hasPrescription = prescriptionNumber !== null;
  const menuId = `visit-print-menu-${visitId}`;

  const visitPrint = useQuery({
    queryKey: ['hospital-bookings', 'visit-print', visitId],
    queryFn: () => visitsApi.printVisit(visitId),
    enabled: dialog === 'visit',
    staleTime: 0,
    gcTime: 0,
    refetchOnWindowFocus: false,
  });

  // The server names the files visit-report-{bookingNumber}.pdf and
  // prescription-{prescriptionNumber}.pdf; blob responses do not expose
  // Content-Disposition here, so the same names are rebuilt.
  const visitPdf = useApiMutation<void, Blob>({
    mutationFn: () => visitsApi.printVisitPdf(visitId),
    errorCodes: PRINT_ERROR_CODES,
    onSuccess: (blob) => saveBlob(blob, `visit-report-${bookingNumber || visitId}.pdf`),
  });

  const prescriptionPdf = useApiMutation<void, Blob>({
    mutationFn: () => visitsApi.printPrescriptionPdf(visitId),
    errorCodes: PRINT_ERROR_CODES,
    onSuccess: (blob) =>
      saveBlob(blob, `prescription-${prescriptionNumber || bookingNumber || visitId}.pdf`),
  });

  const pdfBusy = visitPdf.isPending || prescriptionPdf.isPending;
  const choose = (action: () => void) => () => {
    setAnchor(null);
    action();
  };

  return (
    <>
      <Button
        variant="outlined"
        size="small"
        startIcon={<LocalPrintshopOutlined />}
        endIcon={<ArrowDropDown />}
        aria-haspopup="menu"
        aria-expanded={anchor !== null}
        aria-controls={anchor !== null ? menuId : undefined}
        disabled={pdfBusy}
        onClick={(e: MouseEvent<HTMLElement>) => setAnchor(e.currentTarget)}
        sx={{ flexShrink: 0, whiteSpace: 'nowrap' }}
      >
        {pdfBusy ? t('visitsExtra.print.downloading') : t('hospitalBookings.visits.print.open')}
      </Button>
      <Menu
        id={menuId}
        anchorEl={anchor}
        open={anchor !== null}
        onClose={() => setAnchor(null)}
        slotProps={{ list: { 'aria-label': t('visitsExtra.print.menu') } }}
      >
        <MenuItem onClick={choose(() => setDialog('visit'))}>
          <ListItemIcon>
            <LocalPrintshopOutlined fontSize="small" />
          </ListItemIcon>
          <ListItemText>{t('visitsExtra.print.visitSheet')}</ListItemText>
        </MenuItem>
        <MenuItem onClick={choose(() => visitPdf.mutate())}>
          <ListItemIcon>
            <PictureAsPdfOutlined fontSize="small" />
          </ListItemIcon>
          <ListItemText>{t('visitsExtra.print.visitPdf')}</ListItemText>
        </MenuItem>
        {hasPrescription && (
          <MenuItem onClick={choose(() => setDialog('prescription'))}>
            <ListItemIcon>
              <ReceiptLongOutlined fontSize="small" />
            </ListItemIcon>
            <ListItemText>{t('visitsExtra.print.prescriptionSheet')}</ListItemText>
          </MenuItem>
        )}
        {hasPrescription && (
          <MenuItem onClick={choose(() => prescriptionPdf.mutate())}>
            <ListItemIcon>
              <PictureAsPdfOutlined fontSize="small" />
            </ListItemIcon>
            <ListItemText>{t('visitsExtra.print.prescriptionPdf')}</ListItemText>
          </MenuItem>
        )}
      </Menu>

      {dialog === 'visit' && (
        <Dialog open fullWidth maxWidth="md" onClose={() => setDialog(null)}>
          <FormDialogHeader title={t('hospitalBookings.visits.print.title')} onClose={() => setDialog(null)} />
          <DialogContent>
            {visitPrint.isPending && <LoadingState minHeight={200} />}
            {visitPrint.isError && (
              <ErrorState
                minHeight={200}
                description={apiErrorMessage(visitPrint.error, t, PRINT_ERROR_CODES)}
                onRetry={() => void visitPrint.refetch()}
              />
            )}
            {visitPrint.data && <VisitPrintSheet data={visitPrint.data} />}
          </DialogContent>
          <DialogActions sx={{ px: 3, pb: 2 }}>
            <Button variant="outlined" onClick={() => setDialog(null)}>
              {t('common.close')}
            </Button>
            <Button
              variant="contained"
              startIcon={<LocalPrintshopOutlined />}
              disabled={!visitPrint.data}
              onClick={() => window.print()}
            >
              {t('hospitalBookings.visits.print.print')}
            </Button>
          </DialogActions>
        </Dialog>
      )}

      {/* The prescription PrintableDocument: the app's shared preview
          (A4 or the server's thermal lines for 58 / 80 mm paper, printed
          alone, black on white whatever the theme). */}
      {dialog === 'prescription' && (
        <PrintableDocumentDialog
          open
          onClose={() => setDialog(null)}
          queryKey={['hospital-bookings', 'visit-prescription-print', visitId]}
          load={(columns) => visitsApi.printPrescription(visitId, columns)}
          errorCodes={PRINT_ERROR_CODES}
          initialLayout="a4"
        />
      )}
    </>
  );
}
