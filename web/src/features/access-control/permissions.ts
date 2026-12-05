/**
 * The permission catalogue — exactly the 4 keys the backend actually issues
 * (API_CONTRACT.md §2.5, `EntitlementPermissionKeys.cs`). This is the
 * COMPLETE catalogue; there is nothing else to add until the backend adds
 * keys of its own.
 *
 * Correction vs the old project: its catalogue was explicitly PROVISIONAL
 * except `consultation.recommendation.issue` — but that key does NOT exist
 * in the backend at all. No endpoint checks it, and the backend never
 * returns it. The old frontend gated the prescription feature on a
 * permission that could never be granted. The prescription endpoint
 * actually requires `consultation.case.manage`, so Step 7 gates on that.
 * Do not re-add `consultation.recommendation.issue` (or any admin/hospital
 * key) without a backend change that issues it.
 *
 * Who actually receives these keys: only a VERIFIED pharmacist, and only
 * while the tenant subscription is active (contract §2.5.5). Every other
 * role gets `permissions: []` — so a permission check can never be the
 * sole gate for a Doctor/TenantAdmin/SuperAdmin screen; those
 * screens are gated on module + role instead (see policy.ts).
 */
export const PERMISSIONS = {
  consultationDashboardView: 'consultation.dashboard.view',
  consultationCaseView: 'consultation.case.view',
  consultationCaseManage: 'consultation.case.manage',
  consultationMessageSend: 'consultation.message.send',
} as const;

export type Permission = (typeof PERMISSIONS)[keyof typeof PERMISSIONS];
