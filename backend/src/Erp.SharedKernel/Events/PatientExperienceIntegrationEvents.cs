using Erp.SharedKernel.Messaging;

namespace Erp.SharedKernel.Events;

// Core to every module holding patient records: the source patient's records at the merging tenant now belong to the
// target patient. The receiving module records every row it moves, so the undo event moves exactly those rows back.
// KeptSourceAdmissionIds are the source's open admissions when the target also had one at merge time: Inpatient leaves
// them on the source and Accounting leaves their charges and account entries there too (null on messages written before
// the field existed).
public sealed record PatientsMergedIntegrationEvent(
    Guid MergeId,
    Guid TenantId,
    Guid SourcePatientId,
    Guid TargetPatientId,
    Guid MergedByUserId,
    DateTimeOffset MergedAtUtc,
    IReadOnlyList<Guid>? KeptSourceAdmissionIds = null) : IntegrationEvent;

public sealed record PatientMergeUndoneIntegrationEvent(
    Guid MergeId,
    Guid TenantId,
    Guid SourcePatientId,
    Guid TargetPatientId,
    Guid UndoneByUserId,
    DateTimeOffset UndoneAtUtc) : IntegrationEvent;

// HospitalBookings to Core: an online booking made in the app (paid or a free follow-up) was confirmed. Core records the
// patient's approval of the tenant for cross-tenant history (source SelfBooked), which the patient can revoke.
public sealed record OnlineBookingConfirmedIntegrationEvent(
    Guid BookingId,
    Guid PatientId,
    Guid TenantId,
    Guid? BookedByUserId,
    DateTimeOffset ConfirmedAtUtc) : IntegrationEvent;

// HospitalBookings to Core, written once by a data migration: the patient (or a guardian) has an online booking at the
// tenant that was confirmed at some point. Core turns it into a SelfBooked approval unless the patient already has an
// active approval of another source or once revoked the tenant in the app; unlike a live confirmation, a backfill never
// overrides the patient's own revocation.
public sealed record SelfBookedApprovalBackfillIntegrationEvent(
    Guid PatientId,
    Guid TenantId) : IntegrationEvent;

// HospitalBookings to Core: the desk recorded a walk-in. When the patient has not approved the tenant for cross-tenant
// history, Core tells the patient (and linked guardians) in the app how to approve it.
public sealed record WalkInBookingRecordedIntegrationEvent(
    Guid BookingId,
    Guid PatientId,
    Guid TenantId,
    Guid HospitalCenterId,
    DateTimeOffset RecordedAtUtc) : IntegrationEvent;

// HospitalBookings to Core: a reminder is due for a confirmed booking. The tokens are signed, single-purpose links bound
// to this booking (confirm attendance, cancel under the normal refund rules) that expire at the scheduled start.
public sealed record BookingReminderDueIntegrationEvent(
    Guid BookingId,
    Guid PatientId,
    Guid TenantId,
    Guid HospitalCenterId,
    DateTimeOffset ScheduledStartUtc,
    string ConfirmToken,
    string CancelToken,
    DateTimeOffset TokensExpireAtUtc) : IntegrationEvent;

// HospitalBookings to Core: a released slot is held for the first eligible waitlisted patient until OfferExpiresAtUtc;
// paying the pending booking through the normal online booking flow accepts it.
public sealed record WaitlistSlotOfferedIntegrationEvent(
    Guid WaitlistEntryId,
    Guid PatientId,
    Guid TenantId,
    Guid HospitalCenterId,
    Guid SlotId,
    Guid BookingId,
    DateTimeOffset SlotStartUtc,
    DateTimeOffset OfferExpiresAtUtc) : IntegrationEvent;

// HospitalBookings to Core: a new vacation or holiday covers bookings that already exist. They are never cancelled
// automatically; the tenant's front desk and the doctor are told to reschedule them.
public sealed record ScheduleBlockConflictIntegrationEvent(
    Guid BlockId,
    Guid TenantId,
    Guid? HospitalCenterId,
    Guid? DoctorUserId,
    IReadOnlyList<Guid> AffectedBookingIds,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc) : IntegrationEvent;
