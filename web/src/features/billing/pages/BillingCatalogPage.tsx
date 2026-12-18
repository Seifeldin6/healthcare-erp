import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useEffect, useMemo, useState } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, FormControlLabel, Grid, MenuItem, Stack, Switch, Tab, Tabs, TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import EditOutlined from '@mui/icons-material/EditOutlined';
import SearchOutlined from '@mui/icons-material/SearchOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { apiFetch } from '@/shared/api/client';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterChip } from '@/shared/components/FilterChip';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useDoctorOptions } from '@/features/inpatient/hooks/useInpatientContext';
import { BILLING_ERRORS } from '@/shared/i18n/locales/modules/billing';
import {
  BILLING_UNITS, PAYER_TYPES, SERVICE_CODE_PATTERN, SERVICE_TYPES, billingApi, billingKeys,
  type BillableServiceResponse, type BillingUnit, type ChargeableServiceType, type PayerResponse, type PayerType,
} from '../api/billingApi';
import { Code, FactList, Section, useDepartmentOptions, useUrlPage, type Option } from '../components/billingUi';

/* Backend limits (AccountingRequestValidators.cs / CommonRules.MaxNameLength). */
const MAX_NAME = 256;
const MAX_TAX_CATEGORY = 64;
const OUTPATIENT_EXAM: ChargeableServiceType = 'OutpatientExamination';

/**
 * POST /api/billing/payers with a caller-chosen id. `billingApi.createPayer`
 * mints a new id on every call, so a retry after a lost response would
 * create a second payer; with the dialog's stable id the backend answers
 * 409 DUPLICATE_RESOURCE instead (BillingCatalogEndpoints.CreatePayer).
 */
function createPayerWithId(id: string, body: { name: string; payerType: PayerType }) {
  return apiFetch<PayerResponse>('/billing/payers', { method: 'POST', body: { ...body, id } });
}

type CatalogTab = 'services' | 'payers';
const TABS: readonly CatalogTab[] = ['services', 'payers'];

/**
 * Billing catalog (Accounting module, behind the HospitalBookings gate):
 * billable services and payers. Reads are TenantStaff; every write is
 * TenantAdmin only and refused while the subscription is read-only.
 * The tab, the filters and the page live in the URL.
 */
export function BillingCatalogPage() {
  const { t } = useTranslation();
  const { role, isReadOnly } = useAccess();
  const readOnly = isReadOnly?.('hospitalBookings') ?? false;
  const isAdmin = role === 'TenantAdmin';
  const f = useUrlFilters({ tab: 'services' }, { resetOnChange: ['page', 'type', 'q', 'active'] });
  const tab: CatalogTab = TABS.includes(f.filters.tab as CatalogTab) ? (f.filters.tab as CatalogTab) : 'services';
  return (
    <Box>
      <PageHeader
        title={t('billing.catalog.title')}
        subtitle={t('billing.catalog.subtitle')}
        tabs={(
          <Tabs value={tab} onChange={(_, v: CatalogTab) => f.setFilter('tab', v)} variant="scrollable" scrollButtons={false} aria-label={t('billing.catalog.title')}>
            {TABS.map((v) => (
              <Tab key={v} value={v} id={`catalog-tab-${v}`} aria-controls={`catalog-panel-${v}`}
                label={t(v === 'services' ? 'billing.catalog.tabServices' : 'billing.catalog.tabPayers')} />
            ))}
          </Tabs>
        )}
      />
      {isAdmin && readOnly && <Alert severity="warning" sx={{ mb: 2 }}>{t('billing.catalog.readOnly')}</Alert>}
      {!isAdmin && <Alert severity="info" sx={{ mb: 2 }}>{t('billing.common.adminOnly')}</Alert>}
      <Box role="tabpanel" id={`catalog-panel-${tab}`} aria-labelledby={`catalog-tab-${tab}`}>
        {tab === 'services'
          ? <ServicesTab isAdmin={isAdmin} readOnly={readOnly} />
          : <PayersTab isAdmin={isAdmin} readOnly={readOnly} />}
      </Box>
    </Box>
  );
}

/**
 * After a write or a filter shrinks the result (e.g. deactivating the only
 * row of the last page under "active only"), step back to the last page
 * that exists instead of showing an empty page.
 */
function useClampPage(page: number, totalPages: number | undefined, setPage: (p: number) => void) {
  useEffect(() => {
    if (totalPages !== undefined && totalPages > 0 && page > totalPages) setPage(totalPages);
  }, [page, totalPages, setPage]);
}

/* ------------------------------------------------------------------ */
/* Billable services                                                   */
/* ------------------------------------------------------------------ */

function ServicesTab({ isAdmin, readOnly }: { isAdmin: boolean; readOnly: boolean }) {
  const { t } = useTranslation();
  const f = useUrlFilters({ type: '', q: '', active: false as boolean }, { resetOnChange: ['page'] });
  const [page, setPage] = useUrlPage();
  const [search, setSearch] = useState(f.filters.q);
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<BillableServiceResponse | null>(null);
  const serviceType = SERVICE_TYPES.includes(f.filters.type as ChargeableServiceType) ? (f.filters.type as ChargeableServiceType) : undefined;
  const q = f.filters.q;
  const { setFilter } = f;

  // Typing is debounced into the URL; a cleared filter (back / "clear filters") empties the box too.
  useEffect(() => {
    const next = search.trim();
    if (next === q) return undefined;
    const id = window.setTimeout(() => setFilter('q', next), 350);
    return () => window.clearTimeout(id);
  }, [search, q, setFilter]);
  useEffect(() => {
    setSearch((cur) => (cur.trim() === q ? cur : q));
  }, [q]);

  const query = { pageNumber: page, pageSize: 20, serviceType, q: q || undefined, activeOnly: f.filters.active || undefined };
  const list = useQuery({ queryKey: billingKeys.services(query), queryFn: () => billingApi.listServices(query), placeholderData: keepPreviousData });
  useClampPage(page, list.data?.totalPages, setPage);

  const doctors = useDoctorOptions();
  const departments = useDepartmentOptions();
  const doctorName = useMemo(() => new Map(doctors.options.map((d) => [d.userId, d.name])), [doctors.options]);
  const departmentName = useMemo(() => new Map(departments.options.map((d) => [d.id, d.label])), [departments.options]);
  const qualifier = (s: BillableServiceResponse) => {
    const parts: string[] = [];
    if (s.doctorUserId) parts.push(doctorName.get(s.doctorUserId) ?? t('billing.catalog.unknownDoctor'));
    if (s.departmentId) parts.push(departmentName.get(s.departmentId) ?? t('billing.catalog.unknownDepartment'));
    return parts;
  };

  const canWrite = isAdmin && !readOnly;
  const cols: Column<BillableServiceResponse>[] = [
    { id: 'code', header: t('billing.common.code'), nowrap: true, render: (s) => <Code strong>{s.code}</Code> },
    {
      id: 'name', header: t('billing.common.name'),
      render: (s) => (
        <Box sx={{ minWidth: 0 }}>
          <Box dir="auto" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{s.name}</Box>
          {s.nameAr && <Box dir="auto" sx={{ fontSize: 12.5, color: 'text.secondary' }}>{s.nameAr}</Box>}
        </Box>
      ),
    },
    { id: 'type', header: t('billing.catalog.serviceType'), render: (s) => t(`billing.serviceType.${s.serviceType}`, { defaultValue: s.serviceType }) },
    { id: 'unit', header: t('billing.catalog.unit'), nowrap: true, render: (s) => t(`billing.unit.${s.unit}`, { defaultValue: s.unit }) },
    {
      id: 'qualifier', header: t('billing.catalog.qualifier'),
      render: (s) => {
        const parts = qualifier(s);
        if (parts.length === 0) return <Box component="span" sx={{ color: 'text.secondary' }}>—</Box>;
        return (
          <Stack spacing={0.25}>
            {parts.map((p, i) => <Box key={i} component="span" dir="auto">{p}</Box>)}
          </Stack>
        );
      },
    },
    {
      id: 'tax', header: t('billing.catalog.taxCategory'),
      render: (s) => (s.taxCategory ? <Box component="span" dir="auto">{s.taxCategory}</Box> : '—'),
    },
    {
      id: 'status', header: t('billing.common.status'),
      render: (s) => <StatusBadge tone={s.isActive ? 'success' : 'neutral'} indicator={s.isActive ? 'dot' : 'ring'} label={t(s.isActive ? 'billing.common.active' : 'billing.common.inactive')} />,
    },
  ];
  if (isAdmin) {
    cols.push({
      id: 'act', header: t('uiBilling.actions'), align: 'end',
      render: (s) => (
        <Button size="small" startIcon={<EditOutlined />} disabled={!canWrite} aria-label={t('uiBilling.catalog.editService', { code: s.code })}
          onClick={(e) => { e.stopPropagation(); setEditing(s); }} onKeyDown={(e) => e.stopPropagation()}>
          {t('billing.common.edit')}
        </Button>
      ),
    });
  }

  const filtered = f.activeCount > 0;
  return (
    <Section
      id="catalog-services"
      title={t('billing.catalog.tabServices')}
      note={list.data ? t('uiBilling.catalog.count', { count: list.data.totalCount }) : undefined}
      actions={isAdmin ? (
        <Button variant="contained" startIcon={<AddOutlined />} disabled={!canWrite} onClick={() => setCreating(true)}>
          {t('billing.catalog.add')}
        </Button>
      ) : undefined}
    >
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }} onClear={() => { setSearch(''); f.clear(); }} canClear={filtered}>
        <TextField size="small" type="search" name="q" autoComplete="off" label={t('billing.common.search')} placeholder={t('billing.catalog.searchHint')} value={search}
          onChange={(e) => setSearch(e.target.value.slice(0, 100))} sx={{ minWidth: 240, flex: { md: 1 }, maxWidth: { md: 360 } }}
          slotProps={{ input: { startAdornment: <SearchOutlined fontSize="small" aria-hidden sx={{ color: 'text.secondary', marginInlineEnd: 1 }} /> } }} />
        <TextField select size="small" name="type" label={t('billing.catalog.serviceType')} value={serviceType ?? ''} sx={{ minWidth: 220 }}
          onChange={(e) => f.setFilter('type', e.target.value)}>
          <MenuItem value="">{t('billing.common.all')}</MenuItem>
          {SERVICE_TYPES.map((st) => <MenuItem key={st} value={st}>{t(`billing.serviceType.${st}`)}</MenuItem>)}
        </TextField>
        <FilterChip label={t('billing.catalog.activeOnly')} indicator="dot" tone="success" selected={f.filters.active}
          onClick={() => f.setFilter('active', !f.filters.active)} />
      </FilterBar>
      <DataTable columns={cols} rows={list.data?.items ?? undefined} getRowId={(s) => s.id} loading={list.isPending} fetching={list.isFetching} error={list.isError}
        onRetry={() => void list.refetch()} caption={t('billing.catalog.tabServices')}
        emptyTitle={filtered ? t('uiCommon.emptyTitle') : t('billing.catalog.empty')}
        emptyDescription={filtered ? t('uiCommon.emptyFiltered') : t(isAdmin ? 'uiBilling.catalog.emptyAdmin' : 'uiBilling.catalog.emptyStaff')}
        emptyAction={filtered
          ? <Button variant="outlined" size="small" onClick={() => { setSearch(''); f.clear(); }}>{t('uiCommon.clearFilters')}</Button>
          : isAdmin ? <Button variant="contained" size="small" startIcon={<AddOutlined />} disabled={!canWrite} onClick={() => setCreating(true)}>{t('billing.catalog.add')}</Button> : undefined}
        onRowClick={canWrite ? (s) => setEditing(s) : undefined}
        footer={list.data ? <Pager pageNumber={list.data.pageNumber} totalPages={list.data.totalPages} totalCount={list.data.totalCount} onChange={setPage} /> : undefined} />

      {creating && (
        <CreateServiceDialog doctors={doctors.options.map((d) => ({ id: d.userId, label: d.name }))} departments={departments.options}
          lookupFailed={doctors.isError || departments.isError} onClose={() => setCreating(false)} />
      )}
      {editing && (
        <EditServiceDialog service={editing} qualifiers={qualifier(editing)} onClose={() => setEditing(null)} />
      )}
    </Section>
  );
}

function CreateServiceDialog({ doctors, departments, lookupFailed, onClose }: {
  doctors: Option[]; departments: Option[]; lookupFailed: boolean; onClose: () => void;
}) {
  const { t } = useTranslation();
  // Stable client id: a retry after a lost response answers 409 instead of creating a twin.
  const [id] = useState(() => crypto.randomUUID());
  const [serviceType, setServiceType] = useState<ChargeableServiceType | ''>('');
  const [code, setCode] = useState('');
  const [name, setName] = useState('');
  const [nameAr, setNameAr] = useState('');
  const [unit, setUnit] = useState<BillingUnit | ''>('');
  const [taxCategory, setTaxCategory] = useState('');
  const [doctorUserId, setDoctorUserId] = useState('');
  const [departmentId, setDepartmentId] = useState('');

  const trimmedCode = code.trim();
  const codeOk = SERVICE_CODE_PATTERN.test(trimmedCode);
  const isExam = serviceType === OUTPATIENT_EXAM;
  const valid = Boolean(serviceType) && codeOk && Boolean(name.trim()) && Boolean(unit);

  const create = useApiMutation({
    mutationFn: () => billingApi.createService({
      id,
      serviceType: serviceType as ChargeableServiceType,
      code: trimmedCode.toUpperCase(),
      name: name.trim(),
      nameAr: nameAr.trim() || null,
      unit: unit as BillingUnit,
      taxCategory: taxCategory.trim() || null,
      doctorUserId: isExam && doctorUserId ? doctorUserId : null,
      departmentId: isExam && departmentId ? departmentId : null,
    }),
    invalidate: [billingKeys.all], errorCodes: BILLING_ERRORS, success: 'billing.catalog.created', onSuccess: onClose,
  });

  const changeType = (v: ChargeableServiceType | '') => {
    setServiceType(v);
    if (v !== OUTPATIENT_EXAM) { setDoctorUserId(''); setDepartmentId(''); }
  };

  return (
    <Dialog open onClose={() => !create.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('billing.catalog.add')} onClose={() => !create.isPending && onClose()} />
      <DialogContent>
        <Grid container spacing={2} sx={{ pt: 1 }}>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select required fullWidth label={t('billing.catalog.serviceType')} value={serviceType} onChange={(e) => changeType(e.target.value as ChargeableServiceType | '')}>
              {SERVICE_TYPES.map((st) => <MenuItem key={st} value={st}>{t(`billing.serviceType.${st}`)}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField required fullWidth label={t('billing.common.code')} value={code} onChange={(e) => setCode(e.target.value.slice(0, 50))}
              error={trimmedCode !== '' && !codeOk}
              helperText={trimmedCode !== '' && codeOk
                ? <span>{t('billing.catalog.codePreview')} <Code strong>{trimmedCode.toUpperCase()}</Code></span>
                : t('billing.catalog.codeHint')}
              slotProps={{ htmlInput: { dir: 'ltr', maxLength: 50, autoCapitalize: 'characters', spellCheck: false } }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField required fullWidth label={t('billing.common.name')} value={name} onChange={(e) => setName(e.target.value.slice(0, MAX_NAME))}
              slotProps={{ htmlInput: { dir: 'auto' } }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField fullWidth label={t('billing.catalog.nameAr')} value={nameAr} onChange={(e) => setNameAr(e.target.value.slice(0, MAX_NAME))}
              slotProps={{ htmlInput: { dir: 'rtl' } }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select required fullWidth label={t('billing.catalog.unit')} value={unit} onChange={(e) => setUnit(e.target.value as BillingUnit | '')}>
              {BILLING_UNITS.map((u) => <MenuItem key={u} value={u}>{t(`billing.unit.${u}`)}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField fullWidth label={t('billing.catalog.taxCategory')} value={taxCategory} onChange={(e) => setTaxCategory(e.target.value.slice(0, MAX_TAX_CATEGORY))}
              slotProps={{ htmlInput: { dir: 'auto' } }} />
          </Grid>
          {isExam && (
            <>
              <Grid size={{ xs: 12 }}>
                <Typography sx={{ fontSize: 13.5, color: 'text.secondary' }}>{t('billing.catalog.qualifiersHint')}</Typography>
                {lookupFailed && <Alert severity="warning" sx={{ mt: 1 }}>{t('billing.catalog.lookupFailed')}</Alert>}
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField select fullWidth label={t('billing.catalog.doctor')} value={doctorUserId} onChange={(e) => setDoctorUserId(e.target.value)}>
                  <MenuItem value="">{t('billing.catalog.anyDoctor')}</MenuItem>
                  {doctors.map((d) => <MenuItem key={d.id} value={d.id}>{d.label}</MenuItem>)}
                </TextField>
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField select fullWidth label={t('billing.catalog.department')} value={departmentId} onChange={(e) => setDepartmentId(e.target.value)}>
                  <MenuItem value="">{t('billing.catalog.anyDepartment')}</MenuItem>
                  {departments.map((d) => <MenuItem key={d.id} value={d.id}>{d.label}</MenuItem>)}
                </TextField>
              </Grid>
            </>
          )}
          <Grid size={{ xs: 12 }}>
            <Typography sx={{ fontSize: 12.5, color: 'text.secondary' }}>{t('billing.catalog.immutableHint')}</Typography>
          </Grid>
        </Grid>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={create.isPending}>{t('billing.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || create.isPending} onClick={() => create.mutate()}>{t('billing.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

function EditServiceDialog({ service, qualifiers, onClose }: { service: BillableServiceResponse; qualifiers: string[]; onClose: () => void }) {
  const { t } = useTranslation();
  const [name, setName] = useState(service.name);
  const [nameAr, setNameAr] = useState(service.nameAr ?? '');
  const [unit, setUnit] = useState<BillingUnit>(service.unit);
  const [taxCategory, setTaxCategory] = useState(service.taxCategory ?? '');
  const [isActive, setIsActive] = useState(service.isActive);

  const changed = name.trim() !== service.name || (nameAr.trim() || null) !== service.nameAr || unit !== service.unit
    || (taxCategory.trim() || null) !== service.taxCategory || isActive !== service.isActive;

  // PUT is a full replace of the mutable fields: omitting nameAr/taxCategory clears them, so always send both.
  const save = useApiMutation({
    mutationFn: () => billingApi.updateService(service.id, {
      name: name.trim(), nameAr: nameAr.trim() || null, unit, taxCategory: taxCategory.trim() || null, isActive,
    }),
    invalidate: [billingKeys.all], errorCodes: BILLING_ERRORS, success: 'billing.catalog.saved', onSuccess: onClose,
  });

  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('billing.catalog.editTitle')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Grid container spacing={2} sx={{ pt: 1 }}>
          <Grid size={{ xs: 12 }}>
            <FactList items={[
              { label: t('billing.common.code'), value: <Code strong>{service.code}</Code> },
              { label: t('billing.catalog.serviceType'), value: t(`billing.serviceType.${service.serviceType}`, { defaultValue: service.serviceType }) },
              ...(service.serviceType === OUTPATIENT_EXAM ? [{
                label: t('billing.catalog.qualifier'),
                value: qualifiers.length === 0 ? `${t('billing.catalog.anyDoctor')} · ${t('billing.catalog.anyDepartment')}` : <span dir="auto">{qualifiers.join(' · ')}</span>,
              }] : []),
            ]} />
          </Grid>
          <Grid size={{ xs: 12 }}>
            <Typography sx={{ fontSize: 12.5, color: 'text.secondary' }}>{t('billing.catalog.immutableHint')}</Typography>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField required fullWidth label={t('billing.common.name')} value={name} onChange={(e) => setName(e.target.value.slice(0, MAX_NAME))}
              slotProps={{ htmlInput: { dir: 'auto' } }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField fullWidth label={t('billing.catalog.nameAr')} value={nameAr} onChange={(e) => setNameAr(e.target.value.slice(0, MAX_NAME))}
              slotProps={{ htmlInput: { dir: 'rtl' } }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select required fullWidth label={t('billing.catalog.unit')} value={unit} onChange={(e) => setUnit(e.target.value as BillingUnit)}>
              {BILLING_UNITS.map((u) => <MenuItem key={u} value={u}>{t(`billing.unit.${u}`)}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField fullWidth label={t('billing.catalog.taxCategory')} value={taxCategory} onChange={(e) => setTaxCategory(e.target.value.slice(0, MAX_TAX_CATEGORY))}
              slotProps={{ htmlInput: { dir: 'auto' } }} />
          </Grid>
          <Grid size={{ xs: 12 }}>
            <FormControlLabel control={<Switch checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />} label={t('billing.catalog.isActive')} />
          </Grid>
        </Grid>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={save.isPending}>{t('billing.common.cancel')}</Button>
        <Button variant="contained" disabled={!name.trim() || !changed || save.isPending} onClick={() => save.mutate()}>{t('billing.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

/* ------------------------------------------------------------------ */
/* Payers                                                              */
/* ------------------------------------------------------------------ */

function PayersTab({ isAdmin, readOnly }: { isAdmin: boolean; readOnly: boolean }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const f = useUrlFilters({ active: false as boolean }, { resetOnChange: ['page'] });
  const [page, setPage] = useUrlPage();
  const [creating, setCreating] = useState(false);
  const [editing, setEditing] = useState<PayerResponse | null>(null);
  const query = { pageNumber: page, pageSize: 20, activeOnly: f.filters.active || undefined };
  const list = useQuery({ queryKey: billingKeys.payers(query), queryFn: () => billingApi.listPayers(query), placeholderData: keepPreviousData });
  useClampPage(page, list.data?.totalPages, setPage);
  const canWrite = isAdmin && !readOnly;

  const cols: Column<PayerResponse>[] = [
    { id: 'name', header: t('billing.common.name'), render: (p) => <Box component="span" dir="auto" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{p.name}</Box> },
    { id: 'type', header: t('billing.payers.payerType'), render: (p) => t(`billing.payerType.${p.payerType}`, { defaultValue: p.payerType }) },
    {
      id: 'status', header: t('billing.common.status'),
      render: (p) => <StatusBadge tone={p.isActive ? 'success' : 'neutral'} indicator={p.isActive ? 'dot' : 'ring'} label={t(p.isActive ? 'billing.common.active' : 'billing.common.inactive')} />,
    },
    { id: 'updated', header: t('billing.payers.updatedAt'), numeric: true, nowrap: true, render: (p) => formatDateTime(p.updatedAt, language) },
  ];
  if (isAdmin) {
    cols.push({
      id: 'act', header: t('uiBilling.actions'), align: 'end',
      render: (p) => (
        <Button size="small" startIcon={<EditOutlined />} disabled={!canWrite} aria-label={t('uiBilling.catalog.editPayer', { name: p.name })}
          onClick={(e) => { e.stopPropagation(); setEditing(p); }} onKeyDown={(e) => e.stopPropagation()}>
          {t('billing.common.edit')}
        </Button>
      ),
    });
  }

  const filtered = f.activeCount > 0;
  return (
    <Section
      id="catalog-payers"
      title={t('billing.catalog.tabPayers')}
      note={list.data ? t('uiBilling.catalog.payerCount', { count: list.data.totalCount }) : undefined}
      actions={isAdmin ? (
        <Button variant="contained" startIcon={<AddOutlined />} disabled={!canWrite} onClick={() => setCreating(true)}>
          {t('billing.payers.add')}
        </Button>
      ) : undefined}
    >
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }} onClear={f.clear} canClear={filtered}>
        <FilterChip label={t('billing.payers.activeOnly')} indicator="dot" tone="success" selected={f.filters.active}
          onClick={() => f.setFilter('active', !f.filters.active)} />
      </FilterBar>
      <DataTable columns={cols} rows={list.data?.items ?? undefined} getRowId={(p) => p.id} loading={list.isPending} fetching={list.isFetching} error={list.isError}
        onRetry={() => void list.refetch()} caption={t('billing.catalog.tabPayers')}
        emptyTitle={filtered ? t('uiCommon.emptyTitle') : t('billing.payers.empty')}
        emptyDescription={filtered ? t('uiCommon.emptyFiltered') : t(isAdmin ? 'uiBilling.payers.emptyAdmin' : 'uiBilling.payers.emptyStaff')}
        emptyAction={filtered
          ? <Button variant="outlined" size="small" onClick={f.clear}>{t('uiCommon.clearFilters')}</Button>
          : isAdmin ? <Button variant="contained" size="small" startIcon={<AddOutlined />} disabled={!canWrite} onClick={() => setCreating(true)}>{t('billing.payers.add')}</Button> : undefined}
        onRowClick={canWrite ? (p) => setEditing(p) : undefined}
        footer={list.data ? <Pager pageNumber={list.data.pageNumber} totalPages={list.data.totalPages} totalCount={list.data.totalCount} onChange={setPage} /> : undefined} />

      {creating && <PayerDialog payer={null} onClose={() => setCreating(false)} />}
      {editing && <PayerDialog payer={editing} onClose={() => setEditing(null)} />}
    </Section>
  );
}

function PayerDialog({ payer, onClose }: { payer: PayerResponse | null; onClose: () => void }) {
  const { t } = useTranslation();
  const [name, setName] = useState(payer?.name ?? '');
  const [payerType, setPayerType] = useState<PayerType | ''>(payer?.payerType ?? '');
  const [isActive, setIsActive] = useState(payer?.isActive ?? true);
  // Stable client id for a create: a retry after a lost response answers 409 instead of creating a twin.
  const [newId] = useState(() => crypto.randomUUID());

  const save = useApiMutation<void, PayerResponse>({
    mutationFn: () => (payer
      ? billingApi.updatePayer(payer.id, { name: name.trim(), payerType: payerType as PayerType, isActive })
      : createPayerWithId(newId, { name: name.trim(), payerType: payerType as PayerType })),
    invalidate: [billingKeys.all], errorCodes: BILLING_ERRORS, success: payer ? 'billing.payers.saved' : 'billing.payers.created', onSuccess: onClose,
  });
  const changed = !payer || name.trim() !== payer.name || payerType !== payer.payerType || isActive !== payer.isActive;

  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={payer ? t('billing.payers.editTitle') : t('billing.payers.add')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField required label={t('billing.common.name')} value={name} onChange={(e) => setName(e.target.value.slice(0, MAX_NAME))}
            slotProps={{ htmlInput: { dir: 'auto' } }} />
          <TextField select required label={t('billing.payers.payerType')} value={payerType} onChange={(e) => setPayerType(e.target.value as PayerType | '')}>
            {PAYER_TYPES.map((p) => <MenuItem key={p} value={p}>{t(`billing.payerType.${p}`)}</MenuItem>)}
          </TextField>
          {payer && (
            <FormControlLabel control={<Switch checked={isActive} onChange={(e) => setIsActive(e.target.checked)} />} label={t('billing.payers.isActive')} />
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={save.isPending}>{t('billing.common.cancel')}</Button>
        <Button variant="contained" disabled={!name.trim() || !payerType || !changed || save.isPending} onClick={() => save.mutate()}>{t('billing.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}
