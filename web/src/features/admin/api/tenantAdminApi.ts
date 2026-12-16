import { apiFetch } from '@/shared/api/client';
import type { MediaFileInfo, MediaUploadTicket } from '@/shared/api/media';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { SessionResponse } from '@/features/session/api/sessionApi';

/*
 * Tenant administration endpoints not covered elsewhere: registered devices,
 * branding (letterhead), refund approval settings and codes, subscription
 * (read-only), staff legal status, staff sessions and branch activity,
 * and the caller's own notification preferences.
 */

export type DeviceKind = 'Workstation' | 'QueueDisplay';
export type DeviceStatus = 'Active' | 'Revoked';
export interface DeviceResponse {
  id: string; name: string; branchId: string; branchName: string | null; keyPrefix: string; status: DeviceStatus;
  registeredByUserId: string; registeredAtUtc: string; lastSeenAtUtc: string | null; revokedAtUtc: string | null; revokeReason: string | null; kind: DeviceKind;
}
export interface DeviceKeyResponse { device: DeviceResponse; deviceKey: string }

export interface TenantLetterhead {
  tenantId: string; displayName: string; legalName: string | null; address: string | null; phone: string | null; email: string | null;
  taxRegistrationNumber: string | null; commercialRegistrationNumber: string | null; footerText: string | null;
  logoFileId: string | null; logoUrl: string | null; logoUrlExpiresAtUtc: string | null; isConfigured: boolean;
}
export type BrandingFields = Pick<TenantLetterhead, 'legalName' | 'address' | 'phone' | 'email' | 'taxRegistrationNumber' | 'commercialRegistrationNumber' | 'footerText'> & { displayName: string | null };

export type RefundApprovalMode = 'AdminOnly' | 'ReceptionAllowed' | 'ReceptionWithApprovalCode';
export const REFUND_APPROVAL_MODES: readonly RefundApprovalMode[] = ['AdminOnly', 'ReceptionAllowed', 'ReceptionWithApprovalCode'];
export interface RefundCodeIssuerResponse { userId: string; fullName: string; role: string; canIssueRefundApprovalCodes: boolean }
export interface RefundSettingsResponse { refundApprovalMode: RefundApprovalMode; authorizedCodeIssuers: RefundCodeIssuerResponse[] }
export interface RefundApprovalCodeResponse { codeId: string; paymentId: string; code: string; expiresAtUtc: string }

export interface SubscriptionModuleResponse {
  module: string; state: string; access: string; billingPeriod: string | null; listPrice: number | null; agreedPrice: number | null;
  paidThroughUtc: string | null; graceEndsAtUtc: string | null; isLegacyOpenEnded: boolean; activatedAtUtc: string | null; removedAtUtc: string | null;
}
export interface TenantSubscriptionResponse {
  tenantId: string; tenantName: string; tenantType: string; plan: { id: string; code: string; name: string }; status: string; isSuspended: boolean;
  earliestPaidThroughUtc: string | null; graceDays: number; currency: string; modules: SubscriptionModuleResponse[];
}
export interface SubscriptionPaymentLineResponse {
  module: string; billingPeriod: string; periodsCount: number; listAmount: number; discountAmount: number; agreedAmount: number; coversFromUtc: string; coversToUtc: string;
}
export interface SubscriptionPaymentResponse {
  id: string; tenantId: string; amountReceived: number; currency: string; method: string; receivedAtUtc: string; reference: string | null;
  status: string; voidReason: string | null; voidedAtUtc: string | null; recordedAtUtc: string; lines: SubscriptionPaymentLineResponse[];
}

export interface StaffLegalStatusResponse {
  userId: string; fullName: string; role: string; isActive: boolean;
  pendingDocuments: { documentType: string; audience: string; versionNumber: number; effectiveAtUtc: string }[];
  lastAcceptedAtUtc: string | null;
}

export interface BranchActivityItem {
  branchId: string | null; branchName: string | null; userId: string; fullName: string; role: string;
  sessions: number; openSessions: number; firstSignInAtUtc: string; lastSignOutAtUtc: string | null; signedInSeconds: number;
}
export interface BranchActivityResponse { fromUtc: string; toUtc: string; rows: PagedResult<BranchActivityItem> }

export interface PreferenceChannel { channel: string; enabled: boolean; providerAvailable: boolean }
export interface PreferenceCategory { category: string; mandatory: boolean; channels: PreferenceChannel[] }
export interface PreferencesResponse { preferredLocale: string; categories: PreferenceCategory[] }
export interface PreferenceItem { category: string; channel: string; enabled: boolean }

export interface LegalAcceptanceResponse {
  id: string; documentId: string; documentType: string; audience: string; documentVersionId: string; versionNumber: number; acceptedAtUtc: string; channel: string; locale: string;
}

export const tenantAdminKeys = {
  all: ['tenant-admin'] as const,
  devices: (q: object) => ['tenant-admin', 'devices', q] as const,
  branding: ['tenant-admin', 'branding'] as const,
  refundSettings: ['tenant-admin', 'refund-settings'] as const,
  subscription: ['tenant-admin', 'subscription'] as const,
  subscriptionPayments: (page: number) => ['tenant-admin', 'subscription', 'payments', page] as const,
  legalStatus: (page: number) => ['tenant-admin', 'legal-status', page] as const,
  staffSessions: (userId: string, includeEnded: boolean) => ['tenant-admin', 'staff-sessions', userId, includeEnded] as const,
  branchActivity: (q: object) => ['tenant-admin', 'branch-activity', q] as const,
  myPreferences: ['me', 'notification-preferences'] as const,
  mySessions: (includeEnded: boolean, page: number) => ['me', 'sessions', includeEnded, page] as const,
  myAcceptances: (page: number) => ['me', 'legal-acceptances', page] as const,
};

export const tenantAdminApi = {
  // devices (TenantAdmin)
  listDevices: (q: { pageNumber?: number; pageSize?: number; branchId?: string; status?: DeviceStatus; kind?: DeviceKind }) =>
    apiFetch<PagedResult<DeviceResponse>>('/tenant/devices', { query: { ...q } }),
  registerDevice: (body: { name: string; branchId: string; kind: DeviceKind }) =>
    apiFetch<DeviceKeyResponse>('/tenant/devices', { method: 'POST', body }),
  updateDevice: (id: string, body: { name?: string | null; branchId?: string | null }) =>
    apiFetch<DeviceResponse>(`/tenant/devices/${id}`, { method: 'PATCH', body }),
  rotateDeviceKey: (id: string) => apiFetch<DeviceKeyResponse>(`/tenant/devices/${id}/rotate-key`, { method: 'POST' }),
  revokeDevice: (id: string, reason: string) => apiFetch<DeviceResponse>(`/tenant/devices/${id}/revoke`, { method: 'POST', body: { reason } }),

  // branding
  getBranding: () => apiFetch<TenantLetterhead>('/tenant/branding'),
  updateBranding: (body: BrandingFields) => apiFetch<TenantLetterhead>('/tenant/branding', { method: 'PUT', body }),
  requestLogoUpload: (file: File) =>
    apiFetch<MediaUploadTicket>('/tenant/branding/logo/uploads', { method: 'POST', body: { fileName: file.name, contentType: file.type, sizeBytes: file.size } }),
  confirmLogo: (fileId: string) => apiFetch<MediaFileInfo>(`/tenant/branding/logo/${fileId}/confirm`, { method: 'POST' }),

  // refunds
  getRefundSettings: () => apiFetch<RefundSettingsResponse>('/tenant/refund-settings'),
  updateRefundSettings: (mode: RefundApprovalMode, reason: string | null) =>
    apiFetch<RefundSettingsResponse>('/tenant/refund-settings', { method: 'PUT', body: { mode, reason } }),
  setRefundCodePermission: (userId: string, canIssueRefundApprovalCodes: boolean, reason: string | null) =>
    apiFetch<RefundCodeIssuerResponse>(`/tenant/staff/${userId}/refund-code-permission`, { method: 'PUT', body: { canIssueRefundApprovalCodes, reason } }),
  issueApprovalCode: (paymentId: string) => apiFetch<RefundApprovalCodeResponse>(`/tenant/payments/${paymentId}/approval-codes`, { method: 'POST' }),

  // subscription (read-only)
  getSubscription: () => apiFetch<TenantSubscriptionResponse>('/tenant/subscription'),
  subscriptionPayments: (pageNumber: number) =>
    apiFetch<PagedResult<SubscriptionPaymentResponse>>('/tenant/subscription/payments', { query: { pageNumber, pageSize: 20 } }),

  // staff legal status / sessions / activity
  staffLegalStatus: (pageNumber: number) =>
    apiFetch<PagedResult<StaffLegalStatusResponse>>('/tenant/staff/legal-status', { query: { pageNumber, pageSize: 20 } }),
  staffSessions: (userId: string, includeEnded: boolean) =>
    apiFetch<PagedResult<SessionResponse>>(`/tenant/staff/${userId}/sessions`, { query: { includeEnded, pageSize: 50 } }),
  signOutStaffSession: (userId: string, sessionId: string) =>
    apiFetch<SessionResponse>(`/tenant/staff/${userId}/sessions/${sessionId}/sign-out`, { method: 'POST' }),
  branchActivity: (q: { from: string; to: string; branchId?: string; pageNumber?: number; pageSize?: number }) =>
    apiFetch<BranchActivityResponse>('/tenant/reports/branch-activity', { query: { ...q } }),

  // the caller's own account
  myPreferences: () => apiFetch<PreferencesResponse>('/core/me/notification-preferences'),
  updateMyPreferences: (body: { preferredLocale?: string | null; preferences?: PreferenceItem[] | null }) =>
    apiFetch<PreferencesResponse>('/core/me/notification-preferences', { method: 'PUT', body }),
  mySessions: (includeEnded: boolean, pageNumber: number) =>
    apiFetch<PagedResult<SessionResponse>>('/core/me/sessions', { query: { includeEnded, pageNumber, pageSize: 20 } }),
  signOutMySession: (sessionId: string) => apiFetch<SessionResponse>(`/core/me/sessions/${sessionId}/sign-out`, { method: 'POST' }),
  myAcceptances: (pageNumber: number) =>
    apiFetch<PagedResult<LegalAcceptanceResponse>>('/legal/me/acceptances', { query: { pageNumber, pageSize: 20 } }),
};
