import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useToast } from '@/shared/components/toastContext';
import {
  consultationKeys,
  pharmacistApi,
  pharmacistProfileKey,
  type UpsertPharmacistProfileRequest,
} from '../api/pharmacistApi';

/**
 * The current pharmacist's profile. A 404 means "no profile yet" — the
 * availability page renders the create form instead of an error screen
 * (same rule as the prepared availability fix in the old project).
 */
export function usePharmacistProfile() {
  return useQuery({ queryKey: pharmacistProfileKey, queryFn: pharmacistApi.getMyProfile });
}

/**
 * Availability toggle. On success it invalidates the profile query AND the
 * dashboard query (the dashboard shows the same `isAvailableForRequests`
 * flag — Step 8 reuses `consultationKeys.dashboard`), and toasts.
 * The mutation takes the EXPLICIT value — never a toggle (see pharmacistApi).
 */
export function useUpdateAvailability() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: (isAvailable: boolean) => pharmacistApi.updateMyAvailability(isAvailable),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: pharmacistProfileKey });
      void queryClient.invalidateQueries({ queryKey: consultationKeys.dashboard });
      notify(t('consultation.toast.availabilityUpdated'));
    },
    onError: (e) => notify(e instanceof Error ? e.message : t('errors.generic'), 'error'),
  });
}

export interface SavePharmacistProfileInput {
  data: UpsertPharmacistProfileRequest;
  /** POST when there is no profile yet, PUT when one exists (contract §3.6). */
  isCreate: boolean;
}

/** Create/update the pharmacist profile. On success the profile query is refetched and a toast shows. */
export function useSavePharmacistProfile() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: ({ data, isCreate }: SavePharmacistProfileInput) =>
      isCreate ? pharmacistApi.createProfile(data) : pharmacistApi.updateProfile(data),
    onSuccess: (_data, { isCreate }) => {
      void queryClient.invalidateQueries({ queryKey: pharmacistProfileKey });
      notify(t(isCreate ? 'consultation.toast.profileCreated' : 'consultation.toast.profileSaved'));
    },
    onError: (e) => notify(e instanceof Error ? e.message : t('errors.generic'), 'error'),
  });
}
