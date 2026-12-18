import { FormDialogHeader } from '@/shared/components/FormDialogParts';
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
  FormControl,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
} from '@mui/material';
import {
  TENANT_STAFF_ROLES,
  type CreateTenantStaffRequest,
  type TenantStaffRole,
} from '../api/tenantStaffApi';

/**
 * Create-staff validation (repo backend 679a664,
 * `TenantEndpoints.cs` — the endpoint only requires the four fields
 * non-empty, and the role one of Doctor/Reception/Nurse):
 * - fullName / email / phone: required (email must look like an
 *   email). Phone is required-only on purpose: international numbers
 *   must never be blocked by a digit-count rule.
 * - password: min 6 (the console's convention for member passwords).
 * - reason: optional audit reason (empty sends null).
 */
function createStaffSchema(t: TFunction) {
  return z.object({
    fullName: z.string().trim().min(1, t('admin.tenantStaff.validation.required')),
    email: z
      .string()
      .trim()
      .min(1, t('admin.tenantStaff.validation.required'))
      .email(t('admin.tenantStaff.validation.email')),
    phoneNumber: z.string().trim().min(1, t('admin.tenantStaff.validation.required')),
    password: z.string().min(6, t('admin.tenantStaff.validation.passwordLength')),
    role: z.enum(TENANT_STAFF_ROLES as [TenantStaffRole, ...TenantStaffRole[]]),
    reason: z.string().trim(),
  });
}

type CreateStaffFormValues = z.infer<ReturnType<typeof createStaffSchema>>;

interface CreateStaffDialogProps {
  open: boolean;
  /** The create mutation is in flight — the dialog cannot be closed. */
  submitting: boolean;
  onClose: () => void;
  onSubmit: (request: CreateTenantStaffRequest) => void;
  /**
   * Roles offered in the select (default: all three). The staff page offers
   * only Nurse here, because doctors and reception go through the hospital
   * staff form (they need a hospital, and the doctor a department and fee).
   */
  roles?: readonly TenantStaffRole[];
}

/**
 * Create-staff dialog (TenantAdmin-only page). Same shape as the
 * cancel dialog: RHF + zod, the dialog stays open on a failed submit
 * so the error toast (mapped by `tenantStaffErrorKey` in the hook)
 * stays visible next to the form; the page closes it on success.
 * The form resets every time it opens, so reopening never shows the
 * previous staff member's details.
 */
export function CreateStaffDialog({ open, submitting, onClose, onSubmit, roles = TENANT_STAFF_ROLES }: CreateStaffDialogProps) {
  const { t } = useTranslation();
  const {
    register,
    control,
    handleSubmit,
    reset,
    formState: { errors },
  } = useForm<CreateStaffFormValues>({
    resolver: zodResolver(createStaffSchema(t)),
    defaultValues: {
      fullName: '',
      email: '',
      phoneNumber: '',
      password: '',
      role: roles[0] ?? 'Doctor',
      reason: '',
    },
  });

  useEffect(() => {
    if (open) reset();
  }, [open, reset]);

  return (
    <Dialog open={open} onClose={submitting ? undefined : onClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('admin.tenantStaff.create')} onClose={submitting ? undefined : onClose} />
      <DialogContent>
        <Stack
          component="form"
          id="create-staff-form"
          noValidate
          onSubmit={(e) =>
            void handleSubmit((v) =>
              onSubmit({
                email: v.email.trim(),
                phoneNumber: v.phoneNumber.trim(),
                password: v.password,
                fullName: v.fullName.trim(),
                role: v.role,
                reason: v.reason.trim() || null,
              }),
            )(e)
          }
          sx={{ gap: 2, mt: 1 }}
        >
          <TextField
            fullWidth
            label={t('admin.tenantStaff.fields.fullName')}
            required
            error={Boolean(errors.fullName)}
            helperText={errors.fullName?.message}
            {...register('fullName')}
          />
          <TextField
            fullWidth
            label={t('admin.tenantStaff.fields.email')}
            required
            type="email"
            error={Boolean(errors.email)}
            helperText={errors.email?.message}
            slotProps={{ htmlInput: { dir: 'ltr', autoComplete: 'off', spellCheck: false } }}
                    {...register('email')}
          />
          <TextField
            fullWidth
            label={t('admin.tenantStaff.fields.phone')}
            required
            error={Boolean(errors.phoneNumber)}
            helperText={errors.phoneNumber?.message ?? t('uiPlatform.forms.phoneHelp')}
            slotProps={{ htmlInput: { dir: 'ltr', inputMode: 'tel', autoComplete: 'off' } }}
                    {...register('phoneNumber')}
          />
          <TextField
            fullWidth
            label={t('admin.tenantStaff.fields.password')}
            required
            type="password"
            error={Boolean(errors.password)}
            helperText={errors.password?.message ?? t('uiPlatform.forms.passwordHelp', { min: 6 })}
            {...register('password')}
          />
          <Controller
            name="role"
            control={control}
            render={({ field }) => (
              <FormControl fullWidth error={Boolean(errors.role)}>
                <InputLabel id="create-staff-role">{t('admin.tenantStaff.fields.role')}</InputLabel>
                <Select
                  labelId="create-staff-role"
                  label={t('admin.tenantStaff.fields.role')}
                  {...field}
                >
                  {roles.map((role) => (
                    <MenuItem key={role} value={role}>
                      {t(`admin.tenantStaff.roles.${role}`)}
                    </MenuItem>
                  ))}
                </Select>
              </FormControl>
            )}
          />
          <TextField
            fullWidth
            label={t('admin.tenantStaff.fields.reason')}
            error={Boolean(errors.reason)}
            helperText={errors.reason?.message ?? t('uiPlatform.common.reasonOptionalAudited')}
            {...register('reason')}
          />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={submitting} color="inherit">
          {t('common.cancel')}
        </Button>
        <Button
          type="submit"
          form="create-staff-form"
          variant="contained"
          disabled={submitting}
        >
          {submitting ? t('admin.tenantStaff.submitting') : t('admin.tenantStaff.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
