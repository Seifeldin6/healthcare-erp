# Healthcare ERP - Domain Classes

Aggregates own their invariants and state transitions; endpoints never set a status field directly. Tables and columns are in [ERD.md](ERD.md); behavior is in [Architecture.md](Architecture.md). Each module has its own `DbContext`; modules talk through `Erp.SharedKernel` contracts and integration events only.

Contents: [Enums](#enums), [Core](#core-identity-billing-and-consultant-money), [Files, legal and consent](#core-files-legal-documents-and-consent), [Shared infrastructure](#shared-infrastructure), [Consultations](#consultations), [HospitalBookings](#hospitalbookings), [Devices, sessions and notifications](#core-devices-sessions-and-notification-channels), [Reporting](#reporting-engine), [Patient registry and front desk](#patient-registry-front-desk-and-patient-experience), [Identity documents and family links](#identity-documents-and-family-links), [Accounting](#accounting), [Inpatient](#inpatient), [Integration events](#integration-events), [Planned, not built](#planned-not-built-pharmacy-marketplace).

## Enums

Every enum used by the data model, listed once. The ERD points here instead of repeating values. Enums are stored as text.

### Core and shared kernel

| Enum | Values |
|---|---|
| `TenantType` | `Hospital`, `Clinic`, `Pharmacy` |
| `UserRole` | `SuperAdmin`, `TenantAdmin`, `Doctor`, `Pharmacist`, `Consultant`, `Nurse`, `Reception`, `Patient` |
| `RefundApprovalMode` | `AdminOnly`, `ReceptionAllowed`, `ReceptionWithApprovalCode` |
| `Gender` | `Male`, `Female` |
| `BloodType` | `APositive`, `ANegative`, `BPositive`, `BNegative`, `ABPositive`, `ABNegative`, `OPositive`, `ONegative`, `Unknown` |
| `PaymentStatus` | `Pending`, `Paid`, `Completed`, `Failed`, `RefundPending`, `Refunding`, `Refunded`, `RequiresManualReview` |
| `GuardianRelationship` | `Parent`, `LegalGuardian` |
| `ConsentType` (SharedKernel) | `HealthDataProcessing`, `HistorySharing`, `Telemedicine` |
| `ConsentMethod` | `PatientApp`, `StaffRecordedSigned`, `GuardianApp` |
| `LegalDocumentType` | `TermsOfUse`, `PrivacyPolicy`, `CookiePolicy`, `HealthDataConsent`, `HistorySharingConsent`, `TelemedicineConsent`, `CancellationRefundPolicy`, `PharmacyOrderingTerms`, `TenantSubscriptionAgreement`, `ConsultantAgreement`, `PharmacyPartnerAgreement`, `AcceptableUsePolicy` |
| `LegalAudience` | `Patient`, `Tenant`, `Staff`, `Consultant`, `Pharmacy`, `Website` (public texts nobody accepts) |
| `LegalVersionStatus` | `Draft`, `Published`, `Retired` |
| `AcceptanceChannel` | `PatientApp`, `WebPortal`, `StaffDesk` |
| `PatientDocumentSource` | `Upload`, `ConsultationChat` |
| `DeviceStatus` | `Active`, `Revoked` |
| `DeviceKind` | `Workstation`, `QueueDisplay` |
| `BranchSource` | `RegisteredDevice`, `UserSelected`, `None` |
| `SessionEndReason` | `SignOut`, `BranchSwitched`, `RemoteSignOut`, `DeviceRevoked`, `UserRevoked`, `Expired` |
| `NotificationChannel` | `InApp`, `Push`, `Sms`, `Email`, `WhatsApp` |
| `DeliveryStatus` | `Queued`, `Sending`, `Sent`, `Failed`, `Skipped` |
| `PushPlatform` | `Android`, `iOS`, `Web` |
| `NotificationCategories` (text, preferences) | `Security`, `PaymentIssues`, `Payments`, `Bookings`, `Consultations`, `Subscription`, `Legal`, `Account`, `General` |

### Platform billing and consultant money

| Enum | Values |
|---|---|
| `BillingPeriod` | `Monthly`, `Yearly` |
| `SubscriptionModuleState` | `Pending`, `Active`, `PastDue`, `Expired`, `Suspended`, `Removed` |
| `SubscriptionPaymentMethod` | `Cash`, `BankTransfer`, `Cheque`, `Other` |
| `SubscriptionPaymentStatus` | `Recorded`, `Voided` |
| `ModuleAccess` (SharedKernel) | `NotEnabled`, `ReadOnly`, `Enabled` |
| `SubscriberType` | `Tenant`, `Consultant`, `Pharmacy` |
| `SubscriptionPlan` | `Basic`, `Pro`, `Enterprise` (request field and seeded plan codes only) |
| `SubscriptionStatus` (SharedKernel) | `Pending`, `Active`, `Suspended`, `Expired` (deprecated adapters and computed tenant summary only) |
| `TabularFormat` (SharedKernel) | `Csv`, `Xlsx` |
| `ConsultantAccountStatus` (SharedKernel) | `Active`, `Suspended` |
| `LedgerEntryType` | `Earning`, `Commission`, `RefundReversal`, `CommissionReversal`, `Payout`, `PayoutReturned`, `Adjustment` |
| `LedgerEntryState` | `Pending`, `Available` |
| `PayoutStatus` | `Pending`, `Processing`, `Paid`, `Failed`, `RequiresManualReview` |
| `PayoutMethod` | `BankAccount`, `MobileWallet` |
| `PayoutOutcome` (SharedKernel) | `Paid`, `Declined` |

### Files, messaging and sync (SharedKernel)

| Enum | Values |
|---|---|
| `MediaKind` | `Image`, `Video`, `Pdf`, `VoiceNote` |
| `MediaFileStatus` | `PendingUpload`, `Queued`, `Processing`, `Ready`, `Rejected`, `Failed`, `Expired`, `Purged` |
| `StoragePartitionKind` | `Tenant`, `Consultant`, `Patient` |
| `MediaRejectionCodes` (text) | `INVALID_FILE_TYPE`, `FILE_TOO_LARGE`, `MEDIA_DURATION_TOO_LONG`, `MALWARE_DETECTED`, `MEDIA_UNREADABLE`, `UPLOAD_NOT_RECEIVED` |
| `OutboxMessageStatus` | `Pending`, `Processing`, `Processed`, `DeadLettered` |
| `IdempotencyRecordStatus` | `InProgress`, `Completed` |
| `IdempotencyClaimOutcome` | `Claimed`, `Replay`, `InProgress`, `KeyReused` |
| `SyncOperation` | `Upsert`, `Delete` |
| `SyncBatchOperationStatus` | `Applied`, `Duplicate`, `Conflict`, `Rejected`, `Failed` |

### Reporting

| Enum | Values |
|---|---|
| `ReportScope` | `Tenant`, `DoctorSelf`, `Platform` |
| `ReportPrivacyClass` | `Operational`, `Financial`, `ClinicalAggregate`, `Research` |
| `ReportPeriodAlignment` | `None`, `Day`, `Month` |
| `ReportCompareTo` | `PreviousPeriod`, `SamePeriodLastYear` |
| `RelativePeriod` | `Today`, `Yesterday`, `Last7Days`, `Last30Days`, `ThisWeek`, `LastWeek`, `ThisMonth`, `LastMonth`, `ThisYear` |
| `ReportValueKind` | `Count`, `Money`, `Percent`, `Minutes`, `Hours`, `Bytes` |
| `ReportFilterType` | `Guid`, `Text`, `Choice` |
| `ReportExportStatus` | `Queued`, `Running`, `Ready`, `Failed`, `Expired` |
| `ReportFormat` | `Csv`, `Xlsx`, `Pdf` |
| `ReportFrequency` | `Daily`, `Weekly`, `Monthly` |

### Consultations

| Enum | Values |
|---|---|
| `ConsultationSpecialization` | `GeneralMedicine`, `Nutrition`, `Orthopedics`, `Cardiology`, `Pulmonology`, `Dermatology`, `Pediatrics`, `InternalMedicine`, `Neurology`, `Psychiatry`, `Gynecology`, `Ophthalmology`, `ENT`, `Urology`, `ClinicalPharmacy`, `HerbalAndComplementaryMedicine`, `HerbalMedicine`, `GeneralPractice` |
| `VerificationStatus` | `PendingReview`, `Approved`, `Rejected`, `Suspended` |
| `SlotStatus` | `Available`, `Held`, `Booked` |
| `ConsultationStatus` | `Pending`, `PendingApproval`, `Rejected`, `Expired`, `AcceptedAwaitingPayment`, `AwaitingFeeApproval`, `Confirmed`, `ActiveChat`, `InVideoCall`, `Completed`, `Cancelled` |
| `ChatSenderRole` | `Patient`, `Pharmacist`, `Consultant`, `Doctor`, `System` |
| `ChatMessageType` | `Text`, `Image`, `File`, `SystemNotice`, `Video`, `VoiceNote` |
| `VideoProviderType` | `Jitsi`, `Agora`, `CustomWebRtc` |
| `VideoSessionStatus` | `Ringing`, `Active`, `Ended`, `Missed` |
| `PrescriptionItemType` | `Herb`, `Medication` |

### HospitalBookings

| Enum | Values |
|---|---|
| `HospitalCenterType` | `Hospital`, `MedicalCenter`, `Clinic` |
| `HospitalSlotStatus` | `Available`, `Held`, `Booked` |
| `BookingType` | `Online`, `WalkIn` |
| `BookingPriority` | `Normal`, `Urgent`, `Emergency` |
| `BookingStatus` | `PendingPayment`, `Confirmed`, `CheckedIn`, `Completed`, `Cancelled`, `NoShow` |
| `BookingPaymentMethod` | `OnlineGateway`, `Cash`, `Card`, `POS`, `FreeFollowUp` |
| `BookingPaymentStatus` | `Paid`, `Pending`, `RefundPending`, `Refunded`, `RefundedAtDesk` |
| `BookingHistoryAction` | `Created`, `Rescheduled`, `Swapped`, `CheckedIn`, `Completed`, `Cancelled`, `NoShow`, `PaymentConfirmed`, `DeskRefunded`, `CareTeamAssigned`, `CareTeamUnassigned`, `CalledIn`, `AttendanceConfirmed`, `PatientMerged`, `PatientMergeUndone`, `WaitlistOffered` |
| `CashDrawerShiftStatus` | `Open`, `Closed` |
| `ScheduleBlockKind` | `Vacation`, `Holiday` |
| `WaitlistStatus` | `Waiting`, `Offered`, `Booked`, `Expired`, `Cancelled` |

### Accounting (`Erp.Modules.Accounting` and SharedKernel constants)

| Enum | Values |
|---|---|
| `PriceListKind` | `SelfPay`, `Payer` |
| `PriceListStatus` | `Active`, `Archived` |
| `PayerType` | `Insurance`, `Corporate`, `Government` |
| `BillingUnit` | `PerVisit`, `PerDay`, `PerProcedure`, `PerUnit`, `PerDose` |
| `ChargeItemStatus` | `Active`, `Voided` |
| `AccountEntryType` | `Deposit`, `DepositRefund` |
| `ChargeableServiceTypes` (`ServiceType`) | `OutpatientExamination`, `InpatientAdmissionFee`, `InpatientStay`, `InpatientProcedure`, `InpatientMedication`, `Consumable` (procedure and medicine names are clinical: desk views show subtotals only) |
| `ChargePriceSources` | `PriceList`, `SlotFee`, `Override`, `Free`, `Unpriced` |
| `ChargeSettlementStatuses` | `PaidAtPointOfService`, `OnAccount` |
| `EncounterTypes` | `Outpatient`, `Inpatient` |
| `ServiceUnitTypes` | `Department`, `Ward` |
| `ChargeVoidReasons` | `Refunded`, `Cancelled`, `Corrected` |

### Inpatient

| Enum | Values |
|---|---|
| `WardType` | `General`, `Surgical`, `Medical`, `Pediatric`, `Maternity`, `IntensiveCare`, `Isolation`, `Emergency`, `Other` |
| `GenderPolicy` | `Mixed`, `Male`, `Female` |
| `BedStatus` | `Available`, `Reserved`, `Occupied`, `Cleaning`, `OutOfService` |
| `AdmissionSourceType` | `OutpatientBooking`, `Direct` |
| `AdmissionType` | `Elective`, `Emergency` (decides the optional elective deposit rule) |
| `AdmissionRequestStatus` | `Pending`, `BedReserved`, `Admitted`, `Cancelled`, `Expired` |
| `AdmissionStatus` | `Admitted`, `DischargeOrdered`, `Discharged`, `Cancelled` |
| `DischargeType` | `Routine`, `TransferToOtherFacility`, `AgainstMedicalAdvice`, `Death` |
| `CareTeamRole` | `Attending`, `Consulting`, `PrimaryNurse` |
| `BedStayEndReason` | `Transfer`, `Discharge`, `Cancelled` |
| `DepositMethod` | `Cash`, `Card`, `POS`, `BankTransfer` |
| `AdmissionHistoryAction` | `Admitted`, `Transferred`, `AttendingChanged`, `CareTeamChanged`, `DischargeOrdered`, `DischargeWithdrawn`, `DischargeSummaryUpdated`, `Discharged`, `Cancelled` |
| `ClinicalCorrectionKind` | `EnteredInError`, `Amended` |
| `SpO2Scale` | `Scale1`, `Scale2` |
| `Consciousness` | `Alert`, `NewConfusion`, `Voice`, `Pain`, `Unresponsive` |
| `EarlyWarningBand` | `Low`, `LowMedium`, `Medium`, `High` |
| `MedicationRoute` | `Oral`, `Intravenous`, `Intramuscular`, `Subcutaneous`, `Topical`, `Inhaled`, `Rectal`, `Sublingual`, `Other` |
| `MedicationScheduleType` | `Scheduled`, `Prn`, `Once` |
| `MedicationOrderStatus` | `Active`, `Discontinued`, `Completed` |
| `DoseStatus` (derived, not stored) | `Upcoming`, `Due`, `Overdue`, `Given`, `Held`, `Refused`, `NotAvailable`, `Cancelled` |
| `AdministrationOutcome` | `Given`, `Held`, `Refused`, `NotAvailable` |
| Safety flag kinds (text) | `DuplicateDose`, `PrnInterval`, `PrnMaxDoses`, `WITNESS_MISSING` |
| `ClinicalNoteKind` | `Nursing`, `DoctorProgress` |
| `WardTaskStatus` | `Open`, `Done`, `Cancelled` |
| `HandoverStatus` | `Draft`, `Given`, `Acknowledged` |

### Audit actions

`AuditActionType` (`core.audit_logs.ActionType`, stored as text). Inpatient chart actions are written as text values outside the enum and listed after it.

- Generic: `Create`, `Update`, `SoftDelete`, `AccessClinicalSummary`.
- Platform and users: `CreateSuperAdmin`, `UpdateSuperAdminStatus`, `CreateTenant`, `UpdateTenantSubscription`, `UpdateTenantStatus`, `ReprovisionTenant`, `CreateUser`, `UpdateUserStatus`, `RefreshTokenReuseDetected`, `RequeueOutboxMessage`, `UpdateHospitalSettings`.
- Consultations and consultants: `CreateConsultant`, `UpdateConsultantSubscription`, `UpdateConsultantStatus`, `VerifyConsultant`, `CancelConsultation`, `RejectConsultation`, `IssueConsultationPrescription`, `ConsultationFeeOverride`, `ApproveConsultationFee`, `CreateHerb`, `StartVideoCall`, `JoinVideoCall`, `EndVideoCall`, `RequestConsultationForDependent`.
- Refunds and payments: `CancelHospitalBooking`, `ApproveRefund`, `ApproveDeskRefund`, `PaymentRequiresManualReview`, `PaymentTransactionReconciled`, `NoRefundCancellation`, `UpdateRefundApprovalMode`, `UpdateRefundCodePermission`, `IssueRefundApprovalCode`, `UseRefundApprovalCode`, `RestoreRefundApprovalCode`, `FailedRefundApprovalCode`, `RefundCompletedDuringManualReview`.
- Outpatient: `CompleteClinicalVisit`, `AddPrescriptionItem`, `UpdatePrescriptionItem`, `RemovePrescriptionItem`, `ReadClinicalHistory`, `SyncClinicalHistory`, `PrintClinicalVisit`, `PrintVisitPrescription`, `ReadVisitReportDiagnoses`, `WalkInFeeOverride`, `MarkNoShow`, `CreateDepartment`, `CreateScheduleSlots`, `DeleteScheduleSlot`, `CheckInHospitalBooking`, `RescheduleHospitalBooking`, `SwapHospitalBookings`, `AssignCareTeamNurse`, `UnassignCareTeamNurse`, `SetDoctorWorkingHours`, `CreateScheduleBlock`, `DeleteScheduleBlock`, `SetFollowUpPolicy`, `FreeFollowUpFee`, `OpenCashDrawerShift`, `CloseCashDrawerShift`, `QrCheckIn`, `CancelByBookingLink`.
- Legal and consent: `CreateLegalDocumentVersion`, `UpdateLegalDocumentVersion`, `PublishLegalDocument`, `GrantConsent`, `WithdrawConsent`, `HidePatientDocument`, `GrantTenantHistoryAccess`, `RevokeTenantHistoryAccess`.
- Platform billing and console: `ChangeModulePrice`, `CreateTenantPlan`, `UpdateTenantPlan`, `ChangeTenantPlan`, `RecordSubscriptionPayment`, `VoidSubscriptionPayment`, `SuspendTenantSubscription`, `ResumeTenantSubscription`, `RemoveTenantModule`, `CreateTenantContact`, `UpdateTenantContact`, `DeleteTenantContact`, `AddSubscriberNote`, `ExportConsoleData`.
- Consultant money: `ChangeCommissionRate`, `PlacePayoutHold`, `ReleasePayoutHold`, `AddLedgerAdjustment`, `ResolvePayout`, `ChangePayoutAccount`.
- Devices and notifications: `RegisterDevice`, `RenameDevice`, `MoveDevice`, `RotateDeviceKey`, `RevokeDevice`, `SignOutStaffSession`, `ChangeNotificationTemplate`.
- Reporting: `ReadClinicalAggregateReport`, `ExportReport`, `SaveReport`, `UpdateSavedReport`, `DeleteSavedReport`, `CreateReportSchedule`, `UpdateReportSchedule`, `DeleteReportSchedule`.
- Patient registry: `RegisterPatientAtDesk`, `SearchPatients`, `MergePatients`, `UndoPatientMerge`, `UpdateTenantBranding`, `UpdateTenantLogo`, `UpdateProfilePhoto`, `LinkDependent`, `EndDependentLink`, `ReadDependentRecord`, `ActForDependent`, `AddDependentByGuardian`, `RecordDependentWeight`, `SaveDependentConsultationDocument`.
- Accounting: `ChangePrice`, `CreatePriceList`, `ArchivePriceList`, `MakeDefaultPriceList`, `CreateBillableService`, `UpdateBillableService`, `CreatePayer`, `UpdatePayer`.
- Inpatient: `ChangeInpatientSetup`, `ChangeInpatientSettings`, `ChangeBedStatus`, `CreateAdmissionRequest`, `CancelAdmissionRequest`, `AdmitPatient`, `OverrideWardGenderPolicy`, `TransferPatient`, `ChangeAttendingDoctor`, `ChangeAdmissionCareTeam`, `OrderDischarge`, `WithdrawDischargeOrder`, `DischargePatient`, `CancelAdmission`, `RecordAdmissionDeposit`, `RefundAdmissionDeposit`, `ReadInpatientChart`.
- Inpatient chart (text values): `RecordVitalSigns`, `CorrectVitalSigns`, `AcknowledgeEarlyWarningAlert`, `ChangeEarlyWarningExclusion`, `CreateMedicationOrder`, `DiscontinueMedicationOrder`, `RecordMedicationAdministration`, `CorrectMedicationAdministration`, `ReviewMedicationSafetyFlag`, `WriteClinicalNote`, `CorrectClinicalNote`, `RecordInpatientProcedure`, `CorrectInpatientProcedure`, `RecordConsumableUsage`, `CorrectConsumableUsage`, `CreateWardTask`, `CompleteWardTask`, `CancelWardTask`, `StartHandover`, `EditHandover`, `GiveHandover`, `AcknowledgeHandover`.

## Core: identity, billing and consultant money

```mermaid
classDiagram
    class Tenant {
        +Guid Id
        +string Name
        +TenantType TenantType
        +bool IsActive
        +RefundApprovalMode RefundApprovalMode
        +SetActive(isActive) void
        +SetRefundApprovalMode(mode) void
    }
    class TenantPlan {
        <<reference data>>
        +string Code
        +long? StorageQuotaBytes
        +int? UploadsPerMinutePerTenant
        +int? UploadsPerMinutePerUser
        +int? ApiRequestsPerMinute
        +int? MaxBranches
        +int? MaxActiveStaff
        +int? MaxBeds
        +bool IsDefault
    }
    class ModulePrice {
        <<price history>>
        +string ModuleName
        +BillingPeriod BillingPeriod
        +decimal Amount
        +DateTimeOffset EffectiveFromUtc
        +DateTimeOffset? EffectiveToUtc
        +Close(now) void
    }
    class TenantSubscription {
        <<aggregate>>
        +Guid TenantId
        +Guid PlanId
        +bool IsSuspended
        +RecordPayment(...) SubscriptionPayment
        +VoidPayment(payment, reason, userId, now, graceDays) void
        +ChangePlan(planId, now) void
        +Suspend(now, graceDays) void
        +Resume(now, graceDays) void
        +RemoveModule(module, now) void
        +AdvanceLifecycle(now, graceDays, reminderDays) ModuleLifecycleChange[]
        +AccessFor(module, now, graceDays) ModuleAccess
    }
    class TenantSubscriptionModule {
        +string ModuleName
        +BillingPeriod? BillingPeriod
        +decimal? ListPrice
        +decimal? AgreedPrice
        +SubscriptionModuleState State
        +DateTimeOffset? PaidThroughUtc
        +DateTimeOffset? ManualPaidThroughUtc
        +bool IsLegacyOpenEnded
        +int? LastReminderStage
        +AccessAt(now, graceDays) ModuleAccess
    }
    class SubscriptionPayment {
        <<append-only>>
        +decimal AmountReceived
        +SubscriptionPaymentMethod Method
        +SubscriptionPaymentStatus Status
        +string? VoidReason
    }
    class SubscriptionPaymentLine {
        +string ModuleName
        +BillingPeriod BillingPeriod
        +int PeriodsCount
        +decimal ListAmount
        +decimal DiscountAmount
        +decimal AgreedAmount
        +DateTimeOffset CoversFromUtc
        +DateTimeOffset CoversToUtc
    }
    class User {
        +Guid Id
        +Guid? TenantId
        +string Email
        +string NormalizedEmail
        +string PhoneNumber
        +string FullName
        +UserRole Role
        +bool IsActive
        +bool CanIssueRefundApprovalCodes
        +string SecurityStamp
        +ChangePassword(hash) void
        +ChangeRole(role) void
        +MoveToTenant(tenantId) void
        +Delete(deletedBy) void
    }
    class RefreshToken {
        +Guid UserId
        +string TokenHash
        +Guid FamilyId
        +Guid? ReplacedByTokenId
        +Create(userId, familyId) (RefreshToken, string)
        +Revoke() void
    }
    class SessionValidator {
        +ValidateAsync(userId, stamp, ct, sessionId) SessionState
        +InvalidateUser(userId) void
        +InvalidateTenant(tenantId) void
    }
    class LoginAttemptLimiter {
        +RecordFailure(identifier) void
        +Reset(identifier) void
    }
    class RefundApprovalCode {
        +string TargetType
        +Guid TargetId
        +decimal? Amount
        +string CodeHash
        +Guid IssuedByUserId
        +DateTimeOffset ExpiresAtUtc
        +DateTimeOffset? UsedAtUtc
        +int FailedAttempts
    }
    class Patient {
        +Guid UserId
        +DateOnly DateOfBirth
        +Gender Gender
        +BloodType BloodType
        +decimal WeightKg
        +DateTimeOffset? WeightRecordedAtUtc
        +RecordWeight(weightKg, recordedAtUtc, recordedByUserId) bool
    }
    class PatientClinicalSummary {
        +string AllergiesJson
        +string ChronicConditionsJson
        +string ActiveMedicationsJson
        +string ActiveHerbalPrescriptionsJson
        +string MajorSurgeriesJson
        +uint RowVersion "xmin"
    }
    class Payment {
        +Guid PatientId
        +Guid? TenantId
        +Guid? ProviderUserId
        +Guid ReferenceEntityId
        +decimal Amount
        +PaymentStatus Status
        +MarkAsPaid(txId) void
        +MarkAsFailed() void
        +MarkRefundPending(reason) void
        +MarkAsRefunded(refundRefId, approvedBy, reason) void
        +MarkRequiresManualReview(reason) void
    }
    class Notification {
        +Guid RecipientUserId
        +string Type
        +string Title
        +string Message
        +string? MetadataJson
        +bool IsRead
        +MarkAsRead() void
    }
    class AuditLog {
        <<immutable>>
        +Guid? UserId
        +Guid? TenantId
        +string ModuleName
        +string EntityName
        +string EntityId
        +AuditActionType ActionType
        +string? Reason
    }
    class ConsultantCommissionRate {
        <<immutable>>
        +Guid ConsultantUserId
        +decimal Percent
        +DateTimeOffset EffectiveFromUtc
        +string Reason
    }
    class ConsultantLedgerEntry {
        <<append-only>>
        +Guid ConsultantUserId
        +LedgerEntryType EntryType
        +decimal Amount
        +decimal? CommissionPercent
        +Guid? PaymentId
        +Guid? PayoutId
        +LedgerEntryState State
        +DateTimeOffset? AvailableAtUtc
    }
    class ConsultantLedger {
        <<static service>>
        +CurrentCommissionPercentAsync(db, userId, at) decimal?
        +RecordEarning(db, payment, userId, percent, now) void
        +RecordRefundAsync(db, paymentId, now) Task
        +ScheduleReleaseAsync(db, paymentId, availableAt, now) int
        +ReleaseDueAsync(db, now) int
        +Balances(db) IQueryable~ConsultantBalance~
    }
    class ConsultantPayout {
        <<aggregate>>
        +Guid ConsultantUserId
        +DateTimeOffset PeriodStartUtc
        +decimal Amount
        +PayoutStatus Status
        +Claim(...)$ ConsultantPayout
        +MarkPaid(gatewayPayoutId, now) void
        +MarkFailed(failureCode, now) void
        +MarkRequiresManualReview(code, now) void
        +ResolvePaid(reference, byUserId, reason, now) void
        +ResolveFailed(byUserId, reason, now) void
    }
    class ConsultantPayoutAccount {
        +PayoutMethod Method
        +byte[] EncryptedDetails
        +string KeyId
        +string MaskedSuffix
        +DateTimeOffset ChangedAtUtc
    }
    class ConsultantPayoutHold {
        +string Reason
        +DateTimeOffset? ReleasedAtUtc
    }
    class ConsultantStatement {
        +DateTimeOffset WeekStartUtc
        +int ConsultationsPaid
        +decimal Gross
        +decimal Commission
        +decimal Refunds
        +decimal Adjustments
        +decimal Net
        +Guid? PayoutId
    }
    class ConsultantPayoutRunner {
        +RunAsync(now) PayoutRunResult
    }
    class TenantContact {
        +Guid TenantId
        +string Name
        +bool IsPrimary
    }
    class SubscriberNote {
        <<append-only>>
        +SubscriberType SubscriberType
        +Guid SubscriberId
        +Guid AuthorUserId
        +string Body
    }
    class TenantUsageDaily {
        <<snapshot>>
        +Guid TenantId
        +DateOnly UsageDate
        +int ActiveStaffUsers
        +int SignIns
        +int BookingsCreated
        +int VisitsCompleted
        +int ConsultationsCompleted
        +long StorageBytes
    }
    class TenantUsageSnapshotRunner {
        +RunOnceAsync(now) int
        +SnapshotDayAsync(date, now) bool
    }

    Tenant "1" --> "1" TenantSubscription
    TenantSubscription "0..*" --> "1" TenantPlan
    TenantSubscription "1" *-- "0..*" TenantSubscriptionModule
    TenantSubscription ..> SubscriptionPayment : records and voids
    SubscriptionPayment "1" *-- "1..*" SubscriptionPaymentLine
    User "1" --> "0..*" RefreshToken
    User "1" --> "0..1" Patient
    Patient "1" --> "1" PatientClinicalSummary
    Patient "1" --> "0..*" Payment
    Payment "1" --> "0..*" RefundApprovalCode : TargetType Payment
    User "1" --> "0..*" RefundApprovalCode : issues
    SessionValidator ..> User : stamp and IsActive
    SessionValidator ..> Tenant : IsActive
    ConsultantLedger ..> ConsultantLedgerEntry : appends
    ConsultantLedger ..> ConsultantCommissionRate : rate in effect
    ConsultantPayoutRunner ..> ConsultantLedger : releases, claims
    ConsultantPayoutRunner ..> ConsultantPayout : claims and sends
    ConsultantPayoutRunner ..> ConsultantStatement : writes weekly
    ConsultantPayoutRunner ..> IPayoutGateway
    ConsultantPayoutAccount ..> IFieldEncryptor : details encrypted
    TenantUsageSnapshotRunner ..> ITenantUsageReader : sums every module
    TenantUsageSnapshotRunner ..> TenantUsageDaily : replaces one day
```

Invariants not visible above:
- `ConsultantLedgerEntry` is append-only (database trigger); the only allowed change is `Pending` to `Available`. Balances are sums over the ledger.
- `SubscriptionPayment` and `SubscriberNote` are never edited or deleted.
- `ConsultantCommissionRate` rows start in the future or now, never in the past.
- Reference-data classes without behavior: `ModulePrice` and `TenantPlan` are edited only through audited SuperAdmin endpoints.

## Core: files, legal documents and consent

```mermaid
classDiagram
    class StoredFile {
        +StoragePartitionKind PartitionKind
        +Guid PartitionId
        +string ScopeType
        +Guid ScopeId
        +MediaKind Kind
        +MediaFileStatus Status
        +string QuarantineKey
        +string? ObjectKey
        +string? RejectionCode
        +int Attempts
        +DateTimeOffset? HiddenAtUtc
        +DateTimeOffset? PurgedAtUtc
        +uint RowVersion "xmin"
        +CreatePendingUpload(...)$ StoredFile
        +CreateReadyCopy(...)$ StoredFile
        +ConfirmUploaded(size, now) void
        +Reject(code, reason, now) void
        +MarkReady(...) void
        +RecordTransientFailure(error, maxAttempts, delay, now) void
        +HideAsPatientDocument(now) void
        +MarkPurged(now) void
    }
    class PatientDocument {
        +Guid PatientId
        +Guid StoredFileId
        +string Title
        +PatientDocumentSource Source
        +Guid? SourceConsultationId
    }
    class LegalDocument {
        +LegalDocumentType DocumentType
        +LegalAudience Audience
    }
    class LegalDocumentVersion {
        <<aggregate>>
        +int VersionNumber
        +LegalVersionStatus Status
        +string ContentSha256
        +bool IsPlaceholder
        +bool RequiresReacceptance
        +DateTimeOffset? EffectiveAtUtc
        +DateTimeOffset? NotificationsCompletedAtUtc
        +CreateDraft(...)$ LegalDocumentVersion
        +Publish(publishedBy, reason, effectiveAt, requiresReacceptance, now, notifyUsers) void
        +CompleteNotifications(now) void
        +Retire(now) void
    }
    class LegalAcceptance {
        <<append-only>>
        +Guid UserId
        +Guid DocumentVersionId
        +AcceptanceChannel Channel
        +string Locale
    }
    class PatientConsent {
        <<aggregate>>
        +Guid PatientId
        +ConsentType ConsentType
        +Guid DocumentVersionId
        +ConsentMethod Method
        +Guid? SignedFormFileId
        +DateTimeOffset GrantedAtUtc
        +DateTimeOffset? WithdrawnAtUtc
        +GrantByPatient(...)$ PatientConsent
        +RecordSignedByStaff(...)$ PatientConsent
        +GrantByGuardian(...)$ PatientConsent
        +Withdraw(byUserId, method, now) void
    }
    class LegalComplianceService {
        <<ILegalAcceptanceGate>>
        +CheckAsync(activity, ct) LegalGateDenial?
        +GetPendingAsync(userId, role, patientId, ct) PendingLegalDocument[]
    }
    class MediaProcessor {
        <<Erp.MediaWorker>>
        +ProcessAsync(fileId) MediaFileStatus?
    }
    class MediaJobQueue {
        <<Erp.MediaWorker>>
        +ClaimNextAsync(maxPerPartition, lease, onlyFileIds) Guid?
    }
    class IMediaFileService {
        <<interface>>
        +RequestUploadAsync(request) MediaResult
        +ConfirmUploadAsync(scope, fileId, userId) MediaResult
        +CreateLinksAsync(scope, fileId) MediaResult
        +CopyAsync(sourceScope, sourceFileId, target) MediaResult
        +CopyManyAsync(sourceScope, sourceFileId, targets) MediaResult
    }
    class IPatientDocumentService {
        <<interface>>
        +SaveFromFileAsync(...) MediaResult
        +SaveFromFileForDependentAsync(...) MediaResult
        +FindDocumentFileAsync(patientId, documentId) (MediaScope, Guid)?
    }
    class IFileStorageService {
        <<interface>>
        +CreateUploadUrlAsync(...) PresignedRequest
        +CreateDownloadUrlAsync(...) PresignedRequest
        +GetInfoAsync(key) StoredObjectInfo?
        +WriteAsync(key, stream, contentType) void
        +CopyAsync(source, destination) void
        +DeleteAsync(key) void
    }

    LegalDocument "1" --> "1..*" LegalDocumentVersion
    LegalDocumentVersion "1" --> "0..*" LegalAcceptance
    LegalDocumentVersion "1" --> "0..*" PatientConsent : consent text
    LegalComplianceService ..> LegalAcceptance : reads
    LegalComplianceService ..> PatientConsent : reads
    IFileStorageService <|.. S3FileStorageService : every environment
    IFileStorageService <|.. LocalFileStorageService : Development and tests only
    IMediaFileService <|.. MediaFileService
    IPatientDocumentService <|.. PatientDocumentService
    MediaFileService --> StoredFile
    MediaFileService --> IFileStorageService
    PatientDocumentService --> PatientDocument
    PatientDocument --> StoredFile
    MediaJobQueue --> StoredFile
    MediaProcessor --> StoredFile
    MediaProcessor --> IFileStorageService
```

- `StoredFile` is also the media worker queue; keys are server-generated GUIDs under `quarantine/<partition>/` and `files/<partition>/`.
- A file hidden by the patient keeps its objects until the retention period passes, then becomes `Purged`; chat files are never hidden or purged.
- `LegalDocumentVersion` is immutable once published; one version per document is `Published`.

## Shared infrastructure

`Erp.SharedKernel` and `Erp.Api`: integration events, idempotency, offline sync, printable documents and errors.

```mermaid
classDiagram
    class IntegrationEvent {
        <<abstract record>>
        +Guid EventId
    }
    class OutboxMessage {
        +long Sequence
        +string EventType
        +string Payload
        +OutboxMessageStatus Status
        +int Attempts
        +DateTimeOffset NextAttemptAtUtc
        +DateTimeOffset? LockedUntilUtc
        +Guid? LockedBy
    }
    class InboxMessage {
        +Guid EventId
        +string Handler
        +DateTimeOffset ProcessedAtUtc
    }
    class IOutboxStore {
        <<interface>>
        +ClaimAsync(ids, batchSize, lease, claimToken) OutboxMessage[]
        +RenewLeaseAsync(id, claimToken, lease) bool
        +MarkProcessedAsync(id, claimToken) bool
        +MarkFailedAsync(id, claimToken, error, nextAttemptAtUtc) bool
        +RequeueAsync(id) bool
        +ListUndeliveredIdsAsync() Guid[]
        +PurgeProcessedAsync(processedBeforeUtc, batchSize) int
        +PurgeInboxAsync(processedBeforeUtc, keepEventIds, batchSize) int
    }
    class OutboxRetention {
        +PurgeAsync(nowUtc) OutboxRetentionResult
    }
    class AfterCommit {
        <<static>>
        +PushAsync(push, logger) void
    }
    class IIntegrationEventDispatcher {
        <<interface>>
        +FlushPendingAsync() void
        +DispatchDueAsync() int
    }
    class OutboxBackgroundService {
        +ExecuteAsync() void
    }
    class IIdempotencyStore {
        <<interface>>
        +ClaimAsync(userId, key, fingerprint, method, path) IdempotencyClaim
        +CompleteAsync(recordId, response) void
        +ReleaseAsync(recordId) void
    }
    class IdempotencyRecord {
        +Guid UserId
        +string Key
        +string RequestFingerprint
        +IdempotencyRecordStatus Status
        +int? ResponseStatusCode
        +byte[]? ResponseBody
        +DateTimeOffset ExpiresAtUtc
    }
    class IdempotencyMiddleware {
        +InvokeAsync(context) void
    }
    class SyncCursor {
        <<record>>
        +string Collection
        +string Scope
        +long TransactionId
        +long Sequence
        +Encode() string
        +TryDecode(value, collection, scope, cursor) bool
    }
    class SyncFeedReader {
        +ReadAsync(db, scopedQuery, cursor, limit, projection) SyncFeedResponse
    }
    class SyncFeedResponse~T~ {
        <<record>>
        +SyncChange~T~[] Changes
        +string NextCursor
        +bool HasMore
    }
    class SyncChange~T~ {
        <<record>>
        +Guid Id
        +SyncOperation Operation
        +DateTimeOffset? DeletedAt
        +T? Data
    }
    class SubRequestExecutor {
        +ExecuteAsync(outer, operation) SyncBatchOperationResult
    }
    class SyncBatchOperationResult {
        <<record>>
        +Guid OperationId
        +SyncBatchOperationStatus Status
        +int StatusCode
        +string? Code
    }
    class PrintableDocument {
        <<record>>
        +string DocumentType
        +string DocumentNumber
        +string OrganizationName
        +PrintSection[] Sections
        +int ThermalColumns
        +ThermalLine[] ThermalLines
    }
    class PrintableDocumentBuilder {
        +Create(...) PrintableDocument
    }
    class SimplePdfWriter {
        +Render(document) byte[]
    }
    class DomainException {
        +string Code
        +int StatusCode
    }
    class ErrorCatalog {
        +Entries ErrorCatalogEntry[]
        +Find(code) ErrorCatalogEntry
    }
    class ApiVersioning {
        +TryNormalize(path) PathString
    }

    IntegrationEvent ..> OutboxMessage : stored as
    IIntegrationEventDispatcher ..> IOutboxStore : claims and settles
    IIntegrationEventDispatcher ..> InboxMessage : handlers record
    OutboxBackgroundService ..> IIntegrationEventDispatcher : retries due messages
    OutboxRetention ..> IOutboxStore : purges processed messages and old inbox records
    IIdempotencyStore <|.. IdempotencyStore
    IdempotencyStore --> IdempotencyRecord
    IdempotencyMiddleware --> IIdempotencyStore
    SyncFeedReader --> SyncCursor
    SyncFeedReader --> SyncFeedResponse~T~
    SyncFeedResponse~T~ *-- SyncChange~T~
    SubRequestExecutor --> SyncBatchOperationResult
    PrintableDocumentBuilder --> PrintableDocument
    SimplePdfWriter --> PrintableDocument
```

- Every module schema has its own `outbox_messages` and `inbox_messages`. The outbox row is written in the state-change transaction; the inbox row (event id plus handler) in the handler's transaction.
- Cross-module contracts in `Erp.SharedKernel` (interfaces implemented by one module and used by others): `ICurrentUserService`, `IUserLookupService`, `IUserProvisioningService`, `IAuditLogService`, `ISubscriptionStatusChecker`, `ITenantModuleAccess`, `ITenantPlanLimitsReader`, `ITenantUsageReader`, `IBranchDirectory`, `IConsultantMetricsReader`, `IPatientConsentReader`, `IConsultationConsentReader`, `ICrossTenantHistoryGate`, `ILegalAcceptanceGate`, `IPatientGuardianshipReader`, `IHospitalCareRelationshipReader`, `IRefundApprovalPolicyReader`, `ITenantBrandingReader`, `IQueueDisplayDeviceAuthenticator`, `IPriceListReader`, `IRunningBillReader`, `IOutpatientEncounterReader`, `IOpenAdmissionReader` (implemented by Inpatient), `ICashDrawerDirectory`, `ICashDrawerCollectionSource`, `IMediaFileService`, `IPatientDocumentService`, `ITabularExporter`, `IReportSource`.
- External adapters in `Erp.SharedKernel`: `IPaymentGateway`, `IPayoutGateway`, `IVideoProvider`, `IFileStorageService`, `IFieldEncryptor`, `IPushNotificationSender`, `IEmailSender`, `ISmsSender`, `IWhatsAppSender`.

## Consultations

```mermaid
classDiagram
    class ConsultantProfile {
        +Guid UserId
        +ConsultationSpecialization Specialization
        +VerificationStatus VerificationStatus
        +ConsultantAccountStatus AccountStatus
        +string? StatusReason
        +decimal ConsultationFee
        +bool IsAvailableForRequests
        +bool CanTakeRequests
        +Approve() void
        +SetAvailability(isAvailable) void
        +ChangeAccountStatus(status, reason, byUserId, now) bool
    }
    class AvailabilitySlot {
        +Guid ConsultantProfileId
        +DateTimeOffset StartAtUtc
        +DateTimeOffset EndAtUtc
        +SlotStatus Status
        +Guid? ConsultationId
        +DateTimeOffset? HeldUntilUtc
        +Hold(consultationId, heldUntilUtc) void
        +Book() void
        +Release() void
    }
    class Consultation {
        +Guid PatientId
        +Guid ConsultantProfileId
        +Guid? AvailabilitySlotId
        +decimal AgreedFeeAmount
        +decimal RequestedFeeAmount
        +DateTimeOffset? FeeApprovedAtUtc
        +ConsultationStatus Status
        +bool IsChatOpen
        +Guid? ActingGuardianPatientId
        +Guid? ActingGuardianUserId
        +decimal? DependentWeightKg
        +uint RowVersion "xmin"
        +RequestedByGuardian(guardianPatientId, guardianUserId, weightKg, recordedAtUtc) void
        +IsPatientSide(callerPatientId) bool
        +Accept(agreedFee) void
        +ApproveFee() void
        +Reject(reason) void
        +Expire() void
        +Confirm() void
        +ActivateChat() void
        +StartVideo() void
        +ReturnToChat() void
        +Complete() void
        +MarkRefunded(refundReferenceId, refundedAtUtc) void
        +Cancel(reason, cancelledByUserId) void
    }
    class ChatRoom {
        +Guid ConsultationId
        +bool IsReadOnly
        +Close() void
    }
    class ChatMessage {
        +Guid ChatRoomId
        +Guid SenderUserId
        +ChatSenderRole SenderRole
        +ChatMessageType MessageType
        +Guid? AttachmentFileId
        +DateTimeOffset? DeliveredAtUtc
        +DateTimeOffset? ReadAtUtc
    }
    class ChatService {
        +SendAsync(consultation, room, participant, request) ChatOutcome
        +MarkAsync(room, participant, read, upToMessageId) MessagesMarkedResponse
        +HistoryAsync(consultation, room, before, limit) ChatHistoryPage
    }
    class VideoSession {
        +Guid ConsultationId
        +Guid TriggeredByConsultantUserId
        +VideoProviderType ProviderType
        +string ExternalRoomName
        +VideoSessionStatus SessionStatus
        +Start() void
        +End() void
    }
    class VideoCallService {
        +EndActiveSessionsAsync(consultationId) List~VideoSession~
        +CloseEndedRoomsAsync(consultationId, status, sessions) void
        +IssueTicketAsync(session, userId, isModerator) VideoJoinTicket
    }
    class Prescription {
        +Guid ConsultationId
        +Guid PatientId
        +string PrescriptionNumber
        +int DurationDays
        +AddItem(item) void
    }
    class PrescriptionItem {
        +PrescriptionItemType ItemType
        +Guid? HerbId
        +string Name
        +string Dosage
    }
    class HerbsCatalog {
        +string ScientificName
        +bool IsApprovedForPrescription
    }
    class IVideoProvider {
        <<interface>>
        +CreateRoomName() string
        +IssueJoinTicket(roomName, participant) VideoJoinTicket
        +EndRoomAsync(roomName) void
    }

    ConsultantProfile "1" --> "0..*" AvailabilitySlot
    ConsultantProfile "1" --> "0..*" Consultation
    AvailabilitySlot "0..1" <-- "0..*" Consultation
    Consultation "1" --> "0..1" ChatRoom
    ChatRoom "1" --> "0..*" ChatMessage
    ChatService --> ChatMessage
    ChatService --> IMediaFileService
    Consultation "1" --> "0..*" VideoSession
    VideoCallService --> IVideoProvider
    VideoCallService --> VideoSession
    Consultation "1" --> "0..1" Prescription
    Prescription "1" *-- "1..*" PrescriptionItem
    PrescriptionItem "0..*" --> "0..1" HerbsCatalog
    Consultation ..> ConsultationCompletedIntegrationEvent : completion releases the earning
    Prescription ..> PrescriptionIssuedIntegrationEvent : updates the clinical summary
```

- `Consultation` for a dependent child: the child is the patient, the acting guardian is the patient side (pays, chats, joins video); `PatientId` stays the child.
- Chat messages are never edited or deleted; one file attaches to at most one message.

## HospitalBookings

```mermaid
classDiagram
    class HospitalCenter {
        +Guid TenantId
        +string Name
        +HospitalCenterType CenterType
        +bool AllowReceptionRescheduleOrSwap
        +bool IsActive
    }
    class Department {
        +Guid HospitalCenterId
        +string Name
        +string Specialty
        +string? RoomNumber
    }
    class PractitionerScheduleSlot {
        +Guid HospitalCenterId
        +Guid DepartmentId
        +Guid DoctorUserId
        +DateTimeOffset StartAtUtc
        +DateTimeOffset EndAtUtc
        +decimal ConsultationFee
        +Guid? FeePriceListItemId
        +HospitalSlotStatus Status
        +DateTimeOffset? HeldUntilUtc
        +Guid? HeldByPatientId
        +Hold(heldUntilUtc, patientId) void
        +MarkBooked() void
        +Release() void
    }
    class HospitalBooking {
        <<aggregate>>
        +string BookingNumber
        +Guid? ScheduleSlotId
        +Guid PatientId
        +Guid DoctorUserId
        +BookingType BookingType
        +BookingPriority Priority
        +BookingStatus Status
        +BookingPaymentMethod PaymentMethod
        +BookingPaymentStatus PaymentStatus
        +int QueueNumber
        +DateTimeOffset? CalledInAtUtc
        +string? ReceiptNumber
        +Guid? CashDrawerShiftId
        +bool IsFreeFollowUp
        +DateTimeOffset? RefundedAtUtc
        +CheckIn() void
        +CallIn(now) void
        +ConfirmAttendance(now) void
        +Reschedule(slotId, start, end) void
        +MarkCompleted() void
        +MarkCancelled(reason, cancelledByUserId) void
        +MarkRefundPending() void
        +MarkRefundedAtDesk(shiftId) void
        +MarkNoShow() void
        +AssignReceipt(sequence, provisionalRef) void
        +AttachToCashDrawerShift(shiftId) void
        +ApplyFreeFollowUp(originalBookingId) void
        +AssignNurse(assignmentId, nurseUserId, assignedBy, now) BookingCareAssignment
        +UnassignNurse(assignmentId, byUserId, now) BookingCareAssignment
    }
    class BookingCareAssignment {
        <<entity of HospitalBooking>>
        +Guid NurseUserId
        +Guid AssignedByUserId
        +DateTimeOffset? UnassignedAtUtc
        +bool IsActive
    }
    class BookingHistory {
        <<immutable>>
        +BookingHistoryAction ActionType
        +Guid PerformedByUserId
        +string PerformedByRole
    }
    class QueueCounter {
        +Guid HospitalCenterId
        +Guid DepartmentId
        +DateOnly QueueDate
        +int LastNumber
    }
    class ClinicalVisit {
        +Guid BookingId
        +Guid PatientId
        +Guid DoctorUserId
        +string Diagnosis
        +string? DiagnosisCode
        +string? ClinicalNotes
        +bool IsCompleted
    }
    class VisitPrescription {
        +string PrescriptionNumber
        +string? GeneralInstructions
        +AddItem(item) void
    }
    class VisitPrescriptionItem {
        +string MedicationName
        +string Dosage
    }
    class CashDrawerShift {
        <<aggregate>>
        +CashDrawerShiftStatus Status
        +decimal OpeningBalance
        +decimal? ExpectedCash
        +decimal? CountedCash
        +decimal? Variance
        +Open(...)$ CashDrawerShift
        +Close(by, cashCollected, cashRefunded, nonCash, counted, notes, now) void
    }
    class ScheduleBlock {
        +ScheduleBlockKind Kind
        +Guid? HospitalCenterId
        +Guid? DoctorUserId
    }
    class DoctorWorkingHours {
        +DayOfWeek DayOfWeek
        +TimeOnly StartLocalTime
        +TimeOnly EndLocalTime
    }
    class WaitlistEntry {
        <<aggregate>>
        +WaitlistStatus Status
        +DateOnly PreferredDate
        +Join(...)$ WaitlistEntry
        +Offer(slotId, bookingId, expiresAt, now) void
        +Cancel(now) void
    }
    class DoctorFollowUpPolicy {
        +int FreeFollowUpDays
    }
    class VisitFeedback {
        +int Rating
        +string? Comment
    }
    class BookingActionTokens {
        <<service>>
        +Issue(purpose, bookingId, expiresAt) string
        +TryValidate(token, purpose, now, out claims) bool
    }
    class WaitlistOffers {
        <<service>>
        +TryOfferAsync(slotId, ct) void
    }
    class BookingReminderRunner {
        <<service>>
        +RunOnceAsync(now, ct) int
    }
    class PatientMergeHandlers {
        <<inbox handler>>
    }

    HospitalCenter "1" --> "0..*" Department
    HospitalCenter "1" --> "0..*" PractitionerScheduleSlot
    Department "1" --> "0..*" PractitionerScheduleSlot
    PractitionerScheduleSlot "0..1" <-- "0..*" HospitalBooking
    HospitalBooking "1" *-- "0..*" BookingCareAssignment : care team
    HospitalBooking "1" --> "0..*" BookingHistory
    HospitalBooking "1" --> "0..1" ClinicalVisit
    ClinicalVisit "1" --> "0..1" VisitPrescription
    VisitPrescription "1" *-- "0..*" VisitPrescriptionItem
    HospitalBooking "0..*" --> "0..1" HospitalBooking : free follow-up of
    HospitalBooking "0..1" --> "0..1" VisitFeedback
    CashDrawerShift "1" --> "0..*" HospitalBooking : collections and refunds
    HospitalCenter "1" --> "0..*" CashDrawerShift
    WaitlistOffers --> WaitlistEntry
    WaitlistOffers --> HospitalBooking : pending booking of the offer
    BookingReminderRunner --> BookingActionTokens
    PatientMergeHandlers --> HospitalBooking : moves and restores
```

- Queue numbers come from `QueueCounter` per center, department and day under a lock; slot and walk-in overlaps are checked under a per-doctor, per-day advisory lock.
- Receipt numbers are gapless per center (`receipt_counters`).
- A booking, slot and clinical visit carry `xmin` concurrency tokens; sync-tracked tables are listed in [ERD.md](ERD.md).

## Core: devices, sessions and notification channels

```mermaid
classDiagram
    class RegisteredDevice {
        <<aggregate>>
        +Guid TenantId
        +Guid BranchId
        +string DeviceKeyHash
        +string KeyPrefix
        +DeviceKind Kind
        +DeviceStatus Status
        +Register(...)$ (RegisteredDevice, string rawKey)
        +RotateKey() string
        +MoveTo(branchId) void
        +Revoke(byUserId, reason) void
    }
    class BranchSession {
        <<aggregate>>
        +Guid UserId
        +Guid? BranchId
        +Guid? DeviceId
        +BranchSource BranchSource
        +Guid RefreshTokenFamilyId
        +DateTimeOffset? SignedOutAtUtc
        +SessionEndReason? EndReason
        +Start(...)$ BranchSession
        +End(reason, utcNow) void
        +Touch(utcNow) void
    }
    class BranchSessionService {
        +ResolveAsync(user, deviceKey, branchId, traceId) SignInBranch
        +EndAsync(sessionId, reason, revokeTokens) int
        +EndForDeviceAsync(deviceId, reason, revokeTokens) int
        +EndForUserAsync(userId, reason, revokeTokens) int
    }
    class NotificationDelivery {
        +Guid NotificationId
        +NotificationChannel Channel
        +DeliveryStatus Status
        +int Attempts
        +MarkSent(providerMessageId) void
        +Retry(errorCode, nextAttemptAtUtc) void
        +Fail(errorCode) void
        +Skip(reasonCode) void
    }
    class UserPushToken {
        +PushPlatform Platform
        +string Token
    }
    class NotificationTemplate {
        +string NotificationType
        +NotificationChannel Channel
        +string Locale
        +int Version
        +bool IsActive
    }
    class NotificationTypeCatalog {
        <<static>>
        +Resolve(type) NotificationTypeInfo
        +AllowedExternalChannels(info) NotificationChannel[]
    }
    class NotificationDispatcher {
        +DispatchAsync(userId, type, title, message, metadataJson) void
    }
    class NotificationDeliveryRunner {
        <<worker>>
        +RunOnceAsync(ct) int
    }
    class NotificationChannelRegistry {
        +ProviderOf(channel) string
        +IsEnabled(channel) bool
    }

    RegisteredDevice "1" --> "0..*" BranchSession
    BranchSessionService ..> IBranchDirectory : validates the branch
    BranchSessionService ..> SessionValidator : evicts ended sessions
    NotificationDispatcher ..> NotificationTypeCatalog
    NotificationDispatcher ..> NotificationChannelRegistry
    NotificationDispatcher --> NotificationDelivery : queues
    NotificationDeliveryRunner --> NotificationDelivery : claims and sends
    NotificationDeliveryRunner ..> NotificationTemplate : renders text
    NotificationDeliveryRunner ..> IEmailSender
    NotificationDeliveryRunner ..> ISmsSender
    NotificationDeliveryRunner ..> IWhatsAppSender
    NotificationDeliveryRunner ..> IPushNotificationSender
    FcmPushNotificationSender ..|> IPushNotificationSender
    SmtpEmailSender ..|> IEmailSender
    DevelopmentSenders ..|> IPushNotificationSender : Development and tests only
    DisabledChannelSender ..|> IPushNotificationSender
```

## Reporting engine

Contracts in `Erp.SharedKernel/Reporting`, the engine and report tables in `Core`, one source per module. Behavior: [Architecture.md](Architecture.md) section 4.5.

```mermaid
classDiagram
    class ReportDefinition {
        <<record, SharedKernel>>
        +string Key
        +string Module
        +IReadOnlyDictionary~string, ReportScope~ RoleScopes
        +ReportPrivacyClass PrivacyClass
        +int MaxRangeDays
        +ReportPeriodAlignment Alignment
        +bool SupportsDrillDown
    }
    class IReportSource {
        <<interface, SharedKernel>>
        +IReadOnlyList~ReportDefinition~ Definitions
        +RunAsync(query, maxGroups, ct) ReportData
        +DrillDownAsync(query, groupKeys, page, size, ct) ReportDrillDownData
    }
    class IReportingDbContextFactory~T~ {
        <<interface, SharedKernel>>
        +CreateDbContext() T
        +bool UsesReplica
    }
    class SqlReportSpec {
        <<SharedKernel>>
        +string FromSql
        +string TimestampSql
        +string TenantSql
        +ReportDefinition Definition
    }
    class SqlReportExecutor {
        <<static, SharedKernel>>
        +RunAsync(db, spec, query, maxGroups, ct) ReportData
    }
    class SmallCellSuppression {
        <<static, SharedKernel>>
        +OneDimension(cells, totalPatients, k) HashSet
        +TwoDimensions(cells, rows, columns, totalPatients, k) HashSet
    }
    class SqlReportSource~T~ {
        <<abstract, SharedKernel>>
    }
    class ReportEngine {
        <<service, Core>>
        +AuthorizeAsync(caller, key, ct) ReportDefinition
        +RunAsync(caller, query, input, page, size, maxRows, ct) ReportRunResponse
        +DrillDownAsync(query, groupKeys, page, size, ct) ReportDrillDownResponse
    }
    class ReportJobRunner {
        <<service, Core>>
        +RunDueSchedulesAsync(now, ct) int
        +ProcessExportsAsync(max, now, ct) int
        +PurgeExpiredAsync(now, ct) int
    }
    class SavedReport {
        <<entity, Core>>
        +Guid OwnerUserId
        +string ReportKey
        +string QueryJson
        +string[] SharedWithRoles
    }
    class ReportSchedule {
        <<entity, Core>>
        +ReportFrequency Frequency
        +TimeOnly LocalTime
        +ReportFormat Format
        +Guid[] RecipientUserIds
        +DateTimeOffset NextRunAtUtc
    }
    class ReportExport {
        <<aggregate, Core>>
        +ReportExportStatus Status
        +string? ObjectKey
        +int Attempts
        +MarkReady(...) void
        +MarkFailed(code, now) void
        +Expire(now) void
    }

    SqlReportSource~T~ ..|> IReportSource
    SqlReportSource~T~ ..> IReportingDbContextFactory~T~
    SqlReportSource~T~ ..> SqlReportExecutor
    SqlReportExecutor ..> SqlReportSpec
    CoreReportSource --|> SqlReportSource~T~
    HospitalBookingsReportSource --|> SqlReportSource~T~
    ReportEngine ..> IReportSource : runs
    ReportEngine ..> SmallCellSuppression
    ReportJobRunner ..> ReportEngine
    ReportJobRunner --> ReportExport : claims and renders
    ReportJobRunner --> ReportSchedule : runs due
    SavedReport "1" --> "0..*" ReportSchedule
```

## Patient registry, front desk and patient experience

Core owns the registry and the letterhead; HospitalBookings owns the front desk. Behavior: [Architecture.md](Architecture.md) sections 2.3, 6.6 and 8.2.

```mermaid
classDiagram
    class PatientFileNumber {
        <<Core>>
        +Guid TenantId
        +Guid PatientId
        +long Number
    }
    class PatientTenantHistoryApproval {
        <<Core>>
        +Guid PatientId
        +Guid TenantId
        +string Source
        +DateTimeOffset GrantedAtUtc
        +DateTimeOffset? RevokedAtUtc
        +GrantInApp(patientId, tenantId, byUserId, now)$
        +GrantBySelfBooking(patientId, tenantId, byUserId, now)$
        +Revoke(byUserId, now) void
        +RevokeBySystem(now) void
    }
    class CrossTenantHistoryGate {
        <<ICrossTenantHistoryGate>>
        +EvaluateAsync(patientId, tenantId) CrossTenantHistoryDecision
    }
    class PatientMerge {
        <<Core aggregate>>
        +Guid TenantId
        +Guid SourcePatientId
        +Guid TargetPatientId
        +string Reason
        +DateTimeOffset? UndoneAtUtc
        +Create(...)$ PatientMerge
        +Undo(by, reason, now) void
    }
    class PatientRecordMove {
        <<SharedKernel; one table per module schema>>
        +Guid MergeId
        +string EntityType
        +Guid EntityId
        +Guid SourcePatientId
        +Guid TargetPatientId
        +DateTimeOffset? RevertedAtUtc
    }
    class PatientSummaryMergeEntry {
        <<Core>>
        +Guid MergeId
        +string ListName
        +string ElementJson
        +DateTimeOffset? RevertedAtUtc
    }
    class PatientRegistration {
        <<Core, on Patient>>
        +Guid? RegisteredByTenantId
        +Guid? MergedIntoPatientId
        +RegisterAtDesk(...)$ Patient
        +MarkMergedInto(target, now) void
        +ClearMerge(now) void
    }
    class TenantBranding {
        <<Core>>
        +string? DisplayName
        +string? TaxRegistrationNumber
        +Guid? LogoFileId
    }
    class ITenantBrandingReader {
        <<interface>>
        +GetLetterheadAsync(tenantId, includeLogoLink, ct) TenantLetterhead
    }

    CrossTenantHistoryGate ..> PatientTenantHistoryApproval
    Patient "1" --> "*" PatientFileNumber
    PatientMerge --> Patient : source and target
    PatientMerge "1" --> "*" PatientRecordMove
    PatientMerge "1" --> "*" PatientSummaryMergeEntry
    TenantBranding ..|> ITenantBrandingReader
```

- Cross-tenant history is open only when the patient's `HistorySharing` consent is active and the tenant has an unrevoked approval (`App` or `SelfBooked`; every `Grandfathered` row is closed by the platform through `RevokeBySystem`, which leaves `RevokedByUserId` empty); rows are never deleted.
- `PatientRecordMove` is written once per module schema (`inpatient`, `accounting`, `consultations`, `hospital_bookings`) so a merge can be undone.

## Identity documents and family links

```mermaid
classDiagram
    class PatientIdentity {
        <<columns of Patient>>
        +byte[] NationalIdCiphertext
        +string NationalIdKeyId
        +byte[] NationalIdHash
        +string NationalIdLast4
        +string Nationality
        +byte[] PassportNumberCiphertext
        +byte[] PassportNumberHash
        +string PassportNumberLast4
        +SetNationalId(ProtectedIdentifier) void
        +SetPassport(nationality, ProtectedIdentifier) void
    }
    class ProtectedIdentifier {
        <<record>>
        +byte[] Ciphertext
        +string KeyId
        +byte[] LookupHash
        +string Last4
    }
    class PatientIdentityProtector {
        +Normalize(raw)$ string
        +ProtectNationalId(normalized) ProtectedIdentifier
        +ProtectPassport(nationality, normalized) ProtectedIdentifier
        +TryReveal(ciphertext, keyId) string
    }
    class LookupHasher {
        +Hash(purpose, normalized) byte[]
    }
    class PatientGuardianship {
        +Guid GuardianPatientId
        +Guid DependentPatientId
        +GuardianRelationship Relationship
        +bool VerifiedByDesk
        +bool CreatedByGuardian
        +Guid VerifiedByUserId
        +Guid? VerifiedAtTenantId
        +DateTimeOffset? EndedAtUtc
        +LinkAtDesk(...)$ PatientGuardianship
        +CreateByGuardian(...)$ PatientGuardianship
        +End(byUserId, reason, now) void
    }
    class IPatientGuardianshipReader {
        <<interface>>
        +IsGuardianOfAsync(guardianPatientId, dependentPatientId) bool
        +IsDeskVerifiedGuardianOfAsync(guardianPatientId, dependentPatientId) bool
        +GetDependentIdsAsync(guardianPatientId) Guid[]
    }
    class PatientNotificationFanOut {
        +DispatchAsync(patientId, type, title, message, guardianMessage, metadataJson) void
    }
    class PatientActor {
        <<HospitalBookings>>
        +ResolveAsync(dependentPatientId) Guid?
        +CanActForAsync(patientId) bool
    }
    class IQueueDisplayDeviceAuthenticator {
        <<interface>>
        +AuthenticateAsync(rawKey) QueueDisplayCredential
    }

    PatientIdentityProtector --> LookupHasher
    PatientIdentityProtector --> IFieldEncryptor
    PatientIdentityProtector ..> ProtectedIdentifier
    PatientIdentity ..> ProtectedIdentifier
    PatientGuardianship --> Patient : guardian and dependent
    PatientGuardianshipReader ..|> IPatientGuardianshipReader
    PatientActor --> IPatientGuardianshipReader
    PatientNotificationFanOut --> NotificationDispatcher
    PatientNotificationFanOut --> PatientGuardianship : open links
    QueueDisplayDeviceAuthenticator ..|> IQueueDisplayDeviceAuthenticator
    QueueDisplayDeviceAuthenticator --> RegisteredDevice
```

- National ID and passport numbers exist only as ciphertext plus a keyed lookup hash and the last four characters. Only the patient's own profile decrypts them.
- A link created by the guardian in the app has `VerifiedByDesk = false` and `CreatedByGuardian = true`; the inpatient admission status needs a desk-verified link.

## Accounting

`Erp.Modules.Accounting`: price lists, payers, charge items and patient account entries.

```mermaid
classDiagram
    class BillableService {
        <<reference data>>
        +string ServiceType
        +string Code
        +string Name
        +BillingUnit Unit
        +Guid? DoctorUserId
        +Guid? DepartmentId
        +string? TaxCategory
        +bool IsActive
    }
    class Payer {
        <<reference data>>
        +string Name
        +PayerType PayerType
        +bool IsActive
    }
    class PriceList {
        <<aggregate, xmin>>
        +PriceListKind Kind
        +Guid? PayerId
        +Guid? BranchId
        +string Currency
        +bool IsDefault
        +PriceListStatus Status
        +SetPrice(current, service, unitPrice, by, reason, now) PriceListItem?
        +MakeDefault(by, now) void
        +ClearDefault(by, now) void
        +Archive(by, reason, now) void
    }
    class PriceListItem {
        <<history row>>
        +decimal UnitPrice
        +DateTimeOffset ValidFromUtc
        +DateTimeOffset? ValidToUtc
        +string? ChangeReason
    }
    class ChargeItem {
        <<projection of events>>
        +int ContractVersion
        +string EncounterType
        +Guid EncounterId
        +string ServiceType
        +decimal Quantity
        +decimal UnitPrice
        +decimal? ListUnitPrice
        +decimal Amount
        +string? PriceSource
        +string SettlementStatus
        +ChargeItemStatus Status
        +FromEvent(normalized, eventId, now)$ ChargeItem
        +Void(reasonCode, by, at) void
    }
    class ChargeItemVoid {
        <<kept even before the item arrives>>
        +Guid ChargeItemId
        +string ReasonCode
    }
    class PatientAccountEntry {
        +AccountEntryType EntryType
        +decimal Amount
        +string ReceiptNumber
    }
    class IPriceListReader {
        <<interface, SharedKernel>>
        +GetPriceAsync(query, ct) PriceQuote?
        +PayerExistsAsync(tenantId, payerId, ct) bool
    }
    class IRunningBillReader {
        <<interface, SharedKernel>>
        +GetUnpaidOnAccountTotalAsync(tenantId, encounterType, encounterId, ct) decimal
    }
    class ChargeableServiceContract {
        <<SharedKernel>>
        +CurrentVersion = 2
        +Normalize(evt)$ NormalizedChargeItem
    }
    class ChargeableServiceRenderedIntegrationEvent {
        <<version 2>>
        +int ContractVersion
        +Guid? ChargeItemId
        +string ServiceType
        +string? ServiceCode
        +string? EncounterType
        +Guid? EncounterId
        +decimal? Quantity
        +decimal? UnitPrice
        +decimal? ListUnitPrice
        +string? PriceSource
        +string? SettlementStatus
    }
    class ChargeableServiceVoidedIntegrationEvent {
        +Guid ChargeItemId
        +string SourceModule
        +string ReasonCode
    }
    class OutpatientCharges {
        <<HospitalBookings>>
        +Rendered(booking, tenantId, at, pricing)$
        +Refunded(bookingId, tenantId, by, at)$
    }

    PriceList "1" --> "*" PriceListItem
    PriceListItem --> BillableService
    PriceList --> Payer : payer lists
    PriceListReader ..|> IPriceListReader
    PriceListReader --> PriceList
    RunningBillReader ..|> IRunningBillReader
    RunningBillReader --> ChargeItem
    ChargeItem ..> ChargeableServiceContract : normalized by
    ChargeItem ..> ChargeableServiceRenderedIntegrationEvent : built from
    ChargeItemVoid ..> ChargeableServiceVoidedIntegrationEvent : recorded from
    OutpatientCharges ..> ChargeableServiceRenderedIntegrationEvent : publishes
    OutpatientCharges ..> ChargeableServiceVoidedIntegrationEvent : publishes on refund
```

- A price change adds a `PriceListItem` row and closes the previous one; published charge items never change. `PriceList` has an `xmin` token so concurrent price edits conflict.
- `ChargeItem` is idempotent per `ChargeItemId`; version 1 messages are read with defaults, and a void that arrives first is applied when the item arrives.
- Handlers: `ChargeableServiceRenderedHandler` and `ChargeableServiceVoidedHandler` (per-item advisory lock); `AccountingAccessGuard` checks the tenant.

## Inpatient

`Erp.Modules.Inpatient`: beds and admissions, then the clinical chart. Clinical records are append-only; a correction is a new record that references the one it corrects.

```mermaid
classDiagram
    class Ward {
        <<reference data>>
        +Guid TenantId
        +Guid BranchId
        +string Code
        +WardType WardType
        +GenderPolicy GenderPolicy
        +bool IsActive
    }
    class RoomType {
        <<reference data>>
        +string Code
        +decimal? ElectiveDepositAmount
    }
    class Room {
        <<reference data>>
        +Guid WardId
        +Guid RoomTypeId
        +string Code
    }
    class Bed {
        <<aggregate, xmin>>
        +Guid RoomId
        +string Label
        +BedStatus Status
        +Guid? ReservedForRequestId
        +DateTimeOffset? ReservedUntilUtc
        +Guid? CurrentAdmissionId
        +Reserve(requestId, until, by, now) void
        +ReleaseReservation(by, reason, now) void
        +Occupy(admissionId, requestId, by, now) void
        +Vacate(needsCleaning, by, reason, now) void
        +SetActive(isActive) void
    }
    class AdmissionRequest {
        <<aggregate, xmin>>
        +Guid PatientId
        +AdmissionSourceType SourceType
        +Guid? SourceBookingId
        +Guid AttendingDoctorUserId
        +AdmissionType AdmissionType
        +string? ClinicalReason
        +Guid? PayerId
        +AdmissionRequestStatus Status
        +Create(...)$ AdmissionRequest
        +ReserveBed(bed, until, by, now) void
        +ReleaseBed(by, reason, now) void
        +MarkAdmitted(admissionId, now) void
        +Cancel(by, reason, now) void
        +Expire(now) void
    }
    class Admission {
        <<aggregate, xmin>>
        +Guid TenantId
        +Guid BranchId
        +Guid PatientId
        +string AdmissionNumber
        +Guid AttendingDoctorUserId
        +Guid CurrentBedId
        +Guid? PayerId
        +AdmissionStatus Status
        +DischargeType? DischargeType
        +string? EarlyWarningExclusionReason
        +Admit(...)$ Admission
        +Transfer(toBed, reason, by, now) void
        +ChangeAttending(doctorId, by, now) void
        +AddCareTeamMember(userId, role, by, now) void
        +RemoveCareTeamMember(memberId, by, now) void
        +OrderDischarge(type, summary, by, now) void
        +WithdrawDischargeOrder(by, now) void
        +WriteSummary(version, content, doctor, now) void
        +Discharge(requestedType, at, by, role, now) void
        +CancelAsError(reason, window, hasClinicalRecord, ...) void
        +SetEarlyWarningExclusion(reason) void
        +IsClinicianOnTeam(userId) bool
        +IsPrimaryNurse(userId) bool
    }
    class BedStay {
        +Guid BedId
        +string RoomTypeCode
        +DateTimeOffset StartedAtUtc
        +DateTimeOffset? EndedAtUtc
        +BedStayEndReason? EndReason
    }
    class AdmissionCareTeamMember {
        +Guid UserId
        +CareTeamRole Role
        +DateTimeOffset? RemovedAtUtc
    }
    class AdmissionHistory {
        <<immutable>>
        +AdmissionHistoryAction Action
        +Guid ActorUserId
        +string ActorRole
    }
    class DischargeSummary {
        <<versioned>>
        +int Version
        +string PrimaryDiagnosisCode
        +string Summary
    }
    class StayChargeDay {
        +DateOnly StayDate
        +string RoomTypeCode
        +bool IsMinimumDay
    }
    class AdmissionDeposit {
        <<append-only>>
        +decimal Amount
        +DepositMethod Method
        +string ReceiptNumber
        +Guid? CashDrawerShiftId
    }
    class AdmissionDepositRefund {
        <<append-only>>
        +decimal Amount
        +string Reason
    }
    class InpatientSettings {
        <<per tenant>>
        +TimeOnly CensusLocalTime
        +int MinimumChargedDays
        +bool RequireElectiveDeposit
    }
    class ClinicalRecord {
        <<abstract, append-only>>
        +Guid AdmissionId
        +Guid AuthorUserId
        +string AuthorRole
        +Guid? DeviceId
        +DateTimeOffset? RecordedOnDeviceAtUtc
        +Guid? CorrectsRecordId
        +ClinicalCorrectionKind? CorrectionKind
    }
    class VitalSignsRecord {
        +int? EarlyWarningScore
        +EarlyWarningBand? EarlyWarningBand
        +string? NotScoredReason
        +ApplyScore(result) void
        +NotScored(reason) void
    }
    class EarlyWarningAlert {
        <<mutable only by acknowledgment>>
        +EarlyWarningBand Band
        +int Score
        +DateTimeOffset? AcknowledgedAtUtc
        +Open(admission, vitals, result, now)$ EarlyWarningAlert
        +Acknowledge(by, note, now) void
    }
    class MedicationOrder {
        <<aggregate, xmin>>
        +MedicationScheduleType ScheduleType
        +MedicationOrderStatus Status
        +bool IsHighAlert
        +string? PriceListCode
        +Create(...)$ MedicationOrder
        +Discontinue(by, reason, now) void
    }
    class MedicationAdministration {
        +Guid? DoseId
        +AdministrationOutcome Outcome
        +Guid? WitnessUserId
        +bool RecordedOffline
        +bool PossibleDuplicate
        +bool DuplicateAcknowledged
    }
    class MedicationSafetyFlag {
        <<mutable only by review>>
        +string Kind
        +Raise(administration, kind, now)$ MedicationSafetyFlag
        +Review(by, outcome, now) void
    }
    class ClinicalNote {
        +ClinicalNoteKind Kind
        +string Text
    }
    class ProcedureRecord {
        +string ServiceCode
        +Guid PerformedByUserId
    }
    class ConsumableUsage {
        +string ServiceCode
        +decimal Quantity
    }
    class WardTask {
        +WardTaskStatus Status
        +Complete(by, now) void
        +Cancel(by, reason, now) void
    }
    class HandoverSession {
        +HandoverStatus Status
        +Guid OutgoingNurseUserId
        +Guid ReceivingNurseUserId
        +ReplaceEntries(entries, by, now) void
        +Give(by, now) void
        +Acknowledge(by, note, now) void
    }
    class HandoverEntry {
        +string? Situation
        +string? Background
        +string? Assessment
        +string? Recommendation
    }
    class EarlyWarningScoring {
        <<service>>
        +Score(values) EarlyWarningResult
        +Escalates(band) bool
    }
    class MedicationSchedule {
        <<service>>
        +Doses(order, from, to, zone) Dose[]
        +Status(...) DoseStatus
    }
    class InpatientCareAccess {
        <<service>>
        +CanReadChart(...) bool
        +CanRecordCare(...) bool
        +CanOrder(...) bool
    }

    Ward "1" --> "*" Room
    Room "1" --> "*" Bed
    Room --> RoomType
    AdmissionRequest --> Admission : becomes
    Admission "1" --> "*" BedStay
    Admission "1" --> "*" AdmissionCareTeamMember
    Admission "1" --> "*" AdmissionHistory
    Admission "1" --> "0..1" DischargeSummary
    Admission "1" --> "*" StayChargeDay
    Admission "1" --> "*" AdmissionDeposit
    Admission "1" --> "*" AdmissionDepositRefund
    ClinicalRecord <|-- VitalSignsRecord
    ClinicalRecord <|-- MedicationAdministration
    ClinicalRecord <|-- ClinicalNote
    ClinicalRecord <|-- ProcedureRecord
    ClinicalRecord <|-- ConsumableUsage
    VitalSignsRecord "1" --> "0..1" EarlyWarningAlert
    MedicationOrder "1" --> "*" MedicationAdministration
    MedicationAdministration "1" --> "0..1" MedicationSafetyFlag
    HandoverSession "1" *-- "*" HandoverEntry
    EarlyWarningScoring ..> VitalSignsRecord : scores
    MedicationSchedule ..> MedicationOrder : derives doses
```

- Doses are derived from the order schedule (deterministic `DoseId` from order and scheduled time), not stored.
- The duplicate-dose check runs under a per-order advisory lock (`InpatientLocks.LockMedicationOrderAsync`).
- Other services: `InpatientAccessGuard` (tenant guard), `InpatientCharges` (stay days, admission fee, voids), `StayCensusRunner` and `StayCensusService` (daily census), `InpatientCashDrawerSource` (`ICashDrawerCollectionSource`), `InpatientSequences`.
- Contracts: `IOutpatientEncounterReader` (implemented by HospitalBookings), `ICashDrawerDirectory` (HospitalBookings) and `ICashDrawerCollectionSource` (Inpatient), `IUserLookupService.GetPatientBasicsAsync`.

## Integration events

All derive from `IntegrationEvent` and are written to the owning module's outbox. Contract fields live in `Erp.SharedKernel`.

| Publisher | Events |
|---|---|
| Core | `TenantProvisionedIntegrationEvent`, `TenantModulesChangedIntegrationEvent`, `SubscriptionRenewalDueIntegrationEvent`, `ConsultantStatusChangedIntegrationEvent`, `PaymentRefundedIntegrationEvent`, `PaymentConfirmationFailedIntegrationEvent`, `PatientsMergedIntegrationEvent`, `PatientMergeUndoneIntegrationEvent`, `DependentWeightRecordedIntegrationEvent` |
| Consultations | `ConsultationRequestedIntegrationEvent`, `ConsultationAcceptedIntegrationEvent`, `ConsultationRejectedIntegrationEvent`, `ConsultationExpiredIntegrationEvent`, `ConsultationPaidIntegrationEvent`, `ConsultationCancelledIntegrationEvent`, `ConsultationCompletedIntegrationEvent`, `PrescriptionIssuedIntegrationEvent` |
| HospitalBookings | `HospitalBookingPaidIntegrationEvent`, `HospitalBookingCancelledIntegrationEvent`, `HospitalBookingNoShowIntegrationEvent`, `BookingRescheduledIntegrationEvent`, `BookingsSwappedIntegrationEvent`, `OnlineBookingConfirmedIntegrationEvent`, `SelfBookedApprovalBackfillIntegrationEvent`, `HospitalVisitCompletedIntegrationEvent`, `HospitalPrescriptionChangedIntegrationEvent`, `BookingReminderDueIntegrationEvent`, `WaitlistSlotOfferedIntegrationEvent`, `ScheduleBlockConflictIntegrationEvent`, `WalkInBookingRecordedIntegrationEvent`, `ChargeableServiceRenderedIntegrationEvent`, `ChargeableServiceVoidedIntegrationEvent` |
| Inpatient | `AdmissionRequestedIntegrationEvent`, `PatientAdmittedIntegrationEvent`, `DischargeOrderedIntegrationEvent`, `InpatientDischargedIntegrationEvent`, `PatientDepositRecordedIntegrationEvent`, `PatientDepositRefundedIntegrationEvent`, `EarlyWarningEscalatedIntegrationEvent`, `MedicationDuplicateFlaggedIntegrationEvent`, `HandoverPendingIntegrationEvent`, plus the charge events above |

Consumers: Core applies payment, notification and clinical-summary events (`PrescriptionIssuedIntegrationEvent`, `HospitalVisitCompletedIntegrationEvent`, `HospitalPrescriptionChangedIntegrationEvent` update `PatientClinicalSummary`); Consultations and HospitalBookings confirm bookings and consultations from their payment events; Accounting stores charge items and deposit entries.

## Planned, not built: Inpatient

- `WardShiftAssignment` (ward, nurse, shift date and code, in-charge flag) and `InpatientCareRelationshipSource`, which would feed a shared `ICareRelationshipSource` / `ICareRelationshipReader` pair so access to the chart follows the nurse's shift instead of the interim tenant-wide nurse rule.
- `BedReservationExpiryService`, `PatientTransferredIntegrationEvent`, `AdmissionRequestExpiredIntegrationEvent`.
- `EarlyWarningPolicy` (per-tenant versioned thresholds with clinical sign-off), stored `MedicationDose` rows with an overdue job, and the downtime report.

## Planned, not built: Pharmacy marketplace

`Erp.Modules.PharmacyMarketplace` ([Architecture.md](Architecture.md) section 10, tables in [ERD.md](ERD.md)). Aggregates own the partner lifecycle, the catalog version, the order and the payout; branches, hours, staff profiles, products and offers are plain CRUD.

```mermaid
classDiagram
    class PharmacyPartner {
        <<aggregate>>
        +Guid Id "= TenantId"
        +PharmacyPartnerStatus Status
        +bool AcceptsCash
        +decimal CashDebtLimit
        +SubmitForReview(documents, branches, hasRate) void
        +Verify(actor) void
        +Reject(reason, actor) void
        +Suspend(reason, actor) void
        +Reinstate(actor) void
        +MarkDocumentsExpired() void
        +CanReceiveOrders() bool
    }
    class PharmacyBranch {
        +double Latitude
        +double Longitude
        +decimal DeliveryRadiusKm
        +decimal DeliveryFee
        +decimal MinimumOrderAmount
        +bool PickupAllowed
        +bool IsVerified
        +IsOpenAt(localTime, hours) bool
        +Covers(lat, lng) bool
    }
    class PharmacyDocument {
        +PharmacyDocumentType Type
        +DateOnly ExpiresOn
        +DocumentReviewStatus ReviewStatus
        +Approve(actor) void
        +Reject(reason, actor) void
    }
    class PharmacyStaffProfile {
        +Guid UserId
        +string Role
        +string? SyndicateNumber
    }
    class DrugCatalogVersion {
        <<aggregate>>
        +CatalogVersionStatus Status
        +bool IsDevelopmentData
        +Stage(snapshot, currentItems) void
        +Publish(actor) void
        +Discard(actor) void
    }
    class DrugCatalogItem {
        +string RegistrationNumber
        +string TradeName
        +bool IsPrescriptionOnly
        +bool IsControlled
        +bool IsColdChain
        +decimal? OfficialPrice
        +CatalogItemStatus Status
        +IsOrderableOnline() bool
    }
    class PharmacyOffer {
        +OfferKind Kind
        +decimal Price
        +bool InStock
        +CapToOfficialPrice(price) void
    }
    class PharmacyProduct {
        +ProductCategory Category
        +bool IsHiddenByPlatform
    }
    class IDrugCatalogSource {
        <<interface, SharedKernel>>
        +FetchSnapshotAsync(ct) DrugCatalogSnapshot
    }
    class PharmacyOrder {
        <<aggregate>>
        +string OrderNumber
        +Guid PatientId
        +Guid RequestedByUserId
        +PharmacyOrderSource Source
        +PharmacyOrderStatus Status
        +PharmacyPaymentMethod PaymentMethod
        +decimal Total
        +decimal CommissionPercent
        +Submit(branch, fulfillment, payment, consent, now) void
        +MapLine(lineId, catalogItem, actor) void
        +ProposeChanges(changes, actor) void
        +ApproveChanges(patient) void
        +Accept(pharmacist, deliveryFee, commissionPercent, now) void
        +Reject(reasonCode, text, pharmacist) void
        +ExpireRouting(now) void
        +MarkPaid(payment) void
        +StartPreparing() void
        +SendOut() void
        +MarkReadyForPickup() void
        +Complete(originalSeen, actor) void
        +Cancel(by, reason) void
        +FailDelivery(reason) void
    }
    class PharmacyOrderLine {
        +OrderLineKind Kind
        +Guid? PrescriptionItemId
        +int Quantity
        +decimal UnitPrice
        +OrderLineStatus LineStatus
    }
    class PharmacyOrderRouting {
        +int Attempt
        +DateTimeOffset ConsentedAtUtc
        +RoutingOutcome Outcome
    }
    class PrescriptionFill {
        +string SourceModule
        +Guid PrescriptionItemId
        +Release(now) void
    }
    class PharmacyOrderPayment {
        +PaymentStatus Status
        +decimal Amount
        +ClaimRefund() bool
    }
    class PharmacyLedgerEntry {
        <<append-only>>
        +PharmacyLedgerEntryType EntryType
        +decimal Amount
        +LedgerEntryState State
    }
    class PharmacyLedger {
        <<service>>
        +RecordCompletedOrderAsync(order, ct) void
        +AvailableBalanceAsync(partnerId, ct) decimal
        +CashDebtAsync(partnerId, ct) decimal
        +IsCashPausedAsync(partnerId, ct) bool
    }
    class PharmacyPayoutRunner {
        <<hosted, weekly>>
    }
    class IPrescriptionReader {
        <<interface, SharedKernel composite>>
        +GetForPatientAsync(patientId, prescriptionId, ct) PrescriptionForOrdering?
    }

    PharmacyPartner "1" --> "*" PharmacyBranch
    PharmacyPartner "1" --> "*" PharmacyDocument
    PharmacyPartner "1" --> "*" PharmacyStaffProfile
    PharmacyPartner "1" --> "*" PharmacyProduct
    PharmacyBranch "1" --> "*" PharmacyOffer
    PharmacyOffer --> DrugCatalogItem
    PharmacyOffer --> PharmacyProduct
    DrugCatalogVersion ..> DrugCatalogItem : publishes
    PharmacyOrder "1" --> "*" PharmacyOrderLine
    PharmacyOrder "1" --> "*" PharmacyOrderRouting
    PharmacyOrder "1" --> "0..1" PharmacyOrderPayment
    PharmacyOrderLine "1" --> "0..1" PrescriptionFill
    PharmacyLedger --> PharmacyLedgerEntry
    PharmacyPayoutRunner --> PharmacyLedger
    PharmacyPayoutRunner --> IPayoutGateway
    PharmacyOrder ..> IPrescriptionReader : validated by handlers
```

Planned enums:

| Enum | Values |
|---|---|
| `PharmacyPartnerStatus` | `PendingDocuments`, `UnderReview`, `Active`, `Rejected`, `Suspended`, `DocumentsExpired` |
| `PharmacyDocumentType` | `CommercialRegistration`, `TaxCard`, `EdaPharmacyLicense`, `PharmacistInChargeSyndicateCard` |
| `DocumentReviewStatus` | `Pending`, `Approved`, `Rejected` |
| `CatalogVersionStatus` | `Staged`, `Published`, `Discarded`, `Superseded` |
| `CatalogImportOutcome` | `New`, `Changed`, `PriceChanged`, `Unchanged`, `Withdrawn`, `Invalid` |
| `CatalogItemStatus` | `Active`, `Withdrawn` |
| `OfferKind` | `CatalogItem`, `Product` |
| `ProductCategory` | `SkinCare`, `Cosmetics`, `Supplements`, `BabyCare`, `MedicalDevices`, `MedicalSupplies`, `PersonalCare`, `Other` |
| `PharmacyOrderSource` | `Prescription`, `PrescriptionPhoto`, `Products` |
| `PharmacyOrderStatus` | `Draft`, `AwaitingPharmacy`, `SubstitutionProposed`, `PharmacyChoiceRequired`, `Accepted`, `AwaitingPayment`, `Preparing`, `OutForDelivery`, `ReadyForPickup`, `Delivered`, `PickedUp`, `CancelledByPatient`, `CancelledByPharmacy`, `PaymentExpired`, `DeliveryFailed`, `PickupExpired` |
| `Fulfillment` | `Delivery`, `Pickup` |
| `PharmacyPaymentMethod` | `Cash`, `Card` |
| `OrderLineKind` | `CatalogItem`, `Product`, `ToBeConfirmed` |
| `OrderLineStatus` | `Requested`, `Confirmed`, `SubstitutionProposed`, `Removed`, `Unavailable` |
| `RoutingOutcome` | `Open`, `Accepted`, `Rejected`, `Expired`, `Declined`, `Cancelled` |
| `PharmacyRejectReason` | `OutOfStock`, `InvalidPrescription`, `PrescriptionUnreadable`, `OutsideDeliveryArea`, `Other` |
| `PharmacyLedgerEntryType` | `CardSale`, `CardCommission`, `CashCommission`, `RefundReversal`, `CommissionReversal`, `Payout`, `PayoutReturned`, `DebtSettlement`, `Adjustment` |
| `PharmacyPayoutStatus` | `Processing`, `Paid`, `Failed`, `RequiresManualReview` |
| Payout account method (text) | `BankTransfer`, `Wallet` |
| Order payment status (text) | `Pending`, `Paid`, `Refunding`, `Refunded`, `RequiresManualReview` |

Planned audit actions: `CreatePharmacyPartner`, `ChangePharmacyPartnerStatus`, `ReviewPharmacyDocument`, `ChangePharmacyCommissionRate`, `ChangePharmacyBranch`, `ChangePharmacyStaff`, `ImportDrugCatalog`, `PublishDrugCatalogVersion`, `HidePharmacyProduct`, `ReviewPharmacyOrder`, `ProposePharmacySubstitution`, `AcceptPharmacyOrder`, `RejectPharmacyOrder`, `CancelPharmacyOrder`, `ReadPharmacyPrescription`, `ChangePharmacyDebtLimit`, `RecordPharmacyDebtSettlement`, `AdjustPharmacyLedger`, `ChangePharmacyPayoutAccount`, `ResolvePharmacyPayout`, `ChangePharmacyPayoutHold`.

Shared code: `PayoutSchedule` (week boundaries and run time) and `AppendOnlyTriggerSql` (ledger trigger body parameterized by table and allowed transition) live in `Erp.SharedKernel`. SharedKernel constants: `Roles.PharmacyOwner`, `Roles.PharmacyPharmacist`, `Roles.PharmacyAssistant`, `ModuleNames.PharmacyMarketplace`, `MediaScopeTypes.PharmacyDocuments`, `PharmacyProducts`, `PharmacyOrder`. Records: `DrugCatalogSnapshot(SourceName, SourceVersionLabel, EffectiveDate, IsDevelopmentData, Records)`, `DrugCatalogRecord(RegistrationNumber, TradeName, ActiveIngredients, Strength, DosageForm, PackSize, Manufacturer, IsOtc, IsControlled, ControlledSchedule, IsColdChain, OfficialPrice)`, `PrescriptionForOrdering(PrescriptionId, SourceModule, Number, IssuedAtUtc, PatientId, PrescriberName, PrescriberSpecialty, Items)`.

## Planned, not built: Hospital pharmacy and inventory

`Erp.Modules.Pharmacy` ([Architecture.md](Architecture.md) section 11). Aggregates own every state transition; stores, suppliers and settings are plain CRUD. Roles: `PharmacyManager`, `HospitalPharmacist`, `StoreKeeper`.

```mermaid
classDiagram
    class Store {
        +Guid BranchId
        +StoreType Type
        +Guid? WardId
        +bool HoldsControlledDrugs
        +bool AllowsPatientIssue
    }
    class StockItem {
        +ItemKind Kind
        +Guid? DrugCatalogItemId
        +string BaseUnit
        +bool IsControlled
        +bool EmptyReturnRequired
        +string? ChargeServiceCode
        +decimal AverageCost
        +ToBase(unit, qty) decimal
        +ApplyReceiptCost(qty, unitCost) void
    }
    class Batch {
        +string BatchNumber
        +DateOnly ExpiryDate
        +bool IsQuarantined
        +IsIssuable(today) bool
    }
    class StockService {
        +Decrement(store, item, qty, movement, source) BatchPick[]
        +Increment(store, item, batch, qty, movement, source) void
    }
    class FefoPicker {
        +Pick(balances, qty, today) BatchPick[]
    }
    class PurchaseOrder {
        +PurchaseOrderStatus Status
        +Approve(user) void
        +RegisterReceipt(lines) void
        +Cancel(user) void
    }
    class GoodsReceipt {
        +Post(user) void
    }
    class Transfer {
        +TransferStatus Status
        +Dispatch(user) void
        +Receive(user, lines) void
        +Cancel(user) void
    }
    class WardRequisition {
        +RequisitionStatus Status
        +Approve(user, lines, emptiesAvailable) void
        +Dispatch(user) void
        +Receive(user) void
        +Reject(user, reason) void
    }
    class PatientIssue {
        +Guid ChargeItemId
        +Return(qty, user) void
        +Reverse(reason) void
    }
    class EmptyReturn {
        +EmptyKind Kind
        +Confirm(pharmacist) void
        +Dispute(pharmacist, reason) void
    }
    class ControlledRegister {
        +Append(movement, witness) ControlledRegisterEntry
        +RecordBalanceCheck(counted, witness) void
    }
    class StockCount {
        +StockCountStatus Status
        +EnterCount(lines) void
        +Approve(user) void
        +Reject(user, reason) void
    }
    class StockAdjustment {
        +AdjustmentReason Reason
        +Approve(user) void
        +Post() void
    }
    class AdministrationDeductionHandler

    StockItem "1" --> "*" Batch
    Store "1" --> "*" StockBalance
    StockService --> FefoPicker
    GoodsReceipt --> StockService
    Transfer --> StockService
    WardRequisition --> StockService
    PatientIssue --> StockService
    StockCount --> StockService
    StockAdjustment --> StockService
    StockService --> ControlledRegister : controlled items
    AdministrationDeductionHandler --> StockService
    AdministrationDeductionHandler --> PatientIssue
    AdministrationDeductionHandler ..> IPriceListReader
    StockChargingPolicy ..|> IStockChargingPolicy
    StockItem ..> IDrugCatalogReader : medicines
```

Planned enums:

| Enum | Values |
|---|---|
| `StoreType` | `MainStore`, `Pharmacy`, `WardStore`, `DepartmentStore` |
| `ItemKind` | `Medicine`, `MedicalSupply` |
| `StockMovementType` (`MovementType`) | `Receipt`, `SupplierReturn`, `TransferOut`, `TransferIn`, `IssueToWard`, `IssueToPatient`, `PatientReturn`, `AdministrationDeduction`, `ConsumableDeduction`, `AdjustmentIn`, `AdjustmentOut`, `CountVariance`, `WriteOffExpired`, `WriteOffDamaged`, `Destruction`, `StockShortfall` |
| `PurchaseOrderStatus` | `Draft`, `Approved`, `PartiallyReceived`, `Received`, `Cancelled` |
| `GoodsReceiptStatus` | `Draft`, `Posted` |
| `TransferStatus` | `Draft`, `Dispatched`, `Received`, `Cancelled` |
| `RequisitionStatus` | `Submitted`, `Approved`, `Dispatched`, `Received`, `Rejected` |
| `PatientIssueStatus` | `Posted`, `Returned`, `Reversed` |
| `PatientIssueSourceType` | `Manual`, `MedicationAdministration`, `ConsumableUsage` |
| `EmptyKind` | `Empty`, `BrokenWitnessed`, `WastageWitnessed` |
| `EmptyReturnStatus` | `Recorded`, `Confirmed`, `Disputed` |
| `StockCountStatus` | `Open`, `Counted`, `Approved`, `Rejected` |
| `AdjustmentReason` | `Damaged`, `Expired`, `Lost`, `FoundSurplus`, `DataCorrection`, `InTransitLoss` |
| `AdjustmentStatus` | `Draft`, `Approved`, `Posted` |
| `ControlledDiscrepancyStatus` | `Open`, `Resolved` |
| `SupplierReturnReason` | `Expired`, `Damaged`, `Recall`, `WrongItem` |

Planned audit actions: `ChangePharmacyStore`, `ChangeStockItem`, `ChangeSupplier`, `ApprovePurchaseOrder`, `PostGoodsReceipt`, `PostSupplierReturn`, `PostTransfer`, `ApproveWardRequisition`, `OverrideEmptiesRule`, `IssueToPatient`, `ConfirmEmptyReturn`, `ApproveStockCount`, `ApproveStockAdjustment`, `RecordControlledMovement`, `ResolveControlledDiscrepancy`, `DestroyControlledStock`, `PrintControlledRegister`, `ReadPatientStockIssues`, `ChangePharmacySettings`.

SharedKernel contracts: `IDrugCatalogReader` (`SearchAsync`, `GetAsync(id)` returning `DrugCatalogItemSummary(Id, TradeName, Strength, DosageForm, IsControlled, IsPrescriptionOnly, Status)`); `IStockChargingPolicy.IsStockChargedAsync(tenantId, wardId, ct)` with a default `NotStockCharged` implementation registered when the module is absent.
