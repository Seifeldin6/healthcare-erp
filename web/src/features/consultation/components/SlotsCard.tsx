import { useState } from 'react';
import { Box, IconButton, Tooltip, Typography } from '@mui/material';
import DeleteOutlineRounded from '@mui/icons-material/DeleteOutlineRounded';
import { useTranslation } from 'react-i18next';
import { useUiStore } from '@/app/store/uiStore';
import { ConfirmDialog } from '@/shared/components/ConfirmDialog';
import { ErrorState } from '@/shared/components/ErrorState';
import { StatusBadge, type IndicatorShape } from '@/shared/components/StatusBadge';
import type { StatusTone } from '@/shared/types/common';
import { numericSx } from '@/shared/theme/theme';
import { LoadingState } from '@/shared/components/LoadingState';
import type { Language } from '@/shared/types/common';
import { formatDateTime } from '@/shared/utils/format';
import { SectionCard } from './detailUi';
import { EGYPT_TIME_ZONE } from '../utils/slots';
import { useDeleteSlot, useMySlots } from '../hooks/useSlots';
import type { AvailabilitySlotResponse } from '../api/slotsApi';

/** Time only (HH:mm) in Egypt time — the date comes from `formatDate`. */
function timeOnly(iso: string, language: string): string {
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '—';
  return new Intl.DateTimeFormat(language === 'ar' ? 'ar-EG' : 'en-GB', {
    hour: 'numeric',
    minute: '2-digit',
    timeZone: EGYPT_TIME_ZONE,
  }).format(d);
}

/**
 * Posted slots — the backend-backed half of the weekly schedule.
 *
 * The list shows the slots the `GET …/slots` endpoint returns for the
 * next 4 weeks: Available + future only (a slot that becomes Booked or
 * Held disappears from this list — the server filters it out — it
 * still exists, it just cannot be listed or deleted from here). Each
 * row shows the Cairo date + time range and a delete button; deleting
 * a Held/Booked slot 409s and surfaces a friendly message instead of
 * the raw error (see `useDeleteSlot`).
 */
export function SlotsCard({ profileId }: { profileId: string }) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const slots = useMySlots(profileId);
  const deleteSlot = useDeleteSlot();
  // Deleting a published slot removes it for patients: confirm first.
  const [pendingDelete, setPendingDelete] = useState<AvailabilitySlotResponse | null>(null);

  return (
    <SectionCard
      title={t('consultation.availability.slots.title')}
      subtitle={t('consultation.availability.slots.subtitle')}
    >
      {slots.isLoading && <LoadingState minHeight={120} />}
      {slots.isError && <ErrorState onRetry={() => void slots.refetch()} />}
      {slots.data && slots.data.length === 0 && (
        <Typography variant="body2" sx={{ color: 'text.secondary' }}>
          {t('consultation.availability.slots.noSlots')}
        </Typography>
      )}
      {slots.data && slots.data.length > 0 && (
        <Box role="list">
          {slots.data.map((slot) => (
            <SlotRow
              key={slot.id}
              slot={slot}
              language={language}
              deleting={deleteSlot.isPending}
              onDelete={() => setPendingDelete(slot)}
            />
          ))}
        </Box>
      )}
      <ConfirmDialog
        open={pendingDelete !== null}
        destructive
        title={t('consultation.availability.slots.delete')}
        message={
          pendingDelete
            ? t('consultExtra.ui.slots.confirmDelete', {
                when: `${formatDateTime(pendingDelete.startAtUtc, language, EGYPT_TIME_ZONE)} – ${timeOnly(pendingDelete.endAtUtc, language)}`,
              })
            : ''
        }
        confirmLabel={t('consultation.availability.slots.delete')}
        loading={deleteSlot.isPending}
        onClose={() => setPendingDelete(null)}
        onConfirm={() => {
          if (pendingDelete) deleteSlot.mutate(pendingDelete.id);
          setPendingDelete(null);
        }}
      />
    </SectionCard>
  );
}

function SlotRow({
  slot,
  language,
  deleting,
  onDelete,
}: {
  slot: AvailabilitySlotResponse;
  language: Language;
  deleting: boolean;
  onDelete: () => void;
}) {
  const { t } = useTranslation();
  // Unknown statuses pass through raw, like unknown consultation statuses.
  const statusLabel =
    slot.status === 'Available' || slot.status === 'Booked' || slot.status === 'Held'
      ? t(`consultation.availability.slots.status.${slot.status}`)
      : slot.status;
  const look = SLOT_LOOK[slot.status] ?? { tone: 'neutral' as const, shape: 'square' as const };

  return (
    <Box
      role="listitem"
      sx={{
        display: 'flex',
        alignItems: 'center',
        gap: 1.5,
        flexWrap: 'wrap',
        py: 1,
        borderBottom: '1px solid',
        borderColor: 'surface.line2',
        '&:last-of-type': { borderBottom: 0 },
      }}
    >
      <Typography sx={{ ...numericSx, flex: 1, minWidth: 200, fontWeight: 500 }}>
        {formatDateTime(slot.startAtUtc, language, EGYPT_TIME_ZONE)} – {timeOnly(slot.endAtUtc, language)}
      </Typography>
      <StatusBadge tone={look.tone} indicator={look.shape} label={statusLabel} />
      <Tooltip title={t('consultation.availability.slots.delete')}>
        <span>
          <IconButton
            size="small"
            aria-label={t('consultation.availability.slots.delete')}
            disabled={deleting}
            onClick={onDelete}
          >
            <DeleteOutlineRounded fontSize="small" />
          </IconButton>
        </span>
      </Tooltip>
    </Box>
  );
}

const SLOT_LOOK: Record<string, { tone: StatusTone; shape: IndicatorShape }> = {
  Available: { tone: 'success', shape: 'dot' },
  Booked: { tone: 'info', shape: 'dot' },
  Held: { tone: 'warning', shape: 'diamond' },
};
