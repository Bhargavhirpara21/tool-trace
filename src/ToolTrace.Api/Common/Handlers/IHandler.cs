namespace ToolTrace.Api.Common.Handlers;

/// <summary>
/// One use case: takes a request, returns a response. Every slice has exactly one handler, resolved
/// directly by its endpoint (ADR-002: hand-rolled dispatch instead of MediatR).
/// Handlers never validate input; the validation endpoint filter has already rejected invalid requests.
/// </summary>
/// <typeparam name="TRequest">The request (query or command) record.</typeparam>
/// <typeparam name="TResponse">What the endpoint turns into an HTTP result.</typeparam>
public interface IHandler<in TRequest, TResponse>
{
    Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken);
}
