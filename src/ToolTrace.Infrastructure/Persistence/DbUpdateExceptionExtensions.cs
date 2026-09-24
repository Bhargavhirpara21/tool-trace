using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ToolTrace.Infrastructure.Persistence;

public static class DbUpdateExceptionExtensions
{
    /// <summary>SQL Server error 2601: duplicate key row in an object with a unique index.</summary>
    public const int UniqueIndexViolation = 2601;

    /// <summary>SQL Server error 2627: violation of a PRIMARY KEY or UNIQUE constraint.</summary>
    public const int UniqueConstraintViolation = 2627;

    /// <summary>
    /// Whether the save failed because a row with the same unique key already exists. An application-level "is it
    /// taken?" check races with concurrent writers; the unique index is the real guard, and this recognises its verdict
    /// so a client-caused conflict can be answered as one (409) instead of a 500.
    /// </summary>
    public static bool IsUniqueKeyViolation(this DbUpdateException exception) =>
        exception.InnerException is SqlException sql && IsUniqueKeyViolation(sql.Number);

    /// <summary>Whether a SQL Server error number is a unique index or unique constraint violation.</summary>
    public static bool IsUniqueKeyViolation(int sqlErrorNumber) =>
        sqlErrorNumber is UniqueIndexViolation or UniqueConstraintViolation;
}
