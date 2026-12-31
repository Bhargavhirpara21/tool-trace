using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Tools;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.Api.Features.Tools;

/// <summary>Request for <c>POST /api/v1/tools</c>. A new tool is Available with zero wear.</summary>
/// <param name="ToolNumber">Unique business key: capital letters and digits, with a single - _ . , / or space between them, e.g. <c>EM-0007</c>.</param>
/// <param name="Name">Descriptive name.</param>
/// <param name="Type">Kind of tool.</param>
/// <param name="DiameterMm">Cutting diameter in mm, up to three decimals; only a tool of the type Other can be without one.</param>
/// <param name="Coating">Surface coating; omit for uncoated tools.</param>
/// <param name="MaxWearLimit">Wear limit in mm, up to three decimals.</param>
/// <param name="StorageBin">Home storage location.</param>
/// <param name="Manufacturer">Who makes the tool; optional.</param>
/// <param name="ArticleNumber">The number to order the tool by, or to find it in the ERP system; optional and not unique.</param>
public sealed record CreateToolRequest(
    string ToolNumber,
    string Name,
    ToolType? Type,
    decimal? DiameterMm,
    string? Coating,
    decimal MaxWearLimit,
    string StorageBin,
    string? Manufacturer = null,
    string? ArticleNumber = null) : IToolDetails
{
    /// <summary>The new tool, once the request has passed its validator.</summary>
    public Tool ToTool()
    {
        Tool tool = new() { ToolNumber = ToolNumber, Name = "", StorageBin = "" };
        this.ApplyTo(tool);
        return tool;
    }
}

public sealed class CreateToolValidator : AbstractValidator<CreateToolRequest>
{
    public CreateToolValidator()
    {
        RuleFor(request => request.ToolNumber).MustBeBusinessNumber("EM-0007");

        this.AddToolDetailsRules();
    }
}

/// <summary>
/// FR-2.1. Uniqueness is checked twice: a lookup first, for the common case and a clear message, and the unique
/// index <c>IX_Tools_ToolNumber</c> as the guarantee when two requests race past the lookup. Both answer 409.
/// </summary>
public sealed class CreateToolHandler(ToolTraceDbContext db) : IHandler<CreateToolRequest, ToolResponse>
{
    public async Task<ToolResponse> HandleAsync(CreateToolRequest request, CancellationToken cancellationToken)
    {
        if (await db.Tools.AnyAsync(tool => tool.ToolNumber == request.ToolNumber, cancellationToken))
        {
            throw Duplicate(request.ToolNumber);
        }

        Tool tool = request.ToTool();
        db.Tools.Add(tool);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.IsUniqueKeyViolation())
        {
            throw Duplicate(request.ToolNumber);
        }

        return ToolResponse.From(tool, hasActiveAssignment: false, db.VersionOf(tool));
    }

    private static DomainRuleViolationException Duplicate(string toolNumber) =>
        new(ToolRules.DuplicateToolNumber, $"A tool with ToolNumber {toolNumber} already exists.");
}

public static class CreateToolEndpoint
{
    public static RouteHandlerBuilder MapCreateTool(this IEndpointRouteBuilder group) =>
        group.MapPost("", HandleAsync)
            .RequireAuthorization(AuthPolicies.Supervisor)
            .WithName("CreateTool")
            .WithSummary("Adds a tool to inventory (Supervisor or Admin).")
            .WithDescription("400 when a field is invalid, 409 when the ToolNumber is already taken.")
            .ProducesProblem(StatusCodes.Status409Conflict);

    private static async Task<CreatedAtRoute<ToolResponse>> HandleAsync(
        CreateToolRequest request,
        IHandler<CreateToolRequest, ToolResponse> handler,
        CancellationToken cancellationToken)
    {
        ToolResponse tool = await handler.HandleAsync(request, cancellationToken);

        // By route name, so the Location header carries the version prefix of the request.
        return TypedResults.CreatedAtRoute(tool, GetToolByIdEndpoint.RouteName, new { id = tool.Id });
    }
}
