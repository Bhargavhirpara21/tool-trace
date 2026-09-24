using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

/// <summary>
/// Adjusts Identity's own mapping of <c>AspNetUsers</c> (applied by <c>IdentityDbContext</c> before this runs).
/// </summary>
internal sealed class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        // Identity checks RequireUniqueEmail in UserManager only; two concurrent registrations can both pass that
        // check. Making Identity's EmailIndex unique gives the database guarantee (NULL e-mails stay allowed).
        builder.HasIndex(u => u.NormalizedEmail)
            .HasDatabaseName("EmailIndex")
            .IsUnique();
    }
}
