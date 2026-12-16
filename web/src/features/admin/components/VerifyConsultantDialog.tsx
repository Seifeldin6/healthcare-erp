import { useEffect } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { z } from 'zod';
import {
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
import type { ConsultantResponse } from '@/features/consultation/api/consultantApi';
import type { VerifyConsultantRequest } from '../api/adminConsultantApi';

/**
 * License-verify validation. POST /api/admin/consultants/{id}/verify
 * (`AdminConsultantEndpoints.cs`) requires a reason for approve AND reject
 * (`VerifyConsultantRequestValidator` → RequiredReason, ≤1000) and writes
 * it to the audit log, so the reason is required here for both decisions.
 * The dialog stays open on a failed submit so the error toast stays next
 * to the form.
 */
function verifySchema(t: TFunction) {
  return z
    .object({
      decision: z.enum(['approve', 'reject'] as const),
      reason: z.string(),
    })
    .superRefine((v, ctx) => {
      if (v.reason.trim().length === 0) {
        ctx.addIssue({
          code: 'custom',
          path: ['reason'],
          message: t('admin.history.verifyDialog.reasonRequired'),
        });
      }
    });
}

type VerifyFormValues = z.infer<ReturnType<typeof verifySchema>>;

interface VerifyConsultantDialogProps {
  open: boolean;
  /** The consultant being verified — shown in the title context only; the dialog decides approve/reject + reason. */
  consultant: ConsultantResponse;
  /** The verify mutation is in flight — the dialog cannot be closed. */
  loading: boolean;
  onClose: () => void;
  onConfirm: (request: VerifyConsultantRequest) => void;
}

export function VerifyConsultantDialog({
  open,
  consultant,
  loading,
  onClose,
  onConfirm,
}: VerifyConsultantDialogProps) {
  const { t } = useTranslation();
  const {
    register,
    control,
    handleSubmit,
    reset,
    watch,
    formState: { errors },
  } = useForm<VerifyFormValues>({
    resolver: zodResolver(verifySchema(t)),
    defaultValues: { decision: 'approve', reason: '' },
  });

  const decision = watch('decision');

  // The dialog is reused across rows: re-seed the form every time it
  // opens, so verifying a second consultant never shows the first
  // one's decision/reason.
  useEffect(() => {
    if (open) reset({ decision: 'approve', reason: '' });
  }, [open, reset]);

  return (
    <Dialog open={open} onClose={loading ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {t('admin.history.verifyDialog.title')} — {consultant.fullName ?? consultant.syndicateLicenseNumber}
      </DialogTitle>
      <DialogContent>
        <Stack
          component="form"
          id="verify-consultant-form"
          noValidate
          onSubmit={(e) =>
            void handleSubmit((v) =>
              onConfirm({
                approve: v.decision === 'approve',
                reason: v.reason.trim(),
              }),
            )(e)
          }
          sx={{ gap: 2, mt: 1 }}
        >
          <Controller
            name="decision"
            control={control}
            render={({ field }) => (
              <FormControl fullWidth error={Boolean(errors.decision)}>
                <InputLabel id="verify-consultant-decision">
                  {t('admin.history.verifyDialog.decision')}
                </InputLabel>
                <Select
                  labelId="verify-consultant-decision"
                  label={t('admin.history.verifyDialog.decision')}
                  {...field}
                >
                  <MenuItem value="approve">{t('admin.history.verifyDialog.approve')}</MenuItem>
                  <MenuItem value="reject">{t('admin.history.verifyDialog.reject')}</MenuItem>
                </Select>
              </FormControl>
            )}
          />
          <TextField
            fullWidth
            required
            multiline
            minRows={3}
            label={t('admin.history.verifyDialog.reason')}
            error={Boolean(errors.reason)}
            helperText={errors.reason?.message ?? t('admin.history.verifyDialog.reasonHint')}
            slotProps={{ htmlInput: { maxLength: 1000, dir: 'auto' } }}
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
          form="verify-consultant-form"
          variant="contained"
          color={decision === 'reject' ? 'error' : 'primary'}
          disabled={loading}
        >
          {loading
            ? t('admin.history.verifyDialog.submitting')
            : t('admin.history.verifyDialog.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
