using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace ToolTrace.Infrastructure.Persistence;

public static class DatabaseFailureLogging
{
    /// <summary>
    /// EF Core logs every failed command and every failed SaveChanges at Error, before the application has seen the
    /// exception. Many failures are expected outcomes the application answers itself: a unique index deciding a
    /// registration race, a duplicate tool number, a stale concurrency token, all translated to 409. Those Error
    /// entries were false alarms, and they carried personal data: SQL Server's duplicate-key message quotes the
    /// key value (a registering user's e-mail), and in Development the parameter values too.
    /// <para>
    /// Both events are therefore Debug. Nothing unexpected is hidden: an exception the application does not
    /// translate reaches the global exception handler, which answers 500 and logs it at Error with the exception.
    /// </para>
    /// </summary>
    public static TBuilder LogDatabaseFailuresAsDebug<TBuilder>(this TBuilder options)
        where TBuilder : DbContextOptionsBuilder
    {
        ArgumentNullException.ThrowIfNull(options);
        options.ConfigureWarnings(warnings => warnings.Log(
            (CoreEventId.SaveChangesFailed, LogLevel.Debug),
            (RelationalEventId.CommandError, LogLevel.Debug)));
        return options;
    }
}
