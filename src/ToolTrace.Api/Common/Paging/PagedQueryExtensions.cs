using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace ToolTrace.Api.Common.Paging;

public static class PagedQueryExtensions
{
    /// <summary>
    /// Runs a filtered query as one page plus its total: exactly two SQL statements, whatever the page size.
    /// <list type="number">
    /// <item>the page: <c>SELECT &lt;projected columns&gt; ... ORDER BY &lt;sort&gt;, Id OFFSET @p ROWS FETCH NEXT @q ROWS ONLY</c>;</item>
    /// <item>the total: <c>SELECT COUNT(*) ... WHERE &lt;same filter&gt;</c>.</item>
    /// </list>
    /// The projection is part of the page statement, so the DTO never touches a navigation property afterwards
    /// (no N+1), and only the projected columns are read.
    /// </summary>
    /// <param name="filtered">The query with every filter applied, not yet ordered.</param>
    /// <param name="request">The requested page, page size and sort (already validated).</param>
    /// <param name="sorts">The whitelist the sort column is looked up in.</param>
    /// <param name="projection">Entity to DTO, translated into the SELECT list.</param>
    /// <param name="cancellationToken">Aborts both statements.</param>
    public static async Task<PagedResult<TDto>> ToPagedResultAsync<TEntity, TDto>(
        this IQueryable<TEntity> filtered,
        IPagedQuery request,
        SortMap<TEntity> sorts,
        Expression<Func<TEntity, TDto>> projection,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(sorts);

        int page = request.EffectivePage();
        int pageSize = request.EffectivePageSize();

        List<TDto> items = await sorts.Apply(filtered, request.Sort)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(projection)
            .ToListAsync(cancellationToken);

        int totalCount = await filtered.CountAsync(cancellationToken);

        return new PagedResult<TDto>(items, page, pageSize, totalCount);
    }
}
