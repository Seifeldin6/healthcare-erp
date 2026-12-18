import { useMutation } from '@tanstack/react-query';
import { ApiError } from '@/shared/api/errors';
import { adminConsultantApi, type ProvisionConsultantRequest } from '../api/adminConsultantApi';

/**
 * Maps the provision endpoint's error codes to friendly locale keys
 * (same pattern as `availabilityErrorKey` in usePharmacistProfile).
 * The page renders the mapped message when present, otherwise the raw
 * backend envelope message (`ApiError.message`) — never a new parse.
 */
export function provisionErrorKey(e: unknown): string | null {
  if (e instanceof ApiError) {
    if (e.code === 'EMAIL_ALREADY_EXISTS') return 'admin.addConsultant.errors.emailTaken';
    if (e.code === 'PHONE_ALREADY_EXISTS') return 'admin.addConsultant.errors.phoneTaken';
    if (e.code === 'LICENSE_ALREADY_EXISTS') return 'admin.addConsultant.errors.licenseTaken';
    if (e.code === 'INVALID_AMOUNT') return 'admin.addConsultant.errors.invalidAmount';
    if (e.code === 'VALIDATION_ERROR') return 'admin.addConsultant.errors.validation';
  }
  return null;
}

/**
 * Provision a consultant (`POST /api/admin/consultants`, SuperAdmin
 * only). The page renders its own inline success/error states, so this
 * mutation toasts nothing — the caller reads `isSuccess` / `isError` /
 * `data` / `error` and shows them.
 */
export function useProvisionConsultant() {
  return useMutation({
    mutationFn: (request: ProvisionConsultantRequest) =>
      adminConsultantApi.provisionConsultant(request),
  });
}
