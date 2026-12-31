using ToolTrace.Api.Components;
using ToolTrace.Api.Ui;
using ToolTrace.Domain.Tools;

namespace ToolTrace.UnitTests.Ui;

/// <summary>The small rules of the pages: where sign-in may lead, what a query string means, what a toast says.</summary>
public sealed class UiHelperTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/tools")]
    [InlineData("/tools?q=a%20b&sort=-currentWear")]
    public void A_return_address_on_this_site_is_kept(string path) => Assert.Equal(path, AccountEndpoints.LocalPath(path));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("tools")]
    [InlineData("https://evil.example/")]
    [InlineData("//evil.example")]
    [InlineData("/\\evil.example")]
    [InlineData("/\t/evil.example")]
    [InlineData("/a\r\nSet-Cookie: x=1")]
    [InlineData("/ü")]
    [InlineData("/a\u007f")]
    public void Any_other_return_address_leads_to_the_dashboard(string? path) =>
        Assert.Equal("/", AccountEndpoints.LocalPath(path));

    [Theory]
    [InlineData(null, 1)]
    [InlineData("3", 3)]
    [InlineData("0", 1)]
    [InlineData("-2", 1)]
    [InlineData("two", 1)]
    [InlineData("99999999999", 1)]
    public void A_page_number_that_makes_no_sense_is_page_one(string? value, int page) =>
        Assert.Equal(page, QueryValues.Page(value));

    [Theory]
    [InlineData("7", 7)]
    [InlineData("0", null)]
    [InlineData("-7", null)]
    [InlineData("seven", null)]
    [InlineData("99999999999", null)]
    [InlineData(null, null)]
    public void An_id_that_cannot_be_one_is_no_id(string? value, int? id) => Assert.Equal(id, QueryValues.Id(value));

    [Theory]
    [InlineData("worn", ToolStatus.Worn)]
    [InlineData("InUse", ToolStatus.InUse)]
    [InlineData("broken", null)]
    [InlineData("42", null)]
    [InlineData(null, null)]
    public void A_filter_value_that_is_not_a_choice_is_no_filter(string? value, ToolStatus? status) =>
        Assert.Equal(status, QueryValues.Choice<ToolStatus>(value));

    [Fact]
    public void A_date_is_read_in_one_format_only()
    {
        Assert.Equal(new DateOnly(2026, 3, 1), QueryValues.Date("2026-03-01"));
        Assert.Null(QueryValues.Date("01.03.2026"));
        Assert.Null(QueryValues.Date("2026-02-30"));
        Assert.Equal("2026-03-01", QueryValues.Format(new DateOnly(2026, 3, 1)));
    }

    [Fact]
    public void A_diameter_is_written_as_short_as_possible_and_a_missing_one_not_at_all()
    {
        Assert.Equal(["8", "6.8", "9.525", ""], new decimal?[] { 8.000m, 6.800m, 9.525m, null }.Select(Labels.Diameter));
    }

    [Theory]
    [InlineData(new int[0], "")]
    [InlineData(new[] { 7 }, "7")]
    [InlineData(new[] { 2, 3, 4, 5, 9, 11, 12 }, "2–5, 9, 11–12")]
    [InlineData(new[] { 1, 3, 5, 7, 8, 20 }, "1, 3, 5 and 3 more")]
    public void Row_numbers_are_written_in_ranges(int[] rows, string expected) =>
        Assert.Equal(expected, Labels.Ranges(rows, most: 3));

    [Fact]
    public void A_toast_reports_the_refusal_or_the_success()
    {
        ToastService service = new();
        List<Toast> shown = [];
        service.Shown += shown.Add;

        Assert.True(service.Report(new UiResult<string>("done", null), "Saved."));
        Assert.False(service.Report(new UiResult<string>(null, "Not allowed."), "Saved."));

        // Null and false are how a handler says there is no such record.
        Assert.False(service.Report(new UiResult<string?>(null, null), "Saved."));
        Assert.False(service.Report(new UiResult<bool>(false, null), "Saved."));

        Assert.Equal(
            [new("Saved.", false), new("Not allowed.", true), new(ToastService.Gone, true), new(ToastService.Gone, true)],
            shown);
    }
}
