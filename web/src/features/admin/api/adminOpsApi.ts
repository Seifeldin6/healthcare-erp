import { apiFetch } from '@/shared/api/client';
import type { PagedResult } from '@/features/consultation/api/consultationApi';
import type { StatusTone } from '@/shared/types/common';

/**
 * Platform operations — SuperAdmin only (backend policy "SuperAdmin" on every group below; Program.cs).
 *
 * - Legal documents: `LegalEndpoints.cs`, group `/api/admin/legal`. The admin list carries every version (drafts
 *   included) WITHOUT the texts. A draft's text is returned only by the create / update responses; published and
 *   retired texts are readable through the public `GET /api/legal/documents/{documentId}/versions/{versionNumber}`
 *   (drafts are never public). Validators: `LegalRequestValidators.cs`.
 * - Notification templates + delivery health: `NotificationChannelEndpoints.cs`, group `/api/admin/notifications`.
 *   Validators: `SessionAndNotificationValidators.cs`. Type catalog: `NotificationTypeCatalog.cs`.
 * - Message outbox: `AdminOutboxEndpoints.cs`, group `/api/admin/outbox`. Payloads are never returned.
 *
 * Enums travel as strings (JsonStringEnumConverter in Program.cs).
 */

// ---------------------------------------------------------------- legal documents

export type LegalAudience = 'Patient' | 'Tenant' | 'Staff' | 'Consultant' | 'Pharmacy' | 'Website';
export const LEGAL_AUDIENCES: readonly LegalAudience[] = ['Patient', 'Tenant', 'Staff', 'Consultant', 'Pharmacy', 'Website'];

export type LegalDocumentType =
  | 'TermsOfUse'
  | 'PrivacyPolicy'
  | 'CookiePolicy'
  | 'HealthDataConsent'
  | 'HistorySharingConsent'
  | 'TelemedicineConsent'
  | 'CancellationRefundPolicy'
  | 'PharmacyOrderingTerms'
  | 'TenantSubscriptionAgreement'
  | 'ConsultantAgreement'
  | 'PharmacyPartnerAgreement'
  | 'AcceptableUsePolicy';
export const LEGAL_DOCUMENT_TYPES: readonly LegalDocumentType[] = [
  'TermsOfUse',
  'PrivacyPolicy',
  'CookiePolicy',
  'HealthDataConsent',
  'HistorySharingConsent',
  'TelemedicineConsent',
  'CancellationRefundPolicy',
  'PharmacyOrderingTerms',
  'TenantSubscriptionAgreement',
  'ConsultantAgreement',
  'PharmacyPartnerAgreement',
  'AcceptableUsePolicy',
];

export type LegalVersionStatus = 'Draft' | 'Published' | 'Retired';

export const legalStatusTone: Record<LegalVersionStatus, StatusTone> = {
  Draft: 'warning',
  Published: 'success',
  Retired: 'neutral',
};

/** `LegalRules` (LegalRequestValidators.cs). */
export const LEGAL_TITLE_MAX_LENGTH = 300;
export const LEGAL_BODY_MAX_LENGTH = 200_000;
/** `CommonRules.MaxReasonLength`. */
export const ADMIN_REASON_MAX_LENGTH = 1000;

/** `AdminLegalVersionSummary` — no texts. */
export interface AdminLegalVersionSummary {
  versionId: string;
  documentId: string;
  versionNumber: number;
  status: LegalVersionStatus;
  titleEn: string;
  titleAr: string;
  isPlaceholder: boolean;
  requiresReacceptance: boolean;
  effectiveAtUtc: string | null;
  publishedAtUtc: string | null;
  retiredAtUtc: string | null;
  contentSha256: string;
}

/** `AdminLegalDocumentResponse` — versions ordered by versionNumber ascending. */
export interface AdminLegalDocument {
  documentId: string;
  documentType: LegalDocumentType;
  audience: LegalAudience;
  versions: AdminLegalVersionSummary[];
}

/** `LegalVersionResponse` — the full version, texts included. */
export interface LegalVersionResponse {
  versionId: string;
  documentId: string;
  versionNumber: number;
  status: LegalVersionStatus;
  titleAr: string;
  titleEn: string;
  bodyAr: string;
  bodyEn: string;
  contentSha256: string;
  isPlaceholder: boolean;
  requiresReacceptance: boolean;
  effectiveAtUtc: string | null;
  publishedAtUtc: string | null;
}

/** `LegalVersionContentRequest` — every field required (create and update). */
export interface LegalVersionContentRequest {
  titleAr: string;
  titleEn: string;
  bodyAr: string;
  bodyEn: string;
}

/**
 * `PublishLegalVersionRequest`. effectiveAtUtc null or past = effective now; a future date (at most 366 days ahead)
 * gives a notice period. requiresReacceptance = false keeps acceptances of the previous version valid.
 */
export interface PublishLegalVersionRequest {
  reason: string;
  requiresReacceptance: boolean;
  effectiveAtUtc: string | null;
}

export interface LegalDocumentFilter {
  audience?: LegalAudience;
  documentType?: LegalDocumentType;
}

/**
 * The version in force and the upcoming one, from a document's non-draft versions — the backend's
 * `LegalVersionRules`: in force = the highest version already effective (its status may be Retired while a newer one
 * waits for its date); upcoming = the published version whose effective date is still ahead.
 */
export function legalVersionState(versions: readonly AdminLegalVersionSummary[], now: Date = new Date()) {
  const nowMs = now.getTime();
  const effective = (v: AdminLegalVersionSummary) => (v.effectiveAtUtc ? new Date(v.effectiveAtUtc).getTime() : NaN);
  const issued = versions.filter((v) => v.status !== 'Draft' && v.publishedAtUtc && v.effectiveAtUtc);
  const inForce =
    issued
      .filter((v) => effective(v) <= nowMs)
      .sort((a, b) => b.versionNumber - a.versionNumber)[0] ?? null;
  const upcoming =
    issued.find((v) => v.status === 'Published' && effective(v) > nowMs) ?? null;
  const drafts = versions.filter((v) => v.status === 'Draft');
  const latestIssued = [...issued].sort((a, b) => b.versionNumber - a.versionNumber)[0] ?? null;
  return { inForce, upcoming, drafts, latestIssued };
}

export type LegalPublishEffect =
  | { kind: 'website' }
  | { kind: 'blocking'; who: 'Patient' | 'Tenant' | 'Consultant' }
  | { kind: 'consent' }
  | { kind: 'telemedicine' }
  | { kind: 'staff' }
  | { kind: 'notRequired' };

/**
 * Who must accept a document once published — the backend's `LegalRequirements.ForRole` matrix:
 * Patient: TermsOfUse, PrivacyPolicy, HealthDataConsent (a consent), TelemedicineConsent (a consent, for consultation
 * requests only); TenantAdmin: TenantSubscriptionAgreement + AcceptableUsePolicy (audience Tenant); Doctor / Nurse /
 * Reception: AcceptableUsePolicy (audience Staff) but they are never blocked; Consultant / Pharmacist:
 * ConsultantAgreement + AcceptableUsePolicy (audience Consultant). Website texts are accepted by nobody.
 */
export function legalPublishEffect(documentType: LegalDocumentType, audience: LegalAudience): LegalPublishEffect {
  if (audience === 'Website') return { kind: 'website' };
  if (audience === 'Patient') {
    if (documentType === 'TermsOfUse' || documentType === 'PrivacyPolicy') return { kind: 'blocking', who: 'Patient' };
    if (documentType === 'HealthDataConsent') return { kind: 'consent' };
    if (documentType === 'TelemedicineConsent') return { kind: 'telemedicine' };
    return { kind: 'notRequired' };
  }
  if (audience === 'Tenant') {
    return documentType === 'TenantSubscriptionAgreement' || documentType === 'AcceptableUsePolicy'
      ? { kind: 'blocking', who: 'Tenant' }
      : { kind: 'notRequired' };
  }
  if (audience === 'Staff') return documentType === 'AcceptableUsePolicy' ? { kind: 'staff' } : { kind: 'notRequired' };
  if (audience === 'Consultant') {
    return documentType === 'ConsultantAgreement' || documentType === 'AcceptableUsePolicy'
      ? { kind: 'blocking', who: 'Consultant' }
      : { kind: 'notRequired' };
  }
  return { kind: 'notRequired' };
}

// ---------------------------------------------------------------- notification templates

/** Channels that have templates (`NotificationTemplateRules.TemplateChannels`). */
export type TemplateChannel = 'Email' | 'Sms' | 'WhatsApp';
export const TEMPLATE_CHANNELS: readonly TemplateChannel[] = ['Email', 'Sms', 'WhatsApp'];
/** External delivery channels reported by the delivery summary (`NotificationChannelRegistry.ExternalChannels`). */
export type NotificationChannel = 'InApp' | 'Push' | 'Sms' | 'Email' | 'WhatsApp';
export type TemplateLocale = 'ar' | 'en';
export const TEMPLATE_LOCALES: readonly TemplateLocale[] = ['ar', 'en'];
export type DeliveryStatus = 'Queued' | 'Sending' | 'Sent' | 'Failed' | 'Skipped';

/** `TemplateRules.TemplateBody` (≤ 2000) and the subject's `OptionalText("Subject", 200)`. */
export const TEMPLATE_BODY_MAX_LENGTH = 2000;
export const TEMPLATE_SUBJECT_MAX_LENGTH = 200;
/** `NotificationTemplateRules.Placeholders` — the only values a template may use (never clinical data). */
export const TEMPLATE_PLACEHOLDERS: readonly string[] = ['fullName', 'appName', 'confirmLink', 'cancelLink'];
/**
 * Placeholders in a template text that the backend would refuse (`NotificationTemplateRules.UnknownPlaceholders`, pattern
 * `\{\{\s*(\w+)\s*\}\}` — .NET `\w` is Unicode-aware, hence the property classes). Empty = the text is accepted.
 */
export function unknownTemplatePlaceholders(text: string): string[] {
  const found = new Set<string>();
  for (const m of text.matchAll(/\{\{\s*([\p{L}\p{Mn}\p{Nd}\p{Pc}]+)\s*\}\}/gu)) {
    const name = m[1] ?? '';
    if (!TEMPLATE_PLACEHOLDERS.includes(name)) found.add(name);
  }
  return [...found];
}
/** `NotificationTemplate.DefaultType` — the fallback text for types without their own template. */
export const DEFAULT_TEMPLATE_TYPE = 'DEFAULT';

type TemplateCategory = 'PaymentIssues' | 'Security' | 'Payments' | 'Bookings' | 'Consultations' | 'Inpatient' | 'ClinicalAlerts' | 'Subscription' | 'Account' | 'General' | 'Legal';

/**
 * `NotificationTypeCatalog` — every known type with its category and whether it is sensitive. The create validator
 * accepts DEFAULT or one of these. Sensitive types never go out by SMS or WhatsApp; clinical alerts go by push only.
 */
export const NOTIFICATION_TYPE_CATALOG: readonly { type: string; category: TemplateCategory; sensitive: boolean }[] = [
  { type: 'PAYMENT_REQUIRES_MANUAL_REVIEW', category: 'PaymentIssues', sensitive: false },
  { type: 'REFUND_STUCK', category: 'PaymentIssues', sensitive: false },
  { type: 'PAYOUT_FAILED', category: 'PaymentIssues', sensitive: false },
  { type: 'PAYOUT_ACCOUNT_CHANGED', category: 'Security', sensitive: false },
  { type: 'REFUND_PENDING', category: 'Payments', sensitive: false },
  { type: 'REFUND_APPROVED', category: 'Payments', sensitive: false },
  { type: 'PAYOUT_PAID', category: 'Payments', sensitive: false },
  { type: 'BOOKING_CONFIRMED', category: 'Bookings', sensitive: true },
  { type: 'BOOKING_RESCHEDULED', category: 'Bookings', sensitive: true },
  { type: 'BOOKINGS_SWAPPED', category: 'Bookings', sensitive: true },
  { type: 'BOOKING_CANCELLED', category: 'Bookings', sensitive: true },
  { type: 'BOOKING_NO_SHOW', category: 'Bookings', sensitive: true },
  { type: 'BOOKING_REMINDER', category: 'Bookings', sensitive: true },
  { type: 'WAITLIST_SLOT_OFFERED', category: 'Bookings', sensitive: true },
  { type: 'FEEDBACK_REQUESTED', category: 'Bookings', sensitive: true },
  { type: 'SCHEDULE_BLOCK_CONFLICT', category: 'Bookings', sensitive: true },
  { type: 'CONSULTATION_REQUESTED', category: 'Consultations', sensitive: true },
  { type: 'CONSULTATION_ACCEPTED', category: 'Consultations', sensitive: true },
  { type: 'CONSULTATION_REJECTED', category: 'Consultations', sensitive: true },
  { type: 'CONSULTATION_CONFIRMED', category: 'Consultations', sensitive: true },
  { type: 'CONSULTATION_CANCELLED', category: 'Consultations', sensitive: true },
  { type: 'CONSULTATION_EXPIRED', category: 'Consultations', sensitive: true },
  { type: 'CONSULTATION_FEE_CHANGED', category: 'Consultations', sensitive: true },
  { type: 'ADMISSION_REQUESTED', category: 'Inpatient', sensitive: true },
  { type: 'PATIENT_ADMITTED', category: 'Inpatient', sensitive: true },
  { type: 'DISCHARGE_ORDERED', category: 'Inpatient', sensitive: true },
  { type: 'PATIENT_DISCHARGED', category: 'Inpatient', sensitive: true },
  { type: 'DISCHARGE_SUMMARY_PENDING', category: 'Inpatient', sensitive: true },
  { type: 'HANDOVER_PENDING_ACK', category: 'Inpatient', sensitive: true },
  { type: 'EWS_ESCALATION', category: 'ClinicalAlerts', sensitive: true },
  { type: 'MEDICATION_DUPLICATE_FLAGGED', category: 'ClinicalAlerts', sensitive: true },
  { type: 'SUBSCRIPTION_EXPIRED', category: 'Subscription', sensitive: false },
  { type: 'SUBSCRIPTION_UPDATED', category: 'Subscription', sensitive: false },
  { type: 'SUBSCRIPTION_RENEWAL_DUE', category: 'Subscription', sensitive: false },
  { type: 'CONSULTANT_STATUS_UPDATED', category: 'Account', sensitive: false },
  { type: 'REPORT_READY', category: 'General', sensitive: true },
  { type: 'LEGAL_DOCUMENT_UPDATED', category: 'Legal', sensitive: false },
];

/** Types accepted by POST /admin/notifications/templates: DEFAULT first, then the catalog. */
export const TEMPLATE_TYPES: readonly string[] = [DEFAULT_TEMPLATE_TYPE, ...NOTIFICATION_TYPE_CATALOG.map((c) => c.type)];

/**
 * Whether a template for this type and channel would ever be used (`NotificationTypeCatalog.AllowedExternalChannels`):
 * 'clinical' = clinical alerts go by push only; 'sensitive' = never SMS or WhatsApp. DEFAULT is the fallback for any type.
 */
export function templateChannelRestriction(type: string, channel: TemplateChannel): 'clinical' | 'sensitive' | null {
  const info = NOTIFICATION_TYPE_CATALOG.find((c) => c.type === type);
  if (!info) return null;
  if (info.category === 'ClinicalAlerts') return 'clinical';
  if (info.sensitive && (channel === 'Sms' || channel === 'WhatsApp')) return 'sensitive';
  return null;
}

/** `TemplateResponse`. */
export interface NotificationTemplateResponse {
  id: string;
  notificationType: string;
  channel: TemplateChannel;
  locale: TemplateLocale;
  version: number;
  subject: string | null;
  body: string;
  isActive: boolean;
  createdAtUtc: string;
}

/** `CreateTemplateRequest` — subject required for Email, forbidden otherwise. */
export interface CreateTemplateRequest {
  notificationType: string;
  channel: TemplateChannel;
  locale: TemplateLocale;
  subject: string | null;
  body: string;
}

/** `UpdateTemplateRequest` — subject only for Email (400 otherwise); a blank subject keeps the current one. */
export interface UpdateTemplateRequest {
  subject: string | null;
  body: string;
}

export interface TemplateListQuery {
  pageNumber?: number;
  pageSize?: number;
  notificationType?: string;
  channel?: TemplateChannel;
  locale?: TemplateLocale;
  includeHistory?: boolean;
}

/** `DeliverySummaryResponse` — counts only, never recipients or content. */
export interface DeliverySummaryResponse {
  fromUtc: string;
  toUtc: string;
  channels: { channel: NotificationChannel; provider: string; statuses: { status: DeliveryStatus; count: number }[] }[];
}

export interface DeliverySummaryQuery {
  from?: string;
  to?: string;
}

// ---------------------------------------------------------------- outbox

export type OutboxMessageStatus = 'Pending' | 'Processing' | 'Processed' | 'DeadLettered';
export const OUTBOX_STATUSES: readonly OutboxMessageStatus[] = ['DeadLettered', 'Pending', 'Processing', 'Processed'];
/** `AdminOutboxEndpoints.MaxTake`; the server default is 50. */
export const OUTBOX_TAKE_OPTIONS: readonly number[] = [50, 100, 200];

export const outboxStatusTone: Record<OutboxMessageStatus, StatusTone> = {
  Pending: 'info',
  Processing: 'info',
  Processed: 'success',
  DeadLettered: 'error',
};

/** `OutboxMessageSummary` (SharedKernel) — no payload. */
export interface OutboxMessageSummary {
  module: string;
  id: string;
  eventType: string;
  status: OutboxMessageStatus;
  attempts: number;
  occurredAtUtc: string;
  nextAttemptAtUtc: string;
  processedAtUtc: string | null;
  deadLetteredAtUtc: string | null;
  lastError: string | null;
}

export interface OutboxModuleCounts {
  module: string;
  pending: number;
  processing: number;
  deadLettered: number;
}

/** `OutboxOverviewResponse` — counts per module plus the newest `take` messages of the chosen status, all modules merged. */
export interface OutboxOverviewResponse {
  modules: OutboxModuleCounts[];
  messages: OutboxMessageSummary[];
}

export interface OutboxQuery {
  status: OutboxMessageStatus;
  take: number;
}

// ---------------------------------------------------------------- keys + calls

export const adminOpsKeys = {
  legal: ['admin', 'legal'] as const,
  legalDocuments: (filter: LegalDocumentFilter) => ['admin', 'legal', 'documents', filter] as const,
  /**
   * A draft's full text, cached from the create / update responses (the server has no read endpoint for drafts). Kept
   * until sign-out (the query client is cleared then): see `legalDraftAll` + gcTime Infinity in LegalDocumentsPage.
   */
  legalDraftAll: ['admin', 'legal', 'draft'] as const,
  legalDraft: (versionId: string) => ['admin', 'legal', 'draft', versionId] as const,
  templates: ['admin', 'notification-templates'] as const,
  templateList: (query: TemplateListQuery) => ['admin', 'notification-templates', 'list', query] as const,
  deliverySummary: (query: DeliverySummaryQuery) => ['admin', 'notification-deliveries', query] as const,
  outbox: ['admin', 'outbox'] as const,
  outboxOverview: (query: OutboxQuery) => ['admin', 'outbox', query] as const,
} as const;

export const adminOpsApi = {
  /** GET /api/admin/legal/documents — every document with all its versions (no texts). */
  listLegalDocuments(filter: LegalDocumentFilter = {}): Promise<AdminLegalDocument[]> {
    return apiFetch<AdminLegalDocument[]>('/admin/legal/documents', {
      query: { audience: filter.audience, documentType: filter.documentType },
    });
  },

  /** GET /api/legal/documents/{documentId}/versions/{versionNumber} — a published or retired version's texts (public). */
  getIssuedLegalVersion(documentId: string, versionNumber: number): Promise<LegalVersionResponse> {
    return apiFetch<LegalVersionResponse>(`/legal/documents/${documentId}/versions/${versionNumber}`);
  },

  /** POST /api/admin/legal/documents/{documentId}/versions — 201 with the new draft (next version number). */
  createLegalVersion(documentId: string, body: LegalVersionContentRequest): Promise<LegalVersionResponse> {
    return apiFetch<LegalVersionResponse>(`/admin/legal/documents/${documentId}/versions`, { method: 'POST', body });
  },

  /** PUT /api/admin/legal/versions/{versionId} — replaces a draft's titles and texts; 409 LEGAL_VERSION_NOT_DRAFT otherwise. */
  updateLegalVersion(versionId: string, body: LegalVersionContentRequest): Promise<LegalVersionResponse> {
    return apiFetch<LegalVersionResponse>(`/admin/legal/versions/${versionId}`, { method: 'PUT', body });
  },

  /** POST /api/admin/legal/versions/{versionId}/publish — final; retires the previous published version; audited. */
  publishLegalVersion(versionId: string, body: PublishLegalVersionRequest): Promise<LegalVersionResponse> {
    return apiFetch<LegalVersionResponse>(`/admin/legal/versions/${versionId}/publish`, {
      method: 'POST',
      body: { ...body, reason: body.reason.trim() },
    });
  },

  /** GET /api/admin/notifications/templates — active versions only unless includeHistory. */
  listTemplates(query: TemplateListQuery = {}): Promise<PagedResult<NotificationTemplateResponse>> {
    return apiFetch<PagedResult<NotificationTemplateResponse>>('/admin/notifications/templates', {
      query: {
        pageNumber: query.pageNumber ?? 1,
        pageSize: query.pageSize ?? 20,
        notificationType: query.notificationType,
        channel: query.channel,
        locale: query.locale,
        includeHistory: query.includeHistory || undefined,
      },
    });
  },

  /** POST /api/admin/notifications/templates — the first template for a type + channel + language; 409 DUPLICATE_RESOURCE when one is active. */
  createTemplate(body: CreateTemplateRequest): Promise<NotificationTemplateResponse> {
    return apiFetch<NotificationTemplateResponse>('/admin/notifications/templates', {
      method: 'POST',
      body: {
        ...body,
        subject: body.channel === 'Email' ? body.subject?.trim() || null : null,
        body: body.body.trim(),
      },
    });
  },

  /** PUT /api/admin/notifications/templates/{id} — publishes a new version and deactivates the previous one. */
  updateTemplate(templateId: string, channel: TemplateChannel, body: UpdateTemplateRequest): Promise<NotificationTemplateResponse> {
    return apiFetch<NotificationTemplateResponse>(`/admin/notifications/templates/${templateId}`, {
      method: 'PUT',
      body: { subject: channel === 'Email' ? body.subject?.trim() || null : null, body: body.body.trim() },
    });
  },

  /** GET /api/admin/notifications/deliveries/summary — default last 7 days; range at most 366 days. */
  deliverySummary(query: DeliverySummaryQuery = {}): Promise<DeliverySummaryResponse> {
    return apiFetch<DeliverySummaryResponse>('/admin/notifications/deliveries/summary', {
      query: { from: query.from, to: query.to },
    });
  },

  /** GET /api/admin/outbox — counts per module and the newest messages of one status (default DeadLettered). */
  getOutbox(query: OutboxQuery): Promise<OutboxOverviewResponse> {
    return apiFetch<OutboxOverviewResponse>('/admin/outbox', { query: { status: query.status, take: query.take } });
  },

  /** POST /api/admin/outbox/{module}/{messageId}/requeue — dead-lettered messages only (404 OUTBOX_MESSAGE_NOT_FOUND otherwise); audited. */
  requeueOutboxMessage(module: string, messageId: string, reason: string): Promise<{ module: string; messageId: string }> {
    return apiFetch<{ module: string; messageId: string }>(
      `/admin/outbox/${encodeURIComponent(module)}/${messageId}/requeue`,
      { method: 'POST', body: { reason: reason.trim() } },
    );
  },
};

export const LEGAL_ERRORS: Record<string, string> = {
  LEGAL_DOCUMENT_NOT_FOUND: 'platformOps.legal.errors.LEGAL_DOCUMENT_NOT_FOUND',
  LEGAL_VERSION_NOT_DRAFT: 'platformOps.legal.errors.LEGAL_VERSION_NOT_DRAFT',
};

export const TEMPLATE_ERRORS: Record<string, string> = {
  DUPLICATE_RESOURCE: 'platformOps.notifications.errors.DUPLICATE_RESOURCE',
  NOTIFICATION_TEMPLATE_NOT_FOUND: 'platformOps.notifications.errors.NOTIFICATION_TEMPLATE_NOT_FOUND',
  INVALID_DATE_RANGE: 'platformOps.notifications.errors.INVALID_DATE_RANGE',
};

export const OUTBOX_ERRORS: Record<string, string> = {
  OUTBOX_MESSAGE_NOT_FOUND: 'platformOps.outbox.errors.OUTBOX_MESSAGE_NOT_FOUND',
};
