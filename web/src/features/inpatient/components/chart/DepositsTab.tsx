import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import {
  Alert, Box, Button, Checkbox, Dialog, DialogActions, DialogContent, FormControlLabel, IconButton, MenuItem, Stack, TextField, Tooltip,
} from '@mui/material';
import LocalPrintshopOutlined from '@mui/icons-material/LocalPrintshopOutlined';
import PrintOutlined from '@mui/icons-material/PrintOutlined';
import { useTranslation } from 'react-i18next';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { Readout, ReadoutStrip } from '@/shared/components/Readout';
import { ltrIsolateSx, numericSx } from '@/shared/theme/theme';
import { PrintableDocumentDialog } from '@/shared/components/PrintableDocumentView';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { ApprovalCodeInput, IssueApprovalCodeDialog } from '@/shared/components/ApprovalCode';
import { REFUND_CODE_ERRORS } from '@/shared/i18n/locales/modules/refundCodes';
import { useToast } from '@/shared/components/toastContext';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatMoney } from '@/shared/utils/format';
import { saveBlob } from '@/features/reports/api/reportsApi';
import { printApi, printKeys } from '@/features/front-desk/api/printApi';
import { THERMAL_PRINT_ERRORS } from '@/shared/i18n/locales/modules/thermalPrint';
import {
  DEPOSIT_METHODS, inpatientApi, inpatientKeys,
  type AdmissionResponse, type DepositMethod, type DepositRefundResponse, type DepositResponse,
} from '../../api/inpatientApi';
import { useInpatientContext } from '../../hooks/useInpatientContext';
import { INPATIENT_ERRORS, numOrNull } from '../inpatientUi';
import { ChartQueryState, ChartSection, Empty, useChartQuery } from './chartShared';

/** Receipt errors: inpatient codes plus DEPOSIT_NOT_FOUND. */
const PRINT_ERRORS: Record<string, string> = { ...INPATIENT_ERRORS, ...THERMAL_PRINT_ERRORS };

/**
 * Admission deposits (front desk only, HospitalFrontDeskWrite): take, refund after discharge/cancel, print receipt.
 * Refunds by Reception depend on the tenant's refund approval mode, which only the TenantAdmin can read
 * (`/tenant/refund-settings`); the handler answers 403 otherwise and that message is shown.
 */
export function DepositsTab({ admission: a }: { admission: AdmissionResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { notify } = useToast();
  const [dialog, setDialog] = useState<'deposit' | 'refund' | null>(null);
  const [printing, setPrinting] = useState<DepositResponse | null>(null);
  const q = useChartQuery(inpatientKeys.chart(a.id, 'deposits'), () => inpatientApi.deposits(a.id));
  const currency = q.data?.deposits[0]?.currency ?? q.data?.refunds[0]?.currency ?? null;
  const money = (v: number) => formatMoney(v, currency, language);
  // Deposits and deposit refunds stay allowed while the inpatient module is read-only (AllowWhenModuleReadOnly in
  // DepositEndpoints: money must never be stuck), so read-only mode does not hide them.
  const canTake = a.status !== 'Cancelled';
  const canRefund = (a.status === 'Discharged' || a.status === 'Cancelled') && (q.data?.balance ?? 0) > 0;

  const print = async (d: DepositResponse) => {
    try {
      saveBlob(await inpatientApi.depositReceiptPdf(d.id), `deposit-${d.receiptNumber}.pdf`);
    } catch (e) {
      notify(apiErrorMessage(e, t, PRINT_ERRORS), 'error');
    }
  };

  const dCols: Column<DepositResponse>[] = [
    { id: 'no', header: t('inpatient.deposits.receipt'), nowrap: true, render: (d) => <Box component="span" sx={{ ...numericSx, ...ltrIsolateSx, fontWeight: 600 }}>{d.receiptNumber}</Box> },
    { id: 'time', header: t('inpatient.common.date'), nowrap: true, render: (d) => <Box component="span" sx={numericSx}>{formatDateTime(d.receivedAtUtc, language)}</Box> },
    { id: 'method', header: t('inpatient.common.method'), render: (d) => t(`inpatient.depositMethod.${d.method}`) },
    { id: 'amount', header: t('inpatient.common.amount'), numeric: true, nowrap: true, render: (d) => formatMoney(d.amount, d.currency, language) },
    {
      id: 'pdf', header: '', align: 'end',
      render: (d) => (
        <Stack direction="row" spacing={0.5} sx={{ justifyContent: 'flex-end' }}>
          <Button size="small" startIcon={<PrintOutlined />} onClick={() => void print(d)} aria-label={`${t('inpatient.deposits.downloadPdf')} ${d.receiptNumber}`}>{t('inpatient.deposits.downloadPdf')}</Button>
          <Tooltip title={t('thermalPrint.printDepositReceipt')}>
            <IconButton size="small" aria-label={t('thermalPrint.printDepositReceipt')} onClick={() => setPrinting(d)}><LocalPrintshopOutlined fontSize="small" /></IconButton>
          </Tooltip>
        </Stack>
      ),
    },
  ];
  const rCols: Column<DepositRefundResponse>[] = [
    { id: 'time', header: t('inpatient.common.date'), nowrap: true, render: (r) => <Box component="span" sx={numericSx}>{formatDateTime(r.refundedAtUtc, language)}</Box> },
    { id: 'method', header: t('inpatient.common.method'), render: (r) => t(`inpatient.depositMethod.${r.method}`) },
    { id: 'reason', header: t('inpatient.common.reason'), render: (r) => <Box component="span" dir="auto">{r.reason}</Box> },
    { id: 'amount', header: t('inpatient.common.amount'), numeric: true, nowrap: true, render: (r) => formatMoney(r.amount, r.currency, language) },
  ];

  return (
    <ChartQueryState query={q}>
      {() => (
        <Stack spacing={2}>
          <ReadoutStrip aria-label={t('inpatient.deposits.title')} columns={{ xs: 1, sm: 3, lg: 3 }}>
            <Readout label={t('inpatient.deposits.totalDeposited')} value={money(q.data!.totalDeposited)} size="sm" />
            <Readout label={t('inpatient.deposits.totalRefunded')} value={money(q.data!.totalRefunded)} size="sm" />
            <Readout label={t('inpatient.deposits.balance')} value={money(q.data!.balance)} size="md" />
          </ReadoutStrip>
          <ChartSection
            title={t('inpatient.deposits.title')}
            action={
              <Stack direction="row" spacing={1}>
                {canTake && <Button size="small" variant="contained" onClick={() => setDialog('deposit')}>{t('inpatient.deposits.record')}</Button>}
                {canRefund && <Button size="small" variant="outlined" color="warning" onClick={() => setDialog('refund')}>{t('inpatient.deposits.refund')}</Button>}
              </Stack>
            }
          >
            {q.data!.deposits.length === 0 ? <Empty text={canTake ? t('uiInpatient.deposits.emptyCanTake') : t('inpatient.deposits.empty')} /> : <DataTable columns={dCols} rows={q.data!.deposits} getRowId={(d) => d.id} />}
          </ChartSection>
          {q.data!.refunds.length > 0 && (
            <ChartSection title={t('inpatient.deposits.refunds')}>
              <DataTable columns={rCols} rows={q.data!.refunds} getRowId={(r) => r.id} />
            </ChartSection>
          )}
          {dialog && <MoneyDialog kind={dialog} admissionId={a.id} balance={q.data!.balance} currency={currency} onClose={() => setDialog(null)} />}
          {printing && (
            <PrintableDocumentDialog open onClose={() => setPrinting(null)} errorCodes={PRINT_ERRORS}
              queryKey={printKeys.depositReceipt(printing.id)} load={(columns) => printApi.depositReceipt(printing.id, columns)} />
          )}
        </Stack>
      )}
    </ChartQueryState>
  );
}

function MoneyDialog({ kind, admissionId, balance, currency, onClose }: { kind: 'deposit' | 'refund'; admissionId: string; balance: number; currency: string | null; onClose: () => void }) {
  const { t } = useTranslation();
  const ctx = useInpatientContext();
  const [amount, setAmount] = useState('');
  const [method, setMethod] = useState<DepositMethod>('Cash');
  const [ref, setRef] = useState('');
  const [reason, setReason] = useState('');
  const [override, setOverride] = useState(false);
  const [approvalCode, setApprovalCode] = useState('');
  const [issueOpen, setIssueOpen] = useState(false);
  const language = useUiStore((s) => s.language);
  const n = numOrNull(amount);
  const amountOk = n !== null && n >= 0.01 && n <= 10_000_000 && (kind === 'deposit' || n <= balance);
  const save = useApiMutation<void, DepositResponse | DepositRefundResponse>({
    mutationFn: () =>
      kind === 'deposit'
        ? inpatientApi.recordDeposit(admissionId, { amount: n!, method, provisionalReceiptReference: ref.trim() || null })
        : inpatientApi.refundDeposit(admissionId, { amount: n!, method, reason: reason.trim(), overrideUnpaidCharges: override, approvalCode: ctx.isAdmin ? undefined : approvalCode || undefined }),
    invalidate: [inpatientKeys.admission(admissionId)], errorCodes: { ...INPATIENT_ERRORS, ...REFUND_CODE_ERRORS },
    success: (r) => (kind === 'deposit' ? t('inpatient.deposits.recorded', { receipt: (r as DepositResponse).receiptNumber }) : t('inpatient.deposits.refunded')),
    onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="xs">
      <FormDialogHeader title={kind === 'deposit' ? t('inpatient.deposits.record') : t('inpatient.deposits.refund')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          {kind === 'refund' && <Alert severity="info">{t('inpatient.deposits.refundHint')}</Alert>}
          <TextField required type="number" label={t('inpatient.common.amount')} value={amount} onChange={(e) => setAmount(e.target.value)} error={Boolean(amount) && !amountOk}
            slotProps={{ htmlInput: { min: 0.01, step: '0.01', max: kind === 'refund' ? balance : undefined } }} />
          <TextField select label={t('inpatient.common.method')} value={method} onChange={(e) => setMethod(e.target.value as DepositMethod)}>
            {DEPOSIT_METHODS.map((m) => <MenuItem key={m} value={m}>{t(`inpatient.depositMethod.${m}`)}</MenuItem>)}
          </TextField>
          {kind === 'deposit' ? (
            <TextField label={t('inpatient.admit.receiptRef')} value={ref} onChange={(e) => setRef(e.target.value.slice(0, 64))} />
          ) : (
            <>
              <TextField required multiline minRows={2} label={t('inpatient.common.reason')} value={reason} onChange={(e) => setReason(e.target.value.slice(0, 1000))} />
              {!ctx.isAdmin && <ApprovalCodeInput value={approvalCode} onChange={setApprovalCode} disabled={save.isPending} />}
              {ctx.isAdmin && <FormControlLabel control={<Checkbox checked={override} onChange={(e) => setOverride(e.target.checked)} />} label={t('inpatient.deposits.overrideUnpaid')} />}
            </>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        {kind === 'refund' && ctx.isAdmin && (
          <Button onClick={() => setIssueOpen(true)} disabled={!amountOk || save.isPending} sx={{ me: 'auto' }} data-testid="deposit-issue-refund-code">
            {t('refundCodes.issue.action')}
          </Button>
        )}
        <Button onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!amountOk || (kind === 'refund' && !reason.trim()) || save.isPending} onClick={() => save.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
      {issueOpen && n !== null && (
        <IssueApprovalCodeDialog
          body={t('refundCodes.issue.depositBody', { amount: formatMoney(n, currency, language) })}
          issue={() => inpatientApi.issueDepositRefundCode(admissionId, n)}
          onClose={() => setIssueOpen(false)}
        />
      )}
    </Dialog>
  );
}
