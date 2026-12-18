import { useMemo, useState, type ReactNode } from 'react';
import {
  Alert,
  Box,
  Button,
  Grid,
  Stack,
  Tab,
  Tabs,
  Typography,
} from '@mui/material';
import ScheduleOutlined from '@mui/icons-material/ScheduleOutlined';
import HourglassEmptyOutlined from '@mui/icons-material/HourglassEmptyOutlined';
import CheckCircleOutlined from '@mui/icons-material/CheckCircleOutlined';
import TaskAltOutlined from '@mui/icons-material/TaskAltOutlined';
import VideocamOutlined from '@mui/icons-material/VideocamOutlined';
import TimerOutlined from '@mui/icons-material/TimerOutlined';
import SpeedOutlined from '@mui/icons-material/SpeedOutlined';
import PregnantWomanOutlined from '@mui/icons-material/PregnantWomanOutlined';
import WarningAmberOutlined from '@mui/icons-material/WarningAmberOutlined';
import MedicationOutlined from '@mui/icons-material/MedicationOutlined';
import MonitorHeartOutlined from '@mui/icons-material/MonitorHeartOutlined';
import ChatOutlined from '@mui/icons-material/ChatOutlined';
import DownloadOutlined from '@mui/icons-material/DownloadOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { Link as RouterLink, useParams, useSearchParams } from 'react-router-dom';
import { PageHeader, type PageHeaderMetaItem } from '@/shared/components/PageHeader';
import { useTranslation } from 'react-i18next';
import { ErrorState } from '@/shared/components/ErrorState';
import { EmptyState } from '@/shared/components/EmptyState';
import { LoadingState } from '@/shared/components/LoadingState';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge, type IndicatorShape } from '@/shared/components/StatusBadge';
import { ltrIsolateSx, numericSx } from '@/shared/theme/theme';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import type { StatusTone } from '@/shared/types/common';
import { saveBlob } from '@/features/reports/api/reportsApi';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { PERMISSIONS as P } from '@/features/access-control/permissions';
import { CLINICAL_STAFF_ROLES, isConsultantRole } from '@/features/access-control/policy';
import { useUiStore } from '@/app/store/uiStore';
import {
  formatDateTime,
  formatFee,
  formatSymptomSeverity,
  formatVideoSessionStatus,
  shortId,
} from '@/shared/utils/format';
import { buildHerbLookup, resolveHerbName } from '../utils/herbs';
import {
  type ConsultationDetailResponse,
  type ConsultationIntakeResponse,
  type PrescriptionItemDto,
} from '../api/consultationApi';
import {
  useAcceptConsultation,
  useCancelConsultation,
  useConsultationDetail,
  useHerbs,
  useIssuePrescription,
  useRejectConsultation,
} from '../hooks/useConsultations';
import { chatApi, type AttachmentResponse } from '../api/chatApi';
import { ATTACHMENT_ERRORS, attachmentKeys, attachmentsApi, resolveAttachmentQuery } from '../api/attachmentsApi';
import { ConsultationStatusChip } from '../components/ConsultationStatusChip';
import { consultantSpecializationLabel } from '../components/PharmacistProfileForm';
import { AcceptConsultationDialog } from '../components/AcceptConsultationDialog';
import { RejectConsultationDialog } from '../components/RejectConsultationDialog';
import { CancelConsultationDialog } from '../components/CancelConsultationDialog';
import { HerbalPrescriptionDialog } from '../components/HerbalPrescriptionDialog';
import { ClinicalSummaryCard } from '../components/ClinicalSummaryCard';
import { PatientDataCard } from '../components/PatientDataCard';
import { CaseTimeline, type TimelineEvent } from '../components/CaseTimeline';
import {
  ChipList,
  GroupLabel,
  InfoRow,
  InfoTile,
  QuoteBlock,
  SectionCard,
  SoftChip,
  tonePaths,
  type Tone,
} from '../components/detailUi';

type DetailTab = 'overview' | 'recommendation' | 'files';

/** Files page size — one screen of a consultation's attachments. */
const FILES_PAGE_SIZE = 20;

/**
 * Consultation detail — tabs نظرة عامة / التوصية, plus الملفات (Files)
 * for the roles the attachments endpoint serves.
 *
 * The chat lives ONLY on the Messages page — there is no conversation
 * tab here (the tab, its ChatPanel and the inline VideoCallPanel were
 * removed: chat-messages-only patch). Video is started from the Messages
 * header; this page keeps only the video session summary (provider /
 * status in the case-info card) and the timeline events.
 *
 * Layout: the faceplate (PageHeader) is the case's ID band: back link,
 * title + status, the actions, a meta row (patient, pharmacist, fee,
 * requested at) and the tabs on its bottom edge. Those four facts live
 * only in the band, not again in the case-info section. The overview tab is aligned ROWS,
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
 * - Pharmacist with `consultation.case.manage` on Pending or
 *   PendingApproval: Accept (fee prefilled with the agreed fee, must
 *   be >= 0 — 0 = a free consultation) and Reject (reason required).
 *   The backend enforces "assigned pharmacist only" — the list
 *   only ever shows a pharmacist their own cases, so the buttons need no
 *   extra client-side assignment check.
 * - Pharmacist with `consultation.case.manage` on any non-terminal
 *   status (Pending, PendingApproval, AcceptedAwaitingPayment,
 *   Confirmed, ActiveChat, InVideoCall): Cancel (reason required).
 *   The backend frees the booked slot and 409s when the status no
 *   longer allows it (already cancelled / completed / Rejected /
 *   Expired — see `cancelErrorKey` in useConsultations). After a
 *   cancel the page shows the Cancelled chip, the reason in the
 *   case-info card and a `cancelled` timeline event.
 * - Red flags: none. The backend has no red-flag detection, no
 *   red-flag fields on the consultation DTO and no
 *   `POST /consultations/{id}/red-flag-review` endpoint, so the old
 *   banner, review dialog and the accept/prescribe gating were removed
 *   (a review button that could only ever 404 was a broken action).
 * - Files tab: `GET /api/consultations/{id}/attachments` — the files
 *   shared in the consultation's chat. The route is for participants
 *   only (Patient / Consultant / Pharmacist / Doctor; admin roles get
 *   403, a non-participant gets 403 from the handler), so the tab is
 *   offered to the clinical roles only. It is a read, so it stays
 *   available while the module is read-only. Downloads re-sign the
 *   short-lived link through `chatApi.downloadAttachment`.
 * - The overview tab also shows the patient's intake answers
 *   (symptom duration/severity, allergies, medications, conditions,
 *   pregnancy answer, notes) — an explicit empty list renders as
 *   "none", and a consultation predating mandatory intake says so
 *   instead of showing blank fields.
 * - Pharmacist with `consultation.case.manage` on ActiveChat /
 *   InVideoCall / Confirmed (and no prescription yet): Issue
 *   prescription. The backend accepts Confirmed directly (no
 *   Confirmed → ActiveChat transition exists — open team question),
 *   so the button is enabled there too. Issuing closes the chat and
 *   completes the consultation — the dialog says so up front. The
 *   gate is `case.manage`, NOT `recommendation.issue` (that key does
 *   not exist in the backend — BACKEND_FIXES.md #19).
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
  // The attachments routes are participants-only (no admin role), and
  // a Patient never reaches this console — so the clinical roles.
  const canSeeFiles = role !== null && CLINICAL_STAFF_ROLES.includes(role);
  const tabs: DetailTab[] = canSeeFiles ? ['overview', 'recommendation', 'files'] : ['overview', 'recommendation'];
  const tab: DetailTab =
    tabParam === 'recommendation' || (tabParam === 'files' && canSeeFiles) ? tabParam : 'overview';
  const setTab = (next: DetailTab) => {
    setSearchParams(next === 'overview' ? {} : { tab: next }, { replace: true });
  };

  const [acceptOpen, setAcceptOpen] = useState(false);
  const [rejectOpen, setRejectOpen] = useState(false);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [prescriptionOpen, setPrescriptionOpen] = useState(false);

  const detail = useConsultationDetail(id);
  const accept = useAcceptConsultation({ onSuccess: () => setAcceptOpen(false) });
  const reject = useRejectConsultation({ onSuccess: () => setRejectOpen(false) });
  const cancel = useCancelConsultation({ onSuccess: () => setCancelOpen(false) });
  const issuePrescription = useIssuePrescription({ onSuccess: () => setPrescriptionOpen(false) });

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
  // Accept/Reject are open from Pending AND PendingApproval (the
  // backend accepts from both — repo backend 679a664 flow).
  const isPending = c?.status === 'Pending' || c?.status === 'PendingApproval';
  const canManage = isConsultantRole(role) && can(P.consultationCaseManage);
  const showAcceptReject = Boolean(isPending && canManage);
  // Cancel is open from every non-terminal status (the backend 409s
  // Cancelled / Completed / Rejected / Expired — see cancelErrorKey).
  const showCancel = Boolean(
    canManage &&
      c?.status !== null &&
      c?.status !== undefined &&
      // AwaitingFeeApproval is non-terminal too: `Consultation.Cancel` only refuses the four terminal states.
      ['Pending', 'PendingApproval', 'AwaitingFeeApproval', 'AcceptedAwaitingPayment', 'Confirmed', 'ActiveChat', 'InVideoCall'].includes(c.status),
  );
  const showPrescriptionButton =
    Boolean(
      canManage &&
        (c?.status === 'ActiveChat' || c?.status === 'InVideoCall' || c?.status === 'Confirmed'),
    ) && !detail.data?.prescription;
  const showSummary =
    Boolean(c?.clinicalSummaryConsentGranted) && (isConsultantRole(role) || role === 'Doctor');

  // Fee 0 = a free consultation. `isFree` drives the free chip on the
  // overview fee field; the chat notes about payment/free (which used
  // to live on the removed conversation tab) now live on the Messages
  // page, where the chat is.
  const isFree = c?.agreedFeeAmount === 0;

  const backTo = { to: '/app/consultations', label: t('consultation.detail.back') };
  const plainTitle = t('consultation.detail.title', { id: shortId(id) });

  if (detail.isLoading) {
    return (
      <Box>
        <PageHeader back={backTo} title={plainTitle} />
        <LoadingState minHeight={320} />
      </Box>
    );
  }
  if (detail.isError) {
    return (
      <Box>
        <PageHeader back={backTo} title={plainTitle} testId="detail-top-bar" />
        <ErrorState title={t('uiConsult.detail.loadFailed')} onRetry={() => void detail.refetch()} />
      </Box>
    );
  }
  if (!detail.data || !c) {
    return (
      <Box>
        <PageHeader back={backTo} title={plainTitle} testId="detail-top-bar" />
        <EmptyState
          title={t('consultation.detail.notFound', { id })}
          description={t('uiConsult.detail.notFoundHint')}
          action={
            <Button component={RouterLink} to="/app/consultations" variant="outlined" size="small">
              {t('consultation.detail.back')}
            </Button>
          }
        />
      </Box>
    );
  }

  // Display name for a stored prescription item in the current UI
  // language: a Herb item's catalog herbId resolves to the catalog
  // name (so old prescriptions stored in the other language — e.g.
  // RX-20261130-70263328 stored as "زنجبيل" — show "Ginger" in the
  // English UI); a Medication item, a custom herb (null id) or an
  // unknown id shows its stored name verbatim.
  const displayHerbName = (item: PrescriptionItemDto): string =>
    resolveHerbName(item, herbLookup, language);
  const video = detail.data.videoSession;
  const videoDurationNote =
    video?.durationSeconds !== null && video?.durationSeconds !== undefined
      ? t('consultation.detail.videoDurationValue', { seconds: video.durationSeconds })
      : undefined;
  const events = buildTimelineEvents(detail.data, videoDurationNote);
  const ltrValue = (v: string) => <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx }}>{v}</Box>;
  const meta: PageHeaderMetaItem[] = [
    {
      id: 'patient',
      label: t('consultation.detail.patientName'),
      value: c.patientName ? <bdi>{c.patientName}</bdi> : ltrValue(shortId(c.patientId)),
      emphasis: true,
    },
    {
      id: 'consultant',
      label: c.consultantName ? t('consultation.detail.consultantName') : t('consultation.detail.assignedPharmacist'),
      value: c.consultantName ? <bdi>{c.consultantName}</bdi> : ltrValue(shortId(c.consultantProfileId)),
    },
    {
      id: 'fee',
      label: t('consultation.detail.fee'),
      value: (
        <Box component="span" sx={{ display: 'inline-flex', alignItems: 'center', gap: 1, flexWrap: 'wrap' }}>
          {ltrValue(formatFee(c.agreedFeeAmount, language))}
          {isFree && <StatusBadge tone="success" indicator="dot" label={t('consultation.accept.freeLabel')} />}
        </Box>
      ),
    },
    { id: 'requested', label: t('consultation.detail.requestedAt'), value: ltrValue(formatDateTime(c.requestedAtUtc, language)) },
  ];

  return (
    <Box>
      {/* Faceplate = the case's ID band: who, with whom, for how much,
          since when; the actions at the end of the title row and the
          tabs on its bottom edge. No video button here: video starts
          from the Messages page header. */}
      <PageHeader
        testId="detail-top-bar"
        back={backTo}
        title={t('consultation.detail.title', { id: shortId(c.id) })}
        titleAdornment={<ConsultationStatusChip status={c.status} />}
        meta={meta}
        actions={
          showAcceptReject || showPrescriptionButton || showCancel ? (
            <>
              {showPrescriptionButton && (
                <Button
                  variant="contained"
                  disabled={issuePrescription.isPending}
                  onClick={() => setPrescriptionOpen(true)}
                >
                  {t('consultation.prescription.issue')}
                </Button>
              )}
              {showAcceptReject && (
                <>
                  <Button
                    variant="contained"
                    disabled={accept.isPending || reject.isPending}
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
              {showCancel && (
                <Button
                  variant="outlined"
                  color="error"
                  disabled={cancel.isPending}
                  onClick={() => setCancelOpen(true)}
                >
                  {t('consultation.cancel.submit')}
                </Button>
              )}
            </>
          ) : undefined
        }
        tabs={
          <Tabs
            value={tab}
            onChange={(_, value: DetailTab) => setTab(value)}
            aria-label={t('consultation.detail.tabsLabel')}
            variant="scrollable"
            allowScrollButtonsMobile
          >
            {tabs.map((tabId) => (
              <Tab
                key={tabId}
                value={tabId}
                label={tabId === 'files' ? t('consultExtra.files.tab') : t(`consultation.detail.tabs.${tabId}`)}
              />
            ))}
          </Tabs>
        }
      />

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
                <SectionCard title={t('consultation.detail.clinicalSummary')}>
                  <Alert severity="info" variant="outlined">
                    {!c.clinicalSummaryConsentGranted
                      ? t('consultation.detail.consentNotGranted')
                      : t('consultation.detail.summaryStaffOnly')}
                  </Alert>
                </SectionCard>
              )}
            </Grid>
            <Grid size={{ xs: 12, lg: 6 }}>
              <SectionCard title={t('consultation.detail.caseInfo')}>
                <QuoteBlock label={t('consultation.detail.complaint')} text={c.chiefComplaintAndSymptoms ?? '—'} />
                <Grid container spacing={1.5}>
                  {c.consultantSpecialization && (
                    <Grid size={{ xs: 6 }}>
                      <InfoTile icon={<MedicationOutlined />} label={t('consultation.detail.consultantSpecialization')}
                        value={consultantSpecializationLabel(c.consultantSpecialization, t)} />
                    </Grid>
                  )}
                  {c.unreadMessageCount !== null && c.unreadMessageCount !== undefined && (
                    <Grid size={{ xs: 6 }}>
                      <InfoTile icon={<ChatOutlined />} label={t('consultation.detail.unreadMessages')}
                        value={String(c.unreadMessageCount)} />
                    </Grid>
                  )}
                  {video?.providerType && (
                    <Grid size={{ xs: 6 }}>
                      <InfoTile icon={<VideocamOutlined />} label={t('consultation.detail.videoProvider')}
                        value={video.providerType} />
                    </Grid>
                  )}
                  {video?.sessionStatus && (
                    <Grid size={{ xs: 6 }}>
                      <InfoTile icon={<VideocamOutlined />} label={t('consultation.detail.videoStatus')}
                        value={formatVideoSessionStatus(video.sessionStatus, language)} />
                    </Grid>
                  )}
                </Grid>
                <Box>
                  <GroupLabel>{t('consultation.detail.sections.dates')}</GroupLabel>
                  <Grid container spacing={2}>
                    <Grid size={{ xs: 12, sm: 6 }}>
                      <InfoRow icon={<HourglassEmptyOutlined />} tone="warning" label={t('consultation.detail.expiresAt')}
                        value={formatDateTime(c.expiresAtUtc, language)} />
                    </Grid>
                    {c.acceptedAtUtc && (
                      <Grid size={{ xs: 12, sm: 6 }}>
                        <InfoRow icon={<CheckCircleOutlined />} tone="success" label={t('consultation.detail.acceptedAt')}
                          value={formatDateTime(c.acceptedAtUtc, language)} />
                      </Grid>
                    )}
                    {c.completedAtUtc && (
                      <Grid size={{ xs: 12, sm: 6 }}>
                        <InfoRow icon={<TaskAltOutlined />} tone="success" label={t('consultation.detail.completedAt')}
                          value={formatDateTime(c.completedAtUtc, language)} />
                      </Grid>
                    )}
                    {c.scheduledStartUtc && (
                      <Grid size={{ xs: 12, sm: 6 }}>
                        <InfoRow icon={<ScheduleOutlined />} label={t('consultation.detail.scheduledStart')}
                          value={formatDateTime(c.scheduledStartUtc, language)} />
                      </Grid>
                    )}
                    {c.scheduledEndUtc && (
                      <Grid size={{ xs: 12, sm: 6 }}>
                        <InfoRow icon={<ScheduleOutlined />} label={t('consultation.detail.scheduledEnd')}
                          value={formatDateTime(c.scheduledEndUtc, language)} />
                      </Grid>
                    )}
                    {c.lastMessageAtUtc && (
                      <Grid size={{ xs: 12, sm: 6 }}>
                        <InfoRow icon={<ChatOutlined />} label={t('consultation.detail.lastMessageAt')}
                          value={formatDateTime(c.lastMessageAtUtc, language)} />
                      </Grid>
                    )}
                  </Grid>
                </Box>
                {c.rejectionReason && (
                  <QuoteBlock tone="error" label={t('consultation.detail.rejectionReason')} text={c.rejectionReason} />
                )}
                {c.cancellationReason && (
                  <QuoteBlock tone="error" label={t('consultation.detail.cancellationReason')} text={c.cancellationReason} />
                )}
              </SectionCard>
            </Grid>
          </Grid>
          {/* Row 2 — intake answers | timeline, same equal-height row.
              Intake answers (BACKEND_FIXES.md #6) — the patient's own
              words at creation. An explicit empty list means "none";
              a consultation predating mandatory intake has no intake
              object at all, and says so instead of blank fields. */}
          <Grid container spacing={2.5} sx={{ alignItems: 'stretch' }} data-testid="overview-row-2">
            <Grid size={{ xs: 12, lg: 6 }}>
              <SectionCard title={t('consultation.detail.intake.title')}>
                {c.intake ? (
                  <IntakeBody intake={c.intake} disclaimerVersion={c.disclaimerVersion ?? null} />
                ) : (
                  <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                    {t('consultation.detail.intake.notAvailable')}
                  </Typography>
                )}
              </SectionCard>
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
        detail.data.prescription ? (
          <SectionCard
            title={t('consultation.detail.prescription')}
            subtitle={
              detail.data.prescription.prescriptionNumber ? (
                <>
                  {t('consultation.detail.prescriptionNumber')}:{' '}
                  <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx, color: 'text.primary', fontWeight: 600 }}>
                    {detail.data.prescription.prescriptionNumber}
                  </Box>
                </>
              ) : undefined
            }
          >
            {detail.data.prescription.clinicalDiagnosisSummary && (
              <Field label={t('consultation.detail.diagnosis')} value={detail.data.prescription.clinicalDiagnosisSummary} pre />
            )}
            <Box>
              <Typography variant="caption" component="p" sx={{ color: 'text.secondary', mb: 0.5 }}>
                {t('consultation.detail.prescribedHerbs')}
              </Typography>
              {/* Unified prescription (new backend): the items are
                  a real array on the DTO — read them directly,
                  never parse a JSON string. A Herb item with a
                  catalog herbId resolves to the current UI
                  language; a Medication item shows its stored
                  name verbatim. Per-item duration is a free-text
                  string, shown as typed. */}
              {detail.data.prescription.items.length > 0 ? (
                <Box component="ol" sx={{ m: 0, p: 0, listStyle: 'none', borderTop: '1px solid', borderColor: 'surface.line2' }}>
                  {detail.data.prescription.items.map((item, i) => (
                    <Box
                      component="li"
                      key={item.id ?? `${item.name}-${i}`}
                      sx={{ display: 'flex', gap: 1.5, py: 1, borderBottom: '1px solid', borderColor: 'surface.line2' }}
                    >
                      <Box component="span" aria-hidden sx={{ ...numericSx, color: 'text.secondary', minWidth: 20, fontSize: 13 }}>{i + 1}</Box>
                      <Typography component="span" variant="body2" dir="auto" sx={{ overflowWrap: 'anywhere' }}>
                        {[displayHerbName(item), item.dosage, item.frequency, item.duration]
                          .filter(Boolean)
                          .join(' · ')}
                      </Typography>
                    </Box>
                  ))}
                </Box>
              ) : (
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {t('consultation.detail.none')}
                </Typography>
              )}
            </Box>
            <Field
              label={t('consultation.detail.prescriptionDuration')}
              value={t('consultation.detail.prescriptionDurationValue', { days: detail.data.prescription.durationDays })}
            />
            {detail.data.prescription.interactionWarnings && (
              <Field label={t('consultation.detail.interactionWarnings')} value={detail.data.prescription.interactionWarnings} pre />
            )}
            {detail.data.prescription.dietaryAndLifestyleInstructions && (
              <Field label={t('consultation.detail.lifestyleInstructions')} value={detail.data.prescription.dietaryAndLifestyleInstructions} pre />
            )}
            {detail.data.prescription.pdfDocumentUrl && (
              <Typography variant="body2" dir="ltr" translate="no" sx={{ textAlign: 'start', overflowWrap: 'anywhere', color: 'text.secondary' }}>
                {detail.data.prescription.pdfDocumentUrl}
              </Typography>
            )}
          </SectionCard>
        ) : (
          <SectionCard title={t('consultation.detail.prescription')}>
            <EmptyState
              title={t('consultation.detail.noPrescription')}
              description={showPrescriptionButton ? t('uiConsult.detail.noPrescriptionCanIssue') : t('uiConsult.detail.noPrescriptionHint')}
              action={
                showPrescriptionButton ? (
                  <Button variant="contained" size="small" disabled={issuePrescription.isPending} onClick={() => setPrescriptionOpen(true)}>
                    {t('consultation.prescription.issue')}
                  </Button>
                ) : undefined
              }
              minHeight={180}
            />
          </SectionCard>
        )
      )}

      {/* Keyed by id so the pager restarts at page 1 for another consultation. */}
      {tab === 'files' && canSeeFiles && <ConsultationFilesTab key={c.id} consultationId={c.id} />}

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
      {cancelOpen && (
        <CancelConsultationDialog
          open
          loading={cancel.isPending}
          onClose={() => setCancelOpen(false)}
          onConfirm={(reason) => cancel.mutate({ id: c.id, reason })}
          scheduledStartUtc={c?.scheduledStartUtc ?? null}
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
    </Box>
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
  // The DTO carries no canceller: in this staff-only console the
  // cancel action is the pharmacist's, so the actor is 'pharmacist'
  // (a patient-side cancel from Flutter shows the same way).
  if (c.cancelledAtUtc) events.push({ id: 'cancelled', type: 'cancelled', at: c.cancelledAtUtc, actor: 'pharmacist' });
  return events;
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
  const severityTone = SEVERITY_TONE[intake.symptomSeverity ?? ''] ?? 'primary';
  return (
    <>
      <Grid container spacing={1.5}>
        <Grid size={{ xs: 12, sm: 6 }}>
          <InfoTile icon={<TimerOutlined />} label={t('consultation.detail.intake.symptomDuration')}
            value={intake.symptomDuration} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <InfoTile icon={<SpeedOutlined />} tone={severityTone} label={t('consultation.detail.intake.severity')}>
            <Box sx={{ mt: 0.75 }}>
              <SoftChip tone={severityTone} label={formatSymptomSeverity(intake.symptomSeverity, language)} />
            </Box>
          </InfoTile>
        </Grid>
        <Grid size={{ xs: 12 }}>
          <InfoTile
            icon={<PregnantWomanOutlined />}
            label={t('consultation.detail.intake.pregnant')}
            value={t(
              intake.isPregnantOrBreastfeeding
                ? 'consultation.detail.intake.pregnantYes'
                : 'consultation.detail.intake.pregnantNo',
            )}
          />
        </Grid>
      </Grid>
      <IntakeList icon={<WarningAmberOutlined />} tone="error" label={t('consultation.detail.allergies')} items={intake.allergies} />
      <IntakeList icon={<MedicationOutlined />} tone="info" label={t('consultation.detail.medications')} items={intake.currentMedications} />
      <IntakeList icon={<MonitorHeartOutlined />} tone="warning" label={t('consultation.detail.conditions')} items={intake.chronicConditions} />
      {intake.additionalNotes && (
        <QuoteBlock label={t('consultation.detail.intake.additionalNotes')} text={intake.additionalNotes} />
      )}
      {disclaimerVersion && (
        <Typography variant="caption" sx={{ color: 'text.secondary' }}>
          {t('consultation.detail.intake.disclaimerVersion', { version: disclaimerVersion })}
        </Typography>
      )}
    </>
  );
}

/** Backend `SymptomSeverity` → chip tone. */
const SEVERITY_TONE: Record<string, Tone> = { Mild: 'success', Moderate: 'warning', Severe: 'error' };

function IntakeList({ label, items, icon, tone }: { label: string; items: string[]; icon: ReactNode; tone: Tone }) {
  const { t } = useTranslation();
  return (
    <Box>
      <Typography
        variant="caption"
        component="div"
        sx={{
          color: 'text.secondary',
          display: 'flex',
          alignItems: 'center',
          gap: 0.75,
          mb: 0.75,
          '& svg': { fontSize: 16, color: tonePaths(tone).text },
        }}
      >
        <Box component="span" aria-hidden sx={{ display: 'inline-flex' }}>{icon}</Box>
        {label}
      </Typography>
      <ChipList items={items} tone={tone} emptyText={t('consultation.detail.none')} />
    </Box>
  );
}

function Field({ label, value, pre = false }: { label: string; value: string; pre?: boolean }) {
  return (
    <Box>
      <Typography variant="caption" sx={{ color: 'text.secondary' }}>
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

/**
 * `MediaFileStatus` (MediaContracts.cs) → badge tone; unknown values stay
 * neutral. The list itself leaves PendingUpload and Expired out
 * server-side (`MediaFileService.ListAsync`); they stay mapped for safety.
 */
const FILE_STATUS_TONE: Record<string, StatusTone> = {
  Ready: 'success',
  Queued: 'info',
  Processing: 'info',
  PendingUpload: 'warning',
  Rejected: 'error',
  Failed: 'error',
  Expired: 'neutral',
  Purged: 'neutral',
};

/** Shape-coded file mark: dot = ready, ring = in progress, diamond = waiting, square = refused / gone. */
const FILE_STATUS_SHAPE: Record<string, IndicatorShape> = {
  Ready: 'dot',
  Queued: 'ring',
  Processing: 'ring',
  PendingUpload: 'diamond',
  Rejected: 'square',
  Failed: 'square',
  Expired: 'square',
  Purged: 'square',
};

const KNOWN_FILE_STATUSES = new Set(Object.keys(FILE_STATUS_TONE));
const KNOWN_FILE_KINDS = new Set(['Image', 'Video', 'Pdf', 'VoiceNote']);

/** Bytes as B / KB / MB with Western digits (like every number here) and a localized unit. */
function formatFileSize(bytes: number, unit: (u: 'B' | 'KB' | 'MB') => string): string {
  if (!Number.isFinite(bytes) || bytes < 0) return '—';
  const fmt = new Intl.NumberFormat('en-US', { maximumFractionDigits: 1 });
  if (bytes < 1024) return `${fmt.format(bytes)} ${unit('B')}`;
  if (bytes < 1024 * 1024) return `${fmt.format(bytes / 1024)} ${unit('KB')}`;
  return `${fmt.format(bytes / (1024 * 1024))} ${unit('MB')}`;
}

/**
 * Files tab — GET /api/consultations/{id}/attachments (newest first,
 * server-paged). Only `Ready` files can be downloaded: the download asks
 * GET .../attachments/{fileId} for a fresh signed link (the list's links
 * expire within minutes) and saves the bytes under the stored file name.
 * Fetched only while the tab is open.
 */
function ConsultationFilesTab({ consultationId }: { consultationId: string }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [pageNumber, setPageNumber] = useState(1);
  const resolved = resolveAttachmentQuery({ pageNumber, pageSize: FILES_PAGE_SIZE });
  const files = useQuery({
    queryKey: attachmentKeys.list(consultationId, resolved),
    queryFn: () => attachmentsApi.listAttachments(consultationId, resolved),
    placeholderData: keepPreviousData,
  });
  const download = useApiMutation({
    mutationFn: async (item: AttachmentResponse) => {
      const blob = await chatApi.downloadAttachment(item.attachmentUrl);
      saveBlob(blob, item.file.fileName);
    },
    errorCodes: ATTACHMENT_ERRORS,
  });
  const downloadingId = download.isPending ? download.variables?.file.id : undefined;
  const unit = (u: 'B' | 'KB' | 'MB') => t(`consultExtra.files.units.${u}`);

  const columns: Column<AttachmentResponse>[] = [
    {
      id: 'name',
      header: t('consultExtra.files.columns.name'),
      render: (a) => (
        <Typography variant="body2" dir="auto" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>
          {a.file.fileName}
        </Typography>
      ),
    },
    {
      id: 'kind',
      header: t('consultExtra.files.columns.kind'),
      render: (a) => (KNOWN_FILE_KINDS.has(a.file.kind) ? t(`consultExtra.files.kind.${a.file.kind}`) : a.file.kind),
    },
    {
      id: 'size',
      header: t('consultExtra.files.columns.size'),
      numeric: true,
      nowrap: true,
      sortValue: (a) => a.file.sizeBytes,
      render: (a) => (
        <Box component="span" dir="ltr">
          {formatFileSize(a.file.sizeBytes, unit)}
        </Box>
      ),
    },
    {
      id: 'uploadedAt',
      header: t('consultExtra.files.columns.uploadedAt'),
      numeric: true,
      nowrap: true,
      render: (a) => formatDateTime(a.file.createdAtUtc, language),
    },
    {
      id: 'status',
      header: t('consultExtra.files.columns.status'),
      render: (a) => (
        <StatusBadge
          tone={FILE_STATUS_TONE[a.file.status] ?? 'neutral'}
          indicator={FILE_STATUS_SHAPE[a.file.status] ?? 'dot'}
          label={KNOWN_FILE_STATUSES.has(a.file.status) ? t(`consultExtra.files.status.${a.file.status}`) : a.file.status}
        />
      ),
    },
    {
      id: 'actions',
      header: t('consultExtra.files.columns.actions'),
      align: 'end',
      render: (a) => (
        <Button
          size="small"
          variant="outlined"
          startIcon={<DownloadOutlined aria-hidden />}
          disabled={a.file.status !== 'Ready' || download.isPending}
          aria-label={t('consultExtra.files.downloadAria', { name: a.file.fileName })}
          onClick={() => download.mutate(a)}
        >
          {downloadingId === a.file.id ? t('consultExtra.files.downloading') : t('consultExtra.files.download')}
        </Button>
      ),
    },
  ];

  return (
    <SectionCard title={t('consultExtra.files.title')} subtitle={t('consultExtra.files.subtitle')}>
        <DataTable
          columns={columns}
          rows={files.data?.items ?? undefined}
          getRowId={(a) => a.file.id}
          loading={files.isPending}
          fetching={files.isFetching}
          error={files.isError}
          onRetry={() => void files.refetch()}
          caption={t('consultExtra.files.title')}
          emptyTitle={t('consultExtra.files.empty')}
          emptyDescription={t('consultExtra.files.emptyHint')}
          footer={
            files.data && files.data.totalPages > 1 ? (
              <Pager
                pageNumber={files.data.pageNumber}
                totalPages={files.data.totalPages}
                totalCount={files.data.totalCount}
                disabled={files.isFetching}
                onChange={setPageNumber}
              />
            ) : undefined
          }
        />
    </SectionCard>
  );
}
