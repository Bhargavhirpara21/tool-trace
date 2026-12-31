using System.Globalization;
using FluentValidation.Results;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ToolTrace.Api.Common;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Common;
using ToolTrace.Domain.Machines;
using ToolTrace.Infrastructure;

namespace ToolTrace.UnitTests.Api;

public sealed class ApiPlatformTests
{
    [Fact]
    public void Handlers_are_registered_by_assembly_scan_as_scoped_services()
    {
        ServiceCollection services = new();

        services.AddHandlersFromAssembly(typeof(GetToolByIdHandler).Assembly);

        ServiceDescriptor descriptor = Assert.Single(services, d => d.ServiceType == typeof(IHandler<GetToolByIdRequest, ToolResponse?>));
        Assert.Equal(typeof(GetToolByIdHandler), descriptor.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, descriptor.Lifetime);
        Assert.Contains(services, d => d.ImplementationType == typeof(DeleteMachineHandler));
    }

    [Fact]
    public void Two_handlers_for_the_same_request_fail_the_registration_naming_both()
    {
        ServiceCollection services = new();

        // This test assembly holds exactly two handlers, both for DuplicateRequest (below).
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
            () => services.AddHandlersFromAssembly(typeof(ApiPlatformTests).Assembly));

        Assert.Contains("IHandler<DuplicateRequest, String>", exception.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(FirstDuplicateHandler), exception.Message, StringComparison.Ordinal);
        Assert.Contains(nameof(SecondDuplicateHandler), exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_registered_handler_resolves_with_its_dependencies()
    {
        await using ServiceProvider provider = new ServiceCollection()
            .AddLogging()
            .AddInfrastructure(new ConfigurationBuilder().Build())
            .AddHandlersFromAssembly(typeof(GetToolByIdHandler).Assembly)

            // Not ValidateOnBuild: the auth handlers need services of the API host that this container lacks. The
            // whole graph is validated by the Development pipeline app, which registers everything.
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using AsyncServiceScope scope = provider.CreateAsyncScope();

        IHandler<ListToolsRequest, PagedResult<ToolResponse>> handler =
            scope.ServiceProvider.GetRequiredService<IHandler<ListToolsRequest, PagedResult<ToolResponse>>>();

        Assert.IsType<ListToolsHandler>(handler);
    }

    [Fact]
    public void Validation_messages_are_english_whatever_the_language_of_the_server()
    {
        new ServiceCollection().AddApiPlatform();
        CultureInfo before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-DE");

            ValidationResult result = new UpdateMachineValidator().Validate(
                new UpdateMachineRequest("", MachineType.Mill, MachineStatus.Idle, "Hall 1"));

            Assert.Equal("'Name' must not be empty.", Assert.Single(result.Errors).ErrorMessage);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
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

public sealed record DuplicateRequest;

public sealed class FirstDuplicateHandler : IHandler<DuplicateRequest, string>
{
    public Task<string> HandleAsync(DuplicateRequest request, CancellationToken cancellationToken) => Task.FromResult("first");
}

public sealed class SecondDuplicateHandler : IHandler<DuplicateRequest, string>
{
    public Task<string> HandleAsync(DuplicateRequest request, CancellationToken cancellationToken) => Task.FromResult("second");
}
