import { useState } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, DialogTitle, Stack, TextField, Typography, useMediaQuery,
} from '@mui/material';
import { useTheme } from '@mui/material/styles';
import PersonSearchOutlined from '@mui/icons-material/PersonSearchOutlined';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { EmptyState } from '@/shared/components/EmptyState';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterChip } from '@/shared/components/FilterChip';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx } from '@/shared/theme/theme';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatMoney } from '@/shared/utils/format';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { PatientPicker } from '@/features/patients/components/PatientPicker';
import type { PatientRegistryCard } from '@/features/patients/api/patientRegistryApi';
import { billingApi, billingKeys, type ChargeItemStatus, type ChargeLineResponse, type EncounterType } from '../api/billingApi';
import { ChargeStatusCell, RunningBillPanel } from '../components/RunningBillPanel';
import { Code, Section, useUrlPage } from '../components/billingUi';

/** Desk roles of the backend `BillingDeskRead` policy (+ AccountingAccessGuard.IsDesk). */
const DESK_ROLES = ['TenantAdmin', 'Reception'];
const ENCOUNTER_TYPES: readonly EncounterType[] = ['Outpatient', 'Inpatient'];
const CHARGE_STATUSES: readonly ChargeItemStatus[] = ['Active', 'Voided'];

/**
 * `YYYY-MM-DD` (local day) → ISO instant at the start / end of that local day.
 * Returns undefined for an empty value and null for an unparsable one (e.g. a
 * 5-digit year) — `toISOString()` would throw during render on an Invalid Date.
 */
function localDayIso(d: string, time: string): string | null | undefined {
  if (!d) return undefined;
  const date = new Date(`${d}T${time}`);
  return Number.isNaN(date.getTime()) ? null : date.toISOString();
}

/**
 * Patient charges (desk only — TenantAdmin, Reception): every charge line
 * of one patient at this tenant, newest first
 * (`GET /billing/patients/{patientId}/charges`). Clicking a line opens the
 * running bill of its encounter. Clinical names (procedures, medications)
 * are hidden by the backend: the service type is shown instead.
 */
export function PatientChargesPage() {
  const { t } = useTranslation();
  const { role, hasModule } = useAccess();
  const isDesk = role !== null && DESK_ROLES.includes(role);
  // Accounting endpoints sit behind the HospitalBookings module gate (403 MODULE_NOT_ENABLED otherwise).
  const moduleOn = hasModule('hospitalBookings');
  return (
    <Box>
      <PageHeader title={t('billing.charges.title')} subtitle={t('billing.charges.subtitle')} />
      {!isDesk ? (
        <Alert severity="info">{t('billing.bill.deskOnly')}</Alert>
      ) : !moduleOn ? (
        <Alert severity="info">{t('ui.errors.moduleNotEnabled')}</Alert>
      ) : (
        <ChargesView />
      )}
    </Box>
  );
}

function ChargesView() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [patient, setPatient] = useState<PatientRegistryCard | null>(null);
  // Date range, encounter type and status live in the URL; the patient is picked per visit (never put in a URL).
  const f = useUrlFilters({ from: '', to: '', encounter: '', status: '' }, { resetOnChange: ['page'] });
  const [page, setPage] = useUrlPage();
  const [viewing, setViewing] = useState<ChargeLineResponse | null>(null);
  const { from, to } = f.filters;
  const encounterType = ENCOUNTER_TYPES.includes(f.filters.encounter as EncounterType) ? (f.filters.encounter as EncounterType) : undefined;
  const status = CHARGE_STATUSES.includes(f.filters.status as ChargeItemStatus) ? (f.filters.status as ChargeItemStatus) : undefined;

  const fromIso = localDayIso(from, '00:00:00');
  const toIso = localDayIso(to, '23:59:59.999');
  const fromBad = fromIso === null;
  const toBad = toIso === null;
  // Same rule as the backend (400 INVALID_DATE_RANGE when from > to): checked here so the request is never sent.
  const orderInvalid = Boolean(from && to && from > to);
  const rangeInvalid = fromBad || toBad || orderInvalid;
  const query = {
    pageNumber: page, pageSize: 20, from: fromIso ?? undefined, to: toIso ?? undefined, encounterType, status,
  };
  const patientId = patient?.patientId ?? '';
  const q = useQuery({
    queryKey: billingKeys.patientCharges(patientId, query),
    queryFn: () => billingApi.patientCharges(patientId, query),
    enabled: Boolean(patientId) && !rangeInvalid,
    // Keep the previous page visible while paging/filtering the SAME patient only — never show
    // another patient's charges under the newly picked name while the first page loads.
    placeholderData: (prev, prevQuery) => (prevQuery?.queryKey[2] === patientId ? prev : undefined),
  });

  const struck = (l: ChargeLineResponse) => (l.status === 'Voided' ? { textDecoration: 'line-through', color: 'text.disabled' } : {});
  const cols: Column<ChargeLineResponse>[] = [
    { id: 'date', header: t('billing.charges.date'), nowrap: true, render: (l) => <Box component="span" sx={numericSx}>{formatDateTime(l.renderedAtUtc, language)}</Box> },
    { id: 'encounter', header: t('billing.charges.encounter'), nowrap: true, render: (l) => t(`billing.encounter.${l.encounterType}`, { defaultValue: l.encounterType }) },
    {
      id: 'item', header: t('billing.bill.item'),
      render: (l) => (
        <Box sx={{ minWidth: 0 }}>
          <Box dir="auto" sx={{ fontWeight: 600, overflowWrap: 'anywhere', ...struck(l) }}>
            {l.description ?? t(`billing.serviceType.${l.serviceType}`, { defaultValue: l.serviceType })}
          </Box>
          {l.serviceCode && <Box sx={{ fontSize: 12.5, color: 'text.secondary' }}><Code>{l.serviceCode}</Code></Box>}
        </Box>
      ),
    },
    {
      id: 'qty', header: t('billing.bill.quantity'), numeric: true, nowrap: true,
      render: (l) => <Box component="span" dir="ltr">{new Intl.NumberFormat('en-US', { maximumFractionDigits: 3 }).format(l.quantity)}</Box>,
    },
    {
      id: 'unit', header: t('billing.bill.unitPrice'), numeric: true, nowrap: true,
      render: (l) => <Box component="span" dir="ltr">{formatMoney(l.unitPrice, l.currency, language)}</Box>,
    },
    {
      id: 'amount', header: t('billing.bill.amount'), numeric: true, nowrap: true,
      render: (l) => <Box component="span" dir="ltr" sx={{ fontWeight: 600, ...struck(l) }}>{formatMoney(l.amount, l.currency, language)}</Box>,
    },
    {
      id: 'source', header: t('billing.bill.priceSource'), nowrap: true,
      render: (l) => (!l.priceSource ? '—' : l.priceSource === 'Unpriced' && l.status !== 'Voided'
        ? <StatusBadge tone="warning" indicator="diamond" label={t('billing.priceSource.Unpriced')} />
        : t(`billing.priceSource.${l.priceSource}`, { defaultValue: l.priceSource })),
    },
    { id: 'settlement', header: t('billing.bill.settlement'), nowrap: true, render: (l) => t(`billing.settlement.${l.settlementStatus}`, { defaultValue: l.settlementStatus }) },
    { id: 'status', header: t('billing.common.status'), render: (l) => <ChargeStatusCell line={l} /> },
  ];

  const filtered = f.activeCount > 0;
  return (
    <>
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'flex-start' }} onClear={f.clear} canClear={filtered}>
        <Box sx={{ minWidth: 260, flex: '1 1 280px', maxWidth: 420 }}>
          <PatientPicker value={patient} onChange={(p) => { setPatient(p); setPage(1); }} required />
        </Box>
        <TextField size="small" type="date" name="from" label={t('billing.common.from')} value={from} onChange={(e) => f.setFilter('from', e.target.value)}
          error={fromBad || orderInvalid} slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr', max: to || undefined } }} sx={{ width: 170 }} />
        <TextField size="small" type="date" name="to" label={t('billing.common.to')} value={to} onChange={(e) => f.setFilter('to', e.target.value)}
          error={toBad || orderInvalid}
          helperText={orderInvalid ? t('uiBilling.charges.rangeInvalid') : undefined}
          slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr', min: from || undefined } }} sx={{ width: 170 }} />
        <Stack direction="row" role="group" aria-label={t('billing.charges.encounter')} sx={{ gap: 1, flexWrap: 'wrap' }}>
          <FilterChip label={t('billing.common.all')} selected={!encounterType} onClick={() => f.setFilter('encounter', '')} />
          {ENCOUNTER_TYPES.map((x) => <FilterChip key={x} label={t(`billing.encounter.${x}`)} selected={encounterType === x} onClick={() => f.setFilter('encounter', x)} />)}
        </Stack>
        <Stack direction="row" role="group" aria-label={t('billing.common.status')} sx={{ gap: 1, flexWrap: 'wrap' }}>
          <FilterChip label={t('billing.common.all')} selected={!status} onClick={() => f.setFilter('status', '')} />
          <FilterChip label={t('billing.chargeStatus.Active')} indicator="dot" tone="success" selected={status === 'Active'} onClick={() => f.setFilter('status', 'Active')} />
          <FilterChip label={t('billing.chargeStatus.Voided')} indicator="ring" tone="neutral" selected={status === 'Voided'} onClick={() => f.setFilter('status', 'Voided')} />
        </Stack>
      </FilterBar>

      {!patient ? (
        <Box sx={{ borderTop: 1, borderBottom: 1, borderColor: 'divider' }}>
          <EmptyState icon={<PersonSearchOutlined />} title={t('billing.charges.pickPatient')} description={t('billing.charges.pickPatientHint')} />
        </Box>
      ) : (
        <Section
          id="patient-charges"
          title={<span dir="auto">{patient.fullName}</span>}
          note={q.data && !rangeInvalid ? <Box component="span" sx={numericSx}>{t('uiBilling.charges.count', { count: q.data.totalCount })}</Box> : t('billing.charges.clickHint')}
        >
          <DataTable columns={cols} rows={rangeInvalid ? [] : q.data?.items ?? undefined} getRowId={(l) => l.chargeItemId} caption={t('billing.charges.title')}
            loading={!rangeInvalid && q.isPending} fetching={q.isFetching} error={!rangeInvalid && q.isError}
            onRetry={() => void q.refetch()} onRowClick={(l) => setViewing(l)} selectedRowId={viewing?.chargeItemId ?? null}
            emptyTitle={rangeInvalid ? t('uiBilling.charges.rangeInvalid') : filtered ? t('uiCommon.emptyTitle') : t('billing.charges.empty')}
            emptyDescription={rangeInvalid ? undefined : filtered ? t('uiCommon.emptyFiltered') : t('uiBilling.charges.emptyHint')}
            emptyAction={filtered ? <Button variant="outlined" size="small" onClick={f.clear}>{t('uiCommon.clearFilters')}</Button> : undefined}
            footer={q.data && !rangeInvalid ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />
        </Section>
      )}

      {viewing && <BillDialog line={viewing} patientName={patient?.fullName ?? null} onClose={() => setViewing(null)} />}
    </>
  );
}

function BillDialog({ line, patientName, onClose }: { line: ChargeLineResponse; patientName: string | null; onClose: () => void }) {
  const { t } = useTranslation();
  const theme = useTheme();
  const fullScreen = useMediaQuery(theme.breakpoints.down('sm'));
  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="lg" fullScreen={fullScreen}>
      <DialogTitle>
        {t('billing.bill.title')}
        {patientName && <Typography component="div" dir="auto" sx={{ fontSize: 13.5, color: 'text.secondary' }}>{patientName}</Typography>}
      </DialogTitle>
      <DialogContent>
        <RunningBillPanel encounterType={line.encounterType} encounterId={line.encounterId} />
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose}>{t('billing.common.close')}</Button>
      </DialogActions>
    </Dialog>
  );
}
