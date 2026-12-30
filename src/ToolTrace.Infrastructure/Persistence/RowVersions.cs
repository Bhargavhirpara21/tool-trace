using Microsoft.EntityFrameworkCore;

namespace ToolTrace.Infrastructure.Persistence;

/// <summary>
/// The <c>rowversion</c> column of tools, machines and production orders: SQL Server changes it on every write, so it
/// says whether a row is still the one that was read. It is a shadow property, a persistence detail the domain does
/// not know.
/// </summary>
public static class RowVersions
{
    public const string PropertyName = "RowVersion";

    /// <summary>The version of a tracked entity as the API shows it (base64); empty before it was ever saved.</summary>
    public static string VersionOf(this DbContext db, object entity)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(entity);
        return Convert.ToBase64String(db.Entry(entity).Property(PropertyName).CurrentValue as byte[] ?? []);
    }
}
