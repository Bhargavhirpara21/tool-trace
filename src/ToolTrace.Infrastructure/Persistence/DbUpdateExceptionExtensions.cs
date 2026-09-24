using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Infrastructure.Persistence.Configurations;

namespace ToolTrace.Infrastructure.Persistence;

public static class DbUpdateExceptionExtensions
{
    /// <summary>SQL Server error 2601: duplicate key row in an object with a unique index.</summary>
    public const int UniqueIndexViolation = 2601;

    /// <summary>SQL Server error 2627: violation of a PRIMARY KEY or UNIQUE constraint.</summary>
    public const int UniqueConstraintViolation = 2627;

    /// <summary>SQL Server error 547: a FOREIGN KEY (or CHECK) constraint rejected the statement.</summary>
    public const int ConstraintViolation = 547;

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

    /// <summary>
    /// Whether the save failed because a unique index or constraint named <paramref name="indexName"/> rejected it.
    /// SQL Server names the index in the message of errors 2601/2627 ("... with unique index 'IX_...'"), which is the
    /// only place the name travels, so a save that can break several unique keys tells them apart by it.
    /// </summary>
    public static bool IsUniqueKeyViolation(this DbUpdateException exception, string indexName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(indexName);
        return exception.InnerException is SqlException sql
            && IsUniqueKeyViolation(sql.Number)
            && sql.Message.Contains($"'{indexName}'", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// FR-4.3: whether the filtered unique index <c>IX_ToolAssignments_ActiveTool</c> refused a second open assignment
    /// for the same tool: the database's verdict when two assign requests raced past the application's pre-check.
    /// </summary>
    public static bool IsActiveToolAssignmentViolation(this DbUpdateException exception) =>
        exception.IsUniqueKeyViolation(ToolAssignmentConfiguration.ActiveToolIndexName);

    /// <summary>
    /// Whether the save failed because a foreign key still points at the row being deleted (a Restrict relationship).
    /// A delete handler checks for dependents first; this catches the row that was added in between.
    /// </summary>
    public static bool IsForeignKeyViolation(this DbUpdateException exception) =>
        exception.InnerException is SqlException { Number: ConstraintViolation };
}
