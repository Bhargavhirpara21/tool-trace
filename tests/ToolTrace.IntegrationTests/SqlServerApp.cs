using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ToolTrace.Api.Features.Auth;
using ToolTrace.Domain.Common;
using ToolTrace.Infrastructure.Persistence;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.IntegrationTests;

/// <summary>
/// The whole application on an in-memory server, against a SQL Server database of its own: the real migrations, the
/// real demo seed and the real HTTP pipeline. One instance serves every test class of the collection.
/// </summary>
public sealed class SqlServerApp : IAsyncLifetime
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private WebApplicationFactory<Program>? _factory;

    public WebApplicationFactory<Program> Factory =>
        _factory ?? throw new InvalidOperationException($"Set {SqlServerFactAttribute.Variable} to run these tests.");

    /// <summary>The day it is at the company, which is not always the day in UTC.</summary>
    public DateOnly Today => Factory.Services.GetRequiredService<IClock>().Today();

    public Task InitializeAsync()
    {
        if (SqlServerFactAttribute.Server is not { } server)
        {
            return Task.CompletedTask; // every test of the collection is skipped
        }

        string database = new SqlConnectionStringBuilder(server) { InitialCatalog = $"ToolTraceTests_{Guid.NewGuid():N}" }
            .ConnectionString;

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            // Development: the app migrates and seeds its own database at startup, and checks every DI registration.
            builder.UseEnvironment("Development");
            builder.UseSetting("ConnectionStrings:ToolTraceDb", database);
            builder.UseSetting("Jwt:SigningKey", "test-only-signing-key-for-the-sql-server-tests-0123456789abcdef");

            // Not UTC, and the same wherever the tests run.
            builder.UseSetting("Company:TimeZone", "Europe/Berlin");

            // Every test signs in from the same address; the limit has its own tests without a database.
            builder.UseSetting("RateLimiting:Auth:TokenLimit", "100000");
            builder.UseSetting("RateLimiting:Auth:TokensPerPeriod", "100000");
            builder.UseSetting("Logging:LogLevel:Default", "Warning");
            builder.UseSetting("Logging:LogLevel:Microsoft.EntityFrameworkCore.Database.Command", "Warning");
        });
        _ = _factory.Server; // starts the application now: migrate and seed once

        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        if (_factory is null)
        {
            return;
        }

        await QueryAsync(db => db.Database.EnsureDeletedAsync());
        await _factory.DisposeAsync();
    }

    /// <summary>Reads or writes the database directly, outside any request.</summary>
    public async Task<T> QueryAsync<T>(Func<ToolTraceDbContext, Task<T>> query)
    {
        await using AsyncServiceScope scope = Factory.Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<ToolTraceDbContext>());
    }

    public HttpClient CreateClient() => Factory.CreateClient();

    public Task<HttpClient> AsAdminAsync() => SignedInAsync(DemoUsers.Admin.Email);

    public Task<HttpClient> AsSupervisorAsync() => SignedInAsync(DemoUsers.Supervisor.Email);

    public Task<HttpClient> AsOperatorAsync() => SignedInAsync(DemoUsers.Operator.Email);

    /// <summary>A client that sends the access token of a fresh sign-in with every request.</summary>
    public async Task<HttpClient> SignedInAsync(string email, string password = DemoUsers.Password)
    {
        HttpClient client = CreateClient();
        using HttpResponseMessage response = await client.PostAsJsonAsync("/api/v1/auth/login", new { email, password });
        response.EnsureSuccessStatusCode();
        AuthTokensResponse tokens = (await response.Content.ReadFromJsonAsync<AuthTokensResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        return client;
    }
}

[CollectionDefinition(Name)]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerApp>
{
    public const string Name = "SQL Server";
}

public static class HttpExtensions
{
    /// <summary>A write that states which version it edits.</summary>
    public static Task<HttpResponseMessage> SendIfMatchAsync(
        this HttpClient client, HttpMethod method, string path, object body, string version)
    {
        HttpRequestMessage request = new(method, path) { Content = JsonContent.Create(body, options: SqlServerApp.Json) };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return client.SendAsync(request);
    }

    public static async Task<T> ReadAsync<T>(this Task<HttpResponseMessage> response)
    {
        using HttpResponseMessage message = await response;
        string body = await message.Content.ReadAsStringAsync();
        Assert.True(message.IsSuccessStatusCode, $"{(int)message.StatusCode}: {body}");
        return JsonSerializer.Deserialize<T>(body, SqlServerApp.Json)!;
    }
}
