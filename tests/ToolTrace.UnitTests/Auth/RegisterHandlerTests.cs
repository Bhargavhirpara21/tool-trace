using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.UnitTests.Auth;

/// <summary>FR-1.1: self-registration creates an Operator, never anything more, and each e-mail only once.</summary>
public sealed class RegisterHandlerTests
{
    [Fact]
    public async Task A_new_account_is_an_Operator_and_signed_in_at_once()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();

        RegisterResult result = await RegisterAsync(host, new RegisterRequest("new@tooltrace.test", "Passw0rd!x"));

        AuthTokensResponse tokens = Assert.IsType<AuthTokensResponse>(result.Tokens);
        JsonWebToken jwt = new(tokens.AccessToken);
        Assert.Equal([RoleNames.Operator], jwt.Claims.Where(c => c.Type == "role").Select(c => c.Value));
        Assert.Equal([RoleNames.Operator], await RolesOfAsync(host, "new@tooltrace.test"));
        Assert.Equal(1, await host.QueryAsync(db => db.RefreshTokens.CountAsync(t => t.UserId == jwt.Subject)));
    }

    [Theory]
    [InlineData("""{ "email": "sneaky@tooltrace.test", "password": "Passw0rd!x", "role": "Admin" }""")]
    [InlineData("""{ "email": "sneaky@tooltrace.test", "password": "Passw0rd!x", "roles": ["Admin"], "Role": "Supervisor" }""")]
    public async Task A_role_in_the_request_body_is_ignored(string body)
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();

        // Bound exactly as the endpoint binds its body: the API's JSON options, unknown members skipped.
        RegisterRequest request = JsonSerializer.Deserialize<RegisterRequest>(body, new JsonOptions().SerializerOptions)!;
        RegisterResult result = await RegisterAsync(host, request);

        Assert.NotNull(result.Tokens);
        Assert.Equal([RoleNames.Operator], await RolesOfAsync(host, "sneaky@tooltrace.test"));
    }

    [Theory]
    [InlineData("taken@tooltrace.test")]
    [InlineData("TAKEN@tooltrace.TEST")]
    public async Task An_email_that_is_already_registered_is_taken(string email)
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();
        await host.AddUserAsync("taken@tooltrace.test", RoleNames.Supervisor);

        RegisterResult result = await RegisterAsync(host, new RegisterRequest(email, "Passw0rd!x"));

        Assert.Null(result.Tokens);
        Assert.True(result.EmailTaken);
        Assert.Equal(1, await host.QueryAsync(db => db.Users.CountAsync()));
    }

    [Fact]
    public async Task A_weak_password_is_a_validation_error_and_creates_nothing()
    {
        await using SqliteAuthHost host = await SqliteAuthHost.CreateAsync();

        RegisterResult result = await RegisterAsync(host, new RegisterRequest("weak@tooltrace.test", "password"));

        Assert.Null(result.Tokens);
        Assert.False(result.EmailTaken);
        Assert.True(result.Errors!.ContainsKey("Password"));
        Assert.Equal(0, await host.QueryAsync(db => db.Users.CountAsync()));
    }

    private static Task<RegisterResult> RegisterAsync(SqliteAuthHost host, RegisterRequest request) =>
        host.InScopeAsync<RegisterHandler, RegisterResult>(handler => handler.HandleAsync(request, CancellationToken.None));

    private static async Task<IList<string>> RolesOfAsync(SqliteAuthHost host, string email)
    {
        await using AsyncServiceScope scope = host.CreateScope();
        UserManager<ApplicationUser> users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return await users.GetRolesAsync((await users.FindByEmailAsync(email))!);
    }
}
