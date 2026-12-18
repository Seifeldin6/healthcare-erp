import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import { Box, Button, Dialog, DialogActions, DialogContent, MenuItem, Stack, TextField, Typography } from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import { useTranslation } from 'react-i18next';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { inpatientApi, inpatientKeys, type AdmissionResponse, type ConsumableResponse, type ProcedureResponse } from '../../api/inpatientApi';
import { useAdmissionPerms } from '../../hooks/useAdmissionPerms';
import { CODE_PATTERN, INPATIENT_ERRORS, fromDateTimeInput, numOrNull, toDateTimeInput } from '../inpatientUi';
import { ChartQueryState, ChartSection, CorrectionTag, Empty, useChartQuery } from './chartShared';

/** Procedures and consumables; each is priced server-side from the tenant price list by service code. */
export function ProceduresTab({ admission: a }: { admission: AdmissionResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const perms = useAdmissionPerms(a);
  const [dialog, setDialog] = useState<'procedure' | 'consumable' | null>(null);
  const procedures = useChartQuery(inpatientKeys.chart(a.id, 'procedures'), () => inpatientApi.procedures(a.id));
  const consumables = useChartQuery(inpatientKeys.chart(a.id, 'consumables'), () => inpatientApi.consumables(a.id));
  const canAdd = perms.recordCare && perms.open;

  const pCols: Column<ProcedureResponse>[] = [
    { id: 'time', header: t('inpatient.procedures.performedAt'), nowrap: true, render: (p) => <Box><Typography variant="body2">{formatDateTime(p.performedAtUtc, language)}</Typography><CorrectionTag superseded={p.superseded} kind={p.correctionKind} /></Box> },
    { id: 'code', header: t('inpatient.procedures.serviceCode'), render: (p) => <span dir="ltr">{p.serviceCode}</span> },
    { id: 'notes', header: t('inpatient.common.notes'), render: (p) => p.notes ?? '—' },
  ];
  const cCols: Column<ConsumableResponse>[] = [
    { id: 'time', header: t('inpatient.common.time'), nowrap: true, render: (c) => <Box><Typography variant="body2">{formatDateTime(c.usedAtUtc, language)}</Typography><CorrectionTag superseded={c.superseded} kind={c.correctionKind} /></Box> },
    { id: 'code', header: t('inpatient.procedures.serviceCode'), render: (c) => <span dir="ltr">{c.serviceCode}</span> },
    { id: 'qty', header: t('inpatient.procedures.quantity'), numeric: true, render: (c) => c.quantity },
  ];

  return (
    <Stack spacing={2}>
      <ChartSection title={t('inpatient.detail.tabs.procedures')}
        action={canAdd ? <Button size="small" variant="contained" startIcon={<AddOutlined />} onClick={() => setDialog('procedure')}>{t('inpatient.procedures.record')}</Button> : undefined}>
        <ChartQueryState query={procedures}>
          {() => procedures.data!.length === 0 ? <Empty text={t('inpatient.procedures.empty')} /> : <DataTable columns={pCols} rows={procedures.data} getRowId={(p) => p.id} />}
        </ChartQueryState>
      </ChartSection>
      <ChartSection title={t('inpatient.procedures.consumables')}
        action={canAdd ? <Button size="small" variant="outlined" startIcon={<AddOutlined />} onClick={() => setDialog('consumable')}>{t('inpatient.procedures.addConsumable')}</Button> : undefined}>
        <ChartQueryState query={consumables}>
          {() => consumables.data!.length === 0 ? <Empty text={t('inpatient.procedures.noConsumables')} /> : <DataTable columns={cCols} rows={consumables.data} getRowId={(c) => c.id} />}
        </ChartQueryState>
      </ChartSection>
      {dialog && <RecordDialog kind={dialog} admissionId={a.id} procedures={procedures.data ?? []} onClose={() => setDialog(null)} />}
    </Stack>
  );
}

function RecordDialog({ kind, admissionId, procedures, onClose }: { kind: 'procedure' | 'consumable'; admissionId: string; procedures: ProcedureResponse[]; onClose: () => void }) {
  const { t } = useTranslation();
  const [code, setCode] = useState('');
  const [notes, setNotes] = useState('');
  const [at, setAt] = useState(toDateTimeInput());
  const [qty, setQty] = useState('1');
  const [proc, setProc] = useState('');
  const codeOk = CODE_PATTERN.test(code.trim());
  const q = numOrNull(qty);
  const save = useApiMutation<void, ProcedureResponse | ConsumableResponse>({
    mutationFn: () =>
      kind === 'procedure'
        ? inpatientApi.recordProcedure(admissionId, { serviceCode: code.trim(), notes: notes.trim() || null, performedAtUtc: fromDateTimeInput(at) })
        : inpatientApi.recordConsumable(admissionId, { serviceCode: code.trim(), quantity: q!, procedureRecordId: proc || null }),
    invalidate: [inpatientKeys.admission(admissionId)], errorCodes: INPATIENT_ERRORS,
    success: kind === 'procedure' ? 'inpatient.procedures.recorded' : 'inpatient.procedures.consumableRecorded', onSuccess: onClose,
  });
  const valid = codeOk && (kind === 'procedure' || (q !== null && q > 0 && q <= 10000));
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={kind === 'procedure' ? t('inpatient.procedures.record') : t('inpatient.procedures.addConsumable')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <TextField required label={t('inpatient.procedures.serviceCode')} value={code} onChange={(e) => setCode(e.target.value)} error={Boolean(code) && !codeOk}
            helperText={t('inpatient.procedures.serviceHint')} slotProps={{ htmlInput: { dir: 'ltr' } }} />
          {kind === 'procedure' ? (
            <>
              <TextField type="datetime-local" label={t('inpatient.procedures.performedAt')} value={at} onChange={(e) => setAt(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} />
              <TextField multiline minRows={2} label={t('inpatient.common.notes')} value={notes} onChange={(e) => setNotes(e.target.value.slice(0, 4000))} />
            </>
          ) : (
            <>
              <TextField required type="number" label={t('inpatient.procedures.quantity')} value={qty} onChange={(e) => setQty(e.target.value)} slotProps={{ htmlInput: { min: 0, max: 10000, step: 'any' } }} />
              <TextField select label={t('inpatient.procedures.linkedProcedure')} value={proc} onChange={(e) => setProc(e.target.value)}>
                <MenuItem value="">{t('inpatient.common.none')}</MenuItem>
                {procedures.filter((p) => !p.superseded && !p.correctionKind).map((p) => <MenuItem key={p.id} value={p.id}>{p.serviceCode}</MenuItem>)}
              </TextField>
            </>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!valid || save.isPending} onClick={() => save.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}
