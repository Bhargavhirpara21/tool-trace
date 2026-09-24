using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using ToolTrace.Domain.Assignments;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Persistence;

/// <summary>
/// FR-4.3, behaviour half: which database errors count as "the tool already has an open assignment". The error itself
/// only happens on SQL Server; here the <see cref="SqlException"/> it raises is rebuilt from its number and message, so
/// the translation is pinned without a database.
/// </summary>
public sealed class ConflictTranslationTests
{
    // Spelled out, not taken from the constant: this is the name the migrations created in the database, and the name
    // SQL Server will print. Renaming the constant alone must fail here.
    private const string ActiveToolIndex = "IX_ToolAssignments_ActiveTool";

    [Fact]
    public void The_factory_builds_the_exception_sql_server_raises()
    {
        SqlException exception = SqlExceptionFactory.Create(2601, "duplicate");

        Assert.Equal(2601, exception.Number);
        Assert.Equal("duplicate", exception.Message);
    }

    [Theory]
    [InlineData(DbUpdateExceptionExtensions.UniqueIndexViolation)]
    [InlineData(DbUpdateExceptionExtensions.UniqueConstraintViolation)]
    public void A_duplicate_open_assignment_is_recognised_by_number_and_index_name(int number)
    {
        DbUpdateException exception = SqlExceptionFactory.DbUpdateException(
            number, SqlExceptionFactory.UniqueIndexMessage("ToolAssignments", ActiveToolIndex));

        Assert.True(exception.IsActiveToolAssignmentViolation());
        Assert.True(exception.IsUniqueKeyViolation(ActiveToolIndex));
        Assert.True(exception.IsUniqueKeyViolation());
    }

    [Theory]
    [InlineData("IX_Tools_ToolNumber")]
    [InlineData("IX_Machines_Name")]
    [InlineData("IX_ToolAssignments_ActiveTool_Old")]
    [InlineData("IX_ToolAssignments")]
    public void Another_unique_index_is_a_duplicate_but_not_an_active_assignment_conflict(string otherIndex)
    {
        DbUpdateException exception = SqlExceptionFactory.DbUpdateException(
            DbUpdateExceptionExtensions.UniqueIndexViolation, SqlExceptionFactory.UniqueIndexMessage("Tools", otherIndex));

        Assert.False(exception.IsActiveToolAssignmentViolation());
        Assert.True(exception.IsUniqueKeyViolation(otherIndex));
        Assert.True(exception.IsUniqueKeyViolation());
    }

    [Theory]
    [InlineData(DbUpdateExceptionExtensions.ConstraintViolation)]
    [InlineData(1205)]
    public void The_index_name_alone_does_not_make_an_error_a_conflict(int number)
    {
        // A deadlock or a foreign-key error whose text happens to name the index is still not a duplicate.
        DbUpdateException exception = SqlExceptionFactory.DbUpdateException(
            number, $"The statement conflicted with '{ActiveToolIndex}'.");

        Assert.False(exception.IsActiveToolAssignmentViolation());
        Assert.False(exception.IsUniqueKeyViolation());
    }

    [Fact]
    public void A_failure_without_a_sql_exception_is_not_a_conflict()
    {
        DbUpdateException exception = new("save failed", new InvalidOperationException($"'{ActiveToolIndex}'"));

        Assert.False(exception.IsActiveToolAssignmentViolation());
        Assert.False(exception.IsUniqueKeyViolation());
        Assert.False(exception.IsForeignKeyViolation());
    }

    [Fact]
    public void A_foreign_key_error_is_recognised_by_its_number()
    {
        DbUpdateException exception = SqlExceptionFactory.DbUpdateException(
            DbUpdateExceptionExtensions.ConstraintViolation, "The DELETE statement conflicted with the REFERENCE constraint.");

        Assert.True(exception.IsForeignKeyViolation());
        Assert.False(exception.IsUniqueKeyViolation());
    }

    [Fact]
    public void The_matched_name_is_the_filtered_unique_index_on_open_assignments()
    {
        IIndex index = AssignmentModelTests.Model().FindEntityType(typeof(ToolAssignment))!
            .GetIndexes()
            .Single(i => i.GetDatabaseName() == ActiveToolIndex);

        Assert.True(index.IsUnique);
        Assert.Equal([nameof(ToolAssignment.ToolId)], index.Properties.Select(p => p.Name));
        Assert.Equal("[ReleasedAtUtc] IS NULL", index.GetFilter());
    }
}
