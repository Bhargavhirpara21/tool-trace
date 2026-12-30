namespace ToolTrace.IntegrationTests;

/// <summary>
/// A test that needs a real SQL Server. It runs when <c>TOOLTRACE_TEST_SQLSERVER</c> holds a connection string to one
/// and is reported as skipped otherwise, so <c>dotnet test</c> works on any machine. Each run creates a database of its
/// own on that server and drops it at the end.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class SqlServerFactAttribute : FactAttribute
{
    public const string Variable = "TOOLTRACE_TEST_SQLSERVER";

    public SqlServerFactAttribute()
    {
        if (Server is null)
        {
            Skip = $"Set {Variable} to a SQL Server connection string to run this, for example " +
                "\"Server=(localdb)\\MSSQLLocalDB;Integrated Security=true\".";
        }
    }

    public static string? Server =>
        Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } value ? value : null;
}
