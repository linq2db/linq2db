using System.Linq.Expressions;

using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Internal.Linq.Builder
{
	sealed class AsSubqueryContext : SubQueryContext
	{
		public AsSubqueryContext(IBuildContext subQuery, SelectQuery selectQuery, bool addToSql) : base(subQuery, selectQuery, addToSql)
		{
		}

		public AsSubqueryContext(IBuildContext subQuery, bool addToSql) : base(subQuery, addToSql)
		{
		}

		public override Expression MakeExpression(Expression path, ProjectFlags flags)
		{
			// The projection is computed by the subquery itself: extracting it would hand the caller the expression to
			// compute in its own query, with only the parts that are already SQL left inside (#6326). Every value is read
			// through this context instead, which builds it here and returns its column.
			if (flags.IsRoot() || flags.IsAggregationRoot() || flags.IsExtractProjection())
				return path;

			return base.MakeExpression(path, flags);
		}

		public override IBuildContext Clone(CloningContext context)
		{
			var selectQuery = context.CloneElement(SelectQuery);
			return new AsSubqueryContext(context.CloneContext(SubQuery), selectQuery, false);
		}
	}
}
