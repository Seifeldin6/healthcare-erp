using Erp.Modules.HospitalBookings.Entities;
using Erp.Modules.HospitalBookings.Enums;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Data;

public static class HospitalBookingsDbSeeder
{
    public static readonly Guid DefaultTenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid DefaultHospitalCenterId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    public static readonly Guid DefaultCardiologyDepartmentId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    public static readonly Guid DefaultOrthopedicsDepartmentId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    public static readonly Guid DefaultDoctorUserId = Guid.Parse("88888888-8888-8888-8888-888888888888");

    public static async Task SeedAsync(HospitalBookingsDbContext db, CancellationToken ct = default)
    {
        if (!await db.HospitalCenters.AnyAsync(h => h.Id == DefaultHospitalCenterId, ct))
        {
            var center = HospitalCenter.Create(
                DefaultHospitalCenterId,
                DefaultTenantId,
                name: "GreenLife Specialist Hospital",
                centerType: HospitalCenterType.Hospital,
                address: "15 El-Tahrir St, Cairo",
                phone: "+20225550100",
                allowReceptionRescheduleOrSwap: false);

            db.HospitalCenters.Add(center);
            await db.SaveChangesAsync(ct);
        }

        if (!await db.Departments.AnyAsync(d => d.Id == DefaultCardiologyDepartmentId, ct))
        {
            db.Departments.Add(Department.Create(
                DefaultCardiologyDepartmentId,
                DefaultHospitalCenterId,
                name: "Cardiology Clinic",
                specialty: "Cardiology",
                roomNumber: "C-101"));
            await db.SaveChangesAsync(ct);
        }

        if (!await db.Departments.AnyAsync(d => d.Id == DefaultOrthopedicsDepartmentId, ct))
        {
            db.Departments.Add(Department.Create(
                DefaultOrthopedicsDepartmentId,
                DefaultHospitalCenterId,
                name: "Orthopedics Clinic",
                specialty: "Orthopedics",
                roomNumber: "O-204"));
            await db.SaveChangesAsync(ct);
        }
    }
}
