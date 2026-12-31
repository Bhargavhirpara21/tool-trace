using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Users;

/// <summary>Whether an account can be used.</summary>
public enum AccountStatus
{
    Active,
    Deactivated,
}

/// <summary>One account, as an Admin sees it. No password, hash or stamp is ever part of it.</summary>
/// <param name="Id">The account's id, as in the audit log and in the <c>…ByUserId</c> fields.</param>
/// <param name="Email">Its e-mail address, which is also the sign-in name.</param>
/// <param name="Role">Admin, Supervisor or Operator; null for an account without a role, which can do nothing.</param>
/// <param name="Status">Active or Deactivated.</param>
/// <param name="DeactivatedAtUtc">When it was deactivated.</param>
/// <param name="MustChangePassword">
/// It still has its start password: its owner has not signed in since the account was created or its password reset.
/// </param>
/// <param name="LockedUntilUtc">Locked after wrong passwords until then; resetting the password lifts it.</param>
public sealed record UserResponse(
    string Id,
    string? Email,
    string? Role,
    AccountStatus Status,
    DateTime? DeactivatedAtUtc,
    bool MustChangePassword,
    DateTimeOffset? LockedUntilUtc);

/// <summary>An account whose password was just set by the server.</summary>
/// <param name="User">The account.</param>
/// <param name="StartPassword">
/// Shown this once and stored only as a hash. It opens nothing but <c>POST /api/v1/auth/password</c>, where its owner
/// replaces it.
/// </param>
public sealed record StartPasswordResponse(UserResponse User, string StartPassword);

internal static class UserQueries
{
    /// <summary>Everyone who can have a session; the system actor is not an account.</summary>
    public static IQueryable<ApplicationUser> People(this ToolTraceDbContext db) =>
        db.Users.Where(user => user.Id != WellKnownUserIds.System);

    public static IQueryable<ApplicationUser> InRole(
        this IQueryable<ApplicationUser> users, ToolTraceDbContext db, string role) =>
        users.Where(user => db.UserRoles.Any(link =>
            link.UserId == user.Id && db.Roles.Any(candidate => candidate.Id == link.RoleId && candidate.Name == role)));

    /// <summary>Whether somebody can administer this installation, besides the account given.</summary>
    public static Task<bool> HasActiveAdminAsync(
        this ToolTraceDbContext db, string? besides, CancellationToken cancellationToken) =>
        db.People()
            .Where(user => user.Id != besides && user.DeactivatedAtUtc == null)
            .InRole(db, RoleNames.Admin)
            .AnyAsync(cancellationToken);

    /// <summary>An account normally has one role; should it have several, the most privileged one is what it can do.</summary>
    public static Expression<Func<ApplicationUser, UserResponse>> ToResponse(this ToolTraceDbContext db, DateTimeOffset now) =>
        user => new UserResponse(
            user.Id,
            user.Email,
            db.Roles
                .Where(role => db.UserRoles.Any(link => link.UserId == user.Id && link.RoleId == role.Id))
                .OrderBy(role => role.Name == RoleNames.Admin ? 0 : role.Name == RoleNames.Supervisor ? 1 : 2)
                .Select(role => role.Name)
                .FirstOrDefault(),
            user.DeactivatedAtUtc == null ? AccountStatus.Active : AccountStatus.Deactivated,
            user.DeactivatedAtUtc,
            user.MustChangePassword,
            user.LockoutEnd > now ? user.LockoutEnd : null);
}

/// <summary>The columns a list of accounts can be sorted by.</summary>
public static class UserSorts
{
    public static readonly SortMap<ApplicationUser> Map = new SortMap<ApplicationUser>("email", user => user.Id)
        .Add("email", user => user.Email)
        .Add("deactivatedAtUtc", user => user.DeactivatedAtUtc);
}
