using ToolTrace.Api.Commands;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.UnitTests.Commands;

/// <summary>What the executable does for which arguments: a wrong one is an error, never something else.</summary>
public sealed class CommandLineTests
{
    [Theory]
    [InlineData]
    [InlineData("--urls", "http://localhost:5080")]
    [InlineData("--environment=Production")]
    [InlineData("/urls=http://localhost:5080")]
    [InlineData("Accounts:SelfRegistration=true")]
    public void Without_a_command_the_web_application_starts_with_the_arguments_untouched(params string[] args)
    {
        CommandLine line = CommandLine.Parse(args);

        Assert.Null(line.Command);
        Assert.Null(line.Error);
        Assert.Same(args, line.HostArgs);
    }

    [Theory]
    [InlineData(null, "setup")]
    [InlineData("max@firma.example", "setup", "--admin-email", "max@firma.example")]
    [InlineData("max@firma.example", "SETUP", "--admin-email=max@firma.example")]
    public void Setup_takes_the_first_administrators_address(string? email, params string[] args)
    {
        CommandLine line = CommandLine.Parse(args);

        Assert.Null(line.Error);
        Assert.Equal(new SetupCommand(email), line.Command);
        Assert.Empty(line.HostArgs);
    }

    [Fact]
    public void Host_switches_after_a_command_reach_the_host()
    {
        CommandLine line = CommandLine.Parse(
            ["reset-password", "--environment", "Production", "--email", "max@firma.example", "--urls=http://*:80"]);

        Assert.Equal(new ResetPasswordCommand("max@firma.example"), line.Command);
        Assert.Equal(["--environment", "Production", "--urls=http://*:80"], line.HostArgs);
    }

    [Fact]
    public void Seed_is_still_a_command()
    {
        Assert.Equal(new SeedCommand(SeedDataset.Demo), CommandLine.Parse(["seed"]).Command);
        Assert.Equal(new SeedCommand(SeedDataset.Perf), CommandLine.Parse(["seed", "--perf"]).Command);
        Assert.NotNull(CommandLine.Parse(["seed", "--prf"]).Error);
    }

    [Theory]
    [InlineData("Unknown command 'setpu'.", "setpu")]
    [InlineData("'--admin-email' requires a value.", "setup", "--admin-email")]
    [InlineData("'--admin-email' requires a value.", "setup", "--admin-email", "--environment", "Production")]
    [InlineData("'--admin-email' requires a value.", "setup", "--admin-email=")]
    [InlineData("'--admin-email' was given more than once.", "setup", "--admin-email", "a@b.example", "--admin-email", "c@d.example")]
    [InlineData("Unrecognised argument '--email'.", "setup", "--email", "a@b.example")]
    [InlineData("Unrecognised argument 'max@firma.example'.", "setup", "max@firma.example")]
    [InlineData("'--environment' requires a value.", "setup", "--environment")]
    [InlineData("'reset-password' needs '--email <address>'.", "reset-password")]
    public void A_mistake_is_an_error_and_never_runs_a_command(string error, params string[] args)
    {
        CommandLine line = CommandLine.Parse(args);

        Assert.Equal(error, line.Error);
        Assert.Null(line.Command);
    }
}
