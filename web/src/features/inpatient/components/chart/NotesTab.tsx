import { useState } from 'react';
import { Box, Button, Stack, TextField, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { numericSx } from '@/shared/theme/theme';
import { inpatientApi, inpatientKeys, type AdmissionResponse, type ClinicalNoteResponse } from '../../api/inpatientApi';
import { useAdmissionPerms } from '../../hooks/useAdmissionPerms';
import { useInpatientContext } from '../../hooks/useInpatientContext';
import { INPATIENT_ERRORS } from '../inpatientUi';
import { ChartQueryState, ChartSection, CorrectionTag, Empty, useChartQuery } from './chartShared';

/** Clinical notes: a nurse writes nursing notes, a treating doctor progress notes (backend rule). */
export function NotesTab({ admission: a }: { admission: AdmissionResponse }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const ctx = useInpatientContext();
  const perms = useAdmissionPerms(a);
  const [text, setText] = useState('');
  const [voiding, setVoiding] = useState<ClinicalNoteResponse | null>(null);
  const notes = useChartQuery(inpatientKeys.chart(a.id, 'notes'), () => inpatientApi.notes(a.id));
  const kind = ctx.isNurse ? 'Nursing' : 'DoctorProgress';
  const inv = [inpatientKeys.admission(a.id)];

  const write = useApiMutation({
    mutationFn: () => inpatientApi.writeNote(a.id, { kind, text: text.trim() }),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.notes.written', onSuccess: () => setText(''),
  });
  const voidNote = useApiMutation({
    mutationFn: (v: { note: ClinicalNoteResponse; reason: string }) =>
      inpatientApi.writeNote(a.id, { kind: v.note.kind, text: v.note.text, correctsRecordId: v.note.id, correctionKind: 'EnteredInError', correctionReason: v.reason }),
    invalidate: inv, errorCodes: INPATIENT_ERRORS, success: 'inpatient.notes.written', onSuccess: () => setVoiding(null),
  });
  const canWriteThis = perms.recordCare && perms.open;

  return (
    <Stack spacing={2}>
      {canWriteThis && (
        <ChartSection first title={t(`inpatient.noteKind.${kind}`)}>
          <TextField fullWidth multiline minRows={3} label={t('inpatient.notes.text')} value={text} onChange={(e) => setText(e.target.value.slice(0, 8000))} />
          <Stack direction="row" sx={{ justifyContent: 'flex-end', mt: 1 }}>
            <Button variant="contained" disabled={!text.trim() || write.isPending} onClick={() => write.mutate()}>{t('inpatient.notes.write')}</Button>
          </Stack>
        </ChartSection>
      )}
      <ChartSection first={!canWriteThis} title={t('inpatient.detail.tabs.notes')} meta={notes.data && notes.data.length > 0 ? t('uiInpatient.notes.count', { count: notes.data.length }) : undefined}>
        <ChartQueryState query={notes}>
          {() => notes.data!.length === 0 ? <Empty text={canWriteThis ? t('uiInpatient.notes.emptyCanWrite') : t('inpatient.notes.empty')} /> : (
            <Box component="ol" sx={{ m: 0, p: 0, listStyle: 'none', borderTop: '1px solid', borderColor: 'divider' }}>
              {notes.data!.map((n) => (
                <Box component="li" key={n.id} sx={{ py: 1.25, borderBottom: '1px solid', borderColor: 'surface.line2', opacity: n.superseded ? 0.6 : 1 }}>
                  <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', mb: 0.5, gap: 1, flexWrap: 'wrap' }}>
                    <Stack direction="row" sx={{ alignItems: 'center', columnGap: 1.5, rowGap: 0.25, flexWrap: 'wrap', fontSize: 12.5 }}>
                      <Box component="span" sx={{ fontWeight: 600 }}>{t(`inpatient.noteKind.${n.kind}`)}</Box>
                      <Box component="span" sx={{ ...numericSx, color: 'text.secondary' }}>{formatDateTime(n.createdAtUtc, language)}</Box>
                      <Box component="span" sx={{ color: 'text.secondary' }}>{t(`nav.roles.${n.authorRole}`, { defaultValue: n.authorRole })}</Box>
                      <CorrectionTag superseded={n.superseded} kind={n.correctionKind} />
                    </Stack>
                    {n.authorUserId === ctx.userId && !n.superseded && !n.correctionKind && perms.recordCare && (
                      <Button size="small" onClick={() => setVoiding(n)}>{t('inpatient.notes.correct')}</Button>
                    )}
                  </Stack>
                  <Typography variant="body2" dir="auto" sx={{ whiteSpace: 'pre-wrap', textDecoration: n.correctionKind === 'EnteredInError' ? 'line-through' : 'none' }}>{n.text}</Typography>
                  {n.correctionReason && <Typography variant="caption" sx={{ display: 'block', color: 'text.secondary' }}>{t('inpatient.common.reason')}: {n.correctionReason}</Typography>}
                </Box>
              ))}
            </Box>
          )}
        </ChartQueryState>
      </ChartSection>
      <ReasonDialog open={Boolean(voiding)} title={t('inpatient.notes.correct')} hint={t('uiInpatient.notes.correctHint')} destructive loading={voidNote.isPending}
        onClose={() => setVoiding(null)} onConfirm={(reason) => voiding && voidNote.mutate({ note: voiding, reason })} />
    </Stack>
  );
}
