using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class BackfillSelfBookedApprovalsFromOnlineBookings : Migration
    {
        // Grandfathered cross-tenant history approvals are retired in Core. A tenant where the patient (or a guardian) made an
        // online booking that was confirmed at some point keeps its access: one backfill event per patient and tenant goes
        // through this module's outbox, and Core records a SelfBooked approval through its inbox unless the patient revoked
        // the tenant in the app. An online booking counts when it is confirmed, checked in, completed or a no-show, or when
        // its history shows the payment confirmation (later cancelled or refunded); a hold that expired unpaid does not.
        public const string Sql = """
            INSERT INTO hospital_bookings.outbox_messages ("Id", "EventType", "Payload", "OccurredAtUtc", "Status", "Attempts", "NextAttemptAtUtc")
            SELECT e.id,
                   'Erp.SharedKernel.Events.SelfBookedApprovalBackfillIntegrationEvent, Erp.SharedKernel',
                   jsonb_build_object('EventId', e.id, 'PatientId', e.patient_id, 'TenantId', e.tenant_id),
                   now(), 'Pending', 0, now()
            FROM (
                SELECT gen_random_uuid() AS id, x.patient_id, x.tenant_id
                FROM (
                    SELECT DISTINCT b."PatientId" AS patient_id, h."TenantId" AS tenant_id
                    FROM hospital_bookings.bookings b
                    JOIN hospital_bookings.hospital_centers h ON h."Id" = b."HospitalCenterId"
                    WHERE b."BookingType" = 'Online' AND NOT b."IsDeleted"
                      AND (b."Status" IN ('Confirmed', 'CheckedIn', 'Completed', 'NoShow')
                           OR EXISTS (SELECT 1 FROM hospital_bookings.booking_histories bh
                                      WHERE bh."BookingId" = b."Id" AND bh."ActionType" = 'PaymentConfirmed' AND NOT bh."IsDeleted"))
                ) x
            ) e;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(Sql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
