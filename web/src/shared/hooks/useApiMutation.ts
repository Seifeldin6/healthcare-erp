import { useMutation, useQueryClient, type QueryKey } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { apiErrorMessage } from '@/shared/api/errorMessage';
import { useToast } from '@/shared/components/toastContext';

interface Options<TVars, TResult> {
  mutationFn: (vars: TVars) => Promise<TResult>;
  /** Query keys (prefixes) to invalidate after success. */
  invalidate?: QueryKey[];
  /** i18n key (or function) for the success toast; omitted = no toast. */
  success?: string | ((result: TResult, vars: TVars) => string);
  /** Feature-specific error codes → i18n keys. */
  errorCodes?: Record<string, string>;
  onSuccess?: (result: TResult, vars: TVars) => void;
}

/**
 * A mutation with the platform's standard feedback: invalidate the affected
 * lists, toast a success message ONLY after the backend confirmed, and toast
 * a localized error (code-mapped) on failure.
 */
export function useApiMutation<TVars = void, TResult = unknown>(opts: Options<TVars, TResult>) {
  const qc = useQueryClient();
  const { notify } = useToast();
  const { t } = useTranslation();
  return useMutation({
    mutationFn: opts.mutationFn,
    onSuccess: (result, vars) => {
      for (const key of opts.invalidate ?? []) void qc.invalidateQueries({ queryKey: key });
      if (opts.success) notify(typeof opts.success === 'function' ? opts.success(result, vars) : t(opts.success));
      opts.onSuccess?.(result, vars);
    },
    onError: (e) => notify(apiErrorMessage(e, t, opts.errorCodes), 'error'),
  });
}
