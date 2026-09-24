using ToolTrace.Domain.Users;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>One seeded demo persona (PRD §4.2).</summary>
/// <param name="Id">The deterministic id the WP1.1 seed rows already reference.</param>
/// <param name="Email">Sign-in e-mail, also the user name.</param>
/// <param name="Role">The persona's single role.</param>
public sealed record DemoUser(string Id, string Email, string Role);

/// <summary>
/// The three public demo accounts (FR-1.3). Their password is published on purpose (README, Swagger description and
/// the login page in later phases): these accounts exist so reviewers can try every role.
/// </summary>
public static class DemoUsers
{
    /// <summary>The published password of every demo persona. Deliberately public; it is not a secret (FR-1.3).</summary>
    public const string Password = "Demo123!";

    public static DemoUser Admin { get; } = new(WellKnownUserIds.Admin, "admin@tooltrace.demo", RoleNames.Admin);

    public static DemoUser Supervisor { get; } =
        new(WellKnownUserIds.Supervisor, "supervisor@tooltrace.demo", RoleNames.Supervisor);

    public static DemoUser Operator { get; } =
        new(WellKnownUserIds.Operator, "operator@tooltrace.demo", RoleNames.Operator);

    public static IReadOnlyList<DemoUser> All { get; } = [Admin, Supervisor, Operator];
}
