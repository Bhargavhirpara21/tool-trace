namespace ToolTrace.Api.Common.Paging;

/// <summary>
/// The paging and sorting part of every list request (NFR-3: no list endpoint returns an unbounded array).
/// List requests are <c>[AsParameters]</c> records that implement this and bind <c>page</c>, <c>pageSize</c> and
/// <c>sort</c> from the query string; <see cref="PagedQueryValidator{TQuery, TEntity}"/> checks them.
/// </summary>
public interface IPagedQuery
{
    /// <summary>1-based page number; null means <see cref="Paging.DefaultPage"/>.</summary>
    int? Page { get; }

    /// <summary>Requested page size; null means <see cref="Paging.DefaultPageSize"/>, larger than
    /// <see cref="Paging.MaxPageSize"/> is clamped.</summary>
    int? PageSize { get; }

    /// <summary>A whitelisted column name, optionally prefixed with <c>-</c> for descending order.</summary>
    string? Sort { get; }
}

/// <summary>The paging limits shared by every list endpoint.</summary>
public static class Paging
{
    public const int DefaultPage = 1;

    public const int DefaultPageSize = 20;

    /// <summary>The hard maximum: a larger request is served 100 items, not rejected.</summary>
    public const int MaxPageSize = 100;

    /// <summary>The highest page number accepted; it keeps the row offset far inside <see cref="int"/>.</summary>
    public const int MaxPage = 1_000_000;

    /// <summary>The page number to serve.</summary>
    public static int EffectivePage(this IPagedQuery query) => query.Page ?? DefaultPage;

    /// <summary>The page size to serve: the default when absent, clamped to <see cref="MaxPageSize"/>.</summary>
    public static int EffectivePageSize(this IPagedQuery query) =>
        Math.Min(query.PageSize ?? DefaultPageSize, MaxPageSize);
}
