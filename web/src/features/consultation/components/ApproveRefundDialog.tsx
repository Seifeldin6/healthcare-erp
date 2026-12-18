import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useEffect, useState } from 'react';
import {
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  TextField,
  Typography,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import { useUiStore } from '@/app/store/uiStore';
import { formatFee } from '@/shared/utils/format';
import type { AdminPaymentResponse } from '@/features/admin/api/adminPaymentApi';

/**
 * Approve-refund dialog — the reason is OPTIONAL (the backend falls
 * back to the payment's refund / manual-review reason when none is
 * given, `RefundEndpoints.ExecuteAtomicRefundAsync`). The confirm
 * text names the amount: the refund cannot be undone. The dialog
 * stays open on a failed submit so the error toast stays visible
 * next to the form (same shape as CancelConsultationDialog).
 */
interface ApproveRefundDialogProps {
  open: boolean;
  payment: AdminPaymentResponse | null;
  loading: boolean;
  onClose: () => void;
  onConfirm: (reason: string | null) => void;
}

export function ApproveRefundDialog({
  open,
  payment,
  loading,
  onClose,
  onConfirm,
}: ApproveRefundDialogProps) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [reason, setReason] = useState('');

  // A fresh, empty reason every time the dialog opens — never the
  // previous payment's text.
  useEffect(() => {
    if (open) setReason('');
  }, [open ]);

  const amount = payment ? formatFee(payment.amount, language) : '—';

  return (
    <Dialog open={open} onClose={loading ? undefined : onClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('consultation.payments.approveTitle')} onClose={loading ? undefined : onClose} />
      <DialogContent>
        <Typography variant="body2" sx={{ mb: 2, color: 'text.secondary' }}>
          {t('consultation.payments.approveBody', { amount })}
        </Typography>
        <TextField
          autoFocus
          fullWidth
          multiline
          minRows={2}
          name="refundReason"
          autoComplete="off"
          label={t('consultation.payments.reason')}
          helperText={t('consultation.payments.reasonOptional')}
          value={reason}
          onChange={(e) => setReason(e.target.value)}
        />
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={loading} color="inherit">
          {t('common.cancel')}
        </Button>
        <Button
          variant="contained"
          color="error"
          disabled={loading}
          onClick={() => onConfirm(reason.trim() ? reason.trim() : null)}
        >
          {loading ? t('common.loading') : t('consultation.payments.approveRefund')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
