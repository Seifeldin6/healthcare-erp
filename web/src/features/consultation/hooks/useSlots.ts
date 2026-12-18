import { useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useToast } from '@/shared/components/toastContext';
import { slotKeys, slotsApi } from '../api/slotsApi';
import { SLOTS_HORIZON_WEEKS, expandWeeklySchedule, slotKey } from '../utils/slots';
import type { WeeklyScheduleValue } from '../components/WeeklySchedule';

/** Map a slots error to a localized key (same pattern as `availabilityErrorKey`). */
export function slotsErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.code === 'SUBSCRIPTION_INACTIVE') return 'consultation.availability.slots.errors.subscriptionInactive';
    if (e.code === 'CONSULTANT_NOT_APPROVED') return 'consultation.availability.slots.errors.notApproved';
    if (e.code === 'SLOT_OVERLAP') return 'consultation.availability.slots.errors.overlap';
  }
  return null;
}

/** The consultant's posted slots for the publish horizon (now → +4 weeks). */
export function useMySlots(profileId: string | null) {
  const [window] = useState(() => {
    const from = new Date();
    const to = new Date(from.getTime() + SLOTS_HORIZON_WEEKS * 7 * 24 * 60 * 60 * 1000);
    return { from: from.toISOString(), to: to.toISOString() };
  });
  const query = useQuery({
    queryKey: profileId ? slotKeys.mine(profileId, window.from, window.to) : slotKeys.all,
    queryFn: () => slotsApi.listAllSlots(profileId ?? '', window.from, window.to),
    enabled: Boolean(profileId),
  });
  return query;
}

export interface SlotPublishSummary {
  created: number;
  removed: number;
  /** Removals the backend refused (Held/Booked) — the slot stays posted. */
  skipped: number;
  /** Creates that failed (overlap with a Held/Booked slot the list never shows). */
  failed: number;
  overlap: boolean;
}

const CREATE_CONCURRENCY = 8;

function chunks<T>(items: readonly T[], size: number): T[][] {
  const out: T[][] = [];
  for (let i = 0; i < items.length; i += size) out.push(items.slice(i, i + size));
  return out;
}

/**
 * Publish a weekly schedule to the backend (called by WeeklySchedule's
 * save, via AvailabilityPage).
 *
 * Diff-first, so re-saving an unchanged schedule creates nothing and
 * never 409s:
 * 1. Expand the pattern (next 4 weeks, Cairo wall time → UTC).
 * 2. List the slots already posted in the window.
 * 3. Delete posted slots the pattern no longer has (a removed range /
 *    a disabled day) — Held/Booked ones 409 and are counted as
 *    `skipped`, never fatal.
 * 4. POST each missing range (one slot per range, no duration) in
 *    chunks of 8 — at most 7 days × 3 ranges × 4 weeks = 84 posts.
 *    A 409 `SLOT_OVERLAP` on one range (it overlaps a Held/Booked slot
 *    the Available-only list never showed) fails just that range.
 */
export function usePublishSlots(profileId: string | null) {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: async (schedule: WeeklyScheduleValue): Promise<SlotPublishSummary> => {
      if (!profileId) throw new Error('No consultant profile');
      const now = new Date();
      const desired = expandWeeklySchedule(schedule, now);
      const from = now.toISOString();
      const to = new Date(now.getTime() + SLOTS_HORIZON_WEEKS * 7 * 24 * 60 * 60 * 1000).toISOString();
      const existing = await slotsApi.listAllSlots(profileId, from, to);

      const existingByKey = new Map(existing.map((s) => [slotKey(s), s]));
      const desiredKeys = new Set(desired.map((d) => slotKey(d)));
      const toCreate = desired.filter((d) => !existingByKey.has(slotKey(d)));
      const toRemove = existing.filter((s) => !desiredKeys.has(slotKey(s)));

      let removed = 0;
      let skipped = 0;
      for (const slot of toRemove) {
        try {
          await slotsApi.deleteSlot(slot.id);
          removed += 1;
        } catch (e) {
          if (e instanceof ApiError && e.status === 409) skipped += 1;
          else throw e;
        }
      }

      let created = 0;
      let failed = 0;
      let overlap = false;
      for (const chunk of chunks(toCreate, CREATE_CONCURRENCY)) {
        const results = await Promise.allSettled(chunk.map((d) => slotsApi.createSlot(d)));
        for (const result of results) {
          if (result.status === 'fulfilled') {
            created += result.value.length;
          } else {
            failed += 1;
            if (result.reason instanceof ApiError && result.reason.code === 'SLOT_OVERLAP') overlap = true;
          }
        }
      }

      return { created, removed, skipped, failed, overlap };
    },
    onSuccess: (summary) => {
      void queryClient.invalidateQueries({ queryKey: slotKeys.all });
      if (summary.failed > 0) {
        notify(
          summary.overlap
            ? t('consultation.availability.slots.errors.overlap')
            : t('consultation.availability.schedule.publishFailed', { failed: summary.failed }),
          'error',
        );
      } else if (summary.created > 0) {
        notify(t('consultation.availability.schedule.published', { created: summary.created }));
      } else {
        notify(t('consultation.availability.schedule.publishedNone'));
      }
    },
    onError: (e) => {
      const key = slotsErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}

/** Delete one posted slot — a 409 means it is Held/Booked (see SlotsCard). */
export function useDeleteSlot() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: (slotId: string) => slotsApi.deleteSlot(slotId),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: slotKeys.all });
      notify(t('consultation.availability.slots.deleted'));
    },
    onError: (e) => {
      if (e instanceof ApiError && e.status === 409) {
        notify(t('consultation.availability.slots.deleteFailedHeld'), 'error');
        return;
      }
      notify(e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}
