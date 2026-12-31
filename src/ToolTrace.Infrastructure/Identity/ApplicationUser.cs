using Microsoft.AspNetCore.Identity;

namespace ToolTrace.Infrastructure.Identity;

/// <summary>
/// A ToolTrace account (FR-1.1). Identity owns most columns: e-mail, the salted PBKDF2 password hash, the security
/// stamp and the lockout counters (FR-1.4). The type lives in Infrastructure because the Domain references nothing;
/// domain rows point at users only through their string id (see <c>WellKnownUserIds</c>).
/// </summary>
public class ApplicationUser : IdentityUser
{
    public ApplicationUser()
    {
    }

    public ApplicationUser(string userName)
        : base(userName)
    {
    }

    /// <summary>
    /// When an Admin deactivated the account; null while it can be used. An account is never deleted, because
    /// assignments, inspections and the audit log name it.
    /// </summary>
    public DateTime? DeactivatedAtUtc { get; set; }

    /// <summary>
    /// The password came from someone else (an Admin, the setup command). It opens nothing but the form that replaces
    /// it, so that afterwards only the account's owner knows the password and the audit log names the right person.
    /// </summary>
    public bool MustChangePassword { get; set; }
}
