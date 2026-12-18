import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useEffect, useState, type ReactNode } from 'react';
import { Alert, Box, Button, Dialog, DialogActions, DialogContent, Stack, TextField, Typography } from '@mui/material';
import ContentCopyOutlined from '@mui/icons-material/ContentCopyOutlined';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { useToast } from '@/shared/components/toastContext';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { readoutSx, tokens } from '@/shared/theme/theme';
import { REFUND_CODE_ISSUE_ERRORS } from '@/shared/i18n/locales/modules/refundCodes';

/** Approval codes are 6 digits. */
export const APPROVAL_CODE_LENGTH = 6;

/** Keeps digits only, at most 6. */
export const normalizeApprovalCode = (v: string): string => v.replace(/\D/g, '').slice(0, APPROVAL_CODE_LENGTH);

/** Reception's code field (shown where a refund may need a code; the backend decides whether it does). */
export function ApprovalCodeInput({ value, onChange, disabled }: { value: string; onChange: (v: string) => void; disabled?: boolean }) {
  const { t } = useTranslation();
  return (
    <TextField
      fullWidth
      label={t('refundCodes.input.label')}
      helperText={t('refundCodes.input.hint')}
      value={value}
      disabled={disabled}
      onChange={(e) => onChange(normalizeApprovalCode(e.target.value))}
      autoComplete="one-time-code"
      slotProps={{
        htmlInput: {
          dir: 'ltr',
          inputMode: 'numeric',
          maxLength: APPROVAL_CODE_LENGTH,
          'data-testid': 'approval-code-input',
          style: { fontVariantNumeric: 'tabular-nums', letterSpacing: '0.2em' },
        },
      }}
    />
  );
}

/** Whole seconds left until `expiresAtUtc`, ticking every second; 0 once expired. */
export function useSecondsLeft(expiresAtUtc: string | null): number {
  const target = expiresAtUtc ? Date.parse(expiresAtUtc) : NaN;
  const calc = () => (Number.isNaN(target) ? 0 : Math.max(0, Math.ceil((target - Date.now()) / 1000)));
  const [left, setLeft] = useState(calc);
  useEffect(() => {
    setLeft(calc());
    if (Number.isNaN(target)) return undefined;
    const id = window.setInterval(() => {
      const next = Math.max(0, Math.ceil((target - Date.now()) / 1000));
      setLeft(next);
      if (next === 0) window.clearInterval(id);
    }, 1000);
    return () => window.clearInterval(id);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [target]);
  return left;
}

/** m:ss */
export const formatCountdown = (seconds: number): string =>
  `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;

export interface IssuedApprovalCode { code: string; expiresAtUtc: string }

interface IssueDialogProps {
  /** Body of the confirm step. */
  body: ReactNode;
  /** Shown under the code (amount, patient...). */
  detail?: ReactNode;
  issue: () => Promise<IssuedApprovalCode>;
  onClose: () => void;
  /** Query keys are not touched: issuing changes nothing on screen. */
  errorCodes?: Record<string, string>;
}

/**
 * Two steps in one dialog: confirm, then the issued code shown large with a
 * live countdown and a single-use note. The code is never retrievable again;
 * closing the dialog discards it.
 */
export function IssueApprovalCodeDialog({ body, detail, issue, onClose, errorCodes }: IssueDialogProps) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const { notify } = useToast();
  const [issued, setIssued] = useState<IssuedApprovalCode | null>(null);
  const mutation = useApiMutation<void, IssuedApprovalCode>({
    mutationFn: issue,
    errorCodes: errorCodes ?? REFUND_CODE_ISSUE_ERRORS,
    onSuccess: (r) => setIssued(r),
  });
  const left = useSecondsLeft(issued?.expiresAtUtc ?? null);
  const notEnabled = mutation.error instanceof ApiError && mutation.error.code === 'APPROVAL_CODE_NOT_ENABLED';
  const expired = issued !== null && left === 0;

  const copy = async () => {
    if (!issued) return;
    try {
      await navigator.clipboard.writeText(issued.code);
      notify(t('refundCodes.issue.copied'));
    } catch {
      /* clipboard blocked: the code stays visible for manual copy */
    }
  };

  if (issued) {
    return (
      <Dialog open fullWidth maxWidth="xs" onClose={onClose} data-testid="approval-code-issued">
        <FormDialogHeader title={t('refundCodes.issue.codeTitle')} onClose={onClose} />
        <DialogContent>
          <Stack spacing={2}>
            <Alert severity="warning">{t('refundCodes.issue.singleUse')}</Alert>
            <Typography id="issued-code-label" variant="body2" sx={{ color: 'text.secondary', mb: -1.5 }}>
              {t('refundCodes.issue.codeLabel')}
            </Typography>
            <Box
              dir="ltr"
              role="group"
              aria-labelledby="issued-code-label"
              data-testid="approval-code-value"
              sx={{
                ...readoutSx,
                py: 2,
                borderRadius: tokens.radius,
                border: '1px solid',
                borderColor: 'surface.frame',
                bgcolor: 'surface.sunk',
                textAlign: 'center',
                fontSize: tokens.readoutSize.xl,
                userSelect: 'all',
                opacity: expired ? 0.5 : 1,
              }}
            >
              {issued.code}
            </Box>
            {detail}
            <Typography
              variant="body2"
              role="timer"
              aria-live="off"
              data-testid="approval-code-countdown"
              sx={{ color: expired ? 'error.main' : 'text.secondary', fontWeight: 600 }}
            >
              {expired ? (
                t('refundCodes.issue.expired')
              ) : (
                // LRI..PDI keeps m:ss in order inside Arabic text.
                t('refundCodes.issue.expiresIn', { time: `\u2066${formatCountdown(left)}\u2069` })
              )}
            </Typography>
            <Typography variant="caption" sx={{ color: 'text.secondary', mt: -1 }}>
              {t('refundCodes.issue.expiresAt', { time: formatDateTime(issued.expiresAtUtc, language) })}
            </Typography>
          </Stack>
        </DialogContent>
        <DialogActions sx={{ px: 3, pb: 2 }}>
          {expired ? (
            <Button onClick={() => { setIssued(null); mutation.reset(); }}>{t('refundCodes.issue.again')}</Button>
          ) : (
            <Button startIcon={<ContentCopyOutlined />} onClick={() => void copy()}>{t('refundCodes.issue.copy')}</Button>
          )}
          <Button variant="contained" onClick={onClose}>{t('refundCodes.issue.close')}</Button>
        </DialogActions>
      </Dialog>
    );
  }

  return (
    <Dialog open fullWidth maxWidth="sm" onClose={() => !mutation.isPending && onClose()}>
      <FormDialogHeader title={t('refundCodes.issue.title')} onClose={() => !mutation.isPending && onClose()} />
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 0.5 }}>
          <Typography variant="body2" sx={{ color: 'text.secondary' }}>{body}</Typography>
          {notEnabled && (
            <Alert severity="info">
              {t('refundCodes.issue.notEnabled', { mode: t('tenantAdmin.refunds.ReceptionWithApprovalCode') })}
            </Alert>
          )}
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={mutation.isPending} variant="outlined">{t('refundCodes.issue.cancel')}</Button>
        <Button variant="contained" disabled={mutation.isPending || notEnabled} onClick={() => mutation.mutate()}>
          {mutation.isPending ? t('common.loading') : t('refundCodes.issue.confirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
