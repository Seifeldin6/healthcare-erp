import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState, type ReactNode } from 'react';
import {
  Alert, Box, Button, CircularProgress, Dialog, DialogActions, DialogContent, IconButton, MenuItem, Stack, TextField,
  Tooltip, Typography,
} from '@mui/material';
import AddCardOutlined from '@mui/icons-material/AddCardOutlined';
import EditOutlined from '@mui/icons-material/EditOutlined';
import LocalPrintshopOutlined from '@mui/icons-material/LocalPrintshopOutlined';
import PictureAsPdfOutlined from '@mui/icons-material/PictureAsPdfOutlined';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { PageHeader } from '@/shared/components/PageHeader';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { ltrIsolateSx, numericSx, tokens } from '@/shared/theme/theme';
import type { IndicatorShape } from '@/shared/components/StatusBadge';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { Pager } from '@/shared/components/Pager';
import { PrintableDocumentDialog } from '@/shared/components/PrintableDocumentView';
import { useToast } from '@/shared/components/toastContext';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { apiErrorMessage, fieldErrors } from '@/shared/api/errorMessage';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate, formatDateTime, formatMoney } from '@/shared/utils/format';
import { saveBlob } from '@/features/reports/api/reportsApi';
import { PAYOUT_SELF_ERRORS } from '@/shared/i18n/locales/modules/payoutSelf';
import { SectionCard } from '../components/detailUi';
import {
  earningsApi,
  earningsKeys,
  PAYOUT_ACCOUNT_LIMITS,
  PAYOUT_METHODS,
  validatePayoutAccount,
  type LedgerEntryResponse,
  type PayoutAccountField,
  type PayoutAccountResponse,
  type PayoutMethod,
  type StatementResponse,
} from '../api/earningsApi';

const PAYOUT_TONE: Record<string, 'success' | 'warning' | 'error' | 'info' | 'neutral'> = {
  Paid: 'success',
  Pending: 'info',
  Processing: 'info',
  Failed: 'error',
  RequiresManualReview: 'warning',
};

/** Shape-coded payout mark: dot = paid, ring = in progress, diamond = needs review, square = failed. */
const PAYOUT_INDICATOR: Record<string, IndicatorShape> = {
  Paid: 'dot',
  Pending: 'ring',
  Processing: 'ring',
  Failed: 'square',
  RequiresManualReview: 'diamond',
};

/** `weekEndUtc` is exclusive (the next week's start); the statement's last day is the moment just before it. */
const lastMomentBefore = (exclusiveEndUtc: string) => new Date(Date.parse(exclusiveEndUtc) - 1).toISOString();

/** yyyy-MM-dd of a UTC instant in the device zone, the same day the table shows (week boundaries are local midnights). */
function localIsoDate(utc: string): string {
  const d = new Date(utc);
  const pad = (n: number) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

/**
 * Consultant earnings (ClinicalStaff, `/api/consultants/me/*`): balances + ledger, the caller's payout account
 * (masked, set/replace) and weekly statements with on-screen print and PDF download. Every figure is the server's —
 * nothing is summed client-side. All these routes stay usable while the Consultations module is read-only (GETs, and
 * the payout-account PUT is `AllowWhenModuleReadOnly`), so no write here is gated on read-only.
 */
export function EarningsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { notify } = useToast();
  // Both pagers live in the URL (`?ledgerPage=&statementPage=`), so a page survives a reload.
  const pages = useUrlFilters({ ledgerPage: 1, statementPage: 1 });
  const ledgerPage = Math.max(1, Math.trunc(pages.filters.ledgerPage) || 1);
  const statementPage = Math.max(1, Math.trunc(pages.filters.statementPage) || 1);
  const setLedgerPage = (n: number) => pages.setFilter('ledgerPage', n);
  const setStatementPage = (n: number) => pages.setFilter('statementPage', n);
  const [printing, setPrinting] = useState<StatementResponse | null>(null);
  const [downloading, setDownloading] = useState<string | null>(null);

  const earnings = useQuery({
    queryKey: earningsKeys.page(ledgerPage),
    queryFn: () => earningsApi.getEarnings(ledgerPage),
    placeholderData: keepPreviousData,
  });
  const statements = useQuery({
    queryKey: earningsKeys.statements(statementPage),
    queryFn: () => earningsApi.getStatements(statementPage),
    placeholderData: keepPreviousData,
  });

  const header = (instrument?: ReactNode) => <PageHeader title={t('earnings2.title')} subtitle={t('earnings2.subtitle')} instrument={instrument} />;
  if (earnings.isPending) return <Box>{header()}<LoadingState /></Box>;
  if (earnings.isError) {
    return (
      <Box>
        {header()}
        <ErrorState title={t('uiConsult.earnings.loadFailed')} onRetry={() => void earnings.refetch()} />
      </Box>
    );
  }
  const data = earnings.data;
  const money = (v: number | null | undefined, currency = data.currency) => formatMoney(v, currency, language);

  const downloadPdf = async (s: StatementResponse) => {
    setDownloading(s.id);
    try {
      // The server's Content-Disposition name (statement-{DocumentNumber}.pdf) is not exposed by apiFetch; the week's
      // first local day identifies the statement just as well.
      saveBlob(await earningsApi.statementPdf(s.id), `statement-${localIsoDate(s.weekStartUtc)}.pdf`);
    } catch (e) {
      notify(apiErrorMessage(e, t, PAYOUT_SELF_ERRORS), 'error');
    } finally {
      // Only clear the spinner this download set: another row may have started since.
      setDownloading((cur) => (cur === s.id ? null : cur));
    }
  };

  const ledgerColumns: Column<LedgerEntryResponse>[] = [
    { id: 'date', header: t('earnings2.columns.date'), render: (r) => formatDateTime(r.createdAtUtc, language), numeric: true, nowrap: true },
    { id: 'type', header: t('earnings2.columns.type'), render: (r) => t(`earnings2.types.${r.entryType}`, { defaultValue: r.entryType }) },
    {
      id: 'amount',
      header: t('earnings2.columns.amount'),
      numeric: true,
      nowrap: true,
      render: (r) => (
        // Credits in the "available" green; debits stay ink (red is kept for alarms).
        <Typography variant="body2" dir="ltr" component="span" sx={{ ...numericSx, fontWeight: 600, color: r.amount < 0 ? 'text.primary' : 'status.ok' }}>
          {money(r.amount)}
        </Typography>
      ),
    },
    {
      id: 'state',
      header: t('earnings2.columns.state'),
      render: (r) => (
        <StatusBadge
          tone={r.state === 'Available' ? 'success' : 'warning'}
          indicator={r.state === 'Available' ? 'dot' : 'diamond'}
          label={t(`earnings2.states.${r.state}`, { defaultValue: r.state })}
        />
      ),
    },
    { id: 'availableAt', header: t('earnings2.columns.availableAt'), render: (r) => formatDate(r.availableAtUtc, language), numeric: true, nowrap: true },
    { id: 'reason', header: t('earnings2.columns.reason'), render: (r) => (r.reason ? <Box component="span" dir="auto" sx={{ overflowWrap: 'anywhere' }}>{r.reason}</Box> : '—') },
  ];

  const statementColumns: Column<StatementResponse>[] = [
    {
      id: 'week',
      header: t('earnings2.columns.week'),
      nowrap: true,
      render: (r) => (
        <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx }}>
          {`${formatDate(r.weekStartUtc, language)} – ${formatDate(lastMomentBefore(r.weekEndUtc), language)}`}
        </Box>
      ),
    },
    { id: 'consultations', header: t('earnings2.columns.consultations'), numeric: true, render: (r) => r.consultationsPaid },
    { id: 'gross', header: t('earnings2.columns.gross'), numeric: true, nowrap: true, render: (r) => money(r.gross, r.currency) },
    { id: 'commission', header: t('earnings2.columns.commission'), numeric: true, nowrap: true, render: (r) => money(r.commission, r.currency) },
    { id: 'refunds', header: t('earnings2.columns.refunds'), numeric: true, nowrap: true, render: (r) => money(r.refunds, r.currency) },
    { id: 'adjustments', header: t('earnings2.columns.adjustments'), numeric: true, nowrap: true, render: (r) => money(r.adjustments, r.currency) },
    {
      id: 'net',
      header: t('earnings2.columns.net'),
      numeric: true,
      nowrap: true,
      render: (r) => <Typography variant="body2" component="span" sx={{ fontWeight: 600, ...numericSx }}>{money(r.net, r.currency)}</Typography>,
    },
    {
      id: 'payout',
      header: t('earnings2.columns.payout'),
      render: (r) =>
        r.payoutStatus ? (
          <StatusBadge
            tone={PAYOUT_TONE[r.payoutStatus] ?? 'neutral'}
            indicator={PAYOUT_INDICATOR[r.payoutStatus] ?? 'dot'}
            label={`${t(`earnings2.payoutStatus.${r.payoutStatus}`, { defaultValue: r.payoutStatus })}${
              r.payoutAmount !== null ? ` · ${money(r.payoutAmount, r.currency)}` : ''
            }`}
          />
        ) : (
          '—'
        ),
    },
    {
      id: 'actions',
      header: t('payoutSelf.statements.actions'),
      align: 'end',
      nowrap: true,
      render: (r) => (
        <Stack direction="row" spacing={0.5} sx={{ justifyContent: 'flex-end' }}>
          <Tooltip title={t('payoutSelf.statements.print')}>
            <IconButton size="small" aria-label={t('payoutSelf.statements.print')} onClick={() => setPrinting(r)}>
              <LocalPrintshopOutlined fontSize="small" aria-hidden />
            </IconButton>
          </Tooltip>
          <Tooltip title={t('payoutSelf.statements.downloadPdf')}>
            <span>
              <IconButton
                size="small"
                aria-label={t('payoutSelf.statements.downloadPdf')}
                disabled={downloading === r.id}
                onClick={() => void downloadPdf(r)}
              >
                {downloading === r.id ? <CircularProgress size={16} aria-label={t('common.loading')} /> : <PictureAsPdfOutlined fontSize="small" aria-hidden />}
              </IconButton>
            </span>
          </Tooltip>
        </Stack>
      ),
    },
  ];

  return (
    <Box>
      {header(
        <ReadoutStrip variant="inline" aria-label={t('earnings2.title')}>
          <Readout size="md" label={t('earnings2.available')} value={money(data.availableAmount)} caption={t('earnings2.availableHint')} />
          <Readout size="md" label={t('earnings2.pending')} value={money(data.pendingAmount)} caption={t('earnings2.pendingHint')} />
          <Readout
            size="md"
            label={t('earnings2.commission')}
            value={data.commissionPercent === null ? null : `${data.commissionPercent}%`}
            caption={`${t('earnings2.minimumPayout')}: ${money(data.minimumPayoutAmount)}`}
          />
          <Readout size="md" text label={t('earnings2.nextPayout')} value={formatDate(data.nextPayoutRunAtUtc, language)} />
        </ReadoutStrip>,
      )}
      <Stack sx={{ gap: tokens.sectionGap }}>
      {data.onPayoutHold && <Alert severity="warning">{t('earnings2.onHold')}</Alert>}

      <PayoutAccountCard />

      <SectionCard title={t('earnings2.ledgerTitle')}>
        <DataTable
          columns={ledgerColumns}
          rows={data.entries.items ?? []}
          getRowId={(r) => r.id}
          fetching={earnings.isFetching}
          emptyTitle={t('earnings2.emptyLedger')}
          footer={
            <Pager
              pageNumber={data.entries.pageNumber}
              totalPages={data.entries.totalPages}
              totalCount={data.entries.totalCount}
              disabled={earnings.isFetching}
              onChange={setLedgerPage}
            />
          }
        />
      </SectionCard>

      <SectionCard title={t('earnings2.statementsTitle')}>
        <DataTable
          columns={statementColumns}
          rows={statements.data?.items ?? undefined}
          getRowId={(r) => r.id}
          loading={statements.isPending}
          fetching={statements.isFetching}
          error={statements.isError}
          onRetry={() => void statements.refetch()}
          emptyTitle={t('earnings2.emptyStatements')}
          footer={
            statements.data && (
              <Pager
                pageNumber={statements.data.pageNumber}
                totalPages={statements.data.totalPages}
                totalCount={statements.data.totalCount}
                disabled={statements.isFetching}
                onChange={setStatementPage}
              />
            )
          }
        />
      </SectionCard>

      {printing && (
        <PrintableDocumentDialog
          open
          onClose={() => setPrinting(null)}
          initialLayout="a4"
          errorCodes={PAYOUT_SELF_ERRORS}
          queryKey={earningsKeys.statementDocument(printing.id)}
          load={(columns) => earningsApi.statementDocument(printing.id, columns)}
        />
      )}
      </Stack>
    </Box>
  );
}

/** The caller's payout account: masked summary + add/change dialog (`GET`/`PUT /consultants/me/payout-account`). */
function PayoutAccountCard() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [editing, setEditing] = useState(false);
  const q = useQuery({ queryKey: earningsKeys.payoutAccount, queryFn: earningsApi.getPayoutAccount });
  const account = q.data ?? null;
  const onHold = account ? Date.parse(account.usableFromUtc) > Date.now() : false;

  const action = q.isSuccess ? (
    <Button
      variant={account ? 'outlined' : 'contained'}
      size="small"
      startIcon={account ? <EditOutlined aria-hidden /> : <AddCardOutlined aria-hidden />}
      onClick={() => setEditing(true)}
    >
      {account ? t('payoutSelf.account.change') : t('payoutSelf.account.add')}
    </Button>
  ) : undefined;

  return (
    <SectionCard title={t('payoutSelf.account.title')} subtitle={t('payoutSelf.account.subtitle')} action={action}>
      {q.isPending ? (
        <LoadingState />
      ) : q.isError ? (
        <ErrorState onRetry={() => void q.refetch()} minHeight={120} />
      ) : !account ? (
        <Alert severity="info">{t('payoutSelf.account.none')}</Alert>
      ) : (
        <>
          {onHold && (
            <Alert severity="warning">
              {t('payoutSelf.account.holdActive', { date: formatDateTime(account.usableFromUtc, language) })}
            </Alert>
          )}
          <Box component="dl" sx={{ m: 0, display: 'grid', gridTemplateColumns: { xs: '1fr', sm: 'minmax(160px, 30%) 1fr' }, columnGap: 2, rowGap: 1 }}>
            <AccountRow label={t('payoutSelf.account.method')} value={t(`payoutSelf.account.methods.${account.method}`, { defaultValue: account.method })} />
            <AccountRow label={t('payoutSelf.account.holderName')} value={<span dir="auto">{account.holderName}</span>} />
            {account.bankName && (
              <AccountRow
                label={account.method === 'BankAccount' ? t('payoutSelf.account.bankName') : t('payoutSelf.account.bankNameOptional')}
                value={<span dir="auto">{account.bankName}</span>}
              />
            )}
            <AccountRow
              label={t('payoutSelf.account.endingIn')}
              value={<Box component="span" dir="ltr" sx={{ ...numericSx, ...ltrIsolateSx, fontWeight: 600 }}>•••• {account.maskedSuffix}</Box>}
            />
            <AccountRow label={t('payoutSelf.account.changedAt')} value={<Box component="span" sx={numericSx}>{formatDateTime(account.changedAtUtc, language)}</Box>} />
            <AccountRow label={t('payoutSelf.account.usableFrom')} value={<Box component="span" sx={numericSx}>{formatDateTime(account.usableFromUtc, language)}</Box>} />
          </Box>
        </>
      )}
      {editing && <PayoutAccountDialog current={account} onClose={() => setEditing(false)} />}
    </SectionCard>
  );
}

function AccountRow({ label, value }: { label: string; value: ReactNode }) {
  return (
    <>
      <Typography component="dt" variant="body2" sx={{ color: 'text.secondary' }}>{label}</Typography>
      <Typography component="dd" variant="body2" sx={{ m: 0, fontWeight: 500 }}>{value}</Typography>
    </>
  );
}

function PayoutAccountDialog({ current, onClose }: { current: PayoutAccountResponse | null; onClose: () => void }) {
  const { t } = useTranslation();
  const [method, setMethod] = useState<PayoutMethod>(current?.method === 'MobileWallet' ? 'MobileWallet' : 'BankAccount');
  const [holderName, setHolderName] = useState(current?.holderName ?? '');
  const [bankName, setBankName] = useState(current?.bankName ?? '');
  const [accountNumber, setAccountNumber] = useState('');
  const [touched, setTouched] = useState(false);

  const body = { method, holderName, accountNumber, bankName };
  const problems = validatePayoutAccount(body);
  const valid = Object.keys(problems).length === 0;
  const save = useApiMutation({
    mutationFn: () => earningsApi.setPayoutAccount(body),
    invalidate: [earningsKeys.payoutAccount],
    errorCodes: PAYOUT_SELF_ERRORS,
    success: 'payoutSelf.account.saved',
    onSuccess: onClose,
  });
  const server = fieldErrors(save.error);
  const errorOf = (f: PayoutAccountField): string | undefined =>
    (touched && problems[f] ? t(`payoutSelf.account.errors.${problems[f]}`) : undefined) ?? server[f];

  // A server field error describes the value that was sent: drop it as soon as the user edits the form.
  const edit = (apply: () => void) => {
    apply();
    if (save.isError) save.reset();
  };

  const submit = () => {
    setTouched(true);
    if (valid) save.mutate();
  };
  const isBank = method === 'BankAccount';

  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={current ? t('payoutSelf.account.dialogTitleChange') : t('payoutSelf.account.dialogTitleAdd')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Alert severity="warning">{t('payoutSelf.account.holdWarning')}</Alert>
          {current && <Alert severity="info">{t('payoutSelf.account.reenterHint')}</Alert>}
          <TextField select name="method" label={t('payoutSelf.account.method')} value={method} onChange={(e) => edit(() => setMethod(e.target.value as PayoutMethod))}>
            {PAYOUT_METHODS.map((m) => <MenuItem key={m} value={m}>{t(`payoutSelf.account.methods.${m}`)}</MenuItem>)}
          </TextField>
          <TextField
            required
            name="holderName"
            autoComplete="name"
            label={t('payoutSelf.account.holderName')}
            value={holderName}
            onChange={(e) => edit(() => setHolderName(e.target.value))}
            error={Boolean(errorOf('holderName'))}
            helperText={errorOf('holderName')}
            slotProps={{ htmlInput: { maxLength: PAYOUT_ACCOUNT_LIMITS.holderName, dir: 'auto' } }}
          />
          <TextField
            required={isBank}
            name="bankName"
            autoComplete="off"
            label={isBank ? t('payoutSelf.account.bankName') : t('payoutSelf.account.bankNameOptional')}
            value={bankName}
            onChange={(e) => edit(() => setBankName(e.target.value))}
            error={Boolean(errorOf('bankName'))}
            helperText={errorOf('bankName')}
            slotProps={{ htmlInput: { maxLength: PAYOUT_ACCOUNT_LIMITS.bankName, dir: 'auto' } }}
          />
          <TextField
            required
            label={isBank ? t('payoutSelf.account.accountNumberBank') : t('payoutSelf.account.accountNumberWallet')}
            name="accountNumber"
            value={accountNumber}
            onChange={(e) => edit(() => setAccountNumber(e.target.value))}
            error={Boolean(errorOf('accountNumber'))}
            helperText={errorOf('accountNumber') ?? (isBank ? t('payoutSelf.account.accountNumberHint') : t('payoutSelf.account.walletHint'))}
            autoComplete="off"
            slotProps={{ htmlInput: { dir: 'ltr', spellCheck: false, inputMode: isBank ? 'text' : 'tel' } }}
          />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={save.isPending} color="inherit">{t('payoutSelf.account.cancel')}</Button>
        <Button variant="contained" disabled={save.isPending || (touched && !valid)} onClick={submit}>
          {t('payoutSelf.account.save')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
