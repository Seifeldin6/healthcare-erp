import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useMemo, useState } from 'react';
import {
  Alert, Box, Button, Dialog, DialogActions, DialogContent, FormControlLabel, Grid, MenuItem, Stack, Switch,
  TextField, Typography,
} from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import PriceCheckOutlined from '@mui/icons-material/PriceCheckOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router-dom';
import { ApiError } from '@/shared/api/errors';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Pager } from '@/shared/components/Pager';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { LoadingState } from '@/shared/components/LoadingState';
import { FilterBar } from '@/shared/components/FilterBar';
import { FilterChip } from '@/shared/components/FilterChip';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { readoutSx, tokens } from '@/shared/theme/theme';
import { formatMoney, shortId } from '@/shared/utils/format';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useBranches } from '@/features/session/hooks/useBranches';
import { useDoctorOptions } from '@/features/inpatient/hooks/useInpatientContext';
import { BILLING_ERRORS } from '@/shared/i18n/locales/modules/billing';
import {
  billingApi, billingKeys, SERVICE_CODE_PATTERN, SERVICE_TYPES,
  type ChargeableServiceType, type PayerResponse, type PriceListKind, type PriceListResponse, type PriceListStatus, type PriceQuoteQuery,
} from '../api/billingApi';
import { Code, useAllPayers, useDepartmentOptions, useUrlPage } from '../components/billingUi';

const DETAIL_PATH = '/app/billing/price-lists';
const NAME_MAX = 256;
const KINDS: readonly PriceListKind[] = ['SelfPay', 'Payer'];
const STATUSES: readonly PriceListStatus[] = ['Active', 'Archived'];

/**
 * Price lists (Accounting): self-pay and payer lists of the tenant or one
 * branch. Reads are TenantStaff; creating lists is TenantAdmin only and is
 * refused while the HospitalBookings subscription is read-only.
 */
export function PriceListsPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { role, isReadOnly } = useAccess();
  const isAdmin = role === 'TenantAdmin';
  const readOnly = isReadOnly?.('hospitalBookings') ?? false;
  const branches = useBranches();
  const payers = useAllPayers();
  const f = useUrlFilters({ kind: '', status: 'Active', payer: '', branch: '' }, { resetOnChange: ['page'] });
  const [page, setPage] = useUrlPage();
  const [creating, setCreating] = useState(false);
  const [quoting, setQuoting] = useState(false);

  const kind = KINDS.includes(f.filters.kind as PriceListKind) ? (f.filters.kind as PriceListKind) : undefined;
  const status = STATUSES.includes(f.filters.status as PriceListStatus) ? (f.filters.status as PriceListStatus) : undefined;
  const query = {
    pageNumber: page, pageSize: 20, kind, status,
    payerId: f.filters.payer || undefined, branchId: f.filters.branch || undefined,
  };
  const q = useQuery({ queryKey: billingKeys.priceLists(query), queryFn: () => billingApi.listPriceLists(query), placeholderData: keepPreviousData });

  const payerName = useMemo(() => new Map((payers.data ?? []).map((p) => [p.id, p.name])), [payers.data]);
  const branchName = useMemo(() => new Map((branches.data ?? []).map((b) => [b.id, b.name])), [branches.data]);
  const branchLabel = (id: string | null) => (id ? branchName.get(id) ?? shortId(id) : t('billing.priceLists.allBranches'));

  const cols: Column<PriceListResponse>[] = [
    {
      id: 'name', header: t('billing.common.name'),
      render: (l) => (
        <Box component="span" dir="auto" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{l.name}</Box>
      ),
    },
    { id: 'kind', header: t('billing.priceLists.kind'), nowrap: true, render: (l) => t(`billing.kind.${l.kind}`) },
    { id: 'payer', header: t('billing.priceLists.payer'), render: (l) => (l.payerId ? <span dir="auto">{payerName.get(l.payerId) ?? shortId(l.payerId)}</span> : '—') },
    { id: 'branch', header: t('billing.priceLists.branch'), render: (l) => <span dir="auto">{branchLabel(l.branchId)}</span> },
    { id: 'currency', header: t('billing.priceLists.currency'), nowrap: true, render: (l) => <Code>{l.currency}</Code> },
    {
      id: 'default', header: t('billing.priceLists.default'),
      render: (l) => (l.isDefault ? <StatusBadge tone="info" indicator="diamond" label={t('billing.priceLists.default')} /> : '—'),
    },
    {
      id: 'status', header: t('billing.common.status'),
      render: (l) => (
        <StatusBadge tone={l.status === 'Active' ? 'success' : 'neutral'} indicator={l.status === 'Active' ? 'dot' : 'ring'} label={t(`billing.listStatus.${l.status}`)} />
      ),
    },
  ];

  const filtered = f.activeCount > 0;
  return (
    <Box>
      <PageHeader title={t('billing.priceLists.title')} subtitle={t('billing.priceLists.subtitle')}
        actions={(
          <>
            <Button variant="outlined" startIcon={<PriceCheckOutlined />} onClick={() => setQuoting(true)}>{t('billing.priceLists.quote.open')}</Button>
            {isAdmin && (
              <Button variant="contained" startIcon={<AddOutlined />} disabled={readOnly} onClick={() => setCreating(true)}>{t('billing.priceLists.create')}</Button>
            )}
          </>
        )} />
      {isAdmin && readOnly && <Alert severity="warning" sx={{ mb: 2 }}>{t('billing.priceLists.readOnly')}</Alert>}

      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'flex-start' }} onClear={f.clear} canClear={filtered}>
        <Stack direction="row" role="group" aria-label={t('billing.priceLists.kind')} sx={{ gap: 1, flexWrap: 'wrap' }}>
          <FilterChip label={t('billing.common.all')} selected={!kind} onClick={() => f.setFilter('kind', '')} />
          {KINDS.map((k) => <FilterChip key={k} label={t(`billing.kind.${k}`)} selected={kind === k} onClick={() => f.setFilter('kind', k)} />)}
        </Stack>
        <Stack direction="row" role="group" aria-label={t('billing.common.status')} sx={{ gap: 1, flexWrap: 'wrap' }}>
          <FilterChip label={t('billing.listStatus.Active')} indicator="dot" tone="success" selected={status === 'Active'} onClick={() => f.setFilter('status', 'Active')} />
          <FilterChip label={t('billing.listStatus.Archived')} indicator="ring" tone="neutral" selected={status === 'Archived'} onClick={() => f.setFilter('status', 'Archived')} />
          <FilterChip label={t('billing.common.all')} selected={!status} onClick={() => f.setFilter('status', '')} />
        </Stack>
        <TextField select size="small" name="payer" label={t('billing.priceLists.payer')} value={payerName.has(f.filters.payer) ? f.filters.payer : ''} sx={{ minWidth: 200 }}
          onChange={(e) => f.setFilter('payer', e.target.value)} error={payers.isError}
          helperText={payers.isError ? t('uiBilling.payersFailed') : undefined}>
          <MenuItem value="">{t('billing.common.all')}</MenuItem>
          {(payers.data ?? []).map((p) => <MenuItem key={p.id} value={p.id} dir="auto">{p.name}</MenuItem>)}
        </TextField>
        <TextField select size="small" name="branch" label={t('billing.priceLists.branch')} value={branchName.has(f.filters.branch) ? f.filters.branch : ''} sx={{ minWidth: 200 }}
          onChange={(e) => f.setFilter('branch', e.target.value)}>
          <MenuItem value="">{t('billing.common.all')}</MenuItem>
          {(branches.data ?? []).map((b) => <MenuItem key={b.id} value={b.id}>{b.name}</MenuItem>)}
        </TextField>
      </FilterBar>
      <Typography component="p" sx={{ fontSize: 12.5, color: 'text.secondary', mt: -1, mb: 1.5 }}>
        {f.filters.branch ? t('billing.priceLists.branchFilterHint') : t('billing.priceLists.defaultHint')}
      </Typography>

      <DataTable columns={cols} rows={q.data?.items ?? undefined} getRowId={(l) => l.id} loading={q.isPending} fetching={q.isFetching} error={q.isError}
        onRetry={() => void q.refetch()} caption={t('billing.priceLists.title')} onRowClick={(l) => void navigate(`${DETAIL_PATH}/${l.id}`)}
        emptyTitle={filtered ? t('uiCommon.emptyTitle') : t('billing.priceLists.empty')}
        emptyDescription={filtered ? t('uiCommon.emptyFiltered') : t(isAdmin ? 'uiBilling.lists.emptyAdmin' : 'uiBilling.lists.emptyStaff')}
        emptyAction={filtered
          ? <Button variant="outlined" size="small" onClick={f.clear}>{t('uiCommon.clearFilters')}</Button>
          : isAdmin ? <Button variant="contained" size="small" startIcon={<AddOutlined />} disabled={readOnly} onClick={() => setCreating(true)}>{t('billing.priceLists.create')}</Button> : undefined}
        footer={q.data ? <Pager pageNumber={q.data.pageNumber} totalPages={q.data.totalPages} totalCount={q.data.totalCount} onChange={setPage} /> : undefined} />

      {creating && (
        <CreateDialog payers={(payers.data ?? []).filter((p) => p.isActive)} payersLoading={payers.isPending} payersError={payers.isError} branches={branches.data ?? []}
          onClose={() => setCreating(false)} onCreated={(l) => { setCreating(false); void navigate(`${DETAIL_PATH}/${l.id}`); }} />
      )}
      {quoting && (
        <QuoteDialog payers={(payers.data ?? []).filter((p) => p.isActive)} branches={branches.data ?? []}
          onOpenList={(id) => { setQuoting(false); void navigate(`${DETAIL_PATH}/${id}`); }} onClose={() => setQuoting(false)} />
      )}
    </Box>
  );
}

function CreateDialog({ payers, payersLoading, payersError, branches, onClose, onCreated }: {
  payers: PayerResponse[]; payersLoading: boolean; payersError: boolean; branches: { id: string; name: string }[];
  onClose: () => void; onCreated: (l: PriceListResponse) => void;
}) {
  const { t } = useTranslation();
  const [name, setName] = useState('');
  const [kind, setKind] = useState<PriceListKind>('SelfPay');
  const [payerId, setPayerId] = useState('');
  const [branchId, setBranchId] = useState('');
  const [isDefault, setIsDefault] = useState(false);
  const create = useApiMutation({
    mutationFn: () => billingApi.createPriceList({
      name: name.trim(), kind, payerId: kind === 'Payer' ? payerId : null, branchId: branchId || null, isDefault,
    }),
    // A new default list clears the previous default of its scope, so every cached list detail may be stale.
    invalidate: [['billing', 'price-lists'], ['billing', 'price-list'], ['billing', 'quote']], errorCodes: BILLING_ERRORS, success: 'billing.priceLists.created', onSuccess: onCreated,
  });
  const valid = name.trim().length > 0 && (kind === 'SelfPay' || Boolean(payerId));
  return (
    <Dialog open onClose={() => !create.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('billing.priceLists.create')} onClose={() => !create.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField required name="name" autoComplete="off" label={t('billing.common.name')} value={name} onChange={(e) => setName(e.target.value.slice(0, NAME_MAX))} slotProps={{ htmlInput: { dir: 'auto' } }} />
          <TextField select required label={t('billing.priceLists.kind')} value={kind}
            onChange={(e) => { setKind(e.target.value as PriceListKind); setPayerId(''); }} helperText={t(`billing.priceLists.kindHint.${kind}`)}>
            <MenuItem value="SelfPay">{t('billing.kind.SelfPay')}</MenuItem>
            <MenuItem value="Payer">{t('billing.kind.Payer')}</MenuItem>
          </TextField>
          {kind === 'Payer' && (
            <TextField select required label={t('billing.priceLists.payer')} value={payerId} onChange={(e) => setPayerId(e.target.value)}
              disabled={payersLoading || payersError}
              helperText={payersError ? t('uiBilling.payersFailed') : !payersLoading && payers.length === 0 ? t('billing.priceLists.noActivePayers') : undefined}
              error={payersError || (!payersLoading && payers.length === 0)}>
              {payers.map((p) => <MenuItem key={p.id} value={p.id} dir="auto">{p.name} ({t(`billing.payerType.${p.payerType}`)})</MenuItem>)}
            </TextField>
          )}
          <TextField select label={t('billing.priceLists.branch')} value={branchId} onChange={(e) => setBranchId(e.target.value)} helperText={t('billing.priceLists.branchHint')}>
            <MenuItem value="">{t('billing.priceLists.allBranches')}</MenuItem>
            {branches.map((b) => <MenuItem key={b.id} value={b.id}>{b.name}</MenuItem>)}
          </TextField>
          <Box>
            <FormControlLabel control={<Switch checked={isDefault} onChange={(e) => setIsDefault(e.target.checked)} />} label={t('billing.priceLists.makeDefaultOnCreate')} />
            <Typography component="p" sx={{ fontSize: 12.5, color: 'text.secondary' }}>{t('billing.priceLists.makeDefaultHint')}</Typography>
          </Box>
          <Typography sx={{ fontSize: 12.5, color: 'text.secondary' }}>{t('billing.priceLists.currencyHint')}</Typography>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="outlined" onClick={onClose} disabled={create.isPending}>{t('billing.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || create.isPending} onClick={() => create.mutate()}>{t('billing.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}

/** "Which price would be charged now?" — GET /billing/price-quote, with the resolution order explained. */
function QuoteDialog({ payers, branches, onOpenList, onClose }: {
  payers: PayerResponse[]; branches: { id: string; name: string }[]; onOpenList: (id: string) => void; onClose: () => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const doctors = useDoctorOptions();
  const departments = useDepartmentOptions();
  const [serviceType, setServiceType] = useState<ChargeableServiceType | ''>('');
  const [code, setCode] = useState('');
  const [branchId, setBranchId] = useState('');
  const [doctorUserId, setDoctorUserId] = useState('');
  const [departmentId, setDepartmentId] = useState('');
  const [payerId, setPayerId] = useState('');
  const [submitted, setSubmitted] = useState<PriceQuoteQuery | null>(null);

  const codeTrim = code.trim();
  const codeOk = codeTrim === '' || SERVICE_CODE_PATTERN.test(codeTrim);
  const quote = useQuery({
    queryKey: billingKeys.quote(submitted ?? {}),
    queryFn: () => billingApi.quote(submitted as PriceQuoteQuery),
    enabled: submitted !== null,
    retry: false,
  });
  const listQ = useQuery({
    queryKey: billingKeys.priceList(quote.data?.priceListId ?? ''),
    queryFn: () => billingApi.getPriceList(quote.data!.priceListId),
    enabled: Boolean(quote.data?.priceListId),
  });
  const notSet = quote.error instanceof ApiError && quote.error.code === 'PRICE_NOT_SET';

  const run = () => {
    if (!serviceType) return;
    const next: PriceQuoteQuery = {
      serviceType,
      code: codeTrim ? codeTrim.toUpperCase() : undefined,
      branchId: branchId || undefined,
      // The backend ignores the doctor and department qualifiers when a code is given (the code names one service).
      doctorUserId: !codeTrim && doctorUserId ? doctorUserId : undefined,
      departmentId: !codeTrim && departmentId ? departmentId : undefined,
      payerId: payerId || undefined,
    };
    // Same question again: ask the server again (prices may have changed since).
    if (submitted && JSON.stringify(submitted) === JSON.stringify(next)) void quote.refetch();
    else setSubmitted(next);
  };

  return (
    <Dialog open onClose={onClose} fullWidth maxWidth="md">
      <FormDialogHeader title={t('billing.priceLists.quote.title')} onClose={onClose} />
      <DialogContent>
        <Typography sx={{ fontSize: 13.5, color: 'text.secondary', mb: 2 }}>{t('billing.priceLists.quote.intro')}</Typography>
        <Grid container spacing={2}>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select fullWidth required label={t('billing.priceLists.serviceType')} value={serviceType}
              onChange={(e) => setServiceType(e.target.value as ChargeableServiceType)}>
              {SERVICE_TYPES.map((s) => <MenuItem key={s} value={s}>{t(`billing.serviceType.${s}`)}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField fullWidth name="code" autoComplete="off" label={t('billing.common.code')} value={code} onChange={(e) => setCode(e.target.value.slice(0, 50))}
              error={!codeOk} helperText={codeOk ? t('billing.priceLists.quote.codeHint') : t('billing.priceLists.quote.codeInvalid')}
              slotProps={{ htmlInput: { dir: 'ltr', spellCheck: false, autoCapitalize: 'characters', style: { textTransform: 'uppercase' } } }} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select fullWidth label={t('billing.priceLists.branch')} value={branchId} onChange={(e) => setBranchId(e.target.value)}
              helperText={t('billing.priceLists.quote.branchHint')}>
              <MenuItem value="">{t('billing.priceLists.quote.noBranch')}</MenuItem>
              {branches.map((b) => <MenuItem key={b.id} value={b.id}>{b.name}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select fullWidth label={t('billing.priceLists.payer')} value={payerId} onChange={(e) => setPayerId(e.target.value)}>
              <MenuItem value="">{t('billing.priceLists.quote.selfPay')}</MenuItem>
              {payers.map((p) => <MenuItem key={p.id} value={p.id} dir="auto">{p.name}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select fullWidth label={t('billing.priceLists.quote.doctor')} value={codeTrim ? '' : doctorUserId} disabled={Boolean(codeTrim)}
              onChange={(e) => setDoctorUserId(e.target.value)} helperText={codeTrim ? t('billing.priceLists.quote.doctorIgnored') : undefined}>
              <MenuItem value="">{t('billing.priceLists.quote.anyDoctor')}</MenuItem>
              {doctors.options.map((d) => <MenuItem key={d.userId} value={d.userId} dir="auto">{d.name}</MenuItem>)}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField select fullWidth label={t('billing.catalog.department')} value={codeTrim ? '' : departmentId} disabled={Boolean(codeTrim)}
              onChange={(e) => setDepartmentId(e.target.value)}
              error={!codeTrim && departments.isError}
              helperText={codeTrim ? t('uiBilling.quote.departmentIgnored') : departments.isError ? t('uiBilling.quote.departmentsFailed') : t('uiBilling.quote.departmentHint')}>
              <MenuItem value="">{t('billing.catalog.anyDepartment')}</MenuItem>
              {departments.options.map((d) => <MenuItem key={d.id} value={d.id} dir="auto">{d.label}</MenuItem>)}
            </TextField>
          </Grid>
        </Grid>

        <Box component="section" aria-live="polite" sx={{ mt: 2.5, pt: 2, borderTop: 1, borderColor: 'divider' }}>
          {submitted === null ? (
            <Typography sx={{ fontSize: 13.5, color: 'text.secondary' }}>{t('billing.priceLists.quote.order')}</Typography>
          ) : quote.isPending ? <LoadingState minHeight={120} /> : quote.isError ? (
            notSet ? (
              <Alert severity="warning">
                <Box sx={{ fontWeight: 600 }}>{t('billing.errors.PRICE_NOT_SET')}</Box>
                <Box>{t('billing.priceLists.quote.notSetHint')}</Box>
              </Alert>
            ) : <Alert severity="error">{apiErrorMessage(quote.error, t, BILLING_ERRORS)}</Alert>
          ) : (
            <Box>
              <Box
                sx={{
                  display: 'flex', flexDirection: { xs: 'column', sm: 'row' }, gap: 2, justifyContent: 'space-between', alignItems: { sm: 'flex-end' },
                  border: 1, borderColor: 'surface.frame', borderRadius: tokens.radius, px: 2, py: 1.5,
                }}
              >
                <Box sx={{ minWidth: 0 }}>
                  <Typography sx={{ fontSize: 12.5, color: 'text.secondary' }}>
                    <Code>{quote.data.code}</Code> · {t(`billing.serviceType.${quote.data.serviceType}`)} · {t(`billing.unit.${quote.data.unit}`)}
                  </Typography>
                  <Typography dir="auto" sx={{ fontSize: 16, fontWeight: 600, overflowWrap: 'anywhere' }}>{quote.data.name}</Typography>
                </Box>
                <Box component="span" dir="ltr" sx={{ ...readoutSx, fontSize: tokens.readoutSize.lg, whiteSpace: 'nowrap' }}>
                  {formatMoney(quote.data.unitPrice, quote.data.currency, language)}
                </Box>
              </Box>
              <Typography sx={{ fontSize: 13.5, mt: 1.5 }}>
                {t('billing.priceLists.quote.answeredBy')}{' '}
                <Box component="span" dir="auto" sx={{ fontWeight: 600 }}>
                  {listQ.data?.priceList.name ?? (listQ.isError ? shortId(quote.data.priceListId) : '…')}
                </Box>
                {' — '}
                {t(quote.data.isPayerPrice ? 'billing.priceLists.quote.payerPrice' : 'billing.priceLists.quote.selfPayPrice')}
                {listQ.data && ` · ${listQ.data.priceList.branchId
                  ? branches.find((b) => b.id === listQ.data.priceList.branchId)?.name ?? shortId(listQ.data.priceList.branchId)
                  : t('billing.priceLists.allBranches')}`}
              </Typography>
              {submitted?.payerId && !quote.data.isPayerPrice && (
                <Alert severity="info" sx={{ mt: 1.5 }}>{t('billing.priceLists.quote.fellBackToSelfPay')}</Alert>
              )}
              <Typography component="p" sx={{ fontSize: 12.5, color: 'text.secondary', mt: 1.5 }}>{t('billing.priceLists.quote.order')}</Typography>
            </Box>
          )}
        </Box>
      </DialogContent>
      <DialogActions>
        {quote.data && <Button onClick={() => onOpenList(quote.data.priceListId)}>{t('billing.priceLists.quote.openList')}</Button>}
        <Button variant="outlined" onClick={onClose}>{t('billing.common.close')}</Button>
        <Button variant="contained" disabled={!serviceType || !codeOk || (submitted !== null && quote.isFetching)} onClick={run}>{t('billing.priceLists.quote.run')}</Button>
      </DialogActions>
    </Dialog>
  );
}
