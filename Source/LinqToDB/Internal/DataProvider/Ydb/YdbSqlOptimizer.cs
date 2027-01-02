using System;

using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.DataProvider.Ydb
{
	public class YdbSqlOptimizer : BasicSqlOptimizer
	{
		public YdbSqlOptimizer(SqlProviderFlags sqlProviderFlags)
			: base(sqlProviderFlags) { }

		public override SqlExpressionConvertVisitor CreateConvertVisitor(bool allowModify)
			=> new YdbSqlExpressionConvertVisitor(allowModify);

		public override SqlStatement TransformStatement(SqlStatement statement, DataOptions dataOptions, MappingSchema mappingSchema)
		{
			statement = base.TransformStatement(statement, dataOptions, mappingSchema);
			statement = SeparateOrderByFromGroupBy(statement);

			switch (statement.QueryType)
			{
				case QueryType.Delete:
					// disable table alias
					statement = GetAlternativeDelete((SqlDeleteStatement)statement);
					statement.SelectQuery!.From.Tables[0].Alias = "$";
					break;
				case QueryType.Update:
					// disable table alias
					statement.SelectQuery!.From.Tables[0].Alias = "$";
					statement = GetAlternativeUpdate((SqlUpdateStatement)statement, dataOptions, mappingSchema);
					break;
				case QueryType.Insert:
					statement = CorrectInsertStatement((SqlInsertStatement)statement);
					break;
			}

			return statement;
		}

		// After GROUP BY, YQL sorts only by columns of the select list. An order by anything else moves to a wrapping query.
		static SqlStatement SeparateOrderByFromGroupBy(SqlStatement statement)
		{
			return QueryHelper.WrapQuery(
				(object?)null,
				statement,
				static (_, q, _) => !q.GroupBy.IsEmpty && q.OrderBy.Items.Exists(i => !q.Select.Columns.Exists(c => c.Expression.Equals(i.Expression))),
				static (_, p, q) =>
				{
					foreach (var item in q.OrderBy.Items)
						p.OrderBy.Items.Add(new SqlOrderByItem(q.Select.AddColumn(item.Expression), item.IsDescending, item.IsPositioned, item.NullsPosition));

					if (!q.IsLimited)
						q.OrderBy.Items.Clear();
				},
				allowMutation: true);
		}

		private SqlStatement CorrectInsertStatement(SqlInsertStatement statement)
		{
			if (statement.SelectQuery != null
				&& statement.SelectQuery.Select.Columns.Count == statement.Insert.Items.Count)
			{
				SetInsertAliases(statement.SelectQuery, statement.Insert);

				// YQL combines UNION branches by column name, so every branch takes the target column names
				if (statement.SelectQuery.HasSetOperators)
				{
					foreach (var setOperator in statement.SelectQuery.SetOperators)
						SetInsertAliases(setOperator.SelectQuery, statement.Insert);
				}
			}

			return statement;
		}

		static void SetInsertAliases(SelectQuery selectQuery, SqlInsertClause insert)
		{
			for (var i = 0; i < insert.Items.Count; i++)
			{
				selectQuery.Select.Columns[i].Alias = ((SqlField)insert.Items[i].Column).Name;
			}

			selectQuery.DoNotSetAliases = true;
		}

		public override SqlStatement Finalize(MappingSchema mappingSchema, SqlStatement statement, DataOptions dataOptions)
		{
			statement.VisitAll(SetQueryParameter);

			statement = base.Finalize(mappingSchema, statement, dataOptions);

			if (MoveScalarSubQueriesToCte(statement, mappingSchema))
				FinalizeCte(statement);

			statement.VisitAll(ReplaceTableAll);

			return statement;
		}

		private bool MoveScalarSubQueriesToCte(SqlStatement statement, MappingSchema mappingSchema)
		{
			if (statement is not SqlStatementWithQueryBase withStatement)
				return false;

			var cteCount = withStatement.With?.Clauses.Count ?? 0;

			using var visitor = YdbScalarSubQueryToCteVisitor.Pool.Allocate();

			// UPDATE SET values are subqueries too; process Update.Items so they move to CTEs, and first so the
			// structurally-identical SELECT-column copies dedup into the same CTE.
			if (statement is SqlUpdateStatement update)
				update.Update = visitor.Value.Convert(withStatement, mappingSchema, update.Update);

			if (statement.SelectQuery != null && statement.QueryType != QueryType.Merge)
				statement.SelectQuery = visitor.Value.Convert(withStatement, mappingSchema, statement.SelectQuery);

			if (statement is SqlInsertStatement insert)
				insert.Insert = visitor.Value.Convert(withStatement, mappingSchema, insert.Insert);

			// Pre-existing CTE bodies can hold inline scalar subqueries too (e.g. the eager-load union carrier
			// carries query.Count() as a FROM-less `SELECT (subquery)`). The walks above cover only the main
			// statement, so lift inside each original CTE body as well. Iterate the snapshot count: CTEs the
			// lifter appends here carry no further inline subqueries and need no second pass.
			if (withStatement.With is {} with)
			{
				for (var i = 0; i < cteCount; i++)
				{
					if (with.Clauses[i].Body is {} body)
						with.Clauses[i].Body = visitor.Value.Convert(withStatement, mappingSchema, body);
				}
			}

			return withStatement.With?.Clauses.Count > cteCount;
		}

		static void SetQueryParameter(IQueryElement element)
		{
			// Following parameters not supported by provider and should be literals:
			// - Date32 mapped to raw int
			if (element is SqlParameter p)
			{
				if ((p.Type.SystemType.UnwrapNullableType() == typeof(int) && p.Type.DataType is DataType.Date32)
					|| (p.Type.SystemType.UnwrapNullableType() == typeof(long) && p.Type.DataType is DataType.DateTime64 or DataType.Timestamp64 or DataType.Interval64))
					p.IsQueryParameter = false;
			}
		}

		static void ReplaceTableAll(IQueryElement element)
		{
			// "SELECT *" could fail if there are columns with same name. E.g. from joined tables
			if (element is SqlPredicate.Exists predicate)
			{
				predicate.SubQuery.Select.Columns.Clear();
				predicate.SubQuery.Select.Columns.Add(new SqlColumn(predicate.SubQuery, new SqlValue(1)));
			}
		}
	}
}
