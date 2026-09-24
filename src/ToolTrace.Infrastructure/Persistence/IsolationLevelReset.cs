using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace ToolTrace.Infrastructure.Persistence;

/// <summary>
/// A <c>BeginTransaction(IsolationLevel.Serializable)</c> sets the SQL Server session's isolation level, and the level
/// outlives the transaction: the connection pool's reset does not restore it. The pooled connection then runs every
/// later request SERIALIZABLE (range locks, blocking, deadlocks). Verified on LocalDB 17 during WP1.5: after a
/// serializable transaction, the same pooled session reported <c>transaction_isolation_level = 4</c> on reuse, and
/// <c>2</c> (READ COMMITTED) once a read-committed transaction had run on it.
/// </summary>
public static class IsolationLevelReset
{
    /// <summary>
    /// Runs <paramref name="work"/> (which may open Serializable transactions) on one explicitly opened connection, then
    /// puts that connection back at READ COMMITTED before it returns to the pool. If the reset fails, the connection's
    /// pool is cleared so the session can never be reused at the wrong level.
    /// </summary>
    public static async Task<T> RunThenResetIsolationAsync<T>(
        this DatabaseFacade database,
        Func<Task<T>> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        ArgumentNullException.ThrowIfNull(work);

        await database.OpenConnectionAsync(cancellationToken);
        try
        {
            return await work();
        }
        finally
        {
            await ResetAsync(database.GetDbConnection());
            await database.CloseConnectionAsync();
        }
    }

    /// <inheritdoc cref="RunThenResetIsolationAsync{T}(DatabaseFacade, Func{Task{T}}, CancellationToken)"/>
    public static Task RunThenResetIsolationAsync(
        this DatabaseFacade database,
        Func<Task> work,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        return database.RunThenResetIsolationAsync(async () =>
        {
            await work();
            return true;
        }, cancellationToken);
    }

    // Plain ADO.NET on purpose: an empty READ COMMITTED transaction sets the session level back, sends no SQL text of
    // its own, and bypasses EF's execution strategy (there is nothing to retry).
    private static async Task ResetAsync(DbConnection connection)
    {
        try
        {
            if (connection.State == ConnectionState.Open)
            {
                await using DbTransaction reset = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted);
                await reset.CommitAsync();
                return;
            }
        }
        catch (DbException)
        {
            // Fall through: the session's level is unknown, so none of the pool's sessions may be trusted.
        }

        if (connection is SqlConnection sql)
        {
            SqlConnection.ClearPool(sql);
        }
    }
}
