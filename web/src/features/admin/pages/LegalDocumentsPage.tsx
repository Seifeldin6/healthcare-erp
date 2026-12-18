import { useState } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, FormControlLabel, Grid, MenuItem, Stack,
  Switch, TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { FilterBar } from '@/shared/components/FilterBar';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx } from '@/shared/theme/theme';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import {
  ADMIN_REASON_MAX_LENGTH, LEGAL_AUDIENCES, LEGAL_BODY_MAX_LENGTH, LEGAL_DOCUMENT_TYPES, LEGAL_ERRORS, LEGAL_TITLE_MAX_LENGTH,
  adminOpsApi, adminOpsKeys, legalPublishEffect, legalStatusTone, legalVersionState,
  type AdminLegalDocument, type AdminLegalVersionSummary, type LegalAudience, type LegalDocumentType, type LegalVersionResponse,
} from '../api/adminOpsApi';
import { ConsoleSection, ConsoleSurface } from '../components/ConsoleSection';
import { toneIndicator } from '../components/toneIndicator';

/** Days ahead a publication may take effect (`PublishLegalVersionRequestValidator`). */
const MAX_EFFECTIVE_DAYS = 366;
const DAY_MS = 86_400_000;

/**
 * Legal documents (SuperAdmin): every document per audience with its versions. A new version starts as a draft
 * (titles and texts in Arabic and English, plain text); a draft can be edited and then published, which is final and
 * retires the previous published version. The publish dialog explains who must accept the new version — the backend's
 * `LegalRequirements` matrix — and takes the audited reason, the re-acceptance switch and an optional effective date.
 */
export function LegalDocumentsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { role } = useAccess();
  const canWrite = role === 'SuperAdmin';
  // Filters and the open document live in the URL, so a document's version history can be linked to.
  const urlFilters = useUrlFilters({ audience: '', type: '', doc: '' });
  const audience = (LEGAL_AUDIENCES as readonly string[]).includes(urlFilters.filters.audience) ? (urlFilters.filters.audience as LegalAudience) : '';
  const documentType = (LEGAL_DOCUMENT_TYPES as readonly string[]).includes(urlFilters.filters.type)
    ? (urlFilters.filters.type as LegalDocumentType)
    : '';
  const selectedId = urlFilters.filters.doc || null;
  const setSelectedId = (id: string) => urlFilters.setFilter('doc', id);
  const filtered = Boolean(audience || documentType);
  const filter = { audience: audience || undefined, documentType: documentType || undefined };
  const q = useQuery({ queryKey: adminOpsKeys.legalDocuments(filter), queryFn: () => adminOpsApi.listLegalDocuments(filter) });
  const selected = q.data?.find((d) => d.documentId === selectedId) ?? null;
  const docLabel = (d: AdminLegalDocument) => t(`platformOps.legal.type.${d.documentType}`);
  const docs = q.data ?? [];
  const states = docs.map((d) => legalVersionState(d.versions));
  const withoutInForce = states.filter((st) => !st.inForce).length;
  const draftCount = states.reduce((a, st) => a + st.drafts.length, 0);
  const upcomingCount = states.filter((st) => st.upcoming).length;

  const versionCell = (v: AdminLegalVersionSummary | null, empty: string) => {
    if (!v) return <Typography variant="body2" sx={{ color: 'text.secondary' }}>{empty}</Typography>;
    return (
      <Stack spacing={0.25}>
        <Typography variant="body2" sx={{ fontWeight: 600 }}>{t('platformOps.legal.version', { n: v.versionNumber })}</Typography>
        <Typography variant="caption" sx={{ color: 'text.secondary' }}>
          {t('platformOps.legal.effectiveFrom', { date: formatDateTime(v.effectiveAtUtc, language) })}
        </Typography>
      </Stack>
    );
  };

  const cols: Column<AdminLegalDocument>[] = [
    { id: 'document', header: t('platformOps.legal.columns.document'), render: (d) => <Typography variant="body2" sx={{ fontWeight: 600 }}>{docLabel(d)}</Typography> },
    { id: 'audience', header: t('platformOps.legal.columns.audience'), render: (d) => t(`platformOps.legal.audience.${d.audience}`) },
    { id: 'inForce', header: t('platformOps.legal.columns.inForce'), render: (d) => versionCell(legalVersionState(d.versions).inForce, t('platformOps.legal.nothingInForce')) },
    { id: 'upcoming', header: t('platformOps.legal.columns.upcoming'), render: (d) => versionCell(legalVersionState(d.versions).upcoming, t('platformOps.common.none')) },
    {
      id: 'drafts', header: t('platformOps.legal.columns.drafts'),
      numeric: true,
      render: (d) => <Box component="span" dir="ltr" sx={numericSx}>{legalVersionState(d.versions).drafts.length}</Box>,
    },
    {
      id: 'act', header: '', align: 'end',
      render: (d) => (
        <Button size="small" variant={d.documentId === selectedId ? 'contained' : 'outlined'} disableElevation
          aria-pressed={d.documentId === selectedId}
          onClick={(e) => { e.stopPropagation(); setSelectedId(d.documentId); }}>
          {t('platformOps.legal.manage')}
        </Button>
      ),
    },
  ];

  return (
    <Box>
      <PageHeader
        title={t('platformOps.legal.title')}
        subtitle={t('platformOps.legal.subtitle')}
        instrument={q.isSuccess && docs.length > 0 && (
          <ReadoutStrip variant="inline" aria-label={t('uiPlatform.legal.summary')}>
            <Readout label={t('uiPlatform.legal.documents')} value={docs.length} size="md" />
            <Readout label={t('uiPlatform.legal.withoutInForce')} value={withoutInForce} size="md" />
            <Readout label={t('uiPlatform.legal.upcoming')} value={upcomingCount} size="md" />
            <Readout label={t('uiPlatform.legal.drafts')} value={draftCount} size="md" />
          </ReadoutStrip>
        )}
      />
      <ConsoleSurface>
        <ConsoleSection title={t('uiPlatform.legal.documentsTitle')} hint={t('uiPlatform.legal.documentsHint')} ruled={false}>
          <FilterBar direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5 }} onClear={urlFilters.clear} canClear={filtered}>
            <TextField select size="small" label={t('platformOps.legal.filters.audience')} value={audience}
              onChange={(e) => urlFilters.setFilter('audience', e.target.value)} sx={{ minWidth: 200 }}>
              <MenuItem value="">{t('platformOps.common.all')}</MenuItem>
              {LEGAL_AUDIENCES.map((a) => <MenuItem key={a} value={a}>{t(`platformOps.legal.audience.${a}`)}</MenuItem>)}
            </TextField>
            <TextField select size="small" label={t('platformOps.legal.filters.documentType')} value={documentType}
              onChange={(e) => urlFilters.setFilter('type', e.target.value)} sx={{ minWidth: 260 }}>
              <MenuItem value="">{t('platformOps.common.all')}</MenuItem>
              {LEGAL_DOCUMENT_TYPES.map((d) => <MenuItem key={d} value={d}>{t(`platformOps.legal.type.${d}`)}</MenuItem>)}
            </TextField>
          </FilterBar>
          <DataTable columns={cols} rows={q.data ?? undefined} getRowId={(d) => d.documentId} loading={q.isPending} fetching={q.isFetching}
            error={q.isError} onRetry={() => void q.refetch()} emptyTitle={t('platformOps.legal.empty')}
            emptyDescription={t(filtered ? 'uiCommon.emptyFiltered' : 'uiPlatform.legal.emptyBody')}
            selectedRowId={selectedId}
            caption={t('platformOps.legal.title')} onRowClick={(d) => setSelectedId(d.documentId)} />
        </ConsoleSection>
        {selected
          ? <DocumentVersions key={selected.documentId} doc={selected} canWrite={canWrite} />
          : q.isSuccess && docs.length > 0 && (
            <ConsoleSection title={t('uiPlatform.legal.versionsTitle')}>
              <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('uiPlatform.legal.pickDocument')}</Typography>
            </ConsoleSection>
          )}
      </ConsoleSurface>
    </Box>
  );
}

function DocumentVersions({ doc, canWrite }: { doc: AdminLegalDocument; canWrite: boolean }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [editing, setEditing] = useState<{ version: AdminLegalVersionSummary | null } | null>(null);
  const [publishing, setPublishing] = useState<AdminLegalVersionSummary | null>(null);
  const state = legalVersionState(doc.versions);
  const rows = [...doc.versions].sort((a, b) => b.versionNumber - a.versionNumber);
  const docLabel = t(`platformOps.legal.type.${doc.documentType}`);

  const cols: Column<AdminLegalVersionSummary>[] = [
    {
      id: 'version', header: t('platformOps.legal.versionColumns.version'), nowrap: true,
      render: (v) => <Typography variant="body2" sx={{ fontWeight: 600 }}>{t('platformOps.legal.version', { n: v.versionNumber })}</Typography>,
    },
    {
      id: 'title', header: t('platformOps.legal.versionColumns.title'),
      render: (v) => (
        <Stack spacing={0.25}>
          <Typography variant="body2" dir="auto">{language === 'ar' ? v.titleAr : v.titleEn}</Typography>
          {v.isPlaceholder && <Typography variant="caption" sx={{ color: 'status.warn' }}>{t('platformOps.legal.placeholder')}</Typography>}
        </Stack>
      ),
    },
    {
      id: 'status', header: t('platformOps.legal.versionColumns.status'),
      render: (v) => (
        <Stack spacing={0.5} sx={{ alignItems: 'flex-start' }}>
          <StatusBadge tone={legalStatusTone[v.status]} indicator={toneIndicator[legalStatusTone[v.status]]} label={t(`platformOps.legal.status.${v.status}`)} />
          {state.inForce?.versionId === v.versionId && <StatusBadge tone="success" indicator="dot" label={t('platformOps.legal.inForce')} />}
          {state.upcoming?.versionId === v.versionId && <StatusBadge tone="info" indicator="ring" label={t('platformOps.legal.upcoming')} />}
          {v.status !== 'Draft' && (
            <Typography variant="caption" sx={{ color: 'text.secondary' }}>
              {v.requiresReacceptance ? t('platformOps.legal.reacceptance') : t('platformOps.legal.noReacceptance')}
            </Typography>
          )}
        </Stack>
      ),
    },
    { id: 'effective', header: t('platformOps.legal.versionColumns.effective'), nowrap: true, render: (v) => <span dir="ltr">{formatDateTime(v.effectiveAtUtc, language)}</span> },
    { id: 'published', header: t('platformOps.legal.versionColumns.published'), nowrap: true, render: (v) => <span dir="ltr">{formatDateTime(v.publishedAtUtc, language)}</span> },
    { id: 'retired', header: t('platformOps.legal.versionColumns.retired'), nowrap: true, render: (v) => <span dir="ltr">{formatDateTime(v.retiredAtUtc, language)}</span> },
    {
      id: 'hash', header: t('platformOps.legal.versionColumns.hash'),
      render: (v) => (
        <Box component="span" dir="ltr" title={v.contentSha256} sx={{ ...numericSx, fontSize: 12.5 }}>{v.contentSha256.slice(0, 12)}</Box>
      ),
    },
    {
      id: 'act', header: '', align: 'end',
      render: (v) => (canWrite && v.status === 'Draft' ? (
        <Stack direction="row" spacing={0.5} sx={{ justifyContent: 'flex-end' }}>
          <Button size="small" onClick={() => setEditing({ version: v })}>{t('platformOps.legal.edit')}</Button>
          <Button size="small" variant="outlined" onClick={() => setPublishing(v)}>{t('platformOps.legal.publish')}</Button>
        </Stack>
      ) : null),
    },
  ];

  const title = t('platformOps.legal.versionsTitle', { document: docLabel, audience: t(`platformOps.legal.audience.${doc.audience}`) });
  return (
    <ConsoleSection
      title={title}
      hint={t('uiPlatform.legal.versionsHint')}
      actions={canWrite && (
        <Button variant="contained" startIcon={<AddOutlined />} onClick={() => setEditing({ version: null })}>
          {t('platformOps.legal.newVersion')}
        </Button>
      )}
    >
      <DataTable columns={cols} rows={rows} getRowId={(v) => v.versionId} emptyTitle={t('platformOps.legal.versionsEmpty')}
        emptyDescription={canWrite ? t('uiPlatform.legal.versionsEmptyBody') : undefined} caption={title} />
      {editing && <VersionEditorDialog doc={doc} version={editing.version} onClose={() => setEditing(null)} />}
      {publishing && <PublishDialog doc={doc} version={publishing} onClose={() => setPublishing(null)} />}
    </ConsoleSection>
  );
}

/** A 409 or 404 means the list is stale (the version was published or removed meanwhile): refresh it. */
function useRefreshOnConflict() {
  const qc = useQueryClient();
  return (e: unknown) => {
    if (e instanceof ApiError && (e.status === 409 || e.status === 404)) void qc.invalidateQueries({ queryKey: adminOpsKeys.legal });
  };
}

/**
 * Create a draft version, or replace a draft's titles and texts. The backend has no read endpoint for a draft's text:
 * it is prefilled only from a create / update response cached in this session; otherwise the full text is entered
 * again or copied from the latest published version (public endpoint).
 */
function VersionEditorDialog({ doc, version, onClose }: { doc: AdminLegalDocument; version: AdminLegalVersionSummary | null; onClose: () => void }) {
  const { t } = useTranslation();
  const qc = useQueryClient();
  const refreshOnConflict = useRefreshOnConflict();
  const cached = version ? qc.getQueryData<LegalVersionResponse>(adminOpsKeys.legalDraft(version.versionId)) : undefined;
  const [titleAr, setTitleAr] = useState(cached?.titleAr ?? version?.titleAr ?? '');
  const [titleEn, setTitleEn] = useState(cached?.titleEn ?? version?.titleEn ?? '');
  const [bodyAr, setBodyAr] = useState(cached?.bodyAr ?? '');
  const [bodyEn, setBodyEn] = useState(cached?.bodyEn ?? '');
  const source = legalVersionState(doc.versions).latestIssued;
  const docLabel = t(`platformOps.legal.type.${doc.documentType}`);

  const copy = useApiMutation<void, LegalVersionResponse>({
    mutationFn: () => adminOpsApi.getIssuedLegalVersion(doc.documentId, source!.versionNumber),
    errorCodes: LEGAL_ERRORS,
    success: (r) => t('platformOps.legal.editor.copied', { n: r.versionNumber }),
    onSuccess: (r) => { setTitleAr(r.titleAr); setTitleEn(r.titleEn); setBodyAr(r.bodyAr); setBodyEn(r.bodyEn); },
  });
  const save = useApiMutation<void, LegalVersionResponse>({
    mutationFn: () => {
      const body = { titleAr: titleAr.trim(), titleEn: titleEn.trim(), bodyAr: bodyAr.trim(), bodyEn: bodyEn.trim() };
      return version ? adminOpsApi.updateLegalVersion(version.versionId, body) : adminOpsApi.createLegalVersion(doc.documentId, body);
    },
    invalidate: [adminOpsKeys.legal],
    errorCodes: LEGAL_ERRORS,
    success: version ? 'platformOps.legal.editor.saved' : 'platformOps.legal.editor.created',
    onSuccess: (r) => {
      // No queryFn ever reads these entries, so the default 5-minute GC would drop the text: keep it until sign-out.
      qc.setQueryDefaults(adminOpsKeys.legalDraftAll, { gcTime: Infinity });
      qc.setQueryData(adminOpsKeys.legalDraft(r.versionId), r);
      onClose();
    },
  });
  const busy = save.isPending || copy.isPending;
  const valid = [titleAr, titleEn, bodyAr, bodyEn].every((v) => v.trim().length > 0);
  const close = () => { if (!busy) onClose(); };
  const count = (v: string, max: number) => t('platformOps.common.charCount', { count: v.length, max });

  return (
    <Dialog open onClose={close} fullWidth maxWidth="lg">
      <DialogTitle>
        {version
          ? t('platformOps.legal.editor.editTitle', { n: version.versionNumber, document: docLabel })
          : t('platformOps.legal.editor.createTitle', { document: docLabel })}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          {version && !cached
            ? <Alert severity="info">{t('platformOps.legal.editor.draftTextUnavailable')}</Alert>
            : !version && <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('platformOps.legal.editor.createHint')}</Typography>}
          {source && (
            <Box>
              <Button size="small" variant="outlined" disabled={busy} onClick={() => copy.mutate()}>
                {t('platformOps.legal.editor.copyFrom', { n: source.versionNumber })}
              </Button>
            </Box>
          )}
          <Grid container spacing={2}>
            <Grid size={{ xs: 12, md: 6 }}>
              <Stack spacing={2}>
                <TextField required fullWidth label={t('platformOps.legal.editor.titleAr')} value={titleAr}
                  onChange={(e) => setTitleAr(e.target.value.slice(0, LEGAL_TITLE_MAX_LENGTH))}
                  slotProps={{ htmlInput: { dir: 'rtl', lang: 'ar', maxLength: LEGAL_TITLE_MAX_LENGTH } }} />
                <TextField required fullWidth multiline minRows={12} maxRows={28} label={t('platformOps.legal.editor.bodyAr')} value={bodyAr}
                  onChange={(e) => setBodyAr(e.target.value.slice(0, LEGAL_BODY_MAX_LENGTH))}
                  helperText={`${t('platformOps.legal.editor.plainText')} ${count(bodyAr, LEGAL_BODY_MAX_LENGTH)}`}
                  slotProps={{ htmlInput: { dir: 'rtl', lang: 'ar', maxLength: LEGAL_BODY_MAX_LENGTH } }} />
              </Stack>
            </Grid>
            <Grid size={{ xs: 12, md: 6 }}>
              <Stack spacing={2}>
                <TextField required fullWidth label={t('platformOps.legal.editor.titleEn')} value={titleEn}
                  onChange={(e) => setTitleEn(e.target.value.slice(0, LEGAL_TITLE_MAX_LENGTH))}
                  slotProps={{ htmlInput: { dir: 'ltr', lang: 'en', maxLength: LEGAL_TITLE_MAX_LENGTH } }} />
                <TextField required fullWidth multiline minRows={12} maxRows={28} label={t('platformOps.legal.editor.bodyEn')} value={bodyEn}
                  onChange={(e) => setBodyEn(e.target.value.slice(0, LEGAL_BODY_MAX_LENGTH))}
                  helperText={`${t('platformOps.legal.editor.plainText')} ${count(bodyEn, LEGAL_BODY_MAX_LENGTH)}`}
                  slotProps={{ htmlInput: { dir: 'ltr', lang: 'en', maxLength: LEGAL_BODY_MAX_LENGTH } }} />
              </Stack>
            </Grid>
          </Grid>
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button color="inherit" onClick={close} disabled={busy}>{t('platformOps.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || busy} onClick={() => save.mutate(undefined, { onError: refreshOnConflict })}>
          {save.isPending ? t('common.loading') : t('platformOps.common.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

/** datetime-local (local wall time) → ISO instant, or null when empty / invalid. */
function localToIso(value: string): string | null {
  if (!value) return null;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

function PublishDialog({ doc, version, onClose }: { doc: AdminLegalDocument; version: AdminLegalVersionSummary; onClose: () => void }) {
  const { t } = useTranslation();
  const refreshOnConflict = useRefreshOnConflict();
  const [reason, setReason] = useState('');
  const [requiresReacceptance, setRequiresReacceptance] = useState(true);
  const [effectiveAt, setEffectiveAt] = useState('');
  const effectiveIso = localToIso(effectiveAt);
  const tooFar = effectiveIso !== null && new Date(effectiveIso).getTime() > Date.now() + MAX_EFFECTIVE_DAYS * DAY_MS;
  const publish = useApiMutation({
    mutationFn: () => adminOpsApi.publishLegalVersion(version.versionId, { reason, requiresReacceptance, effectiveAtUtc: effectiveIso }),
    invalidate: [adminOpsKeys.legal],
    errorCodes: LEGAL_ERRORS,
    success: 'platformOps.legal.publishDialog.published',
    onSuccess: onClose,
  });
  const close = () => { if (!publish.isPending) onClose(); };
  const effect = legalPublishEffect(doc.documentType, doc.audience);
  const audienceLabel = t(`platformOps.legal.audience.${doc.audience}`);
  const effectText =
    effect.kind === 'blocking'
      ? t('platformOps.legal.effect.blocking', { who: t(`platformOps.legal.effect.who.${effect.who}`) })
      : effect.kind === 'notRequired'
        ? t('platformOps.legal.effect.notRequired', { audience: audienceLabel })
        : t(`platformOps.legal.effect.${effect.kind}`);
  const accepted = effect.kind !== 'website' && effect.kind !== 'notRequired';
  const valid = reason.trim().length > 0 && !tooFar;

  return (
    <Dialog open onClose={close} fullWidth maxWidth="sm">
      <DialogTitle>
        {t('platformOps.legal.publishDialog.title', { n: version.versionNumber, document: t(`platformOps.legal.type.${doc.documentType}`) })}
      </DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Alert severity="warning">{t('platformOps.legal.publishDialog.final')}</Alert>
          {version.isPlaceholder && <Alert severity="error">{t('platformOps.legal.publishDialog.placeholderWarning')}</Alert>}
          <Alert severity="info">
            <Stack spacing={0.5}>
              <span>{effectText}</span>
              {accepted && !requiresReacceptance && <span>{t('platformOps.legal.effect.noReacceptance')}</span>}
            </Stack>
          </Alert>
          <FormControlLabel
            control={<Switch checked={requiresReacceptance} onChange={(e) => setRequiresReacceptance(e.target.checked)} />}
            label={t('platformOps.legal.publishDialog.requiresReacceptance')}
          />
          <Typography variant="caption" sx={{ color: 'text.secondary', mt: '-8px !important' }}>
            {t('platformOps.legal.publishDialog.requiresReacceptanceHint')}
          </Typography>
          <TextField type="datetime-local" label={t('platformOps.legal.publishDialog.effectiveAt')} value={effectiveAt}
            onChange={(e) => setEffectiveAt(e.target.value)} error={tooFar}
            helperText={tooFar ? t('platformOps.legal.publishDialog.effectiveTooFar') : t('platformOps.legal.publishDialog.effectiveAtHint')}
            slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }} />
          <TextField required multiline minRows={2} label={t('platformOps.legal.publishDialog.reason')} value={reason}
            onChange={(e) => setReason(e.target.value.slice(0, ADMIN_REASON_MAX_LENGTH))}
            helperText={t('platformOps.common.reasonHint')}
            slotProps={{ htmlInput: { dir: 'auto', maxLength: ADMIN_REASON_MAX_LENGTH } }} />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button color="inherit" onClick={close} disabled={publish.isPending}>{t('platformOps.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || publish.isPending} onClick={() => publish.mutate(undefined, { onError: refreshOnConflict })}>
          {publish.isPending ? t('common.loading') : t('platformOps.legal.publishDialog.confirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
