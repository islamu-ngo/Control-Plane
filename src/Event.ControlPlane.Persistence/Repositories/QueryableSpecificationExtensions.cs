// ABOUTME: Applies Application query specifications to EF Core queries and returns stable pages.
// ABOUTME: Centralizes criteria, ordering, and pagination shared by focused repositories.

using Event.ControlPlane.Application.Common;
using Event.ControlPlane.Application.Specifications;
using Microsoft.EntityFrameworkCore;

namespace Event.ControlPlane.Persistence.Repositories;

internal static class QueryableSpecificationExtensions
{
    public static async Task<PaginatedResult<TEntity>> ToPageAsync<TEntity>(
        this IQueryable<TEntity> query,
        IQuerySpecification<TEntity> specification,
        CancellationToken cancellationToken)
        where TEntity : class
    {
        if (specification.Criteria is not null)
        {
            query = query.Where(specification.Criteria);
        }

        var totalCount = await query.LongCountAsync(cancellationToken);
        var ordered = ApplyOrder(query, specification.Order);
        var page = specification.Page ?? new PageRequest();
        var items = await ordered
            .Skip(page.Offset)
            .Take(page.PageSize)
            .ToListAsync(cancellationToken);

        return new PaginatedResult<TEntity>(items, page.PageNumber, page.PageSize, totalCount);
    }

    private static IOrderedQueryable<TEntity> ApplyOrder<TEntity>(
        IQueryable<TEntity> query,
        IReadOnlyList<QueryOrder<TEntity>> order)
        where TEntity : class
    {
        if (order.Count == 0)
        {
            return query.OrderBy(entity => EF.Property<Guid>(entity, "Id"));
        }

        IOrderedQueryable<TEntity>? ordered = null;
        foreach (var item in order)
        {
            ordered = ordered is null
                ? item.Descending
                    ? query.OrderByDescending(item.KeySelector)
                    : query.OrderBy(item.KeySelector)
                : item.Descending
                    ? ordered.ThenByDescending(item.KeySelector)
                    : ordered.ThenBy(item.KeySelector);
        }

        return ordered!;
    }
}
