using System.Linq.Expressions;

namespace ToolTrace.Api.Common.Paging;

/// <summary>
/// The whitelist of columns a list endpoint can be sorted by (NFR-1, FR-2.2). A client names a column
/// (<c>sort=name</c>, or <c>sort=-name</c> for descending); the name is only ever used as a dictionary key that selects
/// a compiled-in key selector, so no request text can reach the SQL as anything but a parameter.
/// Every ordering ends with a unique tie-breaker, because <c>OFFSET/FETCH</c> over a non-unique order gives
/// non-deterministic pages.
/// </summary>
/// <typeparam name="T">The entity being listed.</typeparam>
public sealed class SortMap<T>
{
    /// <summary>The prefix that asks for descending order, e.g. <c>-currentWear</c>.</summary>
    public const char DescendingPrefix = '-';

    private readonly Dictionary<string, Func<IQueryable<T>, bool, IOrderedQueryable<T>>> _columns =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Expression<Func<T, int>> _tieBreaker;

    private readonly bool _tieBreakerFollowsDirection;

    /// <param name="defaultSort">The column used when the request names none; must be added with <see cref="Add"/>.</param>
    /// <param name="tieBreaker">A unique key (normally the primary key) appended to every ordering.</param>
    /// <param name="defaultDescending">Whether the default column is sorted descending, e.g. newest first.</param>
    /// <param name="tieBreakerFollowsDirection">
    /// Whether the tie-breaker takes the direction of the requested column (so <c>-x</c> is the exact reverse of
    /// <c>x</c>, as a time series needs: <c>MeasuredAtUtc DESC, Id DESC</c>). Otherwise it is always ascending.
    /// </param>
    public SortMap(
        string defaultSort,
        Expression<Func<T, int>> tieBreaker,
        bool defaultDescending = false,
        bool tieBreakerFollowsDirection = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultSort);
        ArgumentNullException.ThrowIfNull(tieBreaker);
        DefaultSort = defaultSort;
        DefaultDescending = defaultDescending;
        _tieBreaker = tieBreaker;
        _tieBreakerFollowsDirection = tieBreakerFollowsDirection;
    }

    /// <summary>The column used when the request names none.</summary>
    public string DefaultSort { get; }

    /// <summary>Whether <see cref="DefaultSort"/> is applied in descending order.</summary>
    public bool DefaultDescending { get; }

    /// <summary>The accepted column names, for error messages and documentation.</summary>
    public IEnumerable<string> Columns => _columns.Keys;

    /// <summary>Adds a sortable column under its public (camelCase) name.</summary>
    public SortMap<T> Add<TKey>(string name, Expression<Func<T, TKey>> key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(key);
        _columns.Add(name, (query, descending) => descending ? query.OrderByDescending(key) : query.OrderBy(key));
        return this;
    }

    /// <summary>Whether <paramref name="sort"/> is empty (use the default) or names a whitelisted column.</summary>
    public bool IsValid(string? sort) => string.IsNullOrWhiteSpace(sort) || _columns.ContainsKey(Parse(sort).Column);

    /// <summary>Orders <paramref name="query"/> by the requested column, then by the tie-breaker.</summary>
    /// <exception cref="ArgumentException">The column is not whitelisted (the validator should have said 400).</exception>
    public IOrderedQueryable<T> Apply(IQueryable<T> query, string? sort)
    {
        (string column, bool descending) = string.IsNullOrWhiteSpace(sort) ? (DefaultSort, DefaultDescending) : Parse(sort);

        if (!_columns.TryGetValue(column, out Func<IQueryable<T>, bool, IOrderedQueryable<T>>? orderBy))
        {
            throw new ArgumentException($"'{column}' is not a sortable column.", nameof(sort));
        }

        IOrderedQueryable<T> ordered = orderBy(query, descending);
        return descending && _tieBreakerFollowsDirection
            ? ordered.ThenByDescending(_tieBreaker)
            : ordered.ThenBy(_tieBreaker);
    }

    private static (string Column, bool Descending) Parse(string sort)
    {
        string trimmed = sort.Trim();
        return trimmed.StartsWith(DescendingPrefix)
            ? (trimmed[1..], true)
            : (trimmed, false);
    }
}
