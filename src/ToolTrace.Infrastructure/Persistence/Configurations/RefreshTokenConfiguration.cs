using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("RefreshTokens");
        builder.HasKey(t => t.Id);

        // binary(32): the raw SHA-256 digest. Lookups go by hash, and a hash can only ever match one row.
        builder.Property(t => t.TokenHash).HasMaxLength(RefreshToken.HashLength).IsFixedLength().IsRequired();
        builder.HasIndex(t => t.TokenHash).IsUnique();

        builder.Property(t => t.UserId).HasMaxLength(WellKnownUserIds.MaxLength).IsRequired();

        // Optimistic concurrency on rotation: the UPDATE that marks a token used carries "AND UsedAtUtc IS NULL AND
        // RevokedAtUtc IS NULL", so two concurrent refreshes with the same token cannot both win.
        builder.Property(t => t.UsedAtUtc).IsConcurrencyToken();
        builder.Property(t => t.RevokedAtUtc).IsConcurrencyToken();

        // Reuse detection revokes a whole family in one statement.
        builder.HasIndex(t => t.FamilyId);

        // Tokens are credentials, not history: they go with their user.
        builder.HasOne<ApplicationUser>()
            .WithMany()
            .HasForeignKey(t => t.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
