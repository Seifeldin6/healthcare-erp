import { Box, Card, CardContent, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatFee, shortId } from '@/shared/utils/format';
import { ConsultationStatusChip } from './ConsultationStatusChip';

interface ConsultationRowProps {
  id: string;
  patientId: string;
  status: string | null;
  chiefComplaintAndSymptoms: string | null;
  /** Only the consultations list shows the fee column; dashboard recent cases pass none. */
  agreedFeeAmount?: number | null;
  requestedAtUtc: string;
}

/**
 * One consultation row — the SAME fixed grid on the consultations list
 * and on the dashboard's recent cases, so the columns line up everywhere:
 * status chip | complaint (+ patient id) | fee (list only) | requested date.
 * Every cell sits in the same column across all rows, so the list scans
 * cleanly instead of looking ragged. On narrow screens the grid collapses
 * to a single stacked column.
 *
 * The patient is shown as a SHORTENED ID, labelled as an id — the DTO has
 * no patient name, and the old project fabricated one. Never render a name
 * here.
 */
export function ConsultationRow({
  id,
  patientId,
  status,
  chiefComplaintAndSymptoms,
  agreedFeeAmount,
  requestedAtUtc,
}: ConsultationRowProps) {
  const { t } = useTranslation();
  const language = useUiStore((s) => s.language);
  const feeText =
    agreedFeeAmount === undefined || agreedFeeAmount === null
      ? null
      : formatFee(agreedFeeAmount, language);
  const showFee = feeText !== null;

  return (
    <Card data-testid="consultation-row" sx={{ '&:hover': { borderColor: 'primary.light' } }}>
      <CardContent
        component={RouterLink}
        to={`/app/consultations/${id}`}
        sx={{
          display: 'grid',
          alignItems: 'center',
          gap: { xs: 1, md: 2 },
          gridTemplateColumns: {
            xs: '1fr',
            md: showFee ? '190px minmax(0, 1fr) auto auto' : '190px minmax(0, 1fr) auto',
          },
          textDecoration: 'none',
          color: 'inherit',
          '&:hover': { bgcolor: 'action.hover' },
        }}
      >
        <Box sx={{ display: 'flex', alignItems: 'center' }}>
          <ConsultationStatusChip status={status} />
        </Box>
        <Box sx={{ minWidth: 0 }}>
          <Typography
            variant="body1"
            sx={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}
          >
            {chiefComplaintAndSymptoms ?? '—'}
          </Typography>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 0.5 }}>
            {t('consultation.list.patientId', { id: shortId(patientId) })}
          </Typography>
        </Box>
        {showFee && (
          <Typography variant="body2" sx={{ fontWeight: 600, whiteSpace: 'nowrap' }}>
            {t('consultation.list.fee', { amount: feeText })}
          </Typography>
        )}
        <Typography variant="body2" color="text.secondary" sx={{ whiteSpace: 'nowrap' }}>
          {t('consultation.list.requestedAt', { date: formatDateTime(requestedAtUtc, language) })}
        </Typography>
      </CardContent>
    </Card>
  );
}
