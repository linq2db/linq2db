using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	/// <summary>
	/// Tells whether the operators after an outer join source are certain to drop its default row, so that an inner join gives the same rows.
	/// </summary>
	/// <remarks>
	/// Follows the default row, which is the only row of the collection for an outer row without a match, through the operators.
	/// Everything that is not recognized counts as "keeps the row".
	/// </remarks>
	sealed class OuterJoinDefaultRow
	{
		readonly MappingSchema       _mappingSchema;
		readonly ParameterExpression _defaultRow;

		OuterJoinDefaultRow(MappingSchema mappingSchema, Type rowType)
		{
			_mappingSchema = mappingSchema;
			_defaultRow    = Expression.Parameter(rowType, "defaultRow");
		}

		/// <param name="mappingSchema">The mapping schema of the query.</param>
		/// <param name="rowType">The row type of a source whose default row is <see langword="null"/>.</param>
		/// <param name="operators">The operators after the source, the one next to it is first.</param>
		public static bool IsDropped(MappingSchema mappingSchema, Type rowType, IEnumerable<MethodCallExpression> operators)
		{
			return !rowType.IsValueType || rowType.IsNullableType
				? new OuterJoinDefaultRow(mappingSchema, rowType).IsDropped(operators)
				: false;
		}

		bool IsDropped(IEnumerable<MethodCallExpression> operators)
		{
			var row         = (Expression)_defaultRow;
			var isSingleRow = true;

			foreach (var call in operators)
			{
				if (call.Method.DeclaringType == typeof(LinqExtensions) && call is { Method.Name: nameof(LinqExtensions.InnerJoin), Arguments.Count: 4 })
				{
					if (GetLambda(call, 2, 2) is not { } predicate || GetLambda(call, 3, 2) is not { } selector)
						return false;

					if (IsRejectedBy(predicate.GetBody(row, predicate.Parameters[1])))
						return true;

					row         = selector.GetBody(row, selector.Parameters[1]);
					isSingleRow = false;

					continue;
				}

				if (call.Method.DeclaringType != typeof(Queryable) && call.Method.DeclaringType != typeof(Enumerable))
					return false;

				switch (call.Method.Name)
				{
					case nameof(Queryable.AsQueryable):
					case nameof(Enumerable.AsEnumerable):
					case nameof(Queryable.OrderBy):
					case nameof(Queryable.OrderByDescending):
					case nameof(Queryable.ThenBy):
					case nameof(Queryable.ThenByDescending):
					case nameof(Queryable.Distinct):
					case nameof(Queryable.Take):
						break;

					case nameof(Queryable.Skip):
						if (isSingleRow && call.Arguments[1] is ConstantExpression { Value: > 0 })
							return true;

						break;

					case nameof(Queryable.Where):
					{
						if (GetLambda(call, 1, 1) is not { } predicate)
							return false;

						if (IsRejectedBy(predicate.GetBody(row)))
							return true;

						break;
					}

					case nameof(Queryable.Select):
					{
						if (GetLambda(call, 1, 1) is not { } selector)
							return false;

						row = selector.GetBody(row);

						break;
					}

					case nameof(Queryable.SelectMany):
					{
						if (GetLambda(call, 1, 1) is not { } collection || GetLambda(call, 2, 2) is not { } selector)
							return false;

						if (IsRejectedByFilter(collection.GetBody(row)))
							return true;

						row         = selector.GetBody(row, selector.Parameters[1]);
						isSingleRow = false;

						break;
					}

					case nameof(Queryable.Join):
					{
						if (GetLambda(call, 2, 1) is not { } key)
							return false;

						// null members of a composite key match
						if (_mappingSchema.IsScalarType(key.Body.Type) && IsNull(key.GetBody(row)))
							return true;

						if (GetLambda(call, 4, 2) is not { } selector)
							return false;

						row         = selector.GetBody(row, selector.Parameters[1]);
						isSingleRow = false;

						break;
					}

					case nameof(Queryable.GroupJoin):
					{
						if (GetLambda(call, 4, 2) is not { } selector)
							return false;

						row = selector.GetBody(row, selector.Parameters[1]);

						break;
					}

					default:
						return false;
				}
			}

			return false;
		}

		static LambdaExpression? GetLambda(MethodCallExpression call, int index, int parameterCount)
			=> index < call.Arguments.Count && call.Arguments[index].Unwrap() is LambdaExpression lambda && lambda.Parameters.Count == parameterCount
				? lambda
				: null;

		/// <summary>A joined sequence that starts with filters has no rows when one of them reads the default row and rejects it.</summary>
		bool IsRejectedByFilter(Expression sequence)
		{
			while (sequence.Unwrap() is MethodCallExpression { IsBuiltInQueryable: true, Method.Name: nameof(Queryable.Where) } call && GetLambda(call, 1, 1) is { } predicate)
			{
				if (IsRejectedBy(predicate.Body))
					return true;

				sequence = call.Arguments[0];
			}

			return false;
		}

		bool IsRejectedBy(Expression predicate)
		{
			return predicate switch
			{
				BinaryExpression { NodeType: ExpressionType.AndAlso } both =>
					IsRejectedBy(both.Left) || IsRejectedBy(both.Right),

				BinaryExpression { NodeType: ExpressionType.OrElse } any =>
					IsRejectedBy(any.Left) && IsRejectedBy(any.Right),

				BinaryExpression { NodeType: ExpressionType.NotEqual } notEqual =>
					IsNull(notEqual.Left) && IsNullConstant(notEqual.Right) || IsNull(notEqual.Right) && IsNullConstant(notEqual.Left),

				// two nulls are equal, so the other side has to be a value
				BinaryExpression { NodeType: ExpressionType.Equal } equal =>
					IsNull(equal.Left) && IsNotNull(equal.Right) || IsNull(equal.Right) && IsNotNull(equal.Left),

				BinaryExpression { NodeType: ExpressionType.GreaterThan or ExpressionType.GreaterThanOrEqual or ExpressionType.LessThan or ExpressionType.LessThanOrEqual } compare =>
					IsNull(compare.Left) || IsNull(compare.Right),

				MemberExpression { Member.Name: nameof(Nullable<>.HasValue), Expression: { } value } when value.Type.IsNullableType =>
					IsNull(value),

				_ => false,
			};
		}

		/// <summary>The default row itself, or a column of it.</summary>
		bool IsNull(Expression expression)
		{
			expression = Resolve(expression);

			if (expression == _defaultRow)
				return true;

			return expression is MemberExpression { Expression: { } instance }
				&& !_defaultRow.Type.IsValueType
				&& _mappingSchema.IsScalarType(expression.Type)
				&& Resolve(instance) == _defaultRow;
		}

		static bool IsNullConstant(Expression expression)
			=> RemoveConversions(expression) is ConstantExpression { Value: null } or DefaultExpression { Type.IsNullableOrReferenceType: true };

		// Not a string: Oracle reads an empty one as null. Not a bool: a comparison with it can be rewritten to a negation.
		// Not a value of another row: that row can be the default row of another outer join.
		static bool IsNotNull(Expression expression)
		{
			expression = RemoveConversions(expression);

			return expression.Type.IsValueType
				&& !expression.Type.IsNullableType
				&& expression.Type != typeof(bool)
				&& expression.Find(static e => e is ParameterExpression or ContextRefExpression) == null;
		}

		/// <summary>Reads a member of an object that is constructed in the query from the arguments of its constructor.</summary>
		static Expression Resolve(Expression expression)
		{
			expression = RemoveConversions(expression);

			if (expression is not MemberExpression { Expression: { } instance } member)
				return expression;

			var resolved = Resolve(instance);

			switch (resolved)
			{
				case NewExpression { Members: { } members } construction:
				{
					for (var i = 0; i < members.Count; i++)
					{
						if (members[i] == member.Member)
							return Resolve(construction.Arguments[i]);
					}

					break;
				}

				case MemberInitExpression initialization:
				{
					foreach (var binding in initialization.Bindings)
					{
						if (binding is MemberAssignment assignment && assignment.Member == member.Member)
							return Resolve(assignment.Expression);
					}

					break;
				}
			}

			return expression;
		}

		// a conversion operator of the user can return a value for null
		static Expression RemoveConversions(Expression expression)
		{
			while (expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } conversion)
				expression = conversion.Operand;

			return expression;
		}
	}
}
