import { FormDialogHeader } from '@/shared/components/FormDialogParts';
import { Controller, useFieldArray, useForm } from 'react-hook-form';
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
  FormControl,
  IconButton,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
  Typography,
} from '@mui/material';
import DeleteOutlined from '@mui/icons-material/DeleteOutlined';
import AddOutlined from '@mui/icons-material/AddOutlined';
import { tokens } from '@/shared/theme/theme';
import type { IssuePrescriptionRequest } from '../api/prescriptionApi';
import type { PrescriptionItemType } from '../api/consultationApi';

/**
 * Prescription dialog — ONE way to add a medicine: the pharmacist
 * types its name free-text. There is no catalog search and no choice
 * to pick a NAME from — every row is a typed name. The only selection
 * control per row is the ITEM TYPE (Herb / Medication), which the new
 * backend (679a664) requires on every item.
 *
 * New request shape (`POST /consultations/{id}/prescriptions`):
 * `items[] { itemType, herbId, name, dosage, frequency?, duration?,
 * instructions? }` — `name` replaces `herbName`, `instructions`
 * replaces `preparationInstructions`, per-row `duration` is a free-text
 * STRING (was `durationDays` int), `interactionWarnings` replaces
 * `drugHerbInteractionWarnings`. The overall `durationDays` (int > 0,
 * default 30) stays. Rows are sent with `herbId: null` and the typed
 * name; the backend verifies a Herb item's herbId against the catalog
 * only when one is present.
 *
 * Validation (the backend returns 400 otherwise):
 * - at least one item,
 * - every item has a type, a typed name, a dosage and instructions,
 * - the overall `durationDays` is an integer > 0 (default 30).
 *
 * Issuing closes the chat and completes the consultation — the dialog
 * says so up front. `interactionWarnings` is free text the pharmacist
 * writes. The backend DOES run an interaction check at issue time
 * (allergy match against the intake blocks issuing with 400; other
 * matches are appended as system warnings) — a typed medicine is
 * resolved by fuzzy name match when the typed name matches a catalog
 * medicine, and an unresolvable medicine is skipped by the check, not
 * rejected. The dialog says exactly that under the add button — it
 * must not imply a check happened for a medicine the backend could
 * not resolve.
 */
const ITEM_TYPES: PrescriptionItemType[] = ['Herb', 'Medication'];

function itemRowSchema(t: TFunction) {
  return z.object({
    itemType: z.enum(['Herb', 'Medication']),
    // Always null: every row is a name typed by the pharmacist.
    herbId: z.string().min(1).nullable(),
    name: z.string().trim().min(1, { error: t('consultation.prescription.medicineNameRequired') }),
    dosage: z.string().trim().min(1, { error: t('consultation.prescription.dosageRequired') }),
    instructions: z
      .string()
      .trim()
      .min(1, { error: t('consultation.prescription.instructionsRequired') }),
    frequency: z.string().optional(),
    duration: z.string().optional(),
  });
}

function prescriptionSchema(t: TFunction) {
  return z.object({
    items: z
      .array(itemRowSchema(t))
      .min(1, { error: t('consultation.prescription.atLeastOneMedicine') }),
    durationDays: z
      .number({ error: t('consultation.prescription.durationDaysInvalid') })
      .int({ error: t('consultation.prescription.durationDaysInvalid') })
      .positive({ error: t('consultation.prescription.durationDaysInvalid') }),
    clinicalDiagnosisSummary: z.string().optional(),
    interactionWarnings: z.string().optional(),
    dietaryAndLifestyleInstructions: z.string().optional(),
  });
}

type PrescriptionFormValues = z.infer<ReturnType<typeof prescriptionSchema>>;

interface HerbalPrescriptionDialogProps {
  open: boolean;
  loading: boolean;
  onClose: () => void;
  onConfirm: (request: IssuePrescriptionRequest) => void;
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
      items: [],
      durationDays: 30,
      clinicalDiagnosisSummary: '',
      interactionWarnings: '',
      dietaryAndLifestyleInstructions: '',
    },
  });

  const { fields, append, remove } = useFieldArray({ control, name: 'items' });

  // `fields` from useFieldArray does NOT live-update on typing — the
  // remove button's label needs the current typed name, so watch the
  // array values (re-renders on change, dialog-sized, fine).
  const watchedItems = watch('items');

  // The single way to add a medicine: append a blank typed row (Herb
  // by default — the type selector on the row can switch it).
  const addMedicine = () => {
    append({
      itemType: 'Herb',
      herbId: null,
      name: '',
      dosage: '',
      instructions: '',
      frequency: '',
      duration: '',
    });
  };

  const submit = (values: PrescriptionFormValues) => {
    onConfirm({
      items: values.items.map((item) => ({
        itemType: item.itemType,
        herbId: item.herbId,
        name: item.name.trim(),
        dosage: item.dosage.trim(),
        frequency: item.frequency?.trim() || null,
        duration: item.duration?.trim() || null,
        instructions: item.instructions.trim(),
      })),
      durationDays: values.durationDays,
      clinicalDiagnosisSummary: values.clinicalDiagnosisSummary?.trim() || null,
      interactionWarnings: values.interactionWarnings?.trim() || null,
      dietaryAndLifestyleInstructions: values.dietaryAndLifestyleInstructions?.trim() || null,
    });
  };

  return (
    <Dialog open={open} onClose={loading ? undefined : onClose} fullWidth maxWidth="md">
      <FormDialogHeader title={t('consultation.prescription.title')} onClose={loading ? undefined : onClose} />
      <DialogContent>
        <Alert severity="warning" variant="outlined" sx={{ mb: 2 }}>
          {t('consultation.prescription.confirmNote')}
        </Alert>
        <form id="herbal-prescription-form" noValidate onSubmit={(e) => void handleSubmit(submit)(e)}>
          <Stack sx={{ gap: 2 }}>
            {errors.items?.message && (
              <Alert severity="error">{errors.items.message}</Alert>
            )}
            <Stack sx={{ gap: 0.5, alignItems: 'flex-start' }}>
              <Button variant="outlined" size="small" startIcon={<AddOutlined aria-hidden />} onClick={addMedicine}>
                {t('consultation.prescription.addMedicine')}
              </Button>
              <Typography variant="caption" sx={{ color: 'text.secondary' }}>
                {t('consultation.prescription.medicineHint')}
              </Typography>
            </Stack>

            {fields.map((field, index) => (
              <Stack
                key={field.id}
                role="group"
                aria-labelledby={`prescription-item-${field.id}`}
                sx={{
                  minWidth: 0,
                  gap: 1.5,
                  p: 1.5,
                  pt: 1,
                  border: '1px solid',
                  borderColor: 'surface.frame',
                  borderRadius: tokens.radius,
                }}
              >
                <Stack direction="row" sx={{ justifyContent: 'space-between', alignItems: 'center' }}>
                  <Typography id={`prescription-item-${field.id}`} component="p" sx={{ fontSize: 13.5, fontWeight: 600 }}>
                    {t('uiConsult.prescription.itemN', { n: index + 1 })}
                  </Typography>
                  <IconButton
                    size="small"
                    color="error"
                    aria-label={t('consultation.prescription.removeMedicine', {
                      herb:
                        (watchedItems[index]?.name ?? '').trim() !== ''
                          ? (watchedItems[index]?.name ?? '')
                          : t('consultation.prescription.medicineName'),
                    })}
                    onClick={() => remove(index)}
                  >
                    <DeleteOutlined aria-hidden />
                  </IconButton>
                </Stack>
                <Stack direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5 }}>
                  <Controller
                    name={`items.${index}.itemType`}
                    control={control}
                    render={({ field: typeField }) => (
                      <FormControl sx={{ minWidth: { sm: 160 } }}>
                        <InputLabel id={`prescription-item-type-${field.id}`}>
                          {t('consultation.prescription.itemType')}
                        </InputLabel>
                        <Select
                          labelId={`prescription-item-type-${field.id}`}
                          label={t('consultation.prescription.itemType')}
                          {...typeField}
                        >
                          {ITEM_TYPES.map((type) => (
                            <MenuItem key={type} value={type}>
                              {t(
                                type === 'Herb'
                                  ? 'consultation.prescription.itemTypeHerb'
                                  : 'consultation.prescription.itemTypeMedication',
                              )}
                            </MenuItem>
                          ))}
                        </Select>
                      </FormControl>
                    )}
                  />
                  <TextField
                    fullWidth
                    label={t('consultation.prescription.medicineName')}
                    error={Boolean(errors.items?.[index]?.name)}
                    helperText={errors.items?.[index]?.name?.message}
                    slotProps={{ htmlInput: { maxLength: 256, dir: 'auto', autoComplete: 'off' } }}
                    {...register(`items.${index}.name`)}
                  />
                </Stack>
                <Stack direction={{ xs: 'column', sm: 'row' }} sx={{ gap: 1.5 }}>
                  <TextField
                    fullWidth
                    label={t('consultation.prescription.dosage')}
                    error={Boolean(errors.items?.[index]?.dosage)}
                    helperText={errors.items?.[index]?.dosage?.message}
                    slotProps={{ htmlInput: { maxLength: 256, dir: 'auto', autoComplete: 'off' } }}
                    {...register(`items.${index}.dosage`)}
                  />
                  <TextField
                    fullWidth
                    label={t('consultation.prescription.frequency')}
                    slotProps={{ htmlInput: { maxLength: 256, dir: 'auto', autoComplete: 'off' } }}
                    {...register(`items.${index}.frequency`)}
                  />
                  <TextField
                    fullWidth
                    label={t('consultation.prescription.durationPerItem')}
                    slotProps={{ htmlInput: { maxLength: 128, dir: 'auto', autoComplete: 'off' } }}
                    {...register(`items.${index}.duration`)}
                  />
                </Stack>
                <TextField
                  fullWidth
                  label={t('consultation.prescription.instructions')}
                  error={Boolean(errors.items?.[index]?.instructions)}
                  helperText={errors.items?.[index]?.instructions?.message}
                  slotProps={{ htmlInput: { maxLength: 1024, dir: 'auto', autoComplete: 'off' } }}
                  {...register(`items.${index}.instructions`)}
                />
              </Stack>
            ))}

            <TextField
              type="number"
              label={t('consultation.prescription.durationDays')}
              error={Boolean(errors.durationDays)}
              helperText={errors.durationDays?.message}
              sx={{ maxWidth: { sm: 240 } }}
              slotProps={{ htmlInput: { min: 1, step: 1, inputMode: 'numeric', dir: 'ltr' } }}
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
              {...register('interactionWarnings')}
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
