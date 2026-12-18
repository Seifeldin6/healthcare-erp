import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { z } from 'zod';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  TextField,
  Typography,
} from '@mui/material';
import { useUiStore } from '@/app/store/uiStore';
import { formatFee } from '@/shared/utils/format';

/**
 * Accept dialog — the fee is prefilled with the consultation's
 * `agreedFeeAmount` and must be >= 0 (BACKEND_FIXES.md #8: the backend
 * accepts any fee, including negative, so the UI enforces the range).
 * Fee 0 = a free consultation: the dialog shows the "free consultation"
 * label and the detail page shows the same label + a free note instead
 * of "chat opens after payment". The fee is the amount the patient will
 * be asked to pay; changing it here re-locks the agreed fee.
 */
function acceptSchema(t: TFunction) {
  return z.object({
    // Plain z.number() (not coerce): the field registers with valueAsNumber,
    // so an empty/invalid value arrives as NaN and fails.
    fee: z
      .number({ error: t('consultation.accept.feeInvalid') })
      .finite(t('consultation.accept.feeInvalid'))
      .min(0, t('consultation.accept.feeInvalid')),
  });
}

type AcceptFormValues = z.infer<ReturnType<typeof acceptSchema>>;

interface AcceptConsultationDialogProps {
  open: boolean;
  agreedFeeAmount: number;
  loading: boolean;
  onClose: () => void;
  onConfirm: (fee: number) => void;
}

export function AcceptConsultationDialog({
  open,
  agreedFeeAmount,
  loading,
  onClose,
  onConfirm,
}: AcceptConsultationDialogProps) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const {
    register,
    handleSubmit,
    watch,
    formState: { errors },
  } = useForm<AcceptFormValues>({
    resolver: zodResolver(acceptSchema(t)),
    defaultValues: { fee: agreedFeeAmount },
  });
  // Fee 0 = free consultation — show the label live as the pharmacist types.
  const feeValue = watch('fee');

  return (
    <Dialog open={open} onClose={loading ? undefined : onClose} fullWidth maxWidth="xs">
      <FormDialogHeader title={t('consultation.accept.title')} onClose={loading ? undefined : onClose} />
      <DialogContent>
        <Typography variant="body2" sx={{ mb: 2, color: 'text.secondary' }}>
          {t('consultation.accept.currentFee', { amount: formatFee(agreedFeeAmount, language) })}
        </Typography>
        <form
          id="accept-consultation-form"
          noValidate
          onSubmit={(e) => void handleSubmit((v) => onConfirm(v.fee))(e)}
        >
          <TextField
            autoFocus
            fullWidth
            type="number"
            label={t('consultation.accept.fee')}
            autoComplete="off"
            error={Boolean(errors.fee)}
            helperText={errors.fee?.message}
            slotProps={{ htmlInput: { min: 0, step: 0.01, inputMode: 'decimal', dir: 'ltr' } }}
            {...register('fee', { valueAsNumber: true })}
          />
        </form>
        {feeValue === 0 && (
          <Alert severity="success" variant="outlined" sx={{ mt: 2 }}>
            {t('consultation.accept.freeLabel')}
          </Alert>
        )}
        <Alert severity="info" variant="outlined" sx={{ mt: 2 }}>
          {t('consultation.accept.feeNote')}
        </Alert>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={loading} color="inherit">
          {t('common.cancel')}
        </Button>
        <Button type="submit" form="accept-consultation-form" variant="contained" disabled={loading}>
          {loading ? t('common.loading') : t('consultation.accept.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
