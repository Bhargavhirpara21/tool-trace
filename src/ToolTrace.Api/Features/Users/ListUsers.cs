using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Users;

/// <summary>Query string of <c>GET /api/v1/users</c>.</summary>
/// <param name="Page">1-based page number (default 1).</param>
/// <param name="PageSize">Items per page (default 20, at most 100; larger values are clamped).</param>
/// <param name="Sort">email (the default) or deactivatedAtUtc; prefix with '-' for descending order.</param>
/// <param name="Search">Only accounts whose e-mail address contains this text.</param>
/// <param name="Role">Only accounts with this role.</param>
/// <param name="Status">Only active or only deactivated accounts.</param>
public sealed record ListUsersRequest(
    [property: FromQuery(Name = "page")] int? Page = null,
    [property: FromQuery(Name = "pageSize")] int? PageSize = null,
    [property: FromQuery(Name = "sort")] string? Sort = null,
    [property: FromQuery(Name = "q")] string? Search = null,
    [property: FromQuery(Name = "role")] string? Role = null,
    [property: FromQuery(Name = "status")] AccountStatus? Status = null) : IPagedQuery;

public sealed class ListUsersValidator : PagedQueryValidator<ListUsersRequest, ApplicationUser>
{
    public ListUsersValidator()
        : base(UserSorts.Map)
    {
        RuleFor(request => request.Search).MaximumLength(100);
        RuleFor(request => request.Role).MustBeRole().When(request => request.Role is not null);
        RuleFor(request => request.Status).IsInEnum();
    }
}

public sealed class ListUsersHandler(ToolTraceDbContext db, TimeProvider timeProvider)
    : IHandler<ListUsersRequest, PagedResult<UserResponse>>
{
    public Task<PagedResult<UserResponse>> HandleAsync(ListUsersRequest request, CancellationToken cancellationToken)
    {
        IQueryable<ApplicationUser> users = db.People().AsNoTracking();

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            // The normalized column: an address has no upper and lower case.
            string text = request.Search.Trim().ToUpperInvariant();
            users = users.Where(user => user.NormalizedEmail!.Contains(text));
        }

        if (request.Role is { } role)
        {
            users = users.InRole(db, role);
        }

        if (request.Status is { } status)
        {
            users = users.Where(user => (user.DeactivatedAtUtc == null) == (status == AccountStatus.Active));
        }

        return users.ToPagedResultAsync(
            request, UserSorts.Map, db.ToResponse(timeProvider.GetUtcNow()), cancellationToken);
    }
}

public static class ListUsersEndpoint
{
    public static RouteHandlerBuilder MapListUsers(this IEndpointRouteBuilder group) =>
        group.MapGet("", HandleAsync)
            .WithName("ListUsers")
            .WithSummary("Lists the accounts, one page at a time (Admin).")
            .WithDescription("400 when page or pageSize is below 1, sort is not a listed column, role is not one of " +
                $"{string.Join(", ", RoleNames.All)}, or a query parameter is not one of these.")
            .RejectUnknownQueryParameters<ListUsersRequest>();

    private static async Task<Ok<PagedResult<UserResponse>>> HandleAsync(
        [AsParameters] ListUsersRequest request,
        IHandler<ListUsersRequest, PagedResult<UserResponse>> handler,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.HandleAsync(request, cancellationToken));
}
