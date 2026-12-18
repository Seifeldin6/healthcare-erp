using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Sync;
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
    public DbSet<QueueCounter> QueueCounters => Set<QueueCounter>();
    public DbSet<BookingHistory> BookingHistories => Set<BookingHistory>();
    public DbSet<ClinicalVisit> ClinicalVisits => Set<ClinicalVisit>();
    public DbSet<VisitPrescription> VisitPrescriptions => Set<VisitPrescription>();
    public DbSet<VisitPrescriptionItem> VisitPrescriptionItems => Set<VisitPrescriptionItem>();
    public DbSet<BookingCareAssignment> BookingCareAssignments => Set<BookingCareAssignment>();
    public DbSet<CashDrawerShift> CashDrawerShifts => Set<CashDrawerShift>();
    public DbSet<ReceiptCounter> ReceiptCounters => Set<ReceiptCounter>();
    public DbSet<DoctorWorkingHours> DoctorWorkingHours => Set<DoctorWorkingHours>();
    public DbSet<ScheduleBlock> ScheduleBlocks => Set<ScheduleBlock>();
    public DbSet<WaitlistEntry> WaitlistEntries => Set<WaitlistEntry>();
    public DbSet<DoctorFollowUpPolicy> DoctorFollowUpPolicies => Set<DoctorFollowUpPolicy>();
    public DbSet<VisitFeedback> VisitFeedback => Set<VisitFeedback>();
    public DbSet<PatientMergeMove> PatientMergeMoves => Set<PatientMergeMove>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema("hospital_bookings");
        modelBuilder.ApplyMessagingTables();
        modelBuilder.HasSyncSequence("hospital_bookings");

        modelBuilder.ApplyConfiguration(new HospitalCenterConfiguration());
        modelBuilder.ApplyConfiguration(new DepartmentConfiguration());
        modelBuilder.ApplyConfiguration(new PractitionerScheduleSlotConfiguration());
        modelBuilder.ApplyConfiguration(new HospitalBookingConfiguration());
        modelBuilder.ApplyConfiguration(new BookingHistoryConfiguration());
        modelBuilder.ApplyConfiguration(new ClinicalVisitConfiguration());
        modelBuilder.ApplyConfiguration(new VisitPrescriptionConfiguration());
        modelBuilder.ApplyConfiguration(new VisitPrescriptionItemConfiguration());
        modelBuilder.ApplyConfiguration(new QueueCounterConfiguration());
        modelBuilder.ApplyConfiguration(new BookingCareAssignmentConfiguration());
        modelBuilder.ApplyConfiguration(new CashDrawerShiftConfiguration());
        modelBuilder.ApplyConfiguration(new ReceiptCounterConfiguration());
        modelBuilder.ApplyConfiguration(new DoctorWorkingHoursConfiguration());
        modelBuilder.ApplyConfiguration(new ScheduleBlockConfiguration());
        modelBuilder.ApplyConfiguration(new WaitlistEntryConfiguration());
        modelBuilder.ApplyConfiguration(new DoctorFollowUpPolicyConfiguration());
        modelBuilder.ApplyConfiguration(new VisitFeedbackConfiguration());
        modelBuilder.ApplyConfiguration(new PatientMergeMoveConfiguration());
    }
}
