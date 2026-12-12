using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class BackfillSelfBookedApprovals : Migration
    {
        // Review P-01: Core now records a SelfBooked approval when an online booking is confirmed. Existing confirmed,
        // checked-in or completed online bookings get the same event through this module's own outbox (one per patient and
        // tenant), so Core writes their rows through its inbox; no cross-schema write.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO hospital_bookings.outbox_messages ("Id", "EventType", "Payload", "OccurredAtUtc", "Status", "Attempts", "NextAttemptAtUtc")
                SELECT e.id,
                       'Erp.SharedKernel.Events.OnlineBookingConfirmedIntegrationEvent, Erp.SharedKernel',
                       jsonb_build_object('EventId', e.id, 'BookingId', e.booking_id, 'PatientId', e.patient_id, 'TenantId', e.tenant_id,
                                          'BookedByUserId', NULL, 'ConfirmedAtUtc', now()),
                       now(), 'Pending', 0, now()
                FROM (
                    SELECT gen_random_uuid() AS id, x.*
                    FROM (
                        SELECT DISTINCT ON (b."PatientId", h."TenantId") b."Id" AS booking_id, b."PatientId" AS patient_id, h."TenantId" AS tenant_id
                        FROM hospital_bookings.bookings b
                        JOIN hospital_bookings.hospital_centers h ON h."Id" = b."HospitalCenterId"
                        WHERE b."BookingType" = 'Online' AND NOT b."IsDeleted" AND b."Status" IN ('Confirmed', 'CheckedIn', 'Completed')
                        ORDER BY b."PatientId", h."TenantId", b."Id"
                    ) x
                ) e;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
