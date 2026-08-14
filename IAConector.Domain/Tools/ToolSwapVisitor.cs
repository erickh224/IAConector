using System.Linq.Expressions;

namespace IAConector.Domain.Tools;

public class ToolSwapVisitor : ExpressionVisitor {

    private readonly Expression _from, _to;
    public ToolSwapVisitor(Expression valFrom, Expression valTo) {
        _from = valFrom;
        _to = valTo;
    }

    public override Expression? Visit(Expression? valNode) {
        return valNode == _from ? _to : base.Visit(valNode);
    }
}

public static class ExpressionExtensions {
    public static Expression<Func<TTo, bool>> ReplaceParameter<TFrom, TTo>(this Expression<Func<TFrom, bool>> target) {
        return (Expression<Func<TTo, bool>>)new WhereReplacerVisitor<TFrom, TTo>().Visit(target);
    }

    private class WhereReplacerVisitor<TFrom, TTo> : ExpressionVisitor {
        private readonly ParameterExpression _parameter = Expression.Parameter(typeof(TTo), "c");

        protected override Expression VisitLambda<T>(Expression<T> node) {
            // replace parameter here
            return Expression.Lambda(Visit(node.Body), _parameter);
        }

        protected override Expression VisitMember(MemberExpression node) {
            // replace parameter member access with new type
            return node.Member.DeclaringType == typeof(TFrom) && node.Expression is ParameterExpression
                ? Expression.PropertyOrField(_parameter, node.Member.Name)
                : base.VisitMember(node);
        }
    }
}