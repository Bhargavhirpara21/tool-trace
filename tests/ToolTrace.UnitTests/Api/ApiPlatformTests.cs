using Microsoft.Extensions.DependencyInjection;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Features.Ping;
using ToolTrace.Domain.Common;

namespace ToolTrace.UnitTests.Api;

public sealed class ApiPlatformTests
{
    [Fact]
    public void Handlers_are_registered_by_assembly_scan_as_scoped_services()
    {
        ServiceCollection services = new();

        services.AddHandlersFromAssembly(typeof(PingHandler).Assembly);

        ServiceDescriptor descriptor = Assert.Single(services, d => d.ServiceType == typeof(IHandler<PingRequest, PingResponse>));
        Assert.Equal(typeof(PingHandler), descriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
    }

    [Fact]
    public async Task A_registered_handler_resolves_and_runs()
    {
        await using ServiceProvider provider = new ServiceCollection()
            .AddHandlersFromAssembly(typeof(PingHandler).Assembly)

            // Not ValidateOnBuild: the auth handlers need Identity and a DbContext, which this container lacks. The
            // whole graph is validated by the Development pipeline app, which registers everything.
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using AsyncServiceScope scope = provider.CreateAsyncScope();

        IHandler<PingRequest, PingResponse> handler = scope.ServiceProvider.GetRequiredService<IHandler<PingRequest, PingResponse>>();
        PingResponse response = await handler.HandleAsync(new PingRequest(7), CancellationToken.None);

        Assert.Equal(7, response.N);
    }

    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(1, 20, 1)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]
    [InlineData(10_000, 25, 400)]
    public void Total_pages_rounds_up(int totalCount, int pageSize, int expectedPages)
    {
        PagedResult<int> page = new([], Page: 1, pageSize, totalCount);

        Assert.Equal(expectedPages, page.TotalPages);
    }

    [Fact]
    public void A_domain_rule_violation_requires_a_rule_name()
    {
        Assert.Throws<ArgumentException>(() => new DomainRuleViolationException(" ", "message"));

        DomainRuleViolationException violation = new("Tool.AlreadyAssigned", "The tool is already mounted.");
        Assert.Equal("Tool.AlreadyAssigned", violation.Rule);
        Assert.Equal("The tool is already mounted.", violation.Message);
    }
}
