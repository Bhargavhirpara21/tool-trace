using FluentValidation.Results;
using ToolTrace.Api.Features.Inspections;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Domain.Orders;

namespace ToolTrace.UnitTests.Validation;

/// <summary>NFR-1: the shape rules of the order, transition and inspection bodies, without HTTP or a database.</summary>
public sealed class ShopFloorValidatorTests
{
    private static readonly CreateOrderRequest ValidOrder = new(
        "PO-2026-0021", "P-4711", "Bracket, 2 setups", 25, OrderPriority.High, new DateOnly(2026, 11, 30), MachineId: 3);

    private static readonly UpdateOrderRequest NoChanges = new(null, null, null, null, null, null, null);

    [Fact]
    public void A_complete_order_is_valid() => Assert.True(new CreateOrderValidator().Validate(ValidOrder).IsValid);

    [Fact]
    public void A_draft_order_may_have_no_machine_and_quantity_zero() =>
        Assert.True(new CreateOrderValidator().Validate(ValidOrder with { MachineId = null, Quantity = 0 }).IsValid);

    [Theory]
    [InlineData("")]
    [InlineData("po-2026-0021")]
    [InlineData("PO 2026")]
    public void Order_number_must_be_upper_case_dash_groups(string orderNumber) =>
        AssertInvalid(new CreateOrderValidator().Validate(ValidOrder with { OrderNumber = orderNumber }), "OrderNumber");

    [Theory]
    [InlineData(-1)]
    [InlineData(OrderLimits.MaxQuantity + 1)]
    public void Quantity_must_be_between_zero_and_the_limit(int quantity) =>
        AssertInvalid(new CreateOrderValidator().Validate(ValidOrder with { Quantity = quantity }), "Quantity");

    [Fact]
    public void Order_create_requires_part_number_and_due_date_and_a_positive_machine_id()
    {
        CreateOrderRequest request = ValidOrder with { PartNumber = "", DueDate = null, MachineId = 0 };

        ValidationResult result = new CreateOrderValidator().Validate(request);

        Assert.Equal(["DueDate", "MachineId", "PartNumber"], result.Errors.Select(e => e.PropertyName).Distinct().Order());
    }

    [Fact]
    public void An_undefined_priority_is_rejected() =>
        AssertInvalid(new CreateOrderValidator().Validate(ValidOrder with { Priority = (OrderPriority)9 }), "Priority");

    [Fact]
    public void An_order_update_that_changes_nothing_is_valid() =>
        Assert.True(new UpdateOrderValidator().Validate(NoChanges).IsValid);

    [Fact]
    public void Order_update_checks_only_the_fields_it_sends()
    {
        UpdateOrderRequest request = NoChanges with { OrderNumber = "po-1", PartNumber = "", Quantity = -5, MachineId = -1 };

        ValidationResult result = new UpdateOrderValidator().Validate(request);

        Assert.Equal(
            ["MachineId", "OrderNumber", "PartNumber", "Quantity"],
            result.Errors.Select(e => e.PropertyName).Distinct().Order());
    }

    [Fact]
    public void Order_update_limits_the_description_length() =>
        AssertInvalid(new UpdateOrderValidator().Validate(NoChanges with { Description = new string('d', 1001) }), "Description");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Reject_and_cancel_need_a_note_or_reason(string? text)
    {
        AssertInvalid(new RejectOrderValidator().Validate(new RejectOrderRequest(text)), "Note");
        AssertInvalid(new CancelOrderValidator().Validate(new CancelOrderRequest(text)), "Reason");
    }

    [Fact]
    public void Reject_and_cancel_texts_are_limited_in_length()
    {
        string tooLong = new('r', OrderLimits.MaxReasonLength + 1);

        AssertInvalid(new RejectOrderValidator().Validate(new RejectOrderRequest(tooLong)), "Note");
        AssertInvalid(new CancelOrderValidator().Validate(new CancelOrderRequest(tooLong)), "Reason");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.125)]
    [InlineData(999.999)]
    public void Inspection_wear_from_zero_up_to_the_column_limit_is_valid(double wear) =>
        Assert.True(new LogInspectionValidator().Validate(new LogInspectionRequest((decimal)wear, true, null)).IsValid);

    [Theory]
    [InlineData(-0.001)]
    [InlineData(1000)]
    [InlineData(0.0005)]
    public void Inspection_wear_must_be_non_negative_and_fit_decimal_6_3(double wear) =>
        AssertInvalid(new LogInspectionValidator().Validate(new LogInspectionRequest((decimal)wear, true, null)), "MeasuredWear");

    [Fact]
    public void Inspection_requires_wear_and_verdict_and_limits_the_notes()
    {
        LogInspectionRequest request = new(MeasuredWear: null, Passed: null, Notes: new string('n', 2001));

        ValidationResult result = new LogInspectionValidator().Validate(request);

        Assert.Equal(["MeasuredWear", "Notes", "Passed"], result.Errors.Select(e => e.PropertyName).Distinct().Order());
    }

    [Fact]
    public void Inspection_notes_at_the_limit_are_valid() =>
        Assert.True(new LogInspectionValidator().Validate(new LogInspectionRequest(0.2m, false, new string('n', 2000))).IsValid);

    private static void AssertInvalid(ValidationResult result, string property)
    {
        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, error => error.PropertyName == property);
    }
}
