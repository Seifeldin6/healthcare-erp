import { useMemo } from 'react';
import { Autocomplete, TextField } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { adminTenantApi } from '@/features/admin/api/adminTenantApi';
import { adminConsultantApi } from '@/features/admin/api/adminConsultantApi';
import { tenantStaffApi } from '@/features/admin/api/tenantStaffApi';
import { useBranches } from '@/features/session/hooks/useBranches';
import { useDoctorOptions } from '@/features/inpatient/hooks/useInpatientContext';
import { useAllPayers, useDepartmentOptions, type Option } from '@/features/billing/components/billingUi';
import type { ReportFilterInfo } from '../api/reportsApi';

/** Roles that work inside a tenant (and can read its branches, departments, payers). */
const TENANT_ROLES = ['TenantAdmin', 'Reception', 'Doctor', 'Nurse'];
const MAX_PAGES = 20;

/** Which list API names the ids of a Guid filter (backend report sources: Core, HospitalBookings, Accounting). */
type Source = 'tenant' | 'consultant' | 'branch' | 'department' | 'doctor' | 'staff' | 'payer';
const SOURCE_BY_KEY: Record<string, Source> = {
  tenantId: 'tenant',
  consultantUserId: 'consultant',
  branchId: 'branch',
  departmentId: 'department',
  doctorUserId: 'doctor',
  userId: 'staff',
  cashierUserId: 'staff',
  payerId: 'payer',
};

/** Reads every page of a paged list (pageSize 50, at most MAX_PAGES pages). */
async function readAll<T>(load: (pageNumber: number) => Promise<{ items: T[] | null; totalPages: number }>): Promise<T[]> {
  const out: T[] = [];
  for (let pageNumber = 1; pageNumber <= MAX_PAGES; pageNumber++) {
    const page = await load(pageNumber);
    out.push(...(page.items ?? []));
    if (pageNumber >= page.totalPages) break;
  }
  return out;
}

/**
 * Options for one Guid report filter, from the list API the caller's role
 * may read. `supported: false` means no such list exists for this role
 * (the field falls back to a raw id input).
 */
function useFilterOptions(key: string): { supported: boolean; options: Option[]; isLoading: boolean; isError: boolean } {
  const { role, hasModule } = useAccess();
  const source = SOURCE_BY_KEY[key];
  const inTenant = TENANT_ROLES.includes(role ?? '');
  const isSuper = role === 'SuperAdmin';
  const isAdmin = role === 'TenantAdmin';

  const tenants = useQuery({
    queryKey: ['reports', 'filter-options', 'tenants'],
    queryFn: () => readAll((pageNumber) => adminTenantApi.listTenants({ pageNumber, pageSize: 50 })),
    enabled: source === 'tenant' && isSuper,
    staleTime: 5 * 60_000,
  });
  const consultants = useQuery({
    queryKey: ['reports', 'filter-options', 'consultants'],
    queryFn: () => readAll((pageNumber) => adminConsultantApi.listConsultants({ pageNumber, pageSize: 50 })),
    enabled: source === 'consultant' && isSuper,
    staleTime: 5 * 60_000,
  });
  const staff = useQuery({
    queryKey: ['reports', 'filter-options', 'staff'],
    queryFn: () => readAll((pageNumber) => tenantStaffApi.listTenantStaff({ pageNumber, pageSize: 50 })),
    enabled: source === 'staff' && isAdmin,
    staleTime: 5 * 60_000,
  });
  const branches = useBranches(source === 'branch' && inTenant);
  const departments = useDepartmentOptions(source === 'department' && inTenant);
  const doctors = useDoctorOptions(source === 'doctor' && inTenant);
  const payersOn = source === 'payer' && inTenant && hasModule('hospitalBookings');
  const payers = useAllPayers(payersOn);

  return useMemo(() => {
    switch (source) {
      case 'tenant':
        return { supported: isSuper, options: (tenants.data ?? []).map((x) => ({ id: x.id, label: x.name })), isLoading: tenants.isLoading, isError: tenants.isError };
      case 'consultant':
        return {
          supported: isSuper,
          options: (consultants.data ?? []).map((c) => ({ id: c.userId, label: c.fullName || c.syndicateLicenseNumber })),
          isLoading: consultants.isLoading,
          isError: consultants.isError,
        };
      case 'staff':
        return { supported: isAdmin, options: (staff.data ?? []).map((u) => ({ id: u.id, label: u.fullName })), isLoading: staff.isLoading, isError: staff.isError };
      case 'branch':
        return { supported: inTenant, options: (branches.data ?? []).map((b) => ({ id: b.id, label: b.name })), isLoading: branches.isLoading, isError: branches.isError };
      case 'department':
        return { supported: inTenant, options: departments.options, isLoading: departments.isLoading, isError: departments.isError };
      case 'doctor':
        return { supported: inTenant, options: doctors.options.map((d) => ({ id: d.userId, label: d.name })), isLoading: doctors.isLoading, isError: doctors.isError };
      case 'payer':
        return { supported: payersOn, options: (payers.data ?? []).map((p) => ({ id: p.id, label: p.name })), isLoading: payers.isLoading, isError: payers.isError };
      default:
        return { supported: false, options: [], isLoading: false, isError: false };
    }
  }, [source, isSuper, isAdmin, inTenant, payersOn, tenants, consultants, staff, branches, departments, doctors, payers]);
}

/**
 * A Guid report filter: a searchable picker of names when the caller's role
 * can list the records, otherwise (or when the list fails) a raw id input
 * with a hint. A value that is not in the list (e.g. from a shared saved
 * report) stays selected and is shown by its id.
 */
export function GuidFilterField({ filter, value, onChange }: { filter: ReportFilterInfo; value: string; onChange: (v: string) => void }) {
  const { t } = useTranslation();
  const o = useFilterOptions(filter.key);
  const options = useMemo(() => {
    if (!value || o.options.some((x) => x.id === value)) return o.options;
    return [...o.options, { id: value, label: value }];
  }, [o.options, value]);

  if (!o.supported || o.isError) {
    return (
      <TextField
        fullWidth
        size="small"
        name={filter.key}
        autoComplete="off"
        label={filter.label}
        value={value}
        onChange={(e) => onChange(e.target.value.trim())}
        error={o.isError}
        helperText={o.isError ? t('uiBilling.reports.listFailed') : t('uiBilling.reports.rawIdHint')}
        placeholder="00000000-0000-0000-0000-000000000000"
        slotProps={{ htmlInput: { dir: 'ltr', maxLength: 36, spellCheck: false } }}
      />
    );
  }

  const selected = options.find((x) => x.id === value) ?? null;
  return (
    <Autocomplete<Option, false>
      size="small"
      options={options}
      value={selected}
      loading={o.isLoading}
      onChange={(_, v) => onChange(v?.id ?? '')}
      getOptionLabel={(x) => x.label}
      isOptionEqualToValue={(a, b) => a.id === b.id}
      noOptionsText={t('uiBilling.reports.noOptions')}
      loadingText={t('uiBilling.reports.loadingOptions')}
      renderOption={(props, x) => {
        const { key, ...rest } = props;
        return (
          <li key={key} {...rest} dir="auto">
            {x.label}
          </li>
        );
      }}
      renderInput={(params) => (
        <TextField {...params} name={filter.key} label={filter.label} placeholder={t('reports2.any')} />
      )}
    />
  );
}
