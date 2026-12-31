using FluentValidation;
using FluentValidation.Results;
using ToolTrace.Api.Common;

namespace ToolTrace.UnitTests.Validation;

/// <summary>The numbers of tools, machines and orders: what companies use passes, and each is written in one way only.</summary>
public sealed class BusinessNumberTests
{
    [Theory]
    [InlineData("EM-0007")]
    [InlineData("12345")]
    [InlineData("R216.34-10050-AC22N")]
    [InlineData("2026/0123")]
    [InlineData("BOHRER 6,8")]
    [InlineData("WZ_10")]
    [InlineData("FRÄSER-12")]
    [InlineData("12345678901234567890123456789012")]
    public void Numbers_from_real_lists_are_accepted(string number) => Assert.Empty(Validate(number).Errors);

    [Theory]
    [InlineData("em-0007")]
    [InlineData("EM--0007")]
    [InlineData("EM - 7")]
    [InlineData("-EM")]
    [InlineData("EM-")]
    [InlineData(" EM-7")]
    [InlineData("EM-7\n")]
    [InlineData("EM#7")]
    [InlineData("=EM")]
    public void A_second_way_to_write_a_number_is_refused_with_an_example(string number)
    {
        ValidationFailure failure = Assert.Single(Validate(number).Errors);

        Assert.StartsWith("'Number' must be capital letters and digits", failure.ErrorMessage, StringComparison.Ordinal);
        Assert.EndsWith("e.g. EM-0007.", failure.ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("123456789012345678901234567890123")]
    public void A_missing_or_too_long_number_is_reported_once(string? number) => Assert.Single(Validate(number).Errors);

    [Theory]
    [InlineData("  em-0007 ", "EM-0007")]
    [InlineData("bohrer   6,8", "BOHRER 6,8")]
    [InlineData("fräser\u00A012", "FRÄSER 12")]
    [InlineData(null, "")]
    public void What_somebody_typed_is_brought_into_that_form(string? typed, string number) =>
        Assert.Equal(number, BusinessNumber.Normalize(typed));

    private static ValidationResult Validate(string? number) => new Validator().Validate(new Record(number));

    private sealed record Record(string? Number);

    private sealed class Validator : AbstractValidator<Record>
    {
        public Validator() => RuleFor(record => record.Number).MustBeBusinessNumber("EM-0007");
    }
}
