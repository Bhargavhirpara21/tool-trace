using ToolTrace.Api.Common.Concurrency;
using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;
using ToolTrace.Domain.Tools;

namespace ToolTrace.Api.Features.Machines;

/// <summary>A machine with what is on it right now (FR-3.2).</summary>
/// <param name="Id">Database id, used in routes.</param>
/// <param name="MachineNumber">Unique business key, e.g. <c>M-01</c>.</param>
/// <param name="Name">Descriptive name.</param>
/// <param name="Type">Kind of machine.</param>
/// <param name="Status">Operational status.</param>
/// <param name="Location">Where the machine stands on the shop floor.</param>
/// <param name="ActiveToolCount">How many tools are mounted on it right now.</param>
/// <param name="Version">Changes on every write; send it back as the <c>If-Match</c> ETag when you edit the machine.</param>
/// <param name="Tools">The mounted tools, longest on the machine first.</param>
/// <param name="ActiveOrders">Orders in Released, InProgress or QualityCheck on this machine, earliest due first.</param>
public sealed record MachineDetailResponse(
    int Id,
    string MachineNumber,
    string Name,
    MachineType Type,
    MachineStatus Status,
    string Location,
    int ActiveToolCount,
    string Version,
    IReadOnlyList<MountedToolResponse> Tools,
    IReadOnlyList<MachineOrderResponse> ActiveOrders) : IVersionedResource;

/// <summary>A tool that is mounted on the machine.</summary>
/// <param name="ToolId">Database id of the tool.</param>
/// <param name="ToolNumber">Business key of the tool.</param>
/// <param name="Name">Descriptive name.</param>
/// <param name="Type">Kind of tool.</param>
/// <param name="CurrentWear">Latest measured wear (mm).</param>
/// <param name="MaxWearLimit">Wear limit (mm).</param>
/// <param name="Status">Lifecycle status; a mounted tool that reached its limit is Worn.</param>
/// <param name="AssignedAtUtc">When it was mounted (UTC).</param>
public sealed record MountedToolResponse(
    int ToolId,
    string ToolNumber,
    string Name,
    ToolType Type,
    decimal CurrentWear,
    decimal MaxWearLimit,
    ToolStatus Status,
    DateTime AssignedAtUtc);

/// <summary>An order that is on this machine's shop floor.</summary>
/// <param name="Id">Database id of the order.</param>
/// <param name="OrderNumber">Business key of the order.</param>
/// <param name="PartNumber">Part produced.</param>
/// <param name="Status">Released, InProgress or QualityCheck.</param>
/// <param name="Priority">Scheduling priority.</param>
/// <param name="DueDate">Calendar due date.</param>
/// <param name="IsOverdue">Past its due date while Released or InProgress.</param>
public sealed record MachineOrderResponse(
    int Id,
    string OrderNumber,
    string PartNumber,
    OrderStatus Status,
    OrderPriority Priority,
    DateOnly DueDate,
    bool IsOverdue);
