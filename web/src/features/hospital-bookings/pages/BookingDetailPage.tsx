import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState, type ReactNode } from 'react';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  DialogTitle,
  Link as MuiLink,
  Stack,
  TextField,
  Typography,
  MenuItem,
} from '@mui/material';
import { Link as RouterLink, useParams } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '@/shared/api/errors';
import { PageHeader, type PageHeaderMetaItem } from '@/shared/components/PageHeader';
import { ltrIsolateSx, numericSx, tokens } from '@/shared/theme/theme';
import { useTheme } from '@mui/material/styles';
import { EmptyState } from '@/shared/components/EmptyState';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { ApprovalCodeInput, IssueApprovalCodeDialog } from '@/shared/components/ApprovalCode';
import { REFUND_CODE_ERRORS } from '@/shared/i18n/locales/modules/refundCodes';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { frontDeskApi, frontDeskKeys } from '@/features/front-desk/api/frontDeskApi';
import { saveBlob } from '@/features/reports/api/reportsApi';
import PrintOutlined from '@mui/icons-material/PrintOutlined';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useToast } from '@/shared/components/toastContext';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatFee, formatMoney, shortId } from '@/shared/utils/format';
import { bookingsApi } from '../api/bookingsApi';
import { directoryApi, hospitalBookingsKeys } from '../api/directoryApi';
import type {
  BookingHistoryDto,
  BookingResponse,
  CancelBookingRequest,
  RescheduleBookingRequest,
  SwapBookingsRequest,
} from '../api/types';
import { BookingStatusChip, PaymentStatusBadge } from './BookingsPage';
import { RunningBillPanel } from '@/features/billing/components/RunningBillPanel';

/**
 * Backend `HospitalFrontDeskWrite` (check-in, no-show, reschedule, swap,
 * desk refund) and `HospitalBookingCancel` for staff — TenantAdmin and
 * Reception only; SuperAdmin is in neither policy.
 */
const FRONT_DESK_ROLES = ['TenantAdmin', 'Reception'];
/** Statuses on which the doctor's visit page can be opened. */
const VISIT_STATUSES = ['Confirmed', 'CheckedIn', 'Completed'];
/** The patient-record route (hb-patient-visits) is Doctor + Nurse only. */
const PATIENT_RECORD_ROLES = ['Doctor', 'Nurse'];
/** Running bill readers (backend BillingDeskRead policy) — SuperAdmin is NOT included. */
const BILL_ROLES = ['TenantAdmin', 'Reception'];
/** Receipt readers among staff (backend `HospitalReceiptRead`: Patient, TenantAdmin, Reception). */
const RECEIPT_ROLES = ['TenantAdmin', 'Reception'];
/** Backend `RefundCodeIssuer`: TenantAdmin; Doctor/Nurse only with the admin's per-user grant. */
const CODE_ISSUER_ROLES = ['TenantAdmin', 'Doctor', 'Nurse'];

/** Desk refund error codes (POST /bookings/{id}/desk-refund). */
const DESK_REFUND_ERRORS: Record<string, string> = {
  REFUND_APPROVAL_NOT_PERMITTED: 'deskOps.refund.errors.notPermitted',
  INVALID_STATUS_TRANSITION: 'deskOps.refund.errors.invalidState',
  BOOKING_NOT_FOUND: 'deskOps.refund.errors.notFound',
  // Approval-code mode: missing / locked / wrong code, and a booking changed meanwhile.
  ...REFUND_CODE_ERRORS,
};

/** The backend's 24-hour refund cutoff — same rule as the consultation cancel dialog. */
const REFUND_CUTOFF_MS = 24 * 60 * 60 * 1000;

/**
 * Booking detail — spec §6.3 + the action endpoints (§6.4–§6.8).
 *
 * The timeline is the server `history`, oldest first, rendered
 * verbatim — no event is invented (an entry with no timestamp cannot
 * exist here; every history row carries `occurredAtUtc`).
 *
 * Action gating (spec A2/A3) is enforced in the UI because the backend
 * does NOT enforce the intended flow: check-in is only offered from
 * `Confirmed`, no-show from `Confirmed`/`CheckedIn`, reschedule/swap
 * only from `Confirmed`/`CheckedIn` — the backend would accept
 * check-in/no-show from `PendingPayment` and even re-check-in, so the
 * buttons must not offer those paths. Cancel is hidden for Doctor and
 * Nurse entirely (the backend can never let them cancel, §6.6/A3).
 * The visit link is shown only to a Doctor on his OWN booking
 * (`booking.doctorUserId === session user id`): the hb-visit route is
 * Doctor-only, and GetBookingById has no Doctor ownership check, so
 * another doctor's booking opens here and the backend would 403 the
 * submit — the link is hidden instead. No-show releases the slot, so it
 * is confirmed first.
 * Reschedule/swap only offer SAME-doctor (+ same-department) targets
 * (A1 — the backend does not validate the doctor and does not move
 * the booking's doctor fields). The reception-permission flag is read
 * from `GET /hospitals` (§7.8) and shown honestly on reschedule/swap;
 * a 403 `RECEPTION_PERMISSION_DENIED` is surfaced with that context.
 *
 * The 24h cancel line (A12 — wording still owed from Adel) follows the
 * consultation cancel-dialog pattern: the ≥24h / <24h line is computed
 * from `scheduledStartUtc`, plus a staff note that staff cancels are
 * always refund-eligible per the backend (§6.6) — the <24h line
 * describes the patient-side rule, not this cancellation's outcome.
 *
 * The visit itself lives on a separate page (another worker) — this
 * page only links to `/app/hospital-bookings/bookings/:id/visit`.
 * Refunds: an ONLINE-gateway `RefundPending` is approved on the tenant
 * payments page (link for TenantAdmin). A DESK-paid cancelled booking
 * in `RefundPending` (a Reception cancel while the tenant's refund mode
 * is not "Reception allowed") is handed out here with
 * `POST /bookings/{id}/desk-refund` — TenantAdmin always, Reception only
 * when the tenant allows reception refunds (Reception cannot read that
 * setting, so the button stays and a 403 `REFUND_APPROVAL_NOT_PERMITTED`
 * is explained). The endpoint stays allowed while the module is
 * read-only and needs no open cash drawer shift (it joins the caller's
 * open shift when there is one). "Print receipt" downloads
 * `GET /bookings/{id}/receipt.pdf` for the desk roles whenever the
 * backend has a receipt: payment status not `Pending` and a paid time
 * (else 409 `RECEIPT_NOT_AVAILABLE`). For a Doctor or Nurse (the roles of
 * the hb-patient-visits route) the patient links to the patient record
 * (`/app/hospital-bookings/patient-visits?patientId=<patient profile
 * id>`, `BookingResponse.patientId`) — visit history only, never the
 * clinical summary.
 */
export function BookingDetailPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { id = '' } = useParams();
  const { role } = useAccess();
  const userId = useAuthStore((s) => s.user?.id);
  const queryClient = useQueryClient();
  const theme = useTheme();

  const [cancelOpen, setCancelOpen] = useState(false);
  const [noShowOpen, setNoShowOpen] = useState(false);
  const [rescheduleOpen, setRescheduleOpen] = useState(false);
  const [swapOpen, setSwapOpen] = useState(false);
  const [billOpen, setBillOpen] = useState(false);
  const [refundOpen, setRefundOpen] = useState(false);
  const [issueCodeOpen, setIssueCodeOpen] = useState(false);
  const [refundCode, setRefundCode] = useState('');

  const detail = useQuery({
    queryKey: hospitalBookingsKeys.booking(id),
    queryFn: () => bookingsApi.getBooking(id),
    enabled: Boolean(id),
  });
  const hospitals = useQuery({
    queryKey: hospitalBookingsKeys.hospitals(),
    // The booking's hospital name is resolved from this list — fetch
    // the whole directory, not the server default first 10.
    queryFn: () => directoryApi.listHospitals({ pageNumber: 1, pageSize: 100 }),
  });

  const invalidate = (bookingId: string) => {
    void queryClient.invalidateQueries({ queryKey: hospitalBookingsKeys.bookings() });
    void queryClient.invalidateQueries({ queryKey: hospitalBookingsKeys.booking(bookingId) });
  };

  const checkIn = useBookingMutation(
    ({ bookingId }: { bookingId: string }) => bookingsApi.checkIn(bookingId),
    'hospitalBookings.toast.checkedIn',
    invalidate,
  );
  const noShow = useBookingMutation(
    ({ bookingId }: { bookingId: string }) => bookingsApi.noShow(bookingId),
    'hospitalBookings.toast.noShow',
    invalidate,
    { onSuccess: () => setNoShowOpen(false) },
  );
  const cancel = useBookingMutation(
    ({ bookingId, request }: { bookingId: string; request: CancelBookingRequest }) =>
      bookingsApi.cancelBooking(bookingId, request),
    'hospitalBookings.toast.cancelled',
    invalidate,
    { onSuccess: () => setCancelOpen(false), mapError: cancelErrorKey },
  );
  const reschedule = useBookingMutation(
    ({ bookingId, request }: { bookingId: string; request: RescheduleBookingRequest }) =>
      bookingsApi.rescheduleBooking(bookingId, request),
    'hospitalBookings.toast.rescheduled',
    invalidate,
    { onSuccess: () => setRescheduleOpen(false), mapError: actionErrorKey },
  );
  const swap = useBookingMutation(
    ({ request }: { bookingId: string; request: SwapBookingsRequest }) =>
      bookingsApi.swapBookings(request),
    'hospitalBookings.toast.swapped',
    invalidate,
    { onSuccess: () => setSwapOpen(false), mapError: actionErrorKey },
  );

  const deskRefund = useApiMutation({
    mutationFn: (v: { bookingId: string; approvalCode?: string }) => bookingsApi.approveDeskRefund(v.bookingId, v.approvalCode),
    // The refund also leaves the caller's open cash drawer shift.
    invalidate: [hospitalBookingsKeys.bookings(), frontDeskKeys.all],
    success: 'deskOps.refund.done',
    errorCodes: DESK_REFUND_ERRORS,
    onSuccess: () => {
      setRefundOpen(false);
      setRefundCode('');
    },
  });
  const receipt = useApiMutation({
    mutationFn: (booking: BookingResponse) => frontDeskApi.receiptPdf(booking.id),
    errorCodes: { RECEIPT_NOT_AVAILABLE: 'frontDesk.errors.RECEIPT_NOT_AVAILABLE', BOOKING_NOT_FOUND: 'frontDesk.errors.BOOKING_NOT_FOUND' },
    onSuccess: (blob, booking) => saveBlob(blob, `receipt-${booking.bookingNumber}.pdf`),
  });

  const backTo = { to: '/app/hospital-bookings/bookings', label: t('hospitalBookings.detail.back') };

  if (detail.isLoading) {
    return (
      <>
        <PageHeader back={backTo} title={t('hospitalBookings.bookings.title')} />
        <LoadingState minHeight={320} />
      </>
    );
  }
  if (detail.isError) {
    return (
      <>
        <PageHeader back={backTo} title={t('hospitalBookings.bookings.title')} />
        <ErrorState onRetry={() => void detail.refetch()} />
      </>
    );
  }
  if (!detail.data) {
    return (
      <>
        <PageHeader back={backTo} title={t('hospitalBookings.bookings.title')} />
        <EmptyState
          title={t('hospitalBookings.detail.notFound', { id })}
          action={
            <Button component={RouterLink} to="/app/hospital-bookings/bookings" variant="outlined">
              {t('hospitalBookings.detail.back')}
            </Button>
          }
        />
      </>
    );
  }

  const b: BookingResponse = detail.data.booking;
  const history: BookingHistoryDto[] = detail.data.history ?? [];
  const hospital = (hospitals.data?.items ?? []).find((h) => h.id === b.hospitalCenterId);
  const allowReception = hospital?.allowReceptionRescheduleOrSwap;

  const isFrontDesk = role !== null && FRONT_DESK_ROLES.includes(role);
  // Cancel is never available to Doctor/Nurse (spec §6.6/A3); in this
  // staff console the Patient path does not apply, so the button is
  // front-desk only.
  const canCancel = isFrontDesk;
  const showCheckIn = isFrontDesk && b.status === 'Confirmed';
  const showNoShow = isFrontDesk && (b.status === 'Confirmed' || b.status === 'CheckedIn');
  const showCancel =
    canCancel && ['PendingPayment', 'Confirmed', 'CheckedIn', 'InProgress'].includes(b.status);
  const showRescheduleSwap =
    isFrontDesk && (b.status === 'Confirmed' || b.status === 'CheckedIn');
  // The visit route (hb-visit) is Doctor-only, and a Doctor only
  // completes his OWN visits: GetBookingById has no Doctor ownership
  // check, so another doctor's booking opens on this page — the link is
  // offered only when the booking's doctorUserId is the session user.
  const showVisit =
    role === 'Doctor' &&
    VISIT_STATUSES.includes(b.status) &&
    Boolean(userId) &&
    b.doctorUserId === userId;
  // The patient-record route (hb-patient-visits) is Doctor + Nurse only.
  const showPatientRecord = role !== null && PATIENT_RECORD_ROLES.includes(role);
  const showBill = role !== null && BILL_ROLES.includes(role);
  // Desk-paid = anything but the online gateway (Cash/Card/POS/FreeFollowUp).
  const isDeskPaid = b.paymentMethod !== 'OnlineGateway';
  const deskRefundPending = b.paymentStatus === 'RefundPending' && isDeskPaid && b.status === 'Cancelled';
  const showDeskRefund = isFrontDesk && deskRefundPending;
  // Backend `RefundCodeIssuer`: TenantAdmin, or a Doctor/Nurse the admin authorized (a 403 explains otherwise).
  const showIssueCode = deskRefundPending && role !== null && CODE_ISSUER_ROLES.includes(role);
  // Reception cannot read the refund mode, so the code field is offered and the backend decides.
  const showCodeInput = role === 'Reception';
  // The tenant payments page lists gateway payments only.
  const showPaymentsLink = b.paymentStatus === 'RefundPending' && !isDeskPaid && role === 'TenantAdmin';
  // Backend BuildReceiptAsync: a receipt exists once money was received.
  const showReceipt =
    role !== null && RECEIPT_ROLES.includes(role) && b.paymentStatus !== 'Pending' && Boolean(b.paidAtUtc);
  const paymentMethodLabel =
    b.paymentMethod === 'FreeFollowUp'
      ? t('deskOps.followUp.method')
      : t(`hospitalBookings.payment.${b.paymentMethod}`);
  const hasActions = showCheckIn || showNoShow || showCancel || showRescheduleSwap || showVisit || showDeskRefund || showIssueCode || showReceipt;

  const meta: PageHeaderMetaItem[] = [
    {
      id: 'patient',
      emphasis: true,
      label: t('hospitalBookings.detail.fields.patient'),
      value: b.patientName ?? shortId(b.patientId),
      hint: showPatientRecord ? (
        <MuiLink
          component={RouterLink}
          to={`/app/hospital-bookings/patient-visits?patientId=${b.patientId}`}
          data-testid="booking-patient-record-link"
        >
          {t('nav.patientVisits')}
        </MuiLink>
      ) : undefined,
    },
    { id: 'doctor', label: t('hospitalBookings.detail.fields.doctor'), value: b.doctorName },
    {
      id: 'start',
      label: t('hospitalBookings.detail.fields.scheduledStart'),
      value: <Box component="span" sx={numericSx}>{formatDateTime(b.scheduledStartUtc, language)}</Box>,
    },
    { id: 'hospital', label: t('hospitalBookings.detail.fields.hospital'), value: b.hospitalName },
    {
      id: 'queue',
      label: t('hospitalBookings.detail.fields.queueNumber'),
      value: <Box component="span" sx={numericSx}>{b.queueNumber}</Box>,
    },
  ];

  return (
    <>
      <PageHeader
        testId="booking-detail-top-bar"
        back={backTo}
        title={<Box component="span" dir="ltr" sx={{ ...numericSx, ...ltrIsolateSx }}>{b.bookingNumber}</Box>}
        titleAdornment={
          <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap' }}>
            <BookingStatusChip status={b.status} />
            <PaymentStatusBadge status={b.paymentStatus} />
          </Stack>
        }
        actions={
          hasActions ? (
            <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap' }} data-testid="booking-actions">
              {showVisit && (
                <Button
                  component={RouterLink}
                  to={`/app/hospital-bookings/bookings/${b.id}/visit`}
                  variant="contained"
                  data-testid="booking-visit-link"
                >
                  {t('hospitalBookings.detail.visit')}
                </Button>
              )}
              {showCheckIn && (
                <Button
                  variant="contained"
                  disabled={checkIn.isPending}
                  onClick={() => checkIn.mutate({ bookingId: b.id })}
                  data-testid="booking-check-in"
                >
                  {t('hospitalBookings.detail.actions.checkIn')}
                </Button>
              )}
              {showDeskRefund && (
                <Button
                  variant="contained"
                  disabled={deskRefund.isPending}
                  onClick={() => setRefundOpen(true)}
                  data-testid="booking-desk-refund"
                >
                  {t('deskOps.refund.action')}
                </Button>
              )}
              {showIssueCode && (
                <Button variant="outlined" onClick={() => setIssueCodeOpen(true)} data-testid="booking-issue-refund-code">
                  {t('refundCodes.issue.action')}
                </Button>
              )}
              {showRescheduleSwap && (
                <>
                  <Button
                    variant="outlined"
                    disabled={reschedule.isPending}
                    onClick={() => setRescheduleOpen(true)}
                    data-testid="booking-reschedule"
                  >
                    {t('hospitalBookings.detail.actions.reschedule')}
                  </Button>
                  <Button
                    variant="outlined"
                    disabled={swap.isPending}
                    onClick={() => setSwapOpen(true)}
                    data-testid="booking-swap"
                  >
                    {t('hospitalBookings.detail.actions.swap')}
                  </Button>
                </>
              )}
              {showReceipt && (
                <Button
                  variant="outlined"
                  startIcon={<PrintOutlined />}
                  disabled={receipt.isPending}
                  onClick={() => receipt.mutate(b)}
                  data-testid="booking-receipt"
                >
                  {t('deskOps.receipt.print')}
                </Button>
              )}
              {showNoShow && (
                <Button
                  variant="outlined"
                  disabled={noShow.isPending}
                  onClick={() => setNoShowOpen(true)}
                  data-testid="booking-no-show"
                >
                  {t('hospitalBookings.detail.actions.noShow')}
                </Button>
              )}
              {showCancel && (
                <Button
                  variant="outlined"
                  color="error"
                  disabled={cancel.isPending}
                  onClick={() => setCancelOpen(true)}
                  data-testid="booking-cancel"
                >
                  {t('hospitalBookings.detail.actions.cancel')}
                </Button>
              )}
            </Stack>
          ) : undefined
        }
        meta={meta}
      />

      {b.paymentStatus === 'RefundPending' && deskRefundPending && (
        <Alert severity="info" sx={{ mb: tokens.sectionGap }} data-testid="booking-desk-refund-pending">
          {t('deskOps.refund.pendingNote')}
          {role === 'Reception' && (
            <Typography variant="body2" sx={{ mt: 0.5 }}>{t('deskOps.refund.receptionHint')}</Typography>
          )}
        </Alert>
      )}
      {b.paymentStatus === 'RefundPending' && !isDeskPaid && (
        <Alert severity="info" sx={{ mb: tokens.sectionGap }} data-testid="booking-refund-pending">
          {t('hospitalBookings.detail.refundPendingNote')}
          {showPaymentsLink && (
            <>
              {' '}
              <MuiLink component={RouterLink} to="/app/tenant/payments">
                {t('hospitalBookings.detail.paymentsLink')}
              </MuiLink>
            </>
          )}
        </Alert>
      )}

      <Box
        sx={{
          display: 'grid',
          gridTemplateColumns: { xs: '1fr', lg: 'minmax(0, 1fr) minmax(0, 1fr)' },
          columnGap: { lg: 4 },
          rowGap: tokens.sectionGap,
        }}
      >
        <Box component="section" aria-labelledby="booking-info-heading">
          <SectionHeading id="booking-info-heading">{t('hospitalBookings.detail.info')}</SectionHeading>
          <Box component="dl" sx={{ m: 0, display: 'grid', gridTemplateColumns: { xs: '1fr', sm: 'repeat(2, minmax(0, 1fr))' }, columnGap: 3 }}>
            <Field label={t('hospitalBookings.detail.fields.department')} value={b.departmentName} />
            <Field label={t('hospitalBookings.detail.fields.specialty')} value={b.specialty} />
            <Field label={t('hospitalBookings.detail.fields.bookingType')} value={t(`hospitalBookings.type.${b.bookingType}`)} />
            <Field label={t('hospitalBookings.detail.fields.priority')} value={t(`hospitalBookings.priority.${b.priority}`)} />
            <Field label={t('hospitalBookings.detail.fields.scheduledEnd')} value={formatDateTime(b.scheduledEndUtc, language)} numeric />
            <Field label={t('hospitalBookings.detail.fields.bookedAt')} value={formatDateTime(b.bookedAtUtc, language)} numeric />
            {b.arrivedAtUtc && (
              <Field label={t('hospitalBookings.detail.fields.arrivedAt')} value={formatDateTime(b.arrivedAtUtc, language)} numeric />
            )}
            <Field label={t('hospitalBookings.detail.fields.paymentMethod')} value={paymentMethodLabel} />
            <Field label={t('hospitalBookings.detail.fields.paidAmount')} value={formatFee(b.paidAmount, language)} numeric />
            {b.referralSourceType && (
              <Field label={t('hospitalBookings.detail.fields.referralSource')} value={b.referralSourceType} />
            )}
            {b.referralNotes && (
              <Field label={t('hospitalBookings.detail.fields.referralNotes')} value={b.referralNotes} />
            )}
            {b.cancellationReason && (
              <Field label={t('hospitalBookings.detail.fields.cancellationReason')} value={b.cancellationReason} />
            )}
            {b.cancelledAtUtc && (
              <Field label={t('hospitalBookings.detail.fields.cancelledAt')} value={formatDateTime(b.cancelledAtUtc, language)} numeric />
            )}
          </Box>
        </Box>

        <Box component="section" aria-labelledby="booking-history-heading">
          <SectionHeading id="booking-history-heading">{t('hospitalBookings.detail.history.title')}</SectionHeading>
          {history.length === 0 ? (
            <EmptyState title={t('hospitalBookings.detail.history.empty')} minHeight={120} />
          ) : (
            <Box component="ol" sx={{ listStyle: 'none', m: 0, p: 0 }}>
              {history.map((h) => (
                <Box
                  component="li"
                  key={h.id}
                  data-testid={`booking-history-${h.actionType}`}
                  sx={{
                    position: 'relative',
                    ps: 2.5,
                    py: 1.25,
                    borderBottom: '1px solid',
                    borderColor: 'surface.line2',
                    '&:last-of-type': { borderBottom: 0 },
                    '&::before': {
                      content: '""',
                      position: 'absolute',
                      insetInlineStart: 2,
                      top: 17,
                      width: 8,
                      height: 8,
                      borderRadius: '50%',
                      bgcolor: 'status.occupied',
                    },
                  }}
                >
                  <Typography variant="body2" sx={{ fontWeight: 600 }}>
                    {t(`hospitalBookings.detail.history.action.${h.actionType}`)}
                  </Typography>
                  <Typography variant="body2" sx={{ color: 'text.secondary', fontSize: 12.5, display: 'flex', flexWrap: 'wrap', columnGap: 1.5 }}>
                    <Box component="span" sx={numericSx}>{formatDateTime(h.occurredAtUtc, language)}</Box>
                    <span>{t('hospitalBookings.detail.history.by', { role: h.performedByRole })}</span>
                  </Typography>
                  {h.previousStartUtc && h.newStartUtc && (
                    <Typography variant="body2" sx={numericSx}>
                      {formatDateTime(h.previousStartUtc, language)}
                      <Box component="span" aria-hidden sx={{ mx: 0.75, color: 'text.secondary' }}>{theme.direction === 'rtl' ? '←' : '→'}</Box>
                      {formatDateTime(h.newStartUtc, language)}
                    </Typography>
                  )}
                  {h.swappedWithBookingId && (
                    <Typography variant="body2">
                      {t('hospitalBookings.detail.history.swappedWith', { id: shortId(h.swappedWithBookingId) })}
                    </Typography>
                  )}
                  {h.notes && (
                    <Typography variant="body2" dir="auto">{h.notes}</Typography>
                  )}
                </Box>
              ))}
            </Box>
          )}
        </Box>
      </Box>

      {showBill && (
        <Box component="section" sx={{ mt: tokens.sectionGap }} data-testid="booking-running-bill" aria-labelledby="booking-bill-heading">
          <SectionHeading
            id="booking-bill-heading"
            action={
              <Button
                variant="outlined"
                size="small"
                onClick={() => setBillOpen((v) => !v)}
                aria-expanded={billOpen}
                data-testid="booking-running-bill-toggle"
              >
                {billOpen ? t('billing.bill.hide') : t('billing.bill.show')}
              </Button>
            }
          >
            {t('billing.bill.title')}
          </SectionHeading>
          {/* Loaded only on demand: GET /billing/running-bills/Outpatient/{bookingId}. */}
          {billOpen && <RunningBillPanel encounterType="Outpatient" encounterId={b.id} />}
        </Box>
      )}

      <ConfirmDialog
        open={noShowOpen}
        title={t('hospitalBookings.detail.actions.noShow')}
        message={t('uiBookings.detail.noShowConfirm')}
        confirmLabel={t('hospitalBookings.detail.actions.noShow')}
        destructive
        loading={noShow.isPending}
        onConfirm={() => noShow.mutate({ bookingId: b.id })}
        onClose={() => setNoShowOpen(false)}
      />
      {refundOpen && (
        <DeskRefundDialog
          amount={formatMoney(b.paidAmount, b.currency, language)}
          showCode={showCodeInput}
          code={refundCode}
          onCodeChange={setRefundCode}
          loading={deskRefund.isPending}
          onConfirm={() => deskRefund.mutate({ bookingId: b.id, approvalCode: showCodeInput ? refundCode : undefined })}
          onClose={() => setRefundOpen(false)}
        />
      )}
      {issueCodeOpen && (
        <IssueApprovalCodeDialog
          body={t('refundCodes.issue.bookingBody')}
          issue={() => bookingsApi.issueDeskRefundApprovalCode(b.id)}
          onClose={() => setIssueCodeOpen(false)}
        />
      )}
      {cancelOpen && (
        <CancelBookingDialog
          scheduledStartUtc={b.scheduledStartUtc}
          loading={cancel.isPending}
          onClose={() => setCancelOpen(false)}
          onConfirm={(reason) => cancel.mutate({ bookingId: b.id, request: { cancellationReason: reason } })}
        />
      )}
      {rescheduleOpen && (
        <RescheduleBookingDialog
          booking={b}
          allowReception={allowReception}
          role={role}
          loading={reschedule.isPending}
          onClose={() => setRescheduleOpen(false)}
          onConfirm={(request) => reschedule.mutate({ bookingId: b.id, request })}
        />
      )}
      {swapOpen && (
        <SwapBookingDialog
          bookingId={b.id}
          allowReception={allowReception}
          role={role}
          loading={swap.isPending}
          onClose={() => setSwapOpen(false)}
          onConfirm={(request) => swap.mutate({ bookingId: b.id, request })}
        />
      )}
    </>
  );
}

/** One label/value pair of the info list (a dt/dd pair on a hairline). */
function Field({ label, value, numeric = false }: { label: string; value: string; numeric?: boolean }) {
  return (
    <Box sx={{ py: 1.25, borderBottom: '1px solid', borderColor: 'surface.line2', minWidth: 0 }}>
      <Typography component="dt" variant="caption" sx={{ color: 'text.secondary', display: 'block' }}>{label}</Typography>
      <Typography component="dd" variant="body2" sx={{ m: 0, mt: 0.25, overflowWrap: 'anywhere', ...(numeric ? numericSx : {}) }} dir="auto">
        {value}
      </Typography>
    </Box>
  );
}

/** A work-surface section heading over a hairline rule, with an optional trailing action. */
function SectionHeading({ id, children, action }: { id: string; children: ReactNode; action?: ReactNode }) {
  return (
    <Stack
      direction="row"
      sx={{ alignItems: 'center', justifyContent: 'space-between', gap: 1, pb: 1, mb: 0.5, borderBottom: '1px solid', borderColor: 'divider' }}
    >
      <Typography id={id} component="h2" variant="h6" sx={{ fontSize: 16, fontWeight: 600 }}>
        {children}
      </Typography>
      {action}
    </Stack>
  );
}

/**
 * Mutation helper mirroring `useConsultationMutation`: success toasts +
 * invalidates list + detail; a 409 also invalidates (the server-side
 * state changed despite the failed request). `mapError` turns a known
 * error code into a localized toast instead of raw server text (spec
 * A20 — the code alone does not say which transition failed, so the
 * server message is appended for context).
 */
function useBookingMutation<TInput extends { bookingId: string }>(
  run: (input: TInput) => Promise<unknown>,
  toastKey: string,
  invalidate: (bookingId: string) => void,
  opts?: { onSuccess?: () => void; mapError?: (e: unknown) => string | null },
) {
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: async (input: TInput) => {
      await run(input);
      return input.bookingId;
    },
    onSuccess: (bookingId) => {
      invalidate(bookingId);
      notify(t(toastKey));
      opts?.onSuccess?.();
    },
    onError: (e, input) => {
      if (e instanceof ApiError && e.status === 409) invalidate(input.bookingId);
      const mappedKey = opts?.mapError?.(e);
      const serverMessage = e instanceof ApiError && e.message ? ` — ${e.message}` : '';
      notify(mappedKey ? `${t(mappedKey)}${serverMessage}` : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}

/**
 * Cancel 409s, by backend code (spec §6.6): already cancelled /
 * completed / NoShow each have their own meaning. 403
 * `RECEPTION_PERMISSION_DENIED` does not apply to cancel.
 */
function cancelErrorKey(e: unknown): string | null {
  if (e instanceof ApiError && e.status === 409) {
    if (e.code === 'ALREADY_CANCELLED') return 'hospitalBookings.errors.alreadyCancelled';
    if (e.code === 'CANNOT_CANCEL_COMPLETED') return 'hospitalBookings.errors.cannotCancelCompleted';
    if (e.code === 'INVALID_STATUS_TRANSITION') return 'hospitalBookings.errors.invalidStatusTransition';
  }
  return null;
}

/** Desk refund confirm; Reception also gets the optional 6-digit approval code field. */
function DeskRefundDialog({
  amount,
  showCode,
  code,
  onCodeChange,
  loading,
  onConfirm,
  onClose,
}: {
  amount: string;
  showCode: boolean;
  code: string;
  onCodeChange: (v: string) => void;
  loading: boolean;
  onConfirm: () => void;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  return (
    <Dialog open onClose={loading ? undefined : onClose} maxWidth="xs" fullWidth aria-labelledby="desk-refund-title">
      <DialogTitle id="desk-refund-title" sx={{ fontSize: 17, fontWeight: 600, textWrap: 'balance' }}>
        {t('deskOps.refund.title')}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2}>
          <DialogContentText sx={{ fontSize: 14, color: 'text.secondary' }}>
            {t('deskOps.refund.message', { amount })}
          </DialogContentText>
          {showCode && <ApprovalCodeInput value={code} onChange={onCodeChange} disabled={loading} />}
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2.5, gap: 1 }}>
        <Button onClick={onClose} disabled={loading} variant="outlined" color="inherit">
          {t('common.cancel')}
        </Button>
        <Button onClick={onConfirm} disabled={loading} variant="contained" autoFocus>
          {t('deskOps.refund.confirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** Shared 403/409 mapping for reschedule + swap (spec §6.7/§6.8, §7.3). */
function actionErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.status === 403 && e.code === 'RECEPTION_PERMISSION_DENIED') {
      return 'hospitalBookings.errors.receptionPermissionDenied';
    }
    if (e.status === 409 && e.code === 'INVALID_STATUS_TRANSITION') {
      return 'hospitalBookings.errors.invalidStatusTransition';
    }
    if (e.status === 409 && e.code === 'SLOT_UNAVAILABLE') {
      return 'hospitalBookings.errors.slotUnavailable';
    }
  }
  return null;
}

function refundNoteKey(
  scheduledStartUtc: string | null,
): 'refundEligible' | 'refundNotEligible' | 'refundRule' {
  if (!scheduledStartUtc) return 'refundRule';
  const start = new Date(scheduledStartUtc).getTime();
  if (Number.isNaN(start)) return 'refundRule';
  return start - Date.now() >= REFUND_CUTOFF_MS ? 'refundEligible' : 'refundNotEligible';
}

/**
 * Cancel dialog — reason required (blank → 400 `VALIDATION_ERROR`,
 * §6.6), same shape as `CancelConsultationDialog`. The 24h line is
 * computed from `scheduledStartUtc` (A12: wording still owed from
 * Adel — the line describes the patient-side rule; staff cancels are
 * always refund-eligible, said in the staff note below it).
 */
function CancelBookingDialog({
  scheduledStartUtc,
  loading,
  onClose,
  onConfirm,
}: {
  scheduledStartUtc: string | null;
  loading: boolean;
  onClose: () => void;
  onConfirm: (reason: string) => void;
}) {
  const { t } = useTranslation();
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);
  const refundKey = refundNoteKey(scheduledStartUtc);

  const submit = () => {
    if (reason.trim() === '') {
      setError(t('hospitalBookings.cancel.reasonRequired'));
      return;
    }
    setError(null);
    onConfirm(reason.trim());
  };

  return (
    <Dialog open onClose={loading ? undefined : onClose} fullWidth maxWidth="sm" data-testid="cancel-booking-dialog">
      <FormDialogHeader title={t('hospitalBookings.cancel.title')} onClose={loading ? undefined : onClose} />
      <DialogContent>
        <Typography
          variant="body2"
          color={refundKey === 'refundNotEligible' ? 'warning.main' : 'text.secondary'}
          sx={{ mt: 1 }}
        >
          {t(`hospitalBookings.cancel.${refundKey}`)}
        </Typography>
        <Typography variant="body2" sx={{ color: 'text.secondary', mt: 0.5 }}>
          {t('hospitalBookings.cancel.staffNote')}
        </Typography>
        <TextField
          autoFocus
          fullWidth
          required
          multiline
          minRows={3}
          label={t('hospitalBookings.cancel.reason')}
          error={Boolean(error)}
          helperText={error ?? undefined}
          sx={{ mt: 1 }}
          value={reason}
          onChange={(e) => setReason(e.target.value)}
          slotProps={{ htmlInput: { 'data-testid': 'cancel-booking-reason' } }}
        />
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button variant="outlined" onClick={onClose} disabled={loading}>
          {t('common.cancel')}
        </Button>
        <Button
          variant="contained"
          color="error"
          disabled={loading}
          onClick={submit}
          data-testid="cancel-booking-submit"
        >
          {loading ? t('common.loading') : t('hospitalBookings.cancel.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/**
 * Reschedule dialog (§6.7) — target must be an existing slot, and the
 * UI only offers SAME-doctor + SAME-department slots (A1). The
 * reception-permission state is shown honestly: when the caller is
 * Reception and the hospital flag is off, the submit is disabled and
 * the dialog says the tenant admin must enable it (the backend would
 * 403 `RECEPTION_PERMISSION_DENIED`); SuperAdmin/TenantAdmin are never
 * blocked by the flag. When the flag has not loaded yet (hospitals
 * query pending), the dialog says so and keeps submit disabled.
 */
function RescheduleBookingDialog({
  booking,
  allowReception,
  role,
  loading,
  onClose,
  onConfirm,
}: {
  booking: BookingResponse;
  allowReception: boolean | undefined;
  role: string | null;
  loading: boolean;
  onClose: () => void;
  onConfirm: (request: RescheduleBookingRequest) => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [slotId, setSlotId] = useState('');
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);

  const slots = useQuery({
    queryKey: [
      ...hospitalBookingsKeys.slots({
        hospitalCenterId: booking.hospitalCenterId,
        doctorUserId: booking.doctorUserId,
        departmentId: booking.departmentId,
      }),
      'reschedule',
    ],
    queryFn: () =>
      directoryApi.listSlots({
        hospitalCenterId: booking.hospitalCenterId,
        doctorUserId: booking.doctorUserId,
        departmentId: booking.departmentId,
        from: new Date().toISOString(),
        pageSize: 50,
      }),
  });
  const slotList = slots.data?.items ?? [];

  const receptionBlocked = role === 'Reception' && allowReception === false;
  const permissionUnknown = role === 'Reception' && allowReception === undefined;

  const submit = () => {
    if (!slotId) {
      setError(t('hospitalBookings.reschedule.slotRequired'));
      return;
    }
    if (reason.trim() === '') {
      setError(t('hospitalBookings.reschedule.reasonRequired'));
      return;
    }
    setError(null);
    onConfirm({ newScheduleSlotId: slotId, reason: reason.trim() });
  };

  return (
    <Dialog open onClose={loading ? undefined : onClose} fullWidth maxWidth="sm" data-testid="reschedule-booking-dialog">
      <FormDialogHeader title={t('hospitalBookings.reschedule.title')} onClose={loading ? undefined : onClose} />
      <DialogContent>
        <Stack sx={{ gap: 2, mt: 1 }}>
          {receptionBlocked && (
            <Alert severity="warning" data-testid="reschedule-permission-denied">
              {t('hospitalBookings.reschedule.permissionDenied')}
            </Alert>
          )}
          {!receptionBlocked && allowReception === true && (
            <Alert severity="info" data-testid="reschedule-permission-enabled">
              {t('hospitalBookings.reschedule.permissionEnabled')}
            </Alert>
          )}
          {permissionUnknown && (
            <Alert severity="info">{t('hospitalBookings.reschedule.permissionUnknown')}</Alert>
          )}
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>
            {t('hospitalBookings.reschedule.sameDoctorNote')}
          </Typography>
          {error && (
            <Alert severity="error" data-testid="reschedule-form-error">{error}</Alert>
          )}
          <TextField
            fullWidth
            select
            label={t('hospitalBookings.reschedule.slot')}
            value={slotId}
            onChange={(e) => setSlotId(e.target.value)}
            slotProps={{ inputLabel: { shrink: true }, select: { displayEmpty: true, inputProps: { 'data-testid': 'reschedule-slot' } } }}
            disabled={slots.isPending || receptionBlocked || permissionUnknown}
          >
            <MenuItem value="">{t('hospitalBookings.reschedule.slotPlaceholder')}</MenuItem>
            {slotList.map((s) => (
              <MenuItem key={s.id} value={s.id}>
                {`${s.doctorName} — ${formatDateTime(s.startAtUtc, language)}`}
              </MenuItem>
            ))}
          </TextField>
          {slotList.length === 0 && !slots.isPending && (
            <Typography variant="body2" sx={{ color: 'text.secondary' }}>
              {t('hospitalBookings.reschedule.slotNone')}
            </Typography>
          )}
          <TextField
            fullWidth
            required
            multiline
            minRows={2}
            label={t('hospitalBookings.reschedule.reason')}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            slotProps={{ htmlInput: { 'data-testid': 'reschedule-reason' } }}
          />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button variant="outlined" onClick={onClose} disabled={loading}>
          {t('common.cancel')}
        </Button>
        <Button
          variant="contained"
          disabled={loading || receptionBlocked || permissionUnknown || !slotId || reason.trim() === ''}
          onClick={submit}
          data-testid="reschedule-submit"
        >
          {loading ? t('common.loading') : t('hospitalBookings.reschedule.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/**
 * Swap dialog (§6.8) — two bookings exchange slot + times only, and
 * doctors/departments stay put (A1), so the other booking must be for
 * the SAME doctor (same hospital is enforced by the backend with a
 * 409). The dialog takes the other booking's id — there is no
 * same-doctor booking picker endpoint in scope, so the id is typed
 * (or pasted from the bookings list) and the note states the rule.
 */
function SwapBookingDialog({
  bookingId,
  allowReception,
  role,
  loading,
  onClose,
  onConfirm,
}: {
  bookingId: string;
  allowReception: boolean | undefined;
  role: string | null;
  loading: boolean;
  onClose: () => void;
  onConfirm: (request: SwapBookingsRequest) => void;
}) {
  const { t } = useTranslation();
  const [otherId, setOtherId] = useState('');
  const [reason, setReason] = useState('');
  const [error, setError] = useState<string | null>(null);

  const receptionBlocked = role === 'Reception' && allowReception === false;
  const permissionUnknown = role === 'Reception' && allowReception === undefined;

  const submit = () => {
    if (otherId.trim() === '') {
      setError(t('hospitalBookings.swap.otherRequired'));
      return;
    }
    if (otherId.trim() === bookingId) {
      setError(t('hospitalBookings.swap.sameBooking'));
      return;
    }
    if (reason.trim() === '') {
      setError(t('hospitalBookings.swap.reasonRequired'));
      return;
    }
    setError(null);
    onConfirm({ firstBookingId: bookingId, secondBookingId: otherId.trim(), reason: reason.trim() });
  };

  return (
    <Dialog open onClose={loading ? undefined : onClose} fullWidth maxWidth="sm" data-testid="swap-booking-dialog">
      <FormDialogHeader title={t('hospitalBookings.swap.title')} onClose={loading ? undefined : onClose} />
      <DialogContent>
        <Stack sx={{ gap: 2, mt: 1 }}>
          {receptionBlocked && (
            <Alert severity="warning" data-testid="swap-permission-denied">
              {t('hospitalBookings.swap.permissionDenied')}
            </Alert>
          )}
          {!receptionBlocked && allowReception === true && (
            <Alert severity="info" data-testid="swap-permission-enabled">
              {t('hospitalBookings.swap.permissionEnabled')}
            </Alert>
          )}
          {permissionUnknown && (
            <Alert severity="info">{t('hospitalBookings.swap.permissionUnknown')}</Alert>
          )}
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>
            {t('hospitalBookings.swap.sameDoctorNote')}
          </Typography>
          {error && (
            <Alert severity="error" data-testid="swap-form-error">{error}</Alert>
          )}
          <TextField
            fullWidth
            required
            label={t('hospitalBookings.swap.otherBooking')}
            helperText={t('hospitalBookings.swap.otherBookingHint')}
            value={otherId}
            onChange={(e) => setOtherId(e.target.value)}
            slotProps={{ htmlInput: { 'data-testid': 'swap-other-booking' } }}
          />
          <TextField
            fullWidth
            required
            multiline
            minRows={2}
            label={t('hospitalBookings.swap.reason')}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            slotProps={{ htmlInput: { 'data-testid': 'swap-reason' } }}
          />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button variant="outlined" onClick={onClose} disabled={loading}>
          {t('common.cancel')}
        </Button>
        <Button
          variant="contained"
          disabled={loading || receptionBlocked || permissionUnknown}
          onClick={submit}
          data-testid="swap-submit"
        >
          {loading ? t('common.loading') : t('hospitalBookings.swap.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
