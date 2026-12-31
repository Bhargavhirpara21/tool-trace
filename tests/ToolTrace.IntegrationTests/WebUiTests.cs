using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ToolTrace.Api.Features.Users;
using ToolTrace.Api.Ui;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Persistence.Seeding;
using ToolTrace.Infrastructure.Spreadsheets;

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
    public async Task A_start_password_leads_to_the_form_that_replaces_it_and_then_into_the_application()
    {
        using HttpClient admin = await app.AsAdminAsync();
        string email = $"{Guid.NewGuid():N}@tooltrace.test";
        StartPasswordResponse created = await admin.PostAsJsonAsync("/api/v1/users", new { email, role = RoleNames.Operator })
            .ReadAsync<StartPasswordResponse>();
        using HttpClient browser = Browser();

        using HttpResponseMessage first = await SignInAsync(browser, email, created.StartPassword, returnUrl: "/tools");
        Assert.Equal("/password?reason=start&returnUrl=%2Ftools", first.Headers.Location!.OriginalString);
        using HttpResponseMessage stillOutside = await browser.GetAsync(Relative("/tools"));
        Assert.Equal(HttpStatusCode.Redirect, stillOutside.StatusCode);

        // The address was typed once; the form shows it again, although it is not part of the URL.
        string form = await browser.GetStringAsync(first.Headers.Location);
        Assert.Contains("Choose your own password", form, StringComparison.Ordinal);
        Assert.Contains($"value=\"{email}\"", form, StringComparison.Ordinal);

        const string own = "My-0wn-Passw0rd";
        foreach ((string current, string replacement, string repeat, string code) in new[]
        {
            (created.StartPassword, own, own + "x", "repeat"),
            (created.StartPassword, "password", "password", "weak"),
            (created.StartPassword, created.StartPassword, created.StartPassword, "same"),
            ("Wrong123!", own, own, "invalid"),
        })
        {
            using HttpResponseMessage refused = await ChangePasswordAsync(browser, email, current, replacement, repeat);
            Assert.Equal($"/password?reason=start&error={code}&returnUrl=%2Ftools", refused.Headers.Location!.OriginalString);
        }

        using HttpResponseMessage changed = await ChangePasswordAsync(browser, email, created.StartPassword, own, own);
        Assert.Equal("/tools", changed.Headers.Location!.OriginalString);
        Assert.Contains("DR-0001", await browser.GetStringAsync(Relative("/tools")), StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task A_deactivated_account_sees_nothing_more_and_cannot_come_back()
    {
        using HttpClient admin = await app.AsAdminAsync();
        string email = $"{Guid.NewGuid():N}@tooltrace.test";
        StartPasswordResponse created = await admin.PostAsJsonAsync("/api/v1/users", new { email, role = RoleNames.Operator })
            .ReadAsync<StartPasswordResponse>();
        const string own = "My-0wn-Passw0rd";
        using HttpClient browser = Browser();
        using HttpResponseMessage first = await SignInAsync(browser, email, created.StartPassword, returnUrl: "/tools");
        using HttpResponseMessage signedIn = await ChangePasswordAsync(browser, email, created.StartPassword, own, own);

        await admin.PostAsync(Relative($"/api/v1/users/{created.User.Id}/deactivate"), null).ReadAsync<UserResponse>();

        // The cookie is checked once a minute, what a page asks for every time.
        string tools = await browser.GetStringAsync(Relative("/tools"));
        Assert.DoesNotContain("DR-0001", tools, StringComparison.Ordinal);
        Assert.Contains(UiDispatcher.SessionEnded, tools, StringComparison.Ordinal);
        using HttpResponseMessage export = await browser.GetAsync(Relative("/tools/export"));
        Assert.Equal("/login", export.Headers.Location!.OriginalString);

        using HttpResponseMessage again = await SignInAsync(browser, email, own);
        Assert.Equal("/login?error=deactivated&returnUrl=%2F", again.Headers.Location!.OriginalString);
    }

    [SqlServerFact]
    public async Task The_account_pages_are_for_admins()
    {
        using HttpClient supervisor = Browser();
        using HttpResponseMessage signedIn = await SignInAsync(supervisor, DemoUsers.Supervisor.Email);

        foreach (string path in new[] { "/users", "/users/new", $"/users/{DemoUsers.Operator.Id}" })
        {
            using HttpResponseMessage refused = await supervisor.GetAsync(Relative(path));
            Assert.Equal("/access-denied", refused.Headers.Location!.AbsolutePath);
        }
    }

    [SqlServerFact]
    public async Task The_form_pages_are_for_supervisors_and_only_the_lists_and_details_for_operators()
    {
        using HttpClient browser = Browser();
        using HttpResponseMessage signedIn = await SignInAsync(browser, DemoUsers.Operator.Email);

        string[] forSupervisors =
        [
            "/tools/new", "/tools/1/edit", "/tools/import", DownloadEndpoints.ExamplePath,
            "/machines/new", "/machines/1/edit", "/orders/new", "/orders/1/edit",
        ];
        foreach (string path in forSupervisors)
        {
            using HttpResponseMessage refused = await browser.GetAsync(Relative(path));
            Assert.True(refused.Headers.Location?.AbsolutePath == "/access-denied", $"{path}: {(int)refused.StatusCode}");
        }

        foreach (string path in new[] { "/tools", "/tools/1", "/machines/1", "/orders", "/orders/list", "/orders/1" })
        {
            string page = await browser.GetStringAsync(Relative(path));
            Assert.DoesNotContain("/new\"", page, StringComparison.Ordinal);
            Assert.DoesNotContain("/edit\"", page, StringComparison.Ordinal);
            Assert.DoesNotContain("/import\"", page, StringComparison.Ordinal);
            Assert.DoesNotContain("Delete", page, StringComparison.Ordinal);
        }
    }

    [SqlServerFact]
    public async Task Every_page_renders_on_the_server()
    {
        int toolId = await app.QueryAsync(db => db.Tools.Where(t => t.ToolNumber == "DR-0001").Select(t => t.Id).SingleAsync());
        int holderId = await app.QueryAsync(db => db.Tools.Where(t => t.ToolNumber == "OT-0003").Select(t => t.Id).SingleAsync());
        int machineId = await app.QueryAsync(db => db.Machines.Where(m => m.MachineNumber == "M-01").Select(m => m.Id).SingleAsync());
        int draftId = await app.QueryAsync(db => db.ProductionOrders.Where(o => o.Status == OrderStatus.Draft).Select(o => o.Id).FirstAsync());
        int completedId = await app.QueryAsync(db => db.ProductionOrders.Where(o => o.Status == OrderStatus.Completed).Select(o => o.Id).FirstAsync());

        // In quality check, and its machine is in maintenance.
        int waitingId = await app.QueryAsync(db => db.ProductionOrders.Where(o => o.OrderNumber == "PO-2026-0008").Select(o => o.Id).SingleAsync());
        using HttpClient browser = Browser();
        using HttpResponseMessage signedIn = await SignInAsync(browser, DemoUsers.Admin.Email);

        (string Path, string Expected)[] pages =
        [
            ("/", "Machines running"),
            ("/tools?status=Worn&sort=-currentWear", "DR-0004"),
            ($"/tools/{toolId}", "Inspection history"),
            ("/tools/999999", "Tool not found"),
            ("/tools/new", "Add tool"),
            ($"/tools/new?copy={toolId}", "Filled in like DR-0001"),
            ($"/tools/{toolId}/edit", "Edit DR-0001"),
            ($"/tools/{toolId}/edit", "Diameter (mm)"),
            ("/tools?type=Other&sort=diameterMm", "OT-0003"),
            ($"/tools/{holderId}", "Collet chuck ER32 HSK-A63"),
            ($"/tools/{holderId}/edit", "Diameter (mm, optional)"),
            ("/tools/import", "Import a tool list"),
            ("/tools?q=1&status=Worn&sort=-name", "href=\"/tools/export?q=1&amp;status=Worn&amp;sort=-name\""),
            ("/tools/999999/edit", "Tool not found"),
            ("/machines?type=Lathe", "M-04"),
            ($"/machines/{machineId}", "Mounted tools"),
            ($"/machines/{machineId}", "Delete machine"),
            ("/machines/999999", "Machine not found"),
            ("/machines/new", "Add machine"),
            ($"/machines/{machineId}/edit", "Edit M-01"),
            ("/machines/999999/edit", "Machine not found"),
            ("/orders", "Quality check"),
            ("/orders/list?due=overdue&sort=dueDate", "PO-2026-0010"),
            ($"/orders/list?machine={machineId}&status=Draft&priority=Low&q=nothing", "No order matches."),
            ("/orders/new", "Create draft"),
            ($"/orders/{draftId}", "Next step"),
            ($"/orders/{waitingId}", "Reject needs the machine to be Running or Idle (it is Maintenance)."),
            ($"/orders/{completedId}", "Nothing more happens to it"),
            ("/orders/999999", "Order not found"),
            ($"/orders/{draftId}/edit", "Needed to release the order"),
            ($"/orders/{completedId}/edit", "Only a draft can be edited"),
            ("/orders/999999/edit", "Order not found"),
            ("/audit?entityType=Tool&from=2000-01-01", "Created"),
            ("/audit?entityType=User", "Record type"),
            ("/users?role=Supervisor", DemoUsers.Supervisor.Email),
            ("/users/new", "What each role may do"),
            ($"/users/{DemoUsers.Operator.Id}", "Deactivate account"),
            ($"/users/{DemoUsers.Admin.Id}", "This is your own account"),
            ($"/users/{Guid.NewGuid()}", "Account not found"),
            ("/password", "Change your password"),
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
    public async Task Times_and_days_are_those_of_the_company()
    {
        // Half past eleven in the evening in UTC is half past one on the next day in Berlin, in summer.
        string record = TestData.Number("R");
        await app.QueryAsync(db =>
        {
            db.AuditEntries.Add(new AuditEntry
            {
                EntityType = nameof(Tool),
                EntityId = record,
                Action = AuditAction.Updated,
                UserId = WellKnownUserIds.System,
                TimestampUtc = new DateTime(2020, 6, 30, 23, 30, 0, DateTimeKind.Utc),
            });
            return db.SaveChangesAsync();
        });
        using HttpClient browser = Browser();
        using HttpResponseMessage signedIn = await SignInAsync(browser, DemoUsers.Admin.Email);

        string thatDay = await browser.GetStringAsync(Relative($"/audit?entityId={record}&from=2020-07-01&to=2020-07-01"));
        string theDayBefore = await browser.GetStringAsync(Relative($"/audit?entityId={record}&to=2020-06-30"));

        Assert.Contains("title=\"2020-06-30 23:30 UTC\">2020-07-01 01:30</time>", thatDay, StringComparison.Ordinal);
        Assert.Contains("No entry matches.", theDayBefore, StringComparison.Ordinal);
        Assert.Contains("time zone Europe/Berlin", await browser.GetStringAsync(Relative("/status")), StringComparison.Ordinal);
    }

    [SqlServerFact]
    public async Task The_tools_of_the_list_can_be_downloaded_as_a_workbook()
    {
        using HttpClient browser = Browser();
        using HttpResponseMessage anonymous = await browser.GetAsync(Relative("/tools/export"));
        Assert.Equal("/login?ReturnUrl=%2Ftools%2Fexport", anonymous.Headers.Location!.PathAndQuery);
        using HttpResponseMessage signedIn = await SignInAsync(browser, DemoUsers.Operator.Email);

        using HttpResponseMessage response = await browser.GetAsync(Relative("/tools/export?type=Drill&sort=-toolNumber&status=nonsense"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(WorkbookWriter.ContentType, response.Content.Headers.ContentType!.MediaType);
        Assert.Matches("^tools-20[0-9]{2}-[0-9]{2}-[0-9]{2}\\.xlsx$", response.Content.Headers.ContentDisposition!.FileName!);
        Assert.True(response.Headers.CacheControl!.NoStore);

        List<string> expected = await app.QueryAsync(db => db.Tools.Where(tool => tool.Type == ToolType.Drill)
            .OrderByDescending(tool => tool.ToolNumber).Select(tool => tool.ToolNumber).ToListAsync());
        string? machine = await app.QueryAsync(db => db.ToolAssignments
            .Where(assignment => assignment.ReleasedAtUtc == null && assignment.Tool!.ToolNumber == "DR-0001")
            .Select(assignment => assignment.Machine!.MachineNumber).SingleOrDefaultAsync());
        using WorkbookReader workbook = WorkbookReader.Open(await response.Content.ReadAsByteArrayAsync());
        SheetRow[] rows = [.. workbook.Rows("Tools").Skip(1)];
        Assert.Equal(expected, rows.Select(row => row[1].Text));
        Assert.Equal(machine ?? "", rows.Single(row => row[1].Text == "DR-0001")[12].Text);
    }

    [SqlServerFact]
    public async Task The_example_file_opens_as_a_workbook()
    {
        using HttpClient browser = Browser();
        using HttpResponseMessage signedIn = await SignInAsync(browser, DemoUsers.Supervisor.Email);

        using WorkbookReader example = WorkbookReader.Open(await browser.GetByteArrayAsync(Relative(DownloadEndpoints.ExamplePath)));

        Assert.Equal(["Tools", "Explanation"], example.Sheets);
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

    [SqlServerFact]
    public async Task A_new_version_in_another_folder_signs_nobody_out()
    {
        DirectoryInfo server = Directory.CreateTempSubdirectory("tooltrace-server-");
        try
        {
            string cookie;
            await using (WebApplicationFactory<Program> before = InstalledIn(server, "version-1"))
            {
                using HttpClient browser = before.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
                using HttpResponseMessage signedIn = await SignInAsync(browser, DemoUsers.Operator.Email);
                cookie = signedIn.Headers.GetValues("Set-Cookie")
                    .Single(value => value.StartsWith("ToolTrace.Auth=", StringComparison.Ordinal)).Split(';')[0];
            }

            await using WebApplicationFactory<Program> after = InstalledIn(server, "version-2");
            using HttpClient returning = after.CreateClient(
                new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, HandleCookies = false });
            returning.DefaultRequestHeaders.Add("Cookie", cookie);
            using HttpResponseMessage page = await returning.GetAsync(Relative("/tools"));

            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.Contains(DemoUsers.Operator.Email, await page.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }
        finally
        {
            server.Delete(recursive: true);
        }
    }

    [SqlServerFact]
    public async Task Too_many_attempts_lead_back_to_the_form_with_a_sentence()
    {
        await using WebApplicationFactory<Program> strict = app.Factory.WithWebHostBuilder(builder => builder
            .UseSetting("RateLimiting:Auth:TokenLimit", "1")
            .UseSetting("RateLimiting:Auth:TokensPerPeriod", "1"));
        using HttpClient browser = strict.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using HttpResponseMessage first = await SignInAsync(browser, "nobody@tooltrace.test", "Wrong123!");
        Assert.StartsWith("/login?error=invalid", first.Headers.Location!.OriginalString, StringComparison.Ordinal);

        using HttpResponseMessage signIn = await SignInAsync(browser, "nobody@tooltrace.test", "Wrong123!");
        using HttpResponseMessage password = await ChangePasswordAsync(browser, "nobody@tooltrace.test", "a", "b", "b");
        Assert.Equal("/login?error=busy", signIn.Headers.Location!.OriginalString);
        Assert.Equal("/password?error=busy", password.Headers.Location!.OriginalString);
        Assert.Contains("Wait a minute", await browser.GetStringAsync(password.Headers.Location), StringComparison.Ordinal);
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

    /// <summary>The application as it is published into a folder of its own, next to the one that keeps the keys.</summary>
    private WebApplicationFactory<Program> InstalledIn(DirectoryInfo server, string folder)
    {
        const string settings = "appsettings.json";
        string contentRoot = server.CreateSubdirectory(folder).FullName;
        string original = app.Factory.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
        File.Copy(Path.Combine(original, settings), Path.Combine(contentRoot, settings));

        return app.Factory.WithWebHostBuilder(builder => builder
            .UseContentRoot(contentRoot)
            .UseSetting("DataProtection:KeysFolder", Path.Combine(server.FullName, "keys")));
    }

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

    /// <summary>Fills in the form that a start password opened, for somebody who wanted to see the tools.</summary>
    private static async Task<HttpResponseMessage> ChangePasswordAsync(
        HttpClient browser, string email, string current, string replacement, string repeat)
    {
        using FormUrlEncodedContent form = new(
        [
            new("__RequestVerificationToken", await FormTokenAsync(browser, "/password")),
            new("email", email),
            new("currentPassword", current),
            new("newPassword", replacement),
            new("repeatPassword", repeat),
            new("reason", "start"),
            new("returnUrl", "/tools"),
        ]);
        return await browser.PostAsync(Relative("/account/password"), form);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" value=\"([^\"]+)\"")]
    private static partial Regex TokenField();
}
