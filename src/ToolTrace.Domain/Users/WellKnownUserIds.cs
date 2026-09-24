namespace ToolTrace.Domain.Users;

/// <summary>
/// Deterministic Identity user ids shared by the seed data (WP1.1) and the Identity seeding (WP1.3).
/// The user-reference columns (<c>AssignedByUserId</c>, <c>MeasuredByUserId</c>, <c>UploadedByUserId</c>,
/// <c>AuditEntry.UserId</c>) store these values; WP1.3 creates <c>AspNetUsers</c> rows with exactly these ids
/// and only then attaches the foreign keys.
/// </summary>
public static class WellKnownUserIds
{
    /// <summary>The non-loginable actor for unattended changes: seeding, migrations, background jobs.</summary>
    public const string System = "system";

    /// <summary>Demo persona <c>admin@tooltrace.demo</c> (PRD §4.2).</summary>
    public const string Admin = "8d0f3c1e-6a1b-4c52-9e3a-000000000001";

    /// <summary>Demo persona <c>supervisor@tooltrace.demo</c> (PRD §4.2).</summary>
    public const string Supervisor = "8d0f3c1e-6a1b-4c52-9e3a-000000000002";

    /// <summary>Demo persona <c>operator@tooltrace.demo</c> (PRD §4.2).</summary>
    public const string Operator = "8d0f3c1e-6a1b-4c52-9e3a-000000000003";

    /// <summary>Maximum length of a user-id column: matches Identity's <c>AspNetUsers.Id</c> (nvarchar(450)).</summary>
    public const int MaxLength = 450;
}
