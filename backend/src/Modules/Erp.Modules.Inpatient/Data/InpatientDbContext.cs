using Erp.Modules.Inpatient.Entities;
using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Patients;
using Erp.SharedKernel.Sync;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Inpatient.Data;

public class InpatientDbContext : DbContext
{
    public const string Schema = "inpatient";

    public InpatientDbContext(DbContextOptions<InpatientDbContext> options) : base(options) { }

    public DbSet<RoomType> RoomTypes => Set<RoomType>();
    public DbSet<Ward> Wards => Set<Ward>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Bed> Beds => Set<Bed>();
    public DbSet<BedStatusHistory> BedStatusHistory => Set<BedStatusHistory>();
    public DbSet<InpatientSettings> Settings => Set<InpatientSettings>();
    public DbSet<AdmissionRequest> AdmissionRequests => Set<AdmissionRequest>();
    public DbSet<Admission> Admissions => Set<Admission>();
    public DbSet<BedStay> BedStays => Set<BedStay>();
    public DbSet<AdmissionCareTeamMember> CareTeamMembers => Set<AdmissionCareTeamMember>();
    public DbSet<AdmissionHistory> AdmissionHistory => Set<AdmissionHistory>();
    public DbSet<DischargeSummary> DischargeSummaries => Set<DischargeSummary>();
    public DbSet<StayChargeDay> StayChargeDays => Set<StayChargeDay>();
    public DbSet<AdmissionDeposit> Deposits => Set<AdmissionDeposit>();
    public DbSet<AdmissionDepositRefund> DepositRefunds => Set<AdmissionDepositRefund>();
    public DbSet<AdmissionCounter> AdmissionCounters => Set<AdmissionCounter>();
    public DbSet<DepositReceiptCounter> DepositReceiptCounters => Set<DepositReceiptCounter>();
    public DbSet<VitalSignsRecord> VitalSigns => Set<VitalSignsRecord>();
    public DbSet<EarlyWarningAlert> EarlyWarningAlerts => Set<EarlyWarningAlert>();
    public DbSet<MedicationOrder> MedicationOrders => Set<MedicationOrder>();
    public DbSet<MedicationAdministration> MedicationAdministrations => Set<MedicationAdministration>();
    public DbSet<MedicationSafetyFlag> MedicationSafetyFlags => Set<MedicationSafetyFlag>();
    public DbSet<ClinicalNote> ClinicalNotes => Set<ClinicalNote>();
    public DbSet<HandoverSession> HandoverSessions => Set<HandoverSession>();
    public DbSet<HandoverEntry> HandoverEntries => Set<HandoverEntry>();
    public DbSet<ProcedureRecord> Procedures => Set<ProcedureRecord>();
    public DbSet<ConsumableUsage> Consumables => Set<ConsumableUsage>();
    public DbSet<WardTask> WardTasks => Set<WardTask>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.ApplyMessagingTables();
        modelBuilder.ApplyPatientRecordMoves();
        modelBuilder.HasSyncSequence(Schema);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InpatientDbContext).Assembly);
    }
}
