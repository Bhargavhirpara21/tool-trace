using System.Security.Claims;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Domain.Common;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Api.Ui;

/// <summary>What a page gets back from a use case: the response, or why it was refused, in words for the user.</summary>
/// <param name="Value">The response.</param>
/// <param name="Error">Why it was refused.</param>
/// <param name="IsStale">Refused because somebody else has saved since the page read the record: reading it again helps.</param>
public sealed record UiResult<T>(T? Value, string? Error, bool IsStale = false)
{
    public bool Succeeded => Error is null;
}

/// <summary>
/// Runs a feature handler for the signed-in user, doing what the API pipeline does for an endpoint: a DI scope of its own
/// (a circuit lives for hours, a DbContext must not), the check that the session may go on, the authorization policy, the
/// request's validator, the actor for the change log, and the error mapping. Pages use the handlers only through this, in
/// process (ADR-005).
/// </summary>
public sealed partial class UiDispatcher(
    IServiceScopeFactory scopes,
    AuthenticationStateProvider authentication,
    IAuthorizationService authorization,
    ILogger<UiDispatcher> logger)
{
    public const string NotAllowed = "You are not allowed to do this.";

    public const string SessionEnded = "Your account has changed, so this session has ended. Please sign in again.";

    public const string Conflict = "Someone else changed this at the same time. Reload and try again.";

    public const string Unexpected = "Something went wrong on the server. Please try again.";

    /// <summary>The signed-in user of this circuit.</summary>
    public async Task<ClaimsPrincipal> UserAsync() => (await authentication.GetAuthenticationStateAsync()).User;

    /// <param name="request">What the handler takes.</param>
    /// <param name="policy">The policy the matching endpoint requires.</param>
    /// <param name="input">What the endpoint validates, when that is not the request itself (the request body).</param>
    public async Task<UiResult<TResponse>> SendAsync<TRequest, TResponse>(
        TRequest request, string policy = AuthPolicies.Operator, object? input = null)
        where TRequest : notnull
    {
        ClaimsPrincipal user = await UserAsync();
        if (!(await authorization.AuthorizeAsync(user, policy)).Succeeded)
        {
            return new UiResult<TResponse>(default, NotAllowed);
        }

        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        using IDisposable actor = ActorOverride.ActAs(user.GetUserId());
        try
        {
            // The roles above are those of the sign-in; this notices when the account has lost them since.
            if (!await scope.ServiceProvider.GetRequiredService<ISessionCheck>()
                    .IsValidAsync(user.GetUserId(), SessionStamp.Of(user), CancellationToken.None))
            {
                return new UiResult<TResponse>(default, SessionEnded);
            }

            object validated = input ?? request;
            if (scope.ServiceProvider.GetService(typeof(IValidator<>).MakeGenericType(validated.GetType())) is IValidator validator)
            {
                ValidationResult result = await validator.ValidateAsync(new ValidationContext<object>(validated));
                if (!result.IsValid)
                {
                    return new UiResult<TResponse>(
                        default, string.Join(" ", result.Errors.Select(e => e.ErrorMessage).Distinct()));
                }
            }

            IHandler<TRequest, TResponse> handler = scope.ServiceProvider.GetRequiredService<IHandler<TRequest, TResponse>>();
            return new UiResult<TResponse>(await handler.HandleAsync(request, CancellationToken.None), null);
        }
        catch (DomainRuleViolationException violation)
        {
            return new UiResult<TResponse>(default, violation.Message);
        }
        catch (StaleResourceException stale)
        {
            return new UiResult<TResponse>(default, stale.Message, IsStale: true);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new UiResult<TResponse>(default, Conflict, IsStale: true);
        }
        catch (Exception exception)
        {
            // Without this an unexpected error would end the circuit; the log has the details, the user a sentence.
            LogFailed(exception, typeof(TRequest).Name);
            return new UiResult<TResponse>(default, Unexpected);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Request} failed for a page")]
    private partial void LogFailed(Exception exception, string request);
}
