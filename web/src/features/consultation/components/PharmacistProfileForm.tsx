import { useEffect, useState } from 'react';
import { Controller, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { z } from 'zod';
import {
  Alert,
  Button,
  Card,
  CardContent,
  Chip,
  FormControl,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  Switch,
  TextField,
  Typography,
} from '@mui/material';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import type {
  PharmacistResponse,
  PharmacistSpecialization,
  UpsertPharmacistProfileRequest,
  VerificationStatus,
} from '../api/pharmacistApi';
import { useSavePharmacistProfile, useUpdateAvailability } from '../hooks/usePharmacistProfile';

/**
 * Profile form validation (contract §3.6 limits):
 * - licenseNumber is required on CREATE only. The backend does not change
 *   it on update, and the PUT body omits it.
 * - issuingAuthority max 256 chars; licenseDocumentUrl max 2048 chars and
 *   http(s) when present; bio max 2000 chars; fee >= 0.
 */
function profileFormSchema(t: TFunction, requireLicense: boolean) {
  return z.object({
    licenseNumber: requireLicense
      ? z.string().trim().min(1, t('consultation.profile.required'))
      : z.string(),
    issuingAuthority: z.string().trim().max(256, t('consultation.profile.tooLong', { max: 256 })),
    licenseDocumentUrl: z
      .string()
      .trim()
      .max(2048, t('consultation.profile.tooLong', { max: 2048 }))
      .refine((v) => !v || /^https?:\/\//i.test(v), t('consultation.profile.urlInvalid')),
    specialization: z.enum(['ClinicalPharmacy', 'HerbalAndComplementaryMedicine']),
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

const statusChipColor: Record<VerificationStatus, 'success' | 'warning' | 'error' | 'default'> = {
  Approved: 'success',
  PendingReview: 'warning',
  Rejected: 'error',
  Suspended: 'default',
};

const statusKey: Record<VerificationStatus, string> = {
  PendingReview: 'consultation.profile.status.pendingReview',
  Approved: 'consultation.profile.status.approved',
  Rejected: 'consultation.profile.status.rejected',
  Suspended: 'consultation.profile.status.suspended',
};

interface PharmacistProfileFormProps {
  /** null = no profile yet (create mode). */
  profile: PharmacistResponse | null;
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
  profile: PharmacistResponse;
  hideAvailability: boolean;
  onEdit: () => void;
}) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const availability = useUpdateAvailability();
  const documentUrl = safeDocumentUrl(profile.licenseDocumentUrl);
  const status = profile.verificationStatus;

  return (
    <Card>
      <CardContent>
        <Stack sx={{ gap: 1.5 }}>
          <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center', gap: 1, flexWrap: 'wrap' }}>
            <Typography variant="h6">{t('consultation.profile.title')}</Typography>
            <Chip
              label={t(statusKey[status])}
              color={statusChipColor[status]}
              size="small"
            />
          </Stack>
          <Typography>
            {t('consultation.profile.specialization')}:{' '}
            {t(
              profile.specialization === 'ClinicalPharmacy'
                ? 'consultation.profile.clinicalPharmacy'
                : 'consultation.profile.herbalSpecialization',
            )}
          </Typography>
          <Typography>{t('consultation.profile.feeValue', { amount: profile.consultationFee })}</Typography>
          <Typography>
            {t('consultation.profile.availabilityValue', {
              available: profile.isAvailableForRequests
                ? t('consultation.profile.available')
                : t('consultation.profile.unavailable'),
            })}
          </Typography>
          <Typography>{t('consultation.profile.licenseNumberValue', { number: profile.syndicateLicenseNumber })}</Typography>
          {profile.issuingAuthority && (
            <Typography>
              {t('consultation.profile.issuingAuthority')}: {profile.issuingAuthority}
            </Typography>
          )}
          {documentUrl && (
            <Typography component="a" href={documentUrl} target="_blank" rel="noreferrer">
              {t('consultation.profile.licenseDocumentUrl')}
            </Typography>
          )}
          {profile.bio && <Typography dir="auto">{profile.bio}</Typography>}
          {profile.verifiedAtUtc && (
            <Typography variant="caption">
              {t('consultation.profile.verifiedAt', { date: formatDateTime(profile.verifiedAtUtc, language) })}
            </Typography>
          )}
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
          {!hideAvailability && availability.isError && (
            <Alert severity="error">{availability.error.message}</Alert>
          )}
          <Stack direction="row" sx={{ gap: 1 }}>
            <Button variant="outlined" onClick={onEdit}>
              {t('consultation.profile.editProfile')}
            </Button>
          </Stack>
        </Stack>
      </CardContent>
    </Card>
  );
}

function ProfileForm({
  profile,
  onCancel,
  saveState,
}: {
  profile: PharmacistResponse | null;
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
      issuingAuthority: profile?.issuingAuthority ?? '',
      licenseDocumentUrl: profile?.licenseDocumentUrl ?? '',
      specialization: (profile?.specialization ?? 'ClinicalPharmacy') as PharmacistSpecialization,
      bio: profile?.bio ?? '',
      consultationFee: profile?.consultationFee ?? 0,
    },
  });

  const onSubmit = (values: ProfileFormValues) => {
    const data: UpsertPharmacistProfileRequest = {
      issuingAuthority: values.issuingAuthority.trim() || null,
      licenseDocumentUrl: values.licenseDocumentUrl.trim() || null,
      specialization: values.specialization,
      bio: values.bio.trim() || null,
      consultationFee: values.consultationFee,
    };
    // PUT does not change the license number (contract §3.6) — send it on
    // create only.
    if (isCreate) data.licenseNumber = values.licenseNumber.trim();
    saveState.mutate({ data, isCreate });
  };

  return (
    <Card>
      <CardContent>
        <Stack
        component="form"
        noValidate
        onSubmit={(e) => void handleSubmit(onSubmit)(e)}
        sx={{ gap: 2 }}
      >
          <Typography variant="h6">
            {t(isCreate ? 'consultation.profile.createTitle' : 'consultation.profile.editTitle')}
          </Typography>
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
            label={t('consultation.profile.issuingAuthority')}
            error={Boolean(errors.issuingAuthority)}
            helperText={errors.issuingAuthority?.message}
            {...register('issuingAuthority')}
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
                  <MenuItem value="ClinicalPharmacy">{t('consultation.profile.clinicalPharmacy')}</MenuItem>
                  <MenuItem value="HerbalAndComplementaryMedicine">
                    {t('consultation.profile.herbalSpecialization')}
                  </MenuItem>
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
      </CardContent>
    </Card>
  );
}
