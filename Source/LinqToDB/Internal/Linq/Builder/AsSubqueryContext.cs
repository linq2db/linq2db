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
			if (flags.IsRoot() || flags.IsAggregationRoot())
				return path;

			// A FROM-less query is nothing but its projection, so it computes it itself: extracted, the projection would be
			// computed by the caller, with only the parts that are already SQL left inside (#6326). The projection of a query
			// over tables is still extracted: Access and Oracle 11 evaluate a computed column of an outer-joined derived table
			// for the rows without a match too, so the caller has to compute it behind its NULL check.
			if (flags.IsExtractProjection() && IsFromLess(SubQuery.SelectQuery))
				return path;

			return base.MakeExpression(path, flags);
		}

		// SelectQueryBuilder wraps the query without FROM in a subquery of its own
		static bool IsFromLess(SelectQuery query) =>
			query.From.Tables.TrueForAll(static t => !t.HasJoins && t.Source is SelectQuery subQuery && IsFromLess(subQuery));

		public override IBuildContext Clone(CloningContext context)
		{
			var selectQuery = context.CloneElement(SelectQuery);
			return new AsSubqueryContext(context.CloneContext(SubQuery), selectQuery, false);
		}
	}
}
