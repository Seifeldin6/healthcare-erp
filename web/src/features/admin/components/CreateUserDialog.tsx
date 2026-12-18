import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useState } from 'react';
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
  FormControl,
  FormHelperText,
  Grid,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import {
  ADMIN_USER_ROLES,
  type AdminUserResponse,
  type CreateAdminUserRequest,
  type AdminUserRole,
} from '../api/adminUserApi';
import type { TenantResponse } from '../api/adminTenantApi';
import { createAdminUserErrorKey, useCreateAdminUser } from '../hooks/useAdminUsers';

/**
 * Create-user validation (repo backend 679a664,
 * `AdminEndpoints.cs` — the endpoint only requires the four fields
 * non-empty and a role from the four creatable roles):
 * - tenant: required (a user always belongs to a tenant).
 * - email: required, must look like an email.
 * - phone: required-only on purpose — international numbers must
 *   never be blocked by a digit-count rule.
 * - password: min 6 (the console's convention for member passwords).
 * - fullName: required.
 * - reason: optional audit reason.
 */
function createUserFormSchema(t: TFunction) {
  return z.object({
    tenantId: z.string().trim().min(1, t('admin.users.validation.required')),
    email: z
      .string()
      .trim()
      .min(1, t('admin.users.validation.required'))
      .email(t('admin.users.validation.email')),
    phoneNumber: z.string().trim().min(1, t('admin.users.validation.required')),
    password: z.string().min(6, t('admin.users.validation.passwordLength')),
    fullName: z.string().trim().min(1, t('admin.users.validation.required')),
    role: z.enum(ADMIN_USER_ROLES as [AdminUserRole, ...AdminUserRole[]]),
    reason: z.string().trim(),
  });
}

type CreateUserFormValues = z.infer<ReturnType<typeof createUserFormSchema>>;

const userRoleKey: Record<AdminUserRole, string> = {
  TenantAdmin: 'admin.users.roles.TenantAdmin',
  Doctor: 'admin.users.roles.Doctor',
  Reception: 'admin.users.roles.Reception',
  Nurse: 'admin.users.roles.Nurse',
};

interface CreateUserDialogProps {
  open: boolean;
  /** Tenants for the picker (page 1 of GET /api/admin/tenants). */
  tenants: TenantResponse[];
  onClose: () => void;
  /** Called with the 201 response after a successful create. */
  onCreated?: (user: AdminUserResponse) => void;
}

/**
 * SuperAdmin-only dialog: create a staff user in a tenant (`POST
 * /api/admin/users`).
 *
 * On 201 the form resets and a success state names the created user
 * (name + email). On error the backend envelope message shows —
 * mapped to a friendly key for the known 404/409/400 codes, raw
 * otherwise (see `createAdminUserErrorKey`).
 *
 * Deliberate limitation: there is no users list in this backend
 * (no GET /api/admin/users), so nothing here lists users — the
 * Users page says so, and the status-change mutation lives in the
 * hook for the future list page.
 */
export function CreateUserDialog({ open, tenants, onClose, onCreated }: CreateUserDialogProps) {
  const { t } = useTranslation();
  const create = useCreateAdminUser();
  const [created, setCreated] = useState<AdminUserResponse | null>(null);

  const {
    register,
    control,
    handleSubmit,
    reset,
    formState: { errors },
  } = useForm<CreateUserFormValues>({
    resolver: zodResolver(createUserFormSchema(t)),
    defaultValues: {
      tenantId: '',
      email: '',
      phoneNumber: '',
      password: '',
      fullName: '',
      role: 'TenantAdmin',
      reason: '',
    },
  });

  const errorText = create.isError
    ? (() => {
        const key = createAdminUserErrorKey(create.error);
        return key ? t(key) : create.error.message;
      })()
    : null;

  const handleClose = () => {
    setCreated(null);
    reset();
    onClose();
  };

  const onSubmit = (values: CreateUserFormValues) => {
    setCreated(null);
    const data: CreateAdminUserRequest = {
      tenantId: values.tenantId.trim(),
      email: values.email.trim(),
      phoneNumber: values.phoneNumber.trim(),
      password: values.password,
      fullName: values.fullName.trim(),
      role: values.role,
      reason: values.reason.trim() || null,
    };
    create.mutate(data, {
      onSuccess: (response) => {
        setCreated(response);
        reset();
        onCreated?.(response);
      },
    });
  };

  return (
    <Dialog open={open} onClose={create.isPending ? undefined : handleClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('admin.users.create')} onClose={create.isPending ? undefined : handleClose} />
      {created ? (
        <>
          <DialogContent>
            <Stack sx={{ gap: 1.5 }}>
              <Alert severity="success">
                {t('admin.users.success', { name: created.fullName })}
              </Alert>
              <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                {created.email} · {t(userRoleKey[created.role as AdminUserRole] ?? 'admin.users.roles.TenantAdmin')}
              </Typography>
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button onClick={handleClose}>{t('common.close')}</Button>
          </DialogActions>
        </>
      ) : (
        <>
          <DialogContent>
            <Stack
              component="form"
              id="create-user-form"
              noValidate
              onSubmit={(e) => void handleSubmit(onSubmit)(e)}
              sx={{ gap: 2, pt: 1 }}
            >
              {create.isError && errorText && <Alert severity="error">{errorText}</Alert>}
              <Grid container spacing={2}>
                <Grid size={{ xs: 12 }}>
                  <Controller
                    name="tenantId"
                    control={control}
                    render={({ field }) => (
                      <FormControl fullWidth error={Boolean(errors.tenantId)}>
                        <InputLabel id="create-user-tenant">
                          {t('admin.users.fields.tenant')}
                        </InputLabel>
                        <Select
                          labelId="create-user-tenant"
                          label={t('admin.users.fields.tenant')}
                          {...field}
                        >
                          {tenants.map((tenant) => (
                            <MenuItem key={tenant.id} value={tenant.id}>
                              {tenant.name}
                            </MenuItem>
                          ))}
                        </Select>
                        {/* The only select in this dialog that can be
                            invalid (empty default) — its error needs a
                            visible message, not just a red border. */}
                        {errors.tenantId?.message && (
                          <FormHelperText>{errors.tenantId.message}</FormHelperText>
                        )}
                      </FormControl>
                    )}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <TextField
                    fullWidth
                    label={t('admin.users.fields.fullName')}
                    required
                    error={Boolean(errors.fullName)}
                    helperText={errors.fullName?.message}
                    {...register('fullName')}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <Controller
                    name="role"
                    control={control}
                    render={({ field }) => (
                      <FormControl fullWidth error={Boolean(errors.role)}>
                        <InputLabel id="create-user-role">{t('admin.users.fields.role')}</InputLabel>
                        <Select
                          labelId="create-user-role"
                          label={t('admin.users.fields.role')}
                          {...field}
                        >
                          {ADMIN_USER_ROLES.map((role) => (
                            <MenuItem key={role} value={role}>
                              {t(userRoleKey[role])}
                            </MenuItem>
                          ))}
                        </Select>
                      </FormControl>
                    )}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <TextField
                    fullWidth
                    label={t('admin.users.fields.email')}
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
                    label={t('admin.users.fields.phone')}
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
                    label={t('admin.users.fields.password')}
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
                    label={t('admin.users.fields.reason')}
                    error={Boolean(errors.reason)}
                    helperText={errors.reason?.message ?? t('uiPlatform.common.reasonOptionalAudited')}
                    {...register('reason')}
                  />
                </Grid>
              </Grid>
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button onClick={handleClose} disabled={create.isPending}>
              {t('common.cancel')}
            </Button>
            <Button
              type="submit"
              form="create-user-form"
              variant="contained"
              disabled={create.isPending}
            >
              {create.isPending ? t('admin.users.submitting') : t('admin.users.submit')}
            </Button>
          </DialogActions>
        </>
      )}
    </Dialog>
  );
}
