using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Internal.SqlQuery.Visitors;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.DataProvider.Firebird
{
	// TODO: implement recursive CTE outer joins optimization for firebird to generate "T1, T2 WHERE condition" to workaround this limitation:
	// A recursive reference cannot participate in an outer join.
	// (https://www.firebirdsql.org/refdocs/langrefupd21-select.html#langrefupd21-select-cte-recursive)
	// e.g. see CteTests.RecursiveCteLiteralTypedByAnchorColumnAllProviders test: if it generate CROSS JOIN - query will fail
	public class FirebirdSqlOptimizer : BasicSqlOptimizer
	{
		public FirebirdSqlOptimizer(SqlProviderFlags sqlProviderFlags) : base(sqlProviderFlags)
		{
		}

		private protected override bool SizesDecimalParameterCastFromValue => true;

		public override SqlExpressionConvertVisitor CreateConvertVisitor(bool allowModify)
		{
			return new FirebirdSqlExpressionConvertVisitor(allowModify);
		}

		public override SqlStatement Finalize(MappingSchema mappingSchema, SqlStatement statement, DataOptions dataOptions)
		{
			statement = base.Finalize(mappingSchema, statement, dataOptions);

			return statement;
		}

		public override bool IsParameterDependedElement(NullabilityContext nullability, IQueryElement element, DataOptions dataOptions, MappingSchema mappingSchema)
		{
			var result = base.IsParameterDependedElement(nullability, element, dataOptions, mappingSchema);
			if (result)
				return true;

			switch (element.ElementType)
			{
				case QueryElementType.LikePredicate:
				{
					var like = (SqlPredicate.Like)element;
					if (like.Expr1.ElementType != QueryElementType.SqlValue ||
					    like.Expr2.ElementType != QueryElementType.SqlValue)
						return true;
					break;
				}

				case QueryElementType.SearchStringPredicate:
				{
					var containsPredicate = (SqlPredicate.SearchString)element;
					if (containsPredicate.Expr1.ElementType != QueryElementType.SqlValue || containsPredicate.Expr2.ElementType != QueryElementType.SqlValue)
						return true;

					return false;
				}

			}

			return false;
		}

		public override SqlStatement TransformStatement(SqlStatement statement, DataOptions dataOptions, MappingSchema mappingSchema)
		{
			statement = base.TransformStatement(statement, dataOptions, mappingSchema);

			return statement.QueryType switch
			{
				QueryType.Delete => GetAlternativeDelete((SqlDeleteStatement)statement),
				QueryType.Update => GetAlternativeUpdate((SqlUpdateStatement)statement, dataOptions, mappingSchema),
				_                => statement,
			};
		}

		public override SqlStatement FinalizeStatement(SqlStatement statement, EvaluationContext context, DataOptions dataOptions, MappingSchema mappingSchema)
		{
			statement = base.FinalizeStatement(statement, context, dataOptions, mappingSchema);
			statement = WrapParameters(statement);
			return statement;
		}

		#region Wrap Parameters
		static SqlStatement WrapParameters(SqlStatement statement)
		{
			// for some reason Firebird doesn't use parameter type information (not supported?) is some places, so
			// we need to wrap parameter into CAST() to add type information explicitly
			// As it is not clear when type CAST needed, below we should document observations on current behavior.
			//
			// When CAST is not needed:
			// - parameter already in CAST from original query
			// - parameter used as direct inserted/updated value in insert/update queries (including merge)
			//
			// When CAST is needed:
			// - in select column expression at any position (except nested subquery): select, subquery, merge source
			// - in composite expression in insert or update setter: insert, update, merge (not always, in some cases it works)
			// - in binary expression (ParameterTests.UpdateByteColumnWithNegativeVariableOffset test)
			//
			// Most sad part of it is that if you look at firebird repository, you will notice
			// that they waste a lot of their (and their users') time to introduce more and more
			// heuristics to guess parameter type from query context instead of adding parameter
			// type information to protocol like it should be...
			var visitor = new WrapParametersVisitor(VisitMode.Modify);

			statement = (SqlStatement)visitor.WrapParameters(statement,
				WrapParametersVisitor.WrapFlags.InSelect             |
				WrapParametersVisitor.WrapFlags.InUpdateSet          |
				WrapParametersVisitor.WrapFlags.InInsertOrUpdate     |
				WrapParametersVisitor.WrapFlags.InOutput             |
				WrapParametersVisitor.WrapFlags.InMerge              |
				WrapParametersVisitor.WrapFlags.InFunctionParameters |
				WrapParametersVisitor.WrapFlags.InBinary);

			// Firebird finds no type for a parameter value of BETWEEN whose low bound is a parameter too, and Firebird 2.5 none
			// for one of NOT BETWEEN whose high bound is (-804, data type unknown). Cast here, before the run decides parameter
			// dependence, the value's cast is sized by each execution.
			statement.VisitAll(static e =>
			{
				if (e is SqlPredicate.Between between
					&& IsQueryParameter(between.Expr1)
					&& (IsQueryParameter(between.Expr2) || (between.IsNot && IsQueryParameter(between.Expr3))))
				{
					between.Expr1 = QueryHelper.EnsureParameterCast(QueryHelper.UnwrapNullablity(between.Expr1));
				}
			});

			return statement;

			static bool IsQueryParameter(ISqlExpression expression)
			{
				return QueryHelper.UnwrapNullablity(expression) is SqlParameter { IsQueryParameter: true };
			}
		}

		#endregion
	}
}
