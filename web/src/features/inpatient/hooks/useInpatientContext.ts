import { useMemo } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useAccess } from '@/features/access-control/hooks/useAccess';
import { tenantStaffApi } from '@/features/admin/api/tenantStaffApi';
import { directoryApi } from '@/features/hospital-bookings/api/directoryApi';
import { doctorsFromSlots } from '@/features/hospital-bookings/api/doctorDirectory';
import { inpatientApi, inpatientKeys, type AdmissionResponse } from '../api/inpatientApi';

export interface StaffOption { userId: string; name: string }

/**
 * Who is using the inpatient pages and where. The branch is the session
 * branch (`/core/me`): the bed board and wards are branch-scoped.
 */
export function useInpatientContext() {
  const { role, profile, isReadOnly } = useAccess();
  const r = role ?? '';
  return {
    role: r,
    userId: profile?.userId ?? null,
    fullName: profile?.fullName ?? null,
    branchId: profile?.branchId ?? null,
    branchName: profile?.branchName ?? null,
    readOnly: isReadOnly?.('inpatient') ?? false,
    isAdmin: r === 'TenantAdmin',
    isDesk: r === 'TenantAdmin' || r === 'Reception',
    isDoctor: r === 'Doctor',
    isNurse: r === 'Nurse',
    isClinician: r === 'Doctor' || r === 'Nurse',
    canBedStatus: r === 'TenantAdmin' || r === 'Reception' || r === 'Nurse',
  };
}

/** Wards of the session branch (`GET /inpatient/wards?branchId=`). */
export function useWards(branchId: string | null) {
  return useQuery({
    queryKey: inpatientKeys.wards(branchId),
    queryFn: () => inpatientApi.listWards(branchId),
    enabled: Boolean(branchId),
    staleTime: 60_000,
  });
}

/**
 * Doctors to pick from. The tenant admin reads the staff directory
 * (`/tenant/staff`, TenantAdmin only). Other roles have no staff
 * directory in the backend, so the desk sees the doctors that hold
 * schedule slots at this branch — the same list it books from.
 */
export function useDoctorOptions(enabled = true) {
  const { isAdmin, branchId } = useInpatientContext();
  const staff = useQuery({
    queryKey: ['inpatient', 'doctor-options', 'staff'],
    queryFn: () => tenantStaffApi.listTenantStaff({ role: 'Doctor', isActive: true, pageSize: 100 }),
    enabled: enabled && isAdmin,
    staleTime: 5 * 60_000,
  });
  const slots = useQuery({
    queryKey: ['inpatient', 'doctor-options', 'slots', branchId],
    queryFn: () =>
      directoryApi.listSlots({
        hospitalCenterId: branchId ?? undefined,
        from: new Date(Date.now() - 60 * 86_400_000).toISOString(),
        pageSize: 100,
      }),
    enabled: enabled && !isAdmin && Boolean(branchId),
    staleTime: 5 * 60_000,
  });
  const options = useMemo<StaffOption[]>(() => {
    if (isAdmin) return (staff.data?.items ?? []).map((s) => ({ userId: s.id, name: s.fullName }));
    return doctorsFromSlots(slots.data?.items ?? []).map((d) => ({ userId: d.userId, name: d.fullName }));
  }, [isAdmin, staff.data, slots.data]);
  return { options, isLoading: isAdmin ? staff.isLoading : slots.isLoading, isError: isAdmin ? staff.isError : slots.isError };
}

/**
 * Nurses to pick from. Only the tenant admin has a staff directory; for
 * the other roles the nurses already named as primary nurse on the given
 * admissions are offered (real data, possibly incomplete — the pages say so).
 */
export function useNurseOptions(admissions: readonly AdmissionResponse[] = [], enabled = true) {
  const { isAdmin, userId } = useInpatientContext();
  const staff = useQuery({
    queryKey: ['inpatient', 'nurse-options'],
    queryFn: () => tenantStaffApi.listTenantStaff({ role: 'Nurse', isActive: true, pageSize: 100 }),
    enabled: enabled && isAdmin,
    staleTime: 5 * 60_000,
  });
  const options = useMemo<StaffOption[]>(() => {
    if (isAdmin) return (staff.data?.items ?? []).map((s) => ({ userId: s.id, name: s.fullName }));
    const byId = new Map<string, StaffOption>();
    for (const a of admissions)
      for (const m of a.careTeam)
        if (m.role === 'PrimaryNurse' && m.userId !== userId) byId.set(m.userId, { userId: m.userId, name: m.name ?? m.userId });
    return [...byId.values()];
  }, [isAdmin, staff.data, admissions, userId]);
  return { options, fromDirectory: isAdmin, isLoading: isAdmin && staff.isLoading };
}
