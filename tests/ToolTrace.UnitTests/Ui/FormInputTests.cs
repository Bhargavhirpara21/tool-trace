using ToolTrace.Api.Components.Forms;
using ToolTrace.Api.Features.Machines;
using ToolTrace.Api.Features.Orders;
using ToolTrace.Api.Features.Tools;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;

namespace ToolTrace.UnitTests.Ui;

/// <summary>What the forms of the pages send for what somebody typed.</summary>
public sealed class FormInputTests
{
    private static readonly ToolResponse Tool = new(7, "EM-0007", "End mill 8", ToolType.EndMill, 8m, "TiAlN", 0.3m, 0.1m,
        ToolStatus.Available, "A-01", "Muster Werkzeuge", "1010 8.0", HasActiveAssignment: false, "v1");

    private static readonly OrderResponse Order = new(3, "PO-1", "P-4711", "Bracket", 5, OrderPriority.High,
        new DateOnly(2027, 3, 1), IsOverdue: false, OrderStatus.Draft, 2, "M-02", null, null, null, "v1");

    [Fact]
    public void A_number_is_stored_in_capitals_however_it_is_typed()
    {
        Assert.Equal("EM-0031", new ToolInput { ToolNumber = " em-0031 " }.ToCreateRequest().ToolNumber);
        Assert.Equal("M 09", new MachineInput { MachineNumber = "m  09" }.ToCreateRequest().MachineNumber);
        Assert.Equal("PO-7", new OrderInput { OrderNumber = "po-7" }.ToCreateRequest().OrderNumber);
        Assert.Equal("PO-7", new OrderInput { OrderNumber = "po-7" }.ToUpdateRequest().OrderNumber);
    }

    [Fact]
    public void A_copied_tool_has_everything_but_the_number()
    {
        CreateToolRequest copy = ToolInput.Of(Tool).ToCreateRequest();

        Assert.Equal(new CreateToolRequest("", "End mill 8", ToolType.EndMill, 8m, "TiAlN", 0.3m, "A-01", "Muster Werkzeuge", "1010 8.0"), copy);
    }

    [Fact]
    public void An_edited_tool_keeps_what_was_not_touched()
    {
        ToolInput input = ToolInput.Of(Tool);
        input.StorageBin = "B-07";

        Assert.Equal(new UpdateToolRequest("End mill 8", ToolType.EndMill, 8m, "TiAlN", 0.3m, "B-07", "Muster Werkzeuge", "1010 8.0"),
            input.ToUpdateRequest());
    }

    [Fact]
    public void A_holder_is_saved_without_a_diameter_and_not_with_a_zero()
    {
        ToolInput input = new() { ToolNumber = "OT-1", Name = "Collet chuck", Type = ToolType.Other, MaxWearLimit = 0.02m, StorageBin = "F-01" };

        Assert.Equal(new CreateToolRequest("OT-1", "Collet chuck", ToolType.Other, null, null, 0.02m, "F-01"), input.ToCreateRequest());
        Assert.Null(input.ToUpdateRequest().DiameterMm);
    }

    [Fact]
    public void An_empty_field_is_refused_by_the_validator_and_not_by_an_exception()
    {
        Assert.False(new CreateToolValidator().Validate(new ToolInput().ToCreateRequest()).IsValid);
        Assert.False(new CreateMachineValidator().Validate(new MachineInput().ToCreateRequest()).IsValid);
        Assert.False(new CreateOrderValidator().Validate(new OrderInput().ToCreateRequest()).IsValid);
    }

    [Fact]
    public void Editing_a_machine_sends_the_status_it_had()
    {
        MachineDetailResponse machine = new(2, "M-02", "Mill", MachineType.Mill, MachineStatus.Maintenance, "Hall 1", 0, "v1", [], []);

        UpdateMachineRequest request = MachineInput.Of(machine).ToUpdateRequest(machine.Status);

        Assert.Equal(new UpdateMachineRequest("Mill", MachineType.Mill, MachineStatus.Maintenance, "Hall 1"), request);
    }

    [Fact]
    public void Emptying_the_description_and_the_machine_of_an_order_takes_them_away()
    {
        OrderInput input = OrderInput.Of(Order);
        (input.Description, input.MachineId) = (null, null);

        UpdateOrderRequest request = input.ToUpdateRequest();

        // Null would mean "leave as it is" for the description, and an absent machineId for the machine.
        Assert.Equal("", request.Description);
        Assert.True(request.HasMachineId);
        Assert.Null(request.MachineId);
        Assert.Equal(("PO-1", "P-4711", 5, OrderPriority.High, new DateOnly(2027, 3, 1)),
            (request.OrderNumber, request.PartNumber, request.Quantity, request.Priority, request.DueDate));
    }
}
