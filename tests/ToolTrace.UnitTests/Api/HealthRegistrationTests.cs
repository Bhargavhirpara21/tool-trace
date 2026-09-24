using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ToolTrace.Api.Common.Health;

namespace ToolTrace.UnitTests.Api;

public sealed class HealthRegistrationTests
{
    [Fact]
    public void A_ready_check_registered_after_the_readiness_checks_gets_the_readiness_timeout()
    {
        ServiceCollection services = new();
        services.AddReadinessChecks();

        // Registered later, by a separate AddHealthChecks() call: where WP3.4 will add the blob check.
        services.AddHealthChecks().AddCheck("blob", () => HealthCheckResult.Healthy(), [HealthEndpoints.ReadyTag]);

        HealthCheckServiceOptions options = Resolve(services);

        Assert.Equal(HealthEndpoints.ReadyCheckTimeout, Registration(options, HealthEndpoints.DatabaseCheckName).Timeout);
        Assert.Equal(HealthEndpoints.ReadyCheckTimeout, Registration(options, "blob").Timeout);
    }

    [Fact]
    public void Checks_that_are_not_ready_checks_or_bring_their_own_timeout_are_left_alone()
    {
        TimeSpan ownTimeout = TimeSpan.FromSeconds(2);
        ServiceCollection services = new();
        services.AddHealthProbes()
            .AddCheck("untagged", () => HealthCheckResult.Healthy())
            .AddCheck("explicit", () => HealthCheckResult.Healthy(), [HealthEndpoints.ReadyTag], ownTimeout);

        HealthCheckServiceOptions options = Resolve(services);

        Assert.Equal(Timeout.InfiniteTimeSpan, Registration(options, "untagged").Timeout);
        Assert.Equal(ownTimeout, Registration(options, "explicit").Timeout);
    }

    private static HealthCheckServiceOptions Resolve(ServiceCollection services)
    {
        using ServiceProvider provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value;
    }

    private static HealthCheckRegistration Registration(HealthCheckServiceOptions options, string name) =>
        Assert.Single(options.Registrations, registration => registration.Name == name);
}
