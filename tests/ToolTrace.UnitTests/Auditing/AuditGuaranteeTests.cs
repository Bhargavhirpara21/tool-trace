using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ToolTrace.Domain.Auditing;
using ToolTrace.Domain.Tools;
using ToolTrace.Domain.Users;
using ToolTrace.Infrastructure.Identity;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Auditing;

/// <summary>
/// The audit trail's guarantees: secrets never logged (NFR-1), no row for a change that did not happen, attribution to
/// the actor or to <c>system</c>, and rows that share the caller's transaction.
/// </summary>
public sealed class AuditGuaranteeTests : IAsyncLifetime
{
    private SqliteAuditDb _db = null!;

    public async Task InitializeAsync() => _db = await SqliteAuditDb.CreateAsync();

    public async Task DisposeAsync() => await _db.DisposeAsync();

    [Fact]
    public async Task Identity_users_and_refresh_tokens_are_never_audited()
    {
        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            ApplicationUser user = new()
            {
                Id = "new-user",
                UserName = "new@tooltrace.test",
                PasswordHash = "AQAAAAIAAYagAAAAE-secret-hash",
                SecurityStamp = "stamp",
            };
            context.Users.Add(user);
            context.RefreshTokens.Add(new RefreshToken
            {
                UserId = user.Id,
                TokenHash = new byte[RefreshToken.HashLength],
                FamilyId = Guid.NewGuid(),
                CreatedAtUtc = SqliteAuditDb.Now,
                ExpiresAtUtc = SqliteAuditDb.Now.AddDays(7),
            });
            await context.SaveChangesAsync();

            user.PasswordHash = "changed";
            await context.SaveChangesAsync();
        }

        Assert.Empty(await _db.AuditRowsAsync());
    }

    [Fact]
    public async Task A_failed_save_writes_no_audit_row()
    {
        await _db.AddToolAsync("EM-0001");

        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            context.Tools.Add(SqliteAuditDb.NewTool("EM-0001"));
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
        }

        AuditEntry only = Assert.Single(await _db.AuditRowsAsync());
        Assert.Equal(AuditAction.Created, only.Action);
    }

    [Fact]
    public async Task A_retry_after_a_failed_save_audits_only_what_was_finally_written()
    {
        await _db.AddToolAsync("EM-0001");

        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            Tool duplicate = SqliteAuditDb.NewTool("EM-0001");
            context.Tools.Add(duplicate);
            await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());

            duplicate.ToolNumber = "EM-0002";
            await context.SaveChangesAsync();
        }

        List<AuditEntry> rows = await _db.AuditRowsAsync();
        Assert.Equal(2, rows.Count);
        Assert.Contains("EM-0002", rows[^1].ChangesJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Writes_outside_a_request_are_attributed_to_system()
    {
        _db.User.UserId = WellKnownUserIds.System;

        await _db.AddToolAsync();

        Assert.Equal(WellKnownUserIds.System, Assert.Single(await _db.AuditRowsAsync()).UserId);
    }

    [Fact]
    public async Task Audit_rows_roll_back_with_the_callers_transaction()
    {
        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            await using IDbContextTransaction transaction = await context.Database.BeginTransactionAsync();
            context.Tools.Add(SqliteAuditDb.NewTool("EM-0077"));
            await context.SaveChangesAsync();
            Assert.Equal(1, await context.AuditEntries.CountAsync());

            await transaction.RollbackAsync();
        }

        Assert.Empty(await _db.AuditRowsAsync());
    }

    [Fact]
    public async Task Bulk_adds_with_change_detection_off_are_still_audited()
    {
        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            context.ChangeTracker.AutoDetectChangesEnabled = false;
            context.Tools.AddRange(SqliteAuditDb.NewTool("PF-00001"), SqliteAuditDb.NewTool("PF-00002"));
            await context.SaveChangesAsync();
        }

        List<AuditEntry> rows = await _db.AuditRowsAsync();
        Assert.Equal(2, rows.Count);
        Assert.All(rows, row => Assert.Equal(AuditAction.Created, row.Action));
    }

    [Fact]
    public async Task No_audit_row_ever_contains_secret_material()
    {
        await _db.AddToolAsync();
        await using (ToolTraceDbContext context = _db.CreateContext())
        {
            context.Users.Add(new ApplicationUser { Id = "u2", UserName = "u2@tooltrace.test", PasswordHash = "PasswordHash" });
            await context.SaveChangesAsync();
        }

        Assert.All(await _db.AuditRowsAsync(), row =>
        {
            Assert.DoesNotContain("PasswordHash", row.ChangesJson, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Token", row.ChangesJson, StringComparison.OrdinalIgnoreCase);
        });
    }
}
