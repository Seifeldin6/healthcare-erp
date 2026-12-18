import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
import { Box, Button, Dialog, DialogActions, DialogContent, Grid, Stack, TextField, Typography } from '@mui/material';
import AddOutlined from '@mui/icons-material/AddOutlined';
import { useTranslation } from 'react-i18next';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { inpatientApi, inpatientKeys, type AdmissionResponse, type WardTaskResponse } from '../../api/inpatientApi';
import { useAdmissionPerms } from '../../hooks/useAdmissionPerms';
import { INPATIENT_ERRORS, fromDateTimeInput } from '../inpatientUi';
import { ChartQueryState, ChartSection, Empty, useChartQuery } from './chartShared';

export function TasksTab({ admission: a }: { admission: AdmissionResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const perms = useAdmissionPerms(a);
  const [adding, setAdding] = useState(false);
  const [cancelling, setCancelling] = useState<WardTaskResponse | null>(null);
  const tasks = useChartQuery(inpatientKeys.chart(a.id, 'tasks'), () => inpatientApi.tasks(a.id));
  const inv = [inpatientKeys.admission(a.id)];
  const complete = useApiMutation({
    mutationFn: (task: WardTaskResponse) => inpatientApi.completeTask(a.id, task.id),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.tasks.completed',
  });
  const cancel = useApiMutation({
    mutationFn: (v: { task: WardTaskResponse; reason: string }) => inpatientApi.cancelTask(a.id, v.task.id, v.reason),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.tasks.cancelled', onSuccess: () => setCancelling(null),
  });

  const cols: Column<WardTaskResponse>[] = [
    {
      id: 'title', header: t('inpatient.tasks.title'),
      render: (x) => (
        <Box>
          <Typography variant="body2" sx={{ fontWeight: 600 }}>{x.title}</Typography>
          {x.details && <Typography variant="caption" dir="auto" sx={{ color: 'text.secondary' }}>{x.details}</Typography>}
          {x.cancelReason && <Typography variant="caption" sx={{ display: 'block', color: 'text.secondary' }}>{t('inpatient.common.reason')}: {x.cancelReason}</Typography>}
        </Box>
      ),
    },
    { id: 'due', header: t('inpatient.tasks.due'), nowrap: true, render: (x) => formatDateTime(x.dueAtUtc, language) },
    { id: 'shift', header: t('inpatient.tasks.shift'), render: (x) => x.shiftCode ?? '—' },
    { id: 'status', header: t('inpatient.common.status'), render: (x) => <StatusBadge tone={x.status === 'Done' ? 'success' : x.status === 'Open' ? 'warning' : 'neutral'} label={t(`inpatient.taskStatus.${x.status}`)} /> },
    {
      id: 'act', header: '', align: 'end',
      render: (x) => x.status === 'Open' && perms.recordCare ? (
        <Stack direction="row" spacing={1} sx={{ justifyContent: 'flex-end' }}>
          <Button size="small" variant="contained" disabled={complete.isPending} onClick={() => complete.mutate(x)}>{t('inpatient.tasks.complete')}</Button>
          <Button size="small" onClick={() => setCancelling(x)}>{t('inpatient.common.cancel')}</Button>
        </Stack>
      ) : null,
    },
  ];

  return (
    <>
      <ChartSection
        title={t('inpatient.detail.tabs.tasks')}
        action={perms.recordCare && perms.open ? <Button size="small" variant="contained" startIcon={<AddOutlined />} onClick={() => setAdding(true)}>{t('inpatient.tasks.add')}</Button> : undefined}
      >
        <ChartQueryState query={tasks}>
          {() => tasks.data!.length === 0 ? <Empty text={t('inpatient.tasks.empty')} /> : <DataTable columns={cols} rows={tasks.data} getRowId={(x) => x.id} />}
        </ChartQueryState>
      </ChartSection>
      {adding && <AddTaskDialog admissionId={a.id} onClose={() => setAdding(false)} />}
      <ReasonDialog open={Boolean(cancelling)} title={t('inpatient.tasks.cancelTitle')} destructive loading={cancel.isPending}
        onClose={() => setCancelling(null)} onConfirm={(reason) => cancelling && cancel.mutate({ task: cancelling, reason })} />
    </>
  );
}

function AddTaskDialog({ admissionId, onClose }: { admissionId: string; onClose: () => void }) {
  const { t } = useTranslation();
  const [title, setTitle] = useState('');
  const [details, setDetails] = useState('');
  const [due, setDue] = useState('');
  const [shift, setShift] = useState('');
  const save = useApiMutation({
    mutationFn: () => inpatientApi.createTask(admissionId, { title: title.trim(), details: details.trim() || null, dueAtUtc: fromDateTimeInput(due), shiftCode: shift.trim() || null }),
    invalidate: [inpatientKeys.admission(admissionId)], errorCodes: INPATIENT_ERRORS, success: 'inpatient.tasks.added', onSuccess: onClose,
  });
  return (
    <Dialog open onClose={() => !save.isPending && onClose()} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('inpatient.tasks.add')} onClose={() => !save.isPending && onClose()} />
      <DialogContent>
        <Grid container spacing={2} sx={{ pt: 1 }}>
          <Grid size={12}><TextField fullWidth required label={t('inpatient.tasks.title')} value={title} onChange={(e) => setTitle(e.target.value.slice(0, 256))} /></Grid>
          <Grid size={12}><TextField fullWidth multiline minRows={2} label={t('inpatient.tasks.details')} value={details} onChange={(e) => setDetails(e.target.value.slice(0, 2000))} /></Grid>
          <Grid size={{ xs: 12, sm: 7 }}><TextField fullWidth type="datetime-local" label={t('inpatient.tasks.due')} value={due} onChange={(e) => setDue(e.target.value)} slotProps={{ inputLabel: { shrink: true } }} /></Grid>
          <Grid size={{ xs: 12, sm: 5 }}><TextField fullWidth label={t('inpatient.tasks.shift')} value={shift} onChange={(e) => setShift(e.target.value.slice(0, 20))} /></Grid>
        </Grid>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={save.isPending}>{t('inpatient.common.cancel')}</Button>
        <Button variant="contained" disabled={!title.trim() || save.isPending} onClick={() => save.mutate()}>{t('inpatient.common.save')}</Button>
      </DialogActions>
    </Dialog>
  );
}
