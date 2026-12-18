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
  Grid,
  Stack,
  TextField,
} from '@mui/material';
import type { AdminUserResponse, CreateSuperadminRequest } from '../api/adminSuperadminApi';
import { createSuperadminErrorKey, useCreateSuperadmin } from '../hooks/useAdminSuperadmins';

/**
 * Create-superadmin validation (repo backend 679a664,
 * `AdminEndpoints.cs` — the endpoint only requires the four fields
 * non-empty):
 * - fullName / email / phone: required (email must look like an
 *   email). Phone is required-only on purpose: international numbers
 *   must never be blocked by a digit-count rule.
 * - password: min 6 (the console's convention for member passwords).
 * - reason: optional audit reason, sent as null when empty.
 */
function createSuperadminFormSchema(t: TFunction) {
  return z.object({
    fullName: z.string().trim().min(1, t('admin.superadmins.validation.required')),
    email: z
      .string()
      .trim()
      .min(1, t('admin.superadmins.validation.required'))
      .email(t('admin.superadmins.validation.email')),
    phoneNumber: z.string().trim().min(1, t('admin.superadmins.validation.required')),
    password: z.string().min(6, t('admin.superadmins.validation.passwordLength')),
    reason: z.string().trim(),
  });
}

type CreateSuperadminFormValues = z.infer<ReturnType<typeof createSuperadminFormSchema>>;

interface CreateSuperadminDialogProps {
  open: boolean;
  onClose: () => void;
  /** Called with the created account — the parent closes the dialog and shows the success state. */
  onCreated: (user: AdminUserResponse) => void;
}

/**
 * SuperAdmin-only dialog: create a SuperAdmin (`POST
 * /api/admin/superadmins`). The dialog stays open on a failed submit
 * so the mapped error shows next to the form (409 email/phone taken,
 * 400 validation — see `createSuperadminErrorKey`); on 201 it resets
 * and hands the created account to the parent.
 */
export function CreateSuperadminDialog({ open, onClose, onCreated }: CreateSuperadminDialogProps) {
  const { t } = useTranslation();
  const create = useCreateSuperadmin();

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors },
  } = useForm<CreateSuperadminFormValues>({
    resolver: zodResolver(createSuperadminFormSchema(t)),
    defaultValues: {
      fullName: '',
      email: '',
      phoneNumber: '',
      password: '',
      reason: '',
    },
  });

  const errorText = create.isError
    ? (() => {
        const key = createSuperadminErrorKey(create.error);
        return key ? t(key) : create.error.message;
      })()
    : null;

  const onSubmit = (values: CreateSuperadminFormValues) => {
    const data: CreateSuperadminRequest = {
      email: values.email.trim(),
      phoneNumber: values.phoneNumber.trim(),
      password: values.password,
      fullName: values.fullName.trim(),
      reason: values.reason.trim() || null,
    };
    create.mutate(data, {
      onSuccess: (response) => {
        reset();
        onCreated(response);
      },
    });
  };

  return (
    <Dialog open={open} onClose={create.isPending ? undefined : onClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('admin.superadmins.create')} onClose={create.isPending ? undefined : onClose} />
      <DialogContent>
        <form
          id="create-superadmin-form"
          noValidate
          onSubmit={(e) => void handleSubmit(onSubmit)(e)}
        >
          <Stack sx={{ gap: 2, mt: 1 }}>
            {errorText && <Alert severity="error">{errorText}</Alert>}
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  autoFocus
                  fullWidth
                  label={t('admin.superadmins.fields.fullName')}
                  required
                  error={Boolean(errors.fullName)}
                  helperText={errors.fullName?.message}
                  {...register('fullName')}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  label={t('admin.superadmins.fields.email')}
                  required
                  type="email"
                  error={Boolean(errors.email)}
                  helperText={errors.email?.message}
                  slotProps={{ htmlInput: { dir: 'ltr', autoComplete: 'off', spellCheck: false } }}
                    {...register('email')}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  label={t('admin.superadmins.fields.phone')}
                  required
                  error={Boolean(errors.phoneNumber)}
                  helperText={errors.phoneNumber?.message ?? t('uiPlatform.forms.phoneHelp')}
                  slotProps={{ htmlInput: { dir: 'ltr', inputMode: 'tel', autoComplete: 'off' } }}
                    {...register('phoneNumber')}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  label={t('admin.superadmins.fields.password')}
                  required
                  type="password"
                  error={Boolean(errors.password)}
                  helperText={errors.password?.message ?? t('uiPlatform.forms.passwordHelp', { min: 6 })}
                  {...register('password')}
                />
              </Grid>
              <Grid size={{ xs: 12 }}>
                <TextField
                  fullWidth
                  label={t('admin.superadmins.fields.reason')}
                  error={Boolean(errors.reason)}
                  helperText={errors.reason?.message ?? t('uiPlatform.common.reasonOptionalAudited')}
                  {...register('reason')}
                />
              </Grid>
            </Grid>
          </Stack>
        </form>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={create.isPending} color="inherit">
          {t('common.cancel')}
        </Button>
        <Button
          type="submit"
          form="create-superadmin-form"
          variant="contained"
          disabled={create.isPending}
        >
          {create.isPending ? t('admin.superadmins.submitting') : t('admin.superadmins.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
