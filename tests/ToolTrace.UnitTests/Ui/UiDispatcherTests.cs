using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ToolTrace.Api.Common.Auth;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Ui;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Auditing;
using ToolTrace.Infrastructure.Identity;

namespace ToolTrace.UnitTests.Ui;

/// <summary>A page reaches a handler only through the dispatcher, so it has to do what the API pipeline does.</summary>
public sealed class UiDispatcherTests
{
    [Theory]
    [InlineData(RoleNames.Operator, AuthPolicies.Operator, true)]
    [InlineData(RoleNames.Operator, AuthPolicies.Supervisor, false)]
    [InlineData(RoleNames.Supervisor, AuthPolicies.Supervisor, true)]
    [InlineData(RoleNames.Supervisor, AuthPolicies.Admin, false)]
    [InlineData(RoleNames.Admin, AuthPolicies.Admin, true)]
    [InlineData(null, AuthPolicies.Operator, false)]
    public async Task The_handler_runs_only_when_the_policy_allows_the_user(string? role, string policy, bool allowed)
    {
        Spy spy = new();

        UiResult<string> result = await Dispatcher(spy, role).SendAsync<Ping, string>(new("hello"), policy);

        Assert.Equal(allowed ? null : UiDispatcher.NotAllowed, result.Error);
        Assert.Equal(allowed ? 1 : 0, spy.Calls.Count);
    }

    [Fact]
    public async Task An_invalid_request_is_answered_with_the_validators_words()
    {
        Spy spy = new();

        UiResult<string> result = await Dispatcher(spy).SendAsync<Ping, string>(new(""));

        Assert.Equal("Say something.", result.Error);
        Assert.Empty(spy.Calls);
    }

    [Fact]
    public async Task The_request_body_is_what_gets_validated_when_it_differs_from_the_request()
    {
        Spy spy = new();

        UiResult<string> result = await Dispatcher(spy).SendAsync<Ping, string>(new("fine"), input: new Ping(""));

        Assert.Equal("Say something.", result.Error);
        Assert.Empty(spy.Calls);
    }

    [Fact]
    public async Task The_handler_runs_as_the_signed_in_user_in_a_scope_of_its_own()
    {
        Spy spy = new();
        UiDispatcher dispatcher = Dispatcher(spy);

        await dispatcher.SendAsync<Ping, string>(new("one"));
        await dispatcher.SendAsync<Ping, string>(new("two"));

        Assert.All(spy.Calls, call => Assert.Equal(WellKnownUserIds.Operator, call.Actor));
        Assert.NotSame(spy.Calls[0].Scoped, spy.Calls[1].Scoped);
        Assert.Null(ActorOverride.UserId);
    }

    [Fact]
    public async Task Nothing_happens_in_a_session_that_an_administrator_has_ended()
    {
        Spy spy = new() { SessionIsValid = false };

        UiResult<string> result = await Dispatcher(spy).SendAsync<Ping, string>(new("hello"));

        Assert.Equal(UiDispatcher.SessionEnded, result.Error);
        Assert.Empty(spy.Calls);
        Assert.Equal((WellKnownUserIds.Operator, "the-stamp"), Assert.Single(spy.Checks));
    }

    public static TheoryData<Exception, string> Failures() => new()
    {
        { new DomainRuleViolationException("Tool.Retired", "The tool is retired."), "The tool is retired." },
        { new StaleResourceException("machine"), "The machine was changed since you read it. Get it again and repeat your change." },
        { new DbUpdateConcurrencyException(), UiDispatcher.Conflict },

        // Anything else must neither end the circuit nor tell the user what went wrong inside.
        { new InvalidOperationException("Server=db;Password=secret"), UiDispatcher.Unexpected },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task A_failure_becomes_a_sentence_for_the_user(Exception failure, string message)
    {
        Spy spy = new() { Failure = failure };

        UiResult<string> result = await Dispatcher(spy).SendAsync<Ping, string>(new("hello"));

        // Only then does it help to read the record again, which is what a form offers.
        Assert.Equal(failure is StaleResourceException or DbUpdateConcurrencyException, result.IsStale);
        Assert.False(result.Succeeded);
        Assert.Null(result.Value);
        Assert.Equal(message, result.Error);
    }

    private static UiDispatcher Dispatcher(Spy spy, string? role = RoleNames.Operator)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddAuthorizationBuilder().AddToolTracePolicies();
        services.AddSingleton(spy);
        services.AddScoped<ScopedThing>();
        services.AddScoped<ISessionCheck, SessionCheck>();
        services.AddScoped<IHandler<Ping, string>, PingHandler>();
        services.AddScoped<IValidator<Ping>, PingValidator>();
        ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        ClaimsIdentity identity = role is null
            ? new ClaimsIdentity()
            : new ClaimsIdentity(
                [
                    new Claim("sub", WellKnownUserIds.Operator),
                    new Claim(AuthenticationSetup.RoleClaimType, role),
                    new Claim(SessionStamp.ClaimType, "the-stamp"),
                ],
                authenticationType: "test", nameType: "sub", roleType: AuthenticationSetup.RoleClaimType);

        return new UiDispatcher(
            provider.GetRequiredService<IServiceScopeFactory>(),
            new SignedIn(new ClaimsPrincipal(identity)),
            provider.GetRequiredService<IAuthorizationService>(),
            NullLogger<UiDispatcher>.Instance);
    }

    private sealed record Ping(string Text);

    private sealed class PingValidator : AbstractValidator<Ping>
    {
        public PingValidator() => RuleFor(ping => ping.Text).NotEmpty().WithMessage("Say something.");
    }

    private sealed class ScopedThing;

    private sealed class Spy
    {
        public List<(string? Actor, ScopedThing Scoped)> Calls { get; } = [];

        public Exception? Failure { get; init; }

        public bool SessionIsValid { get; init; } = true;

        public List<(string UserId, string? Stamp)> Checks { get; } = [];
    }

    private sealed class SessionCheck(Spy spy) : ISessionCheck
    {
        public Task<bool> IsValidAsync(string userId, string? stamp, CancellationToken cancellationToken)
        {
            spy.Checks.Add((userId, stamp));
            return Task.FromResult(spy.SessionIsValid);
        }
    }

    private sealed class PingHandler(Spy spy, ScopedThing scoped) : IHandler<Ping, string>
    {
        public Task<string> HandleAsync(Ping request, CancellationToken cancellationToken)
        {
            spy.Calls.Add((ActorOverride.UserId, scoped));
            return spy.Failure is { } failure ? Task.FromException<string>(failure) : Task.FromResult(request.Text);
        }
    }

    private sealed class SignedIn(ClaimsPrincipal user) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(user));
    }
}
