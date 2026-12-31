using Microsoft.Extensions.Options;

namespace ToolTrace.Infrastructure;

/// <summary>Section <c>Company</c>: what the application has to know about the company that uses it.</summary>
public sealed class CompanyOptions
{
    public const string SectionName = "Company";

    /// <summary>
    /// The company's time zone, for example <c>Europe/Berlin</c>. The pages show times in it, and its calendar says when
    /// an order is overdue. Without it the time zone of the server counts, which in a container usually is UTC.
    /// </summary>
    public string? TimeZone { get; set; }

    /// <summary>The time zone these options name; throws when the server does not know it.</summary>
    public TimeZoneInfo FindTimeZone() =>
        string.IsNullOrWhiteSpace(TimeZone) ? TimeZoneInfo.Local : TimeZoneInfo.FindSystemTimeZoneById(TimeZone.Trim());
}

/// <summary>Stops the start with an instruction, instead of showing every time on the pages in the wrong zone.</summary>
public sealed class CompanyOptionsValidator : IValidateOptions<CompanyOptions>
{
    public ValidateOptionsResult Validate(string? name, CompanyOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return string.IsNullOrWhiteSpace(options.TimeZone) || TimeZoneInfo.TryFindSystemTimeZoneById(options.TimeZone.Trim(), out _)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"Company:TimeZone is '{options.TimeZone}', and this server knows no time zone of that name. Use a name like " +
                "Europe/Berlin, or leave the setting out to use the time zone of the server. A very small container image " +
                "may lack the time zone data; it then knows only UTC.");
    }
}
