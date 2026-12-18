import { describe, expect, it } from 'vitest';
import type { DoctorSummary } from '../api/doctorDirectory';
import type { ScheduleSlotResponse } from '../api/types';
import { buildDoctorAvailability } from './ReceptionDashboardPage';

const doc = (userId: string, fullName: string): DoctorSummary => ({
  userId,
  fullName,
  specialty: null,
  departmentId: null,
  consultationFee: 200,
});
const slot = (doctorUserId: string, startAtUtc: string, status = 'Available'): ScheduleSlotResponse =>
  ({ id: `${doctorUserId}-${startAtUtc}`, doctorUserId, startAtUtc, status }) as ScheduleSlotResponse;

describe('buildDoctorAvailability', () => {
  it('gives each doctor his nearest free slot and count, free doctors first by time, busy ones last', () => {
    const rows = buildDoctorAvailability(
      [doc('a', 'أحمد'), doc('b', 'بسمة'), doc('c', 'جمال')],
      [
        slot('b', '2030-01-01T12:00:00Z'),
        slot('b', '2030-01-01T09:00:00Z'),
        slot('a', '2030-01-01T10:00:00Z'),
        slot('c', '2030-01-01T08:00:00Z', 'Booked'),
      ],
    );
    expect(rows.map((r) => r.doctor.userId)).toEqual(['b', 'a', 'c']);
    expect(rows[0]?.nextSlot?.startAtUtc).toBe('2030-01-01T09:00:00Z');
    expect(rows[0]?.freeCount).toBe(2);
    expect(rows[2]?.nextSlot).toBeNull();
    expect(rows[2]?.freeCount).toBe(0);
  });
});
