using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Inspections;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

internal sealed class InspectionRecordConfiguration : IEntityTypeConfiguration<InspectionRecord>
{
    public void Configure(EntityTypeBuilder<InspectionRecord> builder)
    {
        builder.ToTable("InspectionRecords");
        builder.HasKey(i => i.Id);

        // Same precision as Tool.CurrentWear, so an inspection value copies across without rounding.
        builder.Property(i => i.MeasuredWear).HasPrecision(6, 3);
        builder.Property(i => i.Notes).HasMaxLength(2000);

        // FK to AspNetUsers (WP1.3); 450 = Identity's key length.
        // Restrict: who measured stays part of the inspection record.
        builder.Property(i => i.MeasuredByUserId).HasMaxLength(WellKnownUserIds.MaxLength).IsRequired();
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(i => i.MeasuredByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Measurement history is evidence: it must outlive any attempt to delete the tool.
        builder.HasOne(i => i.Tool)
            .WithMany(t => t.Inspections)
            .HasForeignKey(i => i.ToolId)
            .OnDelete(DeleteBehavior.Restrict);

        // FR-6.2: history per tool, newest first. Also serves as the index for the ToolId foreign key.
        builder.HasIndex(i => new { i.ToolId, i.MeasuredAtUtc }, "IX_InspectionRecords_ToolId_MeasuredAtUtc")
            .IsDescending(false, true);
    }
}
