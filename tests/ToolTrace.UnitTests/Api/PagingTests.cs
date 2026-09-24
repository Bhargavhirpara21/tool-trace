using FluentValidation.Results;
using ToolTrace.Api.Common.Paging;

namespace ToolTrace.UnitTests.Api;

public class PagingTests
{
    private sealed record Row(int Id, string Name, int Size);

    private sealed record Query(int? Page, int? PageSize, string? Sort) : IPagedQuery;

    private sealed class QueryValidator(SortMap<Row> sorts) : PagedQueryValidator<Query, Row>(sorts);

    private static readonly SortMap<Row> Sorts = new SortMap<Row>("name", row => row.Id)
        .Add("name", row => row.Name)
        .Add("size", row => row.Size);

    private static readonly Row[] Rows = [new(1, "b", 2), new(2, "a", 2), new(3, "c", 1)];

    [Theory]
    [InlineData(null, "a,b,c")]
    [InlineData("", "a,b,c")]
    [InlineData("name", "a,b,c")]
    [InlineData("-name", "c,b,a")]
    [InlineData("NAME", "a,b,c")]
    [InlineData("size", "c,b,a")]
    [InlineData("-size", "b,a,c")]
    public void Sorts_by_the_whitelisted_column_then_by_the_tie_breaker(string? sort, string expected)
    {
        IEnumerable<string> names = Sorts.Apply(Rows.AsQueryable(), sort).Select(row => row.Name);

        Assert.Equal(expected, string.Join(',', names));
    }

    [Theory]
    [InlineData(null, "3,2,1")]
    [InlineData("-size", "3,2,1")]
    [InlineData("size", "1,2,3")]
    public void A_time_series_map_sorts_newest_first_with_a_tie_breaker_in_the_same_direction(string? sort, string expected)
    {
        // Rows 1 and 2 share a Size (a timestamp tie): Id decides, and in the same direction as the column.
        SortMap<Row> newestFirst = new SortMap<Row>("size", row => row.Id, defaultDescending: true, tieBreakerFollowsDirection: true)
            .Add("size", row => row.Size);
        Row[] rows = [new(1, "a", 5), new(2, "b", 5), new(3, "c", 9)];

        IEnumerable<int> ids = newestFirst.Apply(rows.AsQueryable(), sort).Select(row => row.Id);

        Assert.Equal(expected, string.Join(',', ids));
    }

    [Theory]
    [InlineData("; DROP TABLE Tools--")]
    [InlineData("Id")]
    [InlineData("name desc")]
    [InlineData("-")]
    [InlineData("--name")]
    public void Anything_outside_the_whitelist_is_invalid_and_never_applied(string sort)
    {
        Assert.False(Sorts.IsValid(sort));
        Assert.Throws<ArgumentException>(() => Sorts.Apply(Rows.AsQueryable(), sort));
    }

    [Theory]
    [InlineData(null, null, 1, 20)]
    [InlineData(3, 5, 3, 5)]
    [InlineData(1, 100, 1, 100)]
    [InlineData(1, 101, 1, 100)]
    [InlineData(1, 5000, 1, 100)]
    public void Page_size_defaults_to_20_and_is_clamped_at_100(int? page, int? pageSize, int expectedPage, int expectedSize)
    {
        Query query = new(page, pageSize, null);

        Assert.Equal(expectedPage, query.EffectivePage());
        Assert.Equal(expectedSize, query.EffectivePageSize());
    }

    [Theory]
    [InlineData(0, null, null, "Page")]
    [InlineData(-1, null, null, "Page")]
    [InlineData(Paging.MaxPage + 1, null, null, "Page")]
    [InlineData(null, 0, null, "PageSize")]
    [InlineData(null, -5, null, "PageSize")]
    [InlineData(null, null, "; DROP TABLE Tools--", "Sort")]
    public void Invalid_paging_is_a_validation_error(int? page, int? pageSize, string? sort, string property)
    {
        ValidationResult result = new QueryValidator(Sorts).Validate(new Query(page, pageSize, sort));

        ValidationFailure failure = Assert.Single(result.Errors);
        Assert.Equal(property, failure.PropertyName);
        Assert.DoesNotContain("DROP", failure.ErrorMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void A_large_page_size_is_valid_because_it_is_clamped()
    {
        Assert.True(new QueryValidator(Sorts).Validate(new Query(1, 5000, "-size")).IsValid);
    }
}
