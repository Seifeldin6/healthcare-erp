import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { Box, Button, Dialog, DialogActions, DialogContent, Stack, Typography } from '@mui/material';
import { useTranslation } from 'react-i18next';
import { StatusBadge } from '@/shared/components/StatusBadge';
import { ChipList, GroupLabel } from './detailUi';
import type { HerbResponse } from '../api/herbApi';

/**
 * Herb detail dialog — read-only. `contraindicationsJson` is a
 * stringified JSON array and display-only: it is parsed defensively
 * (try/catch, array-of-strings check) and the raw string is shown
 * when it is not valid JSON, so a malformed value never breaks the
 * dialog. There is no edit/delete — the backend has no such
 * endpoints.
 */
interface HerbDetailDialogProps {
  open: boolean;
  herb: HerbResponse | null;
  onClose: () => void;
}

function parseContraindications(raw: string | null): string[] {
  if (!raw) return [];
  try {
    const parsed: unknown = JSON.parse(raw);
    if (Array.isArray(parsed)) {
      return parsed.filter((item): item is string => typeof item === 'string');
    }
  } catch {
    // Not JSON — show the raw string instead of breaking.
  }
  return [raw];
}

export function HerbDetailDialog({ open, herb, onClose }: HerbDetailDialogProps) {
  const { t } = useTranslation();
  const none = t('consultation.herbs.detail.none');
  const contraindications = parseContraindications(herb?.contraindicationsJson ?? null);

  return (
    <Dialog open={open} onClose={onClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('consultation.herbs.detail.title')} onClose={onClose} />
      <DialogContent>
        <Stack spacing={2.5}>
          <Stack spacing={0.5} sx={{ pb: 2, borderBottom: '1px solid', borderColor: 'divider' }}>
            <Typography component="p" dir="auto" sx={{ fontSize: 18, fontWeight: 600, lineHeight: 1.35, overflowWrap: 'anywhere' }}>
              {herb?.arabicCommonName ?? none}
            </Typography>
            <Typography variant="body2" dir="ltr" sx={{ color: 'text.secondary', textAlign: 'start', overflowWrap: 'anywhere' }}>
              {herb?.englishCommonName ?? none}
            </Typography>
            <Typography variant="body2" dir="ltr" lang="la" translate="no" sx={{ color: 'text.secondary', fontStyle: 'italic', textAlign: 'start', overflowWrap: 'anywhere' }}>
              {herb?.scientificName ?? none}
            </Typography>
            {herb && (
              <Box sx={{ pt: 0.5 }}>
              <StatusBadge
                tone={herb.isApprovedForPrescription ? 'success' : 'neutral'}
                indicator={herb.isApprovedForPrescription ? 'dot' : 'square'}
                label={t(
                  herb.isApprovedForPrescription
                    ? 'consultation.herbs.approved'
                    : 'consultation.herbs.notApproved',
                )}
              />
              </Box>
            )}
          </Stack>
          <Stack>
            <GroupLabel>{t('consultation.herbs.detail.activeIngredients')}</GroupLabel>
            <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
              {herb?.activeIngredients?.trim() ? herb.activeIngredients : none}
            </Typography>
          </Stack>
          <Stack>
            <GroupLabel>{t('consultation.herbs.detail.contraindications')}</GroupLabel>
            <ChipList items={contraindications} emptyText={none} />
          </Stack>
          <Stack>
            <GroupLabel>{t('consultation.herbs.detail.preparationForms')}</GroupLabel>
            <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>
              {herb?.standardPreparationForms?.trim() ? herb.standardPreparationForms : none}
            </Typography>
          </Stack>
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} color="inherit">
          {t('common.close')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
