import { useEffect } from 'react';
import { Controller, useForm } from 'react-hook-form';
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
  DialogTitle,
  FormControl,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
} from '@mui/material';
import {
  CONSULTANT_ACCOUNT_STATUSES,
  consultantAccountStatusOf,
  type AdminConsultantResponse,
  type ConsultantAccountStatus,
  type UpdateConsultantStatusRequest,
} from '../api/adminConsultantApi';
import { MAX_REASON_LENGTH } from '../api/adminPayoutApi';

/**
 * Consultant ACCOUNT STATUS dialog (the file keeps its historical name).
 * Consultants have no subscription any more: PATCH
 * /api/admin/consultants/{id}/status takes `status` (Active | Suspended)
 * and a REQUIRED reason (≤1000, UpdateConsultantStatusRequestValidator).
 * The dialog stays open on a failed submit so the error toast stays next
 * to the form.
 */
function statusSchema(t: TFunction) {
  return z.object({
    status: z.enum(CONSULTANT_ACCOUNT_STATUSES as [ConsultantAccountStatus, ...ConsultantAccountStatus[]]),
    reason: z
      .string()
      .trim()
      .min(1, t('adminPayouts.common.reasonRequired'))
      .max(MAX_REASON_LENGTH),
  });
}

type StatusFormValues = z.infer<ReturnType<typeof statusSchema>>;

interface ConsultantStatusDialogProps {
  open: boolean;
  consultant: AdminConsultantResponse;
  /** The update is in flight — the dialog cannot be closed. */
  loading: boolean;
  onClose: () => void;
  onConfirm: (request: UpdateConsultantStatusRequest) => void;
}

export function ConsultantStatusDialog({ open, consultant, loading, onClose, onConfirm }: ConsultantStatusDialogProps) {
  const { t } = useTranslation();
  const current = consultantAccountStatusOf(consultant);
  // "Change status" means the other status: pre-select it.
  const proposed: ConsultantAccountStatus = current === 'Active' ? 'Suspended' : 'Active';
  const {
    register,
    control,
    handleSubmit,
    reset,
    watch,
    formState: { errors },
  } = useForm<StatusFormValues>({
    resolver: zodResolver(statusSchema(t)),
    defaultValues: { status: proposed, reason: '' },
  });
  const selected = watch('status');

  // Reused across rows: re-seed from the consultant every time it opens.
  useEffect(() => {
    if (open) reset({ status: proposed, reason: '' });
  }, [open, proposed, reset]);

  return (
    <Dialog open={open} onClose={loading ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {t('adminPayouts.status.title', { name: consultant.fullName ?? consultant.syndicateLicenseNumber })}
      </DialogTitle>
      <DialogContent>
        <Stack
          component="form"
          id="consultant-status-form"
          noValidate
          onSubmit={(e) => void handleSubmit((v) => onConfirm({ status: v.status, reason: v.reason.trim() }))(e)}
          sx={{ gap: 2, mt: 1 }}
        >
          <Alert severity="info">{t('adminPayouts.status.hint')}</Alert>
          <Controller
            name="status"
            control={control}
            render={({ field }) => (
              <FormControl fullWidth error={Boolean(errors.status)}>
                <InputLabel id="consultant-status-select">{t('adminPayouts.status.status')}</InputLabel>
                <Select labelId="consultant-status-select" label={t('adminPayouts.status.status')} {...field}>
                  {CONSULTANT_ACCOUNT_STATUSES.map((s) => (
                    <MenuItem key={s} value={s}>
                      {t(`adminPayouts.accountStatus.${s}`)}
                    </MenuItem>
                  ))}
                </Select>
              </FormControl>
            )}
          />
          {selected === current && <Alert severity="warning">{t('adminPayouts.status.unchanged')}</Alert>}
          <TextField
            fullWidth
            required
            multiline
            minRows={3}
            label={t('adminPayouts.status.reason')}
            error={Boolean(errors.reason)}
            helperText={errors.reason?.message ?? t('adminPayouts.common.reasonHint')}
            slotProps={{ htmlInput: { maxLength: MAX_REASON_LENGTH, dir: 'auto' } }}
            {...register('reason')}
          />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={loading} color="inherit">
          {t('common.cancel')}
        </Button>
        <Button
          type="submit"
          form="consultant-status-form"
          variant="contained"
          color={selected === 'Suspended' ? 'error' : 'primary'}
          disabled={loading}
        >
          {loading ? t('adminPayouts.status.submitting') : t('adminPayouts.status.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
