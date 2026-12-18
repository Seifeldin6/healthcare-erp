using Erp.SharedKernel.Messaging;
using Erp.SharedKernel.Patients;
using Erp.Modules.Consultations.Data.Configurations;
using Erp.Modules.Consultations.Entities;
using Microsoft.EntityFrameworkCore;

namespace Erp.Modules.Consultations.Data;

public class ConsultationsDbContext : DbContext
{
    public ConsultationsDbContext(DbContextOptions<ConsultationsDbContext> options) : base(options) { }

    public DbSet<ConsultantProfile> ConsultantProfiles => Set<ConsultantProfile>();
    public DbSet<AvailabilitySlot> AvailabilitySlots => Set<AvailabilitySlot>();
    public DbSet<HerbsCatalog> HerbsCatalog => Set<HerbsCatalog>();
    public DbSet<Consultation> Consultations => Set<Consultation>();
    public DbSet<ChatRoom> ChatRooms => Set<ChatRoom>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<VideoSession> VideoSessions => Set<VideoSession>();
    public DbSet<Prescription> Prescriptions => Set<Prescription>();
    public DbSet<PrescriptionItem> PrescriptionItems => Set<PrescriptionItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasDefaultSchema("consultations");
        modelBuilder.ApplyMessagingTables();
        modelBuilder.ApplyPatientRecordMoves();

        modelBuilder.ApplyConfiguration(new ConsultantProfileConfiguration());
        modelBuilder.ApplyConfiguration(new AvailabilitySlotConfiguration());
        modelBuilder.ApplyConfiguration(new HerbsCatalogConfiguration());
        modelBuilder.ApplyConfiguration(new ConsultationConfiguration());
        modelBuilder.ApplyConfiguration(new ChatRoomConfiguration());
        modelBuilder.ApplyConfiguration(new ChatMessageConfiguration());
        modelBuilder.ApplyConfiguration(new VideoSessionConfiguration());
        modelBuilder.ApplyConfiguration(new PrescriptionConfiguration());
        modelBuilder.ApplyConfiguration(new PrescriptionItemConfiguration());
    }
}
