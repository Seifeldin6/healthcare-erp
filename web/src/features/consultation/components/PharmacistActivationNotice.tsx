import { Box, Button, CircularProgress, Stack, Typography } from '@mui/material';
import HourglassTopRounded from '@mui/icons-material/HourglassTopRounded';
import Refresh from '@mui/icons-material/Refresh';
import { useTranslation } from 'react-i18next';
import { StatusBadge, type IndicatorShape } from '@/shared/components/StatusBadge';
import type { StatusTone } from '@/shared/types/common';
import { numericSx, tokens } from '@/shared/theme/theme';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { useLogout } from '@/features/auth/hooks/useLogout';
import type { VerificationStatus } from '../api/consultantApi';
import { usePharmacistProfile } from '../hooks/usePharmacistProfile';

const statusTone: Record<VerificationStatus, { tone: StatusTone; indicator: IndicatorShape }> = {
  Approved: { tone: 'success', indicator: 'dot' },
  PendingReview: { tone: 'warning', indicator: 'diamond' },
  Rejected: { tone: 'error', indicator: 'square' },
  Suspended: { tone: 'neutral', indicator: 'square' },
};

const statusKey: Record<VerificationStatus, string> = {
  PendingReview: 'consultation.profile.status.pendingReview',
  Approved: 'consultation.profile.status.approved',
  Rejected: 'consultation.profile.status.rejected',
  Suspended: 'consultation.profile.status.suspended',
};

/**
 * Shown instead of the generic "module not in your plan" message to a
 * pharmacist who signed up on their own: the account has no organisation
 * yet, so the backend's entitlements carry no modules. Nothing is unlocked
 * client-side (entitlements are never fabricated) — this only explains the
 * situation, shows the verification status from the backend, and lets the
 * user re-check once an administrator has activated the account.
 */
export function PharmacistActivationNotice() {
  const { t } = useTranslation();
  const { refresh } = useAccess();
  const logout = useLogout();
  const profile = usePharmacistProfile();
  const status = profile.data?.verificationStatus;

  return (
    <Box sx={{ minHeight: '60vh', display: 'grid', placeItems: 'center', px: 2, py: 4 }}>
      <Box
        component="section"
        aria-labelledby="activation-title"
        sx={{ maxWidth: 560, width: '100%', border: '1px solid', borderColor: 'surface.frame', borderRadius: tokens.radius, bgcolor: 'background.paper' }}
      >
        <Box sx={{ display: 'flex', gap: 1.5, alignItems: 'flex-start', px: { xs: 2.5, sm: 3 }, pt: 2.5, pb: 2, borderBottom: '1px solid', borderColor: 'divider' }}>
          <HourglassTopRounded aria-hidden sx={{ fontSize: 24, color: 'status.warnDot', mt: 0.25 }} />
          <Box sx={{ minWidth: 0 }}>
            <Typography id="activation-title" component="h1" sx={{ fontSize: 18, fontWeight: 600, lineHeight: 1.4, textWrap: 'balance' }}>
              {t('access.activation.title')}
            </Typography>
            <Typography variant="body2" sx={{ mt: 0.5, color: 'text.secondary' }}>
              {t('access.activation.body')}
            </Typography>
          </Box>
        </Box>

        <Box sx={{ px: { xs: 2.5, sm: 3 }, py: 2 }}>
          {profile.isPending ? (
            <Box sx={{ display: 'grid', placeItems: 'center', py: 1 }}>
              <CircularProgress size={24} aria-label={t('common.loading')} />
            </Box>
          ) : profile.data ? (
            <Box component="dl" sx={{ m: 0, display: 'grid', gridTemplateColumns: 'auto 1fr', columnGap: 2, rowGap: 1.25, alignItems: 'center' }}>
              <Typography component="dt" variant="body2" sx={{ color: 'text.secondary' }}>{t('access.activation.verification')}</Typography>
              <Box component="dd" sx={{ m: 0, justifySelf: 'end' }}>
                {status && <StatusBadge tone={statusTone[status].tone} indicator={statusTone[status].indicator} label={t(statusKey[status])} />}
              </Box>
              <Typography component="dt" variant="body2" sx={{ color: 'text.secondary' }}>{t('access.activation.license')}</Typography>
              <Typography component="dd" variant="body2" dir="ltr" sx={{ m: 0, justifySelf: 'end', fontWeight: 600, ...numericSx, overflowWrap: 'anywhere' }}>
                {profile.data.syndicateLicenseNumber}
              </Typography>
            </Box>
          ) : (
            <Typography variant="body2" sx={{ color: 'text.secondary' }}>{t('access.activation.noProfile')}</Typography>
          )}
        </Box>

        <Stack direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5, px: { xs: 2.5, sm: 3 }, pb: 2.5 }}>
          <Button
            variant="contained"
            startIcon={<Refresh aria-hidden />}
            onClick={() => {
              void refresh();
              void profile.refetch();
            }}
          >
            {t('access.activation.checkAgain')}
          </Button>
          <Button variant="outlined" onClick={() => void logout()}>
            {t('nav.logout')}
          </Button>
        </Stack>
      </Box>
    </Box>
  );
}
