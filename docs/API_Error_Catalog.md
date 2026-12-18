# API Error Catalog

Every error response of the REST API uses one envelope (`ErrorResponse`), whatever the endpoint and whatever the failure:

```json
{
  "success": false,
  "statusCode": 409,
  "code": "INVALID_STATUS_TRANSITION",
  "message": "Cannot check in booking in status 'Cancelled'.",
  "errors": null,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-00"
}
```

- `code` is stable and `UPPER_SNAKE_CASE`. Clients branch on `code`, never on `message`.
- `message` is a concise English text for logs and developers. All user-facing text is localized in the client application.
- `errors` is filled only for request validation failures: a map from the JSON path of the field (camelCase, dotted) to its messages.
- `traceId` identifies the request in the server logs; quote it to support.
- Raw exception, database or payment-gateway text is never returned, in any environment.

The list below is the complete set of codes the API can return. It is the same list the OpenAPI document uses: every operation in `/swagger/v1/swagger.json` lists, per status code, the codes it can return. A test fails the build when a code appears in the source but not here, or the other way around.

## Status codes at a glance

| Status | Meaning | Client action |
|---|---|---|
| 400 | The request is malformed or fails validation | Fix the request; do not retry unchanged |
| 401 | No valid session | Refresh the access token once; if that fails, sign in again |
| 403 | The caller's role, tenant or ownership does not allow this | Do not retry; hide or disable the action |
| 404 | The resource does not exist or is not visible to the caller | Treat as missing |
| 405, 415 | Wrong HTTP method or content type | Fix the client call |
| 409 | The request conflicts with the current state | Reload the resource, then decide; see the code |
| 422 | The request is well formed but cannot be processed as sent (idempotency key misuse) | Fix the key handling |
| 429 | Rate limit or lockout | Wait (`Retry-After` when present) and retry |
| 500 | Unexpected server error | Retry with the same `Idempotency-Key`; quote `traceId` if it persists |
| 503 | A dependency (file storage) is temporarily unavailable | Retry later; the rest of the API keeps working |

Tenant isolation hides other tenants' data: a resource of another tenant answers `404` with the normal "not found" code, never `403`, so identifiers cannot be probed. Role-based refusals answer `403`.

## Codes

### 400 Bad Request

| Code | Status | Meaning |
|---|---|---|
| `BAD_REQUEST` | 400 | The request is malformed or has an invalid parameter. |
| `VALIDATION_ERROR` | 400 | One or more fields failed validation; the errors map lists every field. |
| `INVALID_DATA_FORMAT` | 400 | A field or the body has an invalid format (for example malformed JSON text). |
| `INVALID_AMOUNT` | 400 | A money amount is outside the allowed range. |
| `DEPENDENT_WEIGHT_INVALID` | 400 | A consultation request for a dependent needs the child's current weight in kg (0.3 to 250); the request validator answers VALIDATION_ERROR first, this code guards the record itself. |
| `INVALID_DATE_RANGE` | 400 | A report or filter date range is missing, reversed, or longer than allowed. |
| `INVALID_PATIENT_IDENTITY` | 400 | The patient identity could not be determined from the token. |
| `TENANT_REQUIRED` | 400 | A tenant id is required for this caller. |
| `ROLE_NOT_ELIGIBLE` | 400 | The staff member's role cannot receive this permission. |
| `APPROVAL_CODE_REQUIRED` | 400 | The tenant's refund mode needs an approval code and none was sent. |
| `AMOUNT_MISMATCH` | 400 | The payment amount does not equal the server-side amount of the target. |
| `CURRENCY_MISMATCH` | 400 | The payment currency is not the platform currency. |
| `CONSULTANT_NOT_APPROVED` | 400 | The consultant profile is not approved yet. |
| `CONSULTANT_UNAVAILABLE` | 400 | The consultant is not accepting new consultations. |
| `HERB_NOT_APPROVED` | 400 | A prescribed herb is not approved in the catalog. |
| `INVALID_ATTACHMENT` | 400 | The referenced file is not a usable file of this consultation (wrong consultation, uploader, type, or a rejected file). |
| `FILE_TOO_LARGE` | 400 | The file is larger than the allowed size for its type. |
| `INVALID_FILE_TYPE` | 400 | The file type is not allowed or its extension does not match the declared type. |
| `MEDIA_DURATION_TOO_LONG` | 400 | The video or voice note is longer than allowed. |
| `IDEMPOTENCY_KEY_INVALID` | 400 | The Idempotency-Key is not 8 to 128 letters, digits, '.', '_', ':' or '-'. |
| `BATCH_OPERATION_NOT_SUPPORTED` | 400 | This endpoint cannot run inside a sync batch. |
| `SYNC_CURSOR_INVALID` | 400 | The sync cursor is malformed or belongs to another user, collection or scope. |
| `NURSE_NOT_ELIGIBLE` | 400 | The user is not an active nurse of the booking's tenant. |
| `EXPORT_TOO_LARGE` | 400 | The export has more rows than allowed (Console:MaxExportRows for console exports; Reporting:MaxExportRows, or Reporting:MaxPdfRows for PDF, for report exports, where it is the export's failure code); narrow the filters. |
| `PUSH_TOKEN_INVALID` | 400 | The push token is malformed (too short or contains whitespace). |
| `REPORT_QUERY_INVALID` | 400 | The report query names an unknown or disallowed dimension, measure, filter, sort or comparison, has too many groups, or asks for a drill-down the report does not offer. |
| `REPORT_RECIPIENT_NOT_ALLOWED` | 400 | A schedule recipient is not an active user of the scheduling user's organization, or their role may not run the report. |
| `NATIONAL_ID_INVALID` | 400 | The national id is not a valid 14-digit Egyptian national number (century digit, birth date and governorate), or its embedded birth date differs from the date of birth. |
| `ACTION_TOKEN_INVALID` | 400 | The signed booking link or check-in code is malformed, expired, for another purpose, or no longer usable for its booking. |
| `PHOTO_NOT_SUPPORTED` | 400 | Profile photos are available to tenant staff and patients only. |
| `IDENTITY_DOCUMENT_REQUIRED` | 400 | An adult needs a national id, or a passport number with its nationality; only a child under 18 registered as a dependent may have neither. |
| `DOSE_NOT_SCHEDULED` | 400 | `scheduledForUtc` is missing or does not name a scheduled dose of the medication order (PRN orders take no scheduled time). |
| `WITNESS_REQUIRED` | 400 | A given dose of a high-alert medicine needs `witnessUserId`: another active nurse or doctor of the tenant. |

### 401 Unauthorized

| Code | Status | Meaning |
|---|---|---|
| `SESSION_EXPIRED` | 401 | The access token is missing, expired, or invalid; refresh or sign in again. |
| `SESSION_REVOKED` | 401 | The session was ended (deactivation, role or tenant change, password change); sign in again. |
| `INVALID_CREDENTIALS` | 401 | The email or password is wrong. |
| `DEVICE_KEY_INVALID` | 401 | The device key sent at sign-in matches no registered device. |
| `INVALID_REFRESH_TOKEN` | 401 | The refresh token is invalid, expired, or was already rotated. |
| `DISPLAY_KEY_INVALID` | 401 | The X-Display-Key header matches no active queue display device of an active tenant (missing, wrong, rotated or revoked key, or a workstation key). |
| `TENANT_DEACTIVATED` | 401, 403 | The caller's organization is deactivated. (401 on an existing session, 403 at sign-in.) |

### 403 Forbidden

| Code | Status | Meaning |
|---|---|---|
| `FORBIDDEN` | 403 | The caller's role or ownership does not allow this action. |
| `ACCOUNT_DEACTIVATED` | 403 | The user account is deactivated. |
| `DEVICE_REVOKED` | 403 | The device was revoked by the tenant administrator and can no longer be used or changed. |
| `DEVICE_TENANT_MISMATCH` | 403 | The device belongs to another tenant, or the signing-in user is not tenant staff. |
| `DEVICE_NOT_FOR_SIGN_IN` | 403 | The device key belongs to a queue display, which only reads its branch's queue feed; nobody signs in with it. |
| `DEPENDENT_NOT_LINKED` | 403 | The caller has no open family link to the named dependent (or the link was ended). The same answer whether or not the dependent exists. |
| `SUBSCRIPTION_INACTIVE` | 403 | The tenant's module is read-only (pending, expired after the grace period, suspended or removed); new activity is blocked. |
| `CONSULTANT_SUSPENDED` | 403 | The consultant's own account is suspended by a SuperAdmin; it cannot accept requests, become available or publish slots. Patients never receive this code: a request to a suspended consultant answers `CONSULTANT_UNAVAILABLE`, exactly like an unavailable one. |
| `MODULE_NOT_ENABLED` | 403 | The caller's tenant (or the target's tenant, for patient actions) never subscribed to this module. |
| `REFUND_APPROVAL_NOT_PERMITTED` | 403 | The tenant's refund approval mode does not let this role approve the refund. |
| `APPROVAL_CODE_LOCKED` | 403 | The approval code is locked after too many failed attempts. |
| `INVALID_APPROVAL_CODE` | 403 | The approval code is invalid, expired, already used, or not issued for this refund (gateway payment, desk booking refund or deposit refund). |
| `CONSULTANT_NOT_VERIFIED` | 403 | Only verified consultants can do this. |
| `RECEPTION_PERMISSION_DENIED` | 403 | The tenant does not allow reception to reschedule or swap bookings. |
| `LEGAL_ACCEPTANCE_REQUIRED` | 403 | New activity is blocked until the caller accepts the required legal versions listed in errors.documentVersionIds. |
| `CONSENT_REQUIRED` | 403 | New activity is blocked until the patient grants the required consent; errors.documentVersionIds lists the consent texts. |
| `STORAGE_LINK_INVALID` | 403 | The signed storage link is invalid, expired, or used with another method or content type (development storage). |

### 404, 405 and 415

| Code | Status | Meaning |
|---|---|---|
| `RESOURCE_NOT_FOUND` | 404 | The route or resource does not exist or is not visible to the caller. |
| `API_VERSION_UNSUPPORTED` | 404 | The /api/vN prefix names a version this server does not serve. |
| `NOTIFICATION_NOT_FOUND` | 404 | The notification does not exist or belongs to another user. |
| `OUTBOX_MESSAGE_NOT_FOUND` | 404 | No dead-lettered message with this id exists in that module. |
| `TENANT_NOT_FOUND` | 404 | The tenant does not exist. |
| `HISTORY_ACCESS_NOT_FOUND` | 404 | The patient has no active history-access approval for this tenant. |
| `USER_NOT_FOUND` | 404 | The user does not exist or is outside the caller's tenant. |
| `PAYMENT_NOT_FOUND` | 404 | The payment does not exist or is outside the caller's scope. |
| `PATIENT_NOT_FOUND` | 404 | The patient profile does not exist. |
| `CLINICAL_SUMMARY_NOT_FOUND` | 404 | The patient has no clinical summary. |
| `CONSULTATION_NOT_FOUND` | 404 | The consultation does not exist or the caller is not a participant. |
| `CONSULTANT_NOT_FOUND` | 404 | The consultant profile does not exist. |
| `CHAT_ROOM_NOT_FOUND` | 404 | The consultation has no chat room. |
| `HERB_NOT_FOUND` | 404 | The herb does not exist in the catalog. |
| `HOSPITAL_NOT_FOUND` | 404 | The hospital center does not exist or belongs to another tenant. |
| `DEPARTMENT_NOT_FOUND` | 404 | The department does not exist in that center. |
| `DOCTOR_NOT_FOUND` | 404 | The doctor does not exist in the center's tenant. |
| `SLOT_NOT_FOUND` | 404 | The slot does not exist or is outside the caller's scope. |
| `BOOKING_NOT_FOUND` | 404 | The booking does not exist or is outside the caller's scope. |
| `VISIT_NOT_FOUND` | 404 | The clinical visit does not exist or is not visible to the caller. |
| `FILE_NOT_FOUND` | 404 | The file does not exist in this consultation or document space. |
| `DOCUMENT_NOT_FOUND` | 404 | The document does not exist among the caller's own documents. |
| `LEGAL_DOCUMENT_NOT_FOUND` | 404 | The legal document or version does not exist, is a draft, or is not for the caller's audience. |
| `CONSENT_NOT_FOUND` | 404 | The patient has no active consent of this type. |
| `CARE_ASSIGNMENT_NOT_FOUND` | 404 | The care team assignment does not exist on this booking or was already removed. |
| `PLAN_NOT_FOUND` | 404 | The tenant plan does not exist. |
| `SUBSCRIPTION_PAYMENT_NOT_FOUND` | 404 | The subscription payment does not exist for this tenant. |
| `MODULE_NOT_SUBSCRIBED` | 404 | The tenant's subscription has no such module. |
| `SUBSCRIBER_NOT_FOUND` | 404 | No tenant, consultant or pharmacy subscriber with this type and id exists. |
| `CONTACT_NOT_FOUND` | 404 | The business contact does not exist for this tenant. |
| `PAYOUT_NOT_FOUND` | 404 | The consultant payout does not exist. |
| `STATEMENT_NOT_FOUND` | 404 | The weekly statement does not exist among the caller's own statements. |
| `PAYOUT_ACCOUNT_NOT_FOUND` | 404 | The consultant has not set a payout account yet. |
| `DEVICE_NOT_FOUND` | 404 | The device does not exist in the caller's tenant. |
| `BRANCH_NOT_FOUND` | 404 | The branch does not exist, is inactive, or belongs to another tenant. |
| `SESSION_NOT_FOUND` | 404 | The session does not exist among the caller's own sessions (or the staff member's, for a TenantAdmin). |
| `PUSH_TOKEN_NOT_FOUND` | 404 | The push token does not exist among the caller's own tokens. |
| `NOTIFICATION_TEMPLATE_NOT_FOUND` | 404 | The notification template does not exist. |
| `REPORT_NOT_FOUND` | 404 | No report with this key exists in the catalog. |
| `SAVED_REPORT_NOT_FOUND` | 404 | The saved report does not exist, or it is neither the caller's own nor shared with the caller's role. |
| `REPORT_EXPORT_NOT_FOUND` | 404 | The export does not exist among the caller's own exports. |
| `REPORT_SCHEDULE_NOT_FOUND` | 404 | The report schedule does not exist among the caller's own schedules. |
| `PATIENT_MERGE_NOT_FOUND` | 404 | The patient merge does not exist in the caller's tenant or was already undone. |
| `CASH_DRAWER_SHIFT_NOT_FOUND` | 404 | The cash drawer shift does not exist in the caller's tenant (or is another cashier's, for Reception). |
| `SCHEDULE_BLOCK_NOT_FOUND` | 404 | The vacation or holiday block does not exist in the caller's tenant. |
| `WAITLIST_ENTRY_NOT_FOUND` | 404 | The waitlist entry does not exist among the caller's own entries. |
| `DEPENDENT_LINK_NOT_FOUND` | 404 | No open family link exists between this guardian and dependent. |
| `PRICE_LIST_NOT_FOUND` | 404 | The price list does not exist in the caller's tenant. |
| `BILLABLE_SERVICE_NOT_FOUND` | 404 | The billable service does not exist in the caller's tenant's catalog. |
| `PAYER_NOT_FOUND` | 404 | The payer does not exist in the caller's tenant or is inactive. |
| `ENCOUNTER_NOT_FOUND` | 404 | No charge item or deposit of this encounter exists for the caller (the caller's tenant, or the patient's own outpatient visits; inpatient bills are never shown in the app). |
| `ROOM_TYPE_NOT_FOUND` | 404 | The room type does not exist in the caller's tenant. |
| `WARD_NOT_FOUND` | 404 | The ward does not exist in the caller's tenant. |
| `ROOM_NOT_FOUND` | 404 | The room does not exist in the caller's tenant. |
| `BED_NOT_FOUND` | 404 | The bed does not exist in the caller's tenant. |
| `ADMISSION_REQUEST_NOT_FOUND` | 404 | The admission request does not exist in the caller's tenant. |
| `ADMISSION_NOT_FOUND` | 404 | The admission does not exist in the caller's tenant. |
| `CARE_TEAM_MEMBER_NOT_FOUND` | 404 | The care team member does not exist on this admission or was already removed. |
| `DISCHARGE_SUMMARY_NOT_FOUND` | 404 | The admission has no discharge summary yet. |
| `CLINICAL_RECORD_NOT_FOUND` | 404 | The clinical record named by `correctsRecordId` does not exist on this admission (or on this medication order). |
| `EARLY_WARNING_ALERT_NOT_FOUND` | 404 | The early warning alert does not exist on this admission. |
| `MEDICATION_ORDER_NOT_FOUND` | 404 | The medication order does not exist on this admission. |
| `SAFETY_FLAG_NOT_FOUND` | 404 | The medication safety flag does not exist on this admission. |
| `HANDOVER_NOT_FOUND` | 404 | The shift handover does not exist in the caller's tenant. |
| `WARD_TASK_NOT_FOUND` | 404 | The task does not exist on this admission. |
| `DEPOSIT_NOT_FOUND` | 404 | The deposit does not exist in the caller's tenant. || `PRICE_NOT_SET` | 404, 409 | No price applies: no default price list of the tenant (payer or self-pay, branch or tenant-wide) has a current item for the service. 404 for `GET /api/v1/billing/price-quote`; 409 when a slot is created without `consultationFee`. |
| `METHOD_NOT_ALLOWED` | 405 | The HTTP method is not allowed for this route. |
| `UNSUPPORTED_MEDIA_TYPE` | 415 | The request content type is not supported; send application/json. |

### 409 Conflict

A 409 means the request was understood but the resource is in a state that does not allow it. Reload the resource and decide again; do not blindly resend. Exceptions: `CONCURRENCY_CONFLICT` and `IDEMPOTENCY_KEY_IN_PROGRESS` are safe to retry after reloading or a short wait.

| Code | Status | Meaning |
|---|---|---|
| `CONFLICT` | 409 | The request conflicts with the current state of the resource. |
| `CONCURRENCY_CONFLICT` | 409 | Another request changed the resource first; reload and retry. |
| `DUPLICATE_RESOURCE` | 409 | A resource with the same unique value or client-generated id already exists. |
| `EMAIL_ALREADY_EXISTS` | 409 | The email is already registered on the platform. |
| `PHONE_ALREADY_EXISTS` | 409 | The phone number is already registered. |
| `NATIONAL_ID_ALREADY_EXISTS` | 409 | The national id is already registered. |
| `PASSPORT_ALREADY_EXISTS` | 409 | The passport number is already registered for this nationality (with another date of birth, or merged away). |
| `LICENSE_ALREADY_EXISTS` | 409 | The syndicate license number is already registered. |
| `TENANT_NOT_PROVISIONABLE` | 409 | Only hospital and clinic tenants are provisioned with a center. |
| `CANNOT_DEACTIVATE_SELF` | 409 | A SuperAdmin cannot deactivate their own account. |
| `LAST_SUPERADMIN_PROTECTED` | 409 | The last active SuperAdmin cannot be deactivated. |
| `APPROVAL_CODE_NOT_ENABLED` | 409 | Approval codes apply only when the tenant's refund mode is ReceptionWithApprovalCode. |
| `INVALID_PAYMENT_STATE` | 409 | The payment status does not allow this operation. |
| `PAYMENT_ALREADY_REFUNDED` | 409 | The payment is already refunded or being refunded. |
| `REFUND_GATEWAY_FAILED` | 409 | The gateway refused or could not complete the refund; nothing was refunded. |
| `PAYMENT_ALREADY_EXISTS` | 409 | A payment for this target already exists. |
| `PAYMENT_GATEWAY_FAILED` | 409 | The gateway declined the charge; no charge was recorded. |
| `PAYMENT_REQUIRES_MANUAL_REVIEW` | 409 | The charge or refund outcome is uncertain, or the refund completed after the payment left its refund claim; the payment is in manual review. |
| `PAYMENT_IN_PROGRESS` | 409 | The booking's card charge is still running; it cannot be cancelled until the charge finishes. |
| `PAYMENT_TRANSACTION_ID_MISSING` | 409 | The payment has no gateway transaction id; record the reconciled id before refunding. |
| `PAYMENT_TRANSACTION_ID_ALREADY_SET` | 409 | The payment already has a gateway transaction id. |
| `FEE_APPROVAL_REQUIRED` | 409 | The patient must approve the consultant's changed fee before paying. |
| `INVALID_STATUS_TRANSITION` | 409 | The resource status does not allow this action. |
| `CONSULTATION_EXPIRED` | 409 | The consultation request expired. |
| `SLOT_UNAVAILABLE` | 409 | The slot is no longer available. |
| `SLOT_OVERLAP` | 409 | The slots overlap existing slots or walk-in bookings. |
| `ONLINE_PAID_SLOT_PROTECTED` | 409 | A confirmed and paid online booking cannot be displaced. |
| `HOLD_LIMIT_REACHED` | 409 | The patient reached the limit of one slot per doctor per day and three in total (holds and upcoming bookings). |
| `NO_SHOW_TOO_EARLY` | 409 | A no-show can be marked only 10 minutes or more after the scheduled start. |
| `ALREADY_CANCELLED` | 409 | The booking is already cancelled. |
| `CANNOT_CANCEL_COMPLETED` | 409 | A completed booking cannot be cancelled. |
| `DOCTOR_MISMATCH` | 409 | Reschedule and swap work only between slots of the same doctor. |
| `CHAT_CLOSED` | 409 | Chat and attachments are open only while the paid consultation is in progress. |
| `VIDEO_CALL_NOT_ACTIVE` | 409 | No video call is in progress for this consultation, so no video token is issued. |
| `RECEIPT_NOT_AVAILABLE` | 409 | The booking has no completed payment, so no receipt exists. |
| `IDEMPOTENCY_KEY_IN_PROGRESS` | 409 | A request with this Idempotency-Key is still running; retry shortly. |
| `ATTACHMENT_QUOTA_EXCEEDED` | 409 | The consultation reached its attachment storage limit. |
| `STORAGE_QUOTA_EXCEEDED` | 409 | The tenant, consultant or patient storage limit is reached. |
| `UPLOAD_NOT_RECEIVED` | 409 | Confirm was called before the file reached storage; upload with the signed link, then confirm. |
| `UPLOAD_EXPIRED` | 409 | The upload was not confirmed in time; request a new upload link. |
| `LEGAL_VERSION_OUTDATED` | 409 | The legal version is neither the one in force nor the upcoming one; reload the documents and accept the current version. |
| `LEGAL_VERSION_NOT_DRAFT` | 409 | Only a draft legal version can be edited or published. |
| `LEGAL_PLACEHOLDER_NOT_PUBLISHABLE` | 409 | The version still holds the seeded placeholder text; outside Development only lawyer-drafted text can be published. Edit the draft first. |
| `ATTACHMENT_NOT_READY` | 409 | The file is still being checked by the media worker, or it was rejected. |
| `MODULE_DEPENDENCY_MISSING` | 409 | A module needs another module (for example Inpatient needs HospitalBookings) that is neither active through the covered period nor paid in the same payment. |
| `MODULE_NOT_AVAILABLE` | 409 | The module is not sold to this type of tenant. |
| `MODULE_PRICE_NOT_SET` | 409 | No current price exists for this module and billing period; set one first. |
| `PAYMENT_ALREADY_VOIDED` | 409 | The subscription payment is already voided. |
| `COMMISSION_RATE_NOT_SET` | 409 | The consultant has no commission rate yet, so the consultation cannot be paid through the app; a SuperAdmin sets one first. |
| `PAYOUT_NOT_RESOLVABLE` | 409 | Only a payout in RequiresManualReview can be resolved. |
| `BRANCH_SWITCH_NOT_ALLOWED` | 409 | A registered device is fixed to its branch; the TenantAdmin moves the device instead. |
| `REPORT_EXPORT_NOT_READY` | 409 | The export is queued, running, failed or expired, so no download link exists. |
| `POSSIBLE_DUPLICATE_PATIENT` | 409 | A patient of this tenant has the same name and date of birth; `errors.candidatePatientIds` lists them. Search them first, or resend with `confirmNotDuplicate`. |
| `PATIENT_MERGE_NOT_ALLOWED` | 409 | Only a desk-registered patient without an app account, registered by the caller's tenant and known to no other tenant, can be merged into another patient of the tenant. |
| `PATIENT_ALREADY_MERGED` | 409 | The patient was already merged into another patient. |
| `PATIENT_MERGED` | 409 | The patient record was merged into another record; new bookings use the surviving record. |
| `GUARDIANSHIP_NOT_ELIGIBLE` | 409 | The family link is not allowed: the guardian is under 18, a Parent link names an adult, a child added in the app is 18 or older, the dependent is the guardian, or the dependent is already the guardian's guardian. |
| `DEPENDENT_ALREADY_LINKED` | 409 | The dependent already has an open link to this guardian. |
| `DEPENDENT_REQUIRES_DESK_VISIT` | 409 | The child a guardian adds in the app may already be registered (same identity document, or same name and date of birth); the guardian links the child at a front desk instead. The other record is never named. |
| `SLOT_BLOCKED` | 409 | The time overlaps the doctor's vacation or a holiday of the branch or tenant. |
| `SLOT_OUTSIDE_WORKING_HOURS` | 409 | The time is outside the doctor's working hours at this branch. |
| `CASH_DRAWER_SHIFT_ALREADY_OPEN` | 409 | The cashier already has an open cash drawer shift at this branch; close it first. |
| `CASH_DRAWER_SHIFT_CLOSED` | 409 | The cash drawer shift is already closed. |
| `WAITLIST_ALREADY_JOINED` | 409 | The patient is already waiting for this doctor, branch and day. |
| `FOLLOW_UP_NOT_ELIGIBLE` | 409 | No completed visit with this doctor inside the doctor's free follow-up window, or its free follow-up was already used. |
| `FEEDBACK_ALREADY_SUBMITTED` | 409 | Feedback for this visit was already submitted. |
| `FEEDBACK_NOT_ALLOWED` | 409 | Feedback is accepted only for the patient's own completed visit, within 30 days. |
| `PRICE_LIST_IN_USE` | 409 | The default price list of its scope cannot be archived; make another list the default first. |
| `CHECK_IN_NOT_AVAILABLE` | 409 | Self check-in opens 2 hours before the start of a confirmed booking and closes at its end. |
| `BED_NOT_AVAILABLE` | 409 | The bed is not free for this admission or transfer (occupied, reserved for another request, being cleaned, out of service, inactive, or in another branch), or another admission took it first. |
| `BED_IN_USE` | 409 | The bed is occupied, reserved or being cleaned, so it cannot be deactivated. |
| `ADMISSION_SOURCE_INVALID` | 409 | The outpatient booking cannot be the source of an admission: another patient, not checked in, or its visit was completed more than `Inpatient:AdmissionFromVisitHours` ago. |
| `PATIENT_ALREADY_ADMITTED` | 409 | The patient already has an open admission at this tenant. |
| `WARD_GENDER_MISMATCH` | 409 | The ward admits only the other gender; resend with `overrideGenderPolicy` and a reason (audited). |
| `TRANSFER_NOT_ALLOWED` | 409 | A transfer stays within the admission's branch; a move to another branch is a discharge and a new admission. |
| `ADMISSION_CANCEL_NOT_ALLOWED` | 409 | An admission is cancelled as made in error only while Admitted, within `Inpatient:AdmissionCancelWindowHours`, and before a discharge summary exists. |
| `ELECTIVE_DEPOSIT_REQUIRED` | 409 | The tenant turned on `requireElectiveDeposit` and the room type has an `electiveDepositAmount`: an Elective admission needs `initialDeposit` of at least that amount (named in the message), recorded by TenantAdmin or Reception. Emergency admissions never need one. |
| `DEPOSIT_REFUND_NOT_ALLOWED` | 409 | Deposits are refunded only after the admission is discharged or cancelled. |
| `DEPOSIT_REFUND_EXCEEDS_BALANCE` | 409 | The refund is larger than the admission's deposits minus earlier refunds. |
| `DEPOSIT_REFUND_UNPAID_CHARGES` | 409 | The refund would leave unpaid on-account charges on the running bill; the TenantAdmin may override with a reason. |
| `ADMISSION_NOT_OPEN` | 409 | The admission is discharged or cancelled; new clinical records need an open admission (corrections stay allowed while the chart is readable). |
| `ALERT_ALREADY_ACKNOWLEDGED` | 409 | The early warning alert was already acknowledged. |
| `MEDICATION_ORDER_NOT_ACTIVE` | 409 | The PRN order is discontinued; an online administration needs an active order. |
| `DOSE_ALREADY_GIVEN` | 409 | The scheduled dose is already recorded as given; resend with `acknowledgeDuplicate` and `duplicateReason` only if a second dose was intended. Offline records (`recordedOffline`) are never refused: they are stored as possible duplicates and flagged for review. |
| `PRN_INTERVAL_NOT_REACHED` | 409 | The PRN order's minimum interval has not passed since the last given dose; resend with `acknowledgeDuplicate` and `duplicateReason` to record it anyway. |
| `PRN_MAX_DOSES_REACHED` | 409 | The PRN order's maximum doses in 24 hours is reached; resend with `acknowledgeDuplicate` and `duplicateReason` to record it anyway. |
| `SAFETY_FLAG_ALREADY_REVIEWED` | 409 | The medication safety flag was already reviewed. |
| `HANDOVER_ALREADY_ACKNOWLEDGED` | 409 | The shift handover was already acknowledged by the receiving nurse. |

### 422, 429, 500 and 503

| Code | Status | Meaning |
|---|---|---|
| `IDEMPOTENCY_KEY_REUSED` | 422 | The Idempotency-Key was already used with a different request. |
| `TOO_MANY_REQUESTS` | 429 | Rate limit reached; wait and retry. |
| `LOGIN_LOCKED` | 429 | Too many failed sign-ins for this account; try again later. |
| `UPLOAD_RATE_LIMITED` | 429 | Too many upload requests for this user or tenant in the last minute; wait for Retry-After. |
| `TENANT_RATE_LIMITED` | 429 | The organization reached its API request rate for the last minute; wait for Retry-After. |
| `INTERNAL_ERROR` | 500 | Unexpected server error; quote the traceId to support. |
| `STORAGE_UNAVAILABLE` | 503 | File storage is temporarily unavailable; text chat and everything else keep working, retry the file later. |
| `PAYMENTS_UNAVAILABLE` | 503 | No payment gateway is configured in this environment, so charges and refunds are unavailable. |

### File rejection codes

A file that passed the upload checks can still be refused by the media worker after it inspected the real bytes. These are not HTTP errors: the file's `status` becomes `Rejected` and its `rejectionCode` is one of `INVALID_FILE_TYPE` (the content does not match the declared type), `FILE_TOO_LARGE`, `MEDIA_DURATION_TOO_LONG`, `MALWARE_DETECTED`, `MEDIA_UNREADABLE` (the file could not be decoded) or `UPLOAD_NOT_RECEIVED`. A file whose processing kept failing for technical reasons ends as `Failed` with no rejection code.

## Idempotency and offline batches

- A retry with the same `Idempotency-Key` and body returns the stored response with the header `Idempotent-Replayed: true`. 5xx responses are not stored, so a retry runs again.
- `POST /api/v1/sync/batch` returns HTTP 200 with one result per operation. A result carries the HTTP status the operation produced and the same `code` as above:

| Result status | Operation HTTP status | Meaning |
|---|---|---|
| `Applied` | 2xx | The change was applied. |
| `Duplicate` | 2xx | The key was seen before; the stored response is returned and nothing changed. |
| `Conflict` | 409 | The server state no longer allows the change; resolve it in the client. |
| `Rejected` | other 4xx | The change is invalid or not permitted; do not resend unchanged. |
| `Failed` | 5xx, 408, 429 | Temporary failure; resend the operation with the same key. |

## SignalR errors

Hub methods do not use `ErrorResponse`. A refused invocation fails with a `HubException` whose message is one of the texts documented per method in [SignalR_Contract.md](SignalR_Contract.md). A connection whose session is revoked is closed by the server. The negotiate request is a normal HTTP request and answers with the 401 codes above.

## Maintaining this list

A new error code is added in three places in the same change: `ErrorCatalog` in `Erp.SharedKernel/Responses/ErrorCatalog.cs`, this file (same table, same status), and the endpoint's `.WithErrorCodes(...)` so the OpenAPI document lists it.
