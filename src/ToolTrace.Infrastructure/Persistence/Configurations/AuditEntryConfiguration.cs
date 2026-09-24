using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Users;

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

        // No FK yet: AspNetUsers arrives in WP1.3, which adds the constraint.
        builder.Property(a => a.UserId).HasMaxLength(WellKnownUserIds.MaxLength).IsRequired();

        // FR-9.2 filters: "history of this entity" and "what happened in this date range".
        builder.HasIndex(a => new { a.EntityType, a.EntityId, a.TimestampUtc }, "IX_AuditEntries_Entity");
        builder.HasIndex(a => a.TimestampUtc);
    }
}
