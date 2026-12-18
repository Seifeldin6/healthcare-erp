import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  Divider,
  MenuItem,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { Readout } from '@/shared/components/Readout';
import { numericSx } from '@/shared/theme/theme';
import { LoadingState } from '@/shared/components/LoadingState';
import { ErrorState } from '@/shared/components/ErrorState';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { ADMIN_PAYOUTS_ERRORS } from '@/shared/i18n/locales/modules/adminPayouts';
import type { AdminConsultantResponse } from '../api/adminConsultantApi';
import {
  MAX_ADJUSTMENT_AMOUNT,
  MAX_REASON_LENGTH,
  adminPayoutApi,
  adminPayoutKeys,
  type CommissionRateHistoryResponse,
  type CommissionRateResponse,
  type LedgerEntryResponse,
  type PayoutHoldResponse,
} from '../api/adminPayoutApi';

/**
 * Per-consultant money dialogs opened from the consultants list
 * (AdminHistoryPage). All endpoints are SuperAdmin-only
 * (ConsultantPayoutEndpoints.cs, Policies.SuperAdmin) and so is the page.
 * Every write needs a reason (RequiredReason, ≤1000) and is audited.
 */

interface ConsultantDialogProps {
  consultant: AdminConsultantResponse;
  onClose: () => void;
}

const nameOf = (c: AdminConsultantResponse) => c.fullName ?? c.syndicateLicenseNumber;

/** A non-negative decimal with at most two places (no exponent, no sign). */
const TWO_DECIMALS = /^\d+(\.\d{1,2})?$/;

const numberFormat = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 });

function ReasonField({ value, onChange, disabled }: { value: string; onChange: (v: string) => void; disabled?: boolean }) {
  const { t } = useTranslation();
  return (
    <TextField
      fullWidth
      required
      multiline
      minRows={2}
      label={t('adminPayouts.common.reason')}
      helperText={t('adminPayouts.common.reasonHint')}
      value={value}
      disabled={disabled}
      onChange={(e) => onChange(e.target.value.slice(0, MAX_REASON_LENGTH))}
      slotProps={{ htmlInput: { dir: 'auto', maxLength: MAX_REASON_LENGTH } }}
    />
  );
}

/** datetime-local (local wall time) -> ISO instant, or null when empty/invalid. */
function localToIso(value: string): string | null {
  if (!value) return null;
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? null : d.toISOString();
}

/**
 * GET/PUT /api/admin/consultants/{id}/commission. Shows the rate in effect
 * (null = none: the consultant cannot be paid through the app) and the
 * history newest first; a new rate applies from now or from a future
 * moment, never retroactively.
 */
export function CommissionDialog({ consultant, onClose }: ConsultantDialogProps) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const q = useQuery({
    queryKey: adminPayoutKeys.commission(consultant.id),
    queryFn: () => adminPayoutApi.getCommission(consultant.id),
  });
  const [percent, setPercent] = useState('');
  const [effectiveFrom, setEffectiveFrom] = useState('');
  const [reason, setReason] = useState('');
  const save = useApiMutation<void, CommissionRateHistoryResponse>({
    mutationFn: () =>
      adminPayoutApi.setCommission(consultant.id, {
        percent: Number(percent),
        effectiveFromUtc: localToIso(effectiveFrom),
        reason: reason.trim(),
      }),
    invalidate: [adminPayoutKeys.all],
    // The (consultant, effective-from) pair is unique: a second rate at the
    // same instant is a 409 DUPLICATE_RESOURCE from the global handler.
    errorCodes: { ...ADMIN_PAYOUTS_ERRORS, DUPLICATE_RESOURCE: 'adminPayouts.commission.duplicate' },
    success: 'adminPayouts.commission.success',
    onSuccess: () => {
      setPercent('');
      setEffectiveFrom('');
      setReason('');
    },
  });

  const percentValid = TWO_DECIMALS.test(percent.trim()) && Number(percent) <= 100;
  const effectiveIso = localToIso(effectiveFrom);
  const effectiveValid = !effectiveFrom || (effectiveIso !== null && new Date(effectiveIso).getTime() > Date.now());
  const canSave = percentValid && effectiveValid && reason.trim().length > 0 && !save.isPending;
  const now = Date.now();

  const cols: Column<CommissionRateResponse>[] = [
    {
      id: 'percent',
      header: t('adminPayouts.commission.columns.percent'),
      numeric: true,
      render: (r) => <Box component="span" dir="ltr" sx={numericSx}>{numberFormat.format(r.percent)}%</Box>,
    },
    {
      id: 'from',
      header: t('adminPayouts.commission.columns.effectiveFrom'),
      nowrap: true,
      render: (r) => (
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
          <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(r.effectiveFromUtc, language)}</Box>
          {new Date(r.effectiveFromUtc).getTime() > now && <StatusBadge tone="info" indicator="ring" label={t('adminPayouts.commission.scheduled')} />}
        </Stack>
      ),
    },
    { id: 'reason', header: t('adminPayouts.commission.columns.reason'), render: (r) => <span dir="auto">{r.reason}</span> },
    { id: 'set', header: t('adminPayouts.commission.columns.setAt'), nowrap: true, render: (r) => <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(r.createdAtUtc, language)}</Box> },
  ];

  return (
    <Dialog open onClose={save.isPending ? undefined : onClose} fullWidth maxWidth="md">
      <FormDialogHeader title={t('adminPayouts.commission.title', { name: nameOf(consultant) })} onClose={save.isPending ? undefined : onClose} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          {q.isPending ? (
            <LoadingState minHeight={120} />
          ) : q.isError ? (
            <ErrorState onRetry={() => void q.refetch()} minHeight={120} />
          ) : (
            <>
              {q.data.currentPercent === null ? (
                <Alert severity="warning">{t('adminPayouts.commission.notSet')}</Alert>
              ) : (
                <Readout label={t('adminPayouts.commission.current')} value={numberFormat.format(q.data.currentPercent)} unit="%" size="md" />
              )}
              <Typography component="h3" sx={{ fontSize: 15, fontWeight: 600 }}>{t('adminPayouts.commission.historyTitle')}</Typography>
              <DataTable
                columns={cols}
                rows={q.data.rates}
                getRowId={(r) => r.id}
                fetching={q.isFetching}
                emptyTitle={t('adminPayouts.commission.empty')}
                caption={t('adminPayouts.commission.historyTitle')}
              />
            </>
          )}
          <Divider />
          <Typography component="h3" sx={{ fontSize: 15, fontWeight: 600 }}>{t('adminPayouts.commission.newRate')}</Typography>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField
              required
              label={t('adminPayouts.commission.percent')}
              value={percent}
              onChange={(e) => setPercent(e.target.value.trim())}
              error={percent !== '' && !percentValid}
              helperText={percent !== '' && !percentValid ? t('adminPayouts.commission.percentInvalid') : t('adminPayouts.commission.percentHint')}
              slotProps={{ htmlInput: { inputMode: 'decimal', dir: 'ltr' } }}
              sx={{ flex: 1 }}
            />
            <TextField
              type="datetime-local"
              label={t('adminPayouts.commission.effectiveFrom')}
              value={effectiveFrom}
              onChange={(e) => setEffectiveFrom(e.target.value)}
              error={!effectiveValid}
              helperText={effectiveValid ? t('adminPayouts.commission.effectiveFromHint') : t('adminPayouts.commission.effectiveFromPast')}
              slotProps={{ inputLabel: { shrink: true }, htmlInput: { dir: 'ltr' } }}
              sx={{ flex: 1 }}
            />
          </Stack>
          <ReasonField value={reason} onChange={setReason} disabled={save.isPending} />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={save.isPending} color="inherit">{t('adminPayouts.common.close')}</Button>
        <Button variant="contained" disabled={!canSave} onClick={() => save.mutate()}>{t('adminPayouts.commission.submit')}</Button>
      </DialogActions>
    </Dialog>
  );
}

/**
 * POST / DELETE /api/admin/consultants/{id}/payout-hold. The backend has no
 * read endpoint for a single consultant's hold, so both actions are offered
 * (each is a no-op when it does not apply) and the state the backend
 * returns is shown afterwards. The release reason travels as the required
 * `reason` query parameter.
 */
export function PayoutHoldDialog({ consultant, onClose }: ConsultantDialogProps) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [reason, setReason] = useState('');
  const [state, setState] = useState<PayoutHoldResponse | null>(null);
  const place = useApiMutation<void, PayoutHoldResponse>({
    mutationFn: () => adminPayoutApi.placePayoutHold(consultant.id, reason.trim()),
    invalidate: [adminPayoutKeys.all],
    errorCodes: ADMIN_PAYOUTS_ERRORS,
    success: 'adminPayouts.hold.placed',
    onSuccess: (r) => {
      setState(r);
      setReason('');
    },
  });
  const release = useApiMutation<void, PayoutHoldResponse>({
    mutationFn: () => adminPayoutApi.releasePayoutHold(consultant.id, reason.trim()),
    invalidate: [adminPayoutKeys.all],
    errorCodes: ADMIN_PAYOUTS_ERRORS,
    success: 'adminPayouts.hold.released',
    onSuccess: (r) => {
      setState(r);
      setReason('');
    },
  });
  const busy = place.isPending || release.isPending;
  const canAct = reason.trim().length > 0 && !busy;

  return (
    <Dialog open onClose={busy ? undefined : onClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('adminPayouts.hold.title', { name: nameOf(consultant) })} onClose={busy ? undefined : onClose} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('adminPayouts.hold.hint')}</Typography>
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('adminPayouts.hold.idempotent')}</Typography>
          {state && (
            <Alert severity={state.onHold ? 'warning' : 'success'}>
              <Typography variant="body2" sx={{ fontWeight: 600 }}>
                {state.onHold ? t('adminPayouts.hold.onHold') : t('adminPayouts.hold.notOnHold')}
              </Typography>
              {state.onHold && state.placedAtUtc && (
                <Typography variant="body2">{t('adminPayouts.hold.placedAt', { date: formatDateTime(state.placedAtUtc, language) })}</Typography>
              )}
              {state.onHold && state.reason && <Typography variant="body2" dir="auto">{state.reason}</Typography>}
            </Alert>
          )}
          <ReasonField value={reason} onChange={setReason} disabled={busy} />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={busy} color="inherit">{t('adminPayouts.common.close')}</Button>
        <Button variant="outlined" disabled={!canAct} onClick={() => release.mutate()}>{t('adminPayouts.hold.release')}</Button>
        <Button variant="contained" color="warning" disabled={!canAct} onClick={() => place.mutate()}>{t('adminPayouts.hold.place')}</Button>
      </DialogActions>
    </Dialog>
  );
}

/**
 * POST /api/admin/consultants/{id}/ledger-adjustments — a signed amount
 * (non-zero, within ±1,000,000, two decimals: LedgerAdjustmentRequestValidator)
 * added to the AVAILABLE balance at once.
 */
export function LedgerAdjustmentDialog({ consultant, onClose }: ConsultantDialogProps) {
  const { t } = useTranslation();
  const [direction, setDirection] = useState<'credit' | 'debit'>('credit');
  const [amount, setAmount] = useState('');
  const [reason, setReason] = useState('');
  const value = Number(amount);
  const amountValid = TWO_DECIMALS.test(amount) && value > 0 && value <= MAX_ADJUSTMENT_AMOUNT;
  const add = useApiMutation<void, LedgerEntryResponse>({
    mutationFn: () =>
      adminPayoutApi.addLedgerAdjustment(consultant.id, {
        amount: direction === 'debit' ? -value : value,
        reason: reason.trim(),
      }),
    invalidate: [adminPayoutKeys.all],
    errorCodes: ADMIN_PAYOUTS_ERRORS,
    success: 'adminPayouts.adjustment.success',
    onSuccess: onClose,
  });
  const canSave = amountValid && reason.trim().length > 0 && !add.isPending;

  return (
    <Dialog open onClose={add.isPending ? undefined : onClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('adminPayouts.adjustment.title', { name: nameOf(consultant) })} onClose={add.isPending ? undefined : onClose} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('adminPayouts.adjustment.hint')}</Typography>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2}>
            <TextField
              select
              label={t('adminPayouts.adjustment.direction')}
              value={direction}
              onChange={(e) => setDirection(e.target.value as 'credit' | 'debit')}
              sx={{ flex: 1 }}
            >
              <MenuItem value="credit">{t('adminPayouts.adjustment.credit')}</MenuItem>
              <MenuItem value="debit">{t('adminPayouts.adjustment.debit')}</MenuItem>
            </TextField>
            <TextField
              required
              label={t('adminPayouts.adjustment.amount')}
              value={amount}
              onChange={(e) => setAmount(e.target.value.trim())}
              error={amount !== '' && !amountValid}
              helperText={amount !== '' && !amountValid ? t('adminPayouts.adjustment.amountInvalid') : t('uiPlatform.payouts.amountHelp')}
              slotProps={{ htmlInput: { inputMode: 'decimal', dir: 'ltr' } }}
              sx={{ flex: 1 }}
            />
          </Stack>
          {amountValid && (
            <Alert severity={direction === 'debit' ? 'warning' : 'info'}>
              {t(direction === 'debit' ? 'adminPayouts.adjustment.summaryDebit' : 'adminPayouts.adjustment.summaryCredit', {
                amount: numberFormat.format(value),
              })}
            </Alert>
          )}
          <ReasonField value={reason} onChange={setReason} disabled={add.isPending} />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={add.isPending} color="inherit">{t('adminPayouts.common.cancel')}</Button>
        <Button variant="contained" color={direction === 'debit' ? 'error' : 'primary'} disabled={!canSave} onClick={() => add.mutate()}>
          {t('adminPayouts.adjustment.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
