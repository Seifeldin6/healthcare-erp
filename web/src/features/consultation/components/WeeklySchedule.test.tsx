import { beforeEach, describe, expect, it, vi } from 'vitest';
import { fireEvent, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useAuthStore } from '@/app/store/authStore';
import { renderWithProviders } from '@/test/render';
import type { SlotPublishSummary } from '../hooks/useSlots';
import { WeeklySchedule, dayError, type WeeklyScheduleValue } from './WeeklySchedule';

const KEY = 'merp.v2.weeklySchedule.u-1';

// The publish hook is the parent's job (AvailabilityPage) — here it is a
// stub that records what the schedule hands it.
const onPublish = vi.fn(async (_value: WeeklyScheduleValue): Promise<SlotPublishSummary> => ({
  created: 0,
  removed: 0,
  skipped: 0,
  failed: 0,
  overlap: false,
}));

beforeEach(() => {
  localStorage.clear();
  sessionStorage.clear();
  onPublish.mockClear();
  useAuthStore.getState().setSession({
    user: { id: 'u-1', role: 'Pharmacist', tenantId: null, patientId: null },
    accessToken: 't',
    refreshToken: null,
    expiresAt: null,
  });
});

describe('dayError', () => {
  it('flags an end before the start, and overlapping periods', () => {
    expect(dayError({ enabled: true, ranges: [{ start: '10:00', end: '09:00' }] })).toBe('order');
    expect(
      dayError({ enabled: true, ranges: [{ start: '10:00', end: '14:00' }, { start: '13:00', end: '15:00' }] }),
    ).toBe('overlap');
    expect(dayError({ enabled: true, ranges: [{ start: '10:00', end: '14:00' }, { start: '14:00', end: '16:00' }] })).toBeNull();
    // A disabled day is never an error.
    expect(dayError({ enabled: false, ranges: [{ start: '10:00', end: '09:00' }] })).toBeNull();
  });
});

describe('WeeklySchedule', () => {
  it('shows the seven days Saturday → Friday and says the schedule is published to the backend', () => {
    renderWithProviders(<WeeklySchedule onPublish={onPublish} />);
    for (const day of ['السبت', 'الأحد', 'الإثنين', 'الثلاثاء', 'الأربعاء', 'الخميس', 'الجمعة']) {
      expect(screen.getByText(day)).toBeTruthy();
    }
    expect(screen.getByText('إجازة')).toBeTruthy(); // Friday is off by default
    expect(screen.getByText(/بيتنشر على الباك اند/)).toBeTruthy();
    // Nothing changed yet → nothing to save.
    expect((screen.getByRole('button', { name: 'حفظ ونشر الجدول' }) as HTMLButtonElement).disabled).toBe(true);
  });

  it('blocks saving while a day is invalid, then saves the draft and publishes it', async () => {
    const user = userEvent.setup();
    renderWithProviders(<WeeklySchedule onPublish={onPublish} />);

    const ends = screen.getAllByLabelText('إلى') as HTMLInputElement[];
    fireEvent.change(ends[0]!, { target: { value: '09:00' } }); // Saturday ends before it starts
    expect(screen.getByText('وقت النهاية لازم يكون بعد وقت البداية.')).toBeTruthy();
    expect((screen.getByRole('button', { name: 'حفظ ونشر الجدول' }) as HTMLButtonElement).disabled).toBe(true);

    fireEvent.change(ends[0]!, { target: { value: '16:00' } });
    await user.click(screen.getByRole('button', { name: 'حفظ ونشر الجدول' }));

    const stored = JSON.parse(localStorage.getItem(KEY) ?? '{}') as { sat?: { ranges: { end: string }[] } };
    expect(stored.sat?.ranges[0]?.end).toBe('16:00');
    expect(onPublish).toHaveBeenCalledTimes(1);
    const publishedValue = onPublish.mock.calls[0]?.[0];
    expect(publishedValue?.sat.ranges[0]?.end).toBe('16:00');
  });

  it('turning a day on shows its hours; turning it off shows "day off"', async () => {
    const user = userEvent.setup();
    renderWithProviders(<WeeklySchedule onPublish={onPublish} />);
    await user.click(screen.getByLabelText('تفعيل الجمعة'));
    expect(screen.queryByText('إجازة')).toBeNull();
    await user.click(screen.getByLabelText('تفعيل السبت'));
    expect(screen.getByText('إجازة')).toBeTruthy();
  });
});
