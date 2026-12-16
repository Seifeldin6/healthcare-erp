import { useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { z } from 'zod';
import {
  Alert,
  Button,
  Checkbox,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControl,
  FormControlLabel,
  Grid,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
} from '@mui/material';
import { consultantSubscriptionLabel } from '@/features/consultation/components/PharmacistProfileForm';
import {
  ADMIN_SUBSCRIPTION_STATUSES,
  type AdminSubscriptionStatus,
} from '../api/adminConsultantApi';
import {
  SUBSCRIPTION_PLANS,
  type SubscriptionPlan,
  type TenantResponse,
  type UpdateTenantSubscriptionRequest,
} from '../api/adminTenantApi';
import { updateTenantSubscriptionErrorKey, useUpdateTenantSubscription } from '../hooks/useAdminTenants';

/** Date-only (YYYY-MM-DD) value for a `<input type="date">`, '' when none. */
function toDateInput(value: string | null): string {
  return value ? value.slice(0, 10) : '';
}

/**
 * Subscription-edit validation (repo backend 679a664,
 * `AdminEndpoints.cs` — the endpoint only requires a non-empty
 * reason; status/plan/expiry are enums or nullable):
 * - reason: required — the backend returns 400 VALIDATION_ERROR
 *   without it, so the dialog blocks the submit client-side with
 *   the same message.
 * - expiry: a date input value (YYYY-MM-DD); the "no expiry"
 *   checkbox clears it to null (same handling as AddConsultantPage:
 *   an empty date means no expiry).
 */
function tenantSubscriptionFormSchema(t: TFunction) {
  return z.object({
    subscriptionStatus: z.enum(
      ADMIN_SUBSCRIPTION_STATUSES as [AdminSubscriptionStatus, ...AdminSubscriptionStatus[]],
    ),
    subscriptionPlan: z.enum(SUBSCRIPTION_PLANS as [SubscriptionPlan, ...SubscriptionPlan[]]),
    noExpiry: z.boolean(),
    /** Date input value (YYYY-MM-DD) or '' for no expiry. */
    expiresAt: z.string(),
    reason: z.string().trim().min(1, t('admin.tenants.subscriptionEdit.errors.validation')),
  });
}

type TenantSubscriptionFormValues = z.infer<ReturnType<typeof tenantSubscriptionFormSchema>>;

const subscriptionPlanKey: Record<SubscriptionPlan, string> = {
  Basic: 'admin.tenants.plans.Basic',
  Pro: 'admin.tenants.plans.Pro',
  Enterprise: 'admin.tenants.plans.Enterprise',
};

interface TenantSubscriptionFormProps {
  tenant: TenantResponse;
  onClose: () => void;
  onUpdated?: (tenant: TenantResponse) => void;
}

/**
 * The form inside the dialog, keyed by tenant id so opening it for
 * a different tenant always starts from that tenant's current
 * subscription (no stale defaults).
 */
function TenantSubscriptionForm({ tenant, onClose, onUpdated }: TenantSubscriptionFormProps) {
  const { t } = useTranslation();
  const update = useUpdateTenantSubscription();
  const [updated, setUpdated] = useState(false);

  const {
    register,
    control,
    handleSubmit,
    watch,
    formState: { errors },
  } = useForm<TenantSubscriptionFormValues>({
    resolver: zodResolver(tenantSubscriptionFormSchema(t)),
    defaultValues: {
      subscriptionStatus: tenant.subscriptionStatus,
      subscriptionPlan: tenant.subscriptionPlan,
      noExpiry: tenant.subscriptionExpiresAtUtc === null,
      expiresAt: toDateInput(tenant.subscriptionExpiresAtUtc),
      reason: '',
    },
  });

  const noExpiry = watch('noExpiry');

  const errorText = update.isError
    ? (() => {
        const key = updateTenantSubscriptionErrorKey(update.error);
        return key ? t(key) : update.error.message;
      })()
    : null;

  const handleClose = () => {
    onClose();
  };

  const onSubmit = (values: TenantSubscriptionFormValues) => {
    setUpdated(false);
    const data: UpdateTenantSubscriptionRequest = {
      subscriptionStatus: values.subscriptionStatus,
      subscriptionPlan: values.subscriptionPlan,
      // A date-only value means midnight UTC on that day; null clears
      // the expiry (the backend always overwrites it).
      subscriptionExpiresAtUtc:
        values.noExpiry || !values.expiresAt ? null : `${values.expiresAt}T00:00:00.000Z`,
      reason: values.reason.trim(),
    };
    update.mutate(
      { tenantId: tenant.id, request: data },
      {
        onSuccess: (response) => {
          setUpdated(true);
          onUpdated?.(response);
        },
      },
    );
  };

  if (updated) {
    return (
      <>
        <DialogContent>
          <Alert severity="success">{t('admin.tenants.subscriptionEdit.success')}</Alert>
        </DialogContent>
        <DialogActions>
          <Button onClick={handleClose}>{t('common.close')}</Button>
        </DialogActions>
      </>
    );
  }

  return (
    <>
      <DialogContent>
        <Stack
          component="form"
          id="tenant-subscription-form"
          noValidate
          onSubmit={(e) => void handleSubmit(onSubmit)(e)}
          sx={{ gap: 2, pt: 1 }}
        >
          {update.isError && errorText && <Alert severity="error">{errorText}</Alert>}
          <Grid container spacing={2}>
            <Grid size={{ xs: 12, sm: 6 }}>
              <Controller
                name="subscriptionStatus"
                control={control}
                render={({ field }) => (
                  <FormControl fullWidth error={Boolean(errors.subscriptionStatus)}>
                    <InputLabel id="tenant-subscription-status">
                      {t('admin.tenants.subscriptionEdit.status')}
                    </InputLabel>
                    <Select
                      labelId="tenant-subscription-status"
                      label={t('admin.tenants.subscriptionEdit.status')}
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
              <Controller
                name="subscriptionPlan"
                control={control}
                render={({ field }) => (
                  <FormControl fullWidth error={Boolean(errors.subscriptionPlan)}>
                    <InputLabel id="tenant-subscription-plan">
                      {t('admin.tenants.subscriptionEdit.plan')}
                    </InputLabel>
                    <Select
                      labelId="tenant-subscription-plan"
                      label={t('admin.tenants.subscriptionEdit.plan')}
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
            <Grid size={{ xs: 12, sm: 6 }}>
              <TextField
                fullWidth
                label={t('admin.tenants.subscriptionEdit.expiresAt')}
                type="date"
                disabled={noExpiry}
                error={Boolean(errors.expiresAt)}
                helperText={errors.expiresAt?.message}
                slotProps={{ inputLabel: { shrink: true } }}
                {...register('expiresAt')}
              />
            </Grid>
            <Grid size={{ xs: 12, sm: 6 }} sx={{ display: 'flex', alignItems: 'center' }}>
              <Controller
                name="noExpiry"
                control={control}
                render={({ field }) => (
                  <FormControlLabel
                    control={<Checkbox {...field} checked={field.value} />}
                    label={t('admin.tenants.subscriptionEdit.noExpiry')}
                  />
                )}
              />
            </Grid>
            <Grid size={{ xs: 12 }}>
              <TextField
                fullWidth
                label={t('admin.tenants.subscriptionEdit.reason')}
                required
                error={Boolean(errors.reason)}
                helperText={errors.reason?.message ?? t('uiPlatform.common.reasonAudited')}
                {...register('reason')}
              />
            </Grid>
          </Grid>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={handleClose} disabled={update.isPending}>
          {t('common.cancel')}
        </Button>
        <Button
          type="submit"
          form="tenant-subscription-form"
          variant="contained"
          disabled={update.isPending}
        >
          {update.isPending
            ? t('admin.tenants.subscriptionEdit.submitting')
            : t('admin.tenants.subscriptionEdit.submit')}
        </Button>
      </DialogActions>
    </>
  );
}

interface TenantSubscriptionDialogProps {
  open: boolean;
  /** null = no tenant selected (the dialog never opens like this). */
  tenant: TenantResponse | null;
  onClose: () => void;
  /** Called with the 200 TenantResponse after a successful update. */
  onUpdated?: (tenant: TenantResponse) => void;
}

/**
 * SuperAdmin-only dialog: edit a tenant's subscription (`PATCH
 * /api/admin/tenants/{tenantId}/subscription`). The tenant list
 * invalidates on success (see useUpdateTenantSubscription).
 *
 * On 200 a success state shows inside the dialog. On error the
 * backend envelope message shows — mapped to a friendly key for the
 * known 404/400 codes, raw otherwise (see
 * `updateTenantSubscriptionErrorKey`).
 */
export function TenantSubscriptionDialog({
  open,
  tenant,
  onClose,
  onUpdated,
}: TenantSubscriptionDialogProps) {
  const { t } = useTranslation();
  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <DialogTitle>
        {t('admin.tenants.subscriptionEdit.title')}
        {tenant ? ` — ${tenant.name}` : ''}
      </DialogTitle>
      {tenant && (
        <TenantSubscriptionForm key={tenant.id} tenant={tenant} onClose={onClose} onUpdated={onUpdated} />
      )}
    </Dialog>
  );
}
