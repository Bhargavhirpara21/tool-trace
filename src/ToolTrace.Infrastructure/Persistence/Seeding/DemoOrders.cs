using ToolTrace.Domain.Machines;
using ToolTrace.Domain.Orders;

namespace ToolTrace.Infrastructure.Persistence.Seeding;

/// <summary>
/// The 20 demo production orders, spread across every <see cref="OrderStatus"/>. Every order starts as a Draft and
/// is driven through the real state machine (<see cref="DemoOrderLifecycle"/>): releases need a machine and a
/// quantity, starts and rejects need a Running or Idle machine, rejects and cancels carry their note and reason. The one
/// exception is PO-2026-0008 (see <see cref="DirectlyAssigned"/>). PO-2026-0001 gets Id 1 on a fresh database.
/// </summary>
internal static class DemoOrders
{
    /// <summary>
    /// Orders whose status is assigned, not transitioned: PO-2026-0008 sits in QualityCheck on M-06, which the seed
    /// data puts in Maintenance, so its start guard cannot hold. It shows a real situation (the grinder went into
    /// maintenance after the batch ran) that the machine cannot reproduce from today's seed data.
    /// </summary>
    public static readonly IReadOnlySet<string> DirectlyAssigned = new HashSet<string> { "PO-2026-0008" };

    public static List<ProductionOrder> Create(IReadOnlyDictionary<string, Machine> machines, DateTime anchorUtc)
    {
        DateOnly today = DateOnly.FromDateTime(anchorUtc);

        ProductionOrder Order(int n, string part, string description, int quantity, OrderPriority priority,
            int dueInDays, string? machine, DemoOrderPath path, string cancellationReason = "")
        {
            ProductionOrder order = new()
            {
                OrderNumber = $"PO-2026-{n:D4}",
                PartNumber = part,
                Description = description,
                Quantity = quantity,
                Priority = priority,
                DueDate = today.AddDays(dueInDays),
                Machine = machine is null ? null : machines[machine],
            };

            // Work starts about two weeks before the due date, but never later than two days before the anchor.
            DateTime startUtc = anchorUtc.AddDays(Math.Min(dueInDays - 14, -2));
            DemoOrderLifecycle.Drive(order, path with { Direct = DirectlyAssigned.Contains(order.OrderNumber) },
                cancellationReason, startUtc);
            return order;
        }

        DemoOrderPath completed = new(OrderStatus.Completed);
        DemoOrderPath qualityCheck = new(OrderStatus.QualityCheck);
        DemoOrderPath inProgress = new(OrderStatus.InProgress);
        DemoOrderPath released = new(OrderStatus.Released);
        DemoOrderPath draft = new(OrderStatus.Draft);

        return
        [
            Order(1, "HSG-1001-A", "Pump housing, aluminium 6082", 40, OrderPriority.Normal, -30, "M-01", completed with { ReworkedOnce = true }),
            Order(2, "SFT-2040-C", "Drive shaft, 42CrMo4", 120, OrderPriority.High, -24, "M-04", completed),
            Order(3, "FLG-0310-B", "Flange DN50, stainless 1.4404", 60, OrderPriority.Normal, -18, "M-02", completed),
            Order(4, "BRK-7702-A", "Mounting bracket, S355", 250, OrderPriority.Low, -12, "M-07", completed),
            Order(5, "GER-5512-D", "Spur gear blank m2 z40", 80, OrderPriority.Normal, -20, "M-05",
                new DemoOrderPath(OrderStatus.Cancelled, CancelFrom: OrderStatus.Released), "Customer withdrew the gearbox programme."),
            Order(6, "PLT-3300-A", "Fixture base plate", 4, OrderPriority.Low, 15, null,
                new DemoOrderPath(OrderStatus.Cancelled), "Fixture design superseded before release."),
            Order(7, "HSG-1002-A", "Valve housing, aluminium 7075", 30, OrderPriority.High, -2, "M-02", qualityCheck),
            Order(8, "PIN-0450-B", "Guide pin, ground h6", 500, OrderPriority.Normal, 1, "M-06", qualityCheck),
            Order(9, "SLV-0880-A", "Bearing sleeve, bronze", 150, OrderPriority.Normal, 3, "M-04", qualityCheck with { ReworkedOnce = true }),
            Order(10, "SFT-2041-C", "Output shaft, 42CrMo4", 90, OrderPriority.Urgent, -3, "M-04", inProgress),
            Order(11, "CVR-6100-A", "Gearbox cover, EN-GJL-250", 25, OrderPriority.High, 2, "M-01", inProgress with { ReworkedOnce = true }),
            Order(12, "BRK-7703-A", "Sensor bracket, S235", 400, OrderPriority.Normal, 6, "M-07", inProgress),
            Order(13, "MLD-9001-X", "Injection mould insert, 1.2343", 2, OrderPriority.Urgent, 4, "M-08", inProgress),
            Order(14, "FLG-0311-B", "Flange DN80, stainless 1.4404", 45, OrderPriority.Normal, 9, "M-02", released),
            Order(15, "HUB-4420-A", "Wheel hub, C45", 70, OrderPriority.High, 11, "M-05", released),
            Order(16, "SPC-1200-A", "Spacer ring, 11SMnPb30", 1000, OrderPriority.Low, 14, "M-03", released),
            Order(17, "HSG-1003-A", "Filter housing, aluminium 6082", 35, OrderPriority.Normal, 21, "M-01", draft),
            Order(18, "SFT-2042-C", "Idler shaft, 16MnCr5", 60, OrderPriority.Normal, 25, "M-04", draft),
            Order(19, "PLT-3301-A", "Clamping plate", 10, OrderPriority.Low, 30, null, draft),
            Order(20, "NZL-0770-B", "Coolant nozzle, brass", 0, OrderPriority.Normal, 35, "M-03", draft),
        ];
    }
}
