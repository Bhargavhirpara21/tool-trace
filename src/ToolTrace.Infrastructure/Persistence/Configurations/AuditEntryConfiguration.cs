using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.EntityType).HasMaxLength(100).IsRequired();
        builder.Property(a => a.EntityId).HasMaxLength(64).IsRequired();
        builder.Property(a => a.Action).HasConversion<string>().HasMaxLength(20);

        // nvarchar(max): a change set has no natural upper bound.
        builder.Property(a => a.ChangesJson);

        // FK to AspNetUsers (WP1.3); 450 = Identity's key length.
        // Restrict: the audit trail keeps naming its actor.
        builder.Property(a => a.UserId).HasMaxLength(WellKnownUserIds.MaxLength).IsRequired();
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(a => a.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // FR-9.2 filters: "history of this entity" and "what happened in this date range".
        builder.HasIndex(a => new { a.EntityType, a.EntityId, a.TimestampUtc }, "IX_AuditEntries_Entity");
        builder.HasIndex(a => a.TimestampUtc);
        builder.HasIndex(a => new { a.EntityType, a.TimestampUtc }, "IX_AuditEntries_EntityType_TimestampUtc");

        // "Did the save with this id commit?" is asked after a transient failure during commit, before a retry.
        builder.HasIndex(a => a.OperationId);
    }
}
