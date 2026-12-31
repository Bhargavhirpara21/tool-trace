using System.Text.RegularExpressions;
using FluentValidation;

namespace ToolTrace.Api.Common;

/// <summary>
/// The form of the numbers a company gives its tools, machines and orders. Wide enough for what companies already have in
/// their lists (<c>EM-0007</c>, <c>R216.34-10050</c>, <c>2026/0123</c>, <c>BOHRER 6,8</c>), and strict enough that a number
/// is written in one way only: capitals, and never two separators in a row or one at an end.
/// </summary>
public static partial class BusinessNumber
{
    public const int MaxLength = 32;

    /// <summary>What somebody typed, in the form that is stored: capitals, no space around it and none twice in a row.</summary>
    public static string Normalize(string? typed) =>
        WhiteSpace().Replace(typed ?? "", " ").Trim().ToUpperInvariant();

#nullable disable // like the rules of FluentValidation itself, so that it fits string and string? properties
    /// <summary>Required, at most <see cref="MaxLength"/> long, and of the form above. Reports the first of these that fails.</summary>
    public static IRuleBuilderOptions<T, string> MustBeBusinessNumber<T>(
        this IRuleBuilderInitial<T, string> rule, string example) =>
        rule
            .Cascade(CascadeMode.Stop)
            .NotEmpty()
            .MaximumLength(MaxLength)
            .Matches(Form())
            .WithMessage("'{PropertyName}' must be capital letters and digits, with a single - _ . , / or space between " +
                $"them, e.g. {example}.");
#nullable restore

    // \z and not $: the latter also accepts a line break at the end.
    [GeneratedRegex(@"^[\p{Lu}0-9]+(?:[-_.,/ ][\p{Lu}0-9]+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Form();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhiteSpace();
}
