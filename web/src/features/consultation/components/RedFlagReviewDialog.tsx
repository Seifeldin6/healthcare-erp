import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControl,
  FormControlLabel,
  FormLabel,
  Radio,
  RadioGroup,
  TextField,
  Typography,
} from '@mui/material';
import type { RedFlagReviewDecision } from '../api/consultationApi';

/**
 * Red-flag review dialog (guide §3.6, BACKEND_FIXES.md #6).
 *
 * The pharmacist picks a decision FIRST and confirms here — nothing is
 * sent until the confirm button is pressed. `Cleared` unblocks accept /
 * prescribe (the flag stays on the record); `EmergencyReferral` rejects
 * the consultation with the documented reason. Notes are optional in
 * the API (`RedFlagReviewRequest.Notes` defaults to null) — the server
 * defaults an empty referral reason to "Red flag - emergency referral."
 */
interface RedFlagReviewDialogProps {
  open: boolean;
  loading: boolean;
  onClose: () => void;
  onConfirm: (decision: RedFlagReviewDecision, notes: string) => void;
}

export function RedFlagReviewDialog({
  open,
  loading,
  onClose,
  onConfirm,
}: RedFlagReviewDialogProps) {
  const { t } = useTranslation();
  const [decision, setDecision] = useState<RedFlagReviewDecision>('Cleared');
  const [notes, setNotes] = useState('');

  return (
    <Dialog open={open} onClose={loading ? undefined : onClose} fullWidth maxWidth="sm">
      <DialogTitle>{t('consultation.detail.redFlag.review.title')}</DialogTitle>
      <DialogContent>
        <form
          id="red-flag-review-form"
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            onConfirm(decision, notes);
          }}
        >
          <FormControl component="fieldset" sx={{ mt: 1 }}>
            <FormLabel component="legend">{t('consultation.detail.redFlag.review.decisionLabel')}</FormLabel>
            <RadioGroup
              value={decision}
              onChange={(_, value) => setDecision(value as RedFlagReviewDecision)}
            >
              <FormControlLabel
                value="Cleared"
                control={<Radio />}
                label={t('consultation.detail.redFlag.review.cleared')}
              />
              <Typography variant="caption" color="text.secondary" sx={{ ms: 4, mb: 1 }}>
                {t('consultation.detail.redFlag.review.clearedHint')}
              </Typography>
              <FormControlLabel
                value="EmergencyReferral"
                control={<Radio />}
                label={t('consultation.detail.redFlag.review.emergency')}
              />
              <Typography variant="caption" color="text.secondary" sx={{ ms: 4 }}>
                {t('consultation.detail.redFlag.review.emergencyHint')}
              </Typography>
            </RadioGroup>
          </FormControl>
          <TextField
            fullWidth
            multiline
            minRows={3}
            label={t('consultation.detail.redFlag.review.notes')}
            helperText={t('consultation.detail.redFlag.review.notesHint')}
            value={notes}
            onChange={(e) => setNotes(e.target.value)}
            sx={{ mt: 2 }}
          />
        </form>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={loading} color="inherit">
          {t('common.cancel')}
        </Button>
        <Button
          type="submit"
          form="red-flag-review-form"
          variant="contained"
          color={decision === 'EmergencyReferral' ? 'error' : 'primary'}
          disabled={loading}
        >
          {loading ? t('common.loading') : t('consultation.detail.redFlag.review.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
