using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ToolTrace.Infrastructure.Persistence;

/// <summary>
/// Every <c>*Utc</c> column is <c>datetime2</c>, which stores no time zone, so SQL Server hands values back with
/// <see cref="DateTimeKind.Unspecified"/> and the API would serialise them without the trailing <c>Z</c>: a browser then
/// reads them as local time. This converter stamps values read from the database as UTC, and converts a
/// <see cref="DateTimeKind.Local"/> value to UTC before it is written. The column type does not change, so the model and
/// the migrations are unaffected.
/// </summary>
public sealed class UtcDateTimeConverter()
    : ValueConverter<DateTime, DateTime>(
        value => value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value,
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
