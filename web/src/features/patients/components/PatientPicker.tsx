import { useEffect, useState } from 'react';
import { Autocomplete, Box, CircularProgress, TextField, Typography } from '@mui/material';
import { useQuery } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { patientKeys, patientRegistryApi, type PatientRegistryCard } from '../api/patientRegistryApi';

interface PatientPickerProps {
  value: PatientRegistryCard | null;
  onChange: (patient: PatientRegistryCard | null) => void;
  label?: string;
  required?: boolean;
  disabled?: boolean;
  error?: string;
}

/**
 * Searches the tenant registry (`GET /tenant/patients/search`, rate
 * limited to 30/min per user — hence the 400 ms debounce and the 2-char
 * minimum for names; a single digit is a file number).
 */
export function PatientPicker({ value, onChange, label, required, disabled, error }: PatientPickerProps) {
  const { t } = useTranslation();
  const [input, setInput] = useState('');
  const [term, setTerm] = useState('');

  useEffect(() => {
    const id = window.setTimeout(() => setTerm(input.trim()), 400);
    return () => window.clearTimeout(id);
  }, [input]);

  const searchable = term.length >= 2 || /^\d$/.test(term);
  const results = useQuery({
    queryKey: patientKeys.search(term, '', 1),
    queryFn: () => patientRegistryApi.search(term, { pageSize: 20 }),
    enabled: searchable && term !== value?.fullName,
    staleTime: 30_000,
  });

  return (
    <Autocomplete<PatientRegistryCard>
      value={value}
      onChange={(_, v) => onChange(v)}
      inputValue={input}
      onInputChange={(_, v) => setInput(v)}
      options={results.data?.items ?? []}
      filterOptions={(x) => x}
      getOptionLabel={(p) => p.fullName}
      isOptionEqualToValue={(a, b) => a.patientId === b.patientId}
      loading={results.isFetching}
      disabled={disabled}
      noOptionsText={searchable ? t('patients.picker.noResults') : t('patients.picker.typeToSearch')}
      renderOption={(props, p) => (
        <Box component="li" {...props} key={p.patientId}>
          <Box sx={{ minWidth: 0 }}>
            <Typography variant="body2" sx={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{p.fullName}</Typography>
            <Box sx={{ display: 'flex', flexWrap: 'wrap', columnGap: 1.5, fontSize: 12, color: 'text.secondary', fontVariantNumeric: 'tabular-nums lining-nums' }}>
              <span>{p.fileNumber !== null ? `${t('patients.fields.fileNumber')} ${p.fileNumber}` : t('patients.notKnown')}</span>
              {p.phone && <Box component="span" sx={{ direction: 'ltr', unicodeBidi: 'isolate' }}>{p.phone}</Box>}
              {p.dateOfBirth && <Box component="span" sx={{ direction: 'ltr', unicodeBidi: 'isolate' }}>{p.dateOfBirth}</Box>}
            </Box>
          </Box>
        </Box>
      )}
      renderInput={(params) => (
        <TextField
          {...params}
          label={label ?? t('patients.picker.label')}
          required={required}
          error={Boolean(error) || results.isError}
          helperText={error ?? (results.isError ? t('patients.picker.searchFailed') : t('patients.picker.hint'))}
          slotProps={{
            ...params.slotProps,
            input: {
              ...params.slotProps.input,
              endAdornment: (
                <>
                  {results.isFetching ? <CircularProgress color="inherit" size={18} /> : null}
                  {params.slotProps.input.endAdornment}
                </>
              ),
            },
          }}
        />
      )}
    />
  );
}
