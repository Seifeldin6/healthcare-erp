import { useId } from 'react';
import { Button, Dialog, DialogActions, DialogContent, DialogContentText, DialogTitle } from '@mui/material';
import { useTranslation } from 'react-i18next';

interface ConfirmDialogProps {
  open: boolean;
  title: string;
  message: string;
  confirmLabel?: string;
  cancelLabel?: string;
  destructive?: boolean;
  loading?: boolean;
  onConfirm: () => void;
  onClose: () => void;
}

/**
 * Small confirm dialog (same props as before). Destructive actions must go
 * through it: the confirm button turns alarm-red and the title should name
 * the action ("Cancel this booking?"), the message what happens next.
 * The overlay look (one crisp shadow + 1px border) comes from the theme.
 */
export function ConfirmDialog({
  open,
  title,
  message,
  confirmLabel,
  cancelLabel,
  destructive,
  loading,
  onConfirm,
  onClose,
}: ConfirmDialogProps) {
  const { t } = useTranslation();
  const uid = useId();
  const titleId = `${uid}-title`;
  const descId = `${uid}-desc`;
  return (
    <Dialog
      open={open}
      onClose={loading ? undefined : onClose}
      maxWidth="xs"
      fullWidth
      aria-labelledby={titleId}
      aria-describedby={descId}
    >
      <DialogTitle id={titleId} sx={{ fontSize: 17, fontWeight: 600, textWrap: 'balance' }}>{title}</DialogTitle>
      <DialogContent>
        <DialogContentText id={descId} sx={{ fontSize: 14, color: 'text.secondary' }}>{message}</DialogContentText>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2.5, gap: 1 }}>
        {/* Destructive: focus starts on Cancel, so Enter never confirms by accident. */}
        <Button onClick={onClose} disabled={loading} variant="outlined" color="inherit" autoFocus={Boolean(destructive)}>
          {cancelLabel ?? t('common.cancel')}
        </Button>
        <Button onClick={onConfirm} disabled={loading} variant="contained" color={destructive ? 'error' : 'primary'} autoFocus={!destructive}>
          {confirmLabel ?? t('common.confirm')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
