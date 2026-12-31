using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Tools;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

internal sealed class ToolConfiguration : IEntityTypeConfiguration<Tool>
{
    /// <summary>The rows a query sees by default; indexes on them are filtered to the same rows.</summary>
    private const string LiveRows = "[IsDeleted] = 0";

    public void Configure(EntityTypeBuilder<Tool> builder)
    {
        // Deleted means all three say so: a deleted row without its when and who could not be explained.
        builder.ToTable("Tools", t => t.HasCheckConstraint("CK_Tools_SoftDelete",
            "([IsDeleted] = 0 AND [DeletedAtUtc] IS NULL AND [DeletedByUserId] IS NULL) OR " +
            "([IsDeleted] = 1 AND [DeletedAtUtc] IS NOT NULL AND [DeletedByUserId] IS NOT NULL)"));
        builder.HasKey(t => t.Id);

        builder.Property(t => t.ToolNumber).HasMaxLength(32).IsRequired();
        builder.Property(t => t.Name).HasMaxLength(200).IsRequired();
        builder.Property(t => t.Coating).HasMaxLength(50);
        builder.Property(t => t.StorageBin).HasMaxLength(32).IsRequired();
        builder.Property(t => t.Manufacturer).HasMaxLength(100);
        builder.Property(t => t.ArticleNumber).HasMaxLength(100);

        // Enums are stored as their names: 'EndMill' is readable in a query, 0 is not,
        // and reordering the enum can never silently corrupt existing rows.
        builder.Property(t => t.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(t => t.Status).HasConversion<string>().HasMaxLength(20)
            // FR-2.3 under concurrency. A status decision is taken on values read earlier (the status, and whether an
            // open assignment exists), so every UPDATE/DELETE of a tool carries "AND Status = <the value read>".
            // Opening or closing an assignment always writes the status in the same SaveChanges (assign -> InUse,
            // release -> Available), so a retire racing an assign updates zero rows: EF throws
            // DbUpdateConcurrencyException (409) instead of committing a Retired tool with an open assignment, and the
            // losing assign rolls back its assignment insert with it.
            .IsConcurrencyToken();

        // Any change to the row changes it, so an edit based on an older copy is refused (412) instead of undoing
        // what someone else saved in the meantime.
        builder.Property<byte[]>(RowVersions.PropertyName).IsRowVersion().IsRequired();

        // decimal, never float: 6.350 mm must stay exactly 6.350. (6,3) = up to 999.999 mm.
        builder.Property(t => t.DiameterMm).HasPrecision(6, 3);
        builder.Property(t => t.MaxWearLimit).HasPrecision(6, 3);
        builder.Property(t => t.CurrentWear).HasPrecision(6, 3);

        // FR-2.5: a deleted tool disappears from every query that does not ask for it (IgnoreQueryFilters).
        builder.HasQueryFilter(t => !t.IsDeleted);
        builder.Property(t => t.DeletedByUserId).HasMaxLength(WellKnownUserIds.MaxLength);
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(t => t.DeletedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // FR-2.1, database half: the validator gives a friendly message, this index gives the guarantee. Filtered to
        // live tools, so a deleted one does not hold its number forever.
        builder.HasIndex(t => t.ToolNumber).IsUnique().HasFilter(LiveRows);

        // The busiest list query: "tools in this status, most worn first". The included columns are the rest of what
        // the list selects, so a page is answered from the index alone, with no lookup into the table per row.
        builder.HasIndex(t => new { t.Status, t.CurrentWear }, "IX_Tools_Status_CurrentWear")
            .HasFilter(LiveRows)
            .IncludeProperties(
                nameof(Tool.ToolNumber),
                nameof(Tool.Name),
                nameof(Tool.Type),
                nameof(Tool.DiameterMm),
                nameof(Tool.Coating),
                nameof(Tool.MaxWearLimit),
                nameof(Tool.StorageBin),
                nameof(Tool.Manufacturer),
                nameof(Tool.ArticleNumber),
                RowVersions.PropertyName);
    }
}
