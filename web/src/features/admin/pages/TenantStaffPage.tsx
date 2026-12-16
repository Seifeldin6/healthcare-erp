import { useMemo, useState } from 'react';
import {
  Box,
  Button,
  FormControl,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  Typography,
} from '@mui/material';
import PersonAddOutlined from '@mui/icons-material/PersonAddOutlined';
import LocalHospitalOutlined from '@mui/icons-material/LocalHospitalOutlined';
import SupportAgentOutlined from '@mui/icons-material/SupportAgentOutlined';
import { useTranslation } from 'react-i18next';
import { FilterBar } from '@/shared/components/FilterBar';
import { PageHeader } from '@/shared/components/PageHeader';
import { DataTable, type Column } from '@/shared/components/DataTable';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime } from '@/shared/utils/format';
import { Pager } from '@/shared/components/Pager';
import { useUrlFilters } from '@/shared/components/useUrlFilters';
import { numericSx } from '@/shared/theme/theme';
import { TENANT_STAFF_ROLES, type TenantStaffResponse, type TenantStaffRole } from '../api/tenantStaffApi';
import {
  useCreateTenantStaff,
  useTenantStaff,
  useUpdateTenantStaffStatus,
} from '../hooks/useTenantStaff';
import { CreateStaffDialog } from '../components/CreateStaffDialog';
import { PersonCell } from '@/shared/components/PersonCell';

const PAGE_SIZE = 20;

type RoleFilter = 'all' | TenantStaffRole;
type StatusFilter = 'all' | 'active' | 'inactive';

/**
 * Localized label for a staff role. The backend only ever returns the
 * three provisionable roles; an unknown value passes through raw
 * instead of crashing (same convention as
 * consultantSpecializationLabel).
 */
function staffRoleLabel(role: string, t: (key: string) => string): string {
  return (TENANT_STAFF_ROLES as readonly string[]).includes(role)
    ? t(`admin.tenantStaff.roles.${role as TenantStaffRole}`)
    : role;
}

/**
 * TenantAdmin staff page — the tenant's Doctor/Reception/Nurse
 * accounts (GET /api/tenant/staff, newest first). TenantAdmin-only
 * (registry: roles ['TenantAdmin'], path /app/tenant/staff — the
 * backend enforces the TenantAdmin policy too and 403s a caller with
 * no tenant context, so a SuperAdmin sees the error state here, not
 * an empty list).
 *
 * Faceplate header, one filter row, DataTable with its own loading /
 * error / empty states, Pager and a mobile renderCard. Filters are
 * server-side (role + isActive query params), kept in the URL, and
 * reset to page 1 on change.
 */
export function TenantStaffPage() {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const [pageNumber, setPageNumber] = useState(1);
  const f = useUrlFilters({ role: 'all', status: 'all' });
  const roleFilter = f.filters.role as RoleFilter;
  const statusFilter = f.filters.status as StatusFilter;
  const [createRole, setCreateRole] = useState<TenantStaffRole | null>(null);
  const [confirmTarget, setConfirmTarget] = useState<{
    staff: TenantStaffResponse;
    isActive: boolean;
  } | null>(null);

  const query = useTenantStaff({
    pageNumber,
    pageSize: PAGE_SIZE,
    role: roleFilter === 'all' ? undefined : roleFilter,
    isActive: statusFilter === 'all' ? undefined : statusFilter === 'active',
  });
  const create = useCreateTenantStaff();
  const updateStatus = useUpdateTenantStaffStatus();

  const items = useMemo(() => query.data?.items ?? [], [query.data]);

  const setFilter = (patch: { role?: string; status?: string }) => {
    f.setFilters(patch);
    setPageNumber(1);
  };
  const clearFilters = () => {
    f.clear();
    setPageNumber(1);
  };

  const activeLabel = (s: TenantStaffResponse) =>
    s.isActive ? t('consultation.profile.subscription.active') : t('consultation.profile.subscription.inactive');

  const statusAction = (staff: TenantStaffResponse) => {
    const isActive = !staff.isActive;
    return (
      <Button
        variant="outlined"
        size="small"
        color={staff.isActive ? 'error' : 'primary'}
        disabled={updateStatus.isPending}
        onClick={() => setConfirmTarget({ staff, isActive })}
      >
        {staff.isActive ? t('admin.tenantStaff.deactivate') : t('admin.tenantStaff.activate')}
      </Button>
    );
  };

  const statusBadge = (s: TenantStaffResponse) => (
    <StatusBadge tone={s.isActive ? 'success' : 'neutral'} indicator={s.isActive ? 'dot' : 'square'} label={activeLabel(s)} />
  );

  const columns: Column<TenantStaffResponse>[] = [
    {
      id: 'name',
      header: t('admin.tenantStaff.columns.name'),
      render: (s) => (
        <PersonCell name={s.fullName}>
          <Stack spacing={0.25} sx={{ minWidth: 0 }}>
            <Typography dir="auto" sx={{ fontWeight: 600, fontSize: 13.5 }}>{s.fullName}</Typography>
            <Typography variant="body2" dir="ltr" sx={{ fontSize: 12.5, color: 'text.secondary', textAlign: 'start', overflowWrap: 'anywhere' }}>
              {s.email}
            </Typography>
          </Stack>
        </PersonCell>
      ),
      sortValue: (s) => s.fullName,
    },
    {
      id: 'phone',
      header: t('admin.tenantStaff.columns.phone'),
      render: (s) => <Box component="span" dir="ltr" sx={numericSx}>{s.phoneNumber}</Box>,
      nowrap: true,
    },
    {
      id: 'role',
      header: t('admin.tenantStaff.columns.role'),
      render: (s) => staffRoleLabel(s.role, t),
    },
    {
      id: 'status',
      header: t('admin.tenantStaff.columns.status'),
      render: statusBadge,
    },
    {
      id: 'created',
      header: t('admin.tenantStaff.columns.created'),
      render: (s) => <Box component="span" dir="ltr" sx={numericSx}>{formatDateTime(s.createdAtUtc, language)}</Box>,
      sortValue: (s) => s.createdAtUtc,
      nowrap: true,
    },
    {
      id: 'actions',
      header: t('admin.history.columns.actions'),
      align: 'end',
      render: (s) => statusAction(s),
    },
  ];

  const filtered = !f.isDefault;

  return (
    <Box>
      <PageHeader
        title={t('admin.tenantStaff.title')}
        subtitle={t('admin.tenantStaff.subtitle')}
        actions={
          <>
            <Button variant="contained" startIcon={<LocalHospitalOutlined />} onClick={() => setCreateRole('Doctor')}>
              {t('admin.tenantStaff.createDoctor')}
            </Button>
            <Button variant="outlined" startIcon={<SupportAgentOutlined />} onClick={() => setCreateRole('Reception')}>
              {t('admin.tenantStaff.createReception')}
            </Button>
            <Button variant="outlined" startIcon={<PersonAddOutlined />} onClick={() => setCreateRole('Nurse')}>
              {t('admin.tenantStaff.createNurse')}
            </Button>
          </>
        }
      />
      <FilterBar direction="row" sx={{ gap: 1.5, flexWrap: 'wrap', alignItems: 'center' }} onClear={clearFilters} canClear={filtered}>
        <FormControl size="small" sx={{ minWidth: 180 }}>
          <InputLabel id="tenant-staff-role-filter">{t('admin.tenantStaff.filters.role')}</InputLabel>
          <Select
            labelId="tenant-staff-role-filter"
            label={t('admin.tenantStaff.filters.role')}
            value={roleFilter}
            onChange={(e) => setFilter({ role: e.target.value })}
          >
            <MenuItem value="all">{t('admin.tenantStaff.filters.all')}</MenuItem>
            {TENANT_STAFF_ROLES.map((role) => (
              <MenuItem key={role} value={role}>
                {t(`admin.tenantStaff.roles.${role}`)}
              </MenuItem>
            ))}
          </Select>
        </FormControl>
        <FormControl size="small" sx={{ minWidth: 180 }}>
          <InputLabel id="tenant-staff-status-filter">{t('admin.tenantStaff.filters.status')}</InputLabel>
          <Select
            labelId="tenant-staff-status-filter"
            label={t('admin.tenantStaff.filters.status')}
            value={statusFilter}
            onChange={(e) => setFilter({ status: e.target.value })}
          >
            <MenuItem value="all">{t('admin.tenantStaff.filters.all')}</MenuItem>
            <MenuItem value="active">{t('consultation.profile.subscription.active')}</MenuItem>
            <MenuItem value="inactive">{t('consultation.profile.subscription.inactive')}</MenuItem>
          </Select>
        </FormControl>
      </FilterBar>
      <DataTable
        columns={columns}
        rows={query.data ? items : undefined}
        getRowId={(s) => s.id}
        loading={query.isPending}
        fetching={query.isFetching}
        error={query.isError}
        onRetry={() => void query.refetch()}
        caption={t('admin.tenantStaff.title')}
        emptyTitle={t('admin.tenantStaff.emptyTitle')}
        emptyDescription={filtered ? t('uiCommon.emptyFiltered') : t('admin.tenantStaff.emptyBody')}
        emptyAction={filtered ? <Button variant="outlined" onClick={clearFilters}>{t('uiCommon.clearFilters')}</Button> : undefined}
        renderCard={(s) => (
          <Stack spacing={1}>
            <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 1 }}>
              <Box sx={{ minWidth: 0 }}>
                <Typography dir="auto" sx={{ fontWeight: 600, fontSize: 14 }}>{s.fullName}</Typography>
                <Typography variant="body2" sx={{ color: 'text.secondary' }}>{staffRoleLabel(s.role, t)}</Typography>
              </Box>
              {statusBadge(s)}
            </Stack>
            <Box sx={{ fontSize: 13, color: 'text.secondary' }}>
              <Box dir="ltr" sx={{ textAlign: 'start', overflowWrap: 'anywhere' }}>{s.email}</Box>
              <Box dir="ltr" sx={{ ...numericSx, textAlign: 'start' }}>{s.phoneNumber}</Box>
              <Box dir="ltr" sx={{ ...numericSx, textAlign: 'start' }}>{formatDateTime(s.createdAtUtc, language)}</Box>
            </Box>
            <Box>{statusAction(s)}</Box>
          </Stack>
        )}
        footer={
          query.data && items.length > 0 ? (
            <Pager
              pageNumber={query.data.pageNumber}
              totalPages={query.data.totalPages}
              totalCount={query.data.totalCount}
              disabled={query.isFetching}
              onChange={setPageNumber}
            />
          ) : undefined
        }
      />
      <CreateStaffDialog
        key={createRole ?? 'closed'}
        roles={createRole ? [createRole] : TENANT_STAFF_ROLES}
        open={createRole !== null}
        submitting={create.isPending}
        onClose={() => setCreateRole(null)}
        onSubmit={(request) => {
          create.mutate(request, { onSuccess: () => setCreateRole(null) });
        }}
      />
      <ConfirmDialog
        open={confirmTarget !== null}
        title={
          confirmTarget
            ? confirmTarget.isActive
              ? t('admin.tenantStaff.activate')
              : t('admin.tenantStaff.deactivate')
            : ''
        }
        message={confirmTarget ? `${confirmTarget.staff.fullName} — ${confirmTarget.staff.email}` : ''}
        confirmLabel={
          confirmTarget
            ? confirmTarget.isActive
              ? t('admin.tenantStaff.activate')
              : t('admin.tenantStaff.deactivate')
            : undefined
        }
        destructive={confirmTarget ? !confirmTarget.isActive : false}
        loading={updateStatus.isPending}
        onClose={() => setConfirmTarget(null)}
        onConfirm={() => {
          if (!confirmTarget) return;
          const { staff, isActive } = confirmTarget;
          updateStatus.mutate(
            { userId: staff.id, isActive },
            { onSuccess: () => setConfirmTarget(null) },
          );
        }}
      />
    </Box>
  );
}
