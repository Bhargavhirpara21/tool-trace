namespace ToolTrace.Domain.Users;

/// <summary>
/// Who is acting right now, for attribution (FR-9.1). Inside an authenticated request this is the <c>sub</c> claim of
/// the validated access token; outside one (seeding, migrations, a future background job) it is
/// <see cref="WellKnownUserIds.System"/>. Never taken from a request body a client controls.
/// </summary>
public interface ICurrentUser
{
    /// <summary>The acting AspNetUsers id; <see cref="WellKnownUserIds.System"/> when no user is signed in.</summary>
    string UserId { get; }
}
