using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Machines;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

internal sealed class MachineConfiguration : IEntityTypeConfiguration<Machine>
{
    public void Configure(EntityTypeBuilder<Machine> builder)
    {
        builder.ToTable("Machines");
        builder.HasKey(m => m.Id);

        builder.Property(m => m.MachineNumber).HasMaxLength(32).IsRequired();
        builder.Property(m => m.Name).HasMaxLength(200).IsRequired();
        builder.Property(m => m.Location).HasMaxLength(100).IsRequired();

        builder.Property(m => m.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(20);

        // An edit based on an older copy of the row is refused (412), see ToolConfiguration.
        builder.Property<byte[]>(RowVersions.PropertyName).IsRowVersion().IsRequired();

        // FR-3.1, database half.
        builder.HasIndex(m => m.MachineNumber).IsUnique();
    }
}
