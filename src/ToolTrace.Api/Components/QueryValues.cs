using System.Globalization;
using ToolTrace.Api.Common.Paging;

namespace ToolTrace.Api.Components;

/// <summary>
/// Reads query-string values, which anyone can type. What does not parse counts as not given, so a bad link shows the
/// unfiltered page instead of an error.
/// </summary>
public static class QueryValues
{
    public const string DateFormat = "yyyy-MM-dd";

    public static int Page(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int page)
        && page is >= 1 and <= Paging.MaxPage
            ? page
            : 1;

    public static int? Id(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : null;

    public static string? Format(int? id) => id?.ToString(CultureInfo.InvariantCulture);

    public static TEnum? Choice<TEnum>(string? value)
        where TEnum : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out TEnum choice) && Enum.IsDefined(choice) ? choice : null;

    public static DateOnly? Date(string? value) =>
        DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date)
            ? date
            : null;

    public static string? Format(DateOnly? date) => date?.ToString(DateFormat, CultureInfo.InvariantCulture);

    public static string? Text(string? value, int maxLength)
    {
        string? text = value?.Trim();
        return string.IsNullOrEmpty(text) ? null : text[..Math.Min(text.Length, maxLength)];
    }

    public static string? Sort<T>(string? value, SortMap<T> sorts) =>
        !string.IsNullOrWhiteSpace(value) && sorts.IsValid(value) ? value : null;
}
