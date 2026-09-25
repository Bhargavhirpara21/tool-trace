using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Persistence.Seeding;

namespace ToolTrace.UnitTests.Seeding;

/// <summary>PRD §4.2 personas: the ids the WP1.1 seed rows reference, one persona per role.</summary>
public sealed class DemoUsersTests
{
    [Theory]
    [InlineData("admin@tooltrace.demo", WellKnownUserIds.Admin, RoleNames.Admin)]
    [InlineData("supervisor@tooltrace.demo", WellKnownUserIds.Supervisor, RoleNames.Supervisor)]
    [InlineData("operator@tooltrace.demo", WellKnownUserIds.Operator, RoleNames.Operator)]
    public void Each_persona_has_its_well_known_id_and_role(string email, string id, string role)
    {
        DemoUser user = Assert.Single(DemoUsers.All, u => u.Email == email);

        Assert.Equal(id, user.Id);
        Assert.Equal(role, user.Role);
    }

    [Fact]
    public void Every_role_has_exactly_one_persona_and_the_system_actor_is_not_one()
    {
        Assert.Equal(RoleNames.All.Order(), DemoUsers.All.Select(u => u.Role).Order());
        Assert.DoesNotContain(DemoUsers.All, u => u.Id == WellKnownUserIds.System);
    }

    [Fact]
    public void Every_user_id_the_demo_dataset_references_is_a_persona()
    {
        DemoDataset data = DemoDataset.Create(DemoSeedTime.Utc);
        HashSet<string> personaIds = [.. DemoUsers.All.Select(u => u.Id)];

        Assert.All(data.Assignments, a => Assert.Contains(a.AssignedByUserId, personaIds));
        Assert.All(data.Inspections, i => Assert.Contains(i.MeasuredByUserId, personaIds));
    }
}
