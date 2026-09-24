using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

internal sealed class ToolConfiguration : IEntityTypeConfiguration<Tool>
{
    public void Configure(EntityTypeBuilder<Tool> builder)
    {
        builder.ToTable("Tools");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.ToolNumber).HasMaxLength(32).IsRequired();
        builder.Property(t => t.Name).HasMaxLength(200).IsRequired();
        builder.Property(t => t.Coating).HasMaxLength(50);
        builder.Property(t => t.StorageBin).HasMaxLength(32).IsRequired();

        // Enums are stored as their names: 'EndMill' is readable in a query, 0 is not,
        // and reordering the enum can never silently corrupt existing rows.
        builder.Property(t => t.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20);

        // decimal, never float: 6.350 mm must stay exactly 6.350. (6,3) = up to 999.999 mm.
        builder.Property(t => t.DiameterMm).HasPrecision(6, 3);
        builder.Property(t => t.MaxWearLimit).HasPrecision(6, 3);
        builder.Property(t => t.CurrentWear).HasPrecision(6, 3);

        // FR-2.1, database half: the validator gives a friendly message, this index gives the guarantee.
        builder.HasIndex(t => t.ToolNumber).IsUnique();
    }
}
