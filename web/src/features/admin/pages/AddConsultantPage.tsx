import { useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { z } from 'zod';
import {
  Alert,
  Card,
  CardContent,
  Button,
  Checkbox,
  FormControl,
  FormControlLabel,
  Grid,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import PersonAddOutlined from '@mui/icons-material/PersonAddOutlined';
import { FormSection } from '@/shared/components/FormSection';
import { PageHeader } from '@/shared/components/PageHeader';
import {
  CONSULTANT_SPECIALIZATIONS,
  DEFAULT_CONSULTANT_SPECIALIZATION,
  type ConsultantSpecialization,
} from '@/features/consultation/api/consultantApi';
import {
  consultantSpecializationLabel,
  consultantSubscriptionLabel,
} from '@/features/consultation/components/PharmacistProfileForm';
import {
  ADMIN_SUBSCRIPTION_STATUSES,
  type AdminSubscriptionStatus,
  type ProvisionConsultantRequest,
} from '../api/adminConsultantApi';
import { provisionErrorKey, useProvisionConsultant } from '../hooks/useProvisionConsultant';

/**
 * Add-consultant validation (repo backend 679a664,
 * `AdminConsultantEndpoints.cs` — the endpoint only requires the five
 * fields non-empty and the fee >= 0):
 * - fullName / email / phone / license: required (email must look like
 *   an email). Phone is required-only on purpose: international numbers
 *   must never be blocked by a digit-count rule.
 * - password: min 6 (the console's convention for member passwords).
 * - fee: a number >= 0 (0 = free consultation).
 * - licenseDocumentUrl: http(s) when present, max 2048 chars; bio max
 *   2000 chars (same limits as the profile form).
 */
function addConsultantFormSchema(t: TFunction) {
  return z.object({
    fullName: z.string().trim().min(1, t('admin.addConsultant.validation.required')),
    email: z
      .string()
      .trim()
      .min(1, t('admin.addConsultant.validation.required'))
      .email(t('admin.addConsultant.validation.email')),
    phoneNumber: z.string().trim().min(1, t('admin.addConsultant.validation.required')),
    password: z
      .string()
      .min(6, t('admin.addConsultant.validation.passwordLength')),
    syndicateLicenseNumber: z.string().trim().min(1, t('admin.addConsultant.validation.required')),
    specialization: z.enum(
      CONSULTANT_SPECIALIZATIONS as [ConsultantSpecialization, ...ConsultantSpecialization[]],
    ),
    consultationFee: z
      .number({ error: t('admin.addConsultant.validation.fee') })
      .finite(t('admin.addConsultant.validation.fee'))
      .min(0, t('admin.addConsultant.validation.fee')),
    commissionPercent: z
      .number({ error: t('admin.addConsultant.validation.commission') })
      .finite(t('admin.addConsultant.validation.commission'))
      .min(0, t('admin.addConsultant.validation.commission'))
      .max(100, t('admin.addConsultant.validation.commission'))
      .refine((v) => Math.round(v * 100) === v * 100, t('admin.addConsultant.validation.commission')),
    subscriptionStatus: z.enum(
      ADMIN_SUBSCRIPTION_STATUSES as [AdminSubscriptionStatus, ...AdminSubscriptionStatus[]],
    ),
    /** Date input value (YYYY-MM-DD) or '' for no expiry. */
    subscriptionExpiresAt: z.string(),
    bio: z.string().max(2000, t('admin.addConsultant.validation.tooLong', { max: 2000 })),
    licenseDocumentUrl: z
      .string()
      .trim()
      .max(2048, t('admin.addConsultant.validation.tooLong', { max: 2048 }))
      .refine((v) => !v || /^https?:\/\//i.test(v), t('admin.addConsultant.validation.url')),
    autoApprove: z.boolean(),
    reason: z.string().trim(),
  });
}

type AddConsultantFormValues = z.infer<ReturnType<typeof addConsultantFormSchema>>;

interface CreatedConsultant {
  name: string;
  autoApprove: boolean;
}

/**
 * SuperAdmin-only page: provision a consultant (`POST
 * /api/admin/consultants`). There is no self-registration in this
 * console — this page is the only way consultants are created, and
 * there is deliberately NO tenant picker: SuperAdmin is platform-wide,
 * so the request always sends `tenantId: null`.
 *
 * On 201 the form resets and a success state names the created
 * consultant (approved + available immediately when AutoApprove was
 * on, pending approval otherwise). On error the backend envelope
 * message shows — mapped to a friendly key for the known 409/400
 * codes, raw otherwise (see `provisionErrorKey`).
 */
export function AddConsultantPage() {
  const { t } = useTranslation();
  const provision = useProvisionConsultant();
  const [created, setCreated] = useState<CreatedConsultant | null>(null);

  const {
    register,
    control,
    handleSubmit,
    reset,
    formState: { errors },
  } = useForm<AddConsultantFormValues>({
    resolver: zodResolver(addConsultantFormSchema(t)),
    defaultValues: {
      fullName: '',
      email: '',
      phoneNumber: '',
      password: '',
      syndicateLicenseNumber: '',
      specialization: DEFAULT_CONSULTANT_SPECIALIZATION,
      consultationFee: 0,
      commissionPercent: Number.NaN,
      subscriptionStatus: 'Active',
      subscriptionExpiresAt: '',
      bio: '',
      licenseDocumentUrl: '',
      autoApprove: true,
      reason: '',
    },
  });

  const errorText = provision.isError
    ? (() => {
        const key = provisionErrorKey(provision.error);
        return key ? t(key) : provision.error.message;
      })()
    : null;

  const onSubmit = (values: AddConsultantFormValues) => {
    setCreated(null);
    const data: ProvisionConsultantRequest = {
      email: values.email.trim(),
      phoneNumber: values.phoneNumber.trim(),
      password: values.password,
      fullName: values.fullName.trim(),
      syndicateLicenseNumber: values.syndicateLicenseNumber.trim(),
      specialization: values.specialization,
      consultationFee: values.consultationFee,
      commissionPercent: values.commissionPercent,
      subscriptionStatus: values.subscriptionStatus,
      // A date-only value means midnight UTC on that day.
      subscriptionExpiresAtUtc: values.subscriptionExpiresAt
        ? `${values.subscriptionExpiresAt}T00:00:00.000Z`
        : null,
      bio: values.bio.trim() || null,
      licenseDocumentUrl: values.licenseDocumentUrl.trim() || null,
      tenantId: null,
      autoApprove: values.autoApprove,
      reason: values.reason.trim() || null,
    };
    provision.mutate(data, {
      onSuccess: (response) => {
        setCreated({
          name: response.fullName ?? values.fullName.trim(),
          autoApprove: values.autoApprove,
        });
        reset();
      },
    });
  };

  return (
    <Stack sx={{ gap: 2 }}>
      <PageHeader
        title={t('admin.addConsultant.title')}
        subtitle={t('admin.addConsultant.subtitle')}
      />
      {created && (
        <Alert severity="success">
          {t('admin.addConsultant.success', { name: created.name })}{' '}
          {t(created.autoApprove ? 'admin.addConsultant.approvedNote' : 'admin.addConsultant.pendingNote')}
        </Alert>
      )}
      {provision.isError && errorText && <Alert severity="error">{errorText}</Alert>}
      <Card><CardContent>
          <Stack
            component="form"
            noValidate
            onSubmit={(e) => void handleSubmit(onSubmit)(e)}
            sx={{ gap: 4 }}
          >
            <FormSection step={1} title={t('admin.addConsultant.sections.account')}>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  label={t('admin.addConsultant.fields.fullName')}
                  required
                  error={Boolean(errors.fullName)}
                  helperText={errors.fullName?.message}
                  {...register('fullName')}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  label={t('admin.addConsultant.fields.email')}
                  required
                  type="email"
                  error={Boolean(errors.email)}
                  helperText={errors.email?.message}
                  {...register('email')}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  label={t('admin.addConsultant.fields.phone')}
                  required
                  error={Boolean(errors.phoneNumber)}
                  helperText={errors.phoneNumber?.message}
                  {...register('phoneNumber')}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  label={t('admin.addConsultant.fields.password')}
                  required
                  type="password"
                  error={Boolean(errors.password)}
                  helperText={errors.password?.message ?? t('admin.addConsultant.hints.password')}
                  {...register('password')}
                />
              </Grid>
            </Grid>
            </FormSection>
            <FormSection step={2} title={t('admin.addConsultant.sections.professional')}>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  label={t('admin.addConsultant.fields.licenseNumber')}
                  required
                  error={Boolean(errors.syndicateLicenseNumber)}
                  helperText={errors.syndicateLicenseNumber?.message}
                  {...register('syndicateLicenseNumber')}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <Controller
                  name="specialization"
                  control={control}
                  render={({ field }) => (
                    <FormControl fullWidth error={Boolean(errors.specialization)}>
                      <InputLabel id="add-consultant-specialization">
                        {t('admin.addConsultant.fields.specialization')}
                      </InputLabel>
                      <Select
                        labelId="add-consultant-specialization"
                        label={t('admin.addConsultant.fields.specialization')}
                        {...field}
                      >
                        {CONSULTANT_SPECIALIZATIONS.map((spec) => (
                          <MenuItem key={spec} value={spec}>
                            {consultantSpecializationLabel(spec, t)}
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
                  label={t('admin.addConsultant.fields.consultationFee')}
                  type="number"
                  error={Boolean(errors.consultationFee)}
                  helperText={errors.consultationFee?.message ?? t('admin.addConsultant.hints.fee')}
                  slotProps={{ htmlInput: { min: 0, step: '0.01' } }}
                  {...register('consultationFee', { valueAsNumber: true })}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  required
                  label={t('admin.addConsultant.fields.commissionPercent')}
                  type="number"
                  error={Boolean(errors.commissionPercent)}
                  helperText={errors.commissionPercent?.message ?? t('admin.addConsultant.hints.commission')}
                  slotProps={{ htmlInput: { min: 0, max: 100, step: '0.01' } }}
                  {...register('commissionPercent', { valueAsNumber: true })}
                />
              </Grid>
              <Grid size={{ xs: 12, sm: 6 }}>
                <TextField
                  fullWidth
                  label={t('admin.addConsultant.fields.licenseDocumentUrl')}
                  error={Boolean(errors.licenseDocumentUrl)}
                  helperText={
                    errors.licenseDocumentUrl?.message ??
                    t('admin.addConsultant.hints.licenseDocumentUrl')
                  }
                  {...register('licenseDocumentUrl')}
                />
              </Grid>
              <Grid size={{ xs: 12 }}>
                <TextField
                  fullWidth
                  label={t('admin.addConsultant.fields.bio')}
                  multiline
                  minRows={2}
                  error={Boolean(errors.bio)}
                  helperText={errors.bio?.message}
                  {...register('bio')}
                />
              </Grid>
            </Grid>
            </FormSection>
            <FormSection step={3} title={t('admin.addConsultant.sections.subscription')}>
            <Grid container spacing={2}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <Controller
                  name="subscriptionStatus"
                  control={control}
                  render={({ field }) => (
                    <FormControl fullWidth error={Boolean(errors.subscriptionStatus)}>
                      <InputLabel id="add-consultant-subscription-status">
                        {t('admin.addConsultant.fields.subscriptionStatus')}
                      </InputLabel>
                      <Select
                        labelId="add-consultant-subscription-status"
                        label={t('admin.addConsultant.fields.subscriptionStatus')}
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
                  label={t('admin.addConsultant.fields.subscriptionExpiresAt')}
                  type="date"
                  error={Boolean(errors.subscriptionExpiresAt)}
                  helperText={
                    errors.subscriptionExpiresAt?.message ??
                    t('admin.addConsultant.hints.subscriptionExpiresAt')
                  }
                  slotProps={{ inputLabel: { shrink: true } }}
                  {...register('subscriptionExpiresAt')}
                />
              </Grid>
              <Grid size={{ xs: 12 }}>
                <TextField
                  fullWidth
                  label={t('admin.addConsultant.fields.reason')}
                  error={Boolean(errors.reason)}
                  helperText={errors.reason?.message ?? t('admin.addConsultant.hints.reason')}
                  {...register('reason')}
                />
              </Grid>
              <Grid size={{ xs: 12 }}>
                <Controller
                  name="autoApprove"
                  control={control}
                  render={({ field }) => (
                    <FormControlLabel
                      control={
                        <Checkbox {...field} checked={field.value} />
                      }
                      label={t('admin.addConsultant.fields.autoApprove')}
                    />
                  )}
                />
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {t('admin.addConsultant.hints.autoApprove')}
                </Typography>
              </Grid>
            </Grid>
            </FormSection>
            <Stack direction="row" sx={{ gap: 1, justifyContent: 'flex-end', pt: 2, borderTop: 1, borderColor: 'divider' }}>
              <Button
                type="submit"
                variant="contained"
                startIcon={<PersonAddOutlined />}
                disabled={provision.isPending}
              >
                {provision.isPending
                  ? t('admin.addConsultant.submitting')
                  : t('admin.addConsultant.submit')}
              </Button>
            </Stack>
          </Stack>
      </CardContent></Card>
    </Stack>
  );
}
