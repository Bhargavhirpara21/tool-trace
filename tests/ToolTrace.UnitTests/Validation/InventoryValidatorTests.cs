using FluentValidation.Results;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Tools;

namespace ToolTrace.UnitTests.Validation;

/// <summary>NFR-1: the shape rules of the tool and machine create/update bodies, without HTTP or a database.</summary>
public sealed class InventoryValidatorTests
{
    private static readonly CreateToolRequest ValidTool =
        new("EM-0007", "End mill 8 mm", ToolType.EndMill, 8.0m, "TiAlN", 0.3m, "A-01");

    private static readonly CreateMachineRequest ValidMachine =
        new("M-09", "5-axis mill", MachineType.Mill, MachineStatus.Idle, "Hall B");

    [Fact]
    public void A_complete_tool_is_valid() => Assert.True(new CreateToolValidator().Validate(ValidTool).IsValid);

    [Theory]
    [InlineData("")]
    [InlineData("em-0007")]
    [InlineData("EM_0007")]
    [InlineData("EM--0007")]
    [InlineData("-EM")]
    [InlineData("EM-000000000000000000000000000007")]
    public void Tool_number_must_be_upper_case_dash_groups_of_at_most_32(string toolNumber) =>
        AssertInvalid(new CreateToolValidator().Validate(ValidTool with { ToolNumber = toolNumber }), "ToolNumber");

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1000)]
    [InlineData(8.0001)]
    public void Diameter_must_fit_a_positive_decimal_6_3(double diameter) =>
        AssertInvalid(new CreateToolValidator().Validate(ValidTool with { DiameterMm = (decimal)diameter }), "DiameterMm");

    [Fact]
    public void Diameter_at_the_column_limit_is_valid() =>
        Assert.True(new CreateToolValidator().Validate(ValidTool with { DiameterMm = 999.999m }).IsValid);

    [Fact]
    public void A_tool_without_type_is_rejected_rather_than_defaulted() =>
        AssertInvalid(new CreateToolValidator().Validate(ValidTool with { Type = null }), "Type");

    [Fact]
    public void An_undefined_tool_type_is_rejected() =>
        AssertInvalid(new CreateToolValidator().Validate(ValidTool with { Type = (ToolType)99 }), "Type");

    [Fact]
    public void Tool_update_requires_name_bin_and_a_positive_wear_limit()
    {
        UpdateToolRequest request = new(" ", ToolType.Drill, 6m, null, 0m, "");

        ValidationResult result = new UpdateToolValidator().Validate(request);

        Assert.Equal(["MaxWearLimit", "Name", "StorageBin"], result.Errors.Select(e => e.PropertyName).Distinct().Order());
    }

    [Fact]
    public void Tool_update_limits_coating_and_bin_to_their_column_sizes()
    {
        UpdateToolRequest request = new("Drill 6", ToolType.Drill, 6m, new string('C', 51), 0.2m, new string('B', 33));

        ValidationResult result = new UpdateToolValidator().Validate(request);

        Assert.Equal(["Coating", "StorageBin"], result.Errors.Select(e => e.PropertyName).Distinct().Order());
    }

    [Fact]
    public void Tool_status_change_needs_a_defined_status()
    {
        Assert.True(new ChangeToolStatusValidator().Validate(new ChangeToolStatusRequest(ToolStatus.Worn)).IsValid);
        AssertInvalid(new ChangeToolStatusValidator().Validate(new ChangeToolStatusRequest(null)), "Status");
        AssertInvalid(new ChangeToolStatusValidator().Validate(new ChangeToolStatusRequest((ToolStatus)42)), "Status");
    }

    [Fact]
    public void A_complete_machine_is_valid() => Assert.True(new CreateMachineValidator().Validate(ValidMachine).IsValid);

    [Theory]
    [InlineData("")]
    [InlineData("m-09")]
    [InlineData("M 09")]
    public void Machine_number_must_be_upper_case_dash_groups(string machineNumber) =>
        AssertInvalid(new CreateMachineValidator().Validate(ValidMachine with { MachineNumber = machineNumber }), "MachineNumber");

    [Fact]
    public void Machine_create_may_omit_status_but_update_may_not()
    {
        Assert.True(new CreateMachineValidator().Validate(ValidMachine with { Status = null }).IsValid);

        UpdateMachineRequest update = new("5-axis mill", MachineType.Mill, Status: null, "Hall B");
        AssertInvalid(new UpdateMachineValidator().Validate(update), "Status");
    }

    [Fact]
    public void Machine_update_requires_name_type_and_location_within_limits()
    {
        UpdateMachineRequest update = new("", Type: null, MachineStatus.Running, new string('L', 101));

        ValidationResult result = new UpdateMachineValidator().Validate(update);

        Assert.Equal(["Location", "Name", "Type"], result.Errors.Select(e => e.PropertyName).Distinct().Order());
    }

    private static void AssertInvalid(ValidationResult result, string property)
    {
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.PropertyName == property);
    }
}
