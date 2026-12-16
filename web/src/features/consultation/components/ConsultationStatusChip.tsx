import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import type { StatusTone } from '@/shared/types/common';
import { StatusBadge, type IndicatorShape } from '@/shared/components/StatusBadge';
import type { ConsultationStatus } from '../api/consultationApi';

/**
 * Tone + shape per status. The shape carries the meaning without colour:
 * ring = waiting on the consultant, diamond = waiting on the patient,
 * dot = live (paid / in chat / in a call), square = closed.
 * Red is kept for real alarms, so no consultation status uses it.
 */
export const CONSULTATION_STATUS_LOOK: Record<ConsultationStatus, { tone: StatusTone; shape: IndicatorShape }> = {
  Pending: { tone: 'info', shape: 'ring' },
  PendingApproval: { tone: 'info', shape: 'ring' },
  AwaitingFeeApproval: { tone: 'warning', shape: 'diamond' },
  AcceptedAwaitingPayment: { tone: 'warning', shape: 'diamond' },
  Confirmed: { tone: 'success', shape: 'dot' },
  ActiveChat: { tone: 'success', shape: 'dot' },
  InVideoCall: { tone: 'info', shape: 'dot' },
  Completed: { tone: 'neutral', shape: 'square' },
  Cancelled: { tone: 'neutral', shape: 'square' },
  Rejected: { tone: 'neutral', shape: 'square' },
  Expired: { tone: 'neutral', shape: 'square' },
};

export const isKnownConsultationStatus = (status: string | null | undefined): status is ConsultationStatus =>
  status != null && Object.prototype.hasOwnProperty.call(CONSULTATION_STATUS_LOOK, status);

/**
 * The localized label of a status. AwaitingFeeApproval was added to the
 * backend enum after the main locale was written, so its label lives in
 * the consultExtra module.
 */
export function consultationStatusLabel(t: TFunction, status: string | null | undefined): string {
  if (!isKnownConsultationStatus(status)) return status ?? t('consultation.status.unknown');
  if (status === 'AwaitingFeeApproval') return t('consultExtra.status.AwaitingFeeApproval');
  return t(`consultation.status.${status}`);
}

/**
 * Status badge. `status` is a plain string in the DTO (swagger), so an
 * unknown value renders as-is with the neutral tone instead of crashing.
 */
export function ConsultationStatusChip({ status }: { status: string | null }) {
  const { t } = useTranslation();
  const look = isKnownConsultationStatus(status) ? CONSULTATION_STATUS_LOOK[status] : null;
  return (
    <StatusBadge
      tone={look?.tone ?? 'neutral'}
      indicator={look?.shape ?? 'square'}
      label={consultationStatusLabel(t, status)}
    />
  );
}
