using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.IntegrationTests;

/// <summary>
/// The pages on the same pipeline as the API, as a browser without scripts sees them: the sign-in cookie, the redirects,
/// and what each page renders on the server.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed partial class WebUiTests(SqlServerApp app)
{
    [SqlServerFact]
    public async Task Anonymous_visitors_are_sent_to_sign_in_and_api_calls_are_refused_without_a_redirect()
    {
        using HttpClient browser = Browser();

        using HttpResponseMessage page = await browser.GetAsync(Relative("/tools"));
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.Equal("/login?ReturnUrl=%2Ftools", page.Headers.Location!.PathAndQuery);

        using HttpResponseMessage api = await browser.GetAsync(Relative("/api/v1/tools"));
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);
    }

    [SqlServerFact]
    public async Task Signing_in_opens_the_pages_and_returns_to_the_one_asked_for()
    {
        using HttpClient browser = Browser();

        using HttpResponseMessage answer = await SignInAsync(browser, DemoUsers.Operator.Email, returnUrl: "/tools");
        Assert.Equal("/tools", answer.Headers.Location!.OriginalString);

        string tools = await browser.GetStringAsync(Relative("/tools"));
        Assert.Contains("DR-0001", tools, StringComparison.Ordinal);
        Assert.Contains(DemoUsers.Operator.Email, tools, StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task The_cookie_of_a_page_does_not_open_the_api_and_a_token_does_not_open_a_page()
    {
        // A cross-site request carries cookies by itself, so /api must not listen to them.
        using HttpClient browser = Browser();
        using HttpResponseMessage signedIn = await SignInAsync(browser, DemoUsers.Admin.Email);
        using HttpResponseMessage api = await browser.GetAsync(Relative("/api/v1/tools"));
        Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);

        using HttpClient apiClient = await app.AsAdminAsync();
        using HttpClient withToken = Browser();
        withToken.DefaultRequestHeaders.Authorization = apiClient.DefaultRequestHeaders.Authorization;
        using HttpResponseMessage page = await withToken.GetAsync(Relative("/tools"));
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
    }

    [SqlServerFact]
    public async Task A_wrong_password_comes_back_to_the_form()
    {
        using HttpClient browser = Browser();

        using HttpResponseMessage answer = await SignInAsync(browser, "nobody@tooltrace.test", "Wrong123!");

        Assert.Equal("/login?error=invalid&returnUrl=%2F", answer.Headers.Location!.OriginalString);
        string form = await browser.GetStringAsync(answer.Headers.Location);
        Assert.Contains("Wrong e-mail or password.", form, StringComparison.Ordinal);
    }

    [SqlServerTheory]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example")]
    [InlineData("/\t/evil.example")]
    public async Task Sign_in_never_follows_an_address_outside_the_site(string returnUrl)
    {
        using HttpClient browser = Browser();

        using HttpResponseMessage answer = await SignInAsync(browser, DemoUsers.Operator.Email, returnUrl: returnUrl);

        Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
        Assert.Equal("/", answer.Headers.Location!.OriginalString);
    }

    [SqlServerFact]
    public async Task The_audit_log_page_is_for_admins()
    {
        using HttpClient supervisor = Browser();
        using HttpResponseMessage first = await SignInAsync(supervisor, DemoUsers.Supervisor.Email);
        using HttpResponseMessage refused = await supervisor.GetAsync(Relative("/audit"));
        Assert.Equal("/access-denied", refused.Headers.Location!.AbsolutePath);

        using HttpClient admin = Browser();
        using HttpResponseMessage second = await SignInAsync(admin, DemoUsers.Admin.Email);
        using HttpResponseMessage allowed = await admin.GetAsync(Relative("/audit"));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [SqlServerFact]
    public async Task Every_page_renders_on_the_server()
    {
        int toolId = await app.QueryAsync(db => db.Tools.Where(t => t.ToolNumber == "DR-0001").Select(t => t.Id).SingleAsync());
        int machineId = await app.QueryAsync(db => db.Machines.Where(m => m.MachineNumber == "M-01").Select(m => m.Id).SingleAsync());
        using HttpClient browser = Browser();
        using HttpResponseMessage signedIn = await SignInAsync(browser, DemoUsers.Admin.Email);

        (string Path, string Expected)[] pages =
        [
            ("/", "Machines running"),
            ("/tools?status=Worn&sort=-currentWear", "DR-0004"),
            ($"/tools/{toolId}", "Inspection history"),
            ("/tools/999999", "Tool not found"),
            ("/machines?type=Lathe", "M-04"),
            ($"/machines/{machineId}", "Mounted tools"),
            ("/machines/999999", "Machine not found"),
            ("/orders", "Quality check"),
            ("/audit?entityType=Tool&from=2000-01-01", "Created"),
            ("/status", "System status"),
        ];
        foreach ((string path, string expected) in pages)
        {
            using HttpResponseMessage response = await browser.GetAsync(Relative(path));
            string html = await response.Content.ReadAsStringAsync();

            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode}");
            Assert.True(html.Contains(expected, StringComparison.Ordinal), $"{path} does not show '{expected}'");
        }
    }

    [SqlServerFact]
    public async Task Signing_out_needs_the_forms_token_and_ends_the_session()
    {
        using HttpClient browser = Browser();
        using HttpResponseMessage signedIn = await SignInAsync(browser, DemoUsers.Operator.Email);

        using HttpResponseMessage forged = await browser.PostAsync(Relative("/account/logout"), new FormUrlEncodedContent([]));
        using HttpResponseMessage still = await browser.GetAsync(Relative("/"));
        Assert.Equal(HttpStatusCode.OK, still.StatusCode);

        using HttpResponseMessage signedOut = await browser.PostAsync(Relative("/account/logout"),
            new FormUrlEncodedContent([new("__RequestVerificationToken", await FormTokenAsync(browser, "/"))]));
        Assert.Equal("/login", signedOut.Headers.Location!.OriginalString);
        using HttpResponseMessage gone = await browser.GetAsync(Relative("/"));
        Assert.Equal(HttpStatusCode.Redirect, gone.StatusCode);
    }

    [SqlServerFact]
    public async Task Sign_in_works_outside_development_when_https_ends_before_the_application()
    {
        // Outside Development the seeder takes the published password off the Admin, which the other tests share.
        await using WebApplicationFactory<Program> deployed = app.Factory.WithWebHostBuilder(builder => builder
            .UseEnvironment("Demo")
            .UseSetting(IdentitySeeder.AdminPasswordKey, DemoUsers.Password));
        using HttpClient browser = deployed.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using HttpResponseMessage form = await browser.GetAsync(Relative("/login"));
        Assert.Equal(HttpStatusCode.OK, form.StatusCode);
        using HttpResponseMessage answer = await SignInAsync(browser, DemoUsers.Operator.Email);
        Assert.Equal("/", answer.Headers.Location!.OriginalString);

        // The cookie that signs in is still marked for https only.
        string cookie = Assert.Single(answer.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith("ToolTrace.Auth=", StringComparison.Ordinal));
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
    }

    [SqlServerTheory]
    [InlineData("/app.css", "text/css")]
    [InlineData("/favicon.svg", "image/svg+xml")]
    [InlineData("/_framework/blazor.web.js", "text/javascript")]
    public async Task What_the_pages_load_is_served_to_anyone(string path, string contentType)
    {
        using HttpClient anonymous = Browser();

        using HttpResponseMessage response = await anonymous.GetAsync(Relative(path));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, response.Content.Headers.ContentType!.MediaType);
    }

    private static Uri Relative(string path) => new(path, UriKind.Relative);

    /// <summary>A client that keeps cookies and shows redirects instead of following them.</summary>
    private HttpClient Browser() =>
        app.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static async Task<string> FormTokenAsync(HttpClient browser, string page) =>
        TokenField().Match(await browser.GetStringAsync(Relative(page))).Groups[1].Value;

    private static async Task<HttpResponseMessage> SignInAsync(
        HttpClient browser, string email, string password = DemoUsers.Password, string returnUrl = "")
    {
        using FormUrlEncodedContent form = new(
        [
            new("__RequestVerificationToken", await FormTokenAsync(browser, "/login")),
            new("email", email),
            new("password", password),
            new("returnUrl", returnUrl),
        ]);
        return await browser.PostAsync(Relative("/account/login"), form);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" value=\"([^\"]+)\"")]
    private static partial Regex TokenField();
}
