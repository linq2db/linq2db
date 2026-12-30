using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.InteropServices;

using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;

namespace LinqToDB.Internal.Linq.Builder
{
	partial class ExpressionBuilder
	{
		public static readonly ParameterExpression ExecutionContextParam =
			Expression.Parameter(typeof(SqlCommandExecutionContext), "executionContext");

		void CollectDependencies(IBuildContext context, Expression expression, HashSet<Expression> dependencies)
		{
			var toIgnore     = new HashSet<Expression>(ExpressionEqualityComparer.Instance);
			expression.Visit((dependencies, context, builder: this, toIgnore), static (ctx, e) =>
			{
				if (ctx.toIgnore.Contains(e))
					return false;

				if (e.NodeType == ExpressionType.MemberAccess)
				{
					var current = e;
					do
					{
						if (current is not MemberExpression me)
							break;

						current = me.Expression;
						if (current is ContextRefExpression)
						{
							break;
						}
					} while (true);

					if (current is ContextRefExpression)
					{
						var testExpr = ctx.builder.BuildSqlExpression(ctx.context, e, BuildPurpose.Sql, BuildFlags.ForKeys);
						if (testExpr is SqlPlaceholderExpression or SqlGenericConstructorExpression)
							ctx.dependencies.Add(e);

						return false;
					}
				}
				else if (e is BinaryExpression binary)
				{
					if (binary.Left is ContextRefExpression)
					{
						ctx.dependencies.Add(binary.Left);
						return false;
					}

					if (binary.Right is ContextRefExpression)
					{
						ctx.dependencies.Add(binary.Right);
						return false;
					}

					// The NULL of a row that is not there is read as the default of the type, which can be a key of another
					// row. So a key that the load tests is read as a nullable one too. The primary key is taken for a value
					// that tells the row apart.
					if (GetTestedForNull(binary) is UnaryExpression { NodeType: ExpressionType.Convert, Type.IsNullableType: true, Operand: MemberExpression { Type.IsNullableType: false } key } tested
						&& ctx.builder.BuildSqlExpression(ctx.context, key, BuildPurpose.Sql, BuildFlags.ForKeys) is SqlPlaceholderExpression keyPlaceholder
						&& QueryHelper.GetUnderlyingField(keyPlaceholder.Sql) is { IsPrimaryKey: false })
					{
						ctx.dependencies.Add(tested);
						return false;
					}
				}
				else if (e is SqlPlaceholderExpression placeholder)
				{
					ctx.dependencies.Add(placeholder);
					return false;
				}

				return true;
			});
		}

		/// <summary>
		/// Builds the keys that the eager loads in <paramref name="expression"/> read from <paramref name="context"/>
		/// as columns of that context. A key that a load only tests for <see langword="null"/> stands as that test.
		/// </summary>
		/// <returns><paramref name="expression"/> with the keys in place of the eager loads.</returns>
		internal Expression BuildEagerLoadKeys(IBuildContext context, Expression expression)
		{
			return expression.Transform(e =>
			{
				if (e is not SqlEagerLoadExpression eagerLoad)
					return new TransformInfo(e);

				var dependencies = new HashSet<Expression>(ExpressionEqualityComparer.Instance);

				var sequence = ExpandContexts(context, eagerLoad.SequenceExpression);

				CollectDependencies(context, sequence, dependencies);

				var read = CollectReadDependencies(sequence, dependencies);
				var keys = dependencies
					.Select(d => (IsRead: read.Contains(d), Key: BuildSqlExpression(context, d, BuildPurpose.Sql, BuildFlags.ForKeys)))
					.Select(k => k.IsRead || k.Key is not SqlPlaceholderExpression ? k.Key : SequenceHelper.MakeNotNullCondition(k.Key))
					.Select(k => Expression.Convert(k, typeof(object)));

				return new TransformInfo(new SqlAdjustTypeExpression(Expression.NewArrayInit(typeof(object), keys), eagerLoad.Type, MappingSchema), true);
			});
		}

		// The dependencies that a load reads the value of. The rest it only tests for null.
		static HashSet<Expression> CollectReadDependencies(Expression sequence, HashSet<Expression> dependencies)
		{
			var read = new HashSet<Expression>(ExpressionEqualityComparer.Instance);

			sequence.Visit((read, dependencies), static (ctx, e) =>
			{
				if (GetTestedForNull(e) is { } tested && (ctx.dependencies.Contains(tested) || ctx.dependencies.Contains(tested.UnwrapConvert())))
					return false;

				if (!ctx.dependencies.Contains(e))
					return true;

				ctx.read.Add(e);

				return false;
			});

			return read;
		}

		static Expression? GetTestedForNull(Expression expression)
		{
			return expression is BinaryExpression { NodeType: ExpressionType.Equal or ExpressionType.NotEqual } test
				? test.Right.IsNullValue ? test.Left : test.Left.IsNullValue ? test.Right : null
				: null;
		}

		private static readonly Type[] ValueTupleTypes =
		[
			typeof(ValueTuple<>),
			typeof(ValueTuple<,>),
			typeof(ValueTuple<,,>),
			typeof(ValueTuple<,,,>),
			typeof(ValueTuple<,,,,>),
			typeof(ValueTuple<,,,,,>),
			typeof(ValueTuple<,,,,,,>),
			typeof(ValueTuple<,,,,,,,>),
		];

		static Expression GenerateKeyExpression(Expression[] members, int startIndex)
		{
			var count = members.Length - startIndex;
			if (count == 0)
				throw new ArgumentOutOfRangeException(nameof(startIndex));

			Expression[] arguments;

			// The 8-arity ValueTuple's last slot is always Rest (a nested ValueTuple), never a plain value,
			// so a key needs nesting once it has 8+ members — matching BuildValueTupleType / AccessValueTupleField
			// (which recurse via Rest from the 8th element). A flat ValueTuple holds at most 7 members.
			if (count >= ValueTupleTypes.Length)
			{
				count     = ValueTupleTypes.Length;
				arguments = new Expression[count];
				Array.Copy(members, startIndex, arguments, 0, count - 1);
				arguments[count - 1] = GenerateKeyExpression(members, startIndex + count - 1);
			}
			else
			{
				arguments = new Expression[count];
				Array.Copy(members, startIndex, arguments, 0, count);
			}

			var type         = ValueTupleTypes[count - 1];
			var argTypes     = arguments.Select(a => a.Type).ToArray();
			var concreteType = type.MakeGenericType(argTypes);
			var constructor  = concreteType.GetConstructorEx(argTypes) ??
				throw new LinqToDBException($"Cannot retrieve default constructor for '{type.Name}'");

			return Expression.New(
				constructor,
				arguments
			);
		}

		[StructLayout(LayoutKind.Auto)]
		readonly struct KeyDetailEnvelope<TKey, TDetail>
			where TKey: notnull
		{
			public KeyDetailEnvelope(TKey key, TDetail detail)
			{
				Key    = key;
				Detail = detail;
			}

			public readonly TKey    Key;
			public readonly TDetail Detail;
		}

		Expression ExpandContexts(IBuildContext context, Expression expression)
		{
			//var before = new ExpressionPrinter().PrintExpression(expression);

			var projected = BuildExpandExpression(context, expression);

			//var after = new ExpressionPrinter().PrintExpression(projected);

			return projected;
		}

		List<(LambdaExpression, bool)>? CollectOrderBy(Expression sequenceExpression)
		{
			var current = sequenceExpression.UnwrapConvert();

			List<(LambdaExpression, bool)>?  result            = null;
			List<LambdaExpression>?          selectProjections = null;

			while (current is MethodCallExpression { IsQueryable: true } mc)
			{
				if (mc.Method.Name is nameof(Enumerable.ThenBy))
				{
					result ??= new ();
					result.Add((mc.Arguments[1].UnwrapLambda(), false));
				}
				else if (mc.Method.Name is nameof(Enumerable.ThenByDescending))
				{
					result ??= new ();
					result.Add((mc.Arguments[1].UnwrapLambda(), true));
				}
				else if (mc.Method.Name is nameof(Enumerable.OrderBy))
				{
					result ??= new ();
					result.Add((mc.Arguments[1].UnwrapLambda(), false));
					break;
				}
				else if (mc.Method.Name is nameof(Enumerable.OrderByDescending))
				{
					result ??= new ();
					result.Add((mc.Arguments[1].UnwrapLambda(), true));
					break;
				}
				else if (mc is { Method.Name: nameof(Enumerable.Select), Arguments: [_, var arg] })
				{
					// Collect all Select projections (outermost first) so we can remap
					// OrderBy through them later, composing innermost-first.
					selectProjections ??= new();
					selectProjections.Add(arg.UnwrapLambda());
				}
				else if (mc.Type.GetItemType() != mc.Arguments[0].Type.GetItemType())
				{
					// Only Select can remap ordering lambdas; any other operator that changes the element type
					// (SelectMany, Cast, OfType, GroupBy...) leaves no client-side ordering to apply.
					return null;
				}

				current = mc.Arguments[0];
			}

			result?.Reverse();

			// Compose OrderBy lambdas through Select projections so they reference
			// the projected type (which matches detailParameter / branchSourceType).
			// Apply innermost Select first (last in list), then outer ones.
			if (result != null && selectProjections != null)
			{
				for (int i = selectProjections.Count - 1; i >= 0; i--)
				{
					result = RemapOrderByThroughSelect(result, selectProjections[i]);
					if (result == null)
						break;
				}
			}

			return result;
		}

		/// <summary>
		/// Remaps OrderBy lambdas (in entity-type terms) through a <c>Select</c> projection
		/// so they reference members of the projected type.
		/// E.g., <c>(Department d =&gt; d.Id)</c> through <c>Select(d =&gt; new { d.Id, d.Name })</c>
		/// becomes <c>(AnonymousType p =&gt; p.Id)</c>.
		/// Returns <see langword="null"/> when any ordering key cannot be expressed through the projection,
		/// which disables the client-side re-sort; the SQL <c>ORDER BY</c> still applies.
		/// </summary>
		static List<(LambdaExpression, bool)>? RemapOrderByThroughSelect(
			List<(LambdaExpression lambda, bool descending)> orderByList,
			LambdaExpression selectProjection)
		{
			var selectBody  = selectProjection.Body;
			var selectParam = selectProjection.Parameters[0];

			// Transitive / identity select: Select(x => x) — original lambdas are compatible as-is.
			if (selectBody == selectParam)
				return orderByList;

			// Collect (expression, member) pairs from the projection body so we can match
			// OrderBy key expressions against them.
			List<(Expression Argument, MemberInfo Member)>? projectionMembers = null;

			if (selectBody is NewExpression { Members: not null } ne)
			{
				projectionMembers = new(ne.Arguments.Count);
				for (int i = 0; i < ne.Arguments.Count; i++)
					projectionMembers.Add((ne.Arguments[i], ne.Members[i]));
			}
			else if (selectBody is MemberInitExpression mie)
			{
				projectionMembers = new(mie.Bindings.Count);
				foreach (var binding in mie.Bindings)
				{
					if (binding is MemberAssignment ma)
						projectionMembers.Add((ma.Expression, ma.Member));
				}
			}

			// When the Select projects to a scalar or unsupported shape, we cannot
			// remap entity-level OrderBy lambdas to the projected type.
			// Return null to drop the client-side ordering — it was already applied in SQL.
			if (projectionMembers == null)
				return null;

			var projectedParam = Expression.Parameter(selectBody.Type, "p");
			var remapped       = new List<(LambdaExpression, bool)>(orderByList.Count);

			foreach (var (lambda, descending) in orderByList)
			{
				var body  = lambda.GetBody(selectParam);
				var found = false;

				foreach (var (argument, member) in projectionMembers)
				{
					// Direct match: Select(d => new { d.Id, ... }) + OrderBy(d => d.Id) → p.Id
					if (ExpressionEqualityComparer.Instance.Equals(argument, body))
					{
						var memberAccess = Expression.MakeMemberAccess(projectedParam, member);
						remapped.Add((Expression.Lambda(memberAccess, projectedParam), descending));
						found = true;
						break;
					}

					// Nested match: Select(d => new { Dept = d, ... }) + OrderBy(d => d.Id) → p.Dept.Id
					if (body is MemberExpression me
						&& me.Expression != null
						&& ExpressionEqualityComparer.Instance.Equals(argument, me.Expression))
					{
						var wrapperAccess = Expression.MakeMemberAccess(projectedParam, member);
						var nestedAccess  = Expression.MakeMemberAccess(wrapperAccess, me.Member);
						remapped.Add((Expression.Lambda(nestedAccess, projectedParam), descending));
						found = true;
						break;
					}
				}

				if (!found)
					return null;
			}

			return remapped;
		}

		static Expression UnwrapDefaultIfEmpty(Expression expression)
		{
			do
			{
				if (expression is MethodCallExpression { IsQueryable: true } mc)
				{
					if (mc.Method.Name is nameof(Enumerable.DefaultIfEmpty))
					{
						expression = mc.Arguments[0];
					}
					else if (mc.Method.Name is nameof(Enumerable.Where) or nameof(Enumerable.Select))
					{
						return mc.Update(mc.Object, mc.Arguments.Select(UnwrapDefaultIfEmpty));
					}
					else if (mc.Method.Name is nameof(Enumerable.SelectMany))
					{
						return mc.Update(mc.Object, mc.Arguments.Select(UnwrapDefaultIfEmpty));
					}
					else
						break;
				}
				else if (expression is SqlAdjustTypeExpression adjust)
				{
					return adjust.Update(UnwrapDefaultIfEmpty(adjust.Expression));
				}
				else
					break;
			} while (true);

			return expression;
		}

		static Expression ApplyEnumerableOrderBy(Expression queryExpr, List<(LambdaExpression Expression, bool Descending)> orderBy)
		{
			var isFirst = true;
			foreach (var order in orderBy)
			{
				var methodName = (isFirst, order.Descending) switch
				{
					(true, true)   => nameof(Queryable.OrderByDescending),
					(true, false)  => nameof(Queryable.OrderBy),
					(false, true)  => nameof(Queryable.ThenByDescending),
					(false, false) => nameof(Queryable.ThenBy),
				};

				var lambda = order.Expression;
				queryExpr = Expression.Call(typeof(Enumerable), methodName, new[] { lambda.Parameters[0].Type, lambda.Body.Type }, queryExpr, lambda);
				isFirst = false;
			}

			return queryExpr;
		}

		static MethodInfo _buildSelectManyDetailSelectorInfo =
			typeof(ExpressionBuilder).GetMethod(nameof(BuildSelectManyDetailSelector), BindingFlags.Static | BindingFlags.NonPublic) ?? throw new InvalidOperationException();

		static LambdaExpression BuildSelectManyDetailSelector<TMain, TDetail>(Expression body, ParameterExpression mainParam)
		{
			return Expression.Lambda<Func<TMain, IEnumerable<TDetail>>>(body, mainParam);
		}

		static MethodInfo _buildHarvesterQueryAttachedMethodInfo =
			typeof(ExpressionBuilder).GetMethod(nameof(BuildHarvesterQueryAttached), BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new InvalidOperationException();

		Expression BuildHarvesterQueryAttached<TKey, T>(
			IBuildContext                   sequence,
			Expression                      keyExpression,
			ParameterExpression             queryParameter,
			List<Harvester>                 harvesters,
			List<(LambdaExpression, bool)>? additionalOrderBy,
			Expression[]                    previousKeys)
			where TKey : notnull
		{
			var query = new Query<KeyDetailEnvelope<TKey, T>>(DataContext);

			query.Init(sequence);
			query.SetParametersAccessors(_parametersContext.CurrentSqlParameters.ToList());

			if (!BuildQuery(query, sequence, queryParameter, ref harvesters!, previousKeys))
				return query.ErrorExpression!;

			var idx       = harvesters.Count;
			var harvester = new Harvester<TKey, T>(query);
			harvesters.Add(harvester);

			var getListMethod = MemberHelper.MethodOf((HarvesterResult<TKey, T> c) => c.GetList(default!));

			Expression resultExpression =
				Expression.Call(
					Expression.Convert(Expression.Call(ExecutionContextParam, SqlCommandExecutionContext.GetResultMethodInfo, ExpressionInstances.Int32(idx)),
						typeof(HarvesterResult<TKey, T>)), getListMethod, keyExpression);

			if (additionalOrderBy != null)
			{
				resultExpression = ApplyEnumerableOrderBy(resultExpression, additionalOrderBy);
			}

			return resultExpression;
		}

		static MethodInfo _buildHarvesterQueryDetachedMethodInfo =
			typeof(ExpressionBuilder).GetMethod(nameof(BuildHarvesterQueryDetached), BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new InvalidOperationException();

		Expression BuildHarvesterQueryDetached<T>(
			IBuildContext       sequence,
			ParameterExpression queryParameter,
			List<Harvester>     harvesters)
		{
			var query = new Query<T>(DataContext);

			query.Init(sequence);
			query.SetParametersAccessors(_parametersContext.CurrentSqlParameters.ToList());

			if (!BuildQuery(query, sequence, queryParameter, ref harvesters!, []))
				return query.ErrorExpression!;

			var idx       = harvesters.Count;
			var harvester = new DetachedHarvester<T>(query);
			harvesters.Add(harvester);

			var resultExpression = Expression.Convert(Expression.Call(ExecutionContextParam, SqlCommandExecutionContext.GetResultMethodInfo, ExpressionInstances.Int32(idx)), typeof(List<T>));

			return resultExpression;
		}

		internal static Type BuildValueTupleType(Type[] types)
		{
			if (types.Length == 0)
				throw new ArgumentException("Cannot build ValueTuple for 0 fields.", nameof(types));

			if (types.Length <= 7)
				return ValueTupleTypes[types.Length - 1].MakeGenericType(types);

			// Nest beyond 7 fields via Rest. BuildValueTupleNew and AccessValueTupleField
			// recurse the same way, so there is no cap on field count beyond what the runtime
			// can construct as a generic type.
			var restType = BuildValueTupleType(types.Skip(7).ToArray());
			var topTypes = new Type[8];
			Array.Copy(types, 0, topTypes, 0, 7);
			topTypes[7] = restType;
			return typeof(ValueTuple<,,,,,,,>).MakeGenericType(topTypes);
		}

		internal static Expression BuildValueTupleNew(Type tupleType, Expression[] args)
		{
			if (args.Length <= 7)
			{
				var argTypes = args.Select(a => a.Type).ToArray();
				return Expression.New(tupleType.GetConstructorEx(argTypes)!, args);
			}

			var restArgs = args.Skip(7).ToArray();
			var restType = tupleType.GetGenericArguments()[7];
			var restNew  = BuildValueTupleNew(restType, restArgs);

			var topArgs = new Expression[8];
			Array.Copy(args, 0, topArgs, 0, 7);
			topArgs[7] = restNew;

			var topArgTypes = topArgs.Select(a => a.Type).ToArray();
			return Expression.New(tupleType.GetConstructorEx(topArgTypes)!, topArgs);
		}

		/// <summary>
		/// Accesses Item{position+1} field of a ValueTuple expression. Handles nesting via Rest for position >= 7.
		/// </summary>
		static Expression AccessValueTupleField(Expression tuple, int position)
		{
			if (position < 7)
				return Expression.Field(tuple, "Item" + (position + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
			return AccessValueTupleField(Expression.Field(tuple, "Rest"), position - 7);
		}

		/// <summary>
		/// Detects raw sub-queries that survived projection building — typically a
		/// <c>Context&lt;T&gt;.GetTable()...</c> chain left inside a client-side lambda body
		/// (e.g. a <c>ToDictionary</c> / <c>ToList</c> value selector that references an
		/// outer table). These would later fail cryptically (<c>ArgumentException: must be reducible node</c>
		/// on CTE providers, <c>ArgumentNullException: dataContext</c> on providers without CTE support).
		/// Wraps each leaked root in <see cref="SqlErrorExpression"/> so the standard error path
		/// (<c>SequenceHelper.HasError</c> → <c>query.ErrorExpression</c> → <c>CreateException</c>) surfaces
		/// a consistent <see cref="LinqToDBException"/>.
		/// </summary>
		static Expression ReplaceLeakedSubqueries(Expression expression)
		{
			return new LeakedSubqueryRewriter().Visit(expression)!;
		}

		sealed class LeakedSubqueryRewriter : ExpressionVisitorBase
		{
			const string LeakMessage =
				"Unsupported subquery inside a client-side projection (e.g. ToDictionary/ToList value selector). " +
				"Correlated sub-queries over outer rows are not supported in client-side materialization lambdas. " +
				ErrorHelper.Error_Correlated_Subqueries;

			// Don't descend into eager-load wrappers — raw SqlQueryRootExpression inside them is expected
			// (the sequence expression is the subquery being eager-loaded).
			internal override Expression VisitSqlEagerLoadExpression(SqlEagerLoadExpression node)
			{
				return node;
			}

			// Visits top-down. When we reach a MethodCall whose source chain is entirely other MethodCalls
			// terminating at a SqlQueryRootExpression, we've found the outermost untranslated query chain —
			// e.g. `db.GetTable<T>().Where(...).Select(...).FirstOrDefault()` sitting inside a client-side
			// lambda. Wrap the whole chain so the reported error expression is the precise offender.
			//
			// Base.VisitSqlAdjustTypeExpression descends into its inner expression, so a chain wrapped in
			// AdjustType(...) (as the collection-association case produces) is still caught — the visitor
			// steps through AdjustType and then finds the raw MethodCall underneath.
			protected override Expression VisitMethodCall(MethodCallExpression node)
			{
				if (IsPureRawQueryChain(node))
					return new SqlErrorExpression(node, LeakMessage, node.Type);

				return base.VisitMethodCall(node);
			}

			public override Expression VisitSqlQueryRootExpression(SqlQueryRootExpression node)
			{
				return new SqlErrorExpression(node, LeakMessage, node.Type);
			}

			static bool IsPureRawQueryChain(Expression? node)
			{
				while (true)
				{
					switch (node)
					{
						case MethodCallExpression mc:
							node = mc.Object ?? (mc.Arguments.Count > 0 ? mc.Arguments[0] : null);
							break;
						case SqlQueryRootExpression:
							return true;
						default:
							return false;
					}
				}
			}
		}

		/// <summary>
		/// Resolves the effective <see cref="EagerLoadingStrategy"/> from the build context and global options.
		/// <see cref="EagerLoadingStrategy.CteUnion"/> is transparently remapped to
		/// <see cref="EagerLoadingStrategy.KeyedQuery"/> when the current provider does not support CTEs or window functions.
		/// </summary>
		EagerLoadingStrategy ResolveStrategy(IBuildContext buildContext)
		{
			// Default and CteUnion re-query the main query, which would run its data-modifying CTE again.
			// KeyedQuery matches children to the buffered main rows instead.
			if (HasInsertOutputQuery)
				return EagerLoadingStrategy.KeyedQuery;

			var strategy = buildContext.TranslationModifier.EagerLoadingStrategy
			            ?? DataContext.Options.LinqOptions.DefaultEagerLoadingStrategy;

			if (strategy == EagerLoadingStrategy.CteUnion
				&& (!DataContext.SqlProviderFlags.IsCommonTableExpressionsSupported
					|| !DataContext.SqlProviderFlags.IsWindowFunctionsSupported))
			{
				strategy = EagerLoadingStrategy.KeyedQuery;
			}

			return strategy;
		}

		/// <summary>
		/// Processes all <see cref="SqlEagerLoadExpression"/> nodes in <paramref name="expression"/>,
		/// applying the resolved strategy (<c>CteUnion → KeyedQuery → Default</c>).
		/// If any expression cannot be handled by the current strategy the entire set retries
		/// with the next strategy in the chain — ensuring all eager loads use a consistent strategy.
		/// </summary>
		Expression CompleteEagerLoadingExpressions(
			Expression                       expression,
			IBuildContext                    buildContext,
			ParameterExpression              queryParameter,
			ref List<Harvester>?             harvesters,
			Expression[]                     previousKeys,
			out Func<Expression, Expression> finalizer)
		{
			if (!ValidateSubqueries)
			{
				finalizer = e => ToColumns(buildContext.GetResultQuery(), e);
				return expression.Transform(static e =>
					e.NodeType == ExpressionType.Extension && e is SqlEagerLoadExpression eagerLoad
						? SqlErrorExpression.EnsureError(eagerLoad.SequenceExpression, e.Type)
						: e);
			}

			expression = ReplaceLeakedSubqueries(expression);

			var strategy        = ResolveStrategy(buildContext);
			var localHarvesters = harvesters ?? [];

			// Diagnostic chain — populated as failed attempts are discarded; cleared on commit if
			// the first attempt succeeded. Stays internal-only for tests / traces.
			List<(EagerLoadingStrategy Strategy, EagerLoadFallbackReason Reason)>? fallbackChain = null;

			while (true)
			{
				// Fresh per-attempt state — no rollback plumbing needed because nothing outside of
				// CompleteEagerLoadingExpressions observes this instance until commit.
				var attempt           = new EagerLoadState();
				var harvesterSnapshot = localHarvesters.Count;

				// Phase 1: CteUnion — try to batch all eager loads into a single UNION ALL query
				Dictionary<Expression, Expression>? cteUnionCache = null;

				if (strategy == EagerLoadingStrategy.CteUnion)
					cteUnionCache = ProcessCteUnionBatch(expression, buildContext, localHarvesters, previousKeys, attempt);

				// Phase 2: Process each remaining eager load with the current strategy
				var failed             = false;
				Dictionary<Expression, Expression>? eagerLoadingCache = null;

				var updated = expression.Transform(e =>
				{
					if (failed)
						return e;

					if (e.NodeType != ExpressionType.Extension || e is not SqlEagerLoadExpression eagerLoad)
						return e;

					// A child query runs as its own statement: a data-modifying CTE in it would insert again.
					if (HasInsertOutputQuery && eagerLoad.SequenceExpression.Find(static se => IsInsertOutputQueryCall(se)) != null)
						throw new LinqToDBException(ErrorHelper.Error_OutputQuery_EagerLoad);

					// A query batch stream has a harvester of its own whatever the strategy: it is read after the main row, so
					// it shares nothing with a buffered load of the same sequence.
					if (eagerLoad.Stream != null)
					{
						// The command commits after its last stream, so a stream that fails would undo an insert already reported.
						if (HasInsertOutputQuery)
							throw new LinqToDBException(ErrorHelper.Error_QueryBatch_StreamWithOutputQuery);

						return ProcessStreamedEagerLoad(eagerLoad, queryParameter, localHarvesters);
					}

					if (cteUnionCache != null && cteUnionCache.TryGetValue(eagerLoad.SequenceExpression, out var cachedExpression))
						return cachedExpression;

					eagerLoadingCache ??= new Dictionary<Expression, Expression>(ExpressionEqualityComparer.Instance);
					if (!eagerLoadingCache.TryGetValue(eagerLoad.SequenceExpression, out var harvesterExpression))
					{
						if (strategy == EagerLoadingStrategy.CteUnion)
						{
							// Not caught by the CteUnion batch — force whole-strategy fallback. If the
							// batch entry point itself didn't already record a more specific reason
							// (e.g. NestedBatchNotSupported / MaxColumnCountExceeded), tag it as a
							// per-eager-load cache miss.
							if (attempt.FallbackReason == EagerLoadFallbackReason.None)
								attempt.FallbackReason = EagerLoadFallbackReason.BatchCacheMiss;
							harvesterExpression = null;
						}
						else
						{
							harvesterExpression = strategy switch
							{
								EagerLoadingStrategy.KeyedQuery => ProcessEagerLoadingKeyedQuery(buildContext, eagerLoad, queryParameter, localHarvesters, previousKeys, attempt),
								_                               => ProcessEagerLoadingExpression(buildContext, eagerLoad, queryParameter, localHarvesters, previousKeys, attempt),
							};
						}

						if (harvesterExpression == null)
						{
							failed = true;
							return e;
						}

						eagerLoadingCache.Add(eagerLoad.SequenceExpression, harvesterExpression);
					}

					return harvesterExpression;
				});

				if (!failed)
				{
					// Commit the attempt and apply any deferred query-level effects.
					_eagerLoadState                = attempt;
					LastEagerLoadFallbackChain     = fallbackChain;

					// CteUnion (parent branch inlined into carrier) reconstructs from path-based carrier
					// slots — ToColumns must be skipped. KeyedQuery and Default use column-index-based
					// projection via ToColumns.
					finalizer = attempt.HasCteUnionQuery
						? static e => e
						: e => ToColumns(buildContext.GetResultQuery(), e);

					harvesters = localHarvesters;
					return updated;
				}

				// Fallback: drop `attempt` (no state restore needed), trim harvesters added during this try.
				// Record (strategy, reason) for diagnostics before discarding the attempt's state.
				(fallbackChain ??= new()).Add((strategy, attempt.FallbackReason));

				localHarvesters.RemoveRange(harvesterSnapshot, localHarvesters.Count - harvesterSnapshot);

				if (HasInsertOutputQuery)
					throw new LinqToDBException(ErrorHelper.Error_OutputQuery_EagerLoad);

				strategy = strategy switch
				{
					EagerLoadingStrategy.CteUnion   => EagerLoadingStrategy.KeyedQuery,
					EagerLoadingStrategy.KeyedQuery => EagerLoadingStrategy.Default,
					_                               => throw new InvalidOperationException("EagerLoadingStrategy.Default must never fail."),
				};
			}
		}

		sealed class HarvesterResult<TKey, T>
			where TKey : notnull
		{
			Dictionary<TKey, List<T>>? _items;
			TKey                       _prevKey = default!;
			List<T>?                   _prevList;
			readonly IEqualityComparer<TKey>? _comparer;

			// The key of a single nullable correlation value (a column, a window value, a nested
			// branch's key boxed to object) can be NULL. A parent row with a NULL key gets the detail
			// rows the SQL matched to it: none for `= NULL`, the NULL-keyed rows when the predicate
			// compares NULLs as equal (CompareNulls.LikeClr). A dictionary rejects a null key, so
			// those rows are kept apart.
			List<T>?                   _nullKeyItems;

			public HarvesterResult()
			{
			}

			public HarvesterResult(IEqualityComparer<TKey> comparer)
			{
				_comparer = comparer;
			}

			public void Add(TKey key, T item)
			{
				List<T>? list;

				if (key is null)
				{
					_nullKeyItems ??= new List<T>();
					_nullKeyItems.Add(item);

					return;
				}

				if (_prevList != null && (_comparer != null ? _comparer.Equals(_prevKey, key) : _prevKey!.Equals(key)))
				{
					list = _prevList;
				}
				else
				{
					if (_items == null)
					{
						_items = new Dictionary<TKey, List<T>>(
							_comparer ?? (IEqualityComparer<TKey>)ValueComparer.GetDefaultValueComparer<TKey>(favorStructuralComparisons: true));
						list   = new List<T>();
						_items.Add(key, list);
					}
					else if (!_items.TryGetValue(key, out list))
					{
						list = new List<T>();
						_items.Add(key, list);
					}

					_prevKey  = key;
					_prevList = list;
				}

				list.Add(item);
			}

			public List<T> GetList(TKey key)
			{
				if (key is null)
					return _nullKeyItems ?? new List<T>();

				if (_items == null || !_items.TryGetValue(key, out var list))
					return new List<T>();
				return list;
			}
		}

	}
}
