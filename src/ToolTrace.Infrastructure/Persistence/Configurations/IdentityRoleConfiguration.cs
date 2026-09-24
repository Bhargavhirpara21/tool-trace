using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ToolTrace.Domain.Users;

namespace ToolTrace.Infrastructure.Persistence.Configurations;

/// <summary>
/// The three roles are part of the schema, not demo data: every environment needs them (registration assigns
/// Operator, the policies test for all three), so a migration inserts them rather than the Development-only seeder.
/// Fixed ids and concurrency stamps keep the model deterministic, so no migration is generated twice.
/// </summary>
internal sealed class IdentityRoleConfiguration : IEntityTypeConfiguration<IdentityRole>
{
    public const string AdminRoleId = "3c7a1f52-2b8e-4d19-a6f0-0000000000a1";

    public const string SupervisorRoleId = "3c7a1f52-2b8e-4d19-a6f0-0000000000a2";

    public const string OperatorRoleId = "3c7a1f52-2b8e-4d19-a6f0-0000000000a3";

    public void Configure(EntityTypeBuilder<IdentityRole> builder)
    {
        builder.HasData(
            Role(AdminRoleId, RoleNames.Admin),
            Role(SupervisorRoleId, RoleNames.Supervisor),
            Role(OperatorRoleId, RoleNames.Operator));
    }

    private static IdentityRole Role(string id, string name) => new()
    {
        Id = id,
        Name = name,
        NormalizedName = name.ToUpperInvariant(),
        ConcurrencyStamp = id,
    };
}
