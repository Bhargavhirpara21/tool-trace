using Microsoft.AspNetCore.Identity;

namespace ToolTrace.Infrastructure.Identity;

/// <summary>
/// A ToolTrace account (FR-1.1). Identity owns the columns: e-mail, the salted PBKDF2 password hash, the security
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
}
