using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Erp.Modules.HospitalBookings.Data.Migrations
{
    /// <inheritdoc />
    public partial class HospitalCenterTenantDropDefault : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // HospitalCenterTenantRequired left an empty-GUID column default that the model never declared.
            migrationBuilder.Sql("""ALTER TABLE hospital_bookings.hospital_centers ALTER COLUMN "TenantId" DROP DEFAULT;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""ALTER TABLE hospital_bookings.hospital_centers ALTER COLUMN "TenantId" SET DEFAULT '00000000-0000-0000-0000-000000000000';""");
        }
    }
}
