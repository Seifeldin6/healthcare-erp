import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { useEffect, useState } from 'react';
import {
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  FormControlLabel,
  Stack,
  Switch,
  TextField,
} from '@mui/material';
import { useTranslation } from 'react-i18next';
import type { CreateHerbRequest } from '../api/herbApi';

/**
 * Create-herb dialog — the three names are required (the backend
 * 400s VALIDATION_ERROR when any is blank). Contraindications are
 * typed one per line and submitted as a JSON array string; an empty
 * list submits null (the server defaults blank to "[]"). The dialog
 * resets every time it opens and stays open on a failed submit so
 * the error toast stays visible next to the form. Field limits mirror
 * CreateHerbRequestValidator (scientific 512, names 256, active
 * ingredients 2048, preparation forms 512).
 */
interface CreateHerbDialogProps {
  open: boolean;
  loading: boolean;
  onClose: () => void;
  onSubmit: (values: CreateHerbRequest) => void;
}

export function CreateHerbDialog({ open, loading, onClose, onSubmit }: CreateHerbDialogProps) {
  const { t } = useTranslation();
  const [scientificName, setScientificName] = useState('');
  const [arabicCommonName, setArabicCommonName] = useState('');
  const [englishCommonName, setEnglishCommonName] = useState('');
  const [activeIngredients, setActiveIngredients] = useState('');
  const [contraindications, setContraindications] = useState('');
  const [standardPreparationForms, setStandardPreparationForms] = useState('');
  const [isApproved, setIsApproved] = useState(true);
  const [touched, setTouched] = useState(false);

  // A fresh, empty form every time the dialog opens.
  useEffect(() => {
    if (open) {
      setScientificName('');
      setArabicCommonName('');
      setEnglishCommonName('');
      setActiveIngredients('');
      setContraindications('');
      setStandardPreparationForms('');
      setIsApproved(true);
      setTouched(false);
    }
  }, [open ]);

  const scientificError = touched && !scientificName.trim();
  const arabicError = touched && !arabicCommonName.trim();
  const englishError = touched && !englishCommonName.trim();

  const submit = () => {
    setTouched(true);
    if (!scientificName.trim() || !arabicCommonName.trim() || !englishCommonName.trim()) return;
    const lines = contraindications
      .split('\n')
      .map((line) => line.trim())
      .filter(Boolean);
    onSubmit({
      scientificName: scientificName.trim(),
      arabicCommonName: arabicCommonName.trim(),
      englishCommonName: englishCommonName.trim(),
      activeIngredients: activeIngredients.trim() ? activeIngredients.trim() : null,
      contraindicationsJson: lines.length > 0 ? JSON.stringify(lines) : null,
      standardPreparationForms: standardPreparationForms.trim()
        ? standardPreparationForms.trim()
        : null,
      isApprovedForPrescription: isApproved,
    });
  };

  return (
    <Dialog open={open} onClose={loading ? undefined : onClose} fullWidth maxWidth="sm">
      <FormDialogHeader title={t('consultation.herbs.create.title')} onClose={loading ? undefined : onClose} />
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <TextField
            autoFocus
            fullWidth
            required
            label={t('consultation.herbs.create.scientificName')}
            name="scientificName"
            autoComplete="off"
            slotProps={{ htmlInput: { maxLength: 512, dir: 'ltr', spellCheck: false } }}
            value={scientificName}
            onChange={(e) => setScientificName(e.target.value)}
            error={scientificError}
            helperText={scientificError ? t('consultation.herbs.create.required') : undefined}
          />
          <TextField
            fullWidth
            required
            label={t('consultation.herbs.create.arabicCommonName')}
            name="arabicCommonName"
            autoComplete="off"
            slotProps={{ htmlInput: { maxLength: 256, dir: 'rtl' } }}
            value={arabicCommonName}
            onChange={(e) => setArabicCommonName(e.target.value)}
            error={arabicError}
            helperText={arabicError ? t('consultation.herbs.create.required') : undefined}
          />
          <TextField
            fullWidth
            required
            label={t('consultation.herbs.create.englishCommonName')}
            name="englishCommonName"
            autoComplete="off"
            slotProps={{ htmlInput: { maxLength: 256, dir: 'ltr' } }}
            value={englishCommonName}
            onChange={(e) => setEnglishCommonName(e.target.value)}
            error={englishError}
            helperText={englishError ? t('consultation.herbs.create.required') : undefined}
          />
          <TextField
            fullWidth
            multiline
            minRows={2}
            label={t('consultation.herbs.create.activeIngredients')}
            name="activeIngredients"
            autoComplete="off"
            slotProps={{ htmlInput: { maxLength: 2048, dir: 'auto' } }}
            value={activeIngredients}
            onChange={(e) => setActiveIngredients(e.target.value)}
          />
          <TextField
            fullWidth
            multiline
            minRows={2}
            label={t('consultation.herbs.create.contraindications')}
            name="contraindications"
            autoComplete="off"
            slotProps={{ htmlInput: { dir: 'auto' } }}
            helperText={t('consultation.herbs.create.contraindicationsHint')}
            value={contraindications}
            onChange={(e) => setContraindications(e.target.value)}
          />
          <TextField
            fullWidth
            label={t('consultation.herbs.create.standardPreparationForms')}
            name="standardPreparationForms"
            autoComplete="off"
            slotProps={{ htmlInput: { maxLength: 512, dir: 'auto' } }}
            value={standardPreparationForms}
            onChange={(e) => setStandardPreparationForms(e.target.value)}
          />
          <FormControlLabel
            control={
              <Switch
                checked={isApproved}
                onChange={(e) => setIsApproved(e.target.checked)}
              />
            }
            label={t('consultation.herbs.create.isApproved')}
          />
        </Stack>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={loading} color="inherit">
          {t('common.cancel')}
        </Button>
        <Button variant="contained" disabled={loading} onClick={submit}>
          {loading ? t('consultation.herbs.create.submitting') : t('consultation.herbs.create.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
