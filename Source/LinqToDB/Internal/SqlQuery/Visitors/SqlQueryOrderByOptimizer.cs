using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlProvider;

namespace LinqToDB.Internal.SqlQuery.Visitors
{
	public sealed class SqlQueryOrderByOptimizer : QueryElementVisitor
	{
		SqlProviderFlags               _providerFlags          = default!;
		SqlQueryColumnNestingCorrector _columnNestingCorrector = default!;
		SelectQuery?                   _statementQuery;
		SelectQuery?                   _tableQuery;

		public bool IsOptimized { get; private set; }

		public SqlQueryOrderByOptimizer() : base(VisitMode.Modify)
		{
		}

		public override void Cleanup()
		{
			base.Cleanup();
			IsOptimized             = false;
			_providerFlags          = default!;
			_columnNestingCorrector = default!;
			_statementQuery         = null;
			_tableQuery             = null;
		}

		public void OptimizeOrderBy(IQueryElement element, SqlProviderFlags providerFlags, SqlQueryColumnNestingCorrector columnNestingCorrector)
		{
			Cleanup();

			_providerFlags          = providerFlags;
			_columnNestingCorrector = columnNestingCorrector;

			if (element is SqlSelectStatement or SqlInsertStatement)
				_statementQuery = ((SqlStatementWithQueryBase)element).SelectQuery;

			// A derived table read by an UPDATE or a DELETE is visited as a table source, where the order would be kept.
			// Most databases reject it there, so only a limited query keeps its order.
			if (element is SqlUpdateStatement or SqlDeleteStatement && RemoveOrderOfAggregatedGroupsFromSources(((SqlStatementWithQueryBase)element).SelectQuery!))
				IsOptimized = true;

			Visit(element);
		}

		protected internal override IQueryElement VisitSqlQuery(SelectQuery selectQuery)
		{
			// The order of groups reaches the result only from a SELECT, an INSERT, a CTE or a derived table.
			// Anywhere else (a scalar sub-query, IN, UPDATE, DELETE, a MERGE source) most databases reject it.
			if (selectQuery != _statementQuery && selectQuery != _tableQuery && RemoveOrderOfAggregatedGroups(selectQuery))
				IsOptimized = true;

			Visit(selectQuery.Select);
			Visit(selectQuery.GroupBy);
			Visit(selectQuery.OrderBy);
			Visit(selectQuery.Where);
			Visit(selectQuery.Having);

			var needsNestingUpdate = false;

			if (CorrectOrderByForSelectQuery(selectQuery, null, null, [], ref needsNestingUpdate))
			{
				IsOptimized = true;
				if (needsNestingUpdate)
				{
					_columnNestingCorrector.CorrectColumnNesting(selectQuery);
				}
			}

			Visit(selectQuery.From);

			return selectQuery;
		}

		bool CorrectOrderByForSelectQuery(SelectQuery selectQuery, SelectQuery? parentSelectQuery, SqlSetOperator? setOperator, Stack<SelectQuery> doNotAcceptOrder, ref bool needsNestingUpdate)
		{
			var optimized = false;

			if (selectQuery.HasSetOperators && (setOperator == null || setOperator.SelectQuery == selectQuery))
			{
				var firstSetOperation = selectQuery.SetOperators[0];

				if (firstSetOperation.Operation != SetOperation.UnionAll || !_providerFlags.IsUnionAllOrderBySupported)
				{
					RemoveOrderBy(selectQuery, true);
				}

				foreach (var so in selectQuery.SetOperators)
				{
					if (so.Operation != SetOperation.UnionAll || !_providerFlags.IsUnionAllOrderBySupported)
					{
						RemoveOrderBy(so.SelectQuery, false);
					}
				}

				doNotAcceptOrder.Push(selectQuery);
				if (CorrectOrderByForSelectQuery(selectQuery, null, firstSetOperation, doNotAcceptOrder, ref needsNestingUpdate))
					optimized = true;
				doNotAcceptOrder.Pop();

				foreach (var so in selectQuery.SetOperators)
				{
					doNotAcceptOrder.Push(so.SelectQuery);
					if (CorrectOrderByForSelectQuery(so.SelectQuery, null, so, doNotAcceptOrder, ref needsNestingUpdate))
						optimized = true;
					doNotAcceptOrder.Pop();
				}
			}

			if (IsAggregatedGroups(selectQuery) && RemoveOrderByNonGroupedColumns(selectQuery))
				optimized = true;

			foreach (var sqlTableSource in selectQuery.From.Tables)
			{
				CorrectOrderByInSource(sqlTableSource, ref needsNestingUpdate);
			}

			if (CanRemoveOrderBy(selectQuery))
			{
				// With GROUP BY, a select list of aggregates returns one row per group, and their order matters.
				if (selectQuery.GroupBy.IsEmpty && QueryHelper.IsAggregationQuery(selectQuery, out var needsOrderBy))
				{
					if (!needsOrderBy)
						selectQuery.OrderBy.Items.Clear();
				}
				else if (parentSelectQuery != null)
				{
					if (!parentSelectQuery.HasSetOperators
						&& !doNotAcceptOrder.Contains(parentSelectQuery)
						&& !(parentSelectQuery.GroupBy.IsEmpty && QueryHelper.IsAggregationQuery(parentSelectQuery, out var parentNeedsOrderBy) && parentNeedsOrderBy)
						)
					{
						for (var i = 0; i < selectQuery.OrderBy.Items.Count; i++)
						{
							var orderByItem = selectQuery.OrderBy.Items[i];

							bool canPopulateUpperLevel = !selectQuery.IsLimitedToOneRecord();

							if (canPopulateUpperLevel && parentSelectQuery.Select.IsDistinct)
							{
								// The order can move above a DISTINCT parent only when its expression is built entirely
								// from columns/fields the DISTINCT projects (#5626). Then it is functionally determined by
								// the DISTINCT output, so ordering by it above the DISTINCT is well-defined and exposing it
								// as an extra output column cannot change which rows are distinct. Ordering by anything
								// outside the projection stays unsupported and the order is dropped.
								canPopulateUpperLevel = AllOrderColumnsProducedByDistinct(parentSelectQuery, orderByItem.Expression);
							}

							if (canPopulateUpperLevel && !parentSelectQuery.GroupBy.IsEmpty)
							{
								// The order can move above a GROUP BY parent only when its expression is built entirely
								// from the grouping keys (#5626): `GROUP BY a, b ... ORDER BY a * 100 + b` is valid, but
								// ordering by a non-grouped column is not. The exact-column form is kept for back-compat,
								// except for a parent that reads only aggregates, where such an order was never kept.
								canPopulateUpperLevel =
									AllOrderColumnsAreGroupingKeys(parentSelectQuery, orderByItem.Expression)
									|| !IsAggregatedGroups(parentSelectQuery)
									&& selectQuery.Select.Columns.Exists(c => QueryHelper.SameWithoutNullablity(c.Expression, orderByItem.Expression));
							}

							if (canPopulateUpperLevel)
							{
								// Push the order up as-is (instead of materializing it as a synthetic column) when:
								//  - it is a raw-template node (Sql.Expr / Sql.Fragment): wrapping it as a column would
								//    capture trailing direction modifiers ("{0} NULLS FIRST") inside the column and emit
								//    invalid SQL like `... END NULLS FIRST as c1`; or
								//  - a DISTINCT / GROUP BY is involved and the order is a *computed* expression (not a plain
								//    column/field) whose referenced columns the projection / grouping keys already produce
								//    (#5626): materializing it would needlessly widen the DISTINCT key / projection with a
								//    synthetic column. The nesting corrector re-levels it onto the existing output columns.
								// A plain column/field stays on the AddColumn dedup path even under DISTINCT/GROUP BY - it
								// resolves to an existing output column (no new column) and re-levels reliably through deep
								// nesting, e.g. the master-key correlation order of eager-loading queries which the as-is
								// path would otherwise drop.
								var distinctOrGroupBy = parentSelectQuery.Select.IsDistinct || selectQuery.Select.IsDistinct || !parentSelectQuery.GroupBy.IsEmpty;

								if (orderByItem.Expression is SqlExpression or SqlFragment
									|| (distinctOrGroupBy && orderByItem.Expression is not (SqlColumn or SqlField)))
								{
									parentSelectQuery.OrderBy.Items.Add(new SqlOrderByItem(orderByItem.Expression, orderByItem.IsDescending, orderByItem.IsPositioned, orderByItem.NullsPosition));
								}
								else
								{
									var column = selectQuery.Select.AddColumn(orderByItem.Expression);
									parentSelectQuery.OrderBy.Items.Add(new SqlOrderByItem(column, orderByItem.IsDescending, orderByItem.IsPositioned, orderByItem.NullsPosition));
								}

								needsNestingUpdate = true;
							}

							selectQuery.OrderBy.Items.RemoveAt(i);
							i--;

							optimized = true;
						}
					}
				}
			}

			if (parentSelectQuery is { HasSetOperators: false } && !doNotAcceptOrder.Contains(parentSelectQuery))
			{
				if (!_providerFlags.IsSubQueryOrderBySupported)
					RemoveOrderBy(selectQuery, true);
			}

			if (!selectQuery.HasOrderBy)
			{
				if (selectQuery.From.Tables.Count == 1 && selectQuery.From.Tables[0].Source is SelectQuery sunQuery)
				{
					if (sunQuery.HasSetOperators)
					{
						RemoveOrderBy(sunQuery, false);
					}
				}
			}

			if (selectQuery.HasOrderBy)
			{
				var previousCount = selectQuery.OrderBy.Items.Count;
				selectQuery.OrderBy.Items.RemoveDuplicates(item => item.Expression);

				if (previousCount != selectQuery.OrderBy.Items.Count)
					optimized = true;
			}

			return optimized;

			// Local functions

			void CorrectOrderByInSource(SqlTableSource sqlTableSource, ref bool needsNestingUpdate)
			{
				if (sqlTableSource.Source is SelectQuery subQuery)
				{
					if (CorrectOrderByForSelectQuery(subQuery, selectQuery, null, doNotAcceptOrder, ref needsNestingUpdate))
						optimized = true;
				}

				foreach (var join in sqlTableSource.Joins)
				{
					CorrectOrderByInSource(join.Table, ref needsNestingUpdate);
				}
			}
		}

		static bool IsAggregatedGroups(SelectQuery selectQuery)
		{
			return !selectQuery.GroupBy.IsEmpty && QueryHelper.IsAggregationQuery(selectQuery, out var needsOrderBy) && !needsOrderBy;
		}

		/// <summary>
		/// Removes the sort keys that read a column which is neither grouped nor aggregated. They were moved to
		/// <paramref name="groupedQuery"/> from its source while its select list still read a grouping key.
		/// </summary>
		static bool RemoveOrderByNonGroupedColumns(SelectQuery groupedQuery)
		{
			if (groupedQuery.OrderBy.IsEmpty)
				return false;

			var sources = QueryHelper.EnumerateAccessibleSources(groupedQuery).ToList();

			return groupedQuery.OrderBy.Items.RemoveAll(item => ReadsNonGroupedColumn(item.Expression)) > 0;

			bool ReadsNonGroupedColumn(ISqlExpression orderExpression)
			{
				var found = false;

				orderExpression.VisitParentFirst(e =>
				{
					if (found || QueryHelper.IsAggregationFunction(e) || e is ISqlExpression expression && IsGroupingKey(expression))
						return false;

					if (e is SqlColumn or SqlFieldBase)
					{
						found = QueryHelper.IsDependsOnSources(e, sources);
						return false;
					}

					return true;
				});

				return found;
			}

			bool IsGroupingKey(ISqlExpression expression)
			{
				foreach (var item in groupedQuery.GroupBy.EnumItems())
				{
					var key = QueryHelper.UnwrapNullablity(item);

					// A sort key moved from the source in this pass still reads what the grouping column reads.
					if (key.Equals(expression) || key is SqlColumn column && QueryHelper.UnwrapNullablity(column.Expression).Equals(expression))
						return true;
				}

				return false;
			}
		}

		static bool CanRemoveOrderBy(SelectQuery selectQuery)
		{
			if (selectQuery.OrderBy.IsEmpty)
				return false;

			// A DISTINCT ON query's ORDER BY is semantically required: it selects the surviving row per ON key and
			// must begin with the ON expressions. Never strip it or redistribute it to a parent.
			if (selectQuery.Select.IsDistinctOn)
				return false;

			if (selectQuery.GroupBy.IsEmpty && QueryHelper.IsAggregationQuery(selectQuery, out var needsOrderBy))
			{
				if (needsOrderBy)
					return false;
				return true;
			}

			if (selectQuery.IsLimited)
				return false;
			return true;
		}

		/// <summary>
		/// Collects the <see cref="QueryElementType.Column"/> / <see cref="QueryElementType.SqlField"/> leaf
		/// references of <paramref name="orderExpression"/> without descending into their definitions.
		/// </summary>
		static List<ISqlExpression> CollectReferencedColumns(ISqlExpression orderExpression)
		{
			var referenced = new List<ISqlExpression>();

			orderExpression.VisitParentFirst(referenced, static (list, e) =>
			{
				if (e.ElementType is QueryElementType.Column or QueryElementType.SqlField)
				{
					list.Add((ISqlExpression)e);
					return false; // leaf reference - don't descend into the column/field definition
				}

				return true;
			});

			return referenced;
		}

		/// <summary>
		/// Returns <see langword="true"/> when every column/field referenced by <paramref name="orderExpression"/>
		/// is produced as an output column of the DISTINCT <paramref name="distinctQuery"/>. In that case the
		/// expression is functionally determined by the DISTINCT projection, so it can be ordered above the
		/// DISTINCT and exposed as an additional output column without changing which rows are kept.
		/// </summary>
		static bool AllOrderColumnsProducedByDistinct(SelectQuery distinctQuery, ISqlExpression orderExpression)
		{
			var referenced = CollectReferencedColumns(orderExpression);

			if (referenced.Count == 0)
				return false;

			foreach (var reference in referenced)
			{
				var produced = distinctQuery.Select.Columns.Exists(c =>
					c.Expression is SqlColumn column
						? QueryHelper.SameWithoutNullablity(column.Expression, reference)
						: QueryHelper.SameWithoutNullablity(c.Expression, reference));

				if (!produced)
					return false;
			}

			return true;
		}

		/// <summary>
		/// Returns <see langword="true"/> when every column/field referenced by <paramref name="orderExpression"/>
		/// is one of the grouping keys of <paramref name="groupedQuery"/>. In that case the expression is a function
		/// of the grouping keys, so it can be ordered above the GROUP BY. Restricted to a plain GROUP BY -
		/// ROLLUP/CUBE/GROUPING SETS emit super-aggregate rows where ordering by a key is not well-defined.
		/// </summary>
		static bool AllOrderColumnsAreGroupingKeys(SelectQuery groupedQuery, ISqlExpression orderExpression)
		{
			if (groupedQuery.GroupBy.GroupingType != GroupingType.Default)
				return false;

			var referenced = CollectReferencedColumns(orderExpression);

			if (referenced.Count == 0)
				return false;

			foreach (var reference in referenced)
			{
				var isGroupingKey = groupedQuery.GroupBy.Items.Exists(k =>
					k is SqlColumn column
						? QueryHelper.SameWithoutNullablity(column.Expression, reference)
						: QueryHelper.SameWithoutNullablity(k, reference));

				if (!isGroupingKey)
					return false;
			}

			return true;
		}

		void RemoveOrderBy(SelectQuery selectQuery, bool exceptSetOperators)
		{
			if (CanRemoveOrderBy(selectQuery))
			{
				selectQuery.OrderBy.Items.Clear();
				IsOptimized = true;
			}

			if (!exceptSetOperators && selectQuery.HasSetOperators)
			{
				foreach (var so in selectQuery.SetOperators)
				{
					RemoveOrderBy(so.SelectQuery, false);
				}
			}

			foreach (var sqlTableSource in selectQuery.From.Tables)
			{
				RemoveOrderByFromSource(sqlTableSource);
			}
		}

		void RemoveOrderByFromSource(SqlTableSource sqlTableSource)
		{
			if (sqlTableSource.Source is SelectQuery subQuery)
			{
				RemoveOrderBy(subQuery, false);
			}

			foreach (var join in sqlTableSource.Joins)
			{
				RemoveOrderByFromSource(join.Table);
			}
		}

		/// <summary>
		/// Removes the order of groups that are read only through aggregates, from <paramref name="selectQuery"/> and
		/// from the queries it reads, up to a query whose result depends on that order.
		/// </summary>
		internal static bool RemoveOrderOfAggregatedGroups(SelectQuery selectQuery)
		{
			if (selectQuery.IsLimited)
				return false;

			// A string aggregate joins the values in the order of its source.
			if (selectQuery.GroupBy.IsEmpty && QueryHelper.IsAggregationQuery(selectQuery, out var needsOrderBy) && needsOrderBy)
				return false;

			var removed = false;

			if (!selectQuery.GroupBy.IsEmpty && CanRemoveOrderBy(selectQuery) && QueryHelper.IsAggregationQuery(selectQuery))
			{
				selectQuery.OrderBy.Items.Clear();
				removed = true;
			}

			return RemoveOrderOfAggregatedGroupsFromSources(selectQuery) || removed;
		}

		static bool RemoveOrderOfAggregatedGroupsFromSources(SelectQuery selectQuery)
		{
			var removed = false;

			if (selectQuery.HasSetOperators)
			{
				foreach (var so in selectQuery.SetOperators)
				{
					removed |= RemoveOrderOfAggregatedGroups(so.SelectQuery);
				}
			}

			foreach (var sqlTableSource in selectQuery.From.Tables)
			{
				ProcessSource(sqlTableSource);
			}

			return removed;

			void ProcessSource(SqlTableSource sqlTableSource)
			{
				if (sqlTableSource.Source is SelectQuery subQuery)
					removed |= RemoveOrderOfAggregatedGroups(subQuery);

				foreach (var join in sqlTableSource.Joins)
				{
					ProcessSource(join.Table);
				}
			}
		}

		protected internal override IQueryElement VisitSqlTableSource(SqlTableSource element)
		{
			_tableQuery = element.Source as SelectQuery;
			return base.VisitSqlTableSource(element);
		}

		protected internal override IQueryElement VisitCteClause(CteClause element)
		{
			_tableQuery = element.Body;
			base.VisitCteClause(element);

			if (element.Body is { HasSetOperators: false, OrderBy.IsEmpty: false } cteQuery)
			{
				if (!_providerFlags.IsCTESupportsOrdering)
				{
					RemoveOrderBy(cteQuery, false);
				}
			}

			return element;
		}

		protected internal override IQueryElement VisitExistsPredicate(SqlPredicate.Exists predicate)
		{
			RemoveOrderBy(predicate.SubQuery, false);
			return base.VisitExistsPredicate(predicate);
		}
	}
}
