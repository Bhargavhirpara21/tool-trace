using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ToolTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrderCancellationReasonCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Deliberate backfill: databases seeded before this migration hold Cancelled perf orders without a reason,
            // which would stop the constraint below from applying. Label them honestly rather than invent a reason.
            migrationBuilder.Sql(
                "UPDATE [ProductionOrders] SET [CancellationReason] = N'Not recorded (cancelled before reasons were stored).' " +
                "WHERE [Status] = N'Cancelled' AND [CancellationReason] IS NULL;");
            migrationBuilder.Sql(
                "UPDATE [ProductionOrders] SET [CancellationReason] = NULL " +
                "WHERE [Status] <> N'Cancelled' AND [CancellationReason] IS NOT NULL;");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ProductionOrders_CancellationReason",
                table: "ProductionOrders",
                sql: "([Status] = 'Cancelled' AND [CancellationReason] IS NOT NULL) OR ([Status] <> 'Cancelled' AND [CancellationReason] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ProductionOrders_CancellationReason",
                table: "ProductionOrders");
        }
    }
}
