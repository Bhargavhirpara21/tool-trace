using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ToolTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ToolAndMachineRowVersion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Tools",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                table: "Machines",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Tools");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                table: "Machines");
        }
    }
}
