import { useId, useState, type ReactNode } from 'react';
import { Button, Dialog, DialogActions, DialogContent, DialogTitle, Stack, TextField } from '@mui/material';
import { useTranslation } from 'react-i18next';

interface ReasonDialogProps {
  open: boolean;
  title: string;
  label?: string;
  hint?: string;
  /** When false the text may be left blank (sent as null). Default true. */
  required?: boolean;
  confirmLabel?: string;
  destructive?: boolean;
  loading?: boolean;
  maxLength?: number;
  children?: ReactNode;
  onConfirm: (reason: string) => void;
  onClose: () => void;
}

/**
 * A confirmation that carries a free-text reason (audited actions,
 * cancellations, notes). The confirm stays disabled until a required
 * reason is typed; a blank required field says what is missing. A
 * character count appears near the limit.
 */
export function ReasonDialog({
  open, title, label, hint, required = true, confirmLabel, destructive, loading, maxLength = 1000, children, onConfirm, onClose,
}: ReasonDialogProps) {
  const { t } = useTranslation();
  const [reason, setReason] = useState('');
  const [touched, setTouched] = useState(false);
  const blank = reason.trim().length === 0;
  const titleId = `${useId()}-title`;
  const nearLimit = reason.length >= maxLength * 0.9;
  const close = () => {
    if (loading) return;
    setReason('');
    setTouched(false);
    onClose();
  };
  return (
    <Dialog open={open} onClose={close} fullWidth maxWidth="sm" aria-labelledby={titleId}>
      <DialogTitle id={titleId} sx={{ fontSize: 17, fontWeight: 600, textWrap: 'balance' }}>{title}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          {children}
          <TextField
            autoFocus
            multiline
            minRows={3}
            label={label ?? t('inpatient.common.reason')}
            value={reason}
            required={required}
            onChange={(e) => setReason(e.target.value.slice(0, maxLength))}
            onBlur={() => setTouched(true)}
            error={required && touched && blank}
            helperText={
              required && touched && blank
                ? t('inpatient.common.reasonRequired')
                : nearLimit
                  ? `${hint ? `${hint} ` : ''}${reason.length}/${maxLength}`
                  : hint
            }
          />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2.5, gap: 1 }}>
        <Button onClick={close} disabled={loading} variant="outlined" color="inherit">{t('inpatient.common.cancel')}</Button>
        <Button
          variant="contained"
          color={destructive ? 'error' : 'primary'}
          disabled={loading || (required && blank)}
          onClick={() => onConfirm(reason.trim())}
        >
          {confirmLabel ?? t('inpatient.common.confirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
