import { useMemo, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  Grid,
  IconButton,
  Stack,
  Tab,
  Tabs,
  Tooltip,
  Typography,
} from '@mui/material';
import ArrowBack from '@mui/icons-material/ArrowBack';
import { Link as RouterLink, useParams, useSearchParams } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { ErrorState } from '@/shared/components/ErrorState';
import { EmptyState } from '@/shared/components/EmptyState';
import { LoadingState } from '@/shared/components/LoadingState';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { PERMISSIONS as P } from '@/features/access-control/permissions';
import { useUiStore } from '@/app/store/uiStore';
import {
  formatDateTime,
  formatFee,
  formatRedFlag,
  formatSymptomSeverity,
  formatVideoSessionStatus,
  shortId,
} from '@/shared/utils/format';
import { parsePrescribedHerbs } from '../utils/json';
import { buildHerbLookup, resolveHerbName } from '../utils/herbs';
import {
  hasUnreviewedRedFlag,
  type ConsultationDetailResponse,
  type ConsultationIntakeResponse,
  type PrescribedHerbItem,
} from '../api/consultationApi';
import {
  useAcceptConsultation,
  useConsultationDetail,
  useHerbs,
  useIssuePrescription,
  useRejectConsultation,
  useReviewRedFlag,
} from '../hooks/useConsultations';
import { ConsultationStatusChip } from '../components/ConsultationStatusChip';
import { AcceptConsultationDialog } from '../components/AcceptConsultationDialog';
import { RejectConsultationDialog } from '../components/RejectConsultationDialog';
import { RedFlagReviewDialog } from '../components/RedFlagReviewDialog';
import { HerbalPrescriptionDialog } from '../components/HerbalPrescriptionDialog';
import { ClinicalSummaryCard } from '../components/ClinicalSummaryCard';
import { PatientDataCard } from '../components/PatientDataCard';
import { CaseTimeline, type TimelineEvent } from '../components/CaseTimeline';

type DetailTab = 'overview' | 'recommendation';

const TABS: DetailTab[] = ['overview', 'recommendation'];

/**
 * Consultation detail — two tabs (نظرة عامة / التوصية).
 *
 * The chat lives ONLY on the Messages page — there is no conversation
 * tab here (the tab, its ChatPanel and the inline VideoCallPanel were
 * removed: chat-messages-only patch). Video is started from the Messages
 * header; this page keeps only the video session summary (provider /
 * status in the case-info card) and the timeline events.
 *
 * Layout: the top bar holds the back link, title + patient id, and
 * status chip; below it the tabs. The overview tab is aligned ROWS,
 * not two flowing columns: row 1 pairs the patient-data card with
 * the case-info card, row 2 pairs the intake card with the timeline,
 * and row 3 is the clinical summary full width (its sections sit in
 * a 2-column inner grid). When the summary is not viewable the
 * consent/403 note takes the patient card's place in row 1 and
 * row 3 is omitted. Each row's cards stretch to the same bottom
 * edge; on mobile the rows stack in the same order. The timeline is
 * built ONLY from real timestamps (an event with no timestamp is
 * skipped, never invented). The recommendation tab is the issued
 * prescription, or a real empty state when none exists.
 *
 * Action rules (contract §3.5, BACKEND_FIXES.md #1/#8/#10):
 * - Pharmacist with `consultation.case.manage` on Pending: Accept (fee
 *   prefilled with the agreed fee, must be >= 0 — 0 = a free consultation)
 *   and Reject (reason required). The backend enforces "assigned pharmacist only" — the list
 *   only ever shows a pharmacist their own cases, so the buttons need no
 *   extra client-side assignment check.
 * - Red flags (BACKEND_FIXES.md #6, guide §3.6): while a flag is
 *   unreviewed (`hasRedFlags && !redFlagReviewedAtUtc`), the server
 *   blocks accept AND prescribe with 409 — so the page disables both
 *   buttons and shows the red-flag banner with a review action instead.
 *   Review is a confirm dialog first (Cleared / EmergencyReferral +
 *   optional notes); Cleared unblocks, EmergencyReferral rejects the
 *   consultation. Reject stays available on a flagged case.
 * - The overview tab also shows the patient's intake answers
 *   (symptom duration/severity, allergies, medications, conditions,
 *   pregnancy answer, notes) — an explicit empty list renders as
 *   "none", and a consultation predating mandatory intake says so
 *   instead of showing blank fields.
 * - Pharmacist with `consultation.case.manage` on ActiveChat /
 *   InVideoCall (and no prescription yet): Issue prescription. Issuing
 *   closes the chat and completes the consultation — the dialog says so
 *   up front. The gate is `case.manage`, NOT `recommendation.issue`
 *   (that key does not exist in the backend — BACKEND_FIXES.md #19).
 * - Video: the pharmacist starts a call from the Messages page header
 *   (ActiveChat) and rejoins an InVideoCall with a token fetched on
 *   demand. The patient joins from the Flutter mobile app — there is no
 *   patient join UI here. This page shows only the video session summary
 *   (provider / status in the case-info card) and the timeline events.
 * - Everyone else sees a read-only detail.
 *
 * Staff-only console: there is NO Pay UI on this page. Payment is a
 * patient action — the patient pays from Flutter (or via curl in tests,
 * see the README Step 5 E2E). The chat opens after payment — or without
 * payment for a free (fee 0) consultation, once the backend fix
 * (BACKEND_FIXES.md #21) lands.
 *
 * A 409 from accept/reject invalidates list + detail (the
 * server-side state changed despite the failed request — fix #10); see
 * useConsultations.
 */
export function ConsultationDetailPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { id = '' } = useParams();
  const { role, can } = useAccess();
  const [searchParams, setSearchParams] = useSearchParams();
  const tabParam = searchParams.get('tab');
  // Unknown values — including the legacy 'conversation' (the chat tab
  // was removed; the chat lives on the Messages page) — fall back to
  // the overview instead of rendering nothing.
  const tab: DetailTab = tabParam === 'recommendation' ? 'recommendation' : 'overview';
  const setTab = (next: DetailTab) => {
    setSearchParams(next === 'overview' ? {} : { tab: next }, { replace: true });
  };

  const [acceptOpen, setAcceptOpen] = useState(false);
  const [rejectOpen, setRejectOpen] = useState(false);
  const [prescriptionOpen, setPrescriptionOpen] = useState(false);
  const [reviewOpen, setReviewOpen] = useState(false);

  const detail = useConsultationDetail(id);
  const accept = useAcceptConsultation({ onSuccess: () => setAcceptOpen(false) });
  const reject = useRejectConsultation({ onSuccess: () => setRejectOpen(false) });
  const issuePrescription = useIssuePrescription({ onSuccess: () => setPrescriptionOpen(false) });
  const reviewRedFlag = useReviewRedFlag({ onSuccess: () => setReviewOpen(false) });

  // The herbs catalog, fetched ONCE for this page: stored herb names are
  // resolved to the current UI language on both display sites (the
  // recommendation tab and the clinical summary card). pageSize 50 is
  // the API cap — the catalog is far smaller, and an id missing from
  // the page simply falls back to the stored name. A failed load is
  // silent: the lookup stays empty and stored names show verbatim.
  const herbsCatalog = useHerbs({ pageSize: 50 }, true);
  const herbLookup = useMemo(
    () => buildHerbLookup(herbsCatalog.data?.items),
    [herbsCatalog.data?.items],
  );

  const c = detail.data?.consultation;
  const isPending = c?.status === 'Pending';
  const canManage = role === 'Pharmacist' && can(P.consultationCaseManage);
  // An unreviewed red flag blocks accept AND prescribe server-side (409),
  // so both buttons are disabled until the flag is reviewed (see banner).
  const redFlagUnreviewed = c ? hasUnreviewedRedFlag(c) : false;
  const showRedFlagReview = Boolean(canManage && isPending && redFlagUnreviewed);
  const showAcceptReject = Boolean(isPending && canManage);
  const showPrescriptionButton =
    Boolean(canManage && (c?.status === 'ActiveChat' || c?.status === 'InVideoCall')) &&
    !detail.data?.prescription;
  const showSummary =
    Boolean(c?.clinicalSummaryConsentGranted) && (role === 'Pharmacist' || role === 'Doctor');

  // Fee 0 = a free consultation. `isFree` drives the free chip on the
  // overview fee field; the chat notes about payment/free (which used
  // to live on the removed conversation tab) now live on the Messages
  // page, where the chat is.
  const isFree = c?.agreedFeeAmount === 0;

  const back = (
    <Button component={RouterLink} to="/app/consultations" startIcon={<ArrowBack />} color="inherit" sx={{ mb: 1, ms: -1 }}>
      {t('consultation.detail.back')}
    </Button>
  );

  if (detail.isLoading) {
    return (
      <>
        {back}
        <LoadingState minHeight={320} />
      </>
    );
  }
  if (detail.isError) {
    return (
      <>
        {back}
        <ErrorState onRetry={() => void detail.refetch()} />
      </>
    );
  }
  if (!detail.data || !c) {
    return (
      <>
        {back}
        <Card>
          <CardContent>
            <Typography>{t('consultation.detail.notFound', { id })}</Typography>
          </CardContent>
        </Card>
      </>
    );
  }

  const herbs = parsePrescribedHerbs(detail.data.prescription?.prescribedHerbsJson ?? null);
  // Display name for a stored herb in the current UI language: a catalog
  // herbId resolves to the catalog name (so old prescriptions stored in
  // the other language — e.g. RX-20261130-70263328 stored as "زنجبيل" —
  // show "Ginger" in the English UI); a custom herb (null id) or an
  // unknown id shows its stored name verbatim.
  const displayHerbName = (item: PrescribedHerbItem): string =>
    resolveHerbName(item, herbLookup, language);
  const video = detail.data.videoSession;
  const videoDurationNote =
    video?.durationSeconds !== null && video?.durationSeconds !== undefined
      ? t('consultation.detail.videoDurationValue', { seconds: video.durationSeconds })
      : undefined;
  const events = buildTimelineEvents(detail.data, videoDurationNote);

  return (
    <>
      {/* Top bar — back, title + patient, status chip. No video button
          here: video starts from the Messages page header. */}
      <Card data-testid="detail-top-bar" sx={{ mb: 2.5 }}>
        <CardContent sx={{ display: 'flex', alignItems: 'center', gap: 2, flexWrap: 'wrap' }}>
          <Tooltip title={t('consultation.detail.back')}>
            <IconButton
              component={RouterLink}
              to="/app/consultations"
              aria-label={t('consultation.detail.back')}
              sx={{ flexShrink: 0 }}
            >
              <ArrowBack />
            </IconButton>
          </Tooltip>
          <Box sx={{ flex: 1, minWidth: 200 }}>
            <Typography variant="h5" component="h1">
              {t('consultation.detail.title', { id: shortId(c.id) })}
            </Typography>
            <Typography variant="body2" color="text.secondary">
              {t('consultation.detail.patientId', { id: shortId(c.patientId) })}
            </Typography>
          </Box>
          <ConsultationStatusChip status={c.status} />
        </CardContent>
      </Card>

      {/* Red-flag banner — above the tabs so it is visible on every tab.
          It stays after a review (hasRedFlags remains true) with the
          review outcome; only the review button disappears. */}
      {c.hasRedFlags && (
        <Alert
          data-testid="red-flag-banner"
          severity="error"
          variant="outlined"
          sx={{ mb: 2.5 }}
          action={
            showRedFlagReview ? (
              <Button
                color="error"
                variant="contained"
                size="small"
                disabled={reviewRedFlag.isPending}
                onClick={() => setReviewOpen(true)}
              >
                {t('consultation.detail.redFlag.review.title')}
              </Button>
            ) : undefined
          }
        >
          <Typography variant="subtitle2" sx={{ fontWeight: 700 }}>
            {t('consultation.detail.redFlag.title')}
          </Typography>
          {(c.redFlags ?? []).length > 0 && (
            <Stack direction="row" sx={{ gap: 0.5, flexWrap: 'wrap', mt: 1 }}>
              {(c.redFlags ?? []).map((code) => (
                <Chip key={code} size="small" color="error" label={formatRedFlag(code, language)} />
              ))}
            </Stack>
          )}
          <Typography variant="body2" sx={{ mt: 1 }}>
            {t('consultation.detail.redFlag.detectedAt')}: {formatDateTime(c.redFlagDetectedAtUtc, language)}
          </Typography>
          {c.regulatoryReportReference && (
            <Typography variant="body2">
              {t('consultation.detail.redFlag.reportReference')}: {c.regulatoryReportReference}
            </Typography>
          )}
          {redFlagUnreviewed ? (
            <Typography variant="body2" sx={{ mt: 0.5 }}>
              {t('consultation.detail.redFlag.needsReview')} {t('consultation.detail.redFlag.blockedNote')}
            </Typography>
          ) : (
            c.redFlagReviewedAtUtc && (
              <Typography variant="body2" sx={{ mt: 0.5 }}>
                {t('consultation.detail.redFlag.reviewedAt', {
                  date: formatDateTime(c.redFlagReviewedAtUtc, language),
                })}
                {c.redFlagReviewDecision && ` — ${redFlagDecisionLabel(c.redFlagReviewDecision, t)}`}
              </Typography>
            )
          )}
        </Alert>
      )}

      {(showAcceptReject || showPrescriptionButton) && (
        <Stack direction="row" sx={{ gap: 1, flexWrap: 'wrap', mb: 2.5 }}>
          {showAcceptReject && (
            <>
              <Button
                variant="contained"
                disabled={accept.isPending || reject.isPending || redFlagUnreviewed}
                onClick={() => setAcceptOpen(true)}
              >
                {t('consultation.accept.submit')}
              </Button>
              <Button
                variant="outlined"
                color="error"
                disabled={accept.isPending || reject.isPending}
                onClick={() => setRejectOpen(true)}
              >
                {t('consultation.reject.submit')}
              </Button>
            </>
          )}
          {showPrescriptionButton && (
            <Button
              variant="contained"
              disabled={issuePrescription.isPending || redFlagUnreviewed}
              onClick={() => setPrescriptionOpen(true)}
            >
              {t('consultation.prescription.issue')}
            </Button>
          )}
        </Stack>
      )}

      <Tabs
        value={tab}
        onChange={(_, value: DetailTab) => setTab(value)}
        aria-label={t('consultation.detail.tabsLabel')}
        sx={{ mb: 2.5, borderBottom: 1, borderColor: 'divider' }}
      >
        {TABS.map((tabId) => (
          <Tab key={tabId} value={tabId} label={t(`consultation.detail.tabs.${tabId}`)} />
        ))}
      </Tabs>

      {tab === 'overview' && (
        <Stack sx={{ gap: 2.5 }}>
          {/* Row 1 — patient data | case info. Two 6/6 cards on desktop,
              stretched to the same bottom edge; stacked in the same
              order on mobile. When the summary is not viewable (no
              consent / not Pharmacist-or-Doctor) the consent note
              takes the patient card's place. */}
          <Grid container spacing={2.5} sx={{ alignItems: 'stretch' }} data-testid="overview-row-1">
            <Grid size={{ xs: 12, lg: 6 }}>
              {showSummary ? (
                <PatientDataCard patientId={c.patientId} />
              ) : (
                <Card sx={{ height: '100%' }}>
                  <CardContent>
                    <Stack sx={{ gap: 1.5 }}>
                      <Typography variant="h6">{t('consultation.detail.clinicalSummary')}</Typography>
                      {!c.clinicalSummaryConsentGranted ? (
                        <Alert severity="info" variant="outlined">
                          {t('consultation.detail.consentNotGranted')}
                        </Alert>
                      ) : (
                        <Alert severity="info" variant="outlined">
                          {t('consultation.detail.summaryStaffOnly')}
                        </Alert>
                      )}
                    </Stack>
                  </CardContent>
                </Card>
              )}
            </Grid>
            <Grid size={{ xs: 12, lg: 6 }}>
              <Card sx={{ height: '100%' }}>
                <CardContent>
                  <Stack sx={{ gap: 1.5 }}>
                    <Typography variant="h6">{t('consultation.detail.caseInfo')}</Typography>
                    <Field label={t('consultation.detail.complaint')} value={c.chiefComplaintAndSymptoms ?? '—'} pre />
                    <Field label={t('consultation.detail.fee')} value={formatFee(c.agreedFeeAmount, language)} />
                    {isFree && (
                      <Chip size="small" color="success" label={t('consultation.accept.freeLabel')} />
                    )}
                    <Field
                      label={t('consultation.detail.assignedPharmacist')}
                      value={shortId(c.pharmacistProfileId)}
                    />
                    <Field label={t('consultation.detail.requestedAt')} value={formatDateTime(c.requestedAtUtc, language)} />
                    <Field label={t('consultation.detail.expiresAt')} value={formatDateTime(c.expiresAtUtc, language)} />
                    {c.acceptedAtUtc && (
                      <Field label={t('consultation.detail.acceptedAt')} value={formatDateTime(c.acceptedAtUtc, language)} />
                    )}
                    {c.completedAtUtc && (
                      <Field label={t('consultation.detail.completedAt')} value={formatDateTime(c.completedAtUtc, language)} />
                    )}
                    {c.rejectionReason && (
                      <Field label={t('consultation.detail.rejectionReason')} value={c.rejectionReason} pre />
                    )}
                    {video?.providerType && (
                      <Field label={t('consultation.detail.videoProvider')} value={video.providerType} />
                    )}
                    {video?.sessionStatus && (
                      <Field
                        label={t('consultation.detail.videoStatus')}
                        value={formatVideoSessionStatus(video.sessionStatus, language)}
                      />
                    )}
                  </Stack>
                </CardContent>
              </Card>
            </Grid>
          </Grid>
          {/* Row 2 — intake answers | timeline, same equal-height row.
              Intake answers (BACKEND_FIXES.md #6) — the patient's own
              words at creation. An explicit empty list means "none";
              a consultation predating mandatory intake has no intake
              object at all, and says so instead of blank fields. */}
          <Grid container spacing={2.5} sx={{ alignItems: 'stretch' }} data-testid="overview-row-2">
            <Grid size={{ xs: 12, lg: 6 }}>
              <Card sx={{ height: '100%' }}>
                <CardContent>
                  <Stack sx={{ gap: 1.5 }}>
                    <Typography variant="h6">{t('consultation.detail.intake.title')}</Typography>
                    {c.intake ? (
                      <IntakeBody intake={c.intake} disclaimerVersion={c.disclaimerVersion ?? null} />
                    ) : (
                      <Typography variant="body2" color="text.secondary">
                        {t('consultation.detail.intake.notAvailable')}
                      </Typography>
                    )}
                  </Stack>
                </CardContent>
              </Card>
            </Grid>
            <Grid size={{ xs: 12, lg: 6 }}>
              <CaseTimeline events={events} />
            </Grid>
          </Grid>
          {/* Row 3 — clinical summary, full width. Its sections sit in
              a 2-column inner grid (see ClinicalSummaryCard) so the
              wide card stays compact instead of one long list. */}
          {showSummary && (
            <Box data-testid="overview-summary-row">
              <ClinicalSummaryCard patientId={c.patientId} resolveHerbName={displayHerbName} />
            </Box>
          )}
        </Stack>
      )}

      {tab === 'recommendation' && (
        <>
          {detail.data.prescription ? (
            <Card>
              <CardContent>
                <Stack sx={{ gap: 1.5 }}>
                  <Typography variant="h6">{t('consultation.detail.prescription')}</Typography>
                  {detail.data.prescription.prescriptionNumber && (
                    <Field label={t('consultation.detail.prescriptionNumber')} value={detail.data.prescription.prescriptionNumber} />
                  )}
                  {detail.data.prescription.clinicalDiagnosisSummary && (
                    <Field label={t('consultation.detail.diagnosis')} value={detail.data.prescription.clinicalDiagnosisSummary} pre />
                  )}
                  <Box>
                    <Typography variant="caption" color="text.secondary">
                      {t('consultation.detail.prescribedHerbs')}
                    </Typography>
                    {herbs !== null && herbs.length > 0 && (
                      <Box component="ul" sx={{ m: 0, mt: 0.5, ps: 2.5 }}>
                        {herbs.map((h, i) => (
                          <Typography key={h.herbId ?? `${h.herbName}-${i}`} component="li" variant="body2">
                            {[displayHerbName(h), h.dosage, h.frequency, h.durationDays !== null && h.durationDays !== undefined ? t('consultation.detail.herbDuration', { days: h.durationDays }) : null]
                              .filter(Boolean)
                              .join(' · ')}
                          </Typography>
                        ))}
                      </Box>
                    )}
                    {herbs !== null && herbs.length === 0 && (
                      <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
                        {t('consultation.detail.none')}
                      </Typography>
                    )}
                    {herbs === null && detail.data.prescription.prescribedHerbsJson && (
                      <Typography component="pre" dir="auto" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', fontFamily: 'inherit', mt: 0.5 }}>
                        {detail.data.prescription.prescribedHerbsJson}
                      </Typography>
                    )}
                  </Box>
                  <Field
                    label={t('consultation.detail.prescriptionDuration')}
                    value={t('consultation.detail.prescriptionDurationValue', { days: detail.data.prescription.durationDays })}
                  />
                  {detail.data.prescription.drugHerbInteractionWarnings && (
                    <Field label={t('consultation.detail.interactionWarnings')} value={detail.data.prescription.drugHerbInteractionWarnings} pre />
                  )}
                  {detail.data.prescription.dietaryAndLifestyleInstructions && (
                    <Field label={t('consultation.detail.lifestyleInstructions')} value={detail.data.prescription.dietaryAndLifestyleInstructions} pre />
                  )}
                  {detail.data.prescription.pdfDocumentUrl && (
                    <Typography variant="body2" dir="ltr">
                      {detail.data.prescription.pdfDocumentUrl}
                    </Typography>
                  )}
                </Stack>
              </CardContent>
            </Card>
          ) : (
            <Card>
              <EmptyState title={t('consultation.detail.noPrescription')} minHeight={180} />
            </Card>
          )}
        </>
      )}

      {acceptOpen && (
        <AcceptConsultationDialog
          open
          agreedFeeAmount={c.agreedFeeAmount}
          loading={accept.isPending}
          onClose={() => setAcceptOpen(false)}
          onConfirm={(fee) => accept.mutate({ id: c.id, fee })}
        />
      )}
      {rejectOpen && (
        <RejectConsultationDialog
          open
          loading={reject.isPending}
          onClose={() => setRejectOpen(false)}
          onConfirm={(reason) => reject.mutate({ id: c.id, reason })}
        />
      )}
      {reviewOpen && (
        <RedFlagReviewDialog
          open
          loading={reviewRedFlag.isPending}
          onClose={() => setReviewOpen(false)}
          onConfirm={(decision, notes) => reviewRedFlag.mutate({ id: c.id, decision, notes })}
        />
      )}
      {prescriptionOpen && (
        <HerbalPrescriptionDialog
          open
          loading={issuePrescription.isPending}
          onClose={() => setPrescriptionOpen(false)}
          onConfirm={(request) => issuePrescription.mutate({ id: c.id, request })}
        />
      )}
    </>
  );
}

/**
 * Timeline from the detail DTO only — every event needs its real
 * timestamp; an event with no timestamp is skipped, never invented.
 * (Rejection has no timestamp in the DTO, so it stays in the case-info
 * card as the reason, not in the timeline.)
 */
function buildTimelineEvents(
  detail: ConsultationDetailResponse,
  videoDurationNote?: string,
): TimelineEvent[] {
  const c = detail.consultation;
  const video = detail.videoSession;
  const events: TimelineEvent[] = [
    { id: 'received', type: 'received', at: c.requestedAtUtc, actor: 'system' },
  ];
  if (c.acceptedAtUtc) events.push({ id: 'accepted', type: 'accepted', at: c.acceptedAtUtc, actor: 'pharmacist' });
  if (detail.chatRoom?.openedAtUtc) events.push({ id: 'chatOpened', type: 'chatOpened', at: detail.chatRoom.openedAtUtc, actor: 'system' });
  if (video?.startedAtUtc) events.push({ id: 'videoStarted', type: 'videoStarted', at: video.startedAtUtc, actor: 'pharmacist' });
  if (video?.endedAtUtc) {
    events.push({
      id: 'videoEnded',
      type: 'videoEnded',
      at: video.endedAtUtc,
      actor: 'pharmacist',
      note: videoDurationNote,
    });
  }
  if (detail.prescription?.issuedAtUtc) events.push({ id: 'prescriptionIssued', type: 'prescriptionIssued', at: detail.prescription.issuedAtUtc, actor: 'pharmacist' });
  if (c.completedAtUtc) events.push({ id: 'completed', type: 'completed', at: c.completedAtUtc, actor: 'system' });
  return events;
}

/** The review decision as a localized label; unknown values pass through raw. */
function redFlagDecisionLabel(decision: string, t: TFunction): string {
  if (decision === 'Cleared') return t('consultation.detail.redFlag.decision.Cleared');
  if (decision === 'EmergencyReferral') return t('consultation.detail.redFlag.decision.EmergencyReferral');
  return decision;
}

/**
 * Intake answers (guide §3.6) — every row comes from the stored intake;
 * an explicit empty list renders as "none" (never a blank row), and
 * additional notes only render when the patient wrote some.
 */
function IntakeBody({
  intake,
  disclaimerVersion,
}: {
  intake: ConsultationIntakeResponse;
  disclaimerVersion: string | null;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  return (
    <>
      <Field label={t('consultation.detail.intake.symptomDuration')} value={intake.symptomDuration} pre />
      <Field
        label={t('consultation.detail.intake.severity')}
        value={formatSymptomSeverity(intake.symptomSeverity, language)}
      />
      <IntakeList label={t('consultation.detail.allergies')} items={intake.allergies} />
      <IntakeList label={t('consultation.detail.medications')} items={intake.currentMedications} />
      <IntakeList label={t('consultation.detail.conditions')} items={intake.chronicConditions} />
      <Field
        label={t('consultation.detail.intake.pregnant')}
        value={t(
          intake.isPregnantOrBreastfeeding
            ? 'consultation.detail.intake.pregnantYes'
            : 'consultation.detail.intake.pregnantNo',
        )}
      />
      {intake.additionalNotes && (
        <Field label={t('consultation.detail.intake.additionalNotes')} value={intake.additionalNotes} pre />
      )}
      {disclaimerVersion && (
        <Typography variant="body2" color="text.secondary">
          {t('consultation.detail.intake.disclaimerVersion', { version: disclaimerVersion })}
        </Typography>
      )}
    </>
  );
}

function IntakeList({ label, items }: { label: string; items: string[] }) {
  const { t } = useTranslation();
  return (
    <Box>
      <Typography variant="caption" color="text.secondary">
        {label}
      </Typography>
      {items.length > 0 ? (
        <Box component="ul" sx={{ m: 0, mt: 0.5, ps: 2.5 }}>
          {items.map((item, i) => (
            <Typography key={`${item}-${i}`} component="li" variant="body2">
              {item}
            </Typography>
          ))}
        </Box>
      ) : (
        <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
          {t('consultation.detail.none')}
        </Typography>
      )}
    </Box>
  );
}

function Field({ label, value, pre = false }: { label: string; value: string; pre?: boolean }) {
  return (
    <Box>
      <Typography variant="caption" color="text.secondary">
        {label}
      </Typography>
      {pre ? (
        <Typography component="pre" dir="auto" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere', fontFamily: 'inherit', mt: 0.5 }}>
          {value}
        </Typography>
      ) : (
        <Typography variant="body2" sx={{ mt: 0.5 }}>
          {value}
        </Typography>
      )}
    </Box>
  );
}
