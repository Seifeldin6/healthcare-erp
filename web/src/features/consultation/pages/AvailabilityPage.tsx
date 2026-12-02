import { useState } from 'react';
import {
  Alert,
  Box,
  Card,
  CardContent,
  Chip,
  Grid,
  Stack,
  ToggleButton,
  ToggleButtonGroup,
  Typography,
} from '@mui/material';
import CheckCircleOutlined from '@mui/icons-material/CheckCircleOutlined';
import PowerSettingsNew from '@mui/icons-material/PowerSettingsNew';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { PharmacistProfileForm } from '../components/PharmacistProfileForm';
import { usePharmacistProfile, useUpdateAvailability } from '../hooks/usePharmacistProfile';

/**
 * Real (backend) availability — ported from the prepared fix in the old
 * project (`availability-signalr-fix`, `RealAvailabilityPage`).
 *
 * The backend has NO weekly-slot or time-zone endpoints — availability is a
 * single boolean, `PUT /telepharmacy/pharmacists/me/availability` with an
 * EXPLICIT `{ isAvailable }` (see pharmacistApi; an empty body would toggle
 * the current state, BACKEND_FIXES.md #9).
 *
 * Time zone is pinned to Egypt (Africa/Cairo) in the UI only (2026-12-02,
 * user decision) — the backend stores UTC and has no time-zone setting, so
 * the "now" time is formatted with `formatDateTime(..., EGYPT_TIME_ZONE)`.
 * Egypt is the product's market; there is no device-zone or per-user zone.
 *
 * The weekly schedule card was REMOVED 2026-12-02 at the user's request —
 * deferred until the backend supports weekly slots. The `weekly` /
 * `weeklyNote` / `weeklyEmptyTitle` locale keys are kept for reuse when
 * that lands; nothing on this page renders them.
 *
 * Layout: the status card (left) and the profile form (right) are equal
 * height — the grid stretches the row and both cards fill it, so their
 * bottom edges line up. The time-zone strip is a full-width row below them.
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
        <Grid container spacing={2.5} sx={{ alignItems: 'stretch' }}>
          <Grid size={{ xs: 12, lg: 4 }}>
            <Card sx={{ height: '100%' }}>
              <CardContent sx={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
                <Typography variant="h6" sx={{ mb: 1.5 }}>
                  {t('consultation.availability.statusTitle')}
                </Typography>
                {/* Status hero: big icon + status + chip, tinted green while
                    available and neutral while offline. The toggle below
                    stays the only control; this is display only. */}
                <Box
                  sx={{
                    display: 'flex',
                    alignItems: 'center',
                    gap: 1.5,
                    p: 2,
                    mb: 1.5,
                    borderRadius: '14px',
                    bgcolor: isAvailable ? 'success.light' : 'action.hover',
                  }}
                >
                  {isAvailable ? (
                    <CheckCircleOutlined sx={{ fontSize: 38, color: 'success.main', flexShrink: 0 }} />
                  ) : (
                    <PowerSettingsNew sx={{ fontSize: 38, color: 'text.secondary', flexShrink: 0 }} />
                  )}
                  <Box sx={{ minWidth: 0, flex: 1 }}>
                    <Typography variant="body1" sx={{ fontWeight: 700, lineHeight: 1.4 }}>
                      {t(`consultation.availability.status.${isAvailable ? 'available' : 'offline'}`)}
                    </Typography>
                    <Typography variant="body2" color="text.secondary">
                      {t('consultation.availability.current')}
                    </Typography>
                  </Box>
                  <Chip
                    label={t(`consultation.availability.status.${isAvailable ? 'available' : 'offline'}`)}
                    color={isAvailable ? 'success' : 'default'}
                    size="small"
                  />
                </Box>
                {/* mt auto pushes the toggle to the bottom of the stretched
                    card, so the status card ends at the same bottom edge
                    as the profile form card. */}
                <ToggleButtonGroup
                  exclusive
                  fullWidth
                  size="small"
                  value={isAvailable ? 'available' : 'offline'}
                  onChange={(_, v: string | null) => {
                    if (v === 'available') change(true);
                    else if (v === 'offline') change(false);
                  }}
                  aria-label={t('consultation.availability.controlLabel')}
                  disabled={availability.isPending}
                  sx={{ mt: 'auto' }}
                >
                  <ToggleButton
                    value="available"
                    disabled={!approved && !isAvailable}
                    sx={{ gap: 0.75, textTransform: 'none', fontWeight: 600, py: 1 }}
                  >
                    <CheckCircleOutlined fontSize="small" />
                    {t('consultation.availability.status.available')}
                  </ToggleButton>
                  <ToggleButton value="offline" sx={{ gap: 0.75, textTransform: 'none', fontWeight: 600, py: 1 }}>
                    <PowerSettingsNew fontSize="small" />
                    {t('consultation.availability.status.offline')}
                  </ToggleButton>
                </ToggleButtonGroup>
                {!approved && (
                  <Alert severity="warning" variant="outlined" sx={{ mt: 1.5 }}>
                    {t('consultation.availability.needsApproval')}
                  </Alert>
                )}
              </CardContent>
            </Card>
          </Grid>
          <Grid size={{ xs: 12, lg: 8 }}>
            {/* The form renders its own Card at the root; the wrapper
                stretches it to the row height (equal with the status
                card) without touching the form component. */}
            <Box sx={{ height: '100%', '& > .MuiCard-root': { height: '100%' } }}>
              <PharmacistProfileForm profile={profile.data} hideAvailability />
            </Box>
          </Grid>
          {/* Time-zone strip: full-width row below the two cards. The time
              is rendered once (no ticking interval) in Egypt time. */}
          <Grid size={{ xs: 12 }}>
            <Card>
              <CardContent
                sx={{ display: 'flex', alignItems: 'center', gap: 2, flexWrap: 'wrap', py: 2 }}
              >
                <Typography variant="h6">
                  {t('consultation.availability.timezoneTitle')}
                </Typography>
                <Typography variant="body2" color="text.secondary">
                  {t('consultation.availability.timezoneNote', { zone: EGYPT_TIME_ZONE })}
                </Typography>
                <Typography variant="body2" color="text.secondary" sx={{ ms: 'auto' }}>
                  {t('consultation.availability.nowInZone', {
                    time: formatDateTime(new Date().toISOString(), language, EGYPT_TIME_ZONE),
                    zone: EGYPT_TIME_ZONE,
                  })}
                </Typography>
              </CardContent>
            </Card>
          </Grid>
        </Grid>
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
