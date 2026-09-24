using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.UnitTests.Seeding;

public class SeedCommandLineTests
{
    [Fact]
    public void No_arguments_is_not_the_seed_command()
    {
        string[] args = [];

        Assert.False(SeedCommandLine.TryParse(args, out _, out string[] hostArgs, out string? error));
        Assert.Same(args, hostArgs);
        Assert.Null(error);
    }

    [Fact]
    public void Host_arguments_alone_are_left_to_the_host()
    {
        string[] args = ["--urls", "http://localhost:5080"];

        Assert.False(SeedCommandLine.TryParse(args, out _, out string[] hostArgs, out string? error));
        Assert.Equal(args, hostArgs);
        Assert.Null(error);
    }

    [Fact]
    public void Seed_selects_the_demo_dataset()
    {
        Assert.True(SeedCommandLine.TryParse(["seed"], out SeedDataset dataset, out string[] hostArgs, out string? error));
        Assert.Null(error);
        Assert.Equal(SeedDataset.Demo, dataset);
        Assert.Empty(hostArgs);
    }

    [Fact]
    public void Seed_perf_selects_the_perf_dataset()
    {
        Assert.True(SeedCommandLine.TryParse(["seed", "--perf"], out SeedDataset dataset, out string[] hostArgs, out string? error));
        Assert.Null(error);
        Assert.Equal(SeedDataset.Perf, dataset);
        Assert.Empty(hostArgs);
    }

    [Theory]
    [InlineData("seed", "--perf", "--environment", "Demo")]
    [InlineData("seed", "--environment", "Demo", "--perf")]
    [InlineData("seed", "--environment=Demo", "--perf")]
    public void Perf_is_recognised_in_any_position_and_host_switches_go_to_the_host(params string[] args)
    {
        Assert.True(SeedCommandLine.TryParse(args, out SeedDataset dataset, out string[] hostArgs, out string? error));
        Assert.Null(error);
        Assert.Equal(SeedDataset.Perf, dataset);
        Assert.Equal(string.Join(' ', args.Where(a => a is not "seed" and not "--perf")), string.Join(' ', hostArgs));
    }

    [Theory]
    [InlineData("seed", "--prf")]
    [InlineData("seed", "perf")]
    [InlineData("seed", "--perf", "--perf")]
    [InlineData("seed", "--environment")]
    [InlineData("seed", "--environment", "--perf")]
    [InlineData("seed", "--environment=")]
    [InlineData("seed", "--environment", "Demo", "extra")]
    [InlineData("seed", "--ConnectionStrings:ToolTraceDb=x")]
    public void Unknown_misspelt_or_incomplete_arguments_are_rejected(params string[] args)
    {
        Assert.True(SeedCommandLine.TryParse(args, out _, out _, out string? error));
        Assert.NotNull(error);
    }
}
