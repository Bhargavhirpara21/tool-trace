using Microsoft.Extensions.Hosting;
using ToolTrace.Domain.Users;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>One seeded demo persona (PRD §4.2).</summary>
/// <param name="Id">The deterministic id the WP1.1 seed rows already reference.</param>
/// <param name="Email">Sign-in e-mail, also the user name.</param>
/// <param name="Role">The persona's single role.</param>
public sealed record DemoUser(string Id, string Email, string Role);

/// <summary>
/// The three demo accounts (FR-1.3). The password of the Supervisor and the Operator is published on purpose: those
/// accounts exist so reviewers can try the application. The Admin can delete data, so only a Development database
/// gives it the published password (<see cref="InitialPassword"/>).
/// </summary>
public static class DemoUsers
{
    /// <summary>The published demo password. Deliberately public; it is not a secret (FR-1.3).</summary>
    public const string Password = "Demo123!";

    public static DemoUser Admin { get; } = new(WellKnownUserIds.Admin, "admin@tooltrace.demo", RoleNames.Admin);

    public static DemoUser Supervisor { get; } =
        new(WellKnownUserIds.Supervisor, "supervisor@tooltrace.demo", RoleNames.Supervisor);

    public static DemoUser Operator { get; } =
        new(WellKnownUserIds.Operator, "operator@tooltrace.demo", RoleNames.Operator);

    public static IReadOnlyList<DemoUser> All { get; } = [Admin, Supervisor, Operator];

    /// <summary>
    /// Whether this is a demo account that visitors share: it is seeded in this environment and still has the published
    /// password. One visitor must not be able to change it and lock the others out.
    /// </summary>
    public static bool IsShared(string userId, string password, IHostEnvironment environment) =>
        SeedEnvironments.AllowsSeeding(environment)
        && password == Password
        && All.Any(demo => demo.Id == userId);

    /// <summary>
    /// The password <paramref name="user"/> is created with, or <c>null</c> when the account must not exist: an Admin
    /// outside Development for whom no password was configured.
    /// </summary>
    public static string? InitialPassword(DemoUser user, bool isDevelopment, string? configuredAdminPassword)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (user.Role != RoleNames.Admin)
        {
            return Password;
        }

        if (!string.IsNullOrWhiteSpace(configuredAdminPassword))
        {
            return configuredAdminPassword;
        }

        return isDevelopment ? Password : null;
    }
}
