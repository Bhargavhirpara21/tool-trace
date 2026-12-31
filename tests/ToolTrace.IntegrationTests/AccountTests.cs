using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common;
using ToolTrace.Api.Features.Users;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.IntegrationTests;

/// <summary>Accounts over HTTP, on the database that decides about requests that arrive together.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class AccountTests(SqlServerApp app)
{
    private const string Own = "My-0wn-Passw0rd";

    [SqlServerFact]
    public async Task From_a_new_account_to_the_first_sign_in_with_a_password_of_ones_own()
    {
        using HttpClient admin = await app.AsAdminAsync();
        using HttpClient person = app.CreateClient();
        StartPasswordResponse created = await CreateAsync(admin, RoleNames.Supervisor);

        using HttpResponseMessage first = await person.PostAsJsonAsync("/api/v1/auth/login",
            new { created.User.Email, password = created.StartPassword });
        Assert.Equal(HttpStatusCode.Forbidden, first.StatusCode);
        Assert.Equal("Account.PasswordChangeRequired",
            (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rule").GetString());

        using HttpResponseMessage changed = await person.PostAsJsonAsync("/api/v1/auth/password",
            new { created.User.Email, currentPassword = created.StartPassword, newPassword = Own });
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);

        using HttpClient signedIn = await app.SignedInAsync(created.User.Email!, Own);
        using HttpResponseMessage tools = await signedIn.GetAsync(Relative("/api/v1/tools"));
        Assert.Equal(HttpStatusCode.OK, tools.StatusCode);
    }

    [SqlServerFact]
    public async Task What_an_admin_does_to_an_account_ends_its_tokens_at_once()
    {
        using HttpClient admin = await app.AsAdminAsync();
        (HttpClient client, UserResponse user) = await NewPersonAsync(admin, RoleNames.Operator);
        using HttpClient person = client;
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(person, "/api/v1/machines"));

        // Promoted: the token still says Operator, so it ends, and the next sign-in carries the new role.
        await admin.PutAsJsonAsync($"/api/v1/users/{user.Id}/role", new { role = RoleNames.Supervisor }).ReadAsync<UserResponse>();
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(person, "/api/v1/machines"));

        using HttpClient again = await app.SignedInAsync(user.Email!, Own);
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(again, "/api/v1/machines"));
        await admin.PostAsync(Relative($"/api/v1/users/{user.Id}/deactivate"), null).ReadAsync<UserResponse>();
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(again, "/api/v1/machines"));
    }

    [SqlServerFact]
    public async Task Accounts_are_for_admins_only()
    {
        foreach (Task<HttpClient> signIn in new[] { app.AsOperatorAsync(), app.AsSupervisorAsync() })
        {
            using HttpClient client = await signIn;
            Assert.Equal(HttpStatusCode.Forbidden, await StatusAsync(client, "/api/v1/users"));
            using HttpResponseMessage create = await client.PostAsJsonAsync("/api/v1/users",
                new { email = "me@tooltrace.test", role = RoleNames.Admin });
            Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        }
    }

    [SqlServerFact]
    public async Task Two_admins_who_demote_each_other_at_the_same_moment_leave_one_admin()
    {
        using HttpClient admin = await app.AsAdminAsync();
        string demoAdmin = DemoUsers.Admin.Id;
        (HttpClient first, UserResponse firstUser) = await NewPersonAsync(admin, RoleNames.Admin);
        (HttpClient second, UserResponse secondUser) = await NewPersonAsync(admin, RoleNames.Admin);
        using HttpClient a = first;
        using HttpClient b = second;

        // Only these two are left, for as long as this test runs.
        await a.PostAsync(Relative($"/api/v1/users/{demoAdmin}/deactivate"), null).ReadAsync<UserResponse>();
        try
        {
            object body = new { role = RoleNames.Operator };
            HttpResponseMessage[] answers = await Task.WhenAll(
                a.PutAsJsonAsync($"/api/v1/users/{secondUser.Id}/role", body),
                b.PutAsJsonAsync($"/api/v1/users/{firstUser.Id}/role", body));

            Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);

            // The other one lost the race: refused as the last Admin, or because the caller is no Admin any more.
            Assert.Single(answers, answer =>
                answer.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
            Assert.Equal(1, await app.QueryAsync(db => db.Users.CountAsync(user =>
                (user.Id == firstUser.Id || user.Id == secondUser.Id)
                && db.UserRoles.Any(link => link.UserId == user.Id
                    && db.Roles.Any(role => role.Id == link.RoleId && role.Name == RoleNames.Admin)))));
        }
        finally
        {
            await app.QueryAsync(db => db.Users.Where(user => user.Id == demoAdmin)
                .ExecuteUpdateAsync(set => set.SetProperty(user => user.DeactivatedAtUtc, (DateTime?)null)));
        }
    }

    [SqlServerFact]
    public async Task The_same_address_created_twice_at_once_is_one_account()
    {
        using HttpClient admin = await app.AsAdminAsync();
        string email = $"{Guid.NewGuid():N}@tooltrace.test";

        HttpResponseMessage[] answers = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => admin.PostAsJsonAsync("/api/v1/users", new { email, role = RoleNames.Operator })));

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, answers.Count(answer => answer.StatusCode == HttpStatusCode.Conflict));
    }

    [SqlServerFact]
    public async Task The_list_pages_sorts_and_filters_on_the_server()
    {
        using HttpClient admin = await app.AsAdminAsync();
        string mark = Guid.NewGuid().ToString("N")[..8];
        foreach (string name in new[] { "b", "a", "c" })
        {
            await CreateAsync(admin, RoleNames.Operator, $"{name}-{mark}@tooltrace.test");
        }

        PagedResult<UserResponse> page = await admin.GetAsync(Relative($"/api/v1/users?q={mark}&sort=-email&pageSize=2"))
            .ReadAsync<PagedResult<UserResponse>>();

        Assert.Equal((3, 2), (page.TotalCount, page.TotalPages));
        Assert.Equal([$"c-{mark}@tooltrace.test", $"b-{mark}@tooltrace.test"], page.Items.Select(user => user.Email!));
        Assert.All(page.Items, user => Assert.True(user.MustChangePassword));
    }

    private static Uri Relative(string path) => new(path, UriKind.Relative);

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string path)
    {
        using HttpResponseMessage response = await client.GetAsync(Relative(path));
        return response.StatusCode;
    }

    private static Task<StartPasswordResponse> CreateAsync(HttpClient admin, string role, string? email = null) =>
        admin.PostAsJsonAsync("/api/v1/users", new { email = email ?? $"{Guid.NewGuid():N}@tooltrace.test", role })
            .ReadAsync<StartPasswordResponse>();

    /// <summary>An account whose owner has chosen a password and is signed in.</summary>
    private async Task<(HttpClient Client, UserResponse User)> NewPersonAsync(HttpClient admin, string role)
    {
        StartPasswordResponse created = await CreateAsync(admin, role);
        using HttpClient anonymous = app.CreateClient();
        using HttpResponseMessage changed = await anonymous.PostAsJsonAsync("/api/v1/auth/password",
            new { created.User.Email, currentPassword = created.StartPassword, newPassword = Own });
        changed.EnsureSuccessStatusCode();
        return (await app.SignedInAsync(created.User.Email!, Own), created.User);
    }
}
