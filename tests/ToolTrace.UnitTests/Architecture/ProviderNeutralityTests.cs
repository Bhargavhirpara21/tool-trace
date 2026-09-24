using System.Text.RegularExpressions;

namespace ToolTrace.UnitTests.Architecture;

/// <summary>
/// NFR-7: the EF Core provider abstraction stays clean (no raw T-SQL outside migrations), so a PostgreSQL provider
/// swap is a contained change. Scans the production sources, because raw SQL is a source-level choice.
/// </summary>
public partial class ProviderNeutralityTests
{
    [Fact]
    public void No_raw_sql_outside_migrations()
    {
        string src = Path.Combine(FindRepositoryRoot(), "src");

        List<string> offenders = [.. Directory
            .EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsExcluded(Path.GetRelativePath(src, path)))
            .SelectMany(path => File.ReadLines(path)
                .Select((line, index) => (line, number: index + 1))
                .Where(x => RawSqlPattern().IsMatch(x.line))
                .Select(x => $"{Path.GetRelativePath(src, path)}:{x.number}: {x.line.Trim()}"))];

        Assert.True(offenders.Count == 0,
            "Raw SQL outside Persistence/Migrations (NFR-7):" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Theory]
    [InlineData("await db.Database.SqlQuery<int>($\"SELECT 1\").ToListAsync();")]
    [InlineData("db.Database.ExecuteSqlRawAsync(\"DELETE FROM Tools\");")]
    [InlineData("db.Tools.FromSqlInterpolated($\"SELECT * FROM Tools\");")]
    [InlineData("EXEC @status = sp_getapplock @Resource = 'x';")]
    [InlineData("command.CommandText = \"SELECT 1\";")]
    public void The_pattern_recognises_raw_sql(string line) => Assert.Matches(RawSqlPattern(), line);

    private static bool IsExcluded(string relativePath)
    {
        string[] segments = relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return segments.Contains("Migrations") || segments.Contains("bin") || segments.Contains("obj");
    }

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? dir = new(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ToolTrace.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("ToolTrace.slnx not found above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"\.(SqlQuery|ExecuteSql|FromSql)\w*|\bCommandText\b|\bsp_\w+")]
    private static partial Regex RawSqlPattern();
}
