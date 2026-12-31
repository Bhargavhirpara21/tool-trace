using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ToolTrace.Api.Commands;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Ui;
using ToolTrace.Infrastructure;
using ToolTrace.UnitTests.Api;
using ToolTrace.UnitTests.Auth;

namespace ToolTrace.UnitTests.Commands;

/// <summary>
/// A wrong setting stops the start with a sentence that says what to do, not with a stack trace and not later, on a page.
/// </summary>
public sealed class StartupSettingsTests
{
    private readonly CapturingLoggerProvider _logs = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Valid_settings_are_not_worth_a_word(bool forCommand)
    {
        Assert.True(Check(forCommand, []));

        Assert.Empty(_logs.Entries);
    }

    [Fact]
    public void Every_mistake_is_named_at_the_first_start()
    {
        Assert.False(Check(forCommand: false, new()
        {
            ["Jwt:SigningKey"] = null,
            ["Company:TimeZone"] = "Europe/Berlim",
            ["DataProtection:KeysFolder"] = "keys",
        }));

        Assert.All(_logs.Entries, entry => Assert.Equal((LogLevel.Critical, null), (entry.Level, entry.Exception)));
        Assert.Collection(_logs.Entries,
            entry => Assert.Contains("Company:TimeZone", entry.Text, StringComparison.Ordinal),
            entry => Assert.Contains("Jwt:SigningKey", entry.Text, StringComparison.Ordinal),
            entry => Assert.Contains("DataProtection:KeysFolder", entry.Text, StringComparison.Ordinal));
    }

    [Fact]
    public void A_command_runs_before_the_keys_exist()
    {
        Assert.True(Check(forCommand: true, new() { ["Jwt:SigningKey"] = null, ["DataProtection:KeysFolder"] = "keys" }));
    }

    [Theory]
    [InlineData("Company:TimeZone", "Europe/Berlim")]
    public void A_command_does_not_run_without_the_settings_it_needs(string setting, string value) =>
        Assert.False(Check(forCommand: true, new() { [setting] = value }));

    /// <summary>The settings of a working installation, with changes.</summary>
    private bool Check(bool forCommand, Dictionary<string, string?> changes)
    {
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = PipelineTestApp.Jwt.Issuer,
                ["Jwt:Audience"] = PipelineTestApp.Jwt.Audience,
                ["Jwt:SigningKey"] = PipelineTestApp.Jwt.SigningKey,
                ["Company:TimeZone"] = "Europe/Berlin",
            })
            .AddInMemoryCollection(changes)
            .Build();
        using ServiceProvider services = new ServiceCollection()
            .AddLogging()
            .AddInfrastructure(configuration)
            .AddApiAuthentication(configuration)
            .AddKeyStorage(configuration)
            .BuildServiceProvider();

        return services.HasValidSettings(_logs.CreateLogger("ToolTrace"), forCommand);
    }
}
