using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Documents;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

internal sealed class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> builder)
    {
        // Exactly one owner, and it must be the kind LinkedEntityType names: the polymorphic link stays honest.
        builder.ToTable("Documents", t => t.HasCheckConstraint("CK_Documents_LinkedEntity",
            "([LinkedEntityType] = 'Tool' AND [ToolId] IS NOT NULL AND [ProductionOrderId] IS NULL) OR " +
            "([LinkedEntityType] = 'ProductionOrder' AND [ProductionOrderId] IS NOT NULL AND [ToolId] IS NULL)"));
        builder.HasKey(d => d.Id);

        builder.Property(d => d.FileName).HasMaxLength(255).IsRequired();
        builder.Property(d => d.BlobPath).HasMaxLength(1024).IsRequired();
        builder.Property(d => d.ContentType).HasMaxLength(100).IsRequired();
        builder.Property(d => d.LinkedEntityType).HasConversion<string>().HasMaxLength(20);

        // FK to AspNetUsers (WP1.3); 450 = Identity's key length.
        // Restrict: who uploaded a document stays answerable.
        builder.Property(d => d.UploadedByUserId).HasMaxLength(WellKnownUserIds.MaxLength).IsRequired();
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(d => d.UploadedByUserId)
            .OnDelete(DeleteBehavior.Restrict);

        // Deleting an owner must go through the application, which also removes the blob (Phase 3, FR-7);
        // a database cascade would orphan the files in Blob Storage.
        builder.HasOne(d => d.Tool)
            .WithMany(t => t.Documents)
            .HasForeignKey(d => d.ToolId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(d => d.ProductionOrder)
            .WithMany(o => o.Documents)
            .HasForeignKey(d => d.ProductionOrderId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
