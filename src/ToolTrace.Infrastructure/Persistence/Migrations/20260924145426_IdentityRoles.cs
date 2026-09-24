using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ToolTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IdentityRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "AspNetRoles",
                columns: new[] { "Id", "ConcurrencyStamp", "Name", "NormalizedName" },
                values: new object[,]
                {
                    { "3c7a1f52-2b8e-4d19-a6f0-0000000000a1", "3c7a1f52-2b8e-4d19-a6f0-0000000000a1", "Admin", "ADMIN" },
                    { "3c7a1f52-2b8e-4d19-a6f0-0000000000a2", "3c7a1f52-2b8e-4d19-a6f0-0000000000a2", "Supervisor", "SUPERVISOR" },
                    { "3c7a1f52-2b8e-4d19-a6f0-0000000000a3", "3c7a1f52-2b8e-4d19-a6f0-0000000000a3", "Operator", "OPERATOR" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "AspNetRoles",
                keyColumn: "Id",
                keyValue: "3c7a1f52-2b8e-4d19-a6f0-0000000000a1");

            migrationBuilder.DeleteData(
                table: "AspNetRoles",
                keyColumn: "Id",
                keyValue: "3c7a1f52-2b8e-4d19-a6f0-0000000000a2");

            migrationBuilder.DeleteData(
                table: "AspNetRoles",
                keyColumn: "Id",
                keyValue: "3c7a1f52-2b8e-4d19-a6f0-0000000000a3");
        }
    }
}
