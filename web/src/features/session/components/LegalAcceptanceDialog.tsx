import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useEffect, useState } from 'react';
import {
  Box,
  Button,
  Checkbox,
  Collapse,
  Dialog,
  DialogActions,
  DialogContent,
  DialogContentText,
  FormControlLabel,
  Stack,
  Typography,
} from '@mui/material';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useAuthStore } from '@/app/store/authStore';
import { useUiStore } from '@/app/store/uiStore';
import { onLegalRequired } from '@/shared/api/legalSignal';
import { useToast } from '@/shared/components/toastContext';
import { formatDate } from '@/shared/utils/format';
import { numericSx, tokens } from '@/shared/theme/theme';
import { sessionApi, sessionKeys, type PendingLegalDocument } from '../api/sessionApi';

function DocumentBody({ doc }: { doc: PendingLegalDocument }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const version = useQuery({
    queryKey: ['session', 'legal', 'version', doc.documentId, doc.versionNumber],
    queryFn: () => sessionApi.getLegalVersion(doc.documentId, doc.versionNumber),
    staleTime: Infinity,
  });
  if (version.isLoading) return <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('session.legal.loadingText')}</Typography>;
  if (version.isError || !version.data) return <Typography variant="body2" sx={{ color: 'status.alarm' }}>{t('errors.generic')}</Typography>;
  const body = language === 'ar' ? version.data.bodyAr : version.data.bodyEn;
  return (
    <Box
      dir={language === 'ar' ? 'rtl' : 'ltr'}
      sx={{
        maxHeight: 260, overflowY: 'auto', p: 1.5, bgcolor: 'surface.sunk', border: '1px solid', borderColor: 'divider', borderRadius: tokens.radius,
        whiteSpace: 'pre-wrap', fontSize: 13.5, lineHeight: 1.7,
      }}
      tabIndex={0}
    >
      {version.data.isPlaceholder && (
        <Typography variant="caption" component="div" sx={{ mb: 1, color: 'status.warn' }}>
          {t('session.legal.placeholder')}
        </Typography>
      )}
      {body}
    </Box>
  );
}

/**
 * Pending legal documents (API_Integration_Guide §8.1). Checked once per
 * session and again whenever the backend refuses an action with
 * 403 LEGAL_ACCEPTANCE_REQUIRED (the HTTP client raises a signal). Staff
 * accept with channel `WebPortal`. "Later" closes the dialog: only new
 * activity is blocked, clinical and front-desk work never is.
 */
export function LegalAcceptanceDialog() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const role = useAuthStore((s) => s.user?.role ?? null);
  const qc = useQueryClient();
  const { notify } = useToast();
  const [dismissed, setDismissed] = useState(false);
  const [agreed, setAgreed] = useState(false);
  const [open, setOpen] = useState<string | null>(null);

  const enabled = Boolean(role) && role !== 'SuperAdmin';
  const pending = useQuery({
    queryKey: sessionKeys.legalPending,
    queryFn: () => sessionApi.getLegalPending(),
    enabled,
    staleTime: 5 * 60_000,
  });

  useEffect(
    () =>
      onLegalRequired(() => {
        setDismissed(false);
        void qc.invalidateQueries({ queryKey: sessionKeys.legalPending });
      }),
    [qc],
  );

  const accept = useMutation({
    mutationFn: (ids: string[]) => sessionApi.acceptLegal(ids, language),
    onSuccess: (res) => {
      qc.setQueryData(sessionKeys.legalPending, res.pending);
      setAgreed(false);
      notify(t('session.legal.accepted'));
    },
    onError: (e) => notify(e instanceof Error ? e.message : t('errors.generic'), 'error'),
  });

  const docs = (pending.data?.documents ?? []).filter((d) => d.kind === 'Acceptance');
  if (!enabled || dismissed || docs.length === 0) return null;

  return (
    <Dialog open maxWidth="sm" fullWidth aria-labelledby="legal-title" onClose={() => setDismissed(true)}>
      <FormDialogHeader title={t('session.legal.title')} onClose={() => setDismissed(true)} id="legal-title" />
      <DialogContent>
        <DialogContentText sx={{ mb: 2 }}>{t('session.legal.body')}</DialogContentText>
        <Box sx={{ borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'divider' }}>
          {docs.map((d) => (
            <Box key={d.documentVersionId} sx={{ py: 1.5, '& + &': { borderTop: '1px solid', borderColor: 'surface.line2' } }}>
              <Stack direction="row" sx={{ alignItems: 'center', gap: 1, flexWrap: 'wrap' }}>
                <Typography sx={{ fontWeight: 600, fontSize: 14, flex: 1, minWidth: 160 }}>
                  {language === 'ar' ? d.titleAr : d.titleEn}
                </Typography>
                <Box component="span" dir="ltr" sx={{ ...numericSx, fontSize: 12.5, color: 'text.secondary' }}>
                  v{d.versionNumber}
                </Box>
                <Typography variant="caption" dir="ltr" sx={{ ...numericSx, color: 'text.secondary' }}>
                  {formatDate(d.effectiveAtUtc, language)}
                </Typography>
                <Button size="small" onClick={() => setOpen(open === d.documentVersionId ? null : d.documentVersionId)}>
                  {open === d.documentVersionId ? t('session.legal.hide') : t('session.legal.view')}
                </Button>
              </Stack>
              <Typography variant="caption" sx={{ color: 'text.secondary' }}>
                {t(`session.legal.requiredFor.${d.requiredFor}`, { defaultValue: d.requiredFor })}
              </Typography>
              <Collapse in={open === d.documentVersionId} unmountOnExit>
                <Box sx={{ mt: 1 }}>
                  <DocumentBody doc={d} />
                </Box>
              </Collapse>
            </Box>
          ))}
        </Box>
        <FormControlLabel
          sx={{ mt: 2 }}
          control={<Checkbox checked={agreed} onChange={(e) => setAgreed(e.target.checked)} />}
          label={t('session.legal.agree')}
        />
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button variant="outlined" onClick={() => setDismissed(true)} disabled={accept.isPending}>
          {t('session.legal.later')}
        </Button>
        <Button
          variant="contained"
          disabled={!agreed || accept.isPending}
          onClick={() => accept.mutate(docs.map((d) => d.documentVersionId))}
        >
          {t('session.legal.accept')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
