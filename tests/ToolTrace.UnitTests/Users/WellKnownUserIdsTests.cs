using ToolTrace.Domain.Users;

namespace ToolTrace.UnitTests.Users;

public class WellKnownUserIdsTests
{
    [Fact]
    public void Well_known_user_ids_are_distinct_and_fit_the_identity_key()
    {
        string[] ids = [WellKnownUserIds.System, WellKnownUserIds.Admin, WellKnownUserIds.Supervisor, WellKnownUserIds.Operator];

        Assert.Equal("system", WellKnownUserIds.System);
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.All(ids, id => Assert.InRange(id.Length, 1, WellKnownUserIds.MaxLength));
    }
}
