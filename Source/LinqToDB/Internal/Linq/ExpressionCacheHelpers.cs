using System;
using System.Linq.Expressions;

using LinqToDB.Internal.Expressions;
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
		/// Whether a copy of the value holds all of it, so that a later change of the original can't reach the copy. The cache key
		/// and a recorded <see cref="LinqToDB.Data.DataParameter"/> match an equal value created again only for such a value.
		/// </summary>
		public static bool IsCopiedWhole(object? value)
		{
			if (value is not Array array)
				return value is null || IsPlain(value.GetType());

			return array.Rank == 1 && array.GetLowerBound(0) == 0 && IsPlain(array.GetType().GetElementType()!);

			static bool IsPlain(Type type) => type == typeof(string) || ExpressionCacheManager.HasPlainValueEquality(type);
		}

		public static bool EqualByContent(object? value1, object? value2)
		{
			return value1?.GetType() == value2?.GetType()
				&& IsCopiedWhole(value1)
				&& IsCopiedWhole(value2)
				&& ExpressionEqualityComparer.CompareValues(value1, value2)
				&& HasSameForm(value1, value2);
		}

		// Equals ignores the scale of a decimal, the sign of a zero, and the offset or kind of a date, but SQL can show them.
		static bool HasSameForm(object? value1, object? value2)
		{
			if (value1 is Array array1 && value2 is Array array2)
			{
				var type = array1.GetType().GetElementType()!;
				type     = Nullable.GetUnderlyingType(type) ?? type;

				if (type != typeof(decimal) && type != typeof(double) && type != typeof(float) && type != typeof(DateTime) && type != typeof(DateTimeOffset))
					return true;

				for (var i = 0; i < array1.Length; i++)
				{
					if (!HasSameForm(array1.GetValue(i), array2.GetValue(i)))
						return false;
				}

				return true;
			}

			return (value1, value2) switch
			{
				(decimal v1, decimal v2)               => decimal.GetBits(v1)[3] == decimal.GetBits(v2)[3],
				(double v1, double v2)                 => BitConverter.DoubleToInt64Bits(v1) == BitConverter.DoubleToInt64Bits(v2),
				(float v1, float v2)                   => BitConverter.DoubleToInt64Bits(v1) == BitConverter.DoubleToInt64Bits(v2),
				(DateTime v1, DateTime v2)             => v1.Kind == v2.Kind,
				(DateTimeOffset v1, DateTimeOffset v2) => v1.Offset == v2.Offset,
				_                                      => true,
			};
		}
	}
}
