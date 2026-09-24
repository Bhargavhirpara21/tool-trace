using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.UnitTests.Seeding;

public class SeedCommandLineTests
{
    [Fact]
    public void No_arguments_is_not_the_seed_command()
    {
        string[] args = [];

        Assert.False(SeedCommandLine.TryParse(args, out _, out string[] hostArgs));
        Assert.Same(args, hostArgs);
    }

    [Fact]
    public void Host_arguments_alone_are_left_to_the_host()
    {
        string[] args = ["--urls", "http://localhost:5080"];

        Assert.False(SeedCommandLine.TryParse(args, out _, out string[] hostArgs));
        Assert.Equal(args, hostArgs);
    }

    [Fact]
    public void Seed_selects_the_demo_dataset()
    {
        Assert.True(SeedCommandLine.TryParse(["seed"], out SeedDataset dataset, out string[] hostArgs));
        Assert.Equal(SeedDataset.Demo, dataset);
        Assert.Empty(hostArgs);
    }

    [Fact]
    public void Seed_perf_selects_the_perf_dataset()
    {
        Assert.True(SeedCommandLine.TryParse(["seed", "--perf"], out SeedDataset dataset, out string[] hostArgs));
        Assert.Equal(SeedDataset.Perf, dataset);
        Assert.Empty(hostArgs);
    }

    [Fact]
    public void Arguments_after_the_command_go_to_the_host()
    {
        Assert.True(SeedCommandLine.TryParse(["seed", "--perf", "--environment", "Demo"], out SeedDataset dataset, out string[] hostArgs));
        Assert.Equal(SeedDataset.Perf, dataset);
        Assert.Equal(["--environment", "Demo"], hostArgs);
    }

}
