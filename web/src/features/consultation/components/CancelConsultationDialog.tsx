import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { z } from 'zod';
import {
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  TextField,
  Alert,
} from '@mui/material';

/**
 * Cancel dialog — the reason is REQUIRED (the backend returns 400 when
 * it is empty, repo backend 679a664 `CancelConsultation`). Same shape
 * as the reject dialog: the dialog stays open on a failed submit so
 * the error toast stays visible next to the form.
 */
function cancelSchema(t: TFunction) {
  return z.object({
    reason: z.string().trim().min(1, t('consultation.cancel.reasonRequired')),
  });
}

type CancelFormValues = z.infer<ReturnType<typeof cancelSchema>>;

/** The backend's 24-hour refund cutoff (`CancelConsultation`, repo backend 679a664). */
const REFUND_CUTOFF_MS = 24 * 60 * 60 * 1000;

/**
 * Which refund line the dialog shows, computed from the
 * consultation's scheduled start vs now — the same rule the backend
 * applies to a PATIENT cancellation: start >= 24h away -> the payment
 * goes to RefundPending; < 24h -> it stays Paid; no scheduled start
 * -> the generic rule text. Display-only: the dialog still only
 * requires the cancellation reason.
 *
 * NOTE: the backend treats a PROVIDER/admin cancellation as always
 * refund-eligible (`isRefundEligible = !isPatient || ...`), so for
 * the consultant cancelling from this dialog the "< 24h" line
 * describes the patient-side rule, not this cancellation's outcome.
 */
function refundNoteKey(
  scheduledStartUtc: string | null,
): 'refundEligible' | 'refundNotEligible' | 'refundRule' {
  if (!scheduledStartUtc) return 'refundRule';
  const start = new Date(scheduledStartUtc).getTime();
  if (Number.isNaN(start)) return 'refundRule';
  return start - Date.now() >= REFUND_CUTOFF_MS ? 'refundEligible' : 'refundNotEligible';
}

interface CancelConsultationDialogProps {
  open: boolean;
  loading: boolean;
  /** The consultation's scheduled start (null when unscheduled) — drives the refund info line. */
  scheduledStartUtc: string | null;
  onClose: () => void;
  onConfirm: (reason: string) => void;
}

export function CancelConsultationDialog({
  open,
  loading,
  scheduledStartUtc,
  onClose,
  onConfirm,
}: CancelConsultationDialogProps) {
  const { t } = useTranslation();
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<CancelFormValues>({
    resolver: zodResolver(cancelSchema(t)),
    defaultValues: { reason: '' },
  });

  const refundKey = refundNoteKey(scheduledStartUtc);

  return (
    <Dialog open={open} onClose={loading ? undefined : onClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('consultation.cancel.title')} onClose={loading ? undefined : onClose} />
      <DialogContent>
        <Alert severity={refundKey === 'refundNotEligible' ? 'warning' : 'info'} variant="outlined" sx={{ mt: 1 }}>
          {t(`consultation.cancel.${refundKey}`)}
        </Alert>
        <form
          id="cancel-consultation-form"
          noValidate
          onSubmit={(e) => void handleSubmit((v) => onConfirm(v.reason))(e)}
        >
          <TextField
            autoFocus
            fullWidth
            required
            multiline
            minRows={3}
            label={t('consultation.cancel.reason')}
            autoComplete="off"
            slotProps={{ htmlInput: { maxLength: 1000 } }}
            error={Boolean(errors.reason)}
            helperText={errors.reason?.message}
            sx={{ mt: 1 }}
            {...register('reason')}
          />
        </form>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={loading} color="inherit">
          {t('uiConsult.cancel.keep')}
        </Button>
        <Button
          type="submit"
          form="cancel-consultation-form"
          variant="contained"
          color="error"
          disabled={loading}
        >
          {loading ? t('common.loading') : t('consultation.cancel.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
