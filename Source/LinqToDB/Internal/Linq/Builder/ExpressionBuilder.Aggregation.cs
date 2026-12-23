using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Reflection;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;

using static LinqToDB.Internal.Linq.Builder.AggregateExecuteBuilder;

namespace LinqToDB.Internal.Linq.Builder
{
	partial class ExpressionBuilder
	{
		sealed class AggregationContext : IAggregationContext
		{
			public ContextRefExpression?                    RootContext       { get; init; }
			public ParameterExpression?                     ValueParameter    { get; init; }
			public Expression[]?                            FilterExpressions { get; init; }
			public Expression?                              ValueExpression   { get; init; }
			public Expression[]?                            Items             { get; init; }
			public ITranslationContext.OrderByInformation[] OrderBy           { get; init; } = [];
			public bool                                     IsDistinct        { get; init; }
			public bool                                     IsGroupBy         { get; init; }
			public bool                                     IsEmptyGroupBy    { get; init; }
			public ContextRefExpression?                    SqlContext        { get; init; }
			public SelectQuery?                             SelectQuery       => SqlContext?.BuildContext.SelectQuery;
			public SelectQuery?                             GroupingQuery     { get; init; }
			public IReadOnlyList<SelectQuery>               ConsumerQueries   { get; init; } = [];
			public bool                                     ReadsOutsideGroup { get; private set; }
			public List<SqlJoinedTable>                     OutsideJoins      { get; } = [];

			public bool TranslateExpression(Expression expression, [NotNullWhen(true)] out ISqlExpression? sql, [NotNullWhen(false)] out SqlErrorExpression? error)
			{
				error = null;
				sql = null;

				if (SqlContext == null)
				{
					error = SqlErrorExpression.EnsureError(expression);
					return false;
				}

				var builder = SqlContext.BuildContext.Builder;

				var contextToUse          = SqlContext.BuildContext;
				var expressionToTranslate = expression;

				if (expression is ContextRefExpression { BuildContext: GroupByBuilder.GroupByContext groupByContext })
				{
					expressionToTranslate = SequenceHelper.CreateRef(groupByContext.Element);
				}
				else if (RootContext?.BuildContext is GroupByBuilder.GroupByContext rootGroup)
				{
					contextToUse = rootGroup.Element;
				}

				var groupJoins = IsGroupBy && SelectQuery != null ? GetJoins(SelectQuery) : null;

				var translated = builder.BuildSqlExpression(contextToUse, expressionToTranslate);

				if (translated is not SqlPlaceholderExpression placeholder)
				{
					error = SqlErrorExpression.EnsureError(expression);
					return false;
				}

				// A plain-mode item is an operand of the function; an aggregate's input is built with the scope cleared.
				sql = builder.ReadAsTheReaderReads(expression, placeholder).Sql;

				if (sql is SqlSearchCondition)
				{
					var optimizer         = new SqlExpressionOptimizerVisitor(true);
					var evaluationContext = new EvaluationContext();
					var nullability       = NullabilityContext.GetContext(SqlContext?.BuildContext.SelectQuery);
					var optimized         = optimizer.Optimize(evaluationContext, nullability, builder.DataOptions, contextToUse.MappingSchema, sql, true, true);
					sql = (ISqlExpression)optimized;
				}

				if (groupJoins != null)
				{
					// A subquery of the input is joined to the query of the grouping, and the input holds its column only.
					var inputJoins = GetJoins(SelectQuery!)
						.Except(groupJoins, QueryElement.ReferenceComparer)
						.Cast<SqlJoinedTable>()
						.ToList();

					OutsideJoins.AddRange(inputJoins.Where(join => !IsComputedInGroup(join, inputJoins)));

					if (OutsideJoins.Count > 0 || !IsComputedInGroup(sql, inputJoins) || QueryHelper.IsDependsOnSources(sql, builder._groupRowsSubQueries))
						ReadsOutsideGroup = true;
				}

				return true;
			}

			static List<SqlJoinedTable> GetJoins(SelectQuery query)
			{
				return QueryHelper.EnumerateAccessibleTableSources(query)
					.SelectMany(source => source.Joins)
					.ToList();
			}

			// Whether the grouping's query can compute an input of its aggregate, or a subquery of that input, row by row. It cannot
			// when that reads a column of the query, such as another of its aggregates, or of `GroupingQuery` over it (the key of
			// a joined grouping), or a source joined beside it that the grouping does not read already, before or after `GroupBy`
			// (`GroupingQuery` holds a `Where` over the groups; null when the provider has no lateral join to correlate the
			// grouping by). A query it is nested in is read as a correlation.
			bool IsComputedInGroup(IQueryElement input, List<SqlJoinedTable> inputJoins)
			{
				var groupQuery = SelectQuery!;

				if (QueryHelper.IsDependsOnSource(input, groupQuery))
					return false;

				HashSet<ISqlTableSource>? inside = null;

				foreach (var source in ConsumerQueries.SelectMany(QueryHelper.EnumerateAccessibleSources))
				{
					if (!QueryHelper.IsDependsOnSource(input, source))
						continue;

					inside ??= new HashSet<ISqlTableSource>(groupQuery.Select.From.Tables.SelectMany(QueryHelper.EnumerateAccessibleSources), QueryElement.ReferenceComparer);

					// The columns of the grouping's query and the joins of the input say nothing here: they come from the aggregates
					// being decided.
					if (!inside.Contains(source) && (GroupingQuery == null || ReferenceEquals(source, GroupingQuery) || !QueryHelper.IsDependsOnSource(GroupingQuery, source, [groupQuery.Select, .. inputJoins])))
						return false;
				}

				return true;
			}

			public LambdaExpression SimplifyEntityLambda(LambdaExpression lambda, int parameterIndex)
			{
				if (RootContext == null)
					throw new InvalidOperationException("Root context is not set for aggregation function.");

				var onContext = RootContext;

				if (IsGroupBy && onContext.BuildContext is GroupByBuilder.GroupByContext groupBy)
				{
					onContext = SequenceHelper.CreateRef(groupBy.Element);
				}

				var paramToReplace = lambda.Parameters[parameterIndex];
				var newBody = lambda.Body.Transform(e =>
				{
					if (e == paramToReplace)
					{
						var contextTyped = onContext.WithType(e.Type);
						return contextTyped;
					}

					return e;
				});

				var newParameters = lambda.Parameters.ToList();
				newParameters.RemoveAt(parameterIndex);

				return Expression.Lambda(newBody, newParameters);
			}

			public bool TranslateLambdaExpression(LambdaExpression lambdaExpression, [NotNullWhen(true)] out ISqlExpression? sql, [NotNullWhen(false)] out SqlErrorExpression? error)
			{
				error = null;
				sql = null;
				if (RootContext == null)
				{
					error = SqlErrorExpression.EnsureError(lambdaExpression);
					return false;
				}

				var newLambda = SimplifyEntityLambda(lambdaExpression, 0);

				return TranslateExpression(newLambda.Body, out sql, out error);
			}
		}

		public Expression? BuildArrayAggregationFunction(
			int                                                       sequenceExpressionIndex,
			Expression                                                functionExpression,
			ITranslationContext.AllowedAggregationOperators           allowedOperations,
			Func<IAggregationContext, BuildAggregationFunctionResult> functionFactory)
		{
			if (_buildVisitor.BuildContext == null)
				return null;

			List<Expression>?                             filterExpression = null;
			List<ITranslationContext.OrderByInformation>? orderBy          = null;
			bool                                          isDistinct       = false;
			bool                                          isGroupBy        = false;
			bool                                          isEmptyGroupBy   = false;

			List<MethodCallExpression>? chain = null;

			var current = ((MethodCallExpression)functionExpression).Arguments[sequenceExpressionIndex].UnwrapConvert();

			NewArrayExpression?   newArrayExpression = null;

			var orderDefined = false;

			while (true)
			{
				if (current is NewArrayExpression newArray)
				{
					newArrayExpression = (NewArrayExpression?)BuildTraverseExpression(newArray);
					break;
				}

				if (current is MethodCallExpression { IsQueryable: true } methodCall)
				{
					if (methodCall.Method.Name is nameof(Queryable.AsQueryable) or nameof(Enumerable.AsEnumerable))
					{
						current = methodCall.Arguments[0];
						continue;
					}

					if (methodCall.IsAllowedAggregationMethodName)
					{
						current = methodCall.Arguments[0];

						if (methodCall.IsOrderByMethodName)
						{
							if (orderDefined)
								continue;
							if (methodCall.Method.Name.StartsWith(nameof(Queryable.OrderBy), StringComparison.Ordinal))
								orderDefined = true;
						}

						chain ??= new List<MethodCallExpression>();
						chain.Add(methodCall);
						continue;
					}
				}

				break;
			}

			if (newArrayExpression == null)
			{
				return null;
			}

			var         arrayElements          = newArrayExpression.Expressions.ToArray();
			var         valueParameter         = Expression.Parameter(arrayElements[0].Type.GetElementType() ?? arrayElements[0].Type, "e");
			Expression? currentValueExpression = valueParameter;

			if (chain != null)
			{
				for (int i = chain.Count - 1; i >= 0; i--)
				{
					var method = chain[i];

					if (method is { IsQueryable: true, Method.Name: nameof(Queryable.Distinct) })
					{
						if (!IsAllowedOperation(
							allowedOperations,
							ITranslationContext.AllowedAggregationOperators.Distinct
						))
						{
							return null;
						}

						// Distinct should be the first method in the chain
						if (i != 0)
						{
							var orderByCount = chain.Take(i).Count(m => m is { IsQueryable: true, IsOrderByMethodName: true });

							if (i != orderByCount)
								return null;
						}

						isDistinct = true;
					}
					else if (method is { IsQueryable: true, Method.Name: nameof(Queryable.Select) })
					{
						// do not support complex projections
						if (method.Arguments.Count != 2)
						{
							return null;
						}

						var lambda = method.Arguments[1].UnwrapLambda();
						currentValueExpression = lambda.GetBody(currentValueExpression);

					}
					else if (method is { IsQueryable: true, Method.Name: nameof(Queryable.Where) })
					{
						if (!IsAllowedOperation(
							allowedOperations,
							ITranslationContext.AllowedAggregationOperators.Filter
						))
						{
							return null;
						}

						var lambda = method.Arguments[1].UnwrapLambda();
						var filter = lambda.GetBody(currentValueExpression);

						filterExpression ??= new List<Expression>();
						filterExpression.Add(filter);
					}
					else if (method is { IsQueryable: true, IsOrderByMethodName: true })
					{
						if (!IsAllowedOperation(
							allowedOperations,
							ITranslationContext.AllowedAggregationOperators.OrderBy
						))
						{
							return null;
						}

						var lambda            = method.Arguments[1].UnwrapLambda();
						var orderByExpression = lambda.GetBody(currentValueExpression);

						orderBy ??= new List<ITranslationContext.OrderByInformation>();

						orderBy.Add(new ITranslationContext.OrderByInformation(
							orderByExpression.UnwrapConvert(),
							method.Method.Name is nameof(Queryable.OrderByDescending) or nameof(Queryable.ThenByDescending),
							GetAggregateOrderByNulls(method)
						));
					}
					else
					{
						return null;
					}
				}
			}

			var sqlContext = _buildVisitor.BuildContext;
			var rootContext = SequenceHelper.CreateRef(sqlContext);

			var aggregationInfo = new AggregationContext
			{
				RootContext       = rootContext,
				SqlContext        = rootContext,
				FilterExpressions = filterExpression?.ToArray(),
				ValueParameter    = valueParameter,
				ValueExpression   = null,
				Items             = arrayElements,
				OrderBy           = orderBy?.ToArray() ?? [],
				IsDistinct        = isDistinct,
				IsGroupBy         = isGroupBy,
				IsEmptyGroupBy    = isEmptyGroupBy,
			};

			if (sqlContext == null)
				return null;

			var result = functionFactory(aggregationInfo);
			if (result.SqlExpression != null)
			{
				var alias       = _buildVisitor.Alias ?? (functionExpression as MethodCallExpression)?.Method.Name;
				var placeholder = CreatePlaceholder(sqlContext, result.SqlExpression, functionExpression, functionExpression.Type, alias : alias);

				return WrapAggregateResult(placeholder, result, aggregationInfo);
			}

			return result.ErrorExpression;
		}

		// Determines the requested NULLS position for an aggregate ORDER BY key: an explicit Sql.NullsPosition
		// overload (identified by its 3rd parameter type — the BCL 3-arg OrderBy overload takes IComparer), otherwise
		// the configured DefaultNullsPosition. The position is later dropped for non-nullable keys (SQL-level check
		// in AggregateFunctionBuilder), so it is a no-op when the ordering expression cannot be null.
		Sql.NullsPosition GetAggregateOrderByNulls(MethodCallExpression method)
		{
			var prms = method.Method.GetParameters();
			if (prms.Length == 3 && prms[2].ParameterType == typeof(Sql.NullsPosition))
				return (Sql.NullsPosition)EvaluateExpression(method.Arguments[2])!;

			return DataOptions.SqlOptions.DefaultNullsPosition;
		}

		static Expression WrapAggregateResult(SqlPlaceholderExpression placeholder, BuildAggregationFunctionResult result, AggregationContext info)
		{
			var sqlRewriter          = result.SqlRewriter;
			var materializationCheck = result.MaterializationCheck;

			// Grouped aggregates have no OUTER APPLY lift — there is no later hook for SqlRewriter,
			// so apply the SQL rewrite eagerly (the wrapped placeholder takes SqlRewriter's place
			// in the GROUP BY projection). Non-grouped aggregates leave SqlRewriter on the wrapper
			// so AggregateExecuteContext can invoke it after UpdateNesting lifts the placeholder.
			if (info.IsGroupBy && sqlRewriter != null)
			{
				placeholder = sqlRewriter(placeholder);
				sqlRewriter = null;
			}

			if (materializationCheck == null && sqlRewriter == null)
				return placeholder;

			return new SqlAggregateLifterExpression(placeholder, materializationCheck, sqlRewriter);
		}

		private static bool IsAllowedOperation(
			ITranslationContext.AllowedAggregationOperators allowedOperations,
			ITranslationContext.AllowedAggregationOperators operation
		)
		{
			return allowedOperations.HasFlag(operation);
		}

		sealed class UnwrapAggregateRootContextVisitor : ExpressionVisitorBase
		{
			internal override Expression VisitContextRefExpression(ContextRefExpression node)
			{
				if (AggregateRootContext != null)
					return node;

				if (node is { BuildContext: AggregateRootContext aggregateRootContext })
				{
					AggregateRootContext = aggregateRootContext;
					var sequence = aggregateRootContext.SequenceExpression;
					if (!node.Type.IsAssignableFrom(sequence.Type))
					{
						sequence = BuildExpressionUtils.EnsureEnumerableType(sequence, node.Type);
					}

					return sequence;
				}

				return node;
			}

			public AggregateRootContext? AggregateRootContext { get; set; }

			protected override Expression VisitLambda<T>(Expression<T> node)
			{
				return node; // do not go into lambdas
			}
		}

		static Expression UnwrapAggregateRoot(Expression expression, out AggregateRootContext? aggregationRoot)
		{
			var visitor   = new UnwrapAggregateRootContextVisitor();
			var unwrapped = visitor.Visit(expression);

			aggregationRoot = visitor.AggregateRootContext;

			return unwrapped;
		}

		static Expression SimplifyQueryableCasting(Expression expression)
		{
			if (expression is not MethodCallExpression { IsQueryable: true } methodCall)
			{
				return expression;
			}

			switch (methodCall.Method.Name)
			{
				case nameof(Queryable.AsQueryable):
				{
					var arg = SimplifyQueryableCasting(methodCall.Arguments[0]);

					if (arg is MethodCallExpression { IsQueryable: true, Method.Name: nameof(Queryable.AsQueryable) or nameof(Enumerable.AsEnumerable) } subQueryable)
					{
						arg = subQueryable.Arguments[0];
					}

					var newMethodCall = methodCall.Update(methodCall.Object, [arg]);
					return newMethodCall;
				}

				case nameof(Enumerable.AsEnumerable):
				{
					var arg = SimplifyQueryableCasting(methodCall.Arguments[0]);
					return arg;
				}
			}

			return expression;
		}

		public static Expression BuildAggregateExecuteExpression(MethodCallExpression methodCall, int sequenceExpressionIndex, Expression dataSequence, MethodCallExpression? allowedBody)
		{
			ArgumentNullException.ThrowIfNull(methodCall);

			var sequenceExpression = methodCall.Arguments[sequenceExpressionIndex];

			var sequenceElementType = TypeHelper.GetEnumerableElementType(sequenceExpression.Type);
			var elementType         = TypeHelper.GetEnumerableElementType(dataSequence.Type);
			var sourceParam         = Expression.Parameter(typeof(IEnumerable<>).MakeGenericType(elementType), "source");
			var resultType          = methodCall.Type;

			var sourceParamTyped = BuildExpressionUtils.EnsureEnumerableType(sourceParam, dataSequence.Type);

			// Only the start of the sequence: a lambda of the call can query the same source, the same node when it is a variable.
			var body = allowedBody == null
				? sourceParamTyped
				: ReplaceSequenceRoot(allowedBody, dataSequence, sourceParamTyped) ?? allowedBody;

			body = SimplifyQueryableCasting(body);

			Expression[] arguments = [..methodCall.Arguments.Take(sequenceExpressionIndex).Select(a => a.Unwrap()), body, ..methodCall.Arguments.Skip(sequenceExpressionIndex + 1).Select(a => a.Unwrap())];

			// Reuse the resolved MethodInfo directly — name-based lookup via Expression.Call(Type, name, …)
			// is ambiguous when a method has both a specialized non-generic overload and a generic one
			// (e.g. string.Concat(IEnumerable<string?>) vs. string.Concat<T>(IEnumerable<T>)).
			var aggregationMethod = methodCall.Method;
			if (aggregationMethod.IsGenericMethod)
			{
				Type[] typeArguments = aggregationMethod.GetGenericArguments().Length == 1
					? [sequenceElementType]
					: [sequenceElementType, resultType];
				aggregationMethod = aggregationMethod.GetGenericMethodDefinition().MakeGenericMethod(typeArguments);
			}

			var aggregationBody = Expression.Call(aggregationMethod, arguments);

			var aggregationLambda = Expression.Lambda(aggregationBody, sourceParam);

			var sequenceArgument = UnwrapAggregateRoot(dataSequence, out var aggregationRoot);

			//var sequenceArgument = dataSequence;
			if (!typeof(IQueryable<>).IsSameOrParentOf(sequenceArgument.Type))
				sequenceArgument = Expression.Call(Methods.Queryable.AsQueryable.MakeGenericMethod(elementType), sequenceArgument);

			var method            = typeof(LinqExtensions).GetMethod(nameof(LinqExtensions.AggregateExecute));
			var genericMethod     = method!.MakeGenericMethod([elementType, resultType]);
			var executeExpression = Expression.Call(genericMethod, sequenceArgument, aggregationLambda);

			if (aggregationRoot != null)
			{
				aggregationRoot.SetFallback(executeExpression);
			}

			return executeExpression;
		}

		Expression TraverseToAggregate(Expression expression)
		{
			var root = BuildTraverseExpression(expression);

			if (root is ContextRefExpression refExpression)
			{
				// See FilterByNestedCollectionAfterGroupedLeftJoin, FilterBySubqueryAfterGroupedLeftJoin
				if (refExpression.BuildContext is DefaultIfEmptyBuilder.DefaultIfEmptyContext defaultIfEmpty)
				{
					return TraverseToAggregate(SequenceHelper.CreateRef(defaultIfEmpty.Sequence));
				}
			}

			return root;
		}

		// The grouping an aggregate of which has its input translated.
		IBuildContext? _aggregatedGrouping;

		// The queries that read an aggregate built over the rows of its group. Another aggregate of the group, read by a lambda of
		// that one, is read inside the query over the rows, and still reads what is joined beside the grouping in these.
		SelectQuery[] _groupRowsConsumers = [];

		// The sources of the subqueries that the input of such an aggregate brought to the query of the grouping, taken out of it
		// since. The builder keeps their translation, so another aggregate can read them again.
		readonly HashSet<ISqlTableSource> _groupRowsSubQueries = new(QueryElement.ReferenceComparer);

		SelectQuery[] GetGroupConsumers(SelectQuery groupingQuery)
		{
			if (_buildVisitor.BuildContext is not { SelectQuery: var consumer })
				return [];

			return _groupRowsConsumers.Any(q => QueryHelper.EnumerateAccessibleSources(q).Contains(groupingQuery, QueryElement.ReferenceComparer))
				? [.. _groupRowsConsumers, consumer]
				: [consumer];
		}

		// The sequence with the grouping it starts from replaced; the operators applied over the grouping stay. Null when
		// the grouping is not where the sequence starts.
		static Expression? ReplaceSequenceRoot(Expression sequence, Expression root, Expression replacement)
		{
			if (ReferenceEquals(sequence, root))
				return replacement;

			if (sequence is MethodCallExpression { Arguments.Count: > 0 } call
				&& ReplaceSequenceRoot(call.Arguments[0], root, replacement) is { } replaced)
			{
				return call.Update(call.Object, [replaced, .. call.Arguments.Skip(1)]);
			}

			return null;
		}

		// The call with the start of its sequence replaced. Only the sequence: a lambda of the call still reads the group.
		static Expression? ReplaceCallSource(MethodCallExpression call, int sequenceIndex, Expression source, Expression replacement)
		{
			if (ReplaceSequenceRoot(call.Arguments[sequenceIndex].UnwrapConvert(), source, replacement) is not { } replaced)
				return null;

			var arguments = call.Arguments.ToArray();

			arguments[sequenceIndex] = replaced;

			return call.Update(call.Object, arguments);
		}

		// An aggregate the grouping's query cannot compute, over the group's rows read in a query of their own. Null when the call
		// does not reach the grouping by a sequence it spells.
		Expression? BuildOverGroupRows(
			MethodCallExpression          call,
			int                           sequenceIndex,
			GroupByBuilder.GroupByContext grouping,
			ContextRefExpression          groupingRef,
			Expression                    source,
			Expression?                   resolvedSource)
		{
			// A subtotal row has no key to find its rows by: the parts of the key it sums over read NULL.
			if (grouping.SubQuery.SelectQuery.GroupBy.GroupingType != GroupingType.Default)
				return new SqlErrorExpression(call, ErrorHelper.Error_GroupRowsOverGroupingSets, call.Type);

			// A sequence the call reaches through a member (`let big = g.Where(…)`) keeps what it applies to the rows.
			var rows = grouping.GetInterfaceGroupingType().IsSameOrParentOf(source.Type) || resolvedSource == null
				? grouping.MakeSubQueryExpression(source, matchNullKeys: true)
				: ReplaceSequenceRoot(resolvedSource, groupingRef, grouping.MakeSubQueryExpression(groupingRef, matchNullKeys: true));

			if (rows == null || ReplaceCallSource(call, sequenceIndex, source, rows) is not { } overRows)
				return null;

			var saveConsumers = _groupRowsConsumers;
			var saveGrouping  = _aggregatedGrouping;

			if (_buildVisitor.BuildContext is { SelectQuery: var consumer })
				_groupRowsConsumers = [.. _groupRowsConsumers, consumer];

			_aggregatedGrouping = null;

			var aggregate = BuildSqlExpression(_buildVisitor.BuildContext, overRows);

			_groupRowsConsumers = saveConsumers;
			_aggregatedGrouping = saveGrouping;

			if (aggregate is not SqlPlaceholderExpression)
				return aggregate;

			// On the optional side of an outer join a missing group has a NULL key, which would correlate the rows of another
			// group, or none. They are read only when the group is there: otherwise NULL, as a column of the joined group reads.
			// Over a group that is always there the test is always true and is optimized away.
			return BuildSqlExpression(
				_buildVisitor.BuildContext,
				Expression.Condition(grouping.MakeIsThereCondition(), aggregate, new DefaultValueExpression(MappingSchema, aggregate.Type, true)));
		}

		public Expression? BuildAggregationFunction(
			int                                                       sequenceExpressionIndex,
			Expression                                                functionExpression,
			ITranslationContext.AllowedAggregationOperators           allowedOperations,
			Func<IAggregationContext, BuildAggregationFunctionResult> functionFactory)
		{
			List<Expression>?                             filterExpression = null;
			Expression?                                   buildRoot        = null;
			Expression?                                   valueExpression  = null;
			List<ITranslationContext.OrderByInformation>? orderBy          = null;
			bool                                          isDistinct       = false;
			bool                                          isGroupBy        = false;
			bool                                          isEmptyGroupBy   = false;

			List<MethodCallExpression>? chain = null;

			var current = ((MethodCallExpression)functionExpression).Arguments[sequenceExpressionIndex].UnwrapConvert();

			ContextRefExpression? contextRef         = null;

			// the sequence as the call spells it, before it is resolved to its context, and what a member it spells resolves to
			Expression? sourceInCall   = null;
			Expression? resolvedSource = null;

			var orderDefined = false;

			while (true)
			{
				if (current is ContextRefExpression refExpression)
				{
					var root = TraverseToAggregate(current);
					if (ExpressionEqualityComparer.Instance.Equals(root, current))
					{
						contextRef     =   refExpression;
						sourceInCall ??= refExpression;
						break;
					}

					if (root is ContextRefExpression checkRef)
					{
						if (checkRef.BuildContext is not AggregateRootContext)
						{
							var newMethod = functionExpression.Replace(current, root);
							return BuildSqlExpression(_buildVisitor.BuildContext, newMethod);
						}
					}

					sourceInCall ??= current;
					current        =   root;
					continue;
				}

				if (current is MethodCallExpression { IsQueryable: true } methodCall)
				{
					if (methodCall.Method.Name is nameof(Queryable.AsQueryable) or nameof(Enumerable.AsEnumerable))
					{
						current = methodCall.Arguments[0];

						chain ??= new List<MethodCallExpression>();
						chain.Add(methodCall);

						continue;
					}

					if (methodCall.IsAllowedAggregationMethodName)
					{
						current = methodCall.Arguments[0];

						if (methodCall.IsOrderByMethodName)
						{
							if (orderDefined)
								continue;
							if (methodCall.Method.Name.StartsWith(nameof(Queryable.OrderBy), StringComparison.Ordinal))
								orderDefined = true;
						}

						chain ??= new List<MethodCallExpression>();
						chain.Add(methodCall);
						continue;
					}
				}

				if (current is MemberExpression or MethodCallExpression)
				{
					// Handling associations

					var root = BuildSubqueryExpression(current);
					if (ExpressionEqualityComparer.Instance.Equals(root, current))
					{
						break;
					}

					root = root.UnwrapConvert();

					// A sequence on the optional side of an outer join is read as its context, as TraverseToAggregate reads one.
					if (root is SqlDefaultIfEmptyExpression { InnerExpression: ContextRefExpression innerRef })
						root = innerRef;

					if (chain?.Count > 0)
					{
						chain[0] = (MethodCallExpression)chain[0].Replace(current, root);
					}

					if (sourceInCall == null)
					{
						sourceInCall   = current;
						resolvedSource = root;
					}

					current = root;
					continue;
				}

				break;
			}

			if (contextRef == null)
			{
				if (!IsSequence(new BuildInfo((IBuildContext?)null, current, new SelectQuery())))
				{
					// unknown function
					return null;
				}

				// unwind Selects over non-context sequences
				for (int i = 0; i <= (chain?.Count - 1 ?? -1); i++)
				{
					var method = chain![i];
					if (method is { IsQueryable: true, Method.Name: nameof(Queryable.Select) })
					{
						var lambda = method.Arguments[1].UnwrapLambda();
						if (null != lambda.Body.Find(1, (_, e) => e is MethodCallExpression))
						{
							chain.RemoveRange(i, chain.Count - i);
							current = method;
							break;
						}
					}
				}

				var aggregation = BuildAggregateExecuteExpression((MethodCallExpression)functionExpression, sequenceExpressionIndex, current, chain?.Count > 0 ? chain[0] : null);
				return aggregation;
			}

			var currentRef = contextRef;

			var isFallback = false;
			buildRoot = current;

			if (chain != null)
			{
				for (int i = chain.Count - 1; i >= 0; i--)
				{
					var method = chain[i];

					if (method is { IsQueryable: true, Method.Name: nameof(Queryable.Distinct) })
					{
						if (!IsAllowedOperation(
							allowedOperations,
							ITranslationContext.AllowedAggregationOperators.Distinct
						))
						{
							buildRoot = method;
							break;
						}

						// Distinct should be the first method in the chain
						if (i != 0)
						{
							var orderByCount = chain.Take(i).Count(m => m is { IsQueryable: true, IsOrderByMethodName: true });

							if (i != orderByCount)
								return null;
						}

						isDistinct = true;
					}
					else if (method is { IsQueryable: true, Method.Name: nameof(Queryable.Select) })
					{
						if (method.Arguments.Count != 2)
						{
							buildRoot  = method;
							isFallback = true;
							continue;
						}

						if (!isFallback)
						{
							var body = SequenceHelper.PrepareBody(method.Arguments[1].UnwrapLambda(), currentRef.BuildContext);

							var selectContext = new SelectContext(currentRef.BuildContext, body, currentRef.BuildContext, false);
							currentRef = new ContextRefExpression(selectContext.ElementType, selectContext);
						}

					}
					else if (method is { IsQueryable: true, Method.Name: nameof(Queryable.Where) })
					{
						if (!IsAllowedOperation(
							allowedOperations,
							ITranslationContext.AllowedAggregationOperators.Filter
						))
						{
							buildRoot  = method;
							isFallback = true;
							continue;
						}

						if (!isFallback)
						{
							var filter = SequenceHelper.PrepareBody(method.Arguments[1].UnwrapLambda(), currentRef.BuildContext);
							filterExpression ??= new List<Expression>();
							filterExpression.Add(filter);
						}
					}
					else if (method is { IsQueryable: true, IsOrderByMethodName: true })
					{
						if (!IsAllowedOperation(
							allowedOperations,
							ITranslationContext.AllowedAggregationOperators.OrderBy
						))
						{
							buildRoot  = method;
							isFallback = true;
							continue;
						}

						if (!isFallback)
						{
							var orderByExpression = SequenceHelper.PrepareBody(method.Arguments[1].UnwrapLambda(), currentRef.BuildContext);

							orderBy ??= new List<ITranslationContext.OrderByInformation>();

							orderBy.Add(new ITranslationContext.OrderByInformation(
								orderByExpression.UnwrapConvert(),
								method.Method.Name is nameof(Queryable.OrderByDescending) or nameof(Queryable.ThenByDescending),
								GetAggregateOrderByNulls(method)
							));
						}
					}
					else if (method is { IsQueryable: true, Method.Name: nameof(Queryable.AsQueryable) or nameof(Enumerable.AsEnumerable) })
					{
						buildRoot = method.Arguments[0];
					}
					else
					{
						buildRoot = method;
						break;
					}
				}
			}

			if (buildRoot != current || isFallback || (contextRef.BuildContext is not (GroupByBuilder.GroupByContext or AggregateRootContext)))
			{
				var aggregation = BuildAggregateExecuteExpression((MethodCallExpression)functionExpression, sequenceExpressionIndex, buildRoot, chain?.Count > 0 ? chain[0] : null);

				return aggregation;
			}

			var sqlContext = currentRef;
			var rootRef    = sqlContext;

			if (contextRef.BuildContext is GroupByBuilder.GroupByContext groupByCtx)
			{
				isGroupBy      = true;
				isEmptyGroupBy = groupByCtx.SubQuery.SelectQuery.GroupBy.IsEmpty;
				sqlContext     = SequenceHelper.CreateRef(groupByCtx.SubQuery);
			}

			valueExpression = currentRef;

			var aggregationInfo = new AggregationContext
			{
				RootContext       = rootRef,
				SqlContext        = sqlContext,
				FilterExpressions = filterExpression?.ToArray(),
				ValueParameter    = null,
				ValueExpression   = valueExpression,
				Items             = null,
				OrderBy           = orderBy?.ToArray() ?? [],
				IsDistinct        = isDistinct,
				IsGroupBy         = isGroupBy,
				IsEmptyGroupBy    = isEmptyGroupBy,
				GroupingQuery     = isGroupBy && DataContext.SqlProviderFlags.IsApplyJoinSupported ? contextRef.BuildContext.SelectQuery : null,
				ConsumerQueries   = isGroupBy ? GetGroupConsumers(contextRef.BuildContext.SelectQuery) : [],
			};

			var saveGrouping = _aggregatedGrouping;

			_aggregatedGrouping = contextRef.BuildContext;

			var result = functionFactory(aggregationInfo);

			_aggregatedGrouping = saveGrouping;

			// Read by another aggregate of the same group, this one stays in the grouping's query: the outer one reads a column of
			// that query then, so it is built again over the group's rows, and this one with it.
			if (aggregationInfo.ReadsOutsideGroup
				&& !ReferenceEquals(saveGrouping, contextRef.BuildContext)
				&& contextRef.BuildContext is GroupByBuilder.GroupByContext groupContext
				&& BuildOverGroupRows((MethodCallExpression)functionExpression, sequenceExpressionIndex, groupContext, contextRef, sourceInCall!, resolvedSource) is { } overRows)
			{
				foreach (var join in aggregationInfo.OutsideJoins)
				{
					_groupRowsSubQueries.UnionWith(QueryHelper.EnumerateAccessibleSources(join.Table));

					foreach (var source in QueryHelper.EnumerateAccessibleTableSources(groupContext.SubQuery.SelectQuery).ToList())
						source.Joins.Remove(join);
				}

				return overRows;
			}

			if (result.SqlExpression != null)
			{
				var alias       = _buildVisitor.Alias ?? (functionExpression as MethodCallExpression)?.Method.Name;
				var placeholder = CreatePlaceholder(sqlContext.BuildContext, result.SqlExpression, functionExpression, functionExpression.Type, alias: alias);

				placeholder = UpdateNesting(currentRef.BuildContext, placeholder);

				return WrapAggregateResult(placeholder, result, aggregationInfo);
			}

			return result.FallbackExpression ?? result.ErrorExpression;
		}
	}
}
