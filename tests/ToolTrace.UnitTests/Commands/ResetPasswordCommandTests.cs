using Microsoft.Extensions.DependencyInjection;
using ToolTrace.Api.Commands;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Users;
using ToolTrace.UnitTests.Auth;
using ToolTrace.UnitTests.Users;

namespace ToolTrace.UnitTests.Commands;

/// <summary>The way back in from the server, when the only administrator forgot the password.</summary>
public sealed class ResetPasswordCommandTests : IAsyncLifetime
{
    private AccountTestHost _host = null!;

    public async Task InitializeAsync() => _host = await AccountTestHost.CreateAsync();

    public async Task DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task The_only_administrator_gets_a_start_password_printed_once()
    {
        (int exitCode, string output, string errors) = await RunAsync("ADMIN@tooltrace.test");

        Assert.Equal((ExitCodes.Done, ""), (exitCode, errors));
        string startPassword = output.Split("Start password: ")[1].Split('\n')[0].Trim();
        AuthResult signIn = await _host.SendAsync<LoginRequest, AuthResult>(new(AccountTestHost.AdminEmail, startPassword));
        Assert.Equal(AuthResult.PasswordChangeRule, signIn.Rule);

        // The log says that it was not a person signed in to the application, and never holds the password.
        Assert.Equal(WellKnownUserIds.System, Assert.Single(await _host.LogOfAsync(_host.AdminId)).UserId);
        Assert.DoesNotContain(_host.Auth.Logs.Entries, entry => entry.Text.Contains(startPassword, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("nobody@tooltrace.test")]
    [InlineData("system@tooltrace.invalid")]
    public async Task An_address_without_an_account_is_an_error(string email)
    {
        (int exitCode, string output, string errors) = await RunAsync(email);

        Assert.Equal((ExitCodes.NotDone, ""), (exitCode, output));
        Assert.Contains(email, errors, StringComparison.Ordinal);
    }

    private async Task<(int ExitCode, string Output, string Errors)> RunAsync(string email)
    {
        using StringWriter output = new();
        using StringWriter errors = new();
        await using AsyncServiceScope scope = _host.Auth.CreateScope();
        int exitCode = await scope.ServiceProvider.ResetPasswordAsync(new ResetPasswordCommand(email), output, errors);
        return (exitCode, output.ToString(), errors.ToString());
    }
}
