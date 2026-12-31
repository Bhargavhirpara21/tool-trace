using Microsoft.Extensions.Options;
using ToolTrace.Infrastructure.Persistence;

namespace ToolTrace.UnitTests.Persistence;

/// <summary>A connection string that can never work stops the start; whether the server answers is not asked here.</summary>
public sealed class ConnectionStringCheckTests
{
    [Theory]
    [InlineData("Server=127.0.0.1,1433;Database=ToolTrace;User Id=sa;Password=secret;Encrypt=True;TrustServerCertificate=True")]
    [InlineData("Data Source=(localdb)\\x;Initial Catalog=ToolTrace;Integrated Security=true")]
    [InlineData("Server=a-server-that-is-down;Database=ToolTrace;User Id=sa;Password=\"semi;colon\"")]
    [InlineData("Server=(localdb)\\x;AttachDbFilename=C:\\data\\ToolTrace.mdf;Integrated Security=true")]
    public void A_complete_connection_string_passes(string connectionString) =>
        Assert.Equal(ValidateOptionsResult.Success, Check(connectionString));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void A_missing_one_is_answered_with_how_to_set_it(string? connectionString)
    {
        string message = Check(connectionString).FailureMessage!;

        Assert.StartsWith("ConnectionStrings:ToolTraceDb is not configured.", message, StringComparison.Ordinal);
        Assert.Contains("the environment variable ConnectionStrings__ToolTraceDb", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("Server=x;Databse=ToolTrace;Integrated Security=true")]
    [InlineData("Server=x;Database=ToolTrace;Integrated Security=perhaps")]
    [InlineData("Server=x;Database=ToolTrace;Encrypt=perhaps")]
    [InlineData("Server=x;Database=ToolTrace;Authentication=perhaps")]
    [InlineData("Server=x;Database=ToolTrace;Connect Timeout=soon")]
    [InlineData("Server=x;Database=ToolTrace;Connect Timeout=99999999999")]
    [InlineData("Server=x;Database=ToolTrace;Connect Timeout=-1")]
    [InlineData("Server=\"x;Database=ToolTrace")]
    public void A_mistyped_one_is_refused(string connectionString) =>
        Assert.StartsWith("ConnectionStrings:ToolTraceDb is not a valid connection string.", Check(connectionString).FailureMessage,
            StringComparison.Ordinal);

    [Fact]
    public void The_message_never_repeats_a_part_of_the_password()
    {
        // Without quotation marks the password ends at its semicolon, and the rest looks like the name of a setting.
        string message = Check("Server=x;Database=ToolTrace;User Id=sa;Password=very;secret=1").FailureMessage!;

        Assert.DoesNotContain("secret", message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("very", message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("quotation marks", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Database=ToolTrace;Integrated Security=true", "Server=<name>")]
    [InlineData("Server=x;Integrated Security=true", "Database=<name>")] // it would end up in 'master'
    public void The_server_and_the_database_have_to_be_named(string connectionString, string missing) =>
        Assert.Contains($"Add '{missing}' to it", Check(connectionString).FailureMessage, StringComparison.Ordinal);

    private static ValidateOptionsResult Check(string? connectionString) =>
        new DatabaseOptionsValidator().Validate(null, new DatabaseOptions { ConnectionString = connectionString });
}
