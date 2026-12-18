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
} from '@mui/material';

/**
 * Reject dialog — the reason is REQUIRED (the backend returns 400 when it
 * is empty, contract §3.5). The dialog stays open on a failed submit so
 * the error toast stays visible next to the form.
 */
function rejectSchema(t: TFunction) {
  return z.object({
    reason: z.string().trim().min(1, t('consultation.reject.reasonRequired')),
  });
}

type RejectFormValues = z.infer<ReturnType<typeof rejectSchema>>;

interface RejectConsultationDialogProps {
  open: boolean;
  loading: boolean;
  onClose: () => void;
  onConfirm: (reason: string) => void;
}

export function RejectConsultationDialog({
  open,
  loading,
  onClose,
  onConfirm,
}: RejectConsultationDialogProps) {
  const { t } = useTranslation();
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<RejectFormValues>({
    resolver: zodResolver(rejectSchema(t)),
    defaultValues: { reason: '' },
  });

  return (
    <Dialog open={open} onClose={loading ? undefined : onClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('consultation.reject.title')} onClose={loading ? undefined : onClose} />
      <DialogContent>
        <form
          id="reject-consultation-form"
          noValidate
          onSubmit={(e) => void handleSubmit((v) => onConfirm(v.reason))(e)}
        >
          <TextField
            autoFocus
            fullWidth
            required
            multiline
            minRows={3}
            label={t('consultation.reject.reason')}
            autoComplete="off"
            error={Boolean(errors.reason)}
            helperText={errors.reason?.message}
            sx={{ mt: 1 }}
            {...register('reason')}
          />
        </form>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={loading} color="inherit">
          {t('common.cancel')}
        </Button>
        <Button
          type="submit"
          form="reject-consultation-form"
          variant="contained"
          color="error"
          disabled={loading}
        >
          {loading ? t('common.loading') : t('consultation.reject.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
