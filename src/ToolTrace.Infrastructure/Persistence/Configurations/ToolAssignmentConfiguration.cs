using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Assignments;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

internal sealed class ToolAssignmentConfiguration : IEntityTypeConfiguration<ToolAssignment>
{
    /// <summary>The filtered unique index that enforces FR-4.3; WP1.5 maps its violation to a 409.</summary>
    public const string ActiveToolIndexName = "IX_ToolAssignments_ActiveTool";

    /// <summary>The foreign key from an assignment to its tool; SQL Server names it in error 547.</summary>
    public const string ToolForeignKeyName = "FK_ToolAssignments_Tools_ToolId";

    /// <summary>The foreign key from an assignment to its machine; SQL Server names it in error 547.</summary>
    public const string MachineForeignKeyName = "FK_ToolAssignments_Machines_MachineId";

    public void Configure(EntityTypeBuilder<ToolAssignment> builder)
    {
        builder.ToTable("ToolAssignments", t =>
            t.HasCheckConstraint("CK_ToolAssignments_ReleasedAfterAssigned",
                "[ReleasedAtUtc] IS NULL OR [ReleasedAtUtc] >= [AssignedAtUtc]"));
        builder.HasKey(a => a.Id);

        // Release closes a row exactly once: the UPDATE carries "AND ReleasedAtUtc IS NULL", so a racing second release
        // matches no row and EF raises DbUpdateConcurrencyException (answered 409 Tool.NotAssigned) instead of
        // silently overwriting the first release's timestamp.
        builder.Property(a => a.ReleasedAtUtc).IsConcurrencyToken();

        // FK to AspNetUsers (WP1.3); 450 = Identity's key length.
        // Restrict: who assigned stays part of the assignment history.
        builder.Property(a => a.AssignedByUserId).HasMaxLength(WellKnownUserIds.MaxLength).IsRequired();
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(a => a.AssignedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // History is the point of this table: deleting a tool or machine must not silently erase it,
        // so the database refuses the delete while assignment rows still reference it.
        builder.HasOne(a => a.Tool)
            .WithMany(t => t.Assignments)
            .HasForeignKey(a => a.ToolId)
            .HasConstraintName(ToolForeignKeyName)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.Machine)
            .WithMany(m => m.Assignments)
            .HasForeignKey(a => a.MachineId)
            .HasConstraintName(MachineForeignKeyName)
            .OnDelete(DeleteBehavior.Restrict);

        // FR-4.3: at most one open assignment per tool. Uniqueness applies only to rows WHERE ReleasedAtUtc IS NULL,
        // so a tool can have any number of closed (historical) assignments but never two active ones.
        builder.HasIndex(a => a.ToolId, ActiveToolIndexName)
            .IsUnique()
            .HasFilter("[ReleasedAtUtc] IS NULL");

        // FR-4.4 history per tool and per machine, newest first; each also serves as the FK's index.
        builder.HasIndex(a => new { a.ToolId, a.AssignedAtUtc }, "IX_ToolAssignments_ToolId_AssignedAtUtc")
            .IsDescending(false, true);
        builder.HasIndex(a => new { a.MachineId, a.AssignedAtUtc }, "IX_ToolAssignments_MachineId_AssignedAtUtc")
            .IsDescending(false, true);
    }
}
