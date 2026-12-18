import type { ScheduleSlotResponse } from './types';

/**
 * A doctor as the front desk sees him. The backend has no staff-profile
 * endpoint any more (`/hospital-bookings/staff/*` was removed): the name,
 * specialty and fee shown at the desk are the ones stored on his schedule
 * slots, which is exactly what a booking uses.
 */
export interface DoctorSummary {
  userId: string;
  fullName: string;
  specialty: string | null;
  departmentId: string | null;
  /** Fee of his nearest slot (fees can differ per slot). */
  consultationFee: number | null;
}

/** Distinct doctors appearing in a list of slots (newest name wins). */
export function doctorsFromSlots(slots: readonly ScheduleSlotResponse[]): DoctorSummary[] {
  const byId = new Map<string, DoctorSummary>();
  const sorted = [...slots].sort((a, b) => Date.parse(a.startAtUtc) - Date.parse(b.startAtUtc));
  for (const s of sorted) {
    if (!byId.has(s.doctorUserId)) {
      byId.set(s.doctorUserId, {
        userId: s.doctorUserId,
        fullName: s.doctorName,
        specialty: s.specialty || null,
        departmentId: s.departmentId || null,
        consultationFee: s.consultationFee ?? null,
      });
    }
  }
  return [...byId.values()].sort((a, b) => a.fullName.localeCompare(b.fullName));
}

/** "د/ name" / "Dr. name", without doubling an existing title. */
export function doctorDisplayName(name: string, language: string): string {
  const bare = name.trim().replace(/^(د\/|دكتور|Dr\.?)\s*/i, '').trim() || name.trim();
  return language === 'ar' ? `د/ ${bare}` : `Dr. ${bare}`;
}
