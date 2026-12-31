using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Auditing;

/// <summary>
/// Completeness is structural (FR-9.1): every context the application resolves carries the interceptor, and no slice
/// writes audit rows by hand. Neither check needs a database.
/// </summary>
public sealed class AuditWiringTests
{
    [Fact]
    public async Task Every_context_from_the_container_carries_the_audit_interceptor()
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddInfrastructure(new ConfigurationBuilder().Build());
        await using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateScopes = true,
            ValidateOnBuild = true,
        });

        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        ToolTraceDbContext db = scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>();

        CoreOptionsExtension options = db.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()!;
        Assert.Contains(options.Interceptors ?? [], interceptor => interceptor is AuditSaveChangesInterceptor);
        Assert.IsType<HttpContextCurrentUser>(scope.ServiceProvider.GetRequiredService<ICurrentUser>());
    }

    /// <summary>Anything that would change data: the slice that reads the log must do none of it.</summary>
    private static readonly Regex Writes = new(
        @"SaveChanges|Execute(Update|Delete|Sql)|AuditEntries\.(Add|Remove|Update|Attach)|\bdb\.(Add|Remove|Update|Attach)|new AuditEntry\s*[({]",
        RegexOptions.None,
        TimeSpan.FromSeconds(1));

    /// <summary>
    /// The one exception: the interceptor leaves the Identity tables out because of their secrets, so a slice that
    /// changes an account adds the row <see cref="AccountAudit"/> makes for it.
    /// </summary>
    private const string AccountRow = "db.AuditEntries.Add(AccountAudit.";

    private static readonly Regex ChangesAccounts = new(
        @"\b(users|userManager)\.(Create|Update|Delete|AddTo|RemoveFrom|AddPassword|RemovePassword|ChangePassword|ResetPassword|SetEmail)\w*Async",
        RegexOptions.None,
        TimeSpan.FromSeconds(1));

    [Fact]
    public void Every_feature_slice_that_changes_an_account_records_it()
    {
        string features = Path.Combine(FindRepositoryRoot(), "src", "ToolTrace.Api", "Features");
        List<string> changing = [.. Directory
            .EnumerateFiles(features, "*.cs", SearchOption.AllDirectories)
            .Where(path => ChangesAccounts.IsMatch(File.ReadAllText(path)))];

        Assert.NotEmpty(changing);
        Assert.All(changing, path => Assert.Contains(AccountRow, File.ReadAllText(path), StringComparison.Ordinal));
    }

    [Fact]
    public void No_feature_slice_writes_audit_entries_itself()
    {
        string features = Path.Combine(FindRepositoryRoot(), "src", "ToolTrace.Api", "Features");

        // The Audit slice reads the log (FR-9.2), so it may name the entity, but it may not write anything.
        string reader = "Audit" + Path.DirectorySeparatorChar;

        List<string> offenders = [.. Directory
            .EnumerateFiles(features, "*.cs", SearchOption.AllDirectories)
            .Where(path => Path.GetRelativePath(features, path).StartsWith(reader, StringComparison.Ordinal)
                ? Writes.IsMatch(File.ReadAllText(path))
                : File.ReadAllText(path).Replace(AccountRow, "", StringComparison.Ordinal)
                    .Contains("AuditEntr", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(features, path))];

        Assert.True(offenders.Count == 0, "Audit code in a slice (the interceptor owns it): " + string.Join(", ", offenders));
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
}
