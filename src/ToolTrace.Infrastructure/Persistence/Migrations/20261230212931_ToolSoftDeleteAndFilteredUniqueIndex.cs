using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ToolTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ToolSoftDeleteAndFilteredUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Tools_Status_CurrentWear",
                table: "Tools");

            migrationBuilder.DropIndex(
                name: "IX_Tools_ToolNumber",
                table: "Tools");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAtUtc",
                table: "Tools",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeletedByUserId",
                table: "Tools",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "Tools",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Tools_DeletedByUserId",
                table: "Tools",
                column: "DeletedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Tools_Status_CurrentWear",
                table: "Tools",
                columns: new[] { "Status", "CurrentWear" },
                filter: "[IsDeleted] = 0")
                .Annotation("SqlServer:Include", new[] { "ToolNumber", "Name", "Type", "DiameterMm", "Coating", "MaxWearLimit", "StorageBin", "RowVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_Tools_ToolNumber",
                table: "Tools",
                column: "ToolNumber",
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Tools_SoftDelete",
                table: "Tools",
                sql: "([IsDeleted] = 0 AND [DeletedAtUtc] IS NULL AND [DeletedByUserId] IS NULL) OR ([IsDeleted] = 1 AND [DeletedAtUtc] IS NOT NULL AND [DeletedByUserId] IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_Tools_AspNetUsers_DeletedByUserId",
                table: "Tools",
                column: "DeletedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Tools_AspNetUsers_DeletedByUserId",
                table: "Tools");

            migrationBuilder.DropIndex(
                name: "IX_Tools_DeletedByUserId",
                table: "Tools");

            migrationBuilder.DropIndex(
                name: "IX_Tools_Status_CurrentWear",
                table: "Tools");

            migrationBuilder.DropIndex(
                name: "IX_Tools_ToolNumber",
                table: "Tools");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Tools_SoftDelete",
                table: "Tools");

            migrationBuilder.DropColumn(
                name: "DeletedAtUtc",
                table: "Tools");

            migrationBuilder.DropColumn(
                name: "DeletedByUserId",
                table: "Tools");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "Tools");

            migrationBuilder.CreateIndex(
                name: "IX_Tools_Status_CurrentWear",
                table: "Tools",
                columns: new[] { "Status", "CurrentWear" })
                .Annotation("SqlServer:Include", new[] { "ToolNumber", "Name", "Type", "DiameterMm", "Coating", "MaxWearLimit", "StorageBin", "RowVersion" });

            migrationBuilder.CreateIndex(
                name: "IX_Tools_ToolNumber",
                table: "Tools",
                column: "ToolNumber",
                unique: true);
        }
    }
}
