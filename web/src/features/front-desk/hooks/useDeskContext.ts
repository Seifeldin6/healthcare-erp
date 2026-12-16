import { useAccess } from '@/features/access-control/hooks/useAccess';

/** Role, session branch and read-only state for the front-desk pages (HospitalBookings module). */
export function useDeskContext() {
  const { role, profile, isReadOnly } = useAccess();
  const r = role ?? '';
  return {
    role: r,
    userId: profile?.userId ?? null,
    fullName: profile?.fullName ?? null,
    branchId: profile?.branchId ?? null,
    branchName: profile?.branchName ?? null,
    readOnly: isReadOnly?.('hospitalBookings') ?? false,
    isAdmin: r === 'TenantAdmin',
    isDesk: r === 'TenantAdmin' || r === 'Reception',
    isDoctor: r === 'Doctor',
  };
}
