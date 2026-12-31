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

    private readonly Func<IOrderedQueryable<T>, bool, IOrderedQueryable<T>> _thenByTieBreaker;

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
        : this(defaultSort, ThenByKey(tieBreaker), defaultDescending, tieBreakerFollowsDirection)
    {
    }

    /// <summary>The same, for an entity whose unique key is a <see cref="long"/> (the audit trail).</summary>
    /// <param name="defaultSort">The column used when the request names none; must be added with <see cref="Add"/>.</param>
    /// <param name="tieBreaker">A unique key appended to every ordering.</param>
    /// <param name="defaultDescending">Whether the default column is sorted descending.</param>
    /// <param name="tieBreakerFollowsDirection">Whether the tie-breaker takes the direction of the requested column.</param>
    public SortMap(
        string defaultSort,
        Expression<Func<T, long>> tieBreaker,
        bool defaultDescending = false,
        bool tieBreakerFollowsDirection = false)
        : this(defaultSort, ThenByKey(tieBreaker), defaultDescending, tieBreakerFollowsDirection)
    {
    }

    /// <summary>The same, for an entity whose unique key is text (accounts).</summary>
    /// <param name="defaultSort">The column used when the request names none; must be added with <see cref="Add"/>.</param>
    /// <param name="tieBreaker">A unique key appended to every ordering.</param>
    public SortMap(string defaultSort, Expression<Func<T, string>> tieBreaker)
        : this(defaultSort, ThenByKey(tieBreaker), defaultDescending: false, tieBreakerFollowsDirection: false)
    {
    }

    private SortMap(
        string defaultSort,
        Func<IOrderedQueryable<T>, bool, IOrderedQueryable<T>> thenByTieBreaker,
        bool defaultDescending,
        bool tieBreakerFollowsDirection)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultSort);
        DefaultSort = defaultSort;
        DefaultDescending = defaultDescending;
        _thenByTieBreaker = thenByTieBreaker;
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

        return _thenByTieBreaker(orderBy(query, descending), descending && _tieBreakerFollowsDirection);
    }

    private static Func<IOrderedQueryable<T>, bool, IOrderedQueryable<T>> ThenByKey<TKey>(Expression<Func<T, TKey>> key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return (ordered, descending) => descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key);
    }

    private static (string Column, bool Descending) Parse(string sort)
    {
        string trimmed = sort.Trim();
        return trimmed.StartsWith(DescendingPrefix)
            ? (trimmed[1..], true)
            : (trimmed, false);
    }
}
