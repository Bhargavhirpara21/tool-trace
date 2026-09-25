using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Auditing;

namespace ToolTrace.UnitTests.Auditing;

/// <summary>Attribution comes from the validated token's <c>sub</c>, and falls back to <c>system</c> without one.</summary>
public sealed class HttpContextCurrentUserTests
{
    [Fact]
    public void Without_a_request_the_actor_is_system()
    {
        HttpContextCurrentUser user = new(new HttpContextAccessor());

        Assert.Equal(WellKnownUserIds.System, user.UserId);
    }

    [Fact]
    public void An_authenticated_request_yields_its_sub_claim()
    {
        HttpContextCurrentUser user = Over(authenticationType: "Bearer", new Claim("sub", WellKnownUserIds.Admin));

        Assert.Equal(WellKnownUserIds.Admin, user.UserId);
    }

    [Fact]
    public void An_anonymous_request_is_system_even_if_it_carries_a_sub()
    {
        HttpContextCurrentUser user = Over(authenticationType: null, new Claim("sub", WellKnownUserIds.Admin));

        Assert.Equal(WellKnownUserIds.System, user.UserId);
    }

    [Fact]
    public void An_authenticated_principal_without_sub_is_refused_rather_than_misattributed()
    {
        HttpContextCurrentUser user = Over(authenticationType: "Bearer", new Claim("email", "someone@tooltrace.demo"));

        Assert.Throws<InvalidOperationException>(() => user.UserId);
    }

    private static HttpContextCurrentUser Over(string? authenticationType, params Claim[] claims) =>
        new(new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType)) },
        });
}
