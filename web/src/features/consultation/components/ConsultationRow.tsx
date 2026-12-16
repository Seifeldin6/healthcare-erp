import { Box, Typography } from '@mui/material';
import { Link as RouterLink } from 'react-router-dom';
import { useTranslation } from 'react-i18next';
import { useUiStore } from '@/app/store/uiStore';
import { formatDateTime, formatFee, shortId } from '@/shared/utils/format';
import { numericSx } from '@/shared/theme/theme';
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
 * One consultation row (a ruled line, not a card) — the SAME fixed grid on the consultations list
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
    <Box
      component={RouterLink}
      to={`/app/consultations/${id}`}
      data-testid="consultation-row"
      sx={{
        display: 'grid',
        alignItems: 'center',
        columnGap: 2,
        rowGap: 0.75,
        gridTemplateColumns: {
          xs: '1fr',
          md: showFee ? '200px minmax(0, 1fr) auto auto' : '200px minmax(0, 1fr) auto',
        },
        px: { xs: 1.5, md: 2 },
        py: 1.5,
        textDecoration: 'none',
        color: 'inherit',
        // Hairline rules between rows, no card frame.
        borderBottom: '1px solid',
        borderColor: 'surface.line2',
        '&:last-of-type': { borderBottom: 0 },
        '&:hover': { bgcolor: 'surface.rowHover' },
        '&:focus-visible': { outline: '2px solid', outlineColor: 'primary.main', outlineOffset: -2 },
      }}
    >
      <Box sx={{ display: 'flex', alignItems: 'center' }}>
        <ConsultationStatusChip status={status} />
      </Box>
      <Box sx={{ minWidth: 0 }}>
        <Typography
          variant="body1"
          sx={{ overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap', fontWeight: 500 }}
        >
          {chiefComplaintAndSymptoms ?? '—'}
        </Typography>
        <Typography variant="body2" sx={{ mt: 0.25, color: 'text.secondary' }}>
          {t('consultation.list.patientId', { id: shortId(patientId) })}
        </Typography>
      </Box>
      {showFee && (
        <Typography variant="body2" sx={{ ...numericSx, fontWeight: 600, whiteSpace: 'nowrap' }}>
          {t('consultation.list.fee', { amount: feeText })}
        </Typography>
      )}
      <Typography variant="body2" sx={{ ...numericSx, color: 'text.secondary', whiteSpace: 'nowrap' }}>
        {t('consultation.list.requestedAt', { date: formatDateTime(requestedAtUtc, language) })}
      </Typography>
    </Box>
  );
}
