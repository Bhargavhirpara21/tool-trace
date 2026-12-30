using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Orders;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

internal sealed class ProductionOrderConfiguration : IEntityTypeConfiguration<ProductionOrder>
{
    /// <summary>Name of the shadow <c>rowversion</c> concurrency token.</summary>
    public const string RowVersionProperty = "RowVersion";

    /// <summary>The foreign key from an order to its machine; SQL Server names it in error 547.</summary>
    public const string MachineForeignKeyName = "FK_ProductionOrders_Machines_MachineId";

    public void Configure(EntityTypeBuilder<ProductionOrder> builder)
    {
        // A reason exists exactly when the order is Cancelled: the cancel transition requires one and nothing else
        // sets it, so the database refuses a Cancelled row whose "why" could not be answered (and a stray reason).
        builder.ToTable("ProductionOrders", t => t.HasCheckConstraint("CK_ProductionOrders_CancellationReason",
            "([Status] = 'Cancelled' AND [CancellationReason] IS NOT NULL) OR ([Status] <> 'Cancelled' AND [CancellationReason] IS NULL)"));
        builder.HasKey(o => o.Id);

        builder.Property(o => o.OrderNumber).HasMaxLength(32).IsRequired();
        builder.Property(o => o.PartNumber).HasMaxLength(50).IsRequired();
        builder.Property(o => o.Description).HasMaxLength(1000);

        builder.Property(o => o.Priority).HasConversion<string>().HasMaxLength(20);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);

        // Persisted on the order, not only in the audit log, so "why was it cancelled/rejected?" is a plain query.
        builder.Property(o => o.RejectionNote).HasMaxLength(1000);
        builder.Property(o => o.CancellationReason).HasMaxLength(1000);

        // Optimistic concurrency: two racing transitions (say start and cancel) both read the same state; the
        // rowversion makes the second UPDATE match no row, so it fails with 409 instead of silently overwriting.
        // A shadow property keeps this persistence concern out of the domain type.
        builder.Property<byte[]>(RowVersionProperty).IsRowVersion().IsRequired();

        // DateOnly maps to SQL `date`: a due date is a calendar day, not an instant in time.
        builder.Property(o => o.DueDate).HasColumnType("date");

        // Orders are business records: a machine that has run orders cannot be deleted out from under them.
        builder.HasOne(o => o.Machine)
            .WithMany(m => m.ProductionOrders)
            .HasForeignKey(o => o.MachineId)
            .HasConstraintName(MachineForeignKeyName)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(o => o.OrderNumber).IsUnique();

        // The orders board and FR-5.3 filter by status constantly; with the due date second, "overdue" (a status
        // plus a due-date range) and "this status, by due date" are answered from the same index.
        builder.HasIndex(o => new { o.Status, o.DueDate }, "IX_ProductionOrders_Status_DueDate");
    }
}
