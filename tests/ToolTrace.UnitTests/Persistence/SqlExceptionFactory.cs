using System.Reflection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ToolTrace.UnitTests.Persistence;

/// <summary>
/// Builds the <see cref="SqlException"/> SQL Server would raise, without a server. SqlClient exposes no public
/// constructor for it, so the internal <c>SqlError</c>, <c>SqlErrorCollection</c> and <c>SqlException.CreateException</c>
/// are reached through reflection. Should a SqlClient upgrade rename them, these helpers fail loudly, not silently.
/// </summary>
public static class SqlExceptionFactory
{
    private const BindingFlags NonPublicInstance = BindingFlags.NonPublic | BindingFlags.Instance;

    /// <summary>The message SQL Server writes for error 2601, which names the index that refused the row.</summary>
    public static string UniqueIndexMessage(string table, string indexName) =>
        $"Cannot insert duplicate key row in object 'dbo.{table}' with unique index '{indexName}'. " +
        "The duplicate key value is (42).";

    /// <summary>A save that failed because SQL Server raised error <paramref name="number"/> with this message.</summary>
    public static DbUpdateException DbUpdateException(int number, string message) =>
        new("An error occurred while saving the entity changes. See the inner exception for details.",
            Create(number, message));

    public static SqlException Create(int number, string message)
    {
        object error = CreateError(number, message);

        Type collectionType = typeof(SqlErrorCollection);
        object collection = Activator.CreateInstance(collectionType, nonPublic: true)
            ?? throw new InvalidOperationException("SqlErrorCollection could not be created.");
        MethodInfo add = collectionType.GetMethod("Add", NonPublicInstance, [typeof(SqlError)])
            ?? throw new InvalidOperationException("SqlErrorCollection.Add(SqlError) was not found.");
        add.Invoke(collection, [error]);

        MethodInfo createException = typeof(SqlException)
            .GetMethod("CreateException", BindingFlags.NonPublic | BindingFlags.Static, [collectionType, typeof(string)])
            ?? throw new InvalidOperationException("SqlException.CreateException(SqlErrorCollection, string) was not found.");

        return (SqlException)(createException.Invoke(null, [collection, "17.0.0"])
            ?? throw new InvalidOperationException("SqlException.CreateException returned null."));
    }

    private static object CreateError(int number, string message)
    {
        // Pick the richest internal constructor and fill its parameters by name, so an added optional parameter in a
        // later SqlClient does not break the helper.
        ConstructorInfo constructor = typeof(SqlError)
            .GetConstructors(NonPublicInstance)
            .OrderByDescending(c => c.GetParameters().Length)
            .FirstOrDefault()
            ?? throw new InvalidOperationException("SqlError has no internal constructor.");

        object?[] arguments = [.. constructor.GetParameters().Select(p => ArgumentFor(p, number, message))];
        return constructor.Invoke(arguments);
    }

    private static object? ArgumentFor(ParameterInfo parameter, int number, string message) =>
        parameter.Name switch
        {
            "infoNumber" => number,
            "errorMessage" => message,
            "errorClass" => (byte)14,
            "server" => "localhost",
            "procedure" => string.Empty,
            _ when parameter.ParameterType == typeof(string) => string.Empty,
            _ when parameter.ParameterType.IsValueType => Activator.CreateInstance(parameter.ParameterType),
            _ => null,
        };
}
