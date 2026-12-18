import { useState } from 'react';
import { Alert, Box, Stack, ToggleButton, ToggleButtonGroup, Typography } from '@mui/material';
import CheckCircleOutlined from '@mui/icons-material/CheckCircleOutlined';
import PowerSettingsNew from '@mui/icons-material/PowerSettingsNew';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { numericSx, tokens } from '@/shared/theme/theme';
import { PharmacistProfileForm } from '../components/PharmacistProfileForm';
import { SlotsCard } from '../components/SlotsCard';
import { GroupLabel, SectionCard } from '../components/detailUi';
import { WeeklySchedule } from '../components/WeeklySchedule';
import { usePharmacistProfile, useUpdateAvailability } from '../hooks/usePharmacistProfile';
import { usePublishSlots } from '../hooks/useSlots';

/**
 * Real (backend) availability — ported from the prepared fix in the old
 * project (`availability-signalr-fix`, `RealAvailabilityPage`).
 *
 * The backend has NO weekly-slot or time-zone endpoints — availability is a
 * single boolean, `PUT /consultations/consultants/me/availability` with an
 * EXPLICIT `{ isAvailable }` (see consultantApi; an empty body would toggle
 * the current state, BACKEND_FIXES.md #9). Weekly slots live in their own
 * endpoints (`POST/DELETE /consultations/consultants/me/slots`,
 * `GET /consultations/consultants/{id}/slots` — see slotsApi).
 *
 * Time zone is pinned to Egypt (Africa/Cairo) in the UI only (2026-12-02,
 * user decision) — the backend stores UTC and has no time-zone setting, so
 * the "now" time is formatted with `formatDateTime(..., EGYPT_TIME_ZONE)`.
 * Egypt is the product's market; there is no device-zone or per-user zone.
 *
 * The weekly schedule card is BACKEND-BACKED (P1, 2026-12-09): saving
 * publishes the pattern as concrete slots for the next 4 weeks (one
 * slot per range, Cairo wall time → UTC — see `utils/slots.ts`), and
 * the SlotsCard below it lists the posted slots with delete. The old
 * device-only localStorage schedule is gone; localStorage now holds
 * only the draft pattern. See NEWBACKEND-ALIGNMENT-2026-12-08.md §14.
 *
 * Layout: one work surface. The faceplate carries the current status as a
 * tag; below it the status section (toggle + time zone) sits beside the
 * profile form, then the weekly schedule and the posted slots, each a
 * heading over a hairline rule.
 *
 * Two states only: Available (`isAvailableForRequests`) / Offline. There is
 * no `busy` on the backend. Turning availability ON requires an Approved
 * profile — the backend rejects it otherwise (400), so the button is
 * disabled until approval, with an explanation. Going offline asks for
 * confirmation first, because it stops new assignments.
 *
 * The profile form stays on this page (below the toggle) because it has no
 * route of its own — it is the only place to create/edit a pharmacist
 * profile. Its own toggle is hidden here (`hideAvailability`) so there is
 * exactly one availability control on the page.
 *
 * DELIBERATE deviation from the prepared fix: the old page wrapped the
 * toggle in `<Can permission={consultationAvailabilityManage}>`. That
 * permission does NOT exist in the backend — the v2 catalogue is exactly
 * the 4 keys the backend issues (permissions.ts, BACKEND_FIXES.md #19).
 * The route is already pharmacist-only (registry: module + role), and the
 * backend enforces PharmacistOnly + Approved-for-true, so no permission
 * gate belongs here.
 */

// Egypt is the product's market and the backend has no time-zone setting —
// the time zone is pinned here, in the UI only (user decision 2026-12-02).
// The backend keeps storing UTC; only the displayed "now" time uses it.
const EGYPT_TIME_ZONE = 'Africa/Cairo';

export function AvailabilityPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [confirmOffline, setConfirmOffline] = useState(false);
  const profile = usePharmacistProfile();
  const availability = useUpdateAvailability();
  const publishSlots = usePublishSlots(profile.data?.id ?? null);

  // A 404 means "no profile yet" — show the create form, not an error screen.
  const noProfile = profile.error instanceof ApiError && profile.error.status === 404;
  const isAvailable = profile.data?.isAvailableForRequests ?? false;
  const approved = profile.data?.verificationStatus === 'Approved';

  const change = (next: boolean) => {
    if (next === isAvailable || availability.isPending) return;
    if (isAvailable && !next) setConfirmOffline(true);
    else availability.mutate(next);
  };

  return (
    <>
      <PageHeader
        title={t('consultation.availability.title')}
        subtitle={t('consultation.availability.subtitle')}
        titleAdornment={
          profile.data ? (
            <StatusBadge
              tone={isAvailable ? 'success' : 'neutral'}
              indicator={isAvailable ? 'dot' : 'square'}
              label={t(`consultation.availability.status.${isAvailable ? 'available' : 'offline'}`)}
            />
          ) : undefined
        }
      />
      {profile.isLoading && <LoadingState minHeight={220} />}
      {profile.isError && !noProfile && <ErrorState onRetry={() => void profile.refetch()} />}
      {noProfile && (
        <Stack sx={{ gap: 2 }}>
          <Alert severity="info" variant="outlined">
            {t('consultation.availability.noWeeklyAvailability')}
          </Alert>
          <PharmacistProfileForm profile={null} />
        </Stack>
      )}
      {profile.data && (
        <Stack sx={{ gap: tokens.sectionGap }}>
          <Box
            sx={{
              display: 'grid',
              gridTemplateColumns: { xs: '1fr', lg: 'minmax(0, 1fr) minmax(0, 2fr)' },
              columnGap: 4,
              rowGap: tokens.sectionGap,
              alignItems: 'start',
            }}
          >
            <SectionCard title={t('consultation.availability.statusTitle')}>
              {/* The one availability control; the pressed option is the current state. */}
              <ToggleButtonGroup
                exclusive
                fullWidth
                value={isAvailable ? 'available' : 'offline'}
                onChange={(_, v: string | null) => {
                  if (v === 'available') change(true);
                  else if (v === 'offline') change(false);
                }}
                aria-label={t('consultation.availability.controlLabel')}
                disabled={availability.isPending}
                sx={{ '& .MuiToggleButton-root': { gap: 0.75, py: 1 } }}
              >
                <ToggleButton value="available" color="success" disabled={!approved && !isAvailable}>
                  <CheckCircleOutlined fontSize="small" />
                  {t('consultation.availability.status.available')}
                </ToggleButton>
                <ToggleButton value="offline">
                  <PowerSettingsNew fontSize="small" />
                  {t('consultation.availability.status.offline')}
                </ToggleButton>
              </ToggleButtonGroup>
              {!approved && (
                <Alert severity="warning" variant="outlined">
                  {t('consultation.availability.needsApproval')}
                </Alert>
              )}
              {/* Time zone: the time is rendered once (no ticking interval), in Egypt time. */}
              <Box sx={{ pt: 1.5, borderTop: '1px solid', borderColor: 'surface.line2' }}>
                <GroupLabel>{t('consultation.availability.timezoneTitle')}</GroupLabel>
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {t('consultation.availability.timezoneNote', { zone: EGYPT_TIME_ZONE })}
                </Typography>
                <Typography variant="body2" sx={{ ...numericSx, mt: 0.5, fontWeight: 500 }}>
                  {t('consultation.availability.nowInZone', {
                    time: formatDateTime(new Date().toISOString(), language, EGYPT_TIME_ZONE),
                    zone: EGYPT_TIME_ZONE,
                  })}
                </Typography>
              </Box>
            </SectionCard>
            <PharmacistProfileForm profile={profile.data} hideAvailability />
          </Box>
          {/* Weekly schedule — backend-backed: saving publishes slots
              for the next 4 weeks (see usePublishSlots). */}
          <WeeklySchedule onPublish={(value) => publishSlots.mutateAsync(value)} publishing={publishSlots.isPending} />
          {/* Posted slots — the backend list for the next 4 weeks, with delete. */}
          <SlotsCard profileId={profile.data.id} />
        </Stack>
      )}
      <ConfirmDialog
        open={confirmOffline}
        title={t('consultation.availability.confirmTitle')}
        message={t('consultation.availability.confirmOffline')}
        confirmLabel={t('consultation.availability.confirmAction')}
        loading={availability.isPending}
        onClose={() => setConfirmOffline(false)}
        onConfirm={() => {
          setConfirmOffline(false);
          availability.mutate(false);
        }}
      />
    </>
  );
}
