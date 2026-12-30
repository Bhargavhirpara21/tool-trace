using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Auditing;

namespace ToolTrace.UnitTests.Auditing;

/// <summary>A click in a Blazor circuit is no HTTP request, so the change log learns the actor from here.</summary>
public sealed class ActorOverrideTests
{
    [Fact]
    public void The_named_actor_counts_for_as_long_as_it_is_set_and_over_the_request()
    {
        HttpContextCurrentUser user = new(new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", WellKnownUserIds.Admin)], "Cookie")),
            },
        });

        using (ActorOverride.ActAs(WellKnownUserIds.Supervisor))
        {
            using (ActorOverride.ActAs(WellKnownUserIds.Operator))
            {
                Assert.Equal(WellKnownUserIds.Operator, user.UserId);
            }

            Assert.Equal(WellKnownUserIds.Supervisor, user.UserId);
        }

        Assert.Equal(WellKnownUserIds.Admin, user.UserId);
    }

    [Fact]
    public async Task Two_circuits_at_once_do_not_see_each_others_actor()
    {
        TaskCompletionSource bothSet = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int set = 0;

        async Task<string?> ActAsAndReadAsync(string actor)
        {
            using IDisposable scope = ActorOverride.ActAs(actor);
            if (Interlocked.Increment(ref set) == 2)
            {
                bothSet.SetResult();
            }

            await bothSet.Task;
            return ActorOverride.UserId;
        }

        string?[] seen = await Task.WhenAll(ActAsAndReadAsync("first"), ActAsAndReadAsync("second"));

        Assert.Equal("first", seen[0]);
        Assert.Equal("second", seen[1]);
        Assert.Null(ActorOverride.UserId);
    }

    [Fact]
    public void A_blank_actor_is_refused() => Assert.Throws<ArgumentException>(() => ActorOverride.ActAs(" "));
}
