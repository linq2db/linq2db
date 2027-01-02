using System;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq
{
	static class ExpressionCacheHelpers
	{
		public static bool ShouldRemoveConstantFromCache(ConstantExpression node, MappingSchema mappingSchema)
		{
			// EntityDescriptor: Handling UseTableDescriptor case.
			// IExpressionCacheKey: values that opt in to participate in the cache key via their own equality.
			if (node.Value is null or EntityDescriptor or FormattableString or RawSqlString or IExpressionCacheKey)
				return false;

			if (!mappingSchema.IsScalarType(node.Type) &&
				!mappingSchema.IsScalarType(node.Value.GetType()))
			{
				return node.Value is not Array;
			}

			return false;
		}

		/// <summary>
		/// Whether an expression evaluated on the client gives the same value every time: it consists of constants and
		/// built-in operators only. A member, a method call or an operator that a type defines may read a state that changes.
		/// </summary>
		public static bool IsFixedValue(Expression expression)
		{
			return expression.Find(static e => e is not (ConstantExpression or DefaultExpression
				or UnaryExpression { Method: null }
				or BinaryExpression { Method: null, NodeType: not ExpressionType.ArrayIndex })) == null;
		}
	}
}
