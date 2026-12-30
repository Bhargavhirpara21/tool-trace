using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ToolTrace.Api.Common.Handlers;
using ToolTrace.Api.Features.Assignments;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Users;

namespace ToolTrace.UnitTests.Api;

/// <summary>
/// Every 404 names what is missing: a missing entity says which resource and id ("Tool 999 was not found."), an
/// unmatched path says no endpoint matches it. Stub handlers stand in for the database and report "not found".
/// </summary>
public sealed class NotFoundContractTests(NotFoundContractTests.StubbedApp app) : IClassFixture<NotFoundContractTests.StubbedApp>
{
    public const int ExistingToolWithoutAssignment = 7;

    [Theory]
    [InlineData("GET", "/api/v1/tools/999", "Tool 999 was not found.")]
    [InlineData("DELETE", "/api/v1/tools/999", "Tool 999 was not found.")]
    [InlineData("GET", "/api/v1/machines/42", "Machine 42 was not found.")]
    [InlineData("GET", "/api/v1/orders/5", "Order 5 was not found.")]
    [InlineData("PATCH", "/api/v1/orders/5", "Order 5 was not found.")]
    [InlineData("GET", "/api/v1/tools/999/assignments/current", "Tool 999 was not found.")]
    [InlineData("GET", "/api/v1/tools/7/assignments/current", "Tool 7 has no active assignment.")]
    [InlineData("GET", "/api/v1/nothing-here", "No endpoint matches GET /api/v1/nothing-here.")]
    [InlineData("GET", "/api/v1/tools/not-a-number", "No endpoint matches GET /api/v1/tools/not-a-number.")]
    public async Task A_404_names_what_is_missing(string method, string path, string detail)
    {
        using HttpRequestMessage request = new(new HttpMethod(method), new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer",
            app.Tokens.Create(WellKnownUserIds.Admin, "admin@tooltrace.demo", [RoleNames.Admin]).Token);
        if (method == "PATCH")
        {
            request.Content = JsonContent.Create(new { quantity = 5 });
            request.Headers.TryAddWithoutValidation("If-Match", "\"any-version\"");
        }

        using HttpResponseMessage response = await app.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using JsonDocument problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(detail, problem.RootElement.GetProperty("detail").GetString());
    }

    [Fact]
    public void No_api_endpoint_can_answer_a_bodyless_404()
    {
        // A bodyless TypedResults.NotFound() documents a 404 without a ProblemDetails schema; NotFoundProblem does not.
        IEnumerable<RouteEndpoint> endpoints = app.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api", StringComparison.Ordinal) == true);

        Assert.NotEmpty(endpoints);
        Assert.All(endpoints, endpoint => Assert.DoesNotContain(
            endpoint.Metadata.OfType<IProducesResponseTypeMetadata>(),
            produces => produces.StatusCode == StatusCodes.Status404NotFound && (produces.Type is null || produces.Type == typeof(void))));
    }

    public sealed class StubbedApp() : PipelineTestApp(Environments.Production)
    {
        protected override void ConfigureServices(IServiceCollection services)
        {
            services.AddScoped<IHandler<GetToolByIdRequest, ToolResponse?>>(_ => new Stub<GetToolByIdRequest, ToolResponse?>(_ => null));
            services.AddScoped<IHandler<DeleteToolRequest, bool>>(_ => new Stub<DeleteToolRequest, bool>(_ => false));
            services.AddScoped<IHandler<GetMachineByIdRequest, MachineDetailResponse?>>(
                _ => new Stub<GetMachineByIdRequest, MachineDetailResponse?>(_ => null));
            services.AddScoped<IHandler<GetOrderByIdRequest, OrderResponse?>>(_ => new Stub<GetOrderByIdRequest, OrderResponse?>(_ => null));
            services.AddScoped<IHandler<UpdateOrderCommand, UpdateOrderResult>>(
                _ => new Stub<UpdateOrderCommand, UpdateOrderResult>(_ => new UpdateOrderResult(null, NotFound: true, null)));
            services.AddScoped<IHandler<GetCurrentAssignmentRequest, GetCurrentAssignmentResult>>(
                _ => new Stub<GetCurrentAssignmentRequest, GetCurrentAssignmentResult>(
                    request => new GetCurrentAssignmentResult(null, ToolExists: request.ToolId == ExistingToolWithoutAssignment)));
        }
    }

    private sealed class Stub<TRequest, TResponse>(Func<TRequest, TResponse> answer) : IHandler<TRequest, TResponse>
    {
        public Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }
}
