// ABOUTME: Defines immutable expression-based query specifications owned by the Application layer.
// ABOUTME: Exposes filters, ordering, and paging without leaking IQueryable or persistence implementation details.

using System.Linq.Expressions;
using Event.ControlPlane.Application.Common;

namespace Event.ControlPlane.Application.Specifications;

public sealed record QueryOrder<T>(Expression<Func<T, object?>> KeySelector, bool Descending = false);

public interface IQuerySpecification<T>
{
    Expression<Func<T, bool>>? Criteria { get; }
    IReadOnlyList<QueryOrder<T>> Order { get; }
    PageRequest? Page { get; }
}

public sealed record QuerySpecification<T> : IQuerySpecification<T>
{
    public QuerySpecification(
        Expression<Func<T, bool>>? criteria = null,
        IReadOnlyList<QueryOrder<T>>? order = null,
        PageRequest? page = null)
    {
        Criteria = criteria;
        Order = order is null ? Array.Empty<QueryOrder<T>>() : [.. order];
        Page = page;
    }

    public Expression<Func<T, bool>>? Criteria { get; }
    public IReadOnlyList<QueryOrder<T>> Order { get; }
    public PageRequest? Page { get; }
}
