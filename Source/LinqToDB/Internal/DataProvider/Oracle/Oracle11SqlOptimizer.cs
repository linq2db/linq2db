using System.Collections.Generic;
using System.Linq;

using LinqToDB.DataProvider.Oracle;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

namespace LinqToDB.Internal.DataProvider.Oracle
{
	public class Oracle11SqlOptimizer : BasicSqlOptimizer
	{
		public Oracle11SqlOptimizer(SqlProviderFlags sqlProviderFlags) : base(sqlProviderFlags)
		{
		}

		public override SqlExpressionConvertVisitor CreateConvertVisitor(bool allowModify)
		{
			return new OracleSqlExpressionConvertVisitor(allowModify);
		}

		public override SqlStatement Finalize(MappingSchema mappingSchema, SqlStatement statement, DataOptions dataOptions)
		{
			OracleForUpdateHelper.ValidateLockSources(statement);

			return base.Finalize(mappingSchema, statement, dataOptions);
		}

		public override SqlStatement TransformStatement(SqlStatement statement, DataOptions dataOptions, MappingSchema mappingSchema)
		{
			OracleForUpdateHelper.PrepareRootQuery(statement, mappingSchema);
			statement = base.TransformStatement(statement, dataOptions, mappingSchema);

			switch (statement.QueryType)
			{
				case QueryType.Delete : statement = GetAlternativeDelete((SqlDeleteStatement) statement); break;
				case QueryType.Update : statement = GetAlternativeUpdate((SqlUpdateStatement) statement, dataOptions, mappingSchema); break;
			}

			statement = ReplaceTakeSkipWithRowNum(statement, mappingSchema);

			// last: an earlier step can put a subquery into a join's condition
			return OracleOuterJoinSubqueries.MoveOutOfConditions(statement, OracleVersion.v11);
		}

		public override bool IsParameterDependedElement(NullabilityContext nullability, IQueryElement element, DataOptions dataOptions, MappingSchema mappingSchema)
		{
			if (base.IsParameterDependedElement(nullability, element, dataOptions, mappingSchema))
				return true;

			switch (element.ElementType)
			{
				case QueryElementType.ExprExprPredicate:
				{
					var (a, op, b, unknownAsValue) = (SqlPredicate.ExprExpr)element;

					// This condition matches OracleSqlExpressionConvertVisitor.ConvertExprExprPredicate, 
					// where we transform empty strings "" into null-handling expressions.
					if (unknownAsValue != null ||
						(dataOptions.LinqOptions.CompareNulls != CompareNulls.LikeSql &&
							op is SqlPredicate.Operator.Equal or SqlPredicate.Operator.NotEqual))
					{
						if (IsTextType(a, mappingSchema) && a.CanBeEvaluated(true))
							return true;
						if (IsTextType(b, mappingSchema) && b.CanBeEvaluated(true))
							return true;
					}

					break;
				}
			}

			return false;
		}

		internal static bool IsTextType(ISqlExpression expr, MappingSchema mappingSchema)
		{
			var type = QueryHelper.GetDbDataType(expr, mappingSchema);

			if (type.DataType is DataType.VarChar or DataType.NVarChar or DataType.Char or DataType.NChar)
				return true;

			if (type.SystemType == typeof(string))
				return true;

			return false;
		}

		internal static ISqlExpression GetRowNumExpr(MappingSchema mappingSchema) => new SqlExpression(mappingSchema.GetDbDataType(typeof(long)), "ROWNUM", Precedence.Primary,
			SqlFlags.IsAggregate | SqlFlags.IsWindowFunction, ParametersNullabilityType.NotNullable);

		/// <summary>
		/// Replaces Take/Skip by ROWNUM usage.
		/// See <a href="https://blogs.oracle.com/oraclemagazine/on-rownum-and-limiting-results">'Pagination with ROWNUM'</a> for more information.
		/// </summary>
		/// <param name="statement">Statement which may contain take/skip modifiers.</param>
		/// <returns>The same <paramref name="statement"/> or modified statement when optimization has been performed.</returns>
		protected SqlStatement ReplaceTakeSkipWithRowNum(SqlStatement statement, MappingSchema mappingSchema)
		{
			return QueryHelper.WrapQuery(
				(statement, mappingSchema),
				statement,
				static (context, query, _) =>
				{
					if (query.Select.TakeValue == null && query.Select.SkipValue == null)
						return 0;

					if (query.Select.SkipValue != null)
						return 2;

					if (QueryHelper.IsAggregationQuery(query))
						return 1;

					if (query.Select.TakeValue != null && query.Select.OrderBy.IsEmpty && query.GroupBy.IsEmpty && !query.Select.IsDistinct)
					{
						query.Select.Where.EnsureConjunction().AddLessOrEqual(GetRowNumExpr(context.mappingSchema), query.Select.TakeValue, CompareNulls.LikeSql);

						query.Select.Take(null, null);
						return 0;
					}

					return 1;
				},
				static (context, queries) =>
				{
					if (context.statement.SelectQuery == queries[^1])
					{
						// move orderby to root
						for (var i = queries.Count - 1; i > 0; i--)
						{
							var innerQuery = queries[i];
							var outerQuery = queries[i - 1];
							foreach (var item in innerQuery.Select.OrderBy.Items)
							{
								foreach (var c in innerQuery.Select.Columns)
								{
									if (c.Expression.Equals(item.Expression))
									{
										outerQuery.OrderBy.Items.Add(new SqlOrderByItem(c, item.IsDescending, item.IsPositioned, item.NullsPosition));
										break;
									}
								}
							}
						}

						// cleanup unnecessary intermediate copy to have ordering only on root query
						for (var i = 1; i < queries.Count - 1; i++)
							queries[i].OrderBy.Items.Clear();
					}

					var query = queries[queries.Count - 1];
					var processingQuery = queries[queries.Count - 2];

					if (query.Select.SkipValue != null)
					{
						var rnColumn = processingQuery.Select.AddNewColumn(GetRowNumExpr(context.mappingSchema));
						rnColumn.Alias = "RN";

						if (query.Select.TakeValue != null)
						{
							processingQuery.Where.EnsureConjunction().AddLessOrEqual(GetRowNumExpr(context.mappingSchema), new SqlBinaryExpression(query.Select.SkipValue.SystemType!,
									query.Select.SkipValue, "+", query.Select.TakeValue), CompareNulls.LikeSql);
						}

						queries[queries.Count - 3].Where.SearchCondition.AddGreater(rnColumn, query.Select.SkipValue, CompareNulls.LikeSql);
					}
					else
					{
						processingQuery.Where.EnsureConjunction().AddLessOrEqual(GetRowNumExpr(context.mappingSchema), query.Select.TakeValue!, CompareNulls.LikeSql);
					}

					query.Select.SkipValue = null;
					query.Select.Take(null, null);

				},
				allowMutation: true);
		}

		protected override SqlStatement FixSetOperationValues(MappingSchema mappingSchema, SqlStatement statement)
		{
			statement = base.FixSetOperationValues(mappingSchema, statement);

			statement.VisitParentFirst((mappingSchema, root: statement.SelectQuery), static (context, e) =>
			{
				if (e is not SelectQuery query)
					return true;

				// Both Oracle optimizers already visit every query here before rewriting paging or DML.
				if (query.SqlQueryExtensions is { Count: > 0 } extensions && !ReferenceEquals(query, context.root))
					OracleForUpdateHelper.ValidateNestedQuery(extensions);

				if (query.HasSetOperators)
				{
					IEnumerable<List<SqlColumn>> setsColumns = [query.Select.Columns, .. query.SetOperators.Select(o => o.SelectQuery.Select.Columns)];

					for (var i = 0; i < query.Select.Columns.Count; i++)
					{
						if (context.mappingSchema.HasInconsistentCharset(setsColumns.Select(cols => cols[i].Expression)))
						{
							foreach (var cols in setsColumns)
								cols[i].Expression = context.mappingSchema.FixCharset(cols[i].Expression);
						}
					}
				}

				return true;
			});

			return statement;
		}
	}
}
