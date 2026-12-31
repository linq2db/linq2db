using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;

namespace LinqToDB.Internal.Linq.Builder
{
	/// <summary>
	/// Proves that a query drops the default row of an outer join below it, so that an inner join gives the same rows.
	/// </summary>
	/// <remarks>
	/// Evaluates the conditions above the join for a row whose joined columns are all <c>NULL</c>. The row is dropped when one of them
	/// cannot be true. A condition that is not recognized can have any result, so it proves nothing.
	/// </remarks>
	sealed class OuterJoinDefaultRow
	{
		[Flags]
		enum Results
		{
			True    = 0x1,
			False   = 0x2,
			Unknown = 0x4,

			NotTrue = False | Unknown,
			Any     = True | False | Unknown,
		}

		readonly ExpressionCacheManager _parameters;
		readonly SqlProviderFlags       _providerFlags;
		readonly SelectQuery            _outerQuery;
		readonly ISqlTableSource        _joined;
		readonly List<SelectQuery>      _queries = [];

		OuterJoinDefaultRow(ExpressionBuilder builder, SelectQuery outerQuery, ISqlTableSource joined)
		{
			_parameters    = builder.ParametersContext.CacheManager;
			_providerFlags = builder.DataContext.SqlProviderFlags;
			_outerQuery    = outerQuery;
			_joined        = joined;
		}

		/// <param name="builder">The builder of the query.</param>
		/// <param name="outerQuery">The query that <paramref name="query"/> is going to be joined to.</param>
		/// <param name="query">The query that reads the joined rows, directly or through sub-queries.</param>
		/// <param name="join">The outer join that returns the default row.</param>
		public static bool IsDropped(ExpressionBuilder builder, SelectQuery outerQuery, SelectQuery query, SqlJoinedTable join)
			=> new OuterJoinDefaultRow(builder, outerQuery, join.Table.Source).IsDropped(query, join);

		bool IsDropped(SelectQuery query, SqlJoinedTable join)
		{
			while (true)
			{
				if (query.HasSetOperators || query.From.Tables is not [var table])
					return false;

				_queries.Add(query);

				if (table.Joins.Contains(join))
					break;

				if (table.Source is not SelectQuery source)
					return false;

				query = source;
			}

			return _queries.Exists(q => IsRejectedBy(q, q.Where.SearchCondition) || q.From.Tables[0].Joins.Exists(j => IsRejectedBy(q, j)))
				|| IsSkipped();
		}

		/// <summary>The default row is the only row until something else is joined.</summary>
		bool IsSkipped()
		{
			for (var i = _queries.Count - 1; i >= 0; i--)
			{
				if (_queries[i].From.Tables[0].Joins.Count > (i == _queries.Count - 1 ? 1 : 0))
					return false;

				if (_queries[i].Select.SkipValue is SqlValue { Value: > 0 })
					return true;
			}

			return false;
		}

		bool IsRejectedBy(SelectQuery query, SqlSearchCondition condition) => !Evaluate(query, condition).HasFlag(Results.True);

		bool IsRejectedBy(SelectQuery query, SqlJoinedTable join)
		{
			if (join.JoinType is not (JoinType.Inner or JoinType.CrossApply))
				return false;

			return IsRejectedBy(query, join.Condition) || IsEmpty(join.Table.Source as SelectQuery);
		}

		/// <summary>A query that reads the default row returns nothing for it. An aggregate returns a row anyway.</summary>
		bool IsEmpty(SelectQuery? source)
		{
			while (source is { HasSetOperators: false, GroupBy.IsEmpty: true, Having.IsEmpty: true, From.Tables: [var table] }
				&& !source.Select.Columns.Exists(static c => QueryHelper.ContainsAggregationOrWindowFunction(c.Expression)))
			{
				if (IsRejectedBy(source, source.Where.SearchCondition))
					return true;

				// the other side of these joins keeps its rows when the table has none
				if (table.Joins.Exists(static j => j.JoinType is JoinType.Right or JoinType.Full or JoinType.RightApply or JoinType.FullApply))
					return false;

				source = table.Source as SelectQuery;
			}

			return false;
		}

		Results Evaluate(SelectQuery query, ISqlPredicate predicate)
		{
			switch (predicate)
			{
				case SqlSearchCondition condition:
				{
					// AND of nothing is true
					if (condition.Predicates.Count == 0)
						return Results.True;

					var result = Evaluate(query, condition.Predicates[0]);

					for (var i = 1; i < condition.Predicates.Count; i++)
						result = Combine(result, Evaluate(query, condition.Predicates[i]), condition.IsOr);

					return result;
				}

				case SqlPredicate.Not not:
					return Negate(Evaluate(query, not.Predicate));

				case SqlPredicate.IsTrue { WithNull: not true, Expr1: SqlSearchCondition nested } isTrue:
					return isTrue.IsNot ? Negate(Evaluate(query, nested)) : Evaluate(query, nested);

				case SqlPredicate.IsNull isNull when IsNullForDefaultRow(isNull.Expr1):
					return isNull.IsNot ? Results.False : Results.True;

				case SqlPredicate.Expr { ElementType: QueryElementType.ExprPredicate } flag when IsNullForDefaultRow(flag.Expr1):
					return Results.Unknown;

				// a converter can write true as null
				case SqlPredicate.IsTrue { WithNull: not true } isTrue
					when IsNullForDefaultRow(isTrue.Expr1) && QueryHelper.UnwrapNullablity(isTrue.IsNot ? isTrue.FalseValue : isTrue.TrueValue) is SqlValue { Value: not (null or "") }:
					return Results.NotTrue;

				// a comparison with null becomes a null check, or stays as it is
				case SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual } nullCheck
					when IsNullForDefaultRow(nullCheck.Expr1) && IsNullValue(nullCheck.Expr2) || IsNullForDefaultRow(nullCheck.Expr2) && IsNullValue(nullCheck.Expr1):
					return Results.Unknown | (nullCheck.Operator == SqlPredicate.Operator.Equal ? Results.True : Results.False);

				case SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal } equal
					when IsNullForDefaultRow(equal.Expr1) && IsNotNull(query, equal.Expr2, equal) || IsNullForDefaultRow(equal.Expr2) && IsNotNull(query, equal.Expr1, equal):
					return Results.NotTrue;

				// with UnknownAsValue == true a null check is added that accepts the row
				case SqlPredicate.ExprExpr
					{
						Operator: SqlPredicate.Operator.Greater or SqlPredicate.Operator.GreaterOrEqual or SqlPredicate.Operator.Less or SqlPredicate.Operator.LessOrEqual,
						UnknownAsValue: not true,
					} compare
					when IsNullForDefaultRow(compare.Expr1) && IsNotNull(query, compare.Expr2, compare) || IsNullForDefaultRow(compare.Expr2) && IsNotNull(query, compare.Expr1, compare):
					return Results.NotTrue;

				// a null string is less than any other
				case SqlPredicate.ExprExpr
					{
						Operator: SqlPredicate.Operator.Equal or SqlPredicate.Operator.Greater or SqlPredicate.Operator.GreaterOrEqual,
						Expr2: SqlValue { Value: 0 },
					} stringCompare
					when QueryHelper.UnwrapNullablity(stringCompare.Expr1) is SqlCompareToExpression compareTo && IsNullForDefaultRow(compareTo.Expression1) && IsNotNullValue(compareTo.Expression2):
					return Results.NotTrue;

				case SqlPredicate.Like like when IsNullForDefaultRow(like.Expr1):
					return Results.Unknown;

				case SqlPredicate.Between between when IsNullForDefaultRow(between.Expr1):
					return Results.Unknown;

				case SqlPredicate.Exists exists when IsEmpty(exists.SubQuery):
					return exists.IsNot ? Results.True : Results.False;

				// a pattern that is null in some execution is replaced with true
				case SqlPredicate.SearchString { IsNot: false } search when IsNullForDefaultRow(search.Expr1) && IsNotNullValue(search.Expr2):
					return Results.NotTrue;

				case SqlPredicate.InList { IsNot: false, WithNull: not true } inList when IsNullForDefaultRow(inList.Expr1) && inList.Values.TrueForAll(v => IsNotNullValue(v) || IsNotNullParameter(v, isList: true)):
					return Results.NotTrue;

				default:
					return Results.Any;
			}
		}

		static Results Negate(Results results)
		{
			return (results & Results.Unknown)
				| (results.HasFlag(Results.True)  ? Results.False : 0)
				| (results.HasFlag(Results.False) ? Results.True  : 0);
		}

		static Results Combine(Results left, Results right, bool isOr)
		{
			if (isOr)
				return Negate(Combine(Negate(left), Negate(right), isOr: false));

			var result = (left | right) & Results.False;

			if (left.HasFlag(Results.True) && right.HasFlag(Results.True))
				result |= Results.True;

			if ((left | right).HasFlag(Results.Unknown) && (left & (Results.True | Results.Unknown)) != 0 && (right & (Results.True | Results.Unknown)) != 0)
				result |= Results.Unknown;

			return result;
		}

		/// <summary>The expression reads the joined table and is <c>NULL</c> when all columns of that table are.</summary>
		bool IsNullForDefaultRow(ISqlExpression expression)
		{
			expression = ReadFromJoin(expression);

			return !IsNullValue(expression)
				&& expression.Find(static e => ReplacesNull(e)) == null
				&& SelectQueryOptimizerVisitor.IsNullPropagating(expression, [_joined], _providerFlags);

			// a null check of an asserted value is removed, and TryConvertOrDefault is declared as null for a null value
			static bool ReplacesNull(IQueryElement element)
				=> element is SqlNullabilityExpression { CanBeNull: false } or SqlFunction { Name: PseudoFunctions.TRY_CONVERT_OR_DEFAULT };
		}

		/// <summary>Replaces the columns of the queries above the join with their expressions.</summary>
		ISqlExpression ReadFromJoin(ISqlExpression expression)
		{
			return expression.Convert(
				this,
				static (visitor, e) => e is SqlColumn { Parent: { } parent } column && visitor.Context._queries.Contains(parent)
					? visitor.Context.ReadFromJoin(column.Expression)
					: e);
		}

		/// <summary>The other side of a comparison is certain not to turn the comparison into a null check.</summary>
		bool IsNotNull(SelectQuery query, ISqlExpression value, SqlPredicate.ExprExpr comparison)
		{
			// an ordering comparison with a null parameter is never true
			if (IsNotNullValue(value) || IsNotNullParameter(value, isList: false, canBeNull: comparison.Operator != SqlPredicate.Operator.Equal))
				return true;

			// a column can be null too, unless the comparison ignores nulls, as in a join
			return IsTableColumn(value)
				&& (comparison.UnknownAsValue == null || IsNotNullColumnOf(query, value) || IsNotNullColumnOf(_outerQuery, value));
		}

		/// <summary>The nullability is known only for a source of the query: a row of another one can be missing.</summary>
		static bool IsNotNullColumnOf(SelectQuery query, ISqlExpression expression)
		{
			var source = QueryHelper.UnwrapNullablity(expression) switch
			{
				SqlField field   => field.Table,
				SqlColumn column => column.Parent,
				_                => null,
			};

			return source != null
				&& !ReferenceEquals(source, query)
				&& QueryHelper.EnumerateAccessibleSources(query).Contains(source, QueryElement.ReferenceComparer)
				&& !expression.CanBeNullable(NullabilityContext.GetContext(query));
		}

		static bool IsTableColumn(ISqlExpression expression)
		{
			expression = QueryHelper.UnwrapNullablity(expression);

			return expression is SqlField || expression is SqlColumn { Parent.HasSetOperators: false } column && IsTableColumn(column.Expression);
		}

		static bool IsNullValue(ISqlExpression expression) => QueryHelper.UnwrapNullablity(expression) is SqlValue { Value: null };

		/// <summary>A value, or a function of such values. Oracle reads an empty string as null.</summary>
		static bool IsNotNullValue(ISqlExpression expression)
		{
			return QueryHelper.UnwrapNullablity(expression) switch
			{
				SqlValue { Value: { } value }           => value is string { Length: > 0 } || IsNotNullType(value.GetType()),
				SqlFunction { IsAggregate: false } func => !func.CanBeNullable(NullabilityContext.NonQuery) && Array.TrueForAll(func.Parameters, IsNotNullValue),
				SqlConcatExpression concat              => Array.TrueForAll(concat.Expressions, IsNotNullValue),
				_                                       => false,
			};
		}

		/// <summary>
		/// The types whose values are always written as a value. Not an enum, which can be mapped to null, not a structure, which can have a
		/// null value of its own, and not a boolean, because a comparison with it can be rewritten to a negation.
		/// </summary>
		static bool IsNotNullType(Type? type)
		{
			return type is { IsEnum: false }
				&& (Type.GetTypeCode(type) is not (TypeCode.Empty or TypeCode.Object or TypeCode.DBNull or TypeCode.Boolean or TypeCode.String)
					|| type == typeof(Guid) || type == typeof(DateTimeOffset) || type == typeof(TimeSpan));
		}

		/// <summary>The parameter has a value in each execution: its client value is not nullable, and no conversion replaces it.</summary>
		bool IsNotNullParameter(ISqlExpression expression, bool isList, bool canBeNull = false)
		{
			if (QueryHelper.UnwrapNullablity(expression) is not SqlParameter { AccessorId: { } id } || _parameters.FindParameterEntry(id) is not { ClientToProviderConverter: null, ItemAccessor: null } entry)
				return false;

			var getter = entry.ClientValueGetter;

			while (getter is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null } conversion && getter.Type.IsNullableOrReferenceType)
				getter = conversion.Operand;

			return IsNotNullType(isList ? getter.Type.GetItemType() : canBeNull ? getter.Type.UnwrapNullableType() : getter.Type);
		}
	}
}
