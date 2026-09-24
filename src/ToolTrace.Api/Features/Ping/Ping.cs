using FluentValidation;
using Microsoft.AspNetCore.Http.HttpResults;
using ToolTrace.Api.Common.Handlers;

namespace ToolTrace.Api.Features.Ping;

// TEMPORARY (WP1.2): a throwaway slice that exercises the whole pipeline (routing, validation filter, handler
// dispatch, OpenAPI metadata). Delete this folder at the end of WP1.4, once real slices cover the same ground.
// It also shows the slice shape: request, validator, handler and endpoint in one file.

/// <summary>Request for <c>GET /api/ping/{n}</c>.</summary>
/// <param name="N">Any positive number; it is echoed back.</param>
public sealed record PingRequest(int N);

/// <summary>The echo returned by the ping slice.</summary>
/// <param name="N">The number that was sent.</param>
/// <param name="Message">A human-readable confirmation.</param>
public sealed record PingResponse(int N, string Message);

public sealed class PingValidator : AbstractValidator<PingRequest>
{
    public PingValidator()
    {
        RuleFor(request => request.N)
            .GreaterThan(0)
            .WithMessage("N must be greater than 0.");
    }
}

public sealed class PingHandler : IHandler<PingRequest, PingResponse>
{
    public Task<PingResponse> HandleAsync(PingRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new PingResponse(request.N, $"pong {request.N}"));
}

public static class PingEndpoint
{
    public static RouteHandlerBuilder MapPing(this IEndpointRouteBuilder group) =>
        group.MapGet("/{n:int}", HandleAsync)
            .AllowAnonymous()
            .WithName("Ping")
            .WithSummary("Echoes a positive number (temporary pipeline check).")
            .WithDescription("Returns 400 ProblemDetails with an errors object when n is 0 or negative.");

    private static async Task<Ok<PingResponse>> HandleAsync(
        [AsParameters] PingRequest request,
        IHandler<PingRequest, PingResponse> handler,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(await handler.HandleAsync(request, cancellationToken));
}
