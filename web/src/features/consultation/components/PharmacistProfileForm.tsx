import { useEffect, useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { z } from 'zod';
import {
  Alert,
  Box,
  Button,
  FormControl,
  Grid,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  Switch,
  TextField,
  Typography,
} from '@mui/material';
import { useUiStore } from '@/app/store/uiStore';
import AccountBalanceOutlined from '@mui/icons-material/AccountBalanceOutlined';
import BadgeOutlined from '@mui/icons-material/BadgeOutlined';
import DescriptionOutlined from '@mui/icons-material/DescriptionOutlined';
import EditOutlined from '@mui/icons-material/EditOutlined';
import InboxOutlined from '@mui/icons-material/InboxOutlined';
import LocalPharmacyOutlined from '@mui/icons-material/LocalPharmacyOutlined';
import PaymentsOutlined from '@mui/icons-material/PaymentsOutlined';
import ScheduleOutlined from '@mui/icons-material/ScheduleOutlined';
import SpaOutlined from '@mui/icons-material/SpaOutlined';
import VerifiedOutlined from '@mui/icons-material/VerifiedOutlined';
import { formatDateTime, formatFee } from '@/shared/utils/format';
import type {
  ConsultantResponse,
  ConsultantSpecialization,
  UpsertConsultantProfileRequest,
  VerificationStatus,
} from '../api/consultantApi';
import {
  CONSULTANT_SPECIALIZATIONS,
  DEFAULT_CONSULTANT_SPECIALIZATION,
} from '../api/consultantApi';
import { availabilityErrorKey, useSavePharmacistProfile, useUpdateAvailability } from '../hooks/usePharmacistProfile';
import { InfoTile, QuoteBlock, SectionCard, SectionHeading } from './detailUi';
import { StatusBadge, type IndicatorShape } from '@/shared/components/StatusBadge';
import type { StatusTone } from '@/shared/types/common';

/**
 * Profile form validation (contract §3.6 limits):
 * - licenseNumber is required on CREATE only. The backend does not change
 *   it on update, and the PUT body omits it.
 * - licenseDocumentUrl max 2048 chars and
 *   http(s) when present; bio max 2000 chars; fee >= 0.
 */
function profileFormSchema(t: TFunction, requireLicense: boolean) {
  return z.object({
    licenseNumber: requireLicense
      ? z.string().trim().min(1, t('consultation.profile.required'))
      : z.string(),
    licenseDocumentUrl: z
      .string()
      .trim()
      .max(2048, t('consultation.profile.tooLong', { max: 2048 }))
      .refine((v) => !v || /^https?:\/\//i.test(v), t('consultation.profile.urlInvalid')),
    specialization: z.enum(
      CONSULTANT_SPECIALIZATIONS as [ConsultantSpecialization, ...ConsultantSpecialization[]],
    ),
    bio: z.string().max(2000, t('consultation.profile.tooLong', { max: 2000 })),
    // Plain z.number() (not coerce): the field registers with valueAsNumber,
    // so the schema input and output types stay `number` and the resolver
    // matches the form. An empty/invalid value arrives as NaN and fails.
    consultationFee: z
      .number({ error: t('consultation.profile.feeInvalid') })
      .finite(t('consultation.profile.feeInvalid'))
      .min(0, t('consultation.profile.feeInvalid')),
  });
}

type ProfileFormValues = z.infer<ReturnType<typeof profileFormSchema>>;

function safeDocumentUrl(value: string | null): string | null {
  if (!value) return null;
  try {
    const url = new URL(value);
    return url.protocol === 'https:' || url.protocol === 'http:' ? url.href : null;
  } catch {
    return null;
  }
}

const statusLook: Record<VerificationStatus, { tone: StatusTone; shape: IndicatorShape }> = {
  Approved: { tone: 'success', shape: 'dot' },
  PendingReview: { tone: 'warning', shape: 'diamond' },
  Rejected: { tone: 'neutral', shape: 'square' },
  Suspended: { tone: 'neutral', shape: 'square' },
};

const statusKey: Record<VerificationStatus, string> = {
  PendingReview: 'consultation.profile.status.pendingReview',
  Approved: 'consultation.profile.status.approved',
  Rejected: 'consultation.profile.status.rejected',
  Suspended: 'consultation.profile.status.suspended',
};

/**
 * Localized label for a consultant specialization. The 18 values come
 * from the backend (`ConsultationSpecialization`); an unknown value
 * passes through raw instead of crashing.
 */
export function consultantSpecializationLabel(spec: string, t: TFunction): string {
  return (CONSULTANT_SPECIALIZATIONS as readonly string[]).includes(spec)
    ? t(`consultation.profile.specializationNames.${spec as ConsultantSpecialization}`)
    : spec;
}

/**
 * Localized label for a subscription status. The backend sends a plain
 * string ('Active' when provisioned); known values get a label, an
 * unknown value passes through raw.
 */
export function consultantSubscriptionLabel(status: string, t: TFunction): string {
  const key = { Pending: 'pending', Active: 'active', Inactive: 'inactive', Expired: 'expired', Suspended: 'suspended' }[
    status as 'Pending' | 'Active' | 'Inactive' | 'Expired' | 'Suspended'
  ];
  return key ? t(`consultation.profile.subscription.${key}`) : status;
}

interface PharmacistProfileFormProps {
  /** null = no profile yet (create mode). */
  profile: ConsultantResponse | null;
  /**
   * Hide the availability switch inside the form. The Availability page
   * renders its own toggle above the form, so there is exactly one
   * availability control on the page (ported from the prepared fix, where
   * the profile page had no route of its own and lived on this page).
   */
  hideAvailability?: boolean;
}

export function PharmacistProfileForm({ profile, hideAvailability = false }: PharmacistProfileFormProps) {
  const [editing, setEditing] = useState(false);
  const save = useSavePharmacistProfile();

  const isCreate = profile === null;

  // After a successful UPDATE, go back to the read-only view. (The mutation
  // already invalidates the profile query, so fresh data arrives.) The
  // mutation is reset when entering edit mode so a previous success does
  // not close the form immediately. In CREATE mode nothing is needed: the
  // page re-renders with the new profile and this form unmounts.
  useEffect(() => {
    if (save.isSuccess && !isCreate) setEditing(false);
  }, [save.isSuccess, isCreate]);

  const startEdit = () => {
    save.reset();
    setEditing(true);
  };

  if (!isCreate && !editing) {
    return <ProfileSummary profile={profile} hideAvailability={hideAvailability} onEdit={startEdit} />;
  }

  return (
    <ProfileForm
      profile={profile}
      onCancel={isCreate ? undefined : () => setEditing(false)}
      saveState={save}
    />
  );
}

function ProfileSummary({
  profile,
  hideAvailability,
  onEdit,
}: {
  profile: ConsultantResponse;
  hideAvailability: boolean;
  onEdit: () => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const availability = useUpdateAvailability();
  const documentUrl = safeDocumentUrl(profile.licenseDocumentUrl);
  const status = profile.verificationStatus;
  // The availability toggle error is surfaced with the friendly
  // mapping (SUBSCRIPTION_INACTIVE / CONSULTANT_NOT_APPROVED) when
  // the backend sent a code, else the raw message.
  const availabilityErrorText = availability.isError
    ? (() => {
        const key = availabilityErrorKey(availability.error);
        return key ? t(key) : availability.error.message;
      })()
    : null;

  return (
    <SectionCard
      icon={<BadgeOutlined />}
      title={t('consultation.profile.title')}
      action={<StatusBadge tone={statusLook[status].tone} indicator={statusLook[status].shape} label={t(statusKey[status])} />}
    >
      <Grid container spacing={1.5}>
        <Grid size={{ xs: 12, sm: 6 }}>
          <InfoTile
            icon={profile.specialization === 'ClinicalPharmacy' ? <LocalPharmacyOutlined /> : <SpaOutlined />}
            label={t('consultation.profile.specialization')}
            value={consultantSpecializationLabel(profile.specialization, t)}
          />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <InfoTile icon={<PaymentsOutlined />} label={t('consultation.profile.consultationFee')}
            value={formatFee(profile.consultationFee, language)} />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <InfoTile icon={<BadgeOutlined />} label={t('consultation.profile.licenseNumber')}
            value={profile.syndicateLicenseNumber} ltr />
        </Grid>
        <Grid size={{ xs: 12, sm: 6 }}>
          <InfoTile
            icon={<InboxOutlined />}
            tone={profile.isAvailableForRequests ? 'success' : 'secondary'}
            label={t('consultation.profile.availabilityToggle')}
            value={profile.isAvailableForRequests ? t('consultation.profile.available') : t('consultation.profile.unavailable')}
          />
        </Grid>
        {profile.issuingAuthority && (
          <Grid size={{ xs: 12 }}>
            <InfoTile icon={<AccountBalanceOutlined />} label={t('consultation.profile.issuingAuthority')}
              value={profile.issuingAuthority} />
          </Grid>
        )}
        {/* Subscription — read-only display from the profile (new
            backend 679a664). The toggle needs an active subscription;
            there is no edit control here — subscriptions are managed
            by an admin. Hidden when the backend did not send a value. */}
        {profile.subscriptionStatus && (
          <Grid size={{ xs: 12, sm: 6 }}>
            <InfoTile icon={<VerifiedOutlined />} label={t('consultation.profile.subscriptionStatus')}
              value={consultantSubscriptionLabel(profile.subscriptionStatus, t)} />
          </Grid>
        )}
        {profile.subscriptionExpiresAtUtc && (
          <Grid size={{ xs: 12, sm: 6 }}>
            <InfoTile icon={<ScheduleOutlined />} label={t('consultation.profile.subscriptionExpiresAt')}
              value={formatDateTime(profile.subscriptionExpiresAtUtc, language)} />
          </Grid>
        )}
      </Grid>
      {profile.bio && <QuoteBlock label={t('consultation.profile.bio')} text={profile.bio} />}
      {status === 'Rejected' && (
        <Alert severity="warning" variant="outlined">
          {t('consultation.profile.rejectedNote')}
        </Alert>
      )}
      {!hideAvailability && (
        <Stack direction="row" sx={{ alignItems: 'center', gap: 1 }}>
          <Switch
            checked={profile.isAvailableForRequests}
            disabled={availability.isPending || (!profile.isAvailableForRequests && status !== 'Approved')}
            onChange={(_, checked) => availability.mutate(checked)}
            slotProps={{ input: { 'aria-label': t('consultation.profile.availabilityToggle') } }}
          />
          <Typography>{t('consultation.profile.availabilityToggle')}</Typography>
        </Stack>
      )}
      {!hideAvailability && availability.isError && availabilityErrorText && (
        <Alert severity="error">{availabilityErrorText}</Alert>
      )}
      <Stack direction="row" sx={{ gap: 1.5, alignItems: 'center', flexWrap: 'wrap' }}>
        <Button variant="contained" startIcon={<EditOutlined />} onClick={onEdit}>
          {t('consultation.profile.editProfile')}
        </Button>
        {documentUrl && (
          <Button component="a" href={documentUrl} target="_blank" rel="noreferrer" variant="outlined" startIcon={<DescriptionOutlined />}>
            {t('consultation.profile.licenseDocumentUrl')}
          </Button>
        )}
        {profile.verifiedAtUtc && (
          <Typography
            variant="caption"
            sx={{ color: 'text.secondary', display: 'inline-flex', alignItems: 'center', gap: 0.5, marginInlineStart: 'auto', '& svg': { fontSize: 16, color: 'status.ok' } }}
          >
            <VerifiedOutlined aria-hidden />
            {t('consultation.profile.verifiedAt', { date: formatDateTime(profile.verifiedAtUtc, language) })}
          </Typography>
        )}
      </Stack>
    </SectionCard>
  );
}

function ProfileForm({
  profile,
  onCancel,
  saveState,
}: {
  profile: ConsultantResponse | null;
  /** Undefined in create mode (there is nothing to cancel back to). */
  onCancel?: () => void;
  saveState: ReturnType<typeof useSavePharmacistProfile>;
}) {
  const { t } = useTranslation();
  const isCreate = profile === null;
  const {
    register,
    control,
    handleSubmit,
    formState: { errors },
  } = useForm<ProfileFormValues>({
    resolver: zodResolver(profileFormSchema(t, isCreate)),
    defaultValues: {
      licenseNumber: profile?.syndicateLicenseNumber ?? '',
      licenseDocumentUrl: profile?.licenseDocumentUrl ?? '',
      // The stored value maps directly — the option list is the full
      // 18-value CONSULTANT_SPECIALIZATIONS from the backend, so any
      // stored specialization is a valid option here.
      specialization: profile?.specialization ?? DEFAULT_CONSULTANT_SPECIALIZATION,
      bio: profile?.bio ?? '',
      consultationFee: profile?.consultationFee ?? 0,
    },
  });

  const onSubmit = (values: ProfileFormValues) => {
    const data: UpsertConsultantProfileRequest = {
      licenseDocumentUrl: values.licenseDocumentUrl.trim() || null,
      specialization: values.specialization,
      bio: values.bio.trim() || null,
      consultationFee: values.consultationFee,
    };
    // PUT does not change the license number (contract §3.6) — send it on
    // create only.
    if (isCreate) data.syndicateLicenseNumber = values.licenseNumber.trim();
    saveState.mutate({ data, isCreate });
  };

  return (
    <Box component="section" sx={{ minWidth: 0 }}>
      <SectionHeading title={t(isCreate ? 'consultation.profile.createTitle' : 'consultation.profile.editTitle')} />
      <Stack
        component="form"
        noValidate
        onSubmit={(e) => void handleSubmit(onSubmit)(e)}
        sx={{ gap: 2, pt: 2, maxWidth: 640 }}
      >
          <TextField
            label={t('consultation.profile.licenseNumber')}
            required={isCreate}
            disabled={!isCreate}
            helperText={
              isCreate
                ? errors.licenseNumber?.message
                : t('consultation.profile.licenseNumberLocked')
            }
            error={Boolean(errors.licenseNumber)}
            {...register('licenseNumber')}
          />
          <TextField
            label={t('consultation.profile.licenseDocumentUrl')}
            error={Boolean(errors.licenseDocumentUrl)}
            helperText={errors.licenseDocumentUrl?.message ?? t('consultation.profile.licenseDocumentUrlHint')}
            {...register('licenseDocumentUrl')}
          />
          <Controller
            name="specialization"
            control={control}
            render={({ field }) => (
              <FormControl fullWidth error={Boolean(errors.specialization)}>
                <InputLabel id="profile-specialization">{t('consultation.profile.specialization')}</InputLabel>
                <Select
                  labelId="profile-specialization"
                  label={t('consultation.profile.specialization')}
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
          <TextField
            label={t('consultation.profile.bio')}
            multiline
            minRows={2}
            error={Boolean(errors.bio)}
            helperText={errors.bio?.message}
            {...register('bio')}
          />
          <TextField
            label={t('consultation.profile.consultationFee')}
            type="number"
            error={Boolean(errors.consultationFee)}
            helperText={errors.consultationFee?.message ?? t('consultation.profile.feeFreeHint')}
            slotProps={{ htmlInput: { min: 0, step: '0.01' } }}
            {...register('consultationFee', { valueAsNumber: true })}
          />
          {saveState.isError && <Alert severity="error">{saveState.error.message}</Alert>}
          <Stack direction="row" sx={{ gap: 1 }}>
            <Button type="submit" variant="contained" disabled={saveState.isPending}>
              {saveState.isPending
                ? t('common.loading')
                : t(isCreate ? 'consultation.profile.createProfile' : 'consultation.profile.saveProfile')}
            </Button>
            {onCancel && (
              <Button variant="outlined" onClick={onCancel} disabled={saveState.isPending}>
                {t('consultation.profile.cancelEdit')}
              </Button>
            )}
          </Stack>
      </Stack>
    </Box>
  );
}
