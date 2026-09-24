using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Orders;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

internal sealed class ProductionOrderConfiguration : IEntityTypeConfiguration<ProductionOrder>
{
    public void Configure(EntityTypeBuilder<ProductionOrder> builder)
    {
        builder.ToTable("ProductionOrders");
        builder.HasKey(o => o.Id);

        builder.Property(o => o.OrderNumber).HasMaxLength(32).IsRequired();
        builder.Property(o => o.PartNumber).HasMaxLength(50).IsRequired();
        builder.Property(o => o.Description).HasMaxLength(1000);

        builder.Property(o => o.Priority).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);

        // DateOnly maps to SQL `date`: a due date is a calendar day, not an instant in time.
        builder.Property(o => o.DueDate).HasColumnType("date");

        // Orders are business records: a machine that has run orders cannot be deleted out from under them.
        builder.HasOne(o => o.Machine)
            .WithMany(m => m.ProductionOrders)
            .HasForeignKey(o => o.MachineId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(o => o.OrderNumber).IsUnique();

        // The orders board and FR-5.3 filter by status constantly.
        builder.HasIndex(o => o.Status);
    }
}
