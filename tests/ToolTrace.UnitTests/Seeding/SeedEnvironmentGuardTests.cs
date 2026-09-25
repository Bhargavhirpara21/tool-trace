using System.Reflection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using ToolTrace.Api.Common;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.UnitTests.Seeding;

/// <summary>
/// ADR-006: the demo dataset (admin with the published password) is written only in Development and Demo, by startup
/// seeding and by the explicit <c>seed</c> command alike.
/// </summary>
[Collection(ConsoleErrorCollection.Name)]
public sealed class SeedEnvironmentGuardTests
{
    [Theory]
    [InlineData("Development", true)]
    [InlineData("Demo", true)]
    [InlineData("demo", true)]
    [InlineData("Production", false)]
    [InlineData("Staging", false)]
    [InlineData("Test", false)]
    [InlineData("Demo2", false)]
    public void Only_Development_and_Demo_may_seed(string environmentName, bool allowed) =>
        Assert.Equal(allowed, SeedEnvironments.AllowsSeeding(new FakeEnvironment(environmentName)));

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task The_seed_command_refuses_other_environments_before_touching_the_database(string environmentName)
    {
        // The real entry point. No connection string is configured here: had the command got as far as migrating, it
        // would have failed differently, with an exception instead of the refusal and its exit code.
        TextWriter original = Console.Error;
        using StringWriter error = new();
        Console.SetError(error);
        int exitCode;
        try
        {
            exitCode = await RunProgramAsync(["seed", "--environment", environmentName]);
        }
        finally
        {
            Console.SetError(original);
        }

        Assert.Equal(3, exitCode);
        Assert.Contains($"not in '{environmentName}'", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("Nothing was written", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_perf_seed_is_refused_in_Production_too()
    {
        TextWriter original = Console.Error;
        using StringWriter error = new();
        Console.SetError(error);
        try
        {
            Assert.Equal(3, await RunProgramAsync(["seed", "--perf", "--environment", "Production"]));
        }
        finally
        {
            Console.SetError(original);
        }
    }

    private static async Task<int> RunProgramAsync(string[] args)
    {
        MethodInfo entryPoint = typeof(ApiPipeline).Assembly.EntryPoint
            ?? throw new InvalidOperationException("The API assembly has no entry point.");

        // Top-level statements compile to a synchronous Main that blocks on the async body; run it off the test thread.
        return await Task.Run(() => (int)entryPoint.Invoke(null, [args])!);
    }

    private sealed class FakeEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;

        public string ApplicationName { get; set; } = "ToolTrace.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

/// <summary>Tests that redirect the process-wide <see cref="Console.Error"/> run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ConsoleErrorCollection
{
    public const string Name = "Console.Error";
}
