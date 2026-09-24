using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ToolTrace.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UserForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Deliberate addition (not generated): ADD CONSTRAINT validates existing rows, and a database seeded
            // before WP1.3 already references the well-known user ids. Insert those users first, as password-less
            // placeholders, so this migration succeeds on a fresh AND on an already-seeded database. The 'system'
            // actor always exists; a demo persona only when existing rows reference it. The startup seeder later
            // completes the personas (password, role). Literal values on purpose: a migration is a frozen snapshot.
            InsertUserIfMissing(migrationBuilder, "system", "system", "system@tooltrace.invalid",
                lockedForever: true, onlyIfReferenced: false);
            InsertUserIfMissing(migrationBuilder, "8d0f3c1e-6a1b-4c52-9e3a-000000000001", "admin@tooltrace.demo",
                "admin@tooltrace.demo", lockedForever: false, onlyIfReferenced: true);
            InsertUserIfMissing(migrationBuilder, "8d0f3c1e-6a1b-4c52-9e3a-000000000002", "supervisor@tooltrace.demo",
                "supervisor@tooltrace.demo", lockedForever: false, onlyIfReferenced: true);
            InsertUserIfMissing(migrationBuilder, "8d0f3c1e-6a1b-4c52-9e3a-000000000003", "operator@tooltrace.demo",
                "operator@tooltrace.demo", lockedForever: false, onlyIfReferenced: true);

            migrationBuilder.CreateIndex(
                name: "IX_ToolAssignments_AssignedByUserId",
                table: "ToolAssignments",
                column: "AssignedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_InspectionRecords_MeasuredByUserId",
                table: "InspectionRecords",
                column: "MeasuredByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Documents_UploadedByUserId",
                table: "Documents",
                column: "UploadedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_UserId",
                table: "AuditEntries",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_AuditEntries_AspNetUsers_UserId",
                table: "AuditEntries",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Documents_AspNetUsers_UploadedByUserId",
                table: "Documents",
                column: "UploadedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_InspectionRecords_AspNetUsers_MeasuredByUserId",
                table: "InspectionRecords",
                column: "MeasuredByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ToolAssignments_AspNetUsers_AssignedByUserId",
                table: "ToolAssignments",
                column: "AssignedByUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AuditEntries_AspNetUsers_UserId",
                table: "AuditEntries");

            migrationBuilder.DropForeignKey(
                name: "FK_Documents_AspNetUsers_UploadedByUserId",
                table: "Documents");

            migrationBuilder.DropForeignKey(
                name: "FK_InspectionRecords_AspNetUsers_MeasuredByUserId",
                table: "InspectionRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_ToolAssignments_AspNetUsers_AssignedByUserId",
                table: "ToolAssignments");

            migrationBuilder.DropIndex(
                name: "IX_ToolAssignments_AssignedByUserId",
                table: "ToolAssignments");

            migrationBuilder.DropIndex(
                name: "IX_InspectionRecords_MeasuredByUserId",
                table: "InspectionRecords");

            migrationBuilder.DropIndex(
                name: "IX_Documents_UploadedByUserId",
                table: "Documents");

            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_UserId",
                table: "AuditEntries");
        }

        private static void InsertUserIfMissing(MigrationBuilder migrationBuilder, string id, string userName,
            string email, bool lockedForever, bool onlyIfReferenced)
        {
            string referenced = onlyIfReferenced
                ? $"""
                  AND (EXISTS (SELECT 1 FROM [ToolAssignments] WHERE [AssignedByUserId] = N'{id}')
                    OR EXISTS (SELECT 1 FROM [InspectionRecords] WHERE [MeasuredByUserId] = N'{id}')
                    OR EXISTS (SELECT 1 FROM [Documents] WHERE [UploadedByUserId] = N'{id}')
                    OR EXISTS (SELECT 1 FROM [AuditEntries] WHERE [UserId] = N'{id}'))
                  """
                : string.Empty;
            string lockoutEnd = lockedForever ? "'9999-12-31T23:59:59.9999999+00:00'" : "NULL";

            // PasswordHash NULL: nobody can sign in with such a row until a password is set deliberately.
            migrationBuilder.Sql($"""
                IF NOT EXISTS (SELECT 1 FROM [AspNetUsers] WHERE [Id] = N'{id}')
                  {referenced}
                INSERT INTO [AspNetUsers] ([Id], [UserName], [NormalizedUserName], [Email], [NormalizedEmail],
                    [EmailConfirmed], [PasswordHash], [SecurityStamp], [ConcurrencyStamp], [PhoneNumber],
                    [PhoneNumberConfirmed], [TwoFactorEnabled], [LockoutEnd], [LockoutEnabled], [AccessFailedCount])
                VALUES (N'{id}', N'{userName}', N'{userName.ToUpperInvariant()}', N'{email}',
                    N'{email.ToUpperInvariant()}', 1, NULL, CONVERT(nvarchar(36), NEWID()),
                    CONVERT(nvarchar(36), NEWID()), NULL, 0, 0, {lockoutEnd}, 1, 0);
                """);
        }
    }
}
