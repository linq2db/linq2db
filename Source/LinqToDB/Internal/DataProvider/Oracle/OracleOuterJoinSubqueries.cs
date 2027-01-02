using System;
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
	/// Where the server returns the right rows without the derived table, the subquery stays: a few rows are read faster.
	/// </summary>
	static class OracleOuterJoinSubqueries
	{
		// Subqueries that read a row outside of the query with the join
		enum OuterReaders
		{
			Move,
			KeepWithNestedQuery,
			Keep,
		}

		public static SqlStatement MoveOutOfConditions(SqlStatement statement, OracleVersion version)
		{
			var locked = OracleForUpdateHelper.GetLockedSources(statement);

			if (version >= OracleVersion.v12 && locked.Count == 0 && AcceptsSubqueries(statement))
				return statement;

			// Oracle 11 does not see an outer row from inside a derived table
			var queries = CollectQueries(statement, version < OracleVersion.v12 ? OuterReaders.Keep : OuterReaders.Move);

			var derived = new HashSet<ISqlTableSource>();

			// Oracle 11 returns the right rows for a subquery in arithmetic with the column, but not beside a FULL join
			var keepArithmetic = version < OracleVersion.v12
				&& statement.Find(static e => e is SqlJoinedTable { JoinType: JoinType.Full }) == null;

			// inner queries first: an outer one puts a copy of the subquery into its derived table
			for (var i = queries.Count - 1; i >= 0; i--)
			{
				var (query, outerReaders, cte) = queries[i];

				foreach (var table in query.From.Tables)
					MoveOutOfConditions(table, keepArithmetic, outerReaders, cte, locked, derived);
			}

			return derived.Count == 0
				? statement
				: (SqlStatement)new SqlQueryColumnNestingCorrector().CorrectColumnNesting(statement);
		}

		// Oracle 12, 18 and 23 return the right rows for a join of the SELECT statement itself that also compares a column of
		// each side. Without that equality the subquery's value for one row can be used for the others. In a nested query, or
		// with a CTE or an APPLY in the statement, the server can refuse the subquery as well. IgnoresComparison names one more case.
		static bool AcceptsSubqueries(SqlStatement statement)
		{
			if (statement is not SqlSelectStatement { With: null, SelectQuery.From.Tables: [{ Source: var source, Joins: var joins }] }
				|| statement.Find(joins, static (joins, e) => e is SqlJoinedTable join
					? join.JoinType is JoinType.CrossApply or JoinType.OuterApply || !joins.Contains(join)
					: CanActAsJoin(e)) != null)
			{
				return false;
			}

			for (var i = 0; i < joins.Count; i++)
			{
				var join = joins[i];

				if (join.JoinType is not (JoinType.Left or JoinType.Right or JoinType.Full))
					continue;

				var joined     = QueryHelper.EnumerateAccessibleSources(join.Table).ToList();
				var subQueries = GetComparedSubqueries(join, joined, false);

				if (subQueries.Count == 0)
					continue;

				if (!ComparesColumns(join.Condition, joined) || (subQueries.Exists(HasRowLimit) && IgnoresComparison(i)))
					return false;
			}

			return true;

			// Oracle 12 and 18 ignore a comparison of a limited subquery with a column of a derived table that has a limit,
			// a DISTINCT or a GROUP BY of its own. In a FULL JOIN they can ignore it for a table too
			bool IgnoresComparison(int index) => joins[index].JoinType switch
			{
				JoinType.Left  => HasModifier(joins[index].Table),
				JoinType.Right => HasModifier(new SqlTableSource(source, null, joins.GetRange(0, index).ToArray())),
				_              => true,
			};

			static bool HasModifier(SqlTableSource table)
				=> (table.Source is SelectQuery query && (query.Select.HasModifier || query.HasGroupBy || query.From.Tables.Exists(HasModifier)))
					|| table.Joins.Exists(static j => HasModifier(j.Table));
		}

		static bool HasRowLimit(SelectQuery subQuery)
			=> subQuery.Find(static e => e is SqlSelectClause { TakeValue: not null } or SqlSelectClause { SkipValue: not null }) != null;

		static bool ComparesColumns(SqlSearchCondition condition, List<ISqlTableSource> joined)
		{
			return condition.IsAnd && condition.Predicates.Exists(p =>
				p is SqlPredicate.ExprExpr { Operator: SqlPredicate.Operator.Equal } equal
				&& GetColumnSource(equal.Expr1) is { } source1
				&& GetColumnSource(equal.Expr2) is { } source2
				&& joined.Contains(source1) != joined.Contains(source2));

			static ISqlTableSource? GetColumnSource(ISqlExpression expression) => QueryHelper.UnwrapNullablity(expression) switch
			{
				SqlField  field  => field.Table,
				SqlColumn column => column.Parent,
				_                => null,
			};
		}

		// SQL text can hide an APPLY, and the server refuses the subquery next to a table function as well
		static bool CanActAsJoin(IQueryElement element) => element switch
		{
			SqlRawSqlTable           => true,
			SqlTable      table      => table.SqlTableType != SqlTableType.Table,
			SqlExpression expression => HasSelect(expression.Expr),
			SqlFragment   fragment   => HasSelect(fragment.Expr),
			_                        => false,
		};

		static bool HasSelect(string text) => text.Contains("SELECT", StringComparison.OrdinalIgnoreCase);

		static List<(SelectQuery query, OuterReaders outerReaders, CteClause? cte)> CollectQueries(SqlStatement statement, OuterReaders outerReaders)
		{
			var queries = new List<(SelectQuery query, OuterReaders outerReaders, CteClause? cte)>();

			Collect(statement, outerReaders, null);

			return queries;

			void Collect(IQueryElement element, OuterReaders readers, CteClause? cte)
			{
				element.VisitParentFirst(e =>
				{
					switch (e)
					{
						// for a derived column that reads an outer row, the server drops the connection
						case SqlJoinedTable { JoinType: JoinType.CrossApply } apply when readers != OuterReaders.Keep:
							Collect(apply.Table, OuterReaders.Keep, cte);
							return false;

						// the server returns wrong rows, and DML changes wrong rows, when the subquery of that column has a query inside.
						// An APPLY of the SELECT statement itself is not affected
						case SqlJoinedTable { JoinType: JoinType.OuterApply } apply when readers == OuterReaders.Move && !IsJoinOfStatement(apply):
							Collect(apply.Table, OuterReaders.KeepWithNestedQuery, cte);
							return false;

						case CteClause { Body: { } body } clause:
							Collect(body, readers, clause);
							return false;

						case SelectQuery query:
							queries.Add((query, readers, cte));
							break;
					}

					return true;
				});
			}

			bool IsJoinOfStatement(SqlJoinedTable join)
				=> statement is SqlSelectStatement { SelectQuery: { HasSetOperators: false } query } && query.From.Tables.Exists(t => t.Joins.Contains(join));
		}

		// The server runs a query with a row limit as a query in another one.
		// DML has a ROWNUM condition instead by now, which does not need that
		static bool HasNestedQuery(SelectQuery subQuery)
			=> HasRowLimit(subQuery)
				|| subQuery.Find(static e => e is SqlTableSource { Source: SelectQuery } or SelectQuery { HasSetOperators: true }) != null;

		static void MoveOutOfConditions(SqlTableSource table, bool keepArithmetic, OuterReaders outerReaders, CteClause? cte, List<ISqlTableSource> locked, HashSet<ISqlTableSource> derived)
		{
			for (var i = 0; i < table.Joins.Count; i++)
			{
				var join = table.Joins[i];

				MoveOutOfConditions(join.Table, keepArithmetic, outerReaders, cte, locked, derived);

				if (join.JoinType is not (JoinType.Left or JoinType.Right or JoinType.Full))
					continue;

				var joined = QueryHelper.EnumerateAccessibleSources(join.Table).ToList();
				var moved  = new Dictionary<IQueryElement, IQueryElement>();

				foreach (var subQuery in GetComparedSubqueries(join, joined, keepArithmetic))
				{
					// under a FULL JOIN the server returns wrong rows for a derived column that reads an outer row
					var keepsReader = join.JoinType == JoinType.Full
						|| outerReaders == OuterReaders.Keep
						|| (outerReaders == OuterReaders.KeepWithNestedQuery && HasNestedQuery(subQuery));

					if (keepsReader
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

							if (!CanBeDerived(left))
								continue;

							target = CreateDerivedTable(left);

							table.Joins.RemoveRange(0, count);
							table.Source = target;

							i -= count;
						}
					}
					else if (!QueryHelper.IsDependsOnSource(subQuery, new SqlTableSource(table.Source, null, table.Joins.GetRange(0, i).ToArray()))
						&& CanBeDerived(join.Table))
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

			// a recursive member has to name its own CTE directly in its FROM,
			// and Oracle does not lock a table through this derived table
			bool CanBeDerived(SqlTableSource source) => !QueryHelper.EnumerateAccessibleSources(source)
				.Any(s => locked.Contains(s) || (cte != null && s is SqlCteTable t && t.Cte == cte));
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
		static List<SelectQuery> GetComparedSubqueries(SqlJoinedTable join, List<ISqlTableSource> joined, bool exceptArithmetic)
		{
			var result = new List<SelectQuery>();

			join.Condition.VisitParentFirst(e =>
			{
				if (e is SqlSearchCondition or not ISqlPredicate)
					return true;

				if (!ReadsColumn(e) || (exceptArithmetic && IsArithmeticWithColumn(e)))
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

			bool ReadsColumn(IQueryElement element)
			{
				var readsColumn = false;

				element.VisitParentFirst(x =>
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

				return readsColumn;
			}

			// the other operand has neither a column of the nullable side nor a subquery
			bool IsArithmeticWithColumn(IQueryElement element) => element is SqlPredicate.ExprExpr comparison
				&& (IsAccepted(comparison.Expr1, comparison.Expr2) || IsAccepted(comparison.Expr2, comparison.Expr1));

			bool IsAccepted(ISqlExpression operand, ISqlExpression other) => IsArithmetic(operand)
				&& ReadsColumn(operand)
				&& !ReadsColumn(other)
				&& other.Find(static e => e is SelectQuery) == null;

			// the server loses rows around a function of the subquery, such as COALESCE, and when something is computed from it
			// on the right side of an operation, as in "c.x - (subquery + 1)"
			static bool IsArithmetic(ISqlExpression expression) => QueryHelper.UnwrapNullablity(expression) switch
			{
				SqlBinaryExpression { Operation: "+" or "-" or "*" or "/" } binary => IsArithmetic(binary.Expr1) && IsArithmetic(binary.Expr2)
					&& (QueryHelper.UnwrapNullablity(binary.Expr2) is SelectQuery || binary.Expr2.Find(static e => e is SelectQuery) == null),
				SqlField or SqlCteTableField or SqlColumn or SqlValue or SqlParameter or SelectQuery => true,
				_ => false,
			};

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
