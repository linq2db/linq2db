using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.Extensions;

namespace LinqToDB.Internal.SqlQuery
{
	/// <summary>
	/// The columns a row of a query holds, and those that have one value for each such row: the query makes them equal to a held
	/// column, or the row holds the key of the table they belong to.
	/// </summary>
	/// <param name="query">The query the row is selected from. Without one, a row holds what is added and nothing else.</param>
	sealed class HeldColumns(SelectQuery? query)
	{
		readonly HashSet<ISqlExpression> _added = [];
		readonly HashSet<ISqlExpression> _held  = [];

		// What the query says about its columns, whatever the row holds.
		List<(ISqlExpression Left, ISqlExpression Right)>? _equalities;
		readonly List<OuterJoin>                           _outerJoins = [];

		// Whether the row decides if a join finds a row. A join asks it of the joins it reads, so without the answers a chain of
		// joins is walked once for each way through it.
		readonly Dictionary<OuterJoin, bool> _matches = [];

		NullabilityContext?                                _nullability;

		bool _hasRightJoin;
		bool _isCompleted;

		/// <summary>
		/// Whether the query makes any of its columns equal.
		/// </summary>
		public bool HasEqualities
		{
			get
			{
				CollectEqualities();

				return _equalities!.Count > 0 || _outerJoins.Exists(static j => j.Equalities.Count > 0);
			}
		}

		/// <summary>
		/// Forgets the columns the row holds.
		/// </summary>
		public void Clear()
		{
			_added  .Clear();
			_held   .Clear();
			_matches.Clear();

			_isCompleted = false;
		}

		/// <summary>
		/// Adds a column the row holds.
		/// </summary>
		public void Add(ISqlExpression expression)
		{
			var source = GetReadSource(expression);

			_added.Add(source);
			Hold(source);

			_isCompleted = false;
		}

		bool Hold(ISqlExpression source)
		{
			if (!_held.Add(source))
				return false;

			_matches.Clear();

			return true;
		}

		/// <summary>
		/// Whether a column has one value for each row.
		/// </summary>
		public bool Contains(ISqlExpression expression)
		{
			Complete();

			return IsHeld(GetReadSource(expression));
		}

		/// <summary>
		/// Whether a column has one value for each row, and more than the key the row itself selects says so. A row that selects
		/// the key of a table and other columns of it leaves the latter out only where the key came with a join.
		/// </summary>
		public bool ContainsByCondition(ISqlExpression expression)
		{
			Complete();

			var source = GetReadSource(expression);

			return _held.Contains(source)
				|| (GetKeys(source) is { } keys && keys.All(_held.Contains) && !keys.All(_added.Contains));
		}

		/// <summary>
		/// Whether <paramref name="element"/> is a test for <c>NULL</c> that has one result for each row.
		/// </summary>
		public bool IsRowTestHeld(IQueryElement element)
		{
			Complete();

			return GetTested(element) is { } tested && IsRowTestHeld(tested);
		}

		/// <summary>
		/// Whether a column tells, by being <c>NULL</c> or not, no more than the row does.
		/// </summary>
		public bool IsRowTestHeld(ISqlExpression tested)
		{
			Complete();

			return IsRowHeld(tested);
		}

		/// <summary>
		/// Whether the row decides if a join finds a row. The joined source and the condition may then read nothing from outside but
		/// held columns.
		/// </summary>
		public bool IsMatchHeld(SqlJoinedTable join)
		{
			Complete();

			return IsJoinMatchHeld(join);
		}

		void Complete()
		{
			if (_isCompleted)
				return;

			_isCompleted = true;

			if (query == null || _held.Count == 0)
				return;

			CollectEqualities();

			bool added;

			do
			{
				added = false;

				foreach (var (left, right) in _equalities!)
				{
					if (IsHeld(left))
						added |= Hold(right);
					else if (IsHeld(right))
						added |= Hold(left);
				}

				foreach (var outerJoin in _outerJoins)
				{
					if (!outerJoin.Equalities.Exists(e => IsHeld(e.Outside) && !_held.Contains(e.Inside)) || !IsMatchHeld(outerJoin))
						continue;

					// Not the other way round: where the join finds no row, its column is NULL whatever the other one is.
					foreach (var (inside, outside) in outerJoin.Equalities)
					{
						if (IsHeld(outside))
							added |= Hold(inside);
					}
				}
			}
			while (added);
		}

		// The key of a table decides the rest of its row. Where the table is joined and no row is found, all of them are NULL.
		bool IsHeld(ISqlExpression source)
		{
			return _held.Contains(source)
				|| (GetKeys(source) is { } keys && keys.All(_held.Contains));
		}

		static IList<ISqlExpression>? GetKeys(ISqlExpression source)
		{
			// A function, an SQL text or a history of a temporal table can return rows with equal keys.
			if (source is not SqlField { Table: SqlTable { SqlTableType: SqlTableType.Table } table }
				|| table.SqlQueryExtensions?.Exists(static e => e.Scope == Sql.QueryExtensionScope.TableNameHint) == true)
			{
				return null;
			}

			return table.GetKeys(false) is { Count: > 0 } keys && keys.All(static k => k is SqlField { CanBeNull: false })
				? keys
				: null;
		}

		bool IsJoinMatchHeld(SqlJoinedTable join)
		{
			if (join.JoinType is JoinType.Inner or JoinType.CrossApply)
				return true;

			if (join.JoinType is not (JoinType.Left or JoinType.OuterApply))
				return false;

			var inside = GetInside(join);

			return !ReadsOutside(join.Condition) && !ReadsOutside(join.Table.Source);

			bool ReadsOutside(IQueryElement element)
			{
				var found   = false;
				var implied = new HashSet<IQueryElement>(Utils.ObjectReferenceEqualityComparer<IQueryElement>.Default);

				if (element is SqlSearchCondition condition)
					AddImpliedTests(condition, join, inside, implied);

				element.VisitParentFirst(e =>
				{
					if (found || implied.Contains(e))
						return false;

					if (e is SelectQuery selectQuery)
						AddImpliedTests(selectQuery.Where.SearchCondition, join, inside, implied);

					if (GetTested(e) is { } tested
						&& GetSource(GetReadSource(QueryHelper.UnwrapNullablity(tested))) is { } source
						&& !inside.Contains(source)
						&& IsRowHeld(tested))
					{
						return false;
					}

					found = IsOutside(e);

					return !found;
				});

				return found;
			}

			bool IsOutside(IQueryElement element)
			{
				return element is SqlColumn or SqlFieldBase
					&& GetSource((ISqlExpression)element) is { } source
					&& !inside.Contains(source)
					&& !IsHeld(GetReadSource((ISqlExpression)element));
			}
		}

		// A filter that makes a column of an outer row equal to a column that is never NULL holds for no missing row, nor where the
		// outer column is NULL. A test beside it of that column adds nothing, nor does one whether the row is there.
		void AddImpliedTests(SqlSearchCondition filter, SqlJoinedTable join, HashSet<ISqlTableSource> inside, HashSet<IQueryElement> implied)
		{
			foreach (var predicate in GetPredicates(filter))
			{
				if (predicate is SqlPredicate.IsNull { IsNot: true } or SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.NotEqual }
					&& GetTested(predicate) is { } tested
					&& GetReadSource(QueryHelper.UnwrapNullablity(tested)) is { } column
					&& GetSource(column) is { } source
					&& !inside.Contains(source)
					&& GetEqualities(filter).Any(e => IsRejectingNull(e.Expr1, e.Expr2) || IsRejectingNull(e.Expr2, e.Expr1)))
				{
					implied.Add(predicate);
				}

				bool IsRejectingNull(ISqlExpression outer, ISqlExpression inner)
				{
					var compared = GetReadSource(QueryHelper.UnwrapNullablity(outer));

					return (compared.Equals(column) || (column is SqlField { CanBeNull: false } && GetSource(compared) == source))
						&& IsNeverNullIn(join, inner);
				}
			}
		}

		// Whether each row the join finds has a value in the column. A right or a full join can leave any source without a row.
		bool IsNeverNullIn(SqlJoinedTable join, ISqlExpression expression)
		{
			return !_hasRightJoin
				&& GetReadSource(QueryHelper.UnwrapNullablity(expression)) is SqlField { CanBeNull: false, Table: { } source }
				&& FindOuterJoin(source)?.Join == join;
		}

		// The innermost one that a source is joined by. It stands in the list after those it is nested in.
		OuterJoin? FindOuterJoin(ISqlTableSource source) => _outerJoins.FindLast(j => j.IsInside(source));

		// The predicates that all hold where the condition does.
		static IEnumerable<ISqlPredicate> GetPredicates(SqlSearchCondition condition)
		{
			if (condition.IsOr)
				return [];

			return condition.Predicates.SelectMany(p => p is SqlSearchCondition nested ? GetPredicates(nested) : [p]);
		}

		static IEnumerable<SqlPredicate.ExprExpr> GetEqualities(SqlSearchCondition condition)
		{
			return GetPredicates(condition)
				.OfType<SqlPredicate.ExprExpr>()
				.Where(p => p.Operator == SqlPredicate.Operator.Equal);
		}

		static ISqlExpression? GetTested(IQueryElement element)
		{
			return element switch
			{
				SqlPredicate.IsNull isNull => isNull.Expr1,

				SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual, Expr2: SqlValue { Value: null } } compare
					=> compare.Expr1,

				_ => null,
			};
		}

		// Of a column that is never NULL in its table, a test for NULL asks whether the join found the row. An optional
		// association asks it of the row it starts from.
		bool IsRowHeld(ISqlExpression tested)
		{
			var column = GetReadSource(QueryHelper.UnwrapNullablity(tested));

			if (IsHeld(column))
				return true;

			if (GetSource(column) is not { } source)
				return false;

			if (column is SqlField { CanBeNull: false } && !_hasRightJoin && FindOuterJoin(source) is { } outerJoin)
				return IsMatchHeld(outerJoin);

			// The row is always there.
			_nullability ??= NullabilityContext.GetContext(query);

			return _nullability.CanBeNullSource(source) == false && !_nullability.CanBeNull(tested);
		}

		bool IsMatchHeld(OuterJoin outerJoin)
		{
			if (!_matches.TryGetValue(outerJoin, out var isHeld))
			{
				isHeld = FindMatchHeld(outerJoin);
				_matches[outerJoin] = isHeld;
			}

			return isHeld;
		}

		bool FindMatchHeld(OuterJoin outerJoin)
		{
			for (var current = outerJoin; current != null; current = current.Parent)
			{
				if (!IsJoinMatchHeld(current.Join))
					return false;

				// Where the enclosing join finds no row, this one finds none either, and the row tells so.
				if (current.Parent is { } parent && IsRejectingMissingRow(current, parent))
					return true;
			}

			return true;
		}

		// Whether a nested join finds no row where the join around it finds none: it makes a column of the latter equal to one that
		// is never NULL.
		bool IsRejectingMissingRow(OuterJoin nested, OuterJoin parent)
		{
			return GetFilters(nested.Join)
				.SelectMany(GetEqualities)
				.Any(e => IsRejecting(e.Expr1, e.Expr2) || IsRejecting(e.Expr2, e.Expr1));

			bool IsRejecting(ISqlExpression outer, ISqlExpression inner)
			{
				var column = GetReadSource(QueryHelper.UnwrapNullablity(outer));

				return !nested.IsInside(column)
					&& parent.IsInside(column)
					&& IsNeverNullIn(nested.Join, inner);
			}

			// The conditions that every row of the joined source meets.
			static IEnumerable<SqlSearchCondition> GetFilters(SqlJoinedTable join)
			{
				yield return join.Condition;

				var source = join.Table.Source;

				// An aggregate without a group returns a row for no rows.
				while (source is SelectQuery { HasSetOperators: false } selectQuery
					&& !selectQuery.Select.Columns.Exists(static c => QueryHelper.ContainsAggregationOrWindowFunction(c.Expression)))
				{
					yield return selectQuery.Where.SearchCondition;

					if (selectQuery.From.Tables is not [{ } table] || table.Joins.Exists(static j => j.JoinType is JoinType.Right or JoinType.Full or JoinType.RightApply or JoinType.FullApply))
						yield break;

					source = table.Source;
				}
			}
		}

		void CollectEqualities()
		{
			if (_equalities != null)
				return;

			_equalities = [];

			if (query != null)
				CollectEqualities(query, null);
		}

		void CollectEqualities(SelectQuery selectQuery, OuterJoin? outerJoin)
		{
			if (HasRowsOfAnotherKind(selectQuery))
				return;

			AddEqualities(selectQuery.Where.SearchCondition, outerJoin);

			foreach (var table in selectQuery.From.Tables)
				CollectEqualities(table, outerJoin);
		}

		void CollectEqualities(SqlTableSource table, OuterJoin? outerJoin)
		{
			if (table.Source is SelectQuery source)
				CollectEqualities(source, outerJoin);

			foreach (var join in table.Joins)
			{
				var joined = outerJoin;

				if (join.JoinType is not (JoinType.Inner or JoinType.CrossApply))
				{
					joined = new OuterJoin(join, GetInside(join), outerJoin);
					_outerJoins.Add(joined);
				}

				// A right or a full join returns the rows its condition does not hold for.
				if (join.JoinType is JoinType.Inner or JoinType.CrossApply or JoinType.Left or JoinType.OuterApply)
					AddEqualities(join.Condition, joined);
				else
					_hasRightJoin = true;

				CollectEqualities(join.Table, joined);
			}
		}

		void AddEqualities(SqlSearchCondition condition, OuterJoin? outerJoin)
		{
			foreach (var equal in GetEqualities(condition))
			{
				var left  = GetReadSource(QueryHelper.UnwrapNullablity(equal.Expr1));
				var right = GetReadSource(QueryHelper.UnwrapNullablity(equal.Expr2));

				if (left is not (SqlColumn or SqlFieldBase) || right is not (SqlColumn or SqlFieldBase))
					continue;

				if (!HasOneForm(left) || !HasOneForm(right))
					continue;

				var isLeftInside  = outerJoin == null || outerJoin.IsInside(left);
				var isRightInside = outerJoin == null || outerJoin.IsInside(right);

				// Where the join finds no row, both columns of the joined source are NULL, so they are equal there too.
				if (isLeftInside && isRightInside)
					_equalities!.Add((left, right));
				else if (isLeftInside)
					outerJoin!.Equalities.Add((left, right));
				else if (isRightInside)
					outerJoin!.Equalities.Add((right, left));
			}
		}

		/// <summary>
		/// Whether two values of a column that are equal for the server are one value. That depends on what is stored: a text can be
		/// equal to another in a different case, a decimal in a different scale, a date with an offset in a different zone.
		/// </summary>
		static bool HasOneForm(ISqlExpression expression)
		{
			var type = GetStoredType(expression);

			return type != null
				&& (IsWholeNumber(type)
					|| type == typeof(Guid)
					|| type == typeof(DateTime)
					|| type == typeof(TimeSpan)
#if SUPPORTS_DATEONLY
					|| type == typeof(DateOnly)
					|| type == typeof(TimeOnly)
#endif
				);
		}

		/// <summary>
		/// Whether a column stores a whole number or a boolean value. What the server computes from such columns is the same for
		/// values that are equal.
		/// </summary>
		public static bool IsStoredAsNumber(ISqlExpression expression)
		{
			return GetStoredType(expression) is { } type && IsWholeNumber(type);
		}

		// Null where the server does not compare the values as that type does.
		static Type? GetStoredType(ISqlExpression expression)
		{
			var type       = expression.SystemType;
			var descriptor = QueryHelper.GetColumnDescriptor(expression);

			if (type == null || descriptor == null)
				return type?.UnwrapNullableType();

			if (descriptor.DataType.IsTextType() || descriptor.GetDbDataType(true).DataType == DataType.DateTimeOffset)
				return null;

			if (descriptor.ValueConverter != null)
				type = descriptor.ValueConverter.ToProviderExpression.Body.Type;
			else if (type.UnwrapNullableType().IsEnum)
				type = descriptor.GetConvertedDbDataType().SystemType;

			return type.UnwrapNullableType();
		}

		static bool IsWholeNumber(Type type)
		{
			return !type.IsEnum && Type.GetTypeCode(type) is
				TypeCode.Boolean or
				TypeCode.SByte   or TypeCode.Byte   or
				TypeCode.Int16   or TypeCode.UInt16 or
				TypeCode.Int32   or TypeCode.UInt32 or
				TypeCode.Int64   or TypeCode.UInt64;
		}

		// The field of a table that a column reads, or the column where it reads none.
		static ISqlExpression GetReadSource(ISqlExpression expression)
		{
			while (expression is SqlColumn { Expression: SqlColumn or SqlFieldBase, Parent: { } parent } column && !HasRowsOfAnotherKind(parent))
				expression = column.Expression;

			return expression;
		}

		// A column of a set operation reads another field in each of its queries. One of grouping sets is NULL in the rows of the
		// sets that leave its key out.
		static bool HasRowsOfAnotherKind(SelectQuery selectQuery)
		{
			return selectQuery.HasSetOperators || selectQuery.GroupBy.GroupingType != GroupingType.Default;
		}

		static HashSet<ISqlTableSource> GetInside(SqlJoinedTable join) => [.. QueryHelper.EnumerateAccessibleSources(join.Table)];

		static ISqlTableSource? GetSource(ISqlExpression expression)
		{
			return expression switch
			{
				SqlColumn column       => column.Parent,
				SqlField field         => field.Table,
				SqlCteTableField field => field.Table,
				_                      => null,
			};
		}

		// A join that can find no row, with the equalities between a column of the joined source and one outside of it.
		sealed class OuterJoin(SqlJoinedTable join, HashSet<ISqlTableSource> inside, OuterJoin? parent)
		{
			public SqlJoinedTable Join   { get; } = join;
			public OuterJoin?     Parent { get; } = parent;

			public List<(ISqlExpression Inside, ISqlExpression Outside)> Equalities { get; } = [];

			public bool IsInside(ISqlTableSource source) => inside.Contains(source);

			public bool IsInside(ISqlExpression expression) => GetSource(expression) is { } source && IsInside(source);
		}
	}
}
