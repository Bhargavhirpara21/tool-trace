using FluentValidation.Results;
using ToolTrace.Api.Common.Paging;
using ToolTrace.Api.Features.Inspections;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;

namespace ToolTrace.UnitTests.Validation;

/// <summary>
/// NFR-3: the real list endpoints' query binders: page at least 1, page size clamped rather than refused, sort limited
/// to each slice's whitelist, and filters limited to defined values.
/// </summary>
public sealed class ListQueryValidatorTests
{
    [Theory]
    [InlineData("toolNumber")]
    [InlineData("-storageBin")]
    [InlineData("currentWear")]
    [InlineData(null)]
    public void Tool_list_accepts_its_whitelisted_sorts(string? sort) =>
        Assert.True(new ListToolsValidator().Validate(Tools(sort: sort)).IsValid);

    [Theory]
    [InlineData("coating")]
    [InlineData("maxWearLimit")]
    [InlineData("toolNumber;DROP TABLE Tools")]
    public void Tool_list_refuses_any_other_sort(string sort) =>
        AssertInvalid(new ListToolsValidator().Validate(Tools(sort: sort)), "Sort");

    [Fact]
    public void Tool_list_refuses_page_zero_but_clamps_a_huge_page_size()
    {
        AssertInvalid(new ListToolsValidator().Validate(Tools(page: 0)), "Page");

        ListToolsRequest huge = Tools(pageSize: 5000);
        Assert.True(new ListToolsValidator().Validate(huge).IsValid);
        Assert.Equal(Paging.MaxPageSize, huge.EffectivePageSize());
    }

    [Fact]
    public void Tool_list_refuses_undefined_filters_and_long_searches()
    {
        ListToolsRequest request = new(null, null, null, (ToolType)77, (ToolStatus)77, new string('s', 101));

        ValidationResult result = new ListToolsValidator().Validate(request);

        Assert.Equal(["Search", "Status", "Type"], result.Errors.Select(e => e.PropertyName).Distinct().Order());
    }

    [Fact]
    public void Machine_list_validates_paging_sort_and_filters()
    {
        Assert.True(new ListMachinesValidator().Validate(
            new ListMachinesRequest(2, 50, "-location", MachineType.Lathe, MachineStatus.Idle, "Hall")).IsValid);

        ValidationResult result = new ListMachinesValidator().Validate(
            new ListMachinesRequest(-1, 0, "toolNumber", (MachineType)9, null, null));

        Assert.Equal(["Page", "PageSize", "Sort", "Type"], result.Errors.Select(e => e.PropertyName).Distinct().Order());
    }

    [Fact]
    public void Order_list_validates_sort_status_and_machine()
    {
        Assert.True(new ListOrdersValidator().Validate(new ListOrdersRequest(1, 20, "-dueDate", OrderStatus.Released, 3)).IsValid);

        ValidationResult result = new ListOrdersValidator().Validate(
            new ListOrdersRequest(null, null, "priority", (OrderStatus)99, MachineId: 0));

        Assert.Equal(["MachineId", "Sort", "Status"], result.Errors.Select(e => e.PropertyName).Distinct().Order());
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("measuredAtUtc", true)]
    [InlineData("-measuredAtUtc", true)]
    [InlineData("measuredWear", false)]
    public void Inspection_history_sorts_only_by_measurement_time(string? sort, bool valid) =>
        Assert.Equal(valid, new ListToolInspectionsValidator().Validate(new ListToolInspectionsRequest(7, null, null, sort)).IsValid);

    [Fact]
    public void Omitted_paging_falls_back_to_page_1_of_20()
    {
        ListOrdersRequest request = new(null, null, null, null, null);

        Assert.Equal((1, 20), (request.EffectivePage(), request.EffectivePageSize()));
    }

    private static ListToolsRequest Tools(int? page = null, int? pageSize = null, string? sort = null) =>
        new(page, pageSize, sort, Type: null, Status: null, Search: null);

    private static void AssertInvalid(ValidationResult result, string property)
    {
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.PropertyName == property);
    }
}
