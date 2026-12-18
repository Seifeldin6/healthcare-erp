import { useMemo, useState } from 'react';
import { Box, Button, FormControl, IconButton, InputLabel, Menu, MenuItem, Select, Stack, Typography } from '@mui/material';
import MoreVert from '@mui/icons-material/MoreVert';
import { Link as RouterLink } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { ErrorState } from '@/shared/components/ErrorState';
import { LoadingState } from '@/shared/components/LoadingState';
import { FilterBar } from '@/shared/components/FilterBar';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ReasonDialog } from '@/shared/components/ReasonDialog';
import { useApiMutation } from '@/shared/hooks/useApiMutation';
import { ADMIN_TENANTS_X_ERRORS } from '@/shared/i18n/locales/modules/adminTenantsX';
import { useUiStore } from '@/app/store/uiStore';
import { formatDate } from '@/shared/utils/format';
import { Pager } from '@/shared/components/Pager';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { consultantSubscriptionLabel } from '@/features/consultation/components/PharmacistProfileForm';
import { ADMIN_SUBSCRIPTION_STATUSES, type AdminSubscriptionStatus } from '../api/adminConsultantApi';
import {
  TENANT_TYPES,
  adminTenantApi,
  adminTenantKeys,
  type TenantResponse,
  type TenantType,
  type SubscriptionPlan,
} from '../api/adminTenantApi';
import { useAdminTenants } from '../hooks/useAdminTenants';
import { CreateTenantDialog } from '../components/CreateTenantDialog';
import { TenantSubscriptionDialog } from '../components/TenantSubscriptionDialog';
import { PersonCell } from '@/shared/components/PersonCell';
import { toneIndicator } from '../components/toneIndicator';

const PAGE_SIZE = 20;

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

/**
 * `subscriptionPlan` is the billing plan's code: the three seeded plans
 * have a label, a plan created later is shown by its raw code.
 */
function planLabel(code: string, t: (key: string) => string): string {
  const key = (subscriptionPlanKey as Record<string, string | undefined>)[code];
  return key ? t(key) : code;
}

/** Only hospital and clinic tenants are provisioned with a center (`IsProvisionable`). */
function isProvisionable(type: TenantType): boolean {
  return type === 'Hospital' || type === 'Clinic';
}

/** Absolute path of the per-tenant subscription console. */
export function tenantSubscriptionPath(tenantId: string): string {
  return `/app/admin/tenants/${tenantId}/subscription`;
}

/**
 * SuperAdmin tenants — the organizations on the platform (GET
 * /api/admin/tenants, newest first). SuperAdmin-only: the route and
 * every endpoint used here sit behind the backend "SuperAdmin" policy.
 *
 * The two filters are server-side (`subscriptionStatus`, `tenantType`).
 * Row actions: "Subscription & payments" opens
 * TenantSubscriptionAdminPage (billing routes); "Edit subscription"
 * opens TenantSubscriptionDialog (the deprecated PATCH adapter); the
 * overflow menu activates/deactivates the tenant (PATCH .../status,
 * reason required) and re-runs provisioning (POST .../provision, reason
 * required, hospitals and clinics only — pharmacies are refused with
 * TENANT_NOT_PROVISIONABLE).
 */
export function TenantsPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [pageNumber, setPageNumber] = useState(1);
  // Filters live in the URL (shareable, survive a reload); paging resets on change.
  const urlFilters = useUrlFilters({ subscription: '', type: '' });
  const subscriptionFilter = urlFilters.filters.subscription as AdminSubscriptionStatus | '';
  const typeFilter = urlFilters.filters.type as TenantType | '';
  const [createOpen, setCreateOpen] = useState(false);
  const [editingTenant, setEditingTenant] = useState<TenantResponse | null>(null);
  const [menu, setMenu] = useState<{ anchor: HTMLElement; tenant: TenantResponse } | null>(null);
  const [statusTenant, setStatusTenant] = useState<TenantResponse | null>(null);
  const [provisionTenant, setProvisionTenant] = useState<TenantResponse | null>(null);

  const updateStatus = useApiMutation({
    mutationFn: (v: { tenantId: string; isActive: boolean; reason: string }) =>
      adminTenantApi.updateTenantStatus(v.tenantId, { isActive: v.isActive, reason: v.reason }),
    invalidate: [adminTenantKeys.all],
    errorCodes: ADMIN_TENANTS_X_ERRORS,
    success: (r) => t(r.isActive ? 'adminTenantsX.status.activated' : 'adminTenantsX.status.deactivated'),
    onSuccess: () => setStatusTenant(null),
  });
  const reprovision = useApiMutation({
    mutationFn: (v: { tenantId: string; reason: string }) => adminTenantApi.reprovisionTenant(v.tenantId, v.reason),
    errorCodes: ADMIN_TENANTS_X_ERRORS,
    success: 'adminTenantsX.provision.done',
    onSuccess: () => setProvisionTenant(null),
  });

  const rowActions = (tenant: TenantResponse) => (
    <Stack direction="row" spacing={0.5} sx={{ alignItems: 'center', justifyContent: 'flex-end', flexWrap: 'wrap', rowGap: 0.5 }}>
      <Button component={RouterLink} to={tenantSubscriptionPath(tenant.id)} variant="contained" size="small" disableElevation>
        {t('adminTenantsX.actions.manage')}
      </Button>
      <Button variant="outlined" size="small" onClick={() => setEditingTenant(tenant)}>
        {t('admin.tenants.subscriptionEdit.title')}
      </Button>
      <IconButton
        size="small"
        aria-label={t('adminTenantsX.actions.more', { name: tenant.name })}
        aria-haspopup="menu"
        onClick={(e) => setMenu({ anchor: e.currentTarget, tenant })}
      >
        <MoreVert fontSize="small" />
      </IconButton>
    </Stack>
  );

  const query = useAdminTenants({
    pageNumber,
    pageSize: PAGE_SIZE,
    subscriptionStatus: subscriptionFilter || undefined,
    tenantType: typeFilter || undefined,
  });

  const items = useMemo(() => query.data?.items ?? [], [query.data]);
  const totalCount = query.data?.totalCount ?? 0;
  const totalPages = query.data?.totalPages ?? 1;

  const columns: Column<TenantResponse>[] = [
    {
      id: 'name',
      header: t('admin.tenants.columns.name'),
      render: (tenant) => (
        <PersonCell name={tenant.name}>
          <Stack spacing={0.25}>
            <Typography sx={{ fontWeight: 600 }}>{tenant.name}</Typography>
            <Typography variant="body2" sx={{ color: 'text.secondary', fontSize: 12.5 }}>
              {formatDate(tenant.createdAtUtc, language)}
            </Typography>
          </Stack>
        </PersonCell>
      ),
      sortValue: (tenant) => tenant.name,
    },
    {
      id: 'type',
      header: t('admin.tenants.columns.type'),
      render: (tenant) => t(tenantTypeKey[tenant.tenantType]),
    },
    {
      id: 'plan',
      header: t('admin.tenants.columns.plan'),
      render: (tenant) => <span dir="auto">{planLabel(tenant.subscriptionPlan, t)}</span>,
    },
    {
      id: 'subscription',
      header: t('admin.tenants.columns.subscription'),
      render: (tenant) => consultantSubscriptionLabel(tenant.subscriptionStatus, t),
    },
    {
      id: 'expires',
      header: t('admin.tenants.columns.expires'),
      render: (tenant) => formatDate(tenant.subscriptionExpiresAtUtc, language),
      nowrap: true,
    },
    {
      id: 'status',
      header: t('admin.tenants.columns.status'),
      render: (tenant) => (
        <StatusBadge
          tone={tenant.isActive ? 'success' : 'neutral'}
          indicator={toneIndicator[tenant.isActive ? 'success' : 'neutral']}
          label={
            tenant.isActive
              ? t('admin.dashboard.active')
              : t('consultation.profile.subscription.inactive')
          }
        />
      ),
    },
    {
      id: 'actions',
      header: '',
      align: 'end',
      render: rowActions,
      nowrap: true,
    },
  ];

  const pagination = query.isSuccess && totalPages > 0 && (
    <Pager pageNumber={pageNumber} totalPages={totalPages} totalCount={totalCount} disabled={query.isFetching} onChange={setPageNumber} />
  );

  return (
    <Box>
      <PageHeader
        title={t('admin.tenants.title')}
        subtitle={t('admin.tenants.subtitle')}
        actions={
          <Button variant="contained" onClick={() => setCreateOpen(true)}>
            {t('admin.tenants.create')}
          </Button>
        }
      />
      <FilterBar
        direction={{ xs: 'column', sm: 'row' }}
        sx={{ gap: 1.5 }}
        onClear={() => {
          urlFilters.clear();
          setPageNumber(1);
        }}
        canClear={urlFilters.activeCount > 0}
      >
        <FormControl size="small" sx={{ minWidth: 200 }}>
          <InputLabel id="tenants-filter-subscription">
            {t('admin.tenants.filters.subscription')}
          </InputLabel>
          <Select
            labelId="tenants-filter-subscription"
            label={t('admin.tenants.filters.subscription')}
            value={subscriptionFilter}
            onChange={(e) => {
              urlFilters.setFilter('subscription', e.target.value);
              setPageNumber(1);
            }}
          >
            <MenuItem value="">{t('admin.tenants.filters.all')}</MenuItem>
            {ADMIN_SUBSCRIPTION_STATUSES.map((status) => (
              <MenuItem key={status} value={status}>
                {consultantSubscriptionLabel(status, t)}
              </MenuItem>
            ))}
          </Select>
        </FormControl>
        <FormControl size="small" sx={{ minWidth: 200 }}>
          <InputLabel id="tenants-filter-type">{t('admin.tenants.filters.type')}</InputLabel>
          <Select
            labelId="tenants-filter-type"
            label={t('admin.tenants.filters.type')}
            value={typeFilter}
            onChange={(e) => {
              urlFilters.setFilter('type', e.target.value);
              setPageNumber(1);
            }}
          >
            <MenuItem value="">{t('admin.tenants.filters.all')}</MenuItem>
            {TENANT_TYPES.map((type) => (
              <MenuItem key={type} value={type}>
                {t(tenantTypeKey[type])}
              </MenuItem>
            ))}
          </Select>
        </FormControl>
      </FilterBar>
      {query.isPending && <LoadingState minHeight={220} />}
      {query.isError && <ErrorState onRetry={() => void query.refetch()} />}
      {query.isSuccess && (
        <>
          <DataTable
            columns={columns}
            rows={items}
            getRowId={(tenant) => tenant.id}
            fetching={query.isFetching}
            caption={t('admin.tenants.title')}
            emptyTitle={t('admin.tenants.emptyTitle')}
            emptyDescription={t(urlFilters.activeCount > 0 ? 'uiCommon.emptyFiltered' : 'admin.tenants.emptyBody')}
            renderCard={(tenant) => (
              <Stack spacing={0.5}>
                <Typography sx={{ fontWeight: 600 }}>{tenant.name}</Typography>
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {t(tenantTypeKey[tenant.tenantType])} · {planLabel(tenant.subscriptionPlan, t)}
                </Typography>
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>
                  {consultantSubscriptionLabel(tenant.subscriptionStatus, t)}
                </Typography>
                <Typography variant="body2" sx={{ color: 'text.secondary', fontVariantNumeric: 'tabular-nums' }}>
                  {formatDate(tenant.subscriptionExpiresAtUtc, language)}
                </Typography>
                <Box sx={{ pt: 0.5 }}>{rowActions(tenant)}</Box>
              </Stack>
            )}
          />
          {items.length > 0 && pagination}
        </>
      )}
      <CreateTenantDialog open={createOpen} onClose={() => setCreateOpen(false)} />
      <TenantSubscriptionDialog
        open={editingTenant !== null}
        tenant={editingTenant}
        onClose={() => setEditingTenant(null)}
      />
      <Menu anchorEl={menu?.anchor ?? null} open={menu !== null} onClose={() => setMenu(null)}>
        {menu && (
          <MenuItem
            onClick={() => {
              setStatusTenant(menu.tenant);
              setMenu(null);
            }}
          >
            {t(menu.tenant.isActive ? 'adminTenantsX.actions.deactivate' : 'adminTenantsX.actions.activate')}
          </MenuItem>
        )}
        {menu && isProvisionable(menu.tenant.tenantType) && (
          <MenuItem
            onClick={() => {
              setProvisionTenant(menu.tenant);
              setMenu(null);
            }}
          >
            {t('adminTenantsX.actions.reprovision')}
          </MenuItem>
        )}
      </Menu>
      {/* Mounted per use: ReasonDialog keeps its typed reason until it is cancelled, so a dialog closed by a
          success would otherwise open pre-filled for the next tenant. */}
      {statusTenant && (
        <ReasonDialog
          open
          title={t(statusTenant.isActive ? 'adminTenantsX.status.deactivateTitle' : 'adminTenantsX.status.activateTitle', {
            name: statusTenant.name,
          })}
          hint={t(statusTenant.isActive ? 'adminTenantsX.status.deactivateHint' : 'adminTenantsX.status.activateHint')}
          confirmLabel={t(statusTenant.isActive ? 'adminTenantsX.actions.deactivate' : 'adminTenantsX.actions.activate')}
          destructive={statusTenant.isActive}
          loading={updateStatus.isPending}
          onClose={() => setStatusTenant(null)}
          onConfirm={(reason) => updateStatus.mutate({ tenantId: statusTenant.id, isActive: !statusTenant.isActive, reason })}
        />
      )}
      {provisionTenant && (
        <ReasonDialog
          open
          title={t('adminTenantsX.provision.title', { name: provisionTenant.name })}
          hint={t('adminTenantsX.provision.hint')}
          confirmLabel={t('adminTenantsX.actions.reprovision')}
          loading={reprovision.isPending}
          onClose={() => setProvisionTenant(null)}
          onConfirm={(reason) => reprovision.mutate({ tenantId: provisionTenant.id, reason })}
        />
      )}
    </Box>
  );
}
