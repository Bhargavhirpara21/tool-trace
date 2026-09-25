using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Errors;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Inspections;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Inspections;

/// <summary>
/// Body of <c>POST /api/tools/{id}/inspections</c>. The inspector and the timestamp are not part of it: the server takes
/// the user from the access token and the time from its own UTC clock.
/// </summary>
/// <param name="MeasuredWear">Measured flank wear in mm, up to three decimals.</param>
/// <param name="Passed">Whether the tool passed the inspection.</param>
/// <param name="Notes">Optional free-text remark.</param>
public sealed record LogInspectionRequest(decimal? MeasuredWear, bool? Passed, string? Notes);

/// <summary>What the handler needs: which tool, the measurement, and the acting user from the token.</summary>
public sealed record LogInspectionCommand(int ToolId, decimal MeasuredWear, bool Passed, string? Notes, string UserId);

public sealed class LogInspectionValidator : AbstractValidator<LogInspectionRequest>
{
    public LogInspectionValidator()
    {
        RuleFor(request => request.MeasuredWear)
            .NotNull()
            .GreaterThanOrEqualTo(0)
            .LessThanOrEqualTo(ToolDetailsRules.MaxMillimetres)
            .PrecisionScale(6, 3, true);
        RuleFor(request => request.Passed).NotNull();
        RuleFor(request => request.Notes).MaximumLength(2000);
    }
}

/// <summary>
/// FR-6.1. An inspection is an event: it is appended, never edited. <c>MeasuredByUserId</c> is the token's <c>sub</c> and
/// <c>MeasuredAtUtc</c> the server's UTC clock, so a record cannot claim another inspector or another time. Updating
/// <c>Tool.CurrentWear</c> and flagging a worn tool (FR-6.3, FR-2.4) is Phase 3 and deliberately not done here.
/// </summary>
public sealed class LogInspectionHandler(ToolTraceDbContext db, TimeProvider clock)
    : IHandler<LogInspectionCommand, InspectionResponse?>
{
    public async Task<InspectionResponse?> HandleAsync(LogInspectionCommand request, CancellationToken cancellationToken)
    {
        if (!await db.Tools.AnyAsync(tool => tool.Id == request.ToolId, cancellationToken))
        {
            return null;
        }

        InspectionRecord inspection = new()
        {
            ToolId = request.ToolId,
            MeasuredWear = request.MeasuredWear,
            Passed = request.Passed,
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            MeasuredByUserId = request.UserId,
            MeasuredAtUtc = clock.GetUtcNow().UtcDateTime,
        };
        db.InspectionRecords.Add(inspection);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsMissingToolReference())
        {
            // The tool was deleted between the lookup and the save: the same 404 the lookup gives, not a 500.
            return null;
        }

        return InspectionResponse.From(inspection);
    }
}

public static class LogInspectionEndpoint
{
    public static RouteHandlerBuilder MapLogInspection(this IEndpointRouteBuilder group) =>
        group.MapPost("", HandleAsync)
            .WithName("LogInspection")
            .WithSummary("Records a wear measurement for a tool (any authenticated role).")
            .WithDescription("The inspector is the caller (from the access token) and the time is the server's UTC " +
                "clock. 400 when a value is missing or out of range, 404 when the tool does not exist.")
            .ProducesProblem(StatusCodes.Status404NotFound);

    private static async Task<Results<Created<InspectionResponse>, ProblemHttpResult>> HandleAsync(
        int id,
        LogInspectionRequest request,
        ClaimsPrincipal user,
        IHandler<LogInspectionCommand, InspectionResponse?> handler,
        CancellationToken cancellationToken)
    {
        LogInspectionCommand command = new(
            id, request.MeasuredWear!.Value, request.Passed!.Value, request.Notes, user.GetUserId());

        // No single-inspection resource exists (history is read as a list), so the 201 carries no Location.
        return await handler.HandleAsync(command, cancellationToken) is { } inspection
            ? TypedResults.Created((string?)null, inspection)
            : NotFoundProblem.For("Tool", id);
    }
}
