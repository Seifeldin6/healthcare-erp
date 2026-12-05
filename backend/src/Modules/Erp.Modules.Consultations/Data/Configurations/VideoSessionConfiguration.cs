using Erp.Modules.Consultations.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Erp.Modules.Consultations.Data.Configurations;

public class VideoSessionConfiguration : IEntityTypeConfiguration<VideoSession>
{
    public void Configure(EntityTypeBuilder<VideoSession> builder)
    {
        builder.ToTable("video_sessions", "consultations");

        builder.HasKey(v => v.Id);

        builder.Property(v => v.Id)
            .ValueGeneratedNever();

        builder.Property(v => v.ConsultationId)
            .IsRequired();

        builder.HasIndex(v => v.ConsultationId);

        builder.Property(v => v.TriggeredByConsultantUserId)
            .IsRequired();

        builder.HasIndex(v => v.TriggeredByConsultantUserId);

        builder.Property(v => v.ProviderType)
            .IsRequired()
            .HasConversion<string>();

        builder.Property(v => v.ExternalRoomName)
            .IsRequired()
            .HasMaxLength(512);

        builder.Property(v => v.SessionStatus)
            .IsRequired()
            .HasConversion<string>();

        builder.Property(v => v.StartedAtUtc)
            .HasColumnType("timestamptz");

        builder.Property(v => v.EndedAtUtc)
            .HasColumnType("timestamptz");

        builder.Property(v => v.DurationSeconds);
    }
}
