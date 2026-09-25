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

    [Fact]
    public void No_feature_slice_writes_audit_entries_itself()
    {
        string features = Path.Combine(FindRepositoryRoot(), "src", "ToolTrace.Api", "Features");

        List<string> offenders = [.. Directory
            .EnumerateFiles(features, "*.cs", SearchOption.AllDirectories)
            .Where(path => File.ReadAllText(path).Contains("AuditEntr", StringComparison.Ordinal))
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
