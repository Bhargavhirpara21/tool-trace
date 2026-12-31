using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;

namespace ToolTrace.Infrastructure.Persistence;

/// <summary>The connection string of the configuration, so that it can be checked before the application starts.</summary>
public sealed class DatabaseOptions
{
    public string? ConnectionString { get; set; }
}

/// <summary>
/// Refuses a connection string that can never work. Whether the server answers is another question: it may be back in a
/// moment.
/// </summary>
public sealed class DatabaseOptionsValidator : IValidateOptions<DatabaseOptions>
{
    private const string Key = "ConnectionStrings:" + DependencyInjection.ConnectionStringName;

    public ValidateOptionsResult Validate(string? name, DatabaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
        {
            return ValidateOptionsResult.Fail(
                $"{Key} is not configured. Set the environment variable {Key.Replace(":", "__", StringComparison.Ordinal)}, or on a " +
                $"developer's machine run 'dotnet user-secrets set \"{Key}\" \"<connection string>\" --project src/ToolTrace.Api'.");
        }

        SqlConnectionStringBuilder parsed;
        try
        {
            parsed = new SqlConnectionStringBuilder(options.ConnectionString);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or OverflowException)
        {
            // Without the reason from the exception: it quotes what it could not read, which may be a part of the password.
            return ValidateOptionsResult.Fail(
                $"{Key} is not a valid connection string. Check the names in it (Server, Database, User Id, Password, " +
                "Encrypt, TrustServerCertificate), and put a value that contains a semicolon in quotation marks.");
        }

        if (string.IsNullOrWhiteSpace(parsed.DataSource))
        {
            return ValidateOptionsResult.Fail($"{Key} names no server. Add 'Server=<name>' to it.");
        }

        // SQL Server would silently take the login's default database, which usually is its own 'master'.
        return string.IsNullOrWhiteSpace(parsed.InitialCatalog) && string.IsNullOrWhiteSpace(parsed.AttachDBFilename)
            ? ValidateOptionsResult.Fail($"{Key} names no database. Add 'Database=<name>' to it.")
            : ValidateOptionsResult.Success;
    }
}
