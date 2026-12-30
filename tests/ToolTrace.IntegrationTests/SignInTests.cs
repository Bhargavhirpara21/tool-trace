using System.Net;
using System.Net.Http.Json;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.IntegrationTests;

/// <summary>Sign-in behaviour that only a real database shows: what happens when requests arrive together.</summary>
[Collection(SqlServerCollection.Name)]
public sealed class SignInTests(SqlServerApp app)
{
    private const string Password = "Str0ng!pass";

    [SqlServerFact]
    public async Task The_app_is_ready_and_every_demo_account_signs_in()
    {
        using HttpClient anonymous = app.CreateClient();
        using HttpResponseMessage ready = await anonymous.GetAsync(new Uri("/health/ready", UriKind.Relative));
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);

        foreach (DemoUser demo in DemoUsers.All)
        {
            using HttpClient client = await app.SignedInAsync(demo.Email);
            MeResponse me = await client.GetAsync(new Uri("/api/v1/auth/me", UriKind.Relative)).ReadAsync<MeResponse>();
            Assert.Equal([demo.Role], me.Roles);
        }
    }

    [SqlServerFact]
    public async Task Of_thirty_wrong_passwords_sent_together_only_five_are_checked()
    {
        using HttpClient client = app.CreateClient();
        string email = await RegisterAsync(client);

        HttpStatusCode[] answers = await Task.WhenAll(Enumerable.Range(0, 30)
            .Select(_ => LoginStatusAsync(client, email, "Wrong123!")));

        // Four checked and refused; the fifth locks the account; the other 25 never reach the password.
        Assert.Equal(4, answers.Count(status => status == HttpStatusCode.Unauthorized));
        Assert.Equal(26, answers.Count(status => status == HttpStatusCode.Locked));
        Assert.Equal(HttpStatusCode.Locked, await LoginStatusAsync(client, email, Password));
    }

    [SqlServerFact]
    public async Task A_refresh_token_sent_twice_at_once_works_once_and_ends_the_family()
    {
        using HttpClient client = app.CreateClient();
        string email = await RegisterAsync(client);
        AuthTokensResponse signedIn = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password = Password })
            .ReadAsync<AuthTokensResponse>();

        HttpResponseMessage[] answers = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = signedIn.RefreshToken })));

        HttpResponseMessage winner = Assert.Single(answers, response => response.StatusCode == HttpStatusCode.OK);
        Assert.All(answers.Where(response => response != winner),
            response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));

        // A replayed token means two parties hold it, so the winner's new token is revoked as well.
        AuthTokensResponse next = (await winner.Content.ReadFromJsonAsync<AuthTokensResponse>(SqlServerApp.Json))!;
        using HttpResponseMessage afterwards =
            await client.PostAsJsonAsync("/api/v1/auth/refresh", new { refreshToken = next.RefreshToken });
        Assert.Equal(HttpStatusCode.Unauthorized, afterwards.StatusCode);
    }

    [SqlServerFact]
    public async Task Registrations_of_one_address_at_the_same_time_create_one_account()
    {
        using HttpClient client = app.CreateClient();
        string email = $"{Guid.NewGuid():N}@tooltrace.test";

        HttpResponseMessage[] answers = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(_ => client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password })));

        Assert.Single(answers, response => response.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, answers.Count(response => response.StatusCode == HttpStatusCode.Conflict));
    }

    private static async Task<string> RegisterAsync(HttpClient client)
    {
        string email = $"{Guid.NewGuid():N}@tooltrace.test";
        using HttpResponseMessage response =
            await client.PostAsJsonAsync("/api/v1/auth/register", new { email, password = Password });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return email;
    }

    private static async Task<HttpStatusCode> LoginStatusAsync(HttpClient client, string email, string password)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        return response.StatusCode;
    }
}
