import { FormDialogHeader, FormDialogNote, FormSectionRow } from '@/shared/components/FormDialogParts';
import PersonAddAltOutlined from '@mui/icons-material/PersonAddAltOutlined';
import { useEffect, useState, type ReactNode } from 'react';
import {
  Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, Drawer, FormControlLabel,
  IconButton, MenuItem, Stack, Tab, Tabs, TextField, ToggleButton, ToggleButtonGroup, Typography, useMediaQuery,
} from '@mui/material';
import CloseOutlined from '@mui/icons-material/CloseOutlined';
import PersonAddOutlined from '@mui/icons-material/PersonAddOutlined';
import PersonSearchOutlined from '@mui/icons-material/PersonSearchOutlined';
import SearchOutlined from '@mui/icons-material/SearchOutlined';
import LinkOutlined from '@mui/icons-material/LinkOutlined';
import HowToRegOutlined from '@mui/icons-material/HowToRegOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { EmptyState } from '@/shared/components/EmptyState';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime } from '@/shared/utils/format';
import { fontStackArabic, ltrIsolateSx, numericSx, tokens } from '@/shared/theme/theme';
import {
  consentVersionId, patientKeys, patientRegistryApi,
  type Gender, type GuardianRelationship, type PatientMergeResponse, type PatientRegistryCard,
} from '../api/patientRegistryApi';
import { PatientPicker } from '../components/PatientPicker';

const ERR: Record<string, string> = Object.fromEntries(
  [
    'IDENTITY_DOCUMENT_REQUIRED', 'NATIONAL_ID_INVALID', 'NATIONAL_ID_ALREADY_EXISTS', 'PASSPORT_ALREADY_EXISTS', 'PHONE_ALREADY_EXISTS',
    'EMAIL_ALREADY_EXISTS', 'POSSIBLE_DUPLICATE_PATIENT', 'LEGAL_DOCUMENT_NOT_FOUND', 'LEGAL_VERSION_OUTDATED', 'PATIENT_NOT_FOUND',
    'PATIENT_ALREADY_MERGED', 'PATIENT_MERGE_NOT_ALLOWED', 'GUARDIANSHIP_NOT_ELIGIBLE', 'DEPENDENT_ALREADY_LINKED', 'DEPENDENT_LINK_NOT_FOUND',
    'PATIENT_MERGE_NOT_FOUND', 'TENANT_REQUIRED',
  ].map((c) => [c, `patients.errors.${c}`]),
);

type RegistryTab = 'search' | 'duplicates' | 'merges';
const TABS: readonly RegistryTab[] = ['search', 'duplicates', 'merges'];
/** Width of the docked patient column (desktop). */
const DOCK_WIDTH = 372;

/** Front-desk patient registry (TenantAdmin + Reception). */
export function PatientRegistryPage() {
  const { t } = useTranslation();
  // The tab is part of the URL; the search text is not (patient names and IDs stay out of URLs and history).
  const f = useUrlFilters({ tab: 'search' });
  const tab: RegistryTab = TABS.includes(f.filters.tab as RegistryTab) ? (f.filters.tab as RegistryTab) : 'search';
  const [registering, setRegistering] = useState(false);
  const [selected, setSelected] = useState<string | null>(null);
  const docked = useMediaQuery(`(min-width:${tokens.dockBreakpoint + 1}px)`);
  const dupCount = useQuery({ queryKey: patientKeys.duplicates(1), queryFn: () => patientRegistryApi.duplicates(1), staleTime: 60_000 });
  const showDock = docked && Boolean(selected);
  const duplicateGroups = dupCount.data?.totalCount ?? 0;

  const tabLabel = (v: RegistryTab, extra?: ReactNode) => (
    <Box component="span" sx={{ display: 'inline-flex', alignItems: 'center', gap: 0.75 }}>
      {t(`patients.tabs.${v}`)}
      {extra}
    </Box>
  );

  return (
    <Box>
      <PageHeader
        title={t('patients.title')}
        subtitle={t('patients.subtitle')}
        actions={<Button variant="contained" startIcon={<PersonAddOutlined />} onClick={() => setRegistering(true)}>{t('patients.register.action')}</Button>}
        tabs={(
          <Tabs value={tab} onChange={(_, v: RegistryTab) => f.setFilter('tab', v)} aria-label={t('patients.title')} variant="scrollable" scrollButtons={false}>
            {TABS.map((v) => (
              <Tab
                key={v}
                value={v}
                id={`patients-tab-${v}`}
                aria-controls={`patients-panel-${v}`}
                label={tabLabel(v, v === 'duplicates' && duplicateGroups > 0 ? (
                  <Box component="span" aria-label={t('uiDesk.patients.groupsCount', { count: duplicateGroups })}
                    sx={{ ...numericSx, fontSize: 12, fontWeight: 600, minWidth: 20, height: 18, px: 0.75, borderRadius: '9px', display: 'inline-grid', placeItems: 'center', bgcolor: 'action.selected', color: 'primary.main' }}>
                    {duplicateGroups}
                  </Box>
                ) : undefined)}
              />
            ))}
          </Tabs>
        )}
      />
      <Box
        sx={{
          display: 'grid',
          gridTemplateColumns: showDock ? `minmax(0,1fr) ${DOCK_WIDTH}px` : 'minmax(0,1fr)',
          alignItems: 'stretch',
          // Meet the faceplate above and the page edges, so the docked column runs full height.
          mt: `-${tokens.sectionGap}`,
          mb: `-${tokens.pagePadBottom}`,
          marginInlineEnd: showDock ? tokens.pagePadXNegative : 0,
          minHeight: `calc(100vh - ${tokens.topBarHeight}px - 150px)`,
        }}
      >
        <Box
          role="tabpanel"
          id={`patients-panel-${tab}`}
          aria-labelledby={`patients-tab-${tab}`}
          sx={{ minWidth: 0, pt: tokens.sectionGap, pb: tokens.pagePadBottom, paddingInlineEnd: showDock ? '24px' : 0 }}
        >
          {tab === 'search' && <SearchTab onOpen={setSelected} selectedId={selected} />}
          {tab === 'duplicates' && <DuplicatesTab onOpen={setSelected} selectedId={selected} />}
          {tab === 'merges' && <MergesTab />}
        </Box>
        {showDock && selected && (
          <Box
            component="aside"
            aria-label={t('patients.detail.title')}
            sx={{ bgcolor: 'surface.sunk', borderInlineStart: 1, borderColor: 'divider', minWidth: 0 }}
          >
            <Box sx={{ position: 'sticky', top: tokens.topBarHeight, maxHeight: `calc(100vh - ${tokens.topBarHeight}px)`, overflowY: 'auto', overscrollBehavior: 'contain' }}>
              <PatientDetail key={selected} patientId={selected} onClose={() => setSelected(null)} />
            </Box>
          </Box>
        )}
      </Box>
      {registering && <RegisterDialog onClose={() => setRegistering(false)} onCreated={(id) => { setRegistering(false); setSelected(id); }} />}
      {!docked && (
        <Drawer anchor="right" open={Boolean(selected)} onClose={() => setSelected(null)}
          slotProps={{ paper: { sx: { width: { xs: '100%', sm: 440 }, bgcolor: 'surface.sunk', overscrollBehavior: 'contain' } } }}>
          {selected && <PatientDetail key={selected} patientId={selected} onClose={() => setSelected(null)} />}
        </Drawer>
      )}
    </Box>
  );
}

function useCardColumns(): Column<PatientRegistryCard>[] {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  return [
    {
      id: 'name', header: t('patients.fields.fullName'),
      render: (p) => (
        <Box sx={{ minWidth: 0 }}>
          <Typography variant="body2" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{p.fullName}</Typography>
          {!p.knownToTenant && <Typography sx={{ fontSize: 12, color: 'status.warn' }}>{t('patients.notKnown')}</Typography>}
        </Box>
      ),
    },
    { id: 'file', header: t('patients.fields.fileNumber'), numeric: true, nowrap: true, render: (p) => (p.fileNumber !== null ? p.fileNumber : '—') },
    { id: 'phone', header: t('patients.fields.phone'), numeric: true, nowrap: true, render: (p) => <Box component="span" sx={ltrIsolateSx}>{p.phone ?? '—'}</Box> },
    { id: 'id', header: t('patients.fields.nationalId'), numeric: true, nowrap: true, render: (p) => <Box component="span" sx={ltrIsolateSx}>{p.maskedNationalId ?? p.maskedPassportNumber ?? '—'}</Box> },
    { id: 'dob', header: t('patients.fields.dob'), nowrap: true, render: (p) => <Box component="span" sx={numericSx}>{formatDate(p.dateOfBirth, language)}</Box> },
    { id: 'gender', header: t('patients.fields.gender'), render: (p) => t(`patients.gender.${p.gender}`) },
  ];
}

function SearchTab({ onOpen, selectedId }: { onOpen: (id: string) => void; selectedId: string | null }) {
  const { t } = useTranslation();
  const [input, setInput] = useState('');
  const [nationality, setNationality] = useState('');
  const [term, setTerm] = useState('');
  const [page, setPage] = useState(1);
  useEffect(() => {
    const id = window.setTimeout(() => { setTerm(input.trim()); setPage(1); }, 450);
    return () => window.clearTimeout(id);
  }, [input]);
  const ok = term.length >= 2 || /^\d$/.test(term);
  const q = useQuery({
    queryKey: patientKeys.search(term, nationality, page),
    queryFn: () => patientRegistryApi.search(term, { nationality: nationality.trim().toUpperCase() || undefined, pageNumber: page }),
    enabled: ok,
    placeholderData: keepPreviousData,
  });
  const cols = useCardColumns();
  return (
    <Box>
      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5} sx={{ mb: 2, alignItems: { sm: 'flex-start' } }}>
        <TextField
          fullWidth
          name="patientSearch"
          label={t('patients.search.placeholder')}
          value={input}
          onChange={(e) => setInput(e.target.value.slice(0, 100))}
          slotProps={{
            htmlInput: { autoComplete: 'off', spellCheck: false },
            input: {
              startAdornment: <SearchOutlined aria-hidden sx={{ color: 'text.secondary', fontSize: 20, marginInlineEnd: 1 }} />,
              endAdornment: input ? (
                <IconButton size="small" aria-label={t('uiDesk.patients.clearSearch')} onClick={() => setInput('')} edge="end">
                  <CloseOutlined fontSize="small" />
                </IconButton>
              ) : undefined,
            },
          }}
        />
        <TextField label={t('patients.fields.nationality')} name="nationality" value={nationality} onChange={(e) => setNationality(e.target.value.slice(0, 2))} sx={{ minWidth: 220, flexShrink: 0 }}
          helperText={t('patients.search.passportMode')} slotProps={{ htmlInput: { dir: 'ltr', autoComplete: 'off', spellCheck: false } }} />
      </Stack>
      {!ok ? (
        <EmptyState icon={<PersonSearchOutlined />} title={t('uiDesk.patients.searchTitle')} description={t('patients.search.prompt')} minHeight={220} />
      ) : (
        <>
          {q.data && (
            <Typography aria-live="polite" sx={{ fontSize: 12.5, color: 'text.secondary', mb: 1 }}>
              {t('uiDesk.patients.resultCount', { count: q.data.totalCount, term })}
            </Typography>
          )}
          <DataTable columns={cols} rows={q.data?.items ?? undefined} getRowId={(p) => p.patientId} loading={q.isPending} fetching={q.isFetching}
            error={q.isError} onRetry={() => void q.refetch()} emptyTitle={t('patients.search.empty')} emptyDescription={t('uiDesk.patients.emptyHint')}
            onRowClick={(p) => p.knownToTenant && onOpen(p.patientId)} selectedRowId={selectedId}
            footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />
        </>
      )}
    </Box>
  );
}

function RegisterDialog({ onClose, onCreated }: { onClose: () => void; onCreated: (patientId: string) => void }) {
  const { t } = useTranslation();
  const docs = useQuery({ queryKey: patientKeys.consentDocs, queryFn: patientRegistryApi.patientLegalDocuments, staleTime: 5 * 60_000 });
  const healthVersion = consentVersionId(docs.data, 'HealthDataConsent');
  const historyVersion = consentVersionId(docs.data, 'HistorySharingConsent');
  const [f, setF] = useState({ fullName: '', phone: '', dob: '', gender: 'Male' as Gender, nationalId: '', passport: '', nationality: '', email: '', eName: '', ePhone: '', healthRef: '', historyRef: '' });
  const [docType, setDocType] = useState<'nid' | 'passport'>('nid');
  const [history, setHistory] = useState(false);
  const [confirmDup, setConfirmDup] = useState(false);
  const set = (k: keyof typeof f, v: string) => setF((s) => ({ ...s, [k]: v }));
  const save = useApiMutation({
    mutationFn: () =>
      patientRegistryApi.register({
        fullName: f.fullName.trim(), phoneNumber: f.phone.trim(), dateOfBirth: f.dob, gender: f.gender,
        nationalId: docType === 'nid' ? f.nationalId.trim() : null,
        passportNumber: docType === 'passport' ? f.passport.trim() : null,
        nationality: docType === 'passport' ? f.nationality.trim().toUpperCase() : null,
        email: f.email.trim() || null, emergencyContactName: f.eName.trim() || null, emergencyContactPhone: f.ePhone.trim() || null,
        healthDataConsent: { documentVersionId: healthVersion!, paperReference: f.healthRef.trim() },
        historySharingConsent: history && historyVersion ? { documentVersionId: historyVersion, paperReference: f.historyRef.trim() } : null,
        confirmNotDuplicate: confirmDup,
      }),
    invalidate: [patientKeys.all], errorCodes: ERR,
    success: (r) => t(r.created ? 'patients.register.created' : 'patients.register.linked', { name: r.patient.fullName, file: r.patient.fileNumber ?? '—' }),
    onSuccess: (r) => onCreated(r.patient.patientId),
  });
  const dup = save.error instanceof ApiError && save.error.code === 'POSSIBLE_DUPLICATE_PATIENT';
  const docOk = docType === 'nid' ? /^\d{14}$/.test(f.nationalId.trim()) : f.passport.trim().length >= 5 && /^[A-Za-z]{2}$/.test(f.nationality.trim()) && f.nationality.trim().toUpperCase() !== 'EG';
  const valid = f.fullName.trim() && /^\s*\+?[0-9]{7,15}\s*$/.test(f.phone) && f.dob && docOk && healthVersion && f.healthRef.trim() && (!history || f.historyRef.trim());
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="md">
      <FormDialogHeader
        icon={<PersonAddAltOutlined />}
        title={t('patients.register.title')}
        subtitle={t('uiDesk.registerForm.subtitle')}
        onClose={() => !save.isPending && onClose()}
      />
      <DialogContent>
        <FormSectionRow first title={t('uiDesk.registerForm.personTitle')} hint={t('uiDesk.registerForm.personHint')}>
          <TextField fullWidth required label={t('patients.fields.fullName')} value={f.fullName} onChange={(e) => set('fullName', e.target.value.slice(0, 256))} />
          <TextField fullWidth required label={t('patients.fields.phone')} value={f.phone} onChange={(e) => set('phone', e.target.value)} slotProps={{ htmlInput: { dir: 'ltr', inputMode: 'tel' } }} />
          <TextField fullWidth required type="date" label={t('patients.fields.dob')} value={f.dob} onChange={(e) => set('dob', e.target.value)} />
          <TextField select fullWidth label={t('patients.fields.gender')} value={f.gender} onChange={(e) => set('gender', e.target.value)}>
            <MenuItem value="Male">{t('patients.gender.Male')}</MenuItem>
            <MenuItem value="Female">{t('patients.gender.Female')}</MenuItem>
          </TextField>
        </FormSectionRow>
        <FormSectionRow title={t('patients.register.idDoc')} hint={t('uiDesk.registerForm.idHint')}>
          <Box>
            <ToggleButtonGroup exclusive size="small" value={docType} onChange={(_, v) => v && setDocType(v)} aria-label={t('patients.register.idDoc')}>
              <ToggleButton value="nid">{t('patients.register.useNationalId')}</ToggleButton>
              <ToggleButton value="passport">{t('patients.register.usePassport')}</ToggleButton>
            </ToggleButtonGroup>
          </Box>
          {docType === 'nid' ? (
            <TextField fullWidth required label={t('patients.fields.nationalId')} value={f.nationalId} onChange={(e) => set('nationalId', e.target.value.replace(/\D/g, '').slice(0, 14))} slotProps={{ htmlInput: { dir: 'ltr', inputMode: 'numeric' } }} />
          ) : (
            <>
              <TextField fullWidth required label={t('patients.fields.passport')} value={f.passport} onChange={(e) => set('passport', e.target.value.slice(0, 20))} slotProps={{ htmlInput: { dir: 'ltr' } }} />
              <TextField fullWidth required label={t('patients.fields.nationality')} value={f.nationality} onChange={(e) => set('nationality', e.target.value.slice(0, 2))} slotProps={{ htmlInput: { dir: 'ltr' } }} />
            </>
          )}
        </FormSectionRow>
        <FormSectionRow title={t('uiDesk.registerForm.contactTitle')} hint={t('uiDesk.registerForm.contactHint')}>
          <TextField fullWidth label={t('patients.fields.email')} value={f.email} onChange={(e) => set('email', e.target.value)} slotProps={{ htmlInput: { dir: 'ltr' } }} sx={{ gridColumn: '1 / -1' }} />
          <TextField fullWidth label={t('patients.fields.emergencyName')} value={f.eName} onChange={(e) => set('eName', e.target.value.slice(0, 256))} />
          <TextField fullWidth label={t('patients.fields.emergencyPhone')} value={f.ePhone} onChange={(e) => set('ePhone', e.target.value.slice(0, 32))} slotProps={{ htmlInput: { dir: 'ltr' } }} />
        </FormSectionRow>
        <FormSectionRow title={t('patients.register.consents')} hint={t('patients.register.paperRefHint')} columns={1}>
          {!docs.isPending && !healthVersion ? (
            <Alert severity="warning">{t('patients.register.noConsentDoc')}</Alert>
          ) : (
            <>
              <TextField fullWidth required label={`${t('patients.register.healthConsent')} — ${t('patients.register.paperRef')}`}
                value={f.healthRef} onChange={(e) => set('healthRef', e.target.value.slice(0, 100))} />
              {historyVersion && (
                <Box>
                  <FormControlLabel control={<Checkbox checked={history} onChange={(e) => setHistory(e.target.checked)} />} label={t('patients.register.historyConsent')} />
                  {history && <TextField fullWidth required label={t('patients.register.paperRef')} value={f.historyRef} onChange={(e) => set('historyRef', e.target.value.slice(0, 100))} sx={{ mt: 1 }} />}
                </Box>
              )}
            </>
          )}
          {(dup || confirmDup) && (
            <Box>
              <Alert severity="warning" sx={{ mb: 1 }}>{t('patients.register.duplicateWarning')}</Alert>
              <FormControlLabel control={<Checkbox checked={confirmDup} onChange={(e) => setConfirmDup(e.target.checked)} />} label={t('patients.register.confirmDifferent')} />
            </Box>
          )}
        </FormSectionRow>
      </DialogContent>
      <DialogActions>
        <FormDialogNote>{t('uiCommon.requiredNote')}</FormDialogNote>
        <Button variant="outlined" onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{t('patients.register.action')}</Button>
      </DialogActions>
    </Dialog>
  );
}

/** A section of the docked patient panel: heading row (with an optional action) on a hairline rule. */
function PanelSection({ title, action, children }: { title: string; action?: ReactNode; children: ReactNode }) {
  return (
    <Box component="section" sx={{ px: 2.5, pt: 1.5, pb: 1, '& + section': { borderTop: 1, borderColor: 'divider' } }}>
      <Box sx={{ display: 'flex', alignItems: 'center', gap: 1, minHeight: 30 }}>
        <Typography component="h3" sx={{ fontSize: 14, fontWeight: 600, flex: 1, minWidth: 0 }}>{title}</Typography>
        {action}
      </Box>
      {children}
    </Box>
  );
}

function PatientDetail({ patientId, onClose }: { patientId: string; onClose: () => void }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const card = useQuery({ queryKey: patientKeys.card(patientId), queryFn: () => patientRegistryApi.getCard(patientId) });
  const consent = useQuery({ queryKey: patientKeys.consent(patientId), queryFn: () => patientRegistryApi.consentStatus(patientId) });
  const deps = useQuery({ queryKey: patientKeys.dependents(patientId), queryFn: () => patientRegistryApi.dependents(patientId) });
  const docs = useQuery({ queryKey: patientKeys.consentDocs, queryFn: patientRegistryApi.patientLegalDocuments, staleTime: 5 * 60_000 });
  const [consentType, setConsentType] = useState<'HealthDataProcessing' | 'HistorySharing' | null>(null);
  const [linking, setLinking] = useState(false);
  const [ending, setEnding] = useState<string | null>(null);
  const record = useApiMutation({
    mutationFn: (v: { type: 'HealthDataProcessing' | 'HistorySharing'; ref: string }) =>
      patientRegistryApi.recordConsent(patientId, {
        consentType: v.type, paperReference: v.ref,
        documentVersionId: consentVersionId(docs.data, v.type === 'HealthDataProcessing' ? 'HealthDataConsent' : 'HistorySharingConsent')!,
      }),
    invalidate: [patientKeys.consent(patientId)], errorCodes: ERR, success: 'patients.detail.consentRecorded', onSuccess: () => setConsentType(null),
  });
  const end = useApiMutation({
    mutationFn: (v: { dependentId: string; reason: string }) => patientRegistryApi.endDependent(patientId, v.dependentId, v.reason),
    invalidate: [patientKeys.dependents(patientId)], errorCodes: ERR, success: 'patients.detail.linkEnded', onSuccess: () => setEnding(null),
  });

  const closeButton = (
    <IconButton onClick={onClose} aria-label={t('uiDesk.patients.closePanel')} sx={{ flexShrink: 0, marginInlineEnd: -1 }}><CloseOutlined /></IconButton>
  );
  if (card.isPending) return <Box sx={{ p: 2 }}><Box sx={{ display: 'flex', justifyContent: 'flex-end' }}>{closeButton}</Box><LoadingState /></Box>;
  if (card.isError) {
    return (
      <Box sx={{ p: 2 }}>
        <Box sx={{ display: 'flex', justifyContent: 'flex-end' }}>{closeButton}</Box>
        <ErrorState title={t('uiDesk.patients.cardFailed')} onRetry={() => void card.refetch()} minHeight={200} />
      </Box>
    );
  }
  const p = card.data;
  const states = consent.data ? ([['HealthDataProcessing', consent.data.healthDataProcessing], ['HistorySharing', consent.data.historySharing], ['Telemedicine', consent.data.telemedicine]] as const) : [];
  const facts: { key: string; label: string; value: ReactNode }[] = [
    { key: 'phone', label: t('patients.fields.phone'), value: <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx }}>{p.phone ?? '—'}</Box> },
    { key: 'dob', label: t('patients.fields.dob'), value: <Box component="span" sx={numericSx}>{formatDate(p.dateOfBirth, language)}</Box> },
    { key: 'id', label: p.maskedNationalId || !p.maskedPassportNumber ? t('patients.fields.nationalId') : t('patients.fields.passport'), value: <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx }}>{p.maskedNationalId ?? p.maskedPassportNumber ?? '—'}</Box> },
    { key: 'gender', label: t('patients.fields.gender'), value: t(`patients.gender.${p.gender}`) },
    { key: 'app', label: t('patients.fields.appAccount'), value: t(p.hasAppAccount ? 'inpatient.common.yes' : 'inpatient.common.no') },
  ];
  if (p.nationality) facts.push({ key: 'nat', label: t('uiDesk.patients.nationality'), value: <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx }}>{p.nationality}</Box> });
  const consentName = (type: string) => t(`patients.detail.${type === 'HealthDataProcessing' ? 'health' : type === 'HistorySharing' ? 'history' : 'telemedicine'}`);
  return (
    <Box>
      <Box sx={{ bgcolor: 'background.paper', px: 2.5, pt: 2, pb: 1.5, borderBottom: 1, borderColor: 'divider', display: 'flex', alignItems: 'flex-start', gap: 1 }}>
        <Box sx={{ flex: 1, minWidth: 0 }}>
          <Typography component="h2" sx={{ fontFamily: fontStackArabic, fontSize: 18, fontWeight: 600, lineHeight: 1.4, overflowWrap: 'anywhere' }}>{p.fullName}</Typography>
          <Stack direction="row" sx={{ alignItems: 'center', gap: 1, flexWrap: 'wrap', mt: 0.25 }}>
            <Typography component="span" sx={{ fontSize: 13, color: 'text.secondary' }}>
              {t('patients.fields.fileNumber')}{' '}
              <Box component="span" sx={{ ...numericSx, fontWeight: 600, color: 'text.primary' }}>{p.fileNumber ?? '—'}</Box>
            </Typography>
            {p.registeredByThisTenant && <StatusBadge tone="neutral" indicator="none" label={t('patients.fields.registeredHere')} />}
          </Stack>
        </Box>
        {closeButton}
      </Box>
      <Box component="dl" sx={{ m: 0, display: 'grid', gridTemplateColumns: 'repeat(2, minmax(0,1fr))', columnGap: 2, rowGap: 1.25, px: 2.5, py: 1.75, bgcolor: 'background.paper', borderBottom: 1, borderColor: 'divider' }}>
        {facts.map((x) => (
          <Box key={x.key} sx={{ minWidth: 0 }}>
            <Box component="dt" sx={{ fontSize: 12, color: 'text.secondary', lineHeight: 1.4 }}>{x.label}</Box>
            <Box component="dd" sx={{ m: 0, fontSize: 13.5, fontWeight: 500, lineHeight: 1.5, overflowWrap: 'anywhere' }}>{x.value}</Box>
          </Box>
        ))}
      </Box>

      <PanelSection title={t('patients.detail.consents')}>
        {consent.isPending ? <LoadingState /> : consent.isError ? (
          <ErrorState title={t('uiDesk.patients.consentsFailed')} onRetry={() => void consent.refetch()} minHeight={100} />
        ) : (
          <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
            {states.map(([type, s]) => (
              <Box component="li" key={type} sx={{ display: 'grid', gridTemplateColumns: 'minmax(0,1fr) auto', alignItems: 'center', columnGap: 1.25, py: 1, '& + li': { borderTop: 1, borderColor: 'divider' } }}>
                <Box sx={{ minWidth: 0 }}>
                  <Typography sx={{ fontSize: 13.5, fontWeight: 500 }}>{consentName(type)}</Typography>
                  <Typography sx={{ fontSize: 12, color: 'text.secondary', ...numericSx }}>
                    {s.grantedAtUtc ? t('uiDesk.patients.since', { date: formatDateTime(s.grantedAtUtc, language) }) : t('uiDesk.patients.noConsentYet')}
                  </Typography>
                </Box>
                <Stack sx={{ alignItems: 'flex-end', gap: 0.5 }}>
                  <StatusBadge tone={s.active ? 'success' : 'neutral'} indicator={s.active ? 'dot' : 'ring'} label={t(s.active ? 'patients.detail.active' : 'patients.detail.inactive')} />
                  {type !== 'Telemedicine' && (
                    <Button size="small" variant="text" sx={{ minHeight: 0, py: 0.25, px: 0.5 }} onClick={() => setConsentType(type)}
                      aria-label={`${t('patients.detail.recordConsent')}: ${consentName(type)}`}>
                      {t('patients.detail.recordConsent')}
                    </Button>
                  )}
                </Stack>
              </Box>
            ))}
          </Box>
        )}
      </PanelSection>

      <PanelSection
        title={t('patients.detail.dependents')}
        action={<Button size="small" variant="text" startIcon={<LinkOutlined />} onClick={() => setLinking(true)}>{t('patients.detail.linkDependent')}</Button>}
      >
        {deps.isPending ? <LoadingState /> : deps.isError ? (
          <ErrorState title={t('uiDesk.patients.dependentsFailed')} onRetry={() => void deps.refetch()} minHeight={100} />
        ) : deps.data.length ? (
          <Box component="ul" sx={{ listStyle: 'none', m: 0, p: 0 }}>
            {deps.data.map((d) => (
              <Box component="li" key={d.id} sx={{ display: 'flex', alignItems: 'center', gap: 1, py: 1, '& + li': { borderTop: 1, borderColor: 'divider' } }}>
                <Box sx={{ flex: 1, minWidth: 0 }}>
                  <Typography sx={{ fontSize: 13.5, fontWeight: 500, overflowWrap: 'anywhere' }}>{d.dependent?.fullName ?? '—'}</Typography>
                  <Typography sx={{ fontSize: 12, color: 'text.secondary' }}>
                    {t(d.relationship === 'Parent' ? 'patients.detail.parent' : 'patients.detail.guardian')}
                    {d.dependent?.fileNumber != null && (
                      <Box component="span" sx={{ marginInlineStart: 1 }}>
                        {t('patients.fields.fileNumber')} <Box component="span" sx={numericSx}>{d.dependent.fileNumber}</Box>
                      </Box>
                    )}
                  </Typography>
                </Box>
                <Button size="small" variant="text" color="error" sx={{ flexShrink: 0 }} onClick={() => setEnding(d.dependentPatientId)}
                  aria-label={`${t('patients.detail.endLink')}: ${d.dependent?.fullName ?? ''}`}>
                  {t('patients.detail.endLink')}
                </Button>
              </Box>
            ))}
          </Box>
        ) : (
          <Typography sx={{ fontSize: 13, color: 'text.secondary', py: 1 }}>{t('uiDesk.patients.noDependentsHint')}</Typography>
        )}
      </PanelSection>

      <ReasonDialog open={Boolean(consentType)} title={t('patients.detail.recordConsent')} label={t('patients.register.paperRef')} hint={t('patients.register.paperRefHint')}
        maxLength={100} loading={record.isPending} onClose={() => setConsentType(null)} onConfirm={(ref) => consentType && record.mutate({ type: consentType, ref })} />
      <ReasonDialog open={Boolean(ending)} title={t('patients.detail.endTitle')} destructive loading={end.isPending}
        onClose={() => setEnding(null)} onConfirm={(reason) => ending && end.mutate({ dependentId: ending, reason })} />
      {linking && <LinkDependentDialog guardianId={patientId} onClose={() => setLinking(false)} />}
    </Box>
  );
}

function LinkDependentDialog({ guardianId, onClose }: { guardianId: string; onClose: () => void }) {
  const { t } = useTranslation();
  const [dep, setDep] = useState<PatientRegistryCard | null>(null);
  const [rel, setRel] = useState<GuardianRelationship>('Parent');
  const link = useApiMutation({
    mutationFn: () => patientRegistryApi.linkDependent(guardianId, { relationship: rel, dependentPatientId: dep!.patientId }),
    invalidate: [patientKeys.dependents(guardianId)], errorCodes: ERR, success: 'patients.detail.linked', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !link.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={t('patients.detail.linkDependent')} onClose={() => !link.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <PatientPicker value={dep} onChange={setDep} label={t('patients.detail.existingDependent')} required />
          <TextField select label={t('patients.detail.relationship')} value={rel} onChange={(e) => setRel(e.target.value as GuardianRelationship)}>
            <MenuItem value="Parent">{t('patients.detail.parent')}</MenuItem>
            <MenuItem value="LegalGuardian">{t('patients.detail.guardian')}</MenuItem>
          </TextField>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={link.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!dep || dep.patientId === guardianId || link.isPending} onClick={() => link.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function DuplicatesTab({ onOpen, selectedId }: { onOpen: (id: string) => void; selectedId: string | null }) {
  const { t } = useTranslation();
  const [page, setPage] = useState(1);
  const [merging, setMerging] = useState<PatientRegistryCard[] | null>(null);
  const q = useQuery({ queryKey: patientKeys.duplicates(page), queryFn: () => patientRegistryApi.duplicates(page), placeholderData: keepPreviousData });
  const cols = useCardColumns();
  if (q.isPending) return <LoadingState />;
  if (q.isError) return <ErrorState onRetry={() => void q.refetch()} />;
  const groups = q.data.items ?? [];
  if (groups.length === 0) {
    return <EmptyState icon={<HowToRegOutlined />} title={t('patients.duplicates.empty')} description={t('uiDesk.patients.duplicatesEmptyHint')} minHeight={220} />;
  }
  return (
    <Box>
      {groups.map((g, i) => (
        <Box component="section" key={i} aria-labelledby={`dup-group-${i}`} sx={{ '& + section': { mt: 2.5, pt: 2, borderTop: 1, borderColor: 'divider' } }}>
          <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', gap: 1, mb: 1, minHeight: 36 }}>
            <Typography id={`dup-group-${i}`} component="h2" sx={{ fontSize: 15, fontWeight: 600 }}>
              {t('patients.duplicates.group')}
              <Box component="span" sx={{ ...numericSx, fontSize: 12.5, fontWeight: 400, color: 'text.secondary', marginInlineStart: 1 }}>
                {t('uiDesk.patients.recordsCount', { count: g.patients.length })}
              </Box>
            </Typography>
            <Button size="small" variant="outlined" onClick={() => setMerging(g.patients)}>{t('patients.duplicates.merge')}</Button>
          </Stack>
          <DataTable columns={cols} rows={g.patients} getRowId={(p) => p.patientId} onRowClick={(p) => onOpen(p.patientId)} selectedRowId={selectedId} />
        </Box>
      ))}
      <Box sx={{ mt: 2 }}>
        <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} />
      </Box>
      {merging && <MergeDialog patients={merging} onClose={() => setMerging(null)} />}
    </Box>
  );
}

function MergeDialog({ patients, onClose }: { patients: PatientRegistryCard[]; onClose: () => void }) {
  const { t } = useTranslation();
  const [target, setTarget] = useState(patients[0]?.patientId ?? '');
  const [source, setSource] = useState(patients.find((p) => p.registeredByThisTenant && !p.hasAppAccount && p.patientId !== patients[0]?.patientId)?.patientId ?? '');
  const [reason, setReason] = useState('');
  const merge = useApiMutation({
    mutationFn: () => patientRegistryApi.merge(target, { sourcePatientId: source, reason: reason.trim() }),
    invalidate: [patientKeys.all], errorCodes: ERR, success: 'patients.duplicates.merged', onSuccess: onClose,
  });
  const label = (p: PatientRegistryCard) => (
    <Box component="span" sx={{ display: 'inline-flex', alignItems: 'baseline', gap: 1, flexWrap: 'wrap', minWidth: 0 }}>
      <span>{p.fullName}</span>
      <Box component="span" sx={{ fontSize: 12.5, color: 'text.secondary' }}>
        {t('patients.fields.fileNumber')} <Box component="span" sx={numericSx}>{p.fileNumber ?? '—'}</Box>
      </Box>
      {p.hasAppAccount && <Box component="span" sx={{ fontSize: 12.5, color: 'text.secondary' }}>{t('patients.fields.appAccount')}</Box>}
    </Box>
  );
  return (
    <Dialog open onClose={() => !merge.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('patients.duplicates.mergeTitle')} onClose={() => !merge.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Alert severity="info">{t('patients.duplicates.mergeHint')}</Alert>
          <TextField select label={t('patients.duplicates.keep')} value={target} onChange={(e) => setTarget(e.target.value)}>
            {patients.map((p) => <MenuItem key={p.patientId} value={p.patientId}>{label(p)}</MenuItem>)}
          </TextField>
          <TextField select label={t('patients.duplicates.mergeAway')} value={source} onChange={(e) => setSource(e.target.value)}>
            {patients.filter((p) => p.patientId !== target).map((p) => <MenuItem key={p.patientId} value={p.patientId}>{label(p)}</MenuItem>)}
          </TextField>
          <TextField required multiline minRows={2} label={t('inpatient.common.reason')} value={reason} onChange={(e) => setReason(e.target.value.slice(0, 1000))} />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={merge.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" color="warning" disabled={!target || !source || source === target || !reason.trim() || merge.isPending} onClick={() => merge.mutate()}>{t('patients.duplicates.merge')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function MergesTab() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { role } = useAccess();
  const [page, setPage] = useState(1);
  const [undoing, setUndoing] = useState<PatientMergeResponse | null>(null);
  const q = useQuery({ queryKey: patientKeys.merges(page), queryFn: () => patientRegistryApi.listMerges(page), placeholderData: keepPreviousData });
  const undo = useApiMutation({
    mutationFn: (v: { id: string; reason: string }) => patientRegistryApi.undoMerge(v.id, v.reason),
    invalidate: [patientKeys.all], errorCodes: ERR, success: 'patients.merges.undone', onSuccess: () => setUndoing(null),
  });
  const shortRef = (id: string) => <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx }} title={id}>{id.slice(0, 8)}…</Box>;
  const cols: Column<PatientMergeResponse>[] = [
    { id: 'when', header: t('inpatient.common.date'), nowrap: true, render: (m) => <Box component="span" sx={numericSx}>{formatDateTime(m.mergedAtUtc, language)}</Box> },
    { id: 'source', header: t('patients.merges.source'), nowrap: true, render: (m) => shortRef(m.sourcePatientId) },
    { id: 'target', header: t('patients.merges.target'), nowrap: true, render: (m) => shortRef(m.targetPatientId) },
    { id: 'reason', header: t('inpatient.common.reason'), render: (m) => <Box component="span" dir="auto" sx={{ overflowWrap: 'anywhere' }}>{m.reason}</Box> },
    {
      id: 'state', header: t('inpatient.common.status'),
      render: (m) => <StatusBadge tone={m.isActive ? 'success' : 'neutral'} indicator={m.isActive ? 'dot' : 'ring'} label={t(m.isActive ? 'patients.merges.active' : 'patients.merges.reverted')} />,
    },
    {
      id: 'act', header: t('uiDesk.actions'), align: 'end',
      render: (m) => (m.isActive && role === 'TenantAdmin' ? <Button size="small" variant="text" color="error" onClick={() => setUndoing(m)}>{t('patients.merges.undo')}</Button> : null),
    },
  ];
  return (
    <>
      <DataTable columns={cols} rows={q.data?.items ?? undefined} getRowId={(m) => m.id} loading={q.isPending} fetching={q.isFetching} error={q.isError} onRetry={() => void q.refetch()}
        emptyTitle={t('patients.merges.empty')} emptyDescription={t('uiDesk.patients.mergesEmptyHint')}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />
      <ReasonDialog open={Boolean(undoing)} title={t('patients.merges.undoTitle')} destructive loading={undo.isPending}
        onClose={() => setUndoing(null)} onConfirm={(reason) => undoing && undo.mutate({ id: undoing.id, reason })} />
    </>
  );
}
