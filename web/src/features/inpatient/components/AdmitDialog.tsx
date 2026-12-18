import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useMemo, useState } from 'react';
import {
  Alert, Button, Checkbox, Dialog, DialogActions, DialogContent, Divider, FormControlLabel, Grid, MenuItem, TextField, Typography,
} from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router-dom';
import { ApiError } from '@/shared/api/errors';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatMoney } from '@/shared/utils/format';
import { billingApi, billingKeys, type PriceQuote, type PriceQuoteQuery } from '@/features/billing/api/billingApi';
import { PatientPicker } from '@/features/patients/components/PatientPicker';
import type { PatientRegistryCard } from '@/features/patients/api/patientRegistryApi';
import {
  DEPOSIT_METHODS, inpatientApi, inpatientKeys,
  type AdmissionRequestResponse, type AdmissionType, type DepositMethod,
} from '../api/inpatientApi';
import { useDoctorOptions, useInpatientContext } from '../hooks/useInpatientContext';
import { INPATIENT_ERRORS, numOrNull } from './inpatientUi';

interface AdmitDialogProps {
  open: boolean;
  onClose: () => void;
  /** Admit from this request (patient, doctor and type come from it). */
  request?: AdmissionRequestResponse | null;
  /** Pre-selected bed (from the bed board). */
  bedId?: string | null;
}

/**
 * POST /inpatient/admissions. Beds come from the branch bed board (the
 * backend has no bed list endpoint). A gender-policy mismatch comes back
 * as 409 WARD_GENDER_MISMATCH; the dialog then offers the audited override.
 * Only the front desk may take an initial deposit (the backend refuses it
 * from clinicians with 403).
 *
 * Prices are shown for information only (`GET /billing/price-quote`,
 * backend `TenantStaff` = TenantAdmin, Reception, Doctor, Nurse): the
 * admission fee (`InpatientAdmissionFee` at the session branch — none set
 * means none is charged) and the stay per day of the chosen bed's room
 * type (`InpatientStay`, code = room type code — none set means the days
 * are recorded unpriced). Both use the request's payer when admitting
 * from a request, exactly as the backend charges the admission.
 */
const QUOTE_ROLES = ['TenantAdmin', 'Reception', 'Doctor', 'Nurse'];

/** A price quote, with 404 `PRICE_NOT_SET` as `null` (no price applies). */
async function quoteOrNull(q: PriceQuoteQuery): Promise<PriceQuote | null> {
  try {
    return await billingApi.quote(q);
  } catch (e) {
    if (e instanceof ApiError && e.code === 'PRICE_NOT_SET') return null;
    throw e;
  }
}

export function AdmitDialog({ open, onClose, request, bedId }: AdmitDialogProps) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const navigate = useNavigate();
  const ctx = useInpatientContext();
  const [bed, setBed] = useState(bedId ?? '');
  const [patient, setPatient] = useState<PatientRegistryCard | null>(null);
  const [doctorId, setDoctorId] = useState(ctx.isDoctor && ctx.userId ? ctx.userId : '');
  const [type, setType] = useState<AdmissionType>('Emergency');
  const [expected, setExpected] = useState('');
  const [override, setOverride] = useState(false);
  const [overrideReason, setOverrideReason] = useState('');
  const [depAmount, setDepAmount] = useState('');
  const [depMethod, setDepMethod] = useState<DepositMethod>('Cash');
  const [depRef, setDepRef] = useState('');

  const board = useQuery({
    queryKey: inpatientKeys.bedBoard(ctx.branchId),
    queryFn: () => inpatientApi.bedBoard(ctx.branchId as string),
    enabled: open && Boolean(ctx.branchId),
  });
  const doctors = useDoctorOptions(open && !request);
  const doctorList = useMemo(() => {
    if (ctx.isDoctor && ctx.userId && !doctors.options.some((d) => d.userId === ctx.userId))
      return [{ userId: ctx.userId, name: ctx.fullName ?? ctx.userId }, ...doctors.options];
    return doctors.options;
  }, [ctx.isDoctor, ctx.userId, ctx.fullName, doctors.options]);

  const availableBeds = useMemo(
    () =>
      (board.data?.wards ?? []).flatMap((w) =>
        w.beds.filter((b) => b.status === 'Available').map((b) => ({ id: b.bedId, label: t('uiInpatient.common.bedOption', { ward: w.name, room: b.roomCode, bed: b.label }), ward: w })),
      ),
    [board.data, t],
  );

  const selectedBed = (board.data?.wards ?? []).flatMap((w) => w.beds).find((b) => b.bedId === bed) ?? null;
  const roomTypeCode = selectedBed?.roomTypeCode || null;
  const canQuote = open && Boolean(ctx.branchId) && QUOTE_ROLES.includes(ctx.role);
  const payerId = request?.payerId ?? undefined;
  const feeQuery: PriceQuoteQuery = { serviceType: 'InpatientAdmissionFee', branchId: ctx.branchId ?? undefined, payerId };
  const stayQuery: PriceQuoteQuery = { serviceType: 'InpatientStay', code: roomTypeCode ?? undefined, branchId: ctx.branchId ?? undefined, payerId };
  const feeQuote = useQuery({ queryKey: billingKeys.quote(feeQuery), queryFn: () => quoteOrNull(feeQuery), enabled: canQuote });
  const stayQuote = useQuery({ queryKey: billingKeys.quote(stayQuery), queryFn: () => quoteOrNull(stayQuery), enabled: canQuote && Boolean(roomTypeCode) });
  const money = (q: PriceQuote) => formatMoney(q.unitPrice, q.currency, language);

  const admit = useApiMutation({
    mutationFn: () =>
      inpatientApi.admit({
        bedId: bed,
        ...(request
          ? { admissionRequestId: request.id }
          : { patientId: patient?.patientId ?? null, attendingDoctorUserId: doctorId, admissionType: type }),
        expectedDischargeDate: expected || null,
        overrideGenderPolicy: override,
        overrideReason: override ? overrideReason.trim() : null,
        initialDeposit:
          ctx.isDesk && numOrNull(depAmount) ? { amount: Number(depAmount), method: depMethod, provisionalReceiptReference: depRef.trim() || null } : null,
      }),
    invalidate: [inpatientKeys.all],
    errorCodes: INPATIENT_ERRORS,
    success: (a) => t('inpatient.admit.success', { patient: a.patientName ?? '', bed: a.bedLabel ?? '' }),
    onSuccess: (a) => {
      setMismatchSeen(false);
      onClose();
      navigate(`/app/inpatient/admissions/${a.id}`);
    },
  });

  // Once the backend reports a mismatch the override stays offered (the error clears on retry).
  const [mismatchSeen, setMismatchSeen] = useState(false);
  const needsOverride = mismatchSeen || (admit.error instanceof ApiError && admit.error.code === 'WARD_GENDER_MISMATCH');

  const valid =
    Boolean(bed) &&
    (request ? true : Boolean(patient) && Boolean(doctorId)) &&
    (!override || overrideReason.trim().length > 0) &&
    (depAmount.trim() === '' || (numOrNull(depAmount) ?? 0) > 0);

  return (
    <Dialog open={open} onClose={() => !admit.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('inpatient.admit.title')} onClose={() => !admit.isPending && onClose()} />
      <DialogContent>
        <Grid container spacing={2} sx={{ pt: 1 }}>
          <Grid size={12}>
            <Typography variant="body2" sx={{ color: 'text.secondary' }}>
              {request ? t('inpatient.admit.fromRequest', { patient: request.patientName ?? '' }) : t('inpatient.admit.direct')}
            </Typography>
          </Grid>
          {!request && (
            <>
              <Grid size={12}>
                <PatientPicker value={patient} onChange={setPatient} required />
              </Grid>
              <Grid size={{ xs: 12, sm: 7 }}>
                <TextField
                  select fullWidth required label={t('inpatient.common.attending')} value={doctorId}
                  onChange={(e) => setDoctorId(e.target.value)} disabled={doctors.isLoading}
                >
                  {doctorList.map((d) => (
                    <MenuItem key={d.userId} value={d.userId}>{d.name}</MenuItem>
                  ))}
                </TextField>
              </Grid>
              <Grid size={{ xs: 12, sm: 5 }}>
                <TextField select fullWidth required label={t('inpatient.common.type')} value={type} onChange={(e) => setType(e.target.value as AdmissionType)}>
                  {(['Emergency', 'Elective'] as const).map((v) => (
                    <MenuItem key={v} value={v}>{t(`inpatient.admissionType.${v}`)}</MenuItem>
                  ))}
                </TextField>
              </Grid>
            </>
          )}
          <Grid size={12}>
            <TextField
              select fullWidth required label={t('inpatient.admit.bed')} value={bed} onChange={(e) => setBed(e.target.value)}
              helperText={availableBeds.length === 0 && !board.isLoading ? t('inpatient.admit.noBeds') : t('inpatient.admit.bedHint')}
            >
              {availableBeds.map((b) => (
                <MenuItem key={b.id} value={b.id}>
                  {b.label} ({t(`inpatient.gender.${b.ward.genderPolicy}`)})
                </MenuItem>
              ))}
            </TextField>
          </Grid>
          <Grid size={{ xs: 12, sm: 6 }}>
            <TextField
              fullWidth type="date" label={t('inpatient.common.expectedDischarge')} value={expected}
              onChange={(e) => setExpected(e.target.value)} slotProps={{ inputLabel: { shrink: true } }}
            />
          </Grid>
          {canQuote && (
            <Grid size={12}>
              <Typography variant="subtitle2" sx={{ mb: 0.5 }}>{t('deskOps.admitPrice.title')}</Typography>
              <Typography variant="body2" sx={{ color: 'text.secondary' }} data-testid="admit-price-fee">
                {feeQuote.isPending
                  ? t('deskOps.price.loading')
                  : feeQuote.isError
                    ? t('deskOps.admitPrice.unavailable')
                    : feeQuote.data
                      ? t('deskOps.admitPrice.admissionFee', { price: money(feeQuote.data) })
                      : t('deskOps.admitPrice.admissionFeeNone')}
              </Typography>
              <Typography variant="body2" sx={{ color: 'text.secondary' }} data-testid="admit-price-stay">
                {!roomTypeCode
                  ? t('deskOps.admitPrice.pickBed')
                  : stayQuote.isPending
                    ? t('deskOps.price.loading')
                    : stayQuote.isError
                      ? t('deskOps.admitPrice.unavailable')
                      : stayQuote.data
                        ? t('deskOps.admitPrice.stay', { room: roomTypeCode, price: money(stayQuote.data) })
                        : t('deskOps.admitPrice.stayNone', { room: roomTypeCode })}
              </Typography>
              {payerId && (
                <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('deskOps.admitPrice.payerNote')}</Typography>
              )}
            </Grid>
          )}
          {needsOverride && (
            <Grid size={12}>
              <Alert severity="warning" sx={{ mb: 1 }}>{t('inpatient.errors.WARD_GENDER_MISMATCH')}</Alert>
              <FormControlLabel control={<Checkbox checked={override} onChange={(e) => setOverride(e.target.checked)} />} label={t('inpatient.admit.override')} />
              {override && (
                <TextField
                  fullWidth required multiline minRows={2} label={t('inpatient.admit.overrideReason')} value={overrideReason}
                  onChange={(e) => setOverrideReason(e.target.value.slice(0, 1000))}
                />
              )}
            </Grid>
          )}
          <Grid size={12}><Divider /></Grid>
          {ctx.isDesk ? (
            <>
              <Grid size={12}><Typography variant="subtitle2">{t('inpatient.admit.deposit')}</Typography></Grid>
              <Grid size={{ xs: 12, sm: 4 }}>
                <TextField
                  fullWidth type="number" label={t('inpatient.admit.depositAmount')} value={depAmount}
                  onChange={(e) => setDepAmount(e.target.value)} slotProps={{ htmlInput: { min: 0.01, step: '0.01' } }}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 4 }}>
                <TextField select fullWidth label={t('inpatient.common.method')} value={depMethod} onChange={(e) => setDepMethod(e.target.value as DepositMethod)}>
                  {DEPOSIT_METHODS.map((m) => (
                    <MenuItem key={m} value={m}>{t(`inpatient.depositMethod.${m}`)}</MenuItem>
                  ))}
                </TextField>
              </Grid>
              <Grid size={{ xs: 12, sm: 4 }}>
                <TextField fullWidth label={t('inpatient.admit.receiptRef')} value={depRef} onChange={(e) => setDepRef(e.target.value.slice(0, 64))} />
              </Grid>
            </>
          ) : (
            <Grid size={12}>
              <Typography variant="caption" sx={{ color: 'text.secondary' }}>{t('inpatient.admit.depositDeskOnly')}</Typography>
            </Grid>
          )}
        </Grid>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={admit.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button
          variant="contained"
          disabled={!valid || admit.isPending}
          onClick={() => {
            if (needsOverride) setMismatchSeen(true);
            admit.mutate();
          }}
        >
          {t('inpatient.admit.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
