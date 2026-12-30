using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ToolTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QueryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProductionOrders_Status",
                table: "ProductionOrders");

            migrationBuilder.CreateIndex(
                name: "IX_Tools_Status_CurrentWear",
                table: "Tools",
                columns: new[] { "Status", "CurrentWear" })
                .Annotation("SqlServer:Include", new[] { "ToolNumber", "Name", "Type", "DiameterMm", "Coating", "MaxWearLimit", "StorageBin", "RowVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_Status_DueDate",
                table: "ProductionOrders",
                columns: new[] { "Status", "DueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_EntityType_TimestampUtc",
                table: "AuditEntries",
                columns: new[] { "EntityType", "TimestampUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tools_Status_CurrentWear",
                table: "Tools");

            migrationBuilder.DropIndex(
                name: "IX_ProductionOrders_Status_DueDate",
                table: "ProductionOrders");

            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_EntityType_TimestampUtc",
                table: "AuditEntries");

            migrationBuilder.CreateIndex(
                name: "IX_ProductionOrders_Status",
                table: "ProductionOrders",
                column: "Status");
        }
    }
}
