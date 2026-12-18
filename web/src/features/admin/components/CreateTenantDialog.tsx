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
  Grid,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import { consultantSubscriptionLabel } from '@/features/consultation/components/PharmacistProfileForm';
import {
  ADMIN_SUBSCRIPTION_STATUSES,
  type AdminSubscriptionStatus,
} from '../api/adminConsultantApi';
import {
  SUBSCRIPTION_PLANS,
  TENANT_TYPES,
  type CreateTenantRequest,
  type SubscriptionPlan,
  type TenantProvisionedResponse,
  type TenantType,
} from '../api/adminTenantApi';
import { createTenantErrorKey, useCreateTenant } from '../hooks/useAdminTenants';
import { FormSection } from '@/shared/components/FormSection';

/**
 * Create-tenant validation (repo backend 679a664,
 * `AdminEndpoints.cs` — the endpoint only requires the name and the
 * four admin fields non-empty):
 * - name / admin email / admin phone / admin full name: required
 *   (email must look like an email). Phone is required-only on
 *   purpose: international numbers must never be blocked by a
 *   digit-count rule.
 * - admin password: min 6 (the console's convention for member
 *   passwords).
 * - type / plan / subscription status: enums with defaults.
 * - subscription expiry: a date input value (YYYY-MM-DD) or '' for
 *   no expiry (same handling as AddConsultantPage).
 * - reason: optional audit reason.
 */
function createTenantFormSchema(t: TFunction) {
  return z.object({
    name: z.string().trim().min(1, t('admin.tenants.validation.required')),
    tenantType: z.enum(TENANT_TYPES as [TenantType, ...TenantType[]]),
    subscriptionPlan: z.enum(SUBSCRIPTION_PLANS as [SubscriptionPlan, ...SubscriptionPlan[]]),
    adminEmail: z
      .string()
      .trim()
      .min(1, t('admin.tenants.validation.required'))
      .email(t('admin.tenants.validation.email')),
    adminPhoneNumber: z.string().trim().min(1, t('admin.tenants.validation.required')),
    adminPassword: z.string().min(6, t('admin.tenants.validation.passwordLength')),
    adminFullName: z.string().trim().min(1, t('admin.tenants.validation.required')),
    subscriptionStatus: z.enum(
      ADMIN_SUBSCRIPTION_STATUSES as [AdminSubscriptionStatus, ...AdminSubscriptionStatus[]],
    ),
    /** Date input value (YYYY-MM-DD) or '' for no expiry. */
    subscriptionExpiresAt: z.string(),
    reason: z.string().trim(),
  });
}

type CreateTenantFormValues = z.infer<ReturnType<typeof createTenantFormSchema>>;

const tenantTypeKey: Record<TenantType, string> = {
  Hospital: 'admin.tenants.types.Hospital',
  Clinic: 'admin.tenants.types.Clinic',
  Pharmacy: 'admin.tenants.types.Pharmacy',
};

const subscriptionPlanKey: Record<SubscriptionPlan, string> = {
  Basic: 'admin.tenants.plans.Basic',
  Pro: 'admin.tenants.plans.Pro',
  Enterprise: 'admin.tenants.plans.Enterprise',
};

interface CreateTenantDialogProps {
  open: boolean;
  onClose: () => void;
  /** Called with the 201 response after a successful create. */
  onCreated?: (response: TenantProvisionedResponse) => void;
}

/**
 * SuperAdmin-only dialog: create a tenant AND its initial
 * TenantAdmin in one request (`POST /api/admin/tenants`). The
 * tenant list invalidates on success (see useCreateTenant).
 *
 * On 201 the form resets and a success state names the created
 * tenant and its admin (name + email) — the admin is the account
 * the tenant signs in with. On error the backend envelope message
 * shows — mapped to a friendly key for the known 409/400 codes, raw
 * otherwise (see `createTenantErrorKey`).
 */
export function CreateTenantDialog({ open, onClose, onCreated }: CreateTenantDialogProps) {
  const { t } = useTranslation();
  const create = useCreateTenant();
  const [created, setCreated] = useState<TenantProvisionedResponse | null>(null);

  const {
    register,
    control,
    handleSubmit,
    reset,
    formState: { errors },
  } = useForm<CreateTenantFormValues>({
    resolver: zodResolver(createTenantFormSchema(t)),
    defaultValues: {
      name: '',
      tenantType: 'Hospital',
      subscriptionPlan: 'Basic',
      adminEmail: '',
      adminPhoneNumber: '',
      adminPassword: '',
      adminFullName: '',
      subscriptionStatus: 'Active',
      subscriptionExpiresAt: '',
      reason: '',
    },
  });

  const errorText = create.isError
    ? (() => {
        const key = createTenantErrorKey(create.error);
        return key ? t(key) : create.error.message;
      })()
    : null;

  const handleClose = () => {
    setCreated(null);
    reset();
    onClose();
  };

  const onSubmit = (values: CreateTenantFormValues) => {
    setCreated(null);
    const data: CreateTenantRequest = {
      name: values.name.trim(),
      tenantType: values.tenantType,
      subscriptionPlan: values.subscriptionPlan,
      adminEmail: values.adminEmail.trim(),
      adminPhoneNumber: values.adminPhoneNumber.trim(),
      adminPassword: values.adminPassword,
      adminFullName: values.adminFullName.trim(),
      subscriptionStatus: values.subscriptionStatus,
      // A date-only value means midnight UTC on that day.
      subscriptionExpiresAtUtc: values.subscriptionExpiresAt
        ? `${values.subscriptionExpiresAt}T00:00:00.000Z`
        : null,
      // No UI for modules — null lets the backend use its default.
      enabledModulesJson: null,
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
      <FormDialogHeader title={t('admin.tenants.create')} onClose={create.isPending ? undefined : handleClose} />
      {created ? (
        <>
          <DialogContent>
            <Stack sx={{ gap: 1.5 }}>
              <Alert severity="success">
                {t('admin.tenants.success', { name: created.tenant.name })}
              </Alert>
              <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                {created.adminUser.fullName} · {created.adminUser.email}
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
              id="create-tenant-form"
              noValidate
              onSubmit={(e) => void handleSubmit(onSubmit)(e)}
              sx={{ gap: 3, pt: 1 }}
            >
              {create.isError && errorText && <Alert severity="error">{errorText}</Alert>}
              <FormSection step={1} title={t('admin.tenants.sections.organization')}>
              <Grid container spacing={2}>
                <Grid size={{ xs: 12 }}>
                  <TextField
                    fullWidth
                    label={t('admin.tenants.fields.name')}
                    required
                    error={Boolean(errors.name)}
                    helperText={errors.name?.message}
                    {...register('name')}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <Controller
                    name="tenantType"
                    control={control}
                    render={({ field }) => (
                      <FormControl fullWidth error={Boolean(errors.tenantType)}>
                        <InputLabel id="create-tenant-type">
                          {t('admin.tenants.fields.tenantType')}
                        </InputLabel>
                        <Select
                          labelId="create-tenant-type"
                          label={t('admin.tenants.fields.tenantType')}
                          {...field}
                        >
                          {TENANT_TYPES.map((type) => (
                            <MenuItem key={type} value={type}>
                              {t(tenantTypeKey[type])}
                            </MenuItem>
                          ))}
                        </Select>
                      </FormControl>
                    )}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <Controller
                    name="subscriptionPlan"
                    control={control}
                    render={({ field }) => (
                      <FormControl fullWidth error={Boolean(errors.subscriptionPlan)}>
                        <InputLabel id="create-tenant-plan">
                          {t('admin.tenants.fields.subscriptionPlan')}
                        </InputLabel>
                        <Select
                          labelId="create-tenant-plan"
                          label={t('admin.tenants.fields.subscriptionPlan')}
                          {...field}
                        >
                          {SUBSCRIPTION_PLANS.map((plan) => (
                            <MenuItem key={plan} value={plan}>
                              {t(subscriptionPlanKey[plan])}
                            </MenuItem>
                          ))}
                        </Select>
                      </FormControl>
                    )}
                  />
                </Grid>
              </Grid>
              </FormSection>
              <FormSection step={2} title={t('admin.tenants.sections.admin')}>
              <Grid container spacing={2}>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <TextField
                    fullWidth
                    label={t('admin.tenants.fields.adminFullName')}
                    required
                    error={Boolean(errors.adminFullName)}
                    helperText={errors.adminFullName?.message}
                    {...register('adminFullName')}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <TextField
                    fullWidth
                    label={t('admin.tenants.fields.adminEmail')}
                    required
                    type="email"
                    error={Boolean(errors.adminEmail)}
                    helperText={errors.adminEmail?.message}
                    slotProps={{ htmlInput: { dir: 'ltr', autoComplete: 'off', spellCheck: false } }}
                    {...register('adminEmail')}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <TextField
                    fullWidth
                    label={t('admin.tenants.fields.adminPhone')}
                    required
                    error={Boolean(errors.adminPhoneNumber)}
                    helperText={errors.adminPhoneNumber?.message ?? t('uiPlatform.forms.phoneHelp')}
                    slotProps={{ htmlInput: { dir: 'ltr', inputMode: 'tel', autoComplete: 'off' } }}
                    {...register('adminPhoneNumber')}
                  />
                </Grid>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <TextField
                    fullWidth
                    label={t('admin.tenants.fields.adminPassword')}
                    required
                    type="password"
                    error={Boolean(errors.adminPassword)}
                    helperText={errors.adminPassword?.message ?? t('uiPlatform.forms.passwordHelp', { min: 6 })}
                    {...register('adminPassword')}
                  />
                </Grid>
              </Grid>
              </FormSection>
              <FormSection step={3} title={t('admin.tenants.sections.subscription')}>
              <Grid container spacing={2}>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <Controller
                    name="subscriptionStatus"
                    control={control}
                    render={({ field }) => (
                      <FormControl fullWidth error={Boolean(errors.subscriptionStatus)}>
                        <InputLabel id="create-tenant-subscription-status">
                          {t('admin.tenants.fields.subscriptionStatus')}
                        </InputLabel>
                        <Select
                          labelId="create-tenant-subscription-status"
                          label={t('admin.tenants.fields.subscriptionStatus')}
                          {...field}
                        >
                          {ADMIN_SUBSCRIPTION_STATUSES.map((status) => (
                            <MenuItem key={status} value={status}>
                              {consultantSubscriptionLabel(status, t)}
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
                    label={t('admin.tenants.fields.subscriptionExpiresAt')}
                    type="date"
                    error={Boolean(errors.subscriptionExpiresAt)}
                    helperText={errors.subscriptionExpiresAt?.message}
                    slotProps={{ inputLabel: { shrink: true } }}
                    {...register('subscriptionExpiresAt')}
                  />
                </Grid>
                <Grid size={{ xs: 12 }}>
                  <TextField
                    fullWidth
                    label={t('admin.tenants.fields.reason')}
                    error={Boolean(errors.reason)}
                    helperText={errors.reason?.message ?? t('uiPlatform.common.reasonOptionalAudited')}
                    {...register('reason')}
                  />
                </Grid>
              </Grid>
              </FormSection>
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button onClick={handleClose} disabled={create.isPending}>
              {t('common.cancel')}
            </Button>
            <Button
              type="submit"
              form="create-tenant-form"
              variant="contained"
              disabled={create.isPending}
            >
              {create.isPending ? t('admin.tenants.submitting') : t('admin.tenants.submit')}
            </Button>
          </DialogActions>
        </>
      )}
    </Dialog>
  );
}
