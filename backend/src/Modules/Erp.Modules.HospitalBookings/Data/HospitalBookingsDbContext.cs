using Erp.Modules.HospitalBookings.Data.Configurations;
using Erp.Modules.HospitalBookings.Entities;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.HospitalBookings.Data;

public class HospitalBookingsDbContext : DbContext
{
    public HospitalBookingsDbContext(DbContextOptions<HospitalBookingsDbContext> options) : base(options) { }

    public DbSet<HospitalCenter> HospitalCenters => Set<HospitalCenter>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<PractitionerScheduleSlot> ScheduleSlots => Set<PractitionerScheduleSlot>();
    public DbSet<HospitalBooking> Bookings => Set<HospitalBooking>();
    public DbSet<BookingHistory> BookingHistories => Set<BookingHistory>();
    public DbSet<BookingNotification> BookingNotifications => Set<BookingNotification>();
    public DbSet<ClinicalVisit> ClinicalVisits => Set<ClinicalVisit>();
    public DbSet<VisitPrescription> VisitPrescriptions => Set<VisitPrescription>();
    public DbSet<VisitPrescriptionItem> VisitPrescriptionItems => Set<VisitPrescriptionItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema("hospital_bookings");

        modelBuilder.ApplyConfiguration(new HospitalCenterConfiguration());
        modelBuilder.ApplyConfiguration(new DepartmentConfiguration());
        modelBuilder.ApplyConfiguration(new PractitionerScheduleSlotConfiguration());
        modelBuilder.ApplyConfiguration(new HospitalBookingConfiguration());
        modelBuilder.ApplyConfiguration(new BookingHistoryConfiguration());
        modelBuilder.ApplyConfiguration(new BookingNotificationConfiguration());
        modelBuilder.ApplyConfiguration(new ClinicalVisitConfiguration());
        modelBuilder.ApplyConfiguration(new VisitPrescriptionConfiguration());
        modelBuilder.ApplyConfiguration(new VisitPrescriptionItemConfiguration());
    }
}
