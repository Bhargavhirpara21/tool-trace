using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore.Metadata;
using ToolTrace.Domain.Auditing;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Infrastructure.Auditing;

/// <summary>
/// What the audit trail never records (NFR-1). An explicit list, so a later entity or column cannot leak by accident:
/// the Identity tables (password hashes, security stamps, login tokens), refresh tokens, the audit table itself (it
/// would audit its own writes forever), and, as a second line of defence on audited entities, any column whose name
/// says it holds secret material, plus binary columns such as rowversions.
/// What an Admin does to an account is recorded all the same: whoever does it adds an <see cref="AccountAudit"/> row,
/// which says only what a reader needs.
/// </summary>
public static class AuditExclusions
{
    /// <summary>Entity types excluded by name; every <c>Microsoft.AspNetCore.Identity</c> type is excluded as well.</summary>
    public static readonly IReadOnlySet<Type> ExcludedEntityTypes = new HashSet<Type>
    {
        typeof(AuditEntry),
        typeof(RefreshToken),
        typeof(ApplicationUser),
        typeof(IdentityRole),
        typeof(IdentityUserRole<string>),
        typeof(IdentityUserClaim<string>),
        typeof(IdentityUserLogin<string>),
        typeof(IdentityUserToken<string>),
        typeof(IdentityRoleClaim<string>),
        typeof(IdentityUserPasskey<string>),
    };

    /// <summary>Column-name fragments that mark secret material; matched case-insensitively.</summary>
    public static readonly IReadOnlyList<string> SensitivePropertyFragments =
        ["Password", "SecurityStamp", "ConcurrencyStamp", "Token", "Secret", "Hash", "Salt"];

    private const string IdentityNamespace = "Microsoft.AspNetCore.Identity";

    /// <summary>Whether changes to entities of <paramref name="entityType"/> are left out of the audit trail.</summary>
    public static bool IsExcluded(IReadOnlyTypeBase entityType)
    {
        ArgumentNullException.ThrowIfNull(entityType);
        Type clrType = entityType.ClrType;

        return ExcludedEntityTypes.Contains(clrType)
            || typeof(IdentityUser<string>).IsAssignableFrom(clrType)
            || typeof(IdentityRole<string>).IsAssignableFrom(clrType)
            || clrType.Namespace?.StartsWith(IdentityNamespace, StringComparison.Ordinal) == true;
    }

    /// <summary>Whether the value of <paramref name="property"/> is left out of <see cref="AuditEntry.ChangesJson"/>.</summary>
    public static bool IsExcluded(IReadOnlyProperty property)
    {
        ArgumentNullException.ThrowIfNull(property);

        // Binary columns: rowversions change on every write and say nothing to a reader; blobs do not belong in a log.
        if (property.ClrType == typeof(byte[]))
        {
            return true;
        }

        return SensitivePropertyFragments.Any(fragment => property.Name.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }
}
