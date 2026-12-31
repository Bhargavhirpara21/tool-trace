using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ToolTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ToolManufacturer : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tools_Status_CurrentWear",
                table: "Tools");

            migrationBuilder.AddColumn<string>(
                name: "ArticleNumber",
                table: "Tools",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Manufacturer",
                table: "Tools",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Tools_Status_CurrentWear",
                table: "Tools",
                columns: new[] { "Status", "CurrentWear" },
                filter: "[IsDeleted] = 0")
                .Annotation("SqlServer:Include", new[] { "ToolNumber", "Name", "Type", "DiameterMm", "Coating", "MaxWearLimit", "StorageBin", "Manufacturer", "ArticleNumber", "RowVersion" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tools_Status_CurrentWear",
                table: "Tools");

            migrationBuilder.DropColumn(
                name: "ArticleNumber",
                table: "Tools");

            migrationBuilder.DropColumn(
                name: "Manufacturer",
                table: "Tools");

            migrationBuilder.CreateIndex(
                name: "IX_Tools_Status_CurrentWear",
                table: "Tools",
                columns: new[] { "Status", "CurrentWear" },
                filter: "[IsDeleted] = 0")
                .Annotation("SqlServer:Include", new[] { "ToolNumber", "Name", "Type", "DiameterMm", "Coating", "MaxWearLimit", "StorageBin", "RowVersion" });
        }
    }
}
