using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Audit;

/// <summary>Query string of <c>GET /api/v1/audit</c>.</summary>
/// <param name="Page">1-based page number (default 1).</param>
/// <param name="PageSize">Items per page (default 20, at most 100; larger values are clamped).</param>
/// <param name="Sort">timestampUtc; the default is '-timestampUtc', newest first.</param>
/// <param name="EntityType">Only changes to this kind of thing, e.g. <c>Tool</c>.</param>
/// <param name="EntityId">Only changes to the thing with this id (use it together with entityType).</param>
/// <param name="UserId">Only changes made by this user.</param>
/// <param name="From">Only changes on or after this day, in the company's time zone.</param>
/// <param name="To">Only changes on or before this day, in the company's time zone.</param>
public sealed record ListAuditEntriesRequest(
    [property: FromQuery(Name = "page")] int? Page = null,
    [property: FromQuery(Name = "pageSize")] int? PageSize = null,
    [property: FromQuery(Name = "sort")] string? Sort = null,
    [property: FromQuery(Name = "entityType")] string? EntityType = null,
    [property: FromQuery(Name = "entityId")] string? EntityId = null,
    [property: FromQuery(Name = "userId")] string? UserId = null,
    [property: FromQuery(Name = "from")] DateOnly? From = null,
    [property: FromQuery(Name = "to")] DateOnly? To = null) : IPagedQuery;

public sealed class ListAuditEntriesValidator : PagedQueryValidator<ListAuditEntriesRequest, AuditEntry>
{
    public ListAuditEntriesValidator()
        : base(AuditSorts.Map)
    {
        RuleFor(request => request.EntityType).MaximumLength(100);
        RuleFor(request => request.EntityId).MaximumLength(64);
        RuleFor(request => request.UserId).MaximumLength(WellKnownUserIds.MaxLength);

        // "to" is inclusive, so the query asks for everything before the following day; the last date has none.
        RuleFor(request => request.To)
            .LessThan(DateOnly.MaxValue)
            .When(request => request.To is not null);
        RuleFor(request => request.To)
            .GreaterThanOrEqualTo(request => request.From)
            .When(request => request.From is not null && request.To is not null)
            .WithMessage("'to' must not be before 'from'.");
    }
}

/// <summary>
/// FR-9.2: the change log, filtered and paged. The date filters compare the stored instant against day boundaries
/// (never a function on the column), so the timestamp indexes stay usable.
/// </summary>
public sealed class ListAuditEntriesHandler(ToolTraceDbContext db, IClock clock)
    : IHandler<ListAuditEntriesRequest, PagedResult<AuditEntryResponse>>
{
    public async Task<PagedResult<AuditEntryResponse>> HandleAsync(
        ListAuditEntriesRequest request, CancellationToken cancellationToken)
    {
        IQueryable<AuditEntry> entries = db.AuditEntries;

        if (!string.IsNullOrWhiteSpace(request.EntityType))
        {
            string entityType = request.EntityType.Trim();
            entries = entries.Where(entry => entry.EntityType == entityType);
        }

        if (!string.IsNullOrWhiteSpace(request.EntityId))
        {
            string entityId = request.EntityId.Trim();
            entries = entries.Where(entry => entry.EntityId == entityId);
        }

        if (!string.IsNullOrWhiteSpace(request.UserId))
        {
            string userId = request.UserId.Trim();
            entries = entries.Where(entry => entry.UserId == userId);
        }

        if (request.From is { } from)
        {
            DateTime start = clock.StartOf(from);
            entries = entries.Where(entry => entry.TimestampUtc >= start);
        }

        if (request.To is { } to)
        {
            DateTime end = clock.StartOf(to.AddDays(1));
            entries = entries.Where(entry => entry.TimestampUtc < end);
        }

        PagedResult<AuditRow> rows = await entries.ToPagedResultAsync(
            request,
            AuditSorts.Map,
            entry => new AuditRow(
                entry.Id,
                entry.EntityType,
                entry.EntityId,
                entry.Action,
                entry.ChangesJson,
                entry.UserId,
                db.Users.Where(user => user.Id == entry.UserId).Select(user => user.Email).FirstOrDefault(),
                entry.TimestampUtc),
            cancellationToken);

        return rows.Map(row => row.ToResponse());
    }
}

public static class ListAuditEntriesEndpoint
{
    public static RouteHandlerBuilder MapListAuditEntries(this IEndpointRouteBuilder group) =>
        group.MapGet("", HandleAsync)
            .RequireAuthorization(AuthPolicies.Admin)
            .WithName("ListAuditEntries")
            .WithSummary("Reads the change log, newest first, one page at a time (Admin).")
            .WithDescription("400 when page or pageSize is below 1, sort is not timestampUtc, 'to' is before 'from', " +
                "or a query parameter is not one of these.")
            .RejectUnknownQueryParameters<ListAuditEntriesRequest>();

    private static async Task<Ok<PagedResult<AuditEntryResponse>>> HandleAsync(
        [AsParameters] ListAuditEntriesRequest request,
        IHandler<ListAuditEntriesRequest, PagedResult<AuditEntryResponse>> handler,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.HandleAsync(request, cancellationToken));
}
