import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { ApiError } from '@/shared/api/errors';
import { useToast } from '@/shared/components/toastContext';
import {
  consultationKeys,
  consultantApi,
  consultantProfileKey,
  type UpsertConsultantProfileRequest,
} from '../api/consultantApi';

/**
 * The current pharmacist's profile. A 404 means "no profile yet" — the
 * availability page renders the create form instead of an error screen
 * (same rule as the prepared availability fix in the old project).
 */
export function usePharmacistProfile() {
  return useQuery({ queryKey: consultantProfileKey, queryFn: consultantApi.getMyProfile });
}

/**
 * Availability toggle. On success it invalidates the profile query AND the
 * dashboard query (the dashboard shows the same `isAvailableForRequests`
 * flag — Step 8 reuses `consultationKeys.dashboard`), and toasts.
 * The mutation takes the EXPLICIT value — never a toggle (see consultantApi).
 *
 * Turning availability ON requires an Approved profile AND an active
 * subscription — the backend rejects it otherwise, and the error is
 * surfaced as a clear message (see `availabilityErrorKey`), not the raw
 * server text: 403 `SUBSCRIPTION_INACTIVE` (no active subscription),
 * 400 `CONSULTANT_NOT_APPROVED` (profile not approved).
 */
export function availabilityErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.code === 'SUBSCRIPTION_INACTIVE') return 'consultation.availability.subscriptionInactive';
    if (e.code === 'CONSULTANT_NOT_APPROVED') return 'consultation.availability.notApproved';
  }
  return null;
}

export function useUpdateAvailability() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: (isAvailable: boolean) => consultantApi.updateMyAvailability(isAvailable),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: consultantProfileKey });
      void queryClient.invalidateQueries({ queryKey: consultationKeys.dashboard });
      notify(t('consultation.toast.availabilityUpdated'));
    },
    onError: (e) => {
      const key = availabilityErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}

export interface SaveConsultantProfileInput {
  data: UpsertConsultantProfileRequest;
  /** POST when there is no profile yet, PUT when one exists (contract §3.6). */
  isCreate: boolean;
}

/** Create/update the pharmacist profile. On success the profile query is refetched and a toast shows. */
export function useSavePharmacistProfile() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();

  return useMutation({
    mutationFn: ({ data, isCreate }: SaveConsultantProfileInput) =>
      isCreate ? consultantApi.createProfile(data) : consultantApi.updateProfile(data),
    onSuccess: (_data, { isCreate }) => {
      void queryClient.invalidateQueries({ queryKey: consultantProfileKey });
      notify(t(isCreate ? 'consultation.toast.profileCreated' : 'consultation.toast.profileSaved'));
    },
    onError: (e) => notify(e instanceof Error ? e.message : t('errors.generic'), 'error'),
  });
}
