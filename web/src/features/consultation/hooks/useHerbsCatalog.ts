import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { useToast } from '@/shared/components/toastContext';
import { consultationKeys } from '../api/consultantApi';
import {
  createHerbErrorKey,
  herbApi,
  resolveHerbQuery,
  type CreateHerbRequest,
  type HerbListQuery,
} from '../api/herbApi';

/**
 * The herbs management catalog (HerbsPage) — GET
 * /api/consultations/herbs with the approved filter passed exactly as
 * given. Unlike the prescription picker's `useHerbs`, this is NOT
 * restricted to approved herbs: `isApprovedForPrescription: null`
 * lists everything. The resolved query lives in the key so it always
 * matches what was actually sent.
 */
export function useHerbsCatalog(query: HerbListQuery = {}) {
  const resolved = resolveHerbQuery(query);
  return useQuery({
    queryKey: [...consultationKeys.herbs, 'catalog', resolved],
    queryFn: () => herbApi.listCatalogHerbs(query),
  });
}

/**
 * Create a herb (SuperAdmin only: `Policies.SuperAdmin` on POST /herbs). On success both the catalog
 * and the prescription picker refresh (they share the
 * `consultationKeys.herbs` root) and a success toast shows. On error
 * the mapped friendly message is toasted, or the raw error when
 * nothing maps — same pattern as useApproveRefund.
 */
export function useCreateHerb() {
  const queryClient = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: (body: CreateHerbRequest) => herbApi.createHerb(body),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: consultationKeys.herbs });
      notify(t('consultation.herbs.create.success'));
    },
    onError: (e) => {
      const key = createHerbErrorKey(e);
      notify(key ? t(key) : e instanceof Error ? e.message : t('errors.generic'), 'error');
    },
  });
}
