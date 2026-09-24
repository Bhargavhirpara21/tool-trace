using FluentValidation;

namespace ToolTrace.Api.Common.Paging;

/// <summary>
/// The shared rules for <see cref="IPagedQuery"/>: page at least 1, page size at least 1 (anything above the maximum
/// is clamped, not refused), and a sort column from the endpoint's whitelist. A list validator derives from this and
/// adds its filter rules.
/// </summary>
/// <typeparam name="TQuery">The list request.</typeparam>
/// <typeparam name="TEntity">The entity being listed, whose <see cref="SortMap{T}"/> is the sort whitelist.</typeparam>
public abstract class PagedQueryValidator<TQuery, TEntity> : AbstractValidator<TQuery>
    where TQuery : IPagedQuery
{
    protected PagedQueryValidator(SortMap<TEntity> sorts)
    {
        ArgumentNullException.ThrowIfNull(sorts);
        string allowed = string.Join(", ", sorts.Columns);

        RuleFor(query => query.Page)
            .InclusiveBetween(1, Paging.MaxPage)
            .When(query => query.Page is not null);

        RuleFor(query => query.PageSize)
            .GreaterThanOrEqualTo(1)
            .When(query => query.PageSize is not null);

        // The rejected value is deliberately not echoed back: it is attacker-controlled text.
        RuleFor(query => query.Sort)
            .Must(sorts.IsValid)
            .WithMessage($"Sort must be one of: {allowed} (prefix with '{SortMap<TEntity>.DescendingPrefix}' for descending order).");
    }
}
