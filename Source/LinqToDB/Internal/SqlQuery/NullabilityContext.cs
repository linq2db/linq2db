using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery.Visitors;

namespace LinqToDB.Internal.SqlQuery
{
	/// <summary>
	/// Provides information about expression nullability in current (sub)query context based on nullability annotations on expressions and outer joins.
	/// </summary>
	public sealed class NullabilityContext
	{
		/// <summary>
		/// Creates context for non-select queries or places where we don't know select query.
		/// Always returns a new instance to avoid shared mutable state across threads.
		/// </summary>
		public static NullabilityContext NonQuery => new([], null, null, null);

		/// <summary>
		/// Creates nullability context for provided query or empty context if query is <see langword="null"/>.
		/// </summary>
		public static NullabilityContext GetContext(SelectQuery? selectQuery) =>
			selectQuery == null ? NonQuery : new NullabilityContext([selectQuery], null, null, null);

		// columns on the current walk path; a set-operator column maps to the branch column being walked, otherwise null
		Dictionary<SqlColumn, SqlColumn?>? _visitedColumns;

		/// <summary>
		/// Creates nullability context for provided query.
		/// </summary>
		public NullabilityContext(SelectQuery inQuery) : this([inQuery], null, null, null)
		{
		}

		NullabilityContext(SelectQuery[] queries, NullabilityCache? nullabilityCache, ISqlTableSource? joinSource, SqlQueryVisitor.IVisitorTransformationInfo? transformationInfo, Func<NullabilityContext, SqlSearchCondition, bool>? isUnknown = null)
		{
			Queries             = queries;
			_nullabilityCache   = nullabilityCache;
			_transformationInfo = transformationInfo;
			_isUnknown          = isUnknown;
			JoinSource          = joinSource;
		}

		public NullabilityContext WithTransformationInfo(SqlQueryVisitor.IVisitorTransformationInfo? transformationInfo)
		{
			if (ReferenceEquals(transformationInfo, _transformationInfo))
				return this;

			return new NullabilityContext(Queries, _nullabilityCache, JoinSource, transformationInfo, _isUnknown);
		}

		public NullabilityContext WithJoinSource(ISqlTableSource? joinSource)
		{
			if (ReferenceEquals(JoinSource, joinSource))
				return this;

			return new NullabilityContext(Queries, _nullabilityCache, joinSource, _transformationInfo, _isUnknown);
		}

		public NullabilityContext WithQuery(SelectQuery inQuery)
		{
			if (Queries.Contains(inQuery))
				return this;

			return new NullabilityContext([..Queries, inQuery], _nullabilityCache, JoinSource, _transformationInfo, _isUnknown);
		}

		public NullabilityContext(NullabilityContext parentContext, Dictionary<ISqlExpression, bool> nullabilityOverrides)
		{
			_parentContext        = parentContext;
			_nullabilityOverrides = nullabilityOverrides;
			_isUnknown            = parentContext._isUnknown;
			Queries               = parentContext.Queries;
		}

		/// <summary>
		/// Creates a context where a condition used as a value is nullable when <paramref name="isUnknown"/> says so.
		/// Without it such a condition is never nullable, and neither is a column or an expression that returns it.
		/// </summary>
		internal NullabilityContext WithUnknownConditions(Func<NullabilityContext, SqlSearchCondition, bool> isUnknown)
		{
			return _parentContext != null
				? new NullabilityContext(_parentContext.WithUnknownConditions(isUnknown), _nullabilityOverrides!)
				: new NullabilityContext(Queries, _nullabilityCache, JoinSource, _transformationInfo, isUnknown);
		}

		internal bool IsUnknown(SqlSearchCondition condition)
		{
			if (_isUnknown == null || _knownConditions?.Contains(condition) == true)
				return false;

			// columns are read by the root context, see CanBeNull
			var root = this;
			while (root._parentContext != null)
				root = root._parentContext;

			var insideCondition   = root._insideCondition;
			root._insideCondition = true;
			var unknown           = _isUnknown(this, condition);
			root._insideCondition = insideCondition;

			if (unknown)
				return true;

			// Selected conditions that read each other more than once would be walked again on every read. An answer given inside
			// a set operator can come from the cycle guard, and one given under overrides holds only there: neither is kept.
			if (_parentContext == null && _visitedColumns?.Keys.Any(static c => c.Parent?.HasSetOperators == true) != true)
				(_knownConditions ??= new(Utils.ObjectReferenceEqualityComparer<SqlSearchCondition>.Default)).Add(condition);

			return false;
		}

		/// <summary>
		/// Current context query.
		/// </summary>
		public SelectQuery[]     Queries     { get; }

		/// <summary>
		/// Current Join table source. Used for excluding source from nullable sources check
		/// </summary>
		public ISqlTableSource? JoinSource { get; }

		[MemberNotNullWhen(false, nameof(Queries))]
		public bool             IsEmpty     => Queries == null;

		NullabilityCache?                                    _nullabilityCache;
		readonly SqlQueryVisitor.IVisitorTransformationInfo? _transformationInfo;

		// null: a condition used as a value is not nullable
		readonly Func<NullabilityContext, SqlSearchCondition, bool>? _isUnknown;
		HashSet<SqlSearchCondition>?                                 _knownConditions;
		bool                                                         _insideCondition;

		public bool? CanBeNullSource(ISqlTableSource source)
		{
			return CanBeNullSource(source, alwaysMatchingIsInner: false);
		}

		bool? CanBeNullSource(ISqlTableSource source, bool alwaysMatchingIsInner)
		{
			if (ReferenceEquals(JoinSource, source))
				return null;

			for (var index = Queries.Length - 1; index >= 0; index--)
			{
				var q     = Queries[index];
				var local = CanBeNullInternal(q, source, alwaysMatchingIsInner);
				if (local != null)
					return local;
			}

			return null;
		}

		readonly NullabilityContext?               _parentContext;
		readonly Dictionary<ISqlExpression, bool>? _nullabilityOverrides;

		bool? CanBeNullInternal(SelectQuery? query, ISqlTableSource source, bool alwaysMatchingIsInner)
		{
			// ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
			if (query == null)
			{
				return null;
			}

			_nullabilityCache ??= new();
			return _nullabilityCache.IsNullableSource(query, source, JoinSource, _transformationInfo, alwaysMatchingIsInner);
		}

		// An aggregate without GROUP BY joined with no condition - as a correlated aggregate is - always yields its row, and a count is
		// never NULL: the flag SelectQuery.CanBeNullable reads when the aggregate is a subquery.
		bool IsNeverNullAggregate(SqlColumn column)
		{
			return column.Expression is SqlExtendedFunction { CanBeNullInAggregationQuery: false }
				&& CanBeNullSource(column.Parent!, alwaysMatchingIsInner: true) == false;
		}

		// SqlExpressionConvertVisitor.WrapBooleanExpression selects such a condition as CASE WHEN ... THEN TRUE ELSE FALSE. It decides
		// that in a context without unknown conditions, and so does this. A NOT is inverted before that, which can change the decision,
		// and so can another condition that reads the column: the selected one is inlined there instead of being selected.
		bool IsSelectedAsKnown(SqlColumn column)
		{
			return _isUnknown != null
				&& !_insideCondition
				&& column.Expression is SqlSearchCondition condition
				&& !HasNot(condition)
				&& condition.CanBeUnknown(new NullabilityContext(Queries, _nullabilityCache, JoinSource, _transformationInfo), withoutUnknownErased: true);

			static bool HasNot(SqlSearchCondition condition)
			{
				return condition.Predicates.Exists(static p => p is SqlPredicate.Not || p is SqlSearchCondition nested && HasNot(nested));
			}
		}

		/// <summary>
		/// Returns wether expression could contain null values or not.
		/// </summary>
		public bool CanBeNull(ISqlExpression expression)
		{
			if (_nullabilityOverrides?.TryGetValue(expression, out var nullabilityOverride) == true)
			{
				return nullabilityOverride;
			}

			if (_parentContext != null)
			{
				return _parentContext.CanBeNull(expression);
			}

			if (expression is SqlColumn column)
			{
				// if column comes from nullable subquery - column is always nullable, unless it is a count its row always carries
				if (column.Parent != null && CanBeNullSource(column.Parent) == true)
					return !IsNeverNullAggregate(column);

				_visitedColumns ??= new(Utils.ObjectReferenceEqualityComparer<SqlColumn>.Default);

				if (_visitedColumns.TryGetValue(column, out var walkedBranch))
				{
					// to avoid circular reference in case of column referencing itself directly or through other columns.
					// A set-operator column re-entered from one of its branches - a recursive CTE - answers by that branch
					// column's type, the answer the walk gave when it cut the cycle at the branch column.
					var cut = walkedBranch ?? column;

					if (cut.SystemType?.IsNullableOrReferenceType == false)
						return false;

					return true;
				}

				// registered before the set-operator branches are walked: a recursive CTE re-enters this column from every
				// recursive branch, and re-walking all branches on each re-entry visits every ordering of them
				_visitedColumns.Add(column, null);

				try
				{
					if (column.Parent?.HasSetOperators == true)
					{
						var index = column.Parent.Select.Columns.IndexOf(column);
						if (index < 0) return true;

						foreach (var set in column.Parent.SetOperators)
						{
							// EXCEPT / INTERSECT narrow the accumulated left side and contribute no values of their
							// own, so a branch that is nullable only in itself cannot put a NULL into this column.
							if (set.Operation is not (SetOperation.Union or SetOperation.UnionAll))
								continue;

							if (index >= set.SelectQuery.Select.Columns.Count)
								return true;

							// the branch query is reachable only through SetOperators, which the source walk does not enter.
							// Without registering it the branch's own tables resolve as unreachable, so a value that is nullable
							// only through a join inside the branch is reported as not nullable to the enclosing query.
							var setNullability = WithQuery(set.SelectQuery);

							// carry the cycle guard over - WithQuery allocates a fresh context, which would otherwise start
							// with an empty visited set and lose the protection against self-referencing column chains
							if (!ReferenceEquals(setNullability, this))
							{
								setNullability._visitedColumns  = _visitedColumns;
								setNullability._insideCondition = _insideCondition;
							}

							var branchColumn = set.SelectQuery.Select.Columns[index];

							_visitedColumns[column] = branchColumn;

							if (branchColumn.CanBeNullable(setNullability))
								return true;
						}

						_visitedColumns[column] = null;
					}

					// otherwise check column expression nullability
					return !IsSelectedAsKnown(column) && CanBeNull(column.Expression);
				}
				finally
				{
					_visitedColumns.Remove(column);
				}
			}

			if (expression is SqlField field)
			{
				// field is nullable itself or otherwise check if field's source nullable

				if (field.CanBeNull || field.Table == null)
					return true;

				if (CanBeNullSource(field.Table) == true)
					return true;

				return false;
			}

			if (expression is SqlCteTableField cteTableField)
			{
				if (cteTableField.Table == null || (cteTableField.CteField?.CanBeNullable(this) ?? true))
					return true;

				if (CanBeNullSource(cteTableField.Table) == true)
					return true;

				return false;
			}

			// explicit nullability specification
			if (expression is SqlNullabilityExpression nullability)
			{
				return nullability.CanBeNull;
			}

			// allow expression to calculate it's nullability
			return expression.CanBeNullable(this);
		}

		/// <summary>
		/// Collect and cache information about nullablity of each table source in specific <see cref="SelectQuery"/>.
		/// </summary>
		sealed class NullabilityCache
		{
			Dictionary<(SelectQuery inQuery, ISqlTableSource source, ISqlTableSource? joindeSource, bool alwaysMatchingIsInner), bool?>? _nullabilityInfo;

			/// <summary>
			/// Returns nullability status of <paramref name="source"/> in specific <paramref name="inQuery"/>.
			/// </summary>
			/// <returns>
			/// <list type="bullet">
			/// <item><see langword="true"/>: <paramref name="source"/> records are nullable in <paramref name="inQuery"/>;</item>
			/// <item><see langword="false"/>: <paramref name="source"/> records are not nullable in <paramref name="inQuery"/>;</item>
			/// <item><see langword="null"/>: <paramref name="source"/> is not reachable/available in <paramref name="inQuery"/>.</item>
			/// </list>
			/// </returns>
			public bool? IsNullableSource(SelectQuery inQuery, ISqlTableSource source, ISqlTableSource? joinedTable, SqlQueryVisitor.IVisitorTransformationInfo? transformationInfo, bool alwaysMatchingIsInner)
			{
				_nullabilityInfo ??= new();

				var key = (inQuery, source, joinedTable, alwaysMatchingIsInner);

				if (_nullabilityInfo.TryGetValue((inQuery, source, joinedTable, alwaysMatchingIsInner), out var result))
				{
					return result;
				}

				result = IsNullableSourceCalculator(inQuery, source, joinedTable, alwaysMatchingIsInner);

				if (result == null && transformationInfo != null)
				{
					var oldSource  = transformationInfo.GetOriginal(source) as ISqlTableSource;
					var oldInQuery = transformationInfo.GetOriginal(inQuery) as ISqlTableSource; 

					if ((!ReferenceEquals(oldSource, source) || !ReferenceEquals(oldInQuery, inQuery)) && oldInQuery is SelectQuery oldInQuerySelect && oldSource != null)
					{
						result = IsNullableSource(oldInQuerySelect, oldSource, joinedTable, transformationInfo, alwaysMatchingIsInner);
					}
				}

				_nullabilityInfo[key] = result;

				return result;
			}

			bool? IsNullableSourceCalculator(SelectQuery inQuery, ISqlTableSource source, ISqlTableSource? joinedTable, bool alwaysMatchingIsInner)
			{
				if (inQuery == source)
					return false;

				var stack = new Stack<(ISqlTableSource tableSource, bool isNullable)>();

				stack.Push((inQuery, false));

				while (stack.Count > 0)
				{
					var (currentSource, currentNullable) = stack.Pop();

					if (currentSource == source)
					{
						return currentNullable;
					}

					if (currentSource is SelectQuery query)
					{
						foreach(var ts in query.From.Tables)
						{
							stack.Push((ts, currentNullable));
						}
					}
					else if (currentSource is SqlTableSource tableSource)
					{
						var applyNullable = currentNullable;
						for (var index = tableSource.Joins.Count - 1; index >= 0; index--)
						{
							var join = tableSource.Joins[index];

							if (join.Table.Source == joinedTable)
							{
								applyNullable = currentNullable;
							}
							else if (join.JoinType is JoinType.Right or JoinType.RightApply)
							{
								stack.Push((join.Table, applyNullable));
								applyNullable = true;
								continue;
							}
							else if (join.JoinType is JoinType.Full or JoinType.FullApply)
							{
								applyNullable = true;
							}
							else if (join.JoinType is JoinType.Left or JoinType.OuterApply && !(alwaysMatchingIsInner && AlwaysMatches(join)))
							{
								stack.Push((join.Table, true));
								continue;
							}

							stack.Push((join.Table, applyNullable));
						}

						stack.Push((tableSource.Source, applyNullable));

					}
				}

				return null;
			}

			// A join without a condition to a query that yields exactly one row - an aggregate without GROUP BY or HAVING, as
			// SelectQuery.CanBeNullable reads it - always matches, so it extends nothing with NULLs.
			static bool AlwaysMatches(SqlJoinedTable join)
			{
				return join.Condition.IsTrue
					&& join.Table.Source is SelectQuery { IsLimited: false, HasSetOperators: false, HasGroupBy: false, HasHaving: false } query
					&& QueryHelper.IsAggregationQuery(query);
			}
		}
	}
}
