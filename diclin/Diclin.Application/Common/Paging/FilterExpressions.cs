using System.Linq.Expressions;

namespace Diclin.Application.Common.Paging;

/// <summary>
/// Combines filter conditions into one expression that EF Core can still translate to SQL.
/// Used by: Services when a list has several optional filters (name, phone, status...).
/// Used for: Building PagedQuery.Filter step by step: start with "all rows", add a condition per filter the client sent.
/// </summary>
/// <example>
/// Expression&lt;Func&lt;Patient, bool&gt;&gt; patientFilter = FilterExpressions.All&lt;Patient&gt;();
/// if (search.PhoneNumber is not null)
///     patientFilter = patientFilter.And(p =&gt; p.User.PhoneNumber!.Contains(search.PhoneNumber));
/// </example>
public static class FilterExpressions
{
    /// <summary>Starting filter that keeps every row.</summary>
    public static Expression<Func<TEntity, bool>> All<TEntity>() => _ => true;

    /// <summary>Both conditions must be true.</summary>
    public static Expression<Func<TEntity, bool>> And<TEntity>(
        this Expression<Func<TEntity, bool>> leftCondition,
        Expression<Func<TEntity, bool>> rightCondition)
    {
        // Use the left condition's parameter in both sides so the result is one valid lambda
        var sharedParameter = leftCondition.Parameters[0];
        var rightBody = new ParameterReplacer(rightCondition.Parameters[0], sharedParameter).Visit(rightCondition.Body);

        return Expression.Lambda<Func<TEntity, bool>>(Expression.AndAlso(leftCondition.Body, rightBody), sharedParameter);
    }

    /// <summary>Replaces one lambda parameter with another inside an expression tree.</summary>
    private sealed class ParameterReplacer(ParameterExpression oldParameter, ParameterExpression newParameter) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node)
            => node == oldParameter ? newParameter : base.VisitParameter(node);
    }
}
