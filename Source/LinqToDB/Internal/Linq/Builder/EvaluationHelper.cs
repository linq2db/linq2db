using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;

namespace LinqToDB.Internal.Linq.Builder
{
	public static class EvaluationHelper
	{
		public static object? EvaluateExpression(Expression? expression, IDataContext dataContext, object?[]? parameterValues)
		{
			if (expression == null)
				return null;

			// Shortcut for constants
			if (expression.NodeType == ExpressionType.Constant)
				return ((ConstantExpression)expression).Value;

			var expr = expression.Transform(e =>
			{
				if (e is SqlQueryRootExpression root)
				{
					if (((IConfigurationID)root.MappingSchema).ConfigurationID ==
					    ((IConfigurationID)dataContext.MappingSchema).ConfigurationID)
					{
						return Expression.Constant(dataContext, e.Type);
					}
				}
				else if (e is CompiledParameterExpression parameter && parameterValues != null)
				{
					return parameter.ReadFrom(Expression.Constant(parameterValues));
				}
				else if (e.NodeType == ExpressionType.Parameter)
				{
					if (e == ExpressionConstants.DataContextParam)
					{
						return Expression.Constant(dataContext, e.Type);
					}
				}

				return e;
			});

			return expr.EvaluateExpression();
		}
	}
}
