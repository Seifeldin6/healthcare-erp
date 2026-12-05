import { useFieldArray, useForm } from 'react-hook-form';
import { zodResolver } from '@hookform/resolvers/zod';
import { useTranslation } from 'react-i18next';
import type { TFunction } from 'i18next';
import { z } from 'zod';
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import DeleteOutlined from '@mui/icons-material/DeleteOutlined';
import type { IssueHerbalPrescriptionRequest } from '../api/prescriptionApi';

/**
 * Prescription dialog — ONE way to add a medicine: the pharmacist
 * types its name free-text (contract §6.5: `PrescribedHerbItem`
 * needs `herbName`, `dosage`, `preparationInstructions`; `frequency`
 * and per-herb `durationDays` are optional). There is no catalog
 * search and no choice to pick from — every row is a typed name.
 * Rows are sent with `herbId: null` and the typed name, which the
 * ported backend accepts (its `TryResolveHerbs` serializes the herbs
 * array verbatim and never validates HerbId against the catalog).
 *
 * Validation (the backend returns 400 otherwise, contract §3.5):
 * - at least one medicine,
 * - every medicine has a typed name, a dosage and preparation
 *   instructions,
 * - the overall `durationDays` is an integer > 0 (default 30).
 *
 * The request always sends the `herbs` ARRAY (it wins over
 * `prescribedHerbsJson` — contract §3.5). Issuing closes the chat and
 * completes the consultation — the dialog says so up front.
 * `drugHerbInteractionWarnings` is free text the pharmacist writes.
 * The ported backend DOES run an interaction check at issue time
 * (allergy match against the intake blocks issuing with 400; other
 * matches are appended as system warnings) — a typed medicine is
 * resolved by fuzzy name match when the typed name matches a catalog
 * medicine, and an unresolvable medicine is skipped by the check, not
 * rejected. The dialog says exactly that under the add button — it
 * must not imply a check happened for a medicine the backend could
 * not resolve.
 */
function herbRowSchema(t: TFunction) {
  return z.object({
    // Always null: every row is a name typed by the pharmacist.
    // `.min(1)` still rejects ''.
    herbId: z.string().min(1).nullable(),
    herbName: z.string().trim().min(1, { error: t('consultation.prescription.medicineNameRequired') }),
    dosage: z.string().trim().min(1, { error: t('consultation.prescription.dosageRequired') }),
    preparationInstructions: z
      .string()
      .trim()
      .min(1, { error: t('consultation.prescription.preparationRequired') }),
    frequency: z.string().optional(),
    durationDays: z
      .number()
      .int({ error: t('consultation.prescription.durationDaysInvalid') })
      .positive({ error: t('consultation.prescription.durationDaysInvalid') })
      .nullable(),
  });
}

function prescriptionSchema(t: TFunction) {
  return z.object({
    herbs: z
      .array(herbRowSchema(t))
      .min(1, { error: t('consultation.prescription.atLeastOneMedicine') }),
    durationDays: z
      .number({ error: t('consultation.prescription.durationDaysInvalid') })
      .int({ error: t('consultation.prescription.durationDaysInvalid') })
      .positive({ error: t('consultation.prescription.durationDaysInvalid') }),
    clinicalDiagnosisSummary: z.string().optional(),
    drugHerbInteractionWarnings: z.string().optional(),
    dietaryAndLifestyleInstructions: z.string().optional(),
  });
}

type PrescriptionFormValues = z.infer<ReturnType<typeof prescriptionSchema>>;

interface HerbalPrescriptionDialogProps {
  open: boolean;
  loading: boolean;
  onClose: () => void;
  onConfirm: (request: IssueHerbalPrescriptionRequest) => void;
}

export function HerbalPrescriptionDialog({ open, loading, onClose, onConfirm }: HerbalPrescriptionDialogProps) {
  const { t } = useTranslation();

  const {
    control,
    register,
    handleSubmit,
    watch,
    formState: { errors },
  } = useForm<PrescriptionFormValues>({
    resolver: zodResolver(prescriptionSchema(t)),
    defaultValues: {
      herbs: [],
      durationDays: 30,
      clinicalDiagnosisSummary: '',
      drugHerbInteractionWarnings: '',
      dietaryAndLifestyleInstructions: '',
    },
  });

  const { fields, append, remove } = useFieldArray({ control, name: 'herbs' });

  // `fields` from useFieldArray does NOT live-update on typing — the
  // remove button's label needs the current typed name, so watch the
  // array values (re-renders on change, dialog-sized, fine).
  const watchedHerbs = watch('herbs');

  // The single way to add a medicine: append a blank typed row.
  const addMedicine = () => {
    append({
      herbId: null,
      herbName: '',
      dosage: '',
      preparationInstructions: '',
      frequency: '',
      durationDays: null,
    });
  };

  const submit = (values: PrescriptionFormValues) => {
    onConfirm({
      herbs: values.herbs.map((h) => ({
        herbId: h.herbId,
        herbName: h.herbName.trim(),
        dosage: h.dosage.trim(),
        preparationInstructions: h.preparationInstructions.trim(),
        frequency: h.frequency?.trim() || null,
        durationDays: h.durationDays ?? null,
      })),
      durationDays: values.durationDays,
      clinicalDiagnosisSummary: values.clinicalDiagnosisSummary?.trim() || null,
      drugHerbInteractionWarnings: values.drugHerbInteractionWarnings?.trim() || null,
      dietaryAndLifestyleInstructions: values.dietaryAndLifestyleInstructions?.trim() || null,
    });
  };

  return (
    <Dialog open={open} onClose={loading ? undefined : onClose} fullWidth maxWidth="md">
      <DialogTitle>{t('consultation.prescription.title')}</DialogTitle>
      <DialogContent>
        <Alert severity="warning" variant="outlined" sx={{ mb: 2 }}>
          {t('consultation.prescription.confirmNote')}
        </Alert>
        <form id="herbal-prescription-form" noValidate onSubmit={(e) => void handleSubmit(submit)(e)}>
          <Stack sx={{ gap: 2 }}>
            {errors.herbs?.message && (
              <Alert severity="error">{errors.herbs.message}</Alert>
            )}
            <Stack sx={{ gap: 0.5, alignItems: 'flex-start' }}>
              <Button variant="outlined" size="small" onClick={addMedicine}>
                {t('consultation.prescription.addMedicine')}
              </Button>
              <Typography variant="caption" color="text.secondary">
                {t('consultation.prescription.medicineHint')}
              </Typography>
            </Stack>

            {fields.map((field, index) => (
              <Stack
                key={field.id}
                sx={{
                  gap: 1.5,
                  p: 1.5,
                  border: 1,
                  borderColor: 'divider',
                  borderRadius: '12px',
                }}
              >
                <Stack direction="row" sx={{ justifyContent: 'flex-end' }}>
                  <IconButton
                    size="small"
                    color="error"
                    aria-label={t('consultation.prescription.removeMedicine', {
                      herb:
                        (watchedHerbs[index]?.herbName ?? '').trim() !== ''
                          ? (watchedHerbs[index]?.herbName ?? '')
                          : t('consultation.prescription.medicineName'),
                    })}
                    onClick={() => remove(index)}
                  >
                    <DeleteOutlined />
                  </IconButton>
                </Stack>
                <TextField
                  fullWidth
                  label={t('consultation.prescription.medicineName')}
                  error={Boolean(errors.herbs?.[index]?.herbName)}
                  helperText={errors.herbs?.[index]?.herbName?.message}
                  {...register(`herbs.${index}.herbName`)}
                />
                <Stack direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5 }}>
                  <TextField
                    fullWidth
                    label={t('consultation.prescription.dosage')}
                    error={Boolean(errors.herbs?.[index]?.dosage)}
                    helperText={errors.herbs?.[index]?.dosage?.message}
                    {...register(`herbs.${index}.dosage`)}
                  />
                  <TextField
                    fullWidth
                    label={t('consultation.prescription.frequency')}
                    {...register(`herbs.${index}.frequency`)}
                  />
                  <TextField
                    type="number"
                    label={t('consultation.prescription.durationDaysPerItem')}
                    error={Boolean(errors.herbs?.[index]?.durationDays)}
                    helperText={errors.herbs?.[index]?.durationDays?.message}
                    slotProps={{ htmlInput: { min: 1, step: 1 } }}
                    {...register(`herbs.${index}.durationDays`, {
                      // No valueAsNumber: RHF ignores setValueAs when it is
                      // set, and an empty field must become null (optional),
                      // not NaN (which would fail the int check).
                      setValueAs: (v: unknown) =>
                        v === '' || v === null || v === undefined ? null : Number(v),
                    })}
                  />
                </Stack>
                <TextField
                  fullWidth
                  label={t('consultation.prescription.preparation')}
                  error={Boolean(errors.herbs?.[index]?.preparationInstructions)}
                  helperText={errors.herbs?.[index]?.preparationInstructions?.message}
                  {...register(`herbs.${index}.preparationInstructions`)}
                />
              </Stack>
            ))}

            <TextField
              type="number"
              label={t('consultation.prescription.durationDays')}
              error={Boolean(errors.durationDays)}
              helperText={errors.durationDays?.message}
              slotProps={{ htmlInput: { min: 1, step: 1 } }}
              {...register('durationDays', { valueAsNumber: true })}
            />
            <TextField
              fullWidth
              multiline
              rows={2}
              label={t('consultation.prescription.diagnosis')}
              {...register('clinicalDiagnosisSummary')}
            />
            <TextField
              fullWidth
              multiline
              rows={2}
              label={t('consultation.prescription.warnings')}
              helperText={t('consultation.prescription.warningsNote')}
              {...register('drugHerbInteractionWarnings')}
            />
            <TextField
              fullWidth
              multiline
              rows={2}
              label={t('consultation.prescription.lifestyle')}
              {...register('dietaryAndLifestyleInstructions')}
            />
          </Stack>
        </form>
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2 }}>
        <Button onClick={onClose} disabled={loading} color="inherit">
          {t('common.cancel')}
        </Button>
        <Button type="submit" form="herbal-prescription-form" variant="contained" disabled={loading}>
          {loading ? t('common.loading') : t('consultation.prescription.submit')}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
