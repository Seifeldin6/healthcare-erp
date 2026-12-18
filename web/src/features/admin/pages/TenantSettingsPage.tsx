import { useEffect, useState } from 'react';
import {
  Box,
  Button,
  FormControlLabel,
  Stack,
  Switch,
  TextField,
  Typography,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import { ErrorState } from '@/shared/components/ErrorState';
import { EmptyState } from '@/shared/components/EmptyState';
import { LoadingState } from '@/shared/components/LoadingState';
import { PageHeader } from '@/shared/components/PageHeader';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { useAuthStore } from '@/app/store/authStore';
import { SurfaceSection } from '../components/SurfaceSection';
import { useTenantCenters, useUpdateTenantSettings } from '../hooks/useTenantSettings';
import type { HospitalCenterResponse } from '../api/tenantSettingsApi';

/**
 * The tenant's hospital-booking settings — PATCH /api/tenant/settings,
 * TenantAdmin-only (registry: TENANT_ADMIN_ROLES). There is NO tenant
 * settings GET, so the current value is read from GET
 * /api/hospital-bookings/hospitals (the global list of active centers)
 * and filtered client-side by the session tenantId.
 *
 * The form sets `allowReceptionRescheduleOrSwap` for the tenant's
 * centers: when the tenant has exactly one center the PATCH carries
 * that center's id; when it has several, `hospitalCenterId` is null
 * and the backend updates ALL of them (the page says so). The reason
 * is optional and recorded in the audit log. On success the centers
 * query refreshes and the current-value badges update.
 */
export function TenantSettingsPage() {
  const { t } = useTranslation();
  const tenantId = useAuthStore((s) => s.user?.tenantId);
  const centersQuery = useTenantCenters();
  const updateSettings = useUpdateTenantSettings();

  const [allow, setAllow] = useState(false);
  const [reason, setReason] = useState('');
  const [initialized, setInitialized] = useState(false);

  // The tenant's own centers only — the endpoint returns every
  // tenant's active centers, so the session tenantId is the filter.
  // With no tenant context (a SuperAdmin) nothing matches and the
  // page shows the no-centers state.
  const centers: HospitalCenterResponse[] = (centersQuery.data?.items ?? []).filter(
    (c) => tenantId !== null && tenantId !== undefined && c.tenantId === tenantId,
  );

  // Seed the switch from the first center once the list loads. The
  // switch is the value the form will SAVE, not a live per-center
  // control — when several centers disagree, the first one's value
  // is only the starting point.
  useEffect(() => {
    if (centersQuery.isSuccess && !initialized && centers.length > 0) {
      const first = centers[0];
      if (first) {
        setAllow(first.allowReceptionRescheduleOrSwap);
        setInitialized(true);
      }
    }
  }, [centersQuery.isSuccess, initialized, centers]);

  const submit = () => {
    const trimmed = reason.trim();
    const single = centers.length === 1 ? centers[0] : undefined;
    updateSettings.mutate({
      allowReceptionRescheduleOrSwap: allow,
      hospitalCenterId: single ? single.id : null,
      reason: trimmed ? trimmed : null,
    });
  };

  return (
    <Box>
      <PageHeader title={t('tenant.settings.title')} subtitle={t('tenant.settings.subtitle')} />
      {centersQuery.isPending && <LoadingState minHeight={220} />}
      {centersQuery.isError && <ErrorState onRetry={() => void centersQuery.refetch()} />}
      {centersQuery.isSuccess && centers.length === 0 && (
        <EmptyState
          title={t('tenant.settings.noCentersTitle')}
          description={t('tenant.settings.noCentersBody')}
        />
      )}
      {centersQuery.isSuccess && centers.length > 0 && (
        <>
          <SurfaceSection
            title={t('tenant.settings.centers')}
            description={centers.length > 1 ? t('tenant.settings.appliesToAll', { count: centers.length }) : undefined}
          >
            <Box component="ul" sx={{ m: 0, p: 0, listStyle: 'none', borderTop: '1px solid', borderBottom: '1px solid', borderColor: 'divider' }}>
              {centers.map((center) => (
                <Box
                  component="li"
                  key={center.id}
                  sx={{
                    display: 'flex', alignItems: 'center', gap: 2, flexWrap: 'wrap', px: { xs: 0, sm: 1.5 }, py: 1.25, minHeight: 44,
                    '& + &': { borderTop: '1px solid', borderColor: 'surface.line2' },
                  }}
                >
                  <Typography dir="auto" sx={{ fontWeight: 600, fontSize: 14, flex: 1, minWidth: 0 }}>
                    {center.name}
                  </Typography>
                  <StatusBadge
                    tone={center.allowReceptionRescheduleOrSwap ? 'success' : 'neutral'}
                    indicator={center.allowReceptionRescheduleOrSwap ? 'dot' : 'square'}
                    label={`${t('tenant.settings.currentValue')}: ${t(
                      center.allowReceptionRescheduleOrSwap
                        ? 'tenant.settings.enabled'
                        : 'tenant.settings.disabled',
                    )}`}
                  />
                </Box>
              ))}
            </Box>
          </SurfaceSection>
          <SurfaceSection title={t('tenant.settings.allowReception')} description={t('tenant.settings.allowReceptionHint')}>
            <Stack spacing={2} sx={{ maxWidth: 640 }}>
              <FormControlLabel
                sx={{ mx: 0, gap: 1 }}
                control={
                  <Switch
                    checked={allow}
                    onChange={(e) => setAllow(e.target.checked)}
                    disabled={updateSettings.isPending}
                    slotProps={{ input: { 'aria-label': t('tenant.settings.allowReception') } }}
                  />
                }
                label={t(allow ? 'tenant.settings.enabled' : 'tenant.settings.disabled')}
              />
              <TextField
                fullWidth
                multiline
                minRows={2}
                label={t('tenant.settings.reason')}
                helperText={t('tenant.settings.reasonHint')}
                value={reason}
                onChange={(e) => setReason(e.target.value)}
                disabled={updateSettings.isPending}
                slotProps={{ htmlInput: { dir: 'auto' } }}
              />
              <Box>
                <Button
                  variant="contained"
                  onClick={submit}
                  disabled={updateSettings.isPending}
                >
                  {updateSettings.isPending
                    ? t('tenant.settings.submitting')
                    : t('tenant.settings.submit')}
                </Button>
              </Box>
            </Stack>
          </SurfaceSection>
        </>
      )}
    </Box>
  );
}
