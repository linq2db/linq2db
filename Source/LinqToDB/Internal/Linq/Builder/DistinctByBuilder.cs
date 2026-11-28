#if NET8_0_OR_GREATER

using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Internal.Linq.Builder
{
	[BuildsMethodCall(nameof(Queryable.DistinctBy))]
	sealed class DistinctByBuilder : MethodCallBuilder
	{
		public static bool CanBuildMethod(MethodCallExpression call)
			=> call is { IsQueryable: true, Arguments.Count: 2 };

		static readonly MethodInfo _buildDistinctByViaRowNumberMethodInfo = MemberHelper.MethodOfGeneric(() => BuildDistinctByViaRowNumber<int>(null!, null!, null!, null!));

		static Expression BuildDistinctByViaRowNumber<T>(ExpressionBuilder builder, IBuildContext sequence, Expression[] partitionPart, (Expression expr, bool descending, Sql.NullsPosition nulls)[] orderByPart)
		{
			var           contextRef = new ContextRefExpression(typeof(IQueryable<T>), new SourceAnchorContext(sequence));
			IQueryable<T> query      = new ExpressionQueryImpl<T>(builder.DataContext, contextRef);

			var rnCall = WindowFunctionHelpers.BuildRowNumber(partitionPart, orderByPart);

			// Without the null alias the columns the window's arguments reach are named after the RowNumber member.
			var resultExpression = ExpressionHelpers.MakeCall((IQueryable<T> q, long rn) =>
					q
						.Select(e => new { Entity = e, RowNumber = Sql.Alias(rn, null!) })
						.Where(e => e.RowNumber == 1)
						.Select(e => e.Entity)
				,
				query.Expression,
				rnCall);

			return resultExpression;
		}

		static readonly MethodInfo _buildDistinctByViaOuterApplyMethodInfo = MemberHelper.MethodOfGeneric(() => BuildDistinctByViaOuterApply<int, int>(null!, null!, null!, null!));

		static Expression BuildDistinctByViaOuterApply<T, TSelector>(ExpressionBuilder builder, Expression nonOrdered, (LambdaExpression lambda, bool isDescending, Sql.NullsPosition nulls)[] orderByPart,
			Expression<Func<T, TSelector>>                                                          selector)
		{
			IQueryable<T> query = new ExpressionQueryImpl<T>(builder.DataContext, nonOrdered);

			if (builder.DataContext.SqlProviderFlags.IsCommonTableExpressionsSupported)
				query = query.AsCte();

			var distinctCall = query
				.Select(selector)
				.Distinct();

			var innerQuery = query.Provider.CreateQuery<T>(WindowFunctionHelpers.ApplyOrderBy(query.Expression, orderByPart));

#pragma warning disable RS0030
			var outerApplyCall = ExpressionHelpers.MakeCall((IQueryable<TSelector> outer, IQueryable<T> inner, Expression<Func<T, TSelector>> sctor) =>
					from o in outer
					from i in inner
						.Where(i => sctor.Compile()(i)!.Equals(o))
						.Take(1)
					select i,
				distinctCall.Expression,
				innerQuery.Expression,
				Expression.Quote(selector)
			);
#pragma warning restore RS0030

			// Exposing Invoke call
			outerApplyCall = Internals.ExposeQueryExpression(builder.DataContext, outerApplyCall);

			var resultExpression = WindowFunctionHelpers.ApplyOrderBy(outerApplyCall, orderByPart);

			return resultExpression;
		}

		protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			var sequenceExpression = methodCall.Arguments[0];
			var selector           = methodCall.Arguments[1].UnwrapLambda();

			BuildSequenceResult                   buildResult;
			IBuildContext                         sequence;
			(Expression expr, bool descending, Sql.NullsPosition nulls)[] captured;
			bool                                  dropped;
			bool                                  droppedInCte;
			bool                                  keptThroughGrouping;

			// Isolate OrderBy state across the *inner* sequence build only. DistinctBy
			// consumes the upstream OrderBy semantically (row-number partition order);
			// the inner registration must not leak to downstream readers. The outer
			// ApplyOrderBy below runs OUTSIDE the scope so OrderByBuilder publishes the
			// result's OrderBy to _currentOrderBy where downstream consumers (e.g. CteUnion)
			// see it.
			using (builder.IsolateOrderBy())
			{
				// OrderByBuilder fires inside the recursive TryBuildSequence and populates
				// _currentOrderBy with prepared bodies tied to the freshly-built sequence's
				// context. Snapshot the entries before the scope disposes.
				buildResult = builder.TryBuildSequence(new BuildInfo(buildInfo, sequenceExpression));
				if (buildResult.BuildContext == null)
				{
					// A non-SQL preceding ordering (e.g. an OrderBy/ThenBy carrying a custom IComparer<T>) has no SQL form,
					// so the sequence build fails with a generic "cannot convert" error. When no SQL-translatable ordering
					// key exists at all, surface the clearer DistinctBy error instead, matching the no-OrderBy case below.
					if (WindowFunctionHelpers.ExtractOrderByPart(sequenceExpression, out _).Length == 0)
						return BuildSequenceResult.Error(sequenceExpression, ErrorHelper.Error_DistinctByRequiresOrderBy);

					return buildResult;
				}

				sequence            = buildResult.BuildContext;
				captured            = builder.CurrentOrderBy is { Count: > 0 } current ? current.ToArray() : [];
				dropped             = builder.IsOrderByDropped;
				droppedInCte        = builder.IsOrderByDroppedInCte;
				keptThroughGrouping = builder.IsOrderByKeptThroughGrouping;
			}

			// A dropped ordering is thrown, not returned: a subquery that fails to build falls back to client-side evaluation
			// (eager loading, AggregateExecute), which would pick an arbitrary row per key instead of the ordered one. Without
			// any ordering every row is a valid choice, so that fallback stays available.
			if (captured.Length == 0)
			{
				if (dropped)
					throw SqlErrorExpression.CreateException(sequenceExpression, droppedInCte ? ErrorHelper.Error_DistinctByOrderingInCte : ErrorHelper.Error_DistinctByRequiresOrderBy);

				return BuildSequenceResult.Error(sequenceExpression, ErrorHelper.Error_DistinctByRequiresOrderBy);
			}

			// On providers that support PostgreSQL-style DISTINCT ON, lower DistinctBy to it directly instead of the
			// ROW_NUMBER() emulation: the key selector becomes the ON list and the sequence's ordering is reordered to
			// lead with those keys. Reuses that sequence (building its expression a second time would leak an extra table
			// reference). Falls through to ROW_NUMBER when the key has no usable SQL form (empty ON list, e.g.
			// DistinctBy(x => 1)).
			if (builder.DataContext.SqlProviderFlags.IsDistinctOnSupported)
			{
				var partitionBody = SequenceHelper.PrepareBody(selector, sequence);
				var keySql        = builder.BuildSqlExpression(sequence, partitionBody, BuildPurpose.Sql, BuildFlags.ForKeys);

				if (SequenceHelper.IsSqlReady(keySql))
				{
					var onExpressions = CollectDistinctOnExpressions(keySql);

					if (onExpressions.Count > 0)
					{
						var distinctOnContext = sequence;

						// DISTINCT ON is evaluated before its query's ORDER BY and LIMIT/OFFSET, and a DISTINCT query keeps its own
						// DISTINCT ON, so such a sequence is selected from rather than extended.
						if (sequence.SelectQuery.IsLimited || sequence.SelectQuery.Select.IsDistinct)
						{
							distinctOnContext = new SubQueryContext(sequence);
							onExpressions     = CollectDistinctOnExpressions(builder.UpdateNesting(distinctOnContext, keySql));
						}

						// The ordering that picks the surviving row then sits below this query (on the limited query, or on a
						// query the sequence wraps), so it is re-translated here from the captured ordering.
						if (distinctOnContext.SelectQuery.OrderBy.IsEmpty)
						{
							if (!AddCapturedOrdering(builder, distinctOnContext, captured, out var skipped))
								throw SqlErrorExpression.CreateException(sequenceExpression, ErrorHelper.Error_DistinctByOrderingInCte);

							if (!skipped)
								ClearConsumedOrderBy(SingleSubQuery(distinctOnContext.SelectQuery), keptThroughGrouping);
						}

						var reordered = ApplyDistinctOn(distinctOnContext.SelectQuery, onExpressions);

						if (buildInfo.IgnoreOrderBy)
							return BuildSequenceResult.FromContext(distinctOnContext);

						var ordering = Array.FindAll(captured, c => CanOrderBy(builder, distinctOnContext, c.expr));

						if (ordering.Length == 0)
							return BuildSequenceResult.FromContext(distinctOnContext);

						// An ORDER BY that already led with the keys returns the rows in the captured order, so the ordering is only
						// published to the consumers above, as OrderByBuilder publishes a re-applied one.
						if (!reordered)
						{
							for (var i = 0; i < ordering.Length; i++)
							{
								builder.RegisterOrderBy(ordering[i].expr, ordering[i].descending, ordering[i].nulls, reset: i == 0);
							}

							return BuildSequenceResult.FromContext(distinctOnContext);
						}

						// Otherwise the DISTINCT ON query is ordered by its keys first, so the captured ordering is re-applied above
						// it, as on the ROW_NUMBER path below.
						var orderByLambdas = new (LambdaExpression lambda, bool isDescending, Sql.NullsPosition nulls)[ordering.Length];
						for (var i = 0; i < ordering.Length; i++)
						{
							orderByLambdas[i] = (BuildOrderByLambda(ordering[i].expr, distinctOnContext.ElementType), ordering[i].descending, ordering[i].nulls);
						}

						var distinctOnRef = new ContextRefExpression(typeof(IQueryable<>).MakeGenericType(distinctOnContext.ElementType), new SourceAnchorContext(distinctOnContext));

						return builder.TryBuildSequence(new BuildInfo(buildInfo, WindowFunctionHelpers.ApplyOrderBy(distinctOnRef, orderByLambdas)));
					}
				}
			}

			if (builder.DataContext.SqlProviderFlags.IsWindowFunctionsSupported)
			{
				// The captured ordering is consumed twice below — as the OVER clause's partition order, and re-applied
				// to the outer result — so the sequence's own OrderBy clause is redundant from here on. Left in place,
				// SqlQueryOrderByOptimizer redistributes it onto the outer query: an emulated NULLS position is not a
				// plain column there, so it gets materialized as an extra projected column and appended as a trailing
				// sort key that merely repeats the leading one. A limited sequence keeps its ordering — there it
				// decides which rows survive, and the optimizer leaves such a sequence alone anyway.
				ClearConsumedOrderBy(sequence.SelectQuery, keptThroughGrouping);

				var partitionBody = SequenceHelper.PrepareBody(selector, sequence);

				var partitionPart = ExpressionHelpers.CollectMembers(partitionBody).Select(m => BuildOnSequence(builder, sequence, m)).ToArray();
				if (partitionPart.Length == 0)
					partitionPart = [Expression.Constant(1)];

				var buildMethod = _buildDistinctByViaRowNumberMethodInfo.MakeGenericMethod(sequence.ElementType);
				var windowOrder = Array.ConvertAll(captured, c => (BuildOnSequence(builder, sequence, c.expr), c.descending, c.nulls));
				var expression  = (Expression)buildMethod.InvokeExt(null, [builder, sequence, partitionPart, windowOrder])!;

				// Re-apply OrderBy on the outer result. The OVER clause's ORDER BY only governs
				// which row in each partition wins rn=1; it doesn't order the surviving rows. The captured expressions, not the
				// window's placeholders, are re-applied: OrderByBuilder publishes them, and a GroupBy above matches them to its keys.
				var orderByLambdas = new (LambdaExpression lambda, bool isDescending, Sql.NullsPosition nulls)[captured.Length];
				for (var i = 0; i < captured.Length; i++)
					orderByLambdas[i] = (BuildOrderByLambda(captured[i].expr, sequence.ElementType), captured[i].descending, captured[i].nulls);

				expression = WindowFunctionHelpers.ApplyOrderBy(expression, orderByLambdas);

				return builder.TryBuildSequence(new BuildInfo(buildInfo, expression));
			}

			// Rare case when outer apply is supported and window functions are not.
			// The helper builds an expression tree that re-emits OrderBy as method calls,
			// so we synthesize lambdas from captured prepared bodies (replacing the matching
			// ContextRefExpression with the lambda parameter).
			if (builder.DataContext.SqlProviderFlags.IsOuterApplyJoinSupportsCondition && buildInfo.Parent == null)
			{
				var orderByLambdas = new (LambdaExpression lambda, bool isDescending, Sql.NullsPosition nulls)[captured.Length];
				for (var i = 0; i < captured.Length; i++)
					orderByLambdas[i] = (BuildOrderByLambda(captured[i].expr, sequence.ElementType), captured[i].descending, captured[i].nulls);

				var elementType = selector.Parameters[0].Type;

				var buildMethod = _buildDistinctByViaOuterApplyMethodInfo.MakeGenericMethod(elementType, selector.Body.Type);

				var expression = (Expression)buildMethod.InvokeExt(null, [builder, sequenceExpression, orderByLambdas, selector])!;

				buildResult = builder.TryBuildSequence(new BuildInfo(buildInfo, expression));
				return buildResult;
			}

			return BuildSequenceResult.NotSupported();
		}

		/// <summary>
		/// Anchors the already-built source sequence for the ROW_NUMBER rewrite. Re-entering
		/// <c>TryBuildSequence</c> with a bare <see cref="ContextRefExpression"/> resolves it through
		/// <see cref="ProjectFlags.Subquery"/> first, and <see cref="SubQueryContext.MakeExpression"/> answers
		/// that with a reference to its own inner context — repeatedly, until the reference names the innermost
		/// table context. Everything the peeled wrappers carried is then lost (a preceding <c>Where</c> above
		/// all), and the OVER-clause placeholders captured against them are left dangling, which surfaces as
		/// "Table not found for '...'" at SQL-build time.
		/// <para>
		/// The descend must not be suppressed in <see cref="SubQueryContext"/> itself: it is what decides which
		/// query an aggregate is attached to, and short-circuiting it moves a grouping aggregate into a
		/// correlated subquery while its arguments stay bound to the outer grouped query — invalid SQL for
		/// ordered-set aggregates (<c>PERCENTILE_DISC ... WITHIN GROUP (ORDER BY &lt;non-grouped column&gt;)</c>).
		/// Hence the anchor is applied here, at the only re-entry site that hands back a reference to an
		/// already-built sequence, rather than globally.
		/// </para>
		/// </summary>
		sealed class SourceAnchorContext : PassThroughContext
		{
			public SourceAnchorContext(IBuildContext context) : base(context)
			{
			}

			public override Expression MakeExpression(Expression path, ProjectFlags flags)
			{
				if (flags.IsSubquery() && SequenceHelper.IsSameContext(path, this))
					return path;

				return base.MakeExpression(path, flags);
			}

			public override IBuildContext Clone(CloningContext context)
			{
				return new SourceAnchorContext(context.CloneContext(Context));
			}
		}

		/// <summary>
		/// Wraps a prepared body captured by <see cref="OrderByBuilder"/> as a lambda usable by
		/// <c>WindowFunctionHelpers.ApplyOrderBy</c>. The body's <see cref="ContextRefExpression"/>s
		/// are left intact — they resolve through the surrounding build chain at SQL-generation time.
		/// The lambda parameter is unused.
		/// </summary>
		static LambdaExpression BuildOrderByLambda(Expression body, Type elementType)
		{
			var param = Expression.Parameter(elementType, "x");
			return Expression.Lambda(body, param);
		}

		// Resolves a window argument against the built sequence, so it reads the sequence's own column (a grouped aggregate
		// included). Left as an expression, it is re-entered through the context chain, which rebuilds an aggregate as a
		// correlated subquery over the ROW_NUMBER query's source; once another argument forces the window's arguments into
		// that source, the subquery references the derived table it sits in.
		static Expression BuildOnSequence(ExpressionBuilder builder, IBuildContext sequence, Expression expr)
		{
			var sql = builder.BuildSqlExpression(sequence, expr, BuildPurpose.Sql, BuildFlags.ForKeys);
			return sql is SqlPlaceholderExpression ? sql : expr;
		}

		// Clears the ORDER BY of a query the DistinctBy re-applies the captured ordering above and, when the captured ordering
		// is the one a GroupBy kept, of the single-source queries below that grouping, where it still sits: the optimizer would
		// lift each one again as a duplicate sort key. Any other ORDER BY below is an earlier ordering the captured one reset,
		// which the optimizer lifts as a tie-breaker, so it stays. Stops where the ordering decides which rows survive (a
		// limited or a DISTINCT ON query) and at an aggregation that needs its source ordered.
		static void ClearConsumedOrderBy(SelectQuery? query, bool keptThroughGrouping)
		{
			var isTop         = true;
			var belowGrouping = false;

			while (query != null && !query.IsLimited && !query.HasSetOperators && !query.Select.IsDistinct)
			{
				var isAggregation = QueryHelper.IsAggregationQuery(query, out var needsOrderBy);
				if (isAggregation && needsOrderBy)
					return;

				if (isTop || belowGrouping && keptThroughGrouping)
					query.OrderBy.Items.Clear();

				belowGrouping |= isAggregation || !query.Select.GroupBy.IsEmpty;
				isTop          = false;
				query          = SingleSubQuery(query);
			}
		}

		static SelectQuery? SingleSubQuery(SelectQuery query)
		{
			return query.From.Tables is [{ Joins.Count: 0, Source: SelectQuery subQuery }] ? subQuery : null;
		}

		static List<ISqlExpression> CollectDistinctOnExpressions(Expression keySql)
		{
			return ExpressionBuilder.CollectDistinctPlaceholders(keySql, false)
				.Select(static p => p.Sql)
				.Where(static s => !QueryHelper.IsConstant(s))
				.ToList();
		}

		// An entry anchored above the DISTINCT ON query (an outer-correlated key) is constant per row and skipped. One anchored
		// below it (inside a CTE body) cannot be lifted, and without it the surviving row is arbitrary, so it is reported:
		// returns false when such an entry was met. skipped reports an entry left out, so the ordering added is not the whole one.
		static bool AddCapturedOrdering(ExpressionBuilder builder, IBuildContext context, (Expression expr, bool descending, Sql.NullsPosition nulls)[] captured, out bool skipped)
		{
			var orderBy = context.SelectQuery.OrderBy;
			var below   = default(GroupByBuilder.QuerySources);

			skipped = false;

			foreach (var (expr, descending, nulls) in captured)
			{
				var orderSql = builder.BuildSqlExpression(context, expr, BuildPurpose.Sql, BuildFlags.ForKeys);

				foreach (var placeholder in ExpressionBuilder.CollectDistinctPlaceholders(orderSql, false))
				{
					if (QueryHelper.IsConstant(placeholder.Sql))
						continue;

					if (placeholder.SelectQuery == context.SelectQuery)
					{
						orderBy.Expr(placeholder.Sql, descending, false, nulls);
						continue;
					}

					below ??= new GroupByBuilder.QuerySources(context.SelectQuery);

					if (placeholder.SelectQuery != null && below.Queries.Contains(placeholder.SelectQuery))
						return false;

					skipped = true;
				}
			}

			return true;
		}

		// The same reach as AddCapturedOrdering, for a whole entry: an ordering the DISTINCT ON query cannot reach is not
		// re-applied above it.
		static bool CanOrderBy(ExpressionBuilder builder, IBuildContext context, Expression orderExpr)
		{
			var orderSql     = builder.BuildSqlExpression(context, orderExpr, BuildPurpose.Sql, BuildFlags.ForKeys);
			var placeholders = ExpressionBuilder.CollectDistinctPlaceholders(orderSql, false).FindAll(static p => !QueryHelper.IsConstant(p.Sql));

			return placeholders.Count > 0 && placeholders.TrueForAll(p => p.SelectQuery == context.SelectQuery);
		}

		// PostgreSQL/DuckDB require ORDER BY to begin with the DISTINCT ON expressions. Move (or synthesize) the ON
		// keys to the front of the existing OrderBy, preserving the user's ordering for the remaining keys, then mark
		// the select clause as DISTINCT ON. Returns whether the OrderBy did not already lead with the keys.
		static bool ApplyDistinctOn(SelectQuery selectQuery, List<ISqlExpression> onExpressions)
		{
			var items   = selectQuery.OrderBy.Items;
			var leading = new List<SqlOrderByItem>(onExpressions.Count);

			foreach (var on in onExpressions)
			{
				var existing = items.Find(i => i.Expression.Equals(on));
				leading.Add(existing ?? new SqlOrderByItem(on, false, false, Sql.NullsPosition.None));
			}

			var tail = items.FindAll(i => !onExpressions.Exists(on => on.Equals(i.Expression)));

			var reordered = leading.Count > items.Count;
			for (var i = 0; !reordered && i < leading.Count; i++)
			{
				reordered = !ReferenceEquals(leading[i], items[i]);
			}

			items.Clear();
			items.AddRange(leading);
			items.AddRange(tail);

			selectQuery.Select.IsDistinct = true;
			selectQuery.Select.DistinctOn = onExpressions;

			return reordered;
		}
	}
}

#endif
