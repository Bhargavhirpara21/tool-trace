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

    private readonly Func<IOrderedQueryable<T>, IOrderedQueryable<T>> _tieBreaker;

    /// <param name="defaultSort">The column used when the request names none; must be added with <see cref="Add"/>.</param>
    /// <param name="tieBreaker">A unique key (normally the primary key) appended to every ordering.</param>
    public SortMap(string defaultSort, Expression<Func<T, int>> tieBreaker)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(defaultSort);
        ArgumentNullException.ThrowIfNull(tieBreaker);
        DefaultSort = defaultSort;
        _tieBreaker = ordered => ordered.ThenBy(tieBreaker);
    }

    /// <summary>The column used when the request names none.</summary>
    public string DefaultSort { get; }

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
        (string column, bool descending) = string.IsNullOrWhiteSpace(sort) ? (DefaultSort, false) : Parse(sort);

        if (!_columns.TryGetValue(column, out Func<IQueryable<T>, bool, IOrderedQueryable<T>>? orderBy))
        {
            throw new ArgumentException($"'{column}' is not a sortable column.", nameof(sort));
        }

        return _tieBreaker(orderBy(query, descending));
    }

    private static (string Column, bool Descending) Parse(string sort)
    {
        string trimmed = sort.Trim();
        return trimmed.StartsWith(DescendingPrefix)
            ? (trimmed[1..], true)
            : (trimmed, false);
    }
}
