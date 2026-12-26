using System.Collections.Generic;
using System.Linq;

using LinqToDB.DataProvider.Oracle;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Oracle
{
	/// <summary>
	/// Oracle refuses an outer join that compares a column of its nullable side with a scalar subquery (ORA-01799), or
	/// returns wrong rows for it. Such a subquery becomes a column of a derived table over the side it reads.
	/// </summary>
	static class OracleOuterJoinSubqueries
	{
		public static SqlStatement MoveOutOfConditions(SqlStatement statement)
		{
			var queries = new List<(SelectQuery query, bool inCrossApply, CteClause? cte)>();

			CollectQueries(statement, false, null, queries);

			var derived = new HashSet<ISqlTableSource>();

			// inner queries first: an outer one puts a copy of the subquery into its derived table
			for (var i = queries.Count - 1; i >= 0; i--)
			{
				var (query, inCrossApply, cte) = queries[i];

				foreach (var table in query.From.Tables)
					MoveOutOfConditions(table, inCrossApply, cte, derived);
			}

			return derived.Count == 0
				? statement
				: (SqlStatement)new SqlQueryColumnNestingCorrector().CorrectColumnNesting(statement);
		}

		static void CollectQueries(IQueryElement element, bool inCrossApply, CteClause? cte, List<(SelectQuery query, bool inCrossApply, CteClause? cte)> queries)
		{
			element.VisitParentFirst(e =>
			{
				if (!inCrossApply && e is SqlJoinedTable { JoinType: JoinType.CrossApply } apply)
				{
					CollectQueries(apply.Table, true, cte, queries);
					return false;
				}

				if (e is CteClause { Body: { } body } clause)
				{
					CollectQueries(body, inCrossApply, clause, queries);
					return false;
				}

				if (e is SelectQuery query)
					queries.Add((query, inCrossApply, cte));

				return true;
			});
		}

		static void MoveOutOfConditions(SqlTableSource table, bool inCrossApply, CteClause? cte, HashSet<ISqlTableSource> derived)
		{
			for (var i = 0; i < table.Joins.Count; i++)
			{
				var join = table.Joins[i];

				MoveOutOfConditions(join.Table, inCrossApply, cte, derived);

				if (join.JoinType is not (JoinType.Left or JoinType.Right or JoinType.Full))
					continue;

				var joined = QueryHelper.EnumerateAccessibleSources(join.Table).ToList();
				var moved  = new Dictionary<IQueryElement, IQueryElement>();

				foreach (var subQuery in GetComparedSubqueries(join, joined))
				{
					// for a derived column that reads an outer row, the server drops the connection in a CROSS APPLY
					// and returns wrong rows under a FULL JOIN
					if ((inCrossApply || join.JoinType == JoinType.Full)
						&& QueryHelper.IsDependsOnOuterSources(subQuery, currentSources: QueryHelper.EnumerateAccessibleSources(table).ToList()))
					{
						continue;
					}

					SelectQuery target;

					if (!QueryHelper.IsDependsOnSources(subQuery, joined))
					{
						// below the joins the subquery does not read, but not below one that NULL-extends its row
						var count = i;

						while (count > 0
							&& table.Joins[count - 1].JoinType is not (JoinType.Right or JoinType.Full)
							&& !QueryHelper.IsDependsOnSource(subQuery, table.Joins[count - 1].Table))
						{
							count--;
						}

						if (count == 0 && table.Source is SelectQuery source && derived.Contains(source))
						{
							target = source;
						}
						else
						{
							var left = new SqlTableSource(table.Source, table.RawAlias, table.Joins.GetRange(0, count).ToArray());

							if (IsRecursive(left))
								continue;

							target = CreateDerivedTable(left);

							table.Joins.RemoveRange(0, count);
							table.Source = target;

							i -= count;
						}
					}
					else if (!QueryHelper.IsDependsOnSource(subQuery, new SqlTableSource(table.Source, null, table.Joins.GetRange(0, i).ToArray()))
						&& !IsRecursive(join.Table))
					{
						target     = CreateDerivedTable(join.Table);
						join.Table = new SqlTableSource(target, join.Table.RawAlias);
					}
					else
					{
						continue;
					}

					derived.Add(target);

					// a copy: the projection can hold the same instance
					moved.Add(subQuery, target.Select.AddNewColumn(subQuery.CloneQuery()));
				}

				// not in place: the projection can hold the same expression around the subquery too
				if (moved.Count > 0)
					join.Condition = join.Condition.Convert(moved, static (v, e) => v.Context.TryGetValue(e, out var column) ? column : e);
			}

			// a recursive member has to name its own CTE directly in its FROM
			bool IsRecursive(SqlTableSource source) => cte != null
				&& QueryHelper.EnumerateAccessibleSources(source).Any(s => s is SqlCteTable t && t.Cte == cte);
		}

		static SelectQuery CreateDerivedTable(SqlTableSource table)
		{
			// Merged back by the server, the derived table loses rows when the condition is anything but an equality with its column.
			var query = new SelectQuery
			{
				DoNotRemove        = true,
				SqlQueryExtensions =
				[
					new SqlQueryExtension
					{
						Scope       = Sql.QueryExtensionScope.QueryHint,
						BuilderType = typeof(HintExtensionBuilder),
						Arguments   = new() { ["hint"] = new SqlValue(OracleHints.Hint.NoMerge) },
					},
				],
			};

			query.From.Tables.Add(table);

			return query;
		}

		// Scalar subqueries of the predicates that also read a column of the join's nullable side outside of them.
		// EXISTS and IN are accepted by the server.
		static List<SelectQuery> GetComparedSubqueries(SqlJoinedTable join, List<ISqlTableSource> joined)
		{
			var result = new List<SelectQuery>();

			join.Condition.VisitParentFirst(e =>
			{
				if (e is SqlSearchCondition or not ISqlPredicate)
					return true;

				var readsColumn = false;

				e.VisitParentFirst(x =>
				{
					switch (x)
					{
						case SelectQuery:
							return false;

						case SqlField         field : readsColumn |= IsNullable(field.Table);   break;
						case SqlCteTableField field : readsColumn |= IsNullable(field.Table);   break;
						case SqlColumn        column: readsColumn |= IsNullable(column.Parent); break;
					}

					return true;
				});

				if (!readsColumn)
					return false;

				CollectSubqueries(e, false);

				return false;
			});

			return result;

			void CollectSubqueries(IQueryElement element, bool inTemplate)
			{
				element.VisitParentFirst(x =>
				{
					switch (x)
					{
						case SqlPredicate.Exists or SqlPredicate.InSubQuery:
							return false;

						case SqlExpression when !inTemplate:
							CollectSubqueries(x, true);
							return false;

						case SelectQuery query:
							// a row has several columns, and the text of a template can need the rows of its subquery
							if (query.Select.Columns.Count == 1 && (!inTemplate || IsAggregate(query)) && !result.Contains(query))
								result.Add(query);

							return false;
					}

					return true;
				});
			}

			static bool IsAggregate(SelectQuery query)
				=> query is { HasGroupBy: false, HasSetOperators: false } && QueryHelper.IsAggregationQuery(query);

			bool IsNullable(ISqlTableSource? source) => source != null && join.JoinType switch
			{
				JoinType.Left  => joined.Contains(source),
				JoinType.Right => !joined.Contains(source),
				_              => true,
			};
		}
	}
}
