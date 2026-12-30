using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence.Seeding;
using ToolTrace.UnitTests.Auth;

namespace ToolTrace.UnitTests.Seeding;

/// <summary>Which demo accounts can sign in, by environment: the Admin must not have a published password in Demo.</summary>
public sealed class IdentitySeederTests
{
    private const string AdminPassword = "Chosen-9-for-this-demo";

    private readonly FakeEnvironment _environment = new();
    private readonly IConfigurationRoot _configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();

    [Fact]
    public async Task In_Development_all_three_accounts_have_the_published_password()
    {
        await using SqliteAuthHost host = await CreateHostAsync(Environments.Development);

        await SeedAsync(host);

        foreach (DemoUser demo in DemoUsers.All)
        {
            Assert.True(await CanSignInAsync(host, demo, DemoUsers.Password), demo.Email);
        }
    }

    [Fact]
    public async Task In_Demo_without_a_configured_password_there_is_no_admin()
    {
        await using SqliteAuthHost host = await CreateHostAsync(SeedEnvironments.Demo);

        await SeedAsync(host);

        Assert.False(await ExistsAsync(host, DemoUsers.Admin));
        Assert.True(await CanSignInAsync(host, DemoUsers.Supervisor, DemoUsers.Password));
        Assert.True(await CanSignInAsync(host, DemoUsers.Operator, DemoUsers.Password));
    }

    [Fact]
    public async Task In_Demo_the_admin_gets_the_configured_password()
    {
        _configuration[IdentitySeeder.AdminPasswordKey] = AdminPassword;
        await using SqliteAuthHost host = await CreateHostAsync(SeedEnvironments.Demo);

        await SeedAsync(host);

        Assert.True(await CanSignInAsync(host, DemoUsers.Admin, AdminPassword));
        Assert.False(await CanSignInAsync(host, DemoUsers.Admin, DemoUsers.Password));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(AdminPassword)]
    public async Task A_Development_database_run_as_Demo_loses_the_published_admin_password(string? configured)
    {
        await using SqliteAuthHost host = await CreateHostAsync(Environments.Development);
        await SeedAsync(host);

        _environment.EnvironmentName = SeedEnvironments.Demo;
        _configuration[IdentitySeeder.AdminPasswordKey] = configured;
        await SeedAsync(host);

        Assert.False(await CanSignInAsync(host, DemoUsers.Admin, DemoUsers.Password));
        Assert.Equal(configured is not null, await CanSignInAsync(host, DemoUsers.Admin, AdminPassword));
    }

    private Task<SqliteAuthHost> CreateHostAsync(string environmentName)
    {
        _environment.EnvironmentName = environmentName;
        return SqliteAuthHost.CreateAsync(services =>
        {
            services.AddSingleton<IHostEnvironment>(_environment);
            services.AddSingleton<IConfiguration>(_configuration);
        });
    }

    private static Task<bool> SeedAsync(SqliteAuthHost host) =>
        host.InScopeAsync<IdentitySeeder, bool>(async seeder =>
        {
            await seeder.SeedAsync();
            return true;
        });

    private static Task<bool> ExistsAsync(SqliteAuthHost host, DemoUser demo) =>
        host.InScopeAsync<UserManager<ApplicationUser>, bool>(
            async users => await users.FindByIdAsync(demo.Id) is not null);

    private static Task<bool> CanSignInAsync(SqliteAuthHost host, DemoUser demo, string password) =>
        host.InScopeAsync<UserManager<ApplicationUser>, bool>(async users =>
        {
            ApplicationUser? user = await users.FindByIdAsync(demo.Id);
            return user is not null
                && await users.CheckPasswordAsync(user, password)
                && await users.IsInRoleAsync(user, demo.Role);
        });

    private sealed class FakeEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;

        public string ApplicationName { get; set; } = "ToolTrace.Api";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
