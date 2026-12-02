import type { ReactNode } from 'react';
import { Box, Button, Stack, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { useAccess } from '../hooks/useAccess';
import { useLogout } from '@/features/auth/hooks/useLogout';

/**
 * Subscription enforcement (product decision, documented in README Step 3):
 * when the logged-in user HAS a tenant whose subscription is 'expired' or
 * 'suspended', the whole console is replaced by a notice page — not a
 * silent lockout, and never a fake login. The notice names the plan and
 * offers retry (in case the subscription was just renewed) and sign-out.
 *
 * Scope: only applies when `tenant` is present. Staff without a tenant
 * (SuperAdmin / TenantAdmin) have `tenant: null` and are never blocked
 * here — the gate is about the tenant's subscription, not the user.
 * (The old comment mentioned patients here: patients can never log in
 * to this staff-only console at all, so there is no patient carve-out
 * to keep.) `subscriptionStatus: null` with a tenant present is treated
 * as active (the backend always computes a status for a tenant, so null
 * there would mean an unknown response shape — fail open to the module
 * gates rather than inventing a lockout).
 */
export function SubscriptionGate({ children }: { children: ReactNode }) {
  const { t } = useTranslation();
  const { entitlements, refresh } = useAccess();
  const logout = useLogout();

  const status = entitlements?.subscriptionStatus;
  const blocked =
    entitlements?.tenant !== null && entitlements?.tenant !== undefined && (status === 'expired' || status === 'suspended');

  if (!blocked) return <>{children}</>;

  const expired = status === 'expired';
  const plan = entitlements?.planName ?? '—';
  return (
    <Box sx={{ minHeight: '100vh', display: 'grid', placeItems: 'center', bgcolor: 'background.default', px: 2 }}>
      <Stack sx={{ maxWidth: 520, textAlign: 'center', alignItems: 'center', gap: 2 }}>
        <Typography variant="h4">
          {t(expired ? 'access.subscriptionExpiredTitle' : 'access.subscriptionSuspendedTitle')}
        </Typography>
        <Typography color="text.secondary">
          {t(expired ? 'access.subscriptionExpiredBody' : 'access.subscriptionSuspendedBody', { plan })}
        </Typography>
        <Stack direction="row" sx={{ gap: 1.5 }}>
          <Button variant="contained" onClick={() => void refresh()}>
            {t('common.retry')}
          </Button>
          <Button variant="outlined" onClick={() => void logout()}>
            {t('nav.logout')}
          </Button>
        </Stack>
      </Stack>
    </Box>
  );
}
