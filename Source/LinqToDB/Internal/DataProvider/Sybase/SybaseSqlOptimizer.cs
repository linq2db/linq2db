using System.Linq;

using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.DataProvider.Sybase
{
	public class SybaseSqlOptimizer : BasicSqlOptimizer
	{
		public SybaseSqlOptimizer(SqlProviderFlags sqlProviderFlags) : base(sqlProviderFlags)
		{
		}

		private protected override bool SizesDecimalParameterCastFromValue => true;

		public override SqlExpressionConvertVisitor CreateConvertVisitor(bool allowModify)
		{
			return new SybaseSqlExpressionConvertVisitor(allowModify);
		}

		public override bool IsParameterDependedElement(NullabilityContext nullability, IQueryElement element, DataOptions dataOptions, MappingSchema mappingSchema)
		{
			if (base.IsParameterDependedElement(nullability, element, dataOptions, mappingSchema))
				return true;

			// Dependence is decided on the BETWEEN, before the convert visitor writes it as its comparisons, so it is asked of
			// those comparisons: one of two client values would otherwise be folded only where parameter values are at hand.
			if (element is SqlPredicate.Between between && SybaseSqlExpressionConvertVisitor.LowersBetween(between, mappingSchema))
			{
				foreach (var comparison in QueryHelper.ConvertBetweenToComparisons(between).Predicates)
				{
					if (base.IsParameterDependedElement(nullability, comparison, dataOptions, mappingSchema))
						return true;
				}
			}

			return false;
		}

		protected override SqlStatement FinalizeUpdate(SqlStatement statement, DataOptions dataOptions, MappingSchema mappingSchema)
		{
			if (statement.QueryType is QueryType.Update or QueryType.Delete)
			{
				if (statement.SelectQuery!.Select.TakeValue != null && !statement.SelectQuery.Select.OrderBy.IsEmpty)
					throw new LinqToDBException(
						statement.QueryType == QueryType.Update
							? ErrorHelper.Sybase.Error_UpdateWithTopOrderBy
							: ErrorHelper.Sybase.Error_DeleteWithTopOrderBy);

				if (statement.SelectQuery.Select.SkipValue != null)
					throw new LinqToDBException(
						statement.QueryType == QueryType.Update
							? ErrorHelper.Sybase.Error_UpdateWithSkip
							: ErrorHelper.Sybase.Error_DeleteWithSkip);
			}

			return statement.QueryType switch
			{
				QueryType.Update => CorrectSybaseUpdate((SqlUpdateStatement)statement, dataOptions, mappingSchema),
				_ => base.FinalizeUpdate(statement, dataOptions, mappingSchema),
			};
		}

		SqlUpdateStatement CorrectSybaseUpdate(SqlUpdateStatement statement, DataOptions dataOptions, MappingSchema mappingSchema)
		{
			CorrectUpdateSetters(statement);

			var isInCompatible = QueryHelper.EnumerateAccessibleSources(statement.SelectQuery).Any(t =>
			{
				if (t != statement.SelectQuery && t is SelectQuery)
					return true;
				if (t is SqlTable table && !ReferenceEquals(table, statement.Update.Table) && QueryHelper.IsEqualTables(table, statement.Update.Table))
					return true;
				return false;
			});

			// Sybase has no row SET: a row setter from a sub-query is split into one sub-query per column by GetAlternativeUpdate
			if (isInCompatible || statement.Update.Items.Exists(static item => item is { Column: SqlRowExpression, Expression: SelectQuery }))
			{
				statement = GetAlternativeUpdate(statement, dataOptions, mappingSchema);
			}
			else
			{
				var hasTableInQuery = QueryHelper.HasTableInQuery(statement.SelectQuery, statement.Update.Table!);
				if (hasTableInQuery && !RemoveUpdateTableIfPossible(statement.SelectQuery, statement.Update.Table!, out _))
					statement = GetAlternativeUpdate(statement, dataOptions, mappingSchema);
			}

			return statement;
		}

		public override SqlStatement TransformStatement(SqlStatement statement, DataOptions dataOptions, MappingSchema mappingSchema)
		{
			statement = CorrectMultiTableQueries(statement);

			return base.TransformStatement(statement, dataOptions, mappingSchema);
		}
	}
}
