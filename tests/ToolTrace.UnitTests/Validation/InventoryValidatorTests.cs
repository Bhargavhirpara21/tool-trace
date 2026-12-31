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

    [Fact]
    public void Tool_number_must_be_a_business_number() =>
        AssertInvalid(new CreateToolValidator().Validate(ValidTool with { ToolNumber = "em-0007" }), "ToolNumber");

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
    public void Only_a_tool_of_the_type_other_can_be_without_a_diameter()
    {
        Assert.All(Enum.GetValues<ToolType>(), type =>
        {
            ValidationResult result = new CreateToolValidator().Validate(ValidTool with { Type = type, DiameterMm = null });

            Assert.Equal(type == ToolType.Other ? [] : ["DiameterMm: Only a tool of the type Other can be without a diameter."],
                result.Errors.Select(error => $"{error.PropertyName}: {error.ErrorMessage}"));
        });
    }

    [Fact]
    public void A_diameter_that_is_there_has_to_be_right_for_every_type() =>
        AssertInvalid(new CreateToolValidator().Validate(ValidTool with { Type = ToolType.Other, DiameterMm = 0 }), "DiameterMm");

    [Fact]
    public void A_tool_without_type_is_rejected_rather_than_defaulted() =>
        AssertInvalid(new CreateToolValidator().Validate(ValidTool with { Type = null }), "Type");

    [Fact]
    public void Without_a_type_nobody_asks_for_the_diameter()
    {
        ValidationResult result = new CreateToolValidator().Validate(ValidTool with { Type = null, DiameterMm = null });

        Assert.Equal("Type", Assert.Single(result.Errors).PropertyName);
    }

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
    public void Tool_update_limits_texts_to_their_column_sizes()
    {
        UpdateToolRequest request = new("Drill 6", ToolType.Drill, 6m, new string('C', 51), 0.2m, new string('B', 33),
            new string('M', 101), new string('A', 101));

        ValidationResult result = new UpdateToolValidator().Validate(request);

        Assert.Equal(["ArticleNumber", "Coating", "Manufacturer", "StorageBin"],
            result.Errors.Select(e => e.PropertyName).Distinct().Order());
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

    [Fact]
    public void Machine_number_must_be_a_business_number() =>
        AssertInvalid(new CreateMachineValidator().Validate(ValidMachine with { MachineNumber = "m-09" }), "MachineNumber");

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
