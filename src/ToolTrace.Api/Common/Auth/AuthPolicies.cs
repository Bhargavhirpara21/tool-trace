using Microsoft.AspNetCore.Authorization;
using ToolTrace.Domain.Users;

namespace ToolTrace.Api.Common.Auth;

/// <summary>
/// Named authorization policies (FR-1.2). Endpoints reference a policy, never a role string, so a rule change is a
/// one-line edit here. The roles form a hierarchy: each level also admits every role above it.
/// </summary>
public static class AuthPolicies
{
    /// <summary>Any signed-in role: Operator, Supervisor or Admin. The default for every <c>/api</c> endpoint.</summary>
    public const string Operator = "RequireOperator";

    /// <summary>Supervisor or Admin: manage tools, machines and orders.</summary>
    public const string Supervisor = "RequireSupervisor";

    /// <summary>Admin only: deletes, user management, the audit log.</summary>
    public const string Admin = "RequireAdmin";

    public static AuthorizationBuilder AddToolTracePolicies(this AuthorizationBuilder builder) =>
        builder
            .AddPolicy(Operator, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(RoleNames.Operator, RoleNames.Supervisor, RoleNames.Admin))
            .AddPolicy(Supervisor, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(RoleNames.Supervisor, RoleNames.Admin))
            .AddPolicy(Admin, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(RoleNames.Admin));
}
