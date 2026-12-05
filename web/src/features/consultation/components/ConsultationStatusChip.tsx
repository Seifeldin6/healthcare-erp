import { useTranslation } from 'react-i18next';
import type { StatusTone } from '@/shared/types/common';
import { StatusBadge } from '@/shared/components/StatusBadge';
import type { ConsultationStatus } from '../api/consultationApi';

// Tone map from the old project (badges.tsx).
const TONES: Record<ConsultationStatus, StatusTone> = {
  Pending: 'info',
  AcceptedAwaitingPayment: 'warning',
  ActiveChat: 'success',
  InVideoCall: 'warning',
  Completed: 'neutral',
  Rejected: 'error',
  Expired: 'neutral',
};

/**
 * Status badge. `status` is a plain string in the DTO (swagger), so an
 * unknown value renders as-is with the neutral tone instead of crashing.
 */
export function ConsultationStatusChip({ status }: { status: string | null }) {
  const { t } = useTranslation();
  const known = (Object.keys(TONES) as ConsultationStatus[]).includes(status as ConsultationStatus);
  return (
    <StatusBadge
      tone={known ? TONES[status as ConsultationStatus] : 'neutral'}
      label={known ? t(`consultation.status.${status as ConsultationStatus}`) : (status ?? t('consultation.status.unknown'))}
    />
  );
}
