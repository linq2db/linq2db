using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Internal.Linq.Builder
{
	[BuildsMethodCall(nameof(LinqExtensions.AggregateExecute))]
	sealed class AggregateExecuteBuilder : MethodCallBuilder
	{
		public static bool CanBuildMethod(MethodCallExpression call, BuildInfo info, ExpressionBuilder _)
			=> call.IsQueryable;

		protected override BuildSequenceResult BuildMethodCall(ExpressionBuilder builder, MethodCallExpression methodCall, BuildInfo buildInfo)
		{
			var sequenceExpression = methodCall.Arguments[0];
			var sequenceArgument = builder.BuildAggregationRootExpression(sequenceExpression);

			AggregateRootContext? aggregateRootContext = null;
			IBuildContext? sequence            = null;
			IBuildContext? placeholderSequence = null;
			var            isSimple            = false;

			if (buildInfo.IsSubQuery)
			{
				var aggregationExpr = builder.BuildAggregationRootExpression(buildInfo.Expression);

				if (aggregationExpr is ContextRefExpression { BuildContext: GroupByBuilder.GroupByContext groupByContext })
				{
					isSimple            = true;
					sequence            = groupByContext;
					placeholderSequence = groupByContext.SubQuery;
				}
				else
				{
					sequence = null;
				}
			}

			// Aggregate's source is an independent sub-sequence — isolate its OrderBy so it
			// doesn't leak into outer state consumed by CteUnion's parent RN OVER (ORDER BY ...).
			using var orderByIsolation = builder.IsolateOrderBy();

			var lambda = methodCall.Arguments[1].UnwrapLambda();

			if (sequence == null)
			{
				if (MoveFiltersToSource(ref sequenceExpression, ref lambda))
					sequenceArgument = builder.BuildAggregationRootExpression(sequenceExpression);

				var buildResult = builder.TryBuildSequence(new BuildInfo(buildInfo, sequenceArgument, new SelectQuery()) { CreateSubQuery = true });

				if (buildResult.BuildContext == null)
					return buildResult;

				sequence = new SubQueryContext(buildResult.BuildContext);

				// Force initialization of sequence
				_ = builder.BuildSqlExpression(buildInfo.Parent, SequenceHelper.CreateRef(sequence), BuildPurpose.Sql, buildFlags: BuildFlags.ForKeys);

				aggregateRootContext = new AggregateRootContext(sequence, sequenceExpression);
				sequence             = aggregateRootContext;
				placeholderSequence  = sequence;
			}

			var aggregateBody = SequenceHelper.PrepareBody(lambda, sequence);

			var translated = builder.BuildSqlExpression(placeholderSequence, aggregateBody);

			if (aggregateRootContext?.FallbackExpression != null)
			{
				// Fallback chaining to allow other builders to process the method call
				var buildResult = builder.TryBuildSequence(new BuildInfo(buildInfo, aggregateRootContext.FallbackExpression, new SelectQuery()));
				return buildResult;
			}

			if (translated is MarkerExpression { MarkerType: MarkerType.AggregationFallback } marker)
			{
				if (ExpressionEqualityComparer.Instance.Equals(marker.InnerExpression, aggregateBody))
					return BuildSequenceResult.Error(methodCall, "Circular fallback generated");
				// Fallback chaining to allow other builders to process the method call
				return builder.TryBuildSequence(new BuildInfo(buildInfo, marker.InnerExpression));
			}

			SqlPlaceholderExpression?                                 translatedPlaceholder = null;
			Func<Expression, Expression>?                             materializationCheck  = null;
			Func<SqlPlaceholderExpression, SqlPlaceholderExpression>? sqlRewriter           = null;

			if (translated is SqlPlaceholderExpression placeholder)
			{
				translatedPlaceholder = placeholder;
			}
			else if (translated is SqlAggregateLifterExpression sqlAggregateLifter)
			{
				translatedPlaceholder = sqlAggregateLifter.InnerExpression as SqlPlaceholderExpression;
				materializationCheck  = sqlAggregateLifter.MaterializationCheck;
				sqlRewriter           = sqlAggregateLifter.SqlRewriter;
			}

			if (translatedPlaceholder == null)
			{
				if (translated is SqlErrorExpression)
					return BuildSequenceResult.Error(translated);
				return BuildSequenceResult.Error(methodCall);
			}

			var context = new AggregateExecuteContext(sequenceExpression, sequence, lambda.Body.Type)
			{
				Placeholder          = translatedPlaceholder,
				MaterializationCheck = materializationCheck,
				SqlRewriter          = sqlRewriter,
				OuterJoinParentQuery = isSimple ? null : buildInfo.Parent?.SelectQuery,
			};

			return BuildSequenceResult.FromContext(context);

		}

		// Without groups, a condition on the rows of the aggregate selects the rows to read. Left in the body, it becomes a part
		// of the aggregate (FILTER, CASE), and the database reads every row of the source.
		static bool MoveFiltersToSource(ref Expression sequence, ref LambdaExpression aggregate)
		{
			// The body has to be the aggregate itself. What surrounds an aggregate can be decided without it, and a query left
			// with no aggregate returns no row when nothing matches. A LINQ operator, such as Any, needs no aggregate either.
			if (aggregate.Body.UnwrapConvert() is not MethodCallExpression { IsQueryable: false } call)
				return false;

			var reordered = call.Update(call.Object, call.Arguments.Select(FilterBeforeSort));
			var body      = aggregate.Body.Replace(call, reordered);

			var param    = aggregate.Parameters[0];
			var filtered = reordered.Arguments
				.Select(a => FindFilteredSource(a, param))
				.FirstOrDefault(a => a != null);

			if (filtered == null)
				return false;

			// The condition itself, or another argument, reads the rows without the condition.
			if (body.GetCount(param, static (p, e) => e == p) != 1)
				return false;

			var elementType = TypeHelper.GetEnumerableElementType(filtered.Type);
			var newParam    = Expression.Parameter(typeof(IEnumerable<>).MakeGenericType(elementType), param.Name);
			var newSequence = filtered.Replace(param, BuildExpressionUtils.EnsureEnumerableType(sequence, param.Type));

			sequence  = BuildExpressionUtils.EnsureQueryable(newSequence, elementType);
			aggregate = Expression.Lambda(body.Replace(filtered, BuildExpressionUtils.EnsureEnumerableType(newParam, filtered.Type)), newParam);

			return true;
		}

		// A condition after a sort selects the same rows before it, and there it can leave the body.
		static Expression FilterBeforeSort(Expression sequence)
		{
			if (sequence is not MethodCallExpression { IsQueryable: true, Arguments: [var source, ..] } call)
				return sequence;

			source = FilterBeforeSort(source);

			// A user's own Where may take only sorted rows.
			if (call is { IsBuiltInQueryable: true, Method.Name: nameof(Queryable.Where) }
				&& call.Arguments[1].Unwrap() is LambdaExpression { Parameters.Count: 1 }
				&& source is MethodCallExpression { IsQueryable: true, IsOrderByMethodName: true } sort)
			{
				var filtered = FilterBeforeSort(call.Update(call.Object, [sort.Arguments[0], .. call.Arguments.Skip(1)]));

				// A condition over a base type returns rows the sort cannot take.
				if (sort.Method.GetParameters()[0].ParameterType.IsAssignableFrom(filtered.Type))
					return sort.Update(sort.Object, [filtered, .. sort.Arguments.Skip(1)]);
			}

			return call.Update(call.Object, [source, .. call.Arguments.Skip(1)]);
		}

		/// <summary>
		/// Returns <paramref name="source"/> with the conditions and projections over it, up to the last condition, or
		/// <see langword="null"/> when <paramref name="argument"/> has no condition that can be separated.
		/// </summary>
		static Expression? FindFilteredSource(Expression argument, ParameterExpression source)
		{
			var current = argument.UnwrapConvert();

			while (current is MethodCallExpression { IsQueryable: true } call && (call.IsAllowedAggregationMethodName || IsSequenceCast(call)))
			{
				if (call.Method.Name is nameof(Queryable.Where)
					&& call.Arguments[1].Unwrap() is LambdaExpression predicate
					&& !IsNullCheck(predicate)
					&& IsRowByRow(call.Arguments[0]))
				{
					return call;
				}

				current = call.Arguments[0].UnwrapConvert();
			}

			return null;

			// A sort stays in the body: moved to the source, it becomes a sub-query, and the aggregate loses the order.
			bool IsRowByRow(Expression sequence)
			{
				sequence = sequence.UnwrapConvert();

				return sequence == source
					|| sequence is MethodCallExpression { IsQueryable: true } call
						&& (call.Method.Name is nameof(Queryable.Where) or nameof(Queryable.Select) || IsSequenceCast(call))
						&& IsRowByRow(call.Arguments[0]);
			}

			static bool IsSequenceCast(MethodCallExpression call)
			{
				return call.Method.Name is nameof(Queryable.AsQueryable) or nameof(Enumerable.AsEnumerable);
			}

			// The aggregates skip NULL, and most of their translators drop such a condition.
			static bool IsNullCheck(LambdaExpression predicate)
			{
				return predicate.Body.Unwrap() is BinaryExpression { NodeType: ExpressionType.NotEqual } binary
					&& ((binary.Left.Unwrap()  == predicate.Parameters[0] && binary.Right.IsNullValue)
					||  (binary.Right.Unwrap() == predicate.Parameters[0] && binary.Left.IsNullValue));
			}
		}

		public sealed class AggregateRootContext : PassThroughContext
		{
			public Expression  SequenceExpression { get; }
			public Expression? FallbackExpression { get; set; }

			public AggregateRootContext(IBuildContext context, Expression sequenceExpression) : base(context)
			{
				SequenceExpression = sequenceExpression;
			}

			public override IBuildContext Clone(CloningContext context)
			{
				return new AggregateRootContext(context.CloneContext(Context), context.CloneExpression(SequenceExpression));
			}

			public override Expression MakeExpression(Expression path, ProjectFlags flags)
			{
				if (flags.IsAggregationRoot() || flags.IsRoot() || flags.IsTraverse() || flags.IsSubquery())
					return path;

				return base.MakeExpression(path, flags);
			}

			public override IBuildContext? GetContext(Expression expression, BuildInfo buildInfo)
			{
				if (!buildInfo.IsSubQuery)
					return this;

				if (buildInfo.IsAggregation && !buildInfo.CreateSubQuery)
					return this;

				if (!SequenceHelper.IsSameContext(expression, this))
					return null;

				var expr = SequenceExpression;

				var parentContext = buildInfo.Parent ?? this;

				expr = Builder.UpdateNesting(parentContext, expr);

				var buildResult = Builder.TryBuildSequence(new BuildInfo(buildInfo, expr) { IsAggregation = false, CreateSubQuery = false});

				return buildResult.BuildContext;
			}

			public void SetFallback(Expression expression)
			{
				FallbackExpression = expression;
			}
		}

		sealed class AggregateExecuteContext : PassThroughContext
		{
			public Expression SequenceExpression { get; }

			public AggregateExecuteContext(
				Expression    sequenceExpression,
				IBuildContext sequence,
				Type          returnType)
				: base(sequence, sequence.SelectQuery)
			{
				SequenceExpression = sequenceExpression;
				_returnType        = returnType;
			}

			readonly Type _returnType;

			public SqlPlaceholderExpression Placeholder = null!;
			public SelectQuery? OuterJoinParentQuery { get; set; }

			SqlJoinedTable? _joinedTable;

			public override void SetRunQuery<T>(Query<T> query, Expression expr)
			{
				var mapper = Builder.BuildMapper<object>(SelectQuery, expr);

				QueryRunner.SetRunQuery(query, mapper);
			}

			public override Type ElementType => _returnType;

			public void InitJoin()
			{
				if (OuterJoinParentQuery != null)
				{
					CreateWeakOuterJoin(OuterJoinParentQuery, SelectQuery);
				}
			}

			void CreateWeakOuterJoin(SelectQuery parentQuery, SelectQuery selectQuery)
			{
				if (_joinedTable == null)
				{
					var join = selectQuery.OuterApply();
					join.JoinedTable.IsWeak = true;

					_joinedTable = join.JoinedTable;

					SqlTableSource tableSource;

					if (parentQuery.From.Tables.Count == 0)
					{
						tableSource = new SqlTableSource(new SelectQuery(), null);
						parentQuery.From.Tables.Add(tableSource);
					}
					else
					{
						tableSource = parentQuery.From.Tables[0];
					}

					tableSource.Joins.Add(join.JoinedTable);

					Placeholder = Builder.UpdateNesting(parentQuery, Placeholder);

					// Apply the SQL-side rewriter AFTER UpdateNesting has promoted the inner aggregate
					// to a parent-side column reference. This is the hook for non-nullable Sum and
					// StringJoin family aggregates → COALESCE(<lifted-col>, default), keeping the bare
					// aggregate in the inner SQL tree (intact for ClickHouse-style provider validation
					// and for DefaultIfEmpty's downstream CASE injection) and only adding COALESCE on
					// the lifted reference. The C# MaterializationCheck (Min/Max/Avg CheckNullValue)
					// is preserved — it runs during materialization.
					if (SqlRewriter != null)
					{
						Placeholder = SqlRewriter(Placeholder);
						SqlRewriter = null;
					}
				}
			}

			public override Expression MakeExpression(Expression path, ProjectFlags flags)
			{
				if (flags.IsRoot() || flags.IsTraverse() || flags.IsAggregationRoot())
					return path;

				InitJoin();

				Expression result;

				if (flags.IsExpression() && MaterializationCheck != null)
				{
					result = MaterializationCheck(Placeholder);
				}
				else
				{
					result = Placeholder;

					// ite means that this context was created during aggregation function translation
					if (Placeholder.Sql is SqlValue)
					{
						result = base.MakeExpression(path, flags);
					}
				}

				return result;
			}

			public override IBuildContext Clone(CloningContext context)
			{
				return new AggregateExecuteContext(context.CloneExpression(SequenceExpression), context.CloneContext(Context), ElementType)
				{
					Placeholder          = context.CloneExpression(Placeholder),
					OuterJoinParentQuery = context.CloneElement(OuterJoinParentQuery),
					_joinedTable         = context.CloneElement(_joinedTable),
					MaterializationCheck = MaterializationCheck,
					SqlRewriter          = SqlRewriter,
				};
			}

			public override IBuildContext? GetContext(Expression expression, BuildInfo buildInfo)
			{
				return null;
			}

			public override bool IsSingleElement => true;

			public Func<Expression, Expression>?                             MaterializationCheck { get; set; }
			public Func<SqlPlaceholderExpression, SqlPlaceholderExpression>? SqlRewriter          { get; set; }
		}

	}
}
