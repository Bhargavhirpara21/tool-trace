using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ToolTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RefreshTokenFamilyLifetime : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FamilyCreatedAtUtc",
                table: "RefreshTokens",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            // Existing families began with their oldest token; without this backfill they would all count as 0001-01-01
            // and every signed-in client would be sent back to the login at once.
            migrationBuilder.Sql(
                """
                UPDATE t
                SET t.FamilyCreatedAtUtc = f.FamilyCreatedAtUtc
                FROM RefreshTokens AS t
                INNER JOIN (
                    SELECT FamilyId, MIN(CreatedAtUtc) AS FamilyCreatedAtUtc
                    FROM RefreshTokens
                    GROUP BY FamilyId
                ) AS f ON f.FamilyId = t.FamilyId;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FamilyCreatedAtUtc",
                table: "RefreshTokens");
        }
    }
}
