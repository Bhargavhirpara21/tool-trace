using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.Api.Ui;

/// <summary>
/// A circuit can stay open for hours after sign-in, past the cookie check of its first request. Every minute this asks
/// whether the session may go on, and signs the circuit out otherwise, which leads the user to the sign-in page. Every
/// action asks as well (<see cref="UiDispatcher"/>), so nothing can be done in the meantime.
/// </summary>
internal sealed partial class RevalidatingIdentityStateProvider(
    ILoggerFactory loggerFactory,
    IServiceScopeFactory scopes)
    : RevalidatingServerAuthenticationStateProvider(loggerFactory)
{
    private readonly ILogger _logger = loggerFactory.CreateLogger<RevalidatingIdentityStateProvider>();

    protected override TimeSpan RevalidationInterval => UiSetup.SessionCheckInterval;

    protected override async Task<bool> ValidateAuthenticationStateAsync(
        AuthenticationState authenticationState, CancellationToken cancellationToken)
    {
        ClaimsPrincipal session = authenticationState.User;
        if (session.FindFirstValue(HttpContextCurrentUser.SubjectClaimType) is not { } userId)
        {
            return false;
        }

        try
        {
            // A new scope, so the account is read from the database and not from this circuit's memory.
            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ISessionCheck>()
                .IsValidAsync(userId, SessionStamp.Of(session), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The database did not answer. An exception here would sign everyone out for a hiccup of a second.
            LogNotChecked(exception);
            return true;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "An open page could not check its session; it is checked again in a minute")]
    private partial void LogNotChecked(Exception exception);
}
