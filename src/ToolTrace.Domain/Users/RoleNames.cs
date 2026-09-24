namespace ToolTrace.Domain.Users;

/// <summary>
/// The three roles of PRD §4.2. Stored in <c>AspNetRoles</c>, copied into the access token as <c>role</c> claims,
/// and the vocabulary the order state machine (WP1.6) uses for its role checks.
/// </summary>
public static class RoleNames
{
    /// <summary>Everything, including user management, deletes and the audit log.</summary>
    public const string Admin = "Admin";

    /// <summary>Manages orders, tools and machines; releases and completes orders.</summary>
    public const string Supervisor = "Supervisor";

    /// <summary>Views everything, logs inspections, updates order progress, assigns tools.</summary>
    public const string Operator = "Operator";

    /// <summary>Every role, most privileged first.</summary>
    public static IReadOnlyList<string> All { get; } = [Admin, Supervisor, Operator];
}
