using System.Text.Json;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Api.Features.Orders;

namespace ToolTrace.UnitTests.Api;

/// <summary>How If-Match is read, and how PATCH tells "machineId: null" from a body without machineId.</summary>
public sealed class VersionPreconditionTests(ProductionPipelineApp app) : IClassFixture<ProductionPipelineApp>
{
    private const string Current = "AAAAAAAAB9E=";

    [Theory]
    [InlineData("\"AAAAAAAAB9E=\"")]
    [InlineData("\"older\", \"AAAAAAAAB9E=\"")]
    [InlineData("*")]
    public void The_current_version_satisfies_the_precondition(string header) =>
        VersionPrecondition.FromHeader(header)!.Require("tool", Current);

    [Theory]
    [InlineData("\"older\"")]
    [InlineData("W/\"AAAAAAAAB9E=\"")] // If-Match compares strongly
    [InlineData("AAAAAAAAB9E=")] // not an entity tag: the quotes are part of it
    public void Anything_else_is_stale(string header) =>
        Assert.Throws<StaleResourceException>(() => VersionPrecondition.FromHeader(header)!.Require("tool", Current));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void No_header_is_no_precondition(string? header) => Assert.Null(VersionPrecondition.FromHeader(header));

    [Theory]
    [InlineData("{}", false, null)]
    [InlineData("""{"machineId":null}""", true, null)]
    [InlineData("""{"machineId":4}""", true, 4)]
    [InlineData("""{"quantity":5}""", false, null)]
    public void A_patch_body_says_whether_it_named_the_machine(string json, bool named, int? machineId)
    {
        JsonSerializerOptions options = app.Services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;

        UpdateOrderRequest request = JsonSerializer.Deserialize<UpdateOrderRequest>(json, options)!;

        Assert.Equal(named, request.HasMachineId);
        Assert.Equal(machineId, request.MachineId);
    }
}
