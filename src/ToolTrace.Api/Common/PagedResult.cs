namespace ToolTrace.Api.Common;

/// <summary>The one envelope every paged list endpoint returns.</summary>
/// <typeparam name="T">The item DTO.</typeparam>
/// <param name="Items">The items on this page.</param>
/// <param name="Page">The 1-based page number that was requested.</param>
/// <param name="PageSize">The maximum number of items per page.</param>
/// <param name="TotalCount">The number of items across all pages.</param>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    /// <summary>The number of pages; 0 when there are no items.</summary>
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
