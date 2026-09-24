using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// The 20 demo production orders, spread across every <see cref="OrderStatus"/>. Statuses are set directly;
/// the state machine (WP1.6) is not involved. Every order past Draft (except Cancelled) has a machine, as the
/// Draft → Released guard demands. PO-2026-0001 gets Id 1 on a fresh database.
/// </summary>
internal static class DemoOrders
{
    public static List<ProductionOrder> Create(IReadOnlyDictionary<string, Machine> machines)
    {
        DateOnly today = DateOnly.FromDateTime(DemoDataset.AnchorUtc);

        ProductionOrder Order(int n, string part, string description, int quantity, OrderPriority priority,
            int dueInDays, OrderStatus status, string? machine) => new()
            {
                OrderNumber = $"PO-2026-{n:D4}",
                PartNumber = part,
                Description = description,
                Quantity = quantity,
                Priority = priority,
                DueDate = today.AddDays(dueInDays),
                Status = status,
                Machine = machine is null ? null : machines[machine],
            };

        return
        [
            Order(1, "HSG-1001-A", "Pump housing, aluminium 6082", 40, OrderPriority.Normal, -30, OrderStatus.Completed, "M-01"),
            Order(2, "SFT-2040-C", "Drive shaft, 42CrMo4", 120, OrderPriority.High, -24, OrderStatus.Completed, "M-04"),
            Order(3, "FLG-0310-B", "Flange DN50, stainless 1.4404", 60, OrderPriority.Normal, -18, OrderStatus.Completed, "M-02"),
            Order(4, "BRK-7702-A", "Mounting bracket, S355", 250, OrderPriority.Low, -12, OrderStatus.Completed, "M-07"),
            Order(5, "GER-5512-D", "Spur gear blank m2 z40", 80, OrderPriority.Normal, -20, OrderStatus.Cancelled, "M-05"),
            Order(6, "PLT-3300-A", "Fixture base plate", 4, OrderPriority.Low, 15, OrderStatus.Cancelled, null),
            Order(7, "HSG-1002-A", "Valve housing, aluminium 7075", 30, OrderPriority.High, -2, OrderStatus.QualityCheck, "M-02"),
            Order(8, "PIN-0450-B", "Guide pin, ground h6", 500, OrderPriority.Normal, 1, OrderStatus.QualityCheck, "M-06"),
            Order(9, "SLV-0880-A", "Bearing sleeve, bronze", 150, OrderPriority.Normal, 3, OrderStatus.QualityCheck, "M-04"),
            Order(10, "SFT-2041-C", "Output shaft, 42CrMo4", 90, OrderPriority.Urgent, -3, OrderStatus.InProgress, "M-04"),
            Order(11, "CVR-6100-A", "Gearbox cover, EN-GJL-250", 25, OrderPriority.High, 2, OrderStatus.InProgress, "M-01"),
            Order(12, "BRK-7703-A", "Sensor bracket, S235", 400, OrderPriority.Normal, 6, OrderStatus.InProgress, "M-07"),
            Order(13, "MLD-9001-X", "Injection mould insert, 1.2343", 2, OrderPriority.Urgent, 4, OrderStatus.InProgress, "M-08"),
            Order(14, "FLG-0311-B", "Flange DN80, stainless 1.4404", 45, OrderPriority.Normal, 9, OrderStatus.Released, "M-02"),
            Order(15, "HUB-4420-A", "Wheel hub, C45", 70, OrderPriority.High, 11, OrderStatus.Released, "M-05"),
            Order(16, "SPC-1200-A", "Spacer ring, 11SMnPb30", 1000, OrderPriority.Low, 14, OrderStatus.Released, "M-03"),
            Order(17, "HSG-1003-A", "Filter housing, aluminium 6082", 35, OrderPriority.Normal, 21, OrderStatus.Draft, "M-01"),
            Order(18, "SFT-2042-C", "Idler shaft, 16MnCr5", 60, OrderPriority.Normal, 25, OrderStatus.Draft, "M-04"),
            Order(19, "PLT-3301-A", "Clamping plate", 10, OrderPriority.Low, 30, OrderStatus.Draft, null),
            Order(20, "NZL-0770-B", "Coolant nozzle, brass", 0, OrderPriority.Normal, 35, OrderStatus.Draft, null),
        ];
    }
}
