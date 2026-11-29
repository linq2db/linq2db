using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Common;
using LinqToDB.Expressions;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Reflection;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

namespace LinqToDB.Internal.Linq.Builder
{
	partial class ExpressionBuilder
	{
		/// <summary>
		/// Batch-processes all CteUnion eager loads in an expression tree into a single UNION ALL query.
		/// Returns a mapping from each eager load's sequence expression to its harvester access expression,
		/// or null if batch processing is not possible.
		/// </summary>
		Dictionary<Expression, Expression>? ProcessCteUnionBatch(
			Expression          expression,
			IBuildContext       buildContext,
			ParameterExpression queryParameter,
			List<Harvester>     harvesters,
			Expression[]        previousKeys,
			EagerLoadState      state)
		{
			// Nested CTE batch (previousKeys non-empty) is not supported —
			// the CTE would select ALL parent rows without correlation to the outer level.
			if (previousKeys.Length > 0)
			{
				state.FallbackReason = EagerLoadFallbackReason.NestedBatchNotSupported;
				return null;
			}

			// Collect all eager loads in this expression
			var cteUnionLoads = new List<SqlEagerLoadExpression>();

			expression.Visit(cteUnionLoads, static (ctx, e) =>
			{
				if (e.NodeType == ExpressionType.Extension && e is SqlEagerLoadExpression eagerLoad)
					ctx.Add(eagerLoad);
			});

			if (cteUnionLoads.Count == 0)
			{
				state.FallbackReason = EagerLoadFallbackReason.NoEagerLoads;
				return null;
			}

			// Snapshot the user's outer OrderBy before any inner builds run — the parent CTE's
			// RN OVER (ORDER BY ...) needs to reflect this and only this. Then isolate so
			// ExpandContexts / BuildSequence calls below don't leak child orderings into
			// _currentOrderBy where they'd be picked up as if they were the user's outer order.
			var outerOrderBy = CurrentOrderBy is { Count: > 0 }
				? CurrentOrderBy.ToArray()
				: null;

			using var _orderByIsolation = IsolateOrderBy();

			// Pass 1: Collect dependencies from expanded sequences (lightweight — no BuildSequence).
			var allDependencies = new List<Expression>();
			var allDepsSet      = new HashSet<Expression>(ExpressionEqualityComparer.Instance);

			var branchInfos = new List<BranchInfo>();

			foreach (var eagerLoad in cteUnionLoads)
			{
				var itemType = eagerLoad.Type.GetItemType();
				if (itemType == null)
					continue;

				var dependencies = new HashSet<Expression>(ExpressionEqualityComparer.Instance);

				var sequenceExpression = eagerLoad.SequenceExpression;
				var expandedSequence   = ExpandContexts(buildContext, sequenceExpression);

				CollectDependencies(buildContext, expandedSequence, dependencies);

				dependencies.AddRange(previousKeys);

				// Zero-dependency branches (e.g. db.SelectQuery(() => new { Items1 = q1, Items2 = q2 }))
				// are allowed: we synthesise a constant int key so the CteUnion machinery can still
				// dispatch carriers by setId. Each branch keeps its own (possibly empty) mainKeys.
				var mainKeys = new Expression[dependencies.Count];
				int i = 0;
				foreach (var dependency in dependencies)
				{
					mainKeys[i] = dependency;
					++i;
				}

				var detailType = TypeHelper.GetEnumerableElementType(eagerLoad.Type);

				foreach (var dep in dependencies)
				{
					if (allDepsSet.Add(dep))
						allDependencies.Add(dep);
				}

				Expression? expandedPredicate = null;
				if (eagerLoad.Predicate != null)
				{
					expandedPredicate = ExpandContexts(buildContext, eagerLoad.Predicate);
					var predicateDeps = new HashSet<Expression>(ExpressionEqualityComparer.Instance);
					CollectDependencies(buildContext, expandedPredicate, predicateDeps);

					foreach (var dep in predicateDeps)
					{
						dependencies.Add(dep);
						if (allDepsSet.Add(dep))
							allDependencies.Add(dep);
					}
				}

				Expression mainKeyExpression = mainKeys.Length == 0
					? Expression.Constant(0)
					: mainKeys.Length == 1
						? mainKeys[0]
						: GenerateKeyExpression(mainKeys, 0);

				branchInfos.Add(new BranchInfo
				{
					EagerLoad          = eagerLoad,
					ExpandedSequence   = expandedSequence,
					DetailType         = detailType,
					MainKeys           = mainKeys,
					MainKeyExpression  = mainKeyExpression,
				});
			}

			if (branchInfos.Count == 0)
			{
				state.FallbackReason = EagerLoadFallbackReason.NoBranches;
				return null;
			}

			// Build root CTE — buildContext is used ONLY here. After this, everything uses CTE contexts.
			var sourceType           = buildContext.ElementType;
			var wrappedBuildContext  = new EagerContext(buildContext, sourceType);
			var mainExpression       = new ContextRefExpression(typeof(IQueryable<>).MakeGenericType(sourceType), wrappedBuildContext);
			var mainCteExpression    = Expression.Call(Methods.LinqToDB.AsCte.MakeGenericMethod(sourceType), mainExpression);

			var rootCteCtx      = BuildSequence(new BuildInfo((IBuildContext?)null, mainCteExpression, new SelectQuery()));
			var rootCteTableCtx = (CteTableContext)rootCteCtx;

			// Register all dependencies as key virtual fields on root CTE
			var keyVirtualFields = new MemberExpression[allDependencies.Count];
			for (int i = 0; i < allDependencies.Count; i++)
				keyVirtualFields[i] = rootCteTableCtx.RegisterVirtualField(allDependencies[i]);

			var keyTypes = keyVirtualFields.Select(vf => vf.Type).ToArray();
			// Zero-dep case: synthesise an int key so the carrier still has a key slot for dispatch.
			var cteKeyType = keyTypes.Length == 0
				? typeof(int)
				: keyTypes.Length == 1
					? keyTypes[0]
					: BuildValueTupleType(keyTypes);

			// Register RN.
			// Prefer the user's outer OrderBy (snapshotted before the branchInfos isolation) so
			// the parent CTE's row number reflects user-visible ordering. Fall back to key-based
			// RN when no OrderBy was specified, preserving today's behaviour for unsorted queries.
			MemberExpression rnVirtualField;
			{
				var rnOrderByList = new List<(Expression expr, bool descending, Sql.NullsPosition nulls)>();

				if (outerOrderBy != null)
				{
					foreach (var (expr, descending, nulls) in outerOrderBy)
						rnOrderByList.Add((expr, descending, nulls));
				}
				else
				{
					for (int i = 0; i < keyVirtualFields.Length; i++)
						rnOrderByList.Add((keyVirtualFields[i], false, Sql.NullsPosition.None));
				}

				Expression rnExpr = rnOrderByList.Count > 0
					? WindowFunctionHelpers.BuildRowNumber([], rnOrderByList.ToArray())
					: Expression.Constant(0L);

				rnVirtualField = rootCteTableCtx.RegisterVirtualField(rnExpr);
			}

			// Build replacement map: dependency → CTE virtual field
			var depToVF = new Dictionary<Expression, Expression>(ExpressionEqualityComparer.Instance);
			for (int i = 0; i < allDependencies.Count; i++)
				depToVF[allDependencies[i]] = keyVirtualFields[i];

			// Phase 3a: discover parent SQL placeholders. The branches loop reads these only to
			// decide whether the parent has scalar columns to carry through the parent UNION-ALL
			// branch — branch construction itself depends only on whether children correlate
			// with the parent (allDependencies).
			var mainRef          = new ContextRefExpression(sourceType, rootCteTableCtx);
			var mainBuiltExpr    = BuildSqlExpression(rootCteTableCtx, mainRef, BuildPurpose.Expression, BuildFlags.ForSetProjection);
			var mainPlaceholders = CollectDistinctPlaceholders(mainBuiltExpr, false);

			var simplifiedBranches = allDependencies.Count == 0;

			// Pass 2: Per-branch CTE-aware detail building.
			// Each branch gets its own CteTable. Virtual fields stored instead of placeholders.
			var branches = new List<CteUnionBranch>();

			foreach (var info in branchInfos)
			{
				var branchEnvType        = typeof(KeyDetailEnvelope<,>).MakeGenericType(cteKeyType, info.DetailType);
				var branchEnvKeyField    = branchEnvType.GetField(nameof(KeyDetailEnvelope<,>.Key))!;
				var branchEnvDetailField = branchEnvType.GetField(nameof(KeyDetailEnvelope<,>.Detail))!;

				Expression branchCteExpr;

				if (simplifiedBranches)
				{
					// Self-contained branch — child query doesn't correlate with parent. Branch CTE
					// reduces to child.Select(d => new KDE(0, d)).AsCte(). The constant 0 key is
					// matched by parentMapper's HarvesterResult.GetList(0) lookup. With branches no
					// longer referencing the parent CTE and the synthetic-parent iterator path
					// covering the parent row, the parent CTE has zero SqlCteTable references and
					// CteCollectorVisitor elides it from the WITH clause.
					var detailParam = Expression.Parameter(info.DetailType, "d");
					var envNew = Expression.New(
						branchEnvType.GetConstructorEx([cteKeyType, info.DetailType])!,
						[Expression.Constant(0), detailParam],
						[branchEnvKeyField, branchEnvDetailField]);
					var resultSel = Expression.Lambda(envNew, detailParam);

					var selectExpr = Expression.Call(
						Methods.Queryable.Select.MakeGenericMethod(info.DetailType, branchEnvType),
						info.ExpandedSequence,
						Expression.Quote(resultSel));

					branchCteExpr = Expression.Call(
						Methods.LinqToDB.AsCte.MakeGenericMethod(branchEnvType), selectExpr);
				}
				else
				{
					// Build full branch CTE: rootCTE.SelectDistinct().SelectMany(kd => child, (kd, d) => KeyDetailEnvelope(key, d)).AsCte()
					// 1. Replace parent deps with CTE virtual fields, retarget to per-branch CTE
					var cteChildSequence = info.ExpandedSequence.Transform(
						depToVF,
						static (map, e) => map.TryGetValue(e, out var replacement) ? replacement : e);

					var branchRootCtx = BuildSequence(new BuildInfo((IBuildContext?)null, mainCteExpression, new SelectQuery()));
					cteChildSequence = SequenceHelper.ReplaceContext(cteChildSequence, rootCteTableCtx, branchRootCtx);

					// 2. Build SelectMany with KeyDetailEnvelope result selector
					var branchRootRef   = new ContextRefExpression(typeof(IQueryable<>).MakeGenericType(sourceType), branchRootCtx);
					var smSourceParam   = Expression.Parameter(sourceType, "kd");
					var detailParameter = Expression.Parameter(info.DetailType, "d");

					// Key body: use ALL dependencies (not per-branch mainKeys) so key type
					// matches carrierKeyType across all branches in the UNION ALL.
					// Use virtual fields from branchRootCtx — they reference the SelectMany source
					// context and resolve through CteTableContext.MakeExpression.
					var branchRootTableCtx = (CteTableContext)branchRootCtx;
					var branchKeyVFs = new Expression[allDependencies.Count];
					for (int k = 0; k < allDependencies.Count; k++)
						branchKeyVFs[k] = branchRootTableCtx.RegisterVirtualField(allDependencies[k]);

					Expression branchKeyBody = branchKeyVFs.Length == 0
						? Expression.Constant(0)
						: branchKeyVFs.Length == 1
							? branchKeyVFs[0]
							: BuildValueTupleNew(cteKeyType, branchKeyVFs);

					var envNew = Expression.New(
						branchEnvType.GetConstructorEx([cteKeyType, info.DetailType])!,
						[branchKeyBody, detailParameter],
						[branchEnvKeyField, branchEnvDetailField]);

					// Virtual fields in cteChildSequence reference branchRootCtx (the SelectMany source).
					// Don't replace ContextRef → smSourceParam — virtual fields need the CTE context
					// for resolution. The SelectMany builder handles ContextRef(source) correctly.

					var distinctSrcExpr = Expression.Call(
						Methods.LinqToDB.SelectDistinct.MakeGenericMethod(sourceType), branchRootRef);

					var detailSelector = _buildSelectManyDetailSelectorInfo
						.MakeGenericMethod(sourceType, info.DetailType)
						.InvokeExt<LambdaExpression>(null, [cteChildSequence, smSourceParam]);

					var resultSelector = Expression.Lambda(envNew, smSourceParam, detailParameter);

					var selectManyExpr = Expression.Call(
						Methods.Queryable.SelectManyProjection.MakeGenericMethod(sourceType, info.DetailType, branchEnvType),
						distinctSrcExpr,
						Expression.Quote(detailSelector!), Expression.Quote(resultSelector));

					branchCteExpr = Expression.Call(
						Methods.LinqToDB.AsCte.MakeGenericMethod(branchEnvType), selectManyExpr);
				}

				// 3. Build branch CTE context and collect detail placeholders as virtual fields.
				// AsCte is lazy — BuildSequence returns a CteContext but the inner query (which
				// runs OrderByBuilder) builds when the first BuildSqlExpression hits it below.
				// Hold IsolateOrderBy across both calls so OrderBy registrations stay scoped to
				// this branch (no leakage between branches or to the outer chain). Snapshot
				// _currentOrderBy before manually disposing the scope.
				var branchOrderByScope = IsolateOrderBy();
				var branchCteCtx       = BuildSequence(new BuildInfo((IBuildContext?)null, branchCteExpr, new SelectQuery()));
				var branchCteTableCtx  = (CteTableContext)branchCteCtx;

				var cteDetailRef = Expression.Field(
					new ContextRefExpression(branchEnvType, branchCteTableCtx), branchEnvDetailField);
				var builtDetail  = BuildSqlExpression(branchCteTableCtx, cteDetailRef, BuildPurpose.Expression, BuildFlags.ForSetProjection);

				var branchCapturedOrderBy = CurrentOrderBy is { Count: > 0 } current ? current.ToArray() : null;
				branchOrderByScope.Dispose();

				var rawPlaceholders = CollectDistinctPlaceholders(builtDetail, false);

				if (rawPlaceholders.Count == 0)
					continue;

				var placeholderVFs = new List<MemberExpression>(rawPlaceholders.Count);
				for (int c = 0; c < rawPlaceholders.Count; c++)
					placeholderVFs.Add(branchCteTableCtx.RegisterVirtualField(rawPlaceholders[c]));

				// Register RN using the OrderBy captured after the branch's inner query was
				// built (BuildSqlExpression above triggered InitQuery, which ran OrderByBuilder).
				// Captured bodies already have ContextRefs anchored to the inner contexts that
				// participated in the branch's build, so RegisterVirtualField resolves them
				// against the right scope without re-walking the user's lambda.
				MemberExpression? branchRnVF = null;
				if (branchCapturedOrderBy is { Length: > 0 })
				{
					var rnExpr = WindowFunctionHelpers.BuildRowNumber([], branchCapturedOrderBy);
					branchRnVF = branchCteTableCtx.RegisterVirtualField(rnExpr);
				}

				var parentBranchIdx = branches.Count;
				branches.Add(new CteUnionBranch
				{
					EagerLoad            = info.EagerLoad,
					BuiltDetailExpr      = builtDetail,
					DetailContext        = branchCteCtx,
					DetailType           = info.DetailType,
					KeyType              = info.MainKeyExpression.Type,
					MainKeys             = info.MainKeys,
					Placeholders         = rawPlaceholders,
					PlaceholderVFs       = placeholderVFs,
					BranchCteExpr        = branchCteExpr,
					BranchCteType        = branchEnvType,
					BranchEnvKeyField    = branchEnvKeyField,
					RnVirtualField       = branchRnVF,
				});

				// Detect nested eager loads
				var pendingNested = new Queue<(int parentIdx, Expression detail, IBuildContext ctx)>();
				pendingNested.Enqueue((parentBranchIdx, builtDetail, branchCteCtx));

				while (pendingNested.Count > 0)
				{
					var (curParentIdx, curDetail, curCtx) = pendingNested.Dequeue();

					var curNestedELs = new List<SqlEagerLoadExpression>();
					curDetail.Visit(curNestedELs, static (list, e) =>
					{
						if (e is SqlEagerLoadExpression el) list.Add(el);
					});

					if (curNestedELs.Count == 0)
						continue;

					var curParentBranch = branches[curParentIdx];
					curParentBranch.NestedEagerLoads ??= new List<NestedEagerLoadInfo>();

					foreach (var nestedEL in curNestedELs)
					{
						var nestedDetailType = TypeHelper.GetEnumerableElementType(nestedEL.Type);

						var nestedExpandedSeq = ExpandContexts(curCtx, nestedEL.SequenceExpression);

						var nestedDeps = new HashSet<Expression>(ExpressionEqualityComparer.Instance);
						CollectDependencies(curCtx, nestedExpandedSeq, nestedDeps);

						if (nestedDeps.Count == 0)
						{
							state.FallbackReason = EagerLoadFallbackReason.NestedCorrelationNotFound;
							return null;
						}

						var nestedMainKeys = new Expression[nestedDeps.Count];
						{
							int nki = 0;
							foreach (var dep in nestedDeps)
								nestedMainKeys[nki++] = dep;
						}

						Expression nestedMainKeyExpression = nestedMainKeys.Length == 1
							? nestedMainKeys[0]
							: GenerateKeyExpression(nestedMainKeys, 0);

						// Build nested branch CTE: parentBranchCTE.SelectMany(pd => child, (pd, d) => KeyDetailEnvelope(key, d)).AsCte()
						var parentBranch     = branches[curParentIdx];
						var parentCteType    = parentBranch.BranchCteType!;

						// Build per-nested-branch CTE source from parent branch CTE
						var nestedSrcCtx = BuildSequence(new BuildInfo((IBuildContext?)null, parentBranch.BranchCteExpr!, new SelectQuery()));
						var nestedSrcRef = new ContextRefExpression(typeof(IQueryable<>).MakeGenericType(parentCteType), nestedSrcCtx);
						var nestedSmParam = Expression.Parameter(parentCteType, "pd");
						var nestedDetailParam = Expression.Parameter(nestedDetailType, "nd");

						// Register nested deps as virtual fields on nestedSrcCtx (parent branch CTE).
						// Same pattern as non-nested: virtual fields resolve through CTE context.
						var nestedSrcTableCtx = (CteTableContext)nestedSrcCtx;
						var nestedDepVFs = new Expression[nestedMainKeys.Length];
						for (int nk = 0; nk < nestedMainKeys.Length; nk++)
							nestedDepVFs[nk] = nestedSrcTableCtx.RegisterVirtualField(nestedMainKeys[nk]);

						var nestedDepToVF = new Dictionary<Expression, Expression>(ExpressionEqualityComparer.Instance);
						for (int nk = 0; nk < nestedMainKeys.Length; nk++)
							nestedDepToVF[nestedMainKeys[nk]] = nestedDepVFs[nk];

						var nestedChildSeq = nestedExpandedSeq.Transform(
							nestedDepToVF,
							static (map, e) => map.TryGetValue(e, out var r) ? r : e);

						// Key body from virtual fields
						var nestedCteKeyType = nestedMainKeyExpression.Type;
						Expression nestedKeyBody = nestedDepVFs.Length == 1
							? nestedDepVFs[0]
							: BuildValueTupleNew(nestedCteKeyType, nestedDepVFs);

						// Build KeyDetailEnvelope
						var nestedEnvType        = typeof(KeyDetailEnvelope<,>).MakeGenericType(nestedCteKeyType, nestedDetailType);
						var nestedEnvKeyField    = nestedEnvType.GetField(nameof(KeyDetailEnvelope<,>.Key))!;
						var nestedEnvDetailField = nestedEnvType.GetField(nameof(KeyDetailEnvelope<,>.Detail))!;

						var nestedEnvNew = Expression.New(
							nestedEnvType.GetConstructorEx([nestedCteKeyType, nestedDetailType])!,
							[nestedKeyBody, nestedDetailParam],
							[nestedEnvKeyField, nestedEnvDetailField]);

						var nestedDistinctSrc = Expression.Call(
							Methods.LinqToDB.SelectDistinct.MakeGenericMethod(parentCteType), nestedSrcRef);

						var nestedDetailSelector = _buildSelectManyDetailSelectorInfo
							.MakeGenericMethod(parentCteType, nestedDetailType)
							.InvokeExt<LambdaExpression>(null, [nestedChildSeq, nestedSmParam]);

						var nestedResultSelector = Expression.Lambda(nestedEnvNew, nestedSmParam, nestedDetailParam);

						var nestedSelectManyExpr = Expression.Call(
							Methods.Queryable.SelectManyProjection.MakeGenericMethod(parentCteType, nestedDetailType, nestedEnvType),
							nestedDistinctSrc,
							Expression.Quote(nestedDetailSelector!), Expression.Quote(nestedResultSelector));

						var nestedBranchCteExpr = Expression.Call(
							Methods.LinqToDB.AsCte.MakeGenericMethod(nestedEnvType), nestedSelectManyExpr);

						// Build nested branch CTE context. AsCte is lazy — BuildSequence returns a
						// CteContext but the inner query (which runs OrderByBuilder) builds when the
						// first BuildSqlExpression hits it below. Hold IsolateOrderBy across both
						// calls so OrderBy registrations stay scoped to this nested branch, then
						// snapshot _currentOrderBy before manually disposing the scope.
						var nestedOrderByScope      = IsolateOrderBy();
						var nestedBranchCteCtx      = BuildSequence(new BuildInfo((IBuildContext?)null, nestedBranchCteExpr, new SelectQuery()));
						var nestedBranchCteTableCtx = (CteTableContext)nestedBranchCteCtx;

						var nestedCteDetailRef = Expression.Field(
							new ContextRefExpression(nestedEnvType, nestedBranchCteTableCtx), nestedEnvDetailField);
						var nestedBuiltDetail = BuildSqlExpression(nestedBranchCteTableCtx, nestedCteDetailRef, BuildPurpose.Expression, BuildFlags.ForSetProjection);

						var nestedCapturedOrderBy = CurrentOrderBy is { Count: > 0 } currentNested ? currentNested.ToArray() : null;
						nestedOrderByScope.Dispose();

						var nestedPlaceholders = CollectDistinctPlaceholders(nestedBuiltDetail, false);
						if (nestedPlaceholders.Count == 0) continue;

						var nestedPlaceholderVFs = new List<MemberExpression>(nestedPlaceholders.Count);
						for (int nc = 0; nc < nestedPlaceholders.Count; nc++)
							nestedPlaceholderVFs.Add(nestedBranchCteTableCtx.RegisterVirtualField(nestedPlaceholders[nc]));

						MemberExpression? nestedRnVF = null;
						if (nestedCapturedOrderBy is { Length: > 0 })
						{
							var rnExpr = WindowFunctionHelpers.BuildRowNumber([], nestedCapturedOrderBy);
							nestedRnVF = nestedBranchCteTableCtx.RegisterVirtualField(rnExpr);
						}

						// Compute MainKeyPlaceholderIndices: for each nested dep, find its
						// index in the parent's PlaceholderVFs by registering it on the same
						// shared CteContext and matching by reference equality.
						// Match nested dep VFs to parent PlaceholderVFs by virtual field property name.
						// Both share the same CteContext (same CteClause), so VF names uniquely
						// identify CTE fields. Different CteTableContext instances produce different
						// MemberExpression objects but with the same SpecialPropertyInfo name.
						var nestedKeyPhIdxs = new int[nestedMainKeys.Length];
						for (int nk = 0; nk < nestedMainKeys.Length; nk++)
						{
							nestedKeyPhIdxs[nk] = -1;
							var nestedVFName = ((MemberExpression)nestedDepVFs[nk]).Member.Name;
							var parentVFs = curParentBranch.PlaceholderVFs;
							for (int pvi = 0; pvi < parentVFs.Count; pvi++)
							{
								if (string.Equals(parentVFs[pvi].Member.Name, nestedVFName, StringComparison.Ordinal))
								{
									nestedKeyPhIdxs[nk] = pvi;
									break;
								}
							}

							// The parent row looks its nested collection up by this key, so the key must reach
							// the carrier. A key that the parent's projection does not read (a computed member
							// of the child projection used only to correlate) is not among the parent's values:
							// carry it as one more value of the parent branch.
							if (nestedKeyPhIdxs[nk] < 0
								&& BuildSqlExpression(curCtx, nestedMainKeys[nk]) is SqlPlaceholderExpression keyPlaceholder)
							{
								curParentBranch.Placeholders.Add(keyPlaceholder);
								curParentBranch.PlaceholderVFs.Add(((CteTableContext)curCtx).RegisterVirtualField(keyPlaceholder));

								nestedKeyPhIdxs[nk] = curParentBranch.Placeholders.Count - 1;
							}
						}

						var nestedBranchIdx = branches.Count;
						branches.Add(new CteUnionBranch
						{
							EagerLoad            = nestedEL,
							BuiltDetailExpr      = nestedBuiltDetail,
							DetailContext        = nestedBranchCteCtx,
							DetailType           = nestedDetailType,
							KeyType              = nestedMainKeyExpression.Type,
							MainKeys             = nestedMainKeys,
							MainKeyPlaceholderIndices = nestedKeyPhIdxs,
							Placeholders         = nestedPlaceholders,
							PlaceholderVFs       = nestedPlaceholderVFs,
							BranchCteExpr        = nestedBranchCteExpr,
							BranchCteType        = nestedEnvType,
							BranchEnvKeyField    = nestedEnvKeyField,
							RnVirtualField       = nestedRnVF,
							IsNested             = true,
						});

						curParentBranch.NestedEagerLoads.Add(new NestedEagerLoadInfo
						{
							EagerLoad         = nestedEL,
							NestedBranchIndex = nestedBranchIdx,
						});

						pendingNested.Enqueue((nestedBranchIdx, nestedBuiltDetail, nestedBranchCteCtx));
					}
				}
			}

			if (branches.Count == 0)
			{
				state.FallbackReason = EagerLoadFallbackReason.NoBranches;
				return null;
			}

			// Materialize CTEs that are referenced more than once so each is evaluated a single time:
			// the main CTE (feeds every branch's SELECT DISTINCT key extraction AND the final UNION ALL)
			// and any branch with nested children (referenced by the child's SELECT DISTINCT AND the final
			// UNION ALL). Leaf branches are referenced once, so they stay inlinable. AS MATERIALIZED is a
			// no-op on providers that do not recognize it (only PostgreSQL 12+, SQLite 3.35+, ClickHouse 26.3+).
			// simplifiedBranches => branches do not reference the parent CTE (it is elided), nothing repeats.
			static void MarkMaterialized(CteTableContext cteTableContext) =>
				cteTableContext.CteContext.CteClause.Annotations.SetAnnotation(CteAnnotationNames.Materialized, true);

			if (!simplifiedBranches)
				MarkMaterialized(rootCteTableCtx);

			foreach (var materializedBranch in branches)
				if (materializedBranch.NestedEagerLoads is { Count: > 0 })
					MarkMaterialized((CteTableContext)materializedBranch.DetailContext);

			// SqlPlaceholderExpressions in allDependencies come from Concat/SetOperations.
			// They reference the SetOperation's SQL fields directly.
			// They are added to KDE keys and remapped to CTE later.

			// Verify all branches share the same key type
			var firstKeyType = branches[0].KeyType;
			if (branches.Exists(b => b.KeyType != firstKeyType))
			{
				state.FallbackReason = EagerLoadFallbackReason.KeyTypeMismatch;
				return null;
			}

			// Note: allDependencies only contains actual correlation columns (from CollectDependencies).
			// Parent entity data columns are in CTE.Data — they don't need to be in the Key.

			// Carrier key type matches CTE key type
			var carrierKeyType = cteKeyType;

			// Phase 3b: Build carrier type with slot reuse.
			// Slots: 0=setId, 1=key, 2=RN. Data slots start at 3.
			// A slot is reusable across branches only when three things match:
			//   1. the nullable CLR type (the ValueTuple<> slot type),
			//   2. the underlying DbDataType (so the UNION ALL column has a single compatible SQL type),
			//   3. the value converter attached to the originating column (so materialization reads through
			//      the right conversion).
			// Without (2) branches could emit e.g. int vs varchar into the same union column; without (3)
			// two columns sharing the same DB storage but different ValueConverters could be read through
			// the wrong conversion.
			const int dataSlotOffset = 3;
			var slotTypes      = new List<Type>            { typeof(int), carrierKeyType, typeof(long) };
			var slotDbTypes    = new List<DbDataType>();                     // parallel to slotOwners (data slots only)
			var slotConverters = new List<IValueConverter?>();               // parallel to slotOwners
			var slotOwners     = new List<int>();                            // parallel to slotDbTypes; -1 = shared

			// For each branch, slotMap[b][c] = carrier slot index for column c of branch b
			var slotMaps = new int[branches.Count + 1][]; // +1 for parent branch

			int AllocateSlot(int branchIndex, Type colType, DbDataType dbType, IValueConverter? converter, int[] currentSlotMap, int columnsBuiltSoFar)
			{
				nextSlot: for (int s = 0; s < slotOwners.Count; s++)
				{
					if (slotOwners[s] == branchIndex)
						continue;

					if (slotTypes[s + dataSlotOffset] != colType)
						continue;

					if (!slotDbTypes[s].Equals(dbType))
						continue;

					if (!ReferenceEquals(slotConverters[s], converter))
						continue;

					for (int pc = 0; pc < columnsBuiltSoFar; pc++)
					{
						if (currentSlotMap[pc] == s + dataSlotOffset)
							continue nextSlot;
					}

					slotOwners[s] = -1; // Mark as shared (used by multiple branches)
					return s + dataSlotOffset;
				}

				var newSlot = slotTypes.Count;
				slotOwners    .Add(branchIndex);
				slotTypes     .Add(colType);
				slotDbTypes   .Add(dbType);
				slotConverters.Add(converter);
				return newSlot;
			}

			(DbDataType DbType, IValueConverter? Converter) GetSlotMetadata(SqlPlaceholderExpression placeholder, Type nullableClrType)
			{
				var descriptor = QueryHelper.GetColumnDescriptor(placeholder.Sql);
				var dbType     = (descriptor?.GetDbDataType(true) ?? QueryHelper.GetDbDataType(placeholder.Sql, MappingSchema))
					.WithSystemType(nullableClrType);
				return (dbType, descriptor?.ValueConverter);
			}

			for (int b = 0; b < branches.Count; b++)
			{
				var phs = branches[b].Placeholders;
				slotMaps[b] = new int[phs.Count];

				for (int c = 0; c < phs.Count; c++)
				{
					var colType = phs[c].ConvertType;
					if (colType.IsValueType && Nullable.GetUnderlyingType(colType) == null)
						colType = typeof(Nullable<>).MakeGenericType(colType);

					var (dbType, converter) = GetSlotMetadata(phs[c], colType);
					slotMaps[b][c] = AllocateSlot(b, colType, dbType, converter, slotMaps[b], c);
				}
			}

			// Allocate parent slots (for parent branch in UNION ALL).
			// Parent participates in slot reuse on the same terms as child branches.
			var parentSetId   = branches.Count; // parent is the LAST setId
			var parentSlotMap = new int[mainPlaceholders.Count];
			slotMaps[branches.Count] = parentSlotMap;

			for (int c = 0; c < mainPlaceholders.Count; c++)
			{
				var colType = mainPlaceholders[c].ConvertType;
				if (colType.IsValueType && Nullable.GetUnderlyingType(colType) == null)
					colType = typeof(Nullable<>).MakeGenericType(colType);

				var (dbType, converter) = GetSlotMetadata(mainPlaceholders[c], colType);
				parentSlotMap[c] = AllocateSlot(parentSetId, colType, dbType, converter, parentSlotMap, c);
			}

			var maxColumns = DataContext.SqlProviderFlags.MaxColumnCount;
			if (maxColumns > 0 && slotTypes.Count > maxColumns)
			{
				state.FallbackReason = EagerLoadFallbackReason.MaxColumnCountExceeded;
				return null;
			}

			var carrierTypes = slotTypes.ToArray();
			var carrierType  = BuildValueTupleType(carrierTypes);

			// Phase 3c: Replace nested SqlEagerLoadExpressions in parent branches' BuiltDetailExpr
			// with runtime HarvesterResult lookups. Each nested branch's CTE Key = its correlation
			// columns (e.g., Department.Id). The lookup key is the corresponding parent placeholder.
			for (int b = 0; b < branches.Count; b++)
			{
				var branch = branches[b];
				if (branch.NestedEagerLoads == null || branch.NestedEagerLoads.Count == 0)
					continue;

				foreach (var nested in branch.NestedEagerLoads)
				{
					var nestedBranch = branches[nested.NestedBranchIndex];
					var nestedSetId  = nested.NestedBranchIndex;

					// Build the lookup key using pre-computed MainKeyPlaceholderIndices (no member name matching).
					var lookupKeyExprs = new List<Expression>();
					var keyPhIdxs = nestedBranch.MainKeyPlaceholderIndices;
					for (int ki = 0; ki < nestedBranch.MainKeys.Length; ki++)
					{
						if (keyPhIdxs != null && ki < keyPhIdxs.Length && keyPhIdxs[ki] >= 0)
							lookupKeyExprs.Add(branch.Placeholders[keyPhIdxs[ki]]);
						else
							lookupKeyExprs.Add(nestedBranch.MainKeys[ki]);
					}

					var lookupKey = lookupKeyExprs.Count == 1
						? lookupKeyExprs[0]
						: GenerateKeyExpression(lookupKeyExprs.ToArray(), 0);

					var harvesterResultType = typeof(HarvesterResult<,>).MakeGenericType(typeof(object), typeof(object));
					var getListMethod      = harvesterResultType.GetMethod(nameof(HarvesterResult<,>.GetList))!;

					if (lookupKey.Type.IsValueType)
						lookupKey = Expression.Convert(lookupKey, typeof(object));

					Expression lookupExpr = Expression.Call(
						Expression.Convert(
							new NestedHarvesterLookupExpression(nestedSetId, harvesterResultType),
							harvesterResultType),
						getListMethod,
						lookupKey);

					var objParam   = Expression.Parameter(typeof(object), "nested_o");
					var castLambda = Expression.Lambda(Expression.Convert(objParam, nestedBranch.DetailType), objParam);
					lookupExpr = Expression.Call(
						typeof(Enumerable), nameof(Enumerable.Select),
						[typeof(object), nestedBranch.DetailType],
						lookupExpr, castLambda);

					lookupExpr = Expression.Call(
						typeof(Enumerable), nameof(Enumerable.ToList),
						[nestedBranch.DetailType],
						lookupExpr);

					// Carrier sort (setId, RN, key) drives HarvesterResult bucket order through the
					// branch's RN field — no in-memory re-sort needed here, child OrderBy is already
					// preserved by RN encoding.

					lookupExpr = SqlAdjustTypeExpression.AdjustType(lookupExpr, nested.EagerLoad.Type, MappingSchema);

					branch.BuiltDetailExpr = branch.BuiltDetailExpr.Transform(
						(nested.EagerLoad, lookupExpr),
						static (ctx, e) => e is SqlEagerLoadExpression sel && sel == ctx.EagerLoad ? ctx.lookupExpr : e);
				}
			}

			// Phase 5: Build per-branch CTEs and UNION ALL carrier.
			// Each branch: rootCTE.SelectMany(…, (kd,d) => d) → .AsCte() → .Select(…) → carrier
			// Nested branches chain from parent branch's CTE instead of the root parent CTE.

			Expression? concatExpr = null;

			// Phase 5: Build carrier from pre-built branch CTEs.
			// Branch CTEs were already constructed in Phase 2b with KeyDetailEnvelope.
			for (int b = 0; b < branches.Count; b++)
			{
				var branch         = branches[b];
				var branchEnvType  = branch.BranchCteType!;
				var branchEnvKeyField   = branch.BranchEnvKeyField!;

				// Build carrier from the pre-built branch CTE context
				var cteTableCtx = (CteTableContext)branch.DetailContext;

				var cSelectParam = Expression.Parameter(branchEnvType, "c");

				var args = new Expression[carrierTypes.Length];
				args[0] = Expression.Constant(b); // setId

				// Key: direct field access on carrier lambda parameter
				var cKeyAccess = Expression.Field(cSelectParam, branchEnvKeyField);
				args[1] = cKeyAccess.Type != carrierKeyType ? Expression.Convert(cKeyAccess, carrierKeyType) : cKeyAccess;

				// RN: register as virtual field
				// RN: use pre-registered RnVirtualField from Phase 2b (if available),
				// otherwise register constant 0L
				MemberExpression branchRnVF;
				if (branch.RnVirtualField != null)
				{
					branchRnVF = branch.RnVirtualField;
				}
				else
				{
					branchRnVF = cteTableCtx.RegisterVirtualField(Expression.Constant(0L));
				}

				args[2] = branchRnVF;

				// Data: use pre-registered PlaceholderVFs from Phase 2b
				for (int s = dataSlotOffset; s < args.Length; s++)
					args[s] = Expression.Default(carrierTypes[s]);

				for (int c = 0; c < branch.PlaceholderVFs.Count; c++)
				{
					var slotIdx = slotMaps[b][c];
					Expression access = branch.PlaceholderVFs[c];
					if (access.Type != carrierTypes[slotIdx])
						access = Expression.Convert(access, carrierTypes[slotIdx]);
					args[slotIdx] = access;
				}

				// Ensure all carrier args match expected types
				for (int s = 0; s < args.Length; s++)
				{
					if (args[s].Type != carrierTypes[s])
						args[s] = Expression.Convert(args[s], carrierTypes[s]);
				}

				var carrierNew = BuildValueTupleNew(carrierType, args);
				var carrierSelectLambda = Expression.Lambda(carrierNew, cSelectParam);

				var branchCarrierQuery = Expression.Call(
					Methods.Queryable.Select.MakeGenericMethod(branchEnvType, carrierType),
					new ContextRefExpression(typeof(IQueryable<>).MakeGenericType(branchEnvType), cteTableCtx),
					Expression.Quote(carrierSelectLambda));

				concatExpr = concatExpr == null
					? branchCarrierQuery
					: Expression.Call(Methods.Queryable.Concat.MakeGenericMethod(carrierType), concatExpr, branchCarrierQuery);
			}

			if (concatExpr == null)
				throw new LinqToDBException("CteUnion: No branches produced carrier expressions.");

			// Phase 5b: Add parent branch (setId = parentSetId, LAST in UNION ALL).
			// Parent data comes from the root CTE (which wraps buildContext — entity or SetOperation).
			//
			// emitParentBranch — parent has scalar SQL placeholders that need to flow through the
			//   UNION ALL carrier; iterator filters parent rows by setId.
			// synthesizeParent — no scalars and no dependencies; the parent row is materialized in
			//   C# from default(TCarrier) and HarvesterResult lookups, no parent branch is emitted.
			// useInlineMode    — either of the above; if neither, falls back to harvester execution
			//   (UNION ALL runs as a child harvester, main query runs separately).
			var emitParentBranch = mainPlaceholders.Count > 0;
			var synthesizeParent = !emitParentBranch && allDependencies.Count == 0;
			var useInlineMode    = emitParentBranch || synthesizeParent;

			if (!emitParentBranch)
				parentSetId = -1;

			if (emitParentBranch)
			{
				// Parent data from root CTE via virtual fields (works for both entity and SetOperation).
				var parentBranchCtx      = BuildSequence(new BuildInfo((IBuildContext?)null, mainCteExpression, new SelectQuery()));
				var parentBranchTableCtx = (CteTableContext)parentBranchCtx;

				var parentParam = Expression.Parameter(sourceType, "p");
				var parentArgs  = new Expression[carrierTypes.Length];
				parentArgs[0] = Expression.Constant(parentSetId);

				// Key: register allDependencies as virtual fields on parent CTE context.
				// Zero-dep case: synthesise an int constant so the carrier's key slot has a value
				// (consistent with branchKeyBody / cteKeyType above).
				var parentKeyVFs = new Expression[allDependencies.Count];
				for (int k = 0; k < allDependencies.Count; k++)
					parentKeyVFs[k] = parentBranchTableCtx.RegisterVirtualField(allDependencies[k]);

				parentArgs[1] = parentKeyVFs.Length == 0
					? Expression.Constant(0)
					: parentKeyVFs.Length == 1
						? parentKeyVFs[0]
						: GenerateKeyExpression(parentKeyVFs, 0);

				// RN: prefer user's outer OrderBy (captured before the branchInfos loop's isolation);
				// fall back to parent keys when no OrderBy was specified.
				{
					var parentRnOrderBy = new List<(Expression expr, bool descending, Sql.NullsPosition nulls)>();

					if (outerOrderBy != null)
					{
						foreach (var (expr, descending, nulls) in outerOrderBy)
							parentRnOrderBy.Add((expr, descending, nulls));
					}
					else
					{
						for (int k = 0; k < parentKeyVFs.Length; k++)
							parentRnOrderBy.Add((parentKeyVFs[k], false, Sql.NullsPosition.None));
					}

					var parentRnExpr = parentRnOrderBy.Count > 0
						? WindowFunctionHelpers.BuildRowNumber([], parentRnOrderBy.ToArray())
						: Expression.Constant(0L);

					parentArgs[2] = parentBranchTableCtx.RegisterVirtualField(parentRnExpr);
				}

				for (int s = dataSlotOffset; s < parentArgs.Length; s++)
					parentArgs[s] = Expression.Default(carrierTypes[s]);

				// Data: build from the parent CTE context itself (not external mainPlaceholders)
				{
					var parentCteRef   = new ContextRefExpression(sourceType, parentBranchTableCtx);
					var parentBuiltCte = BuildSqlExpression(parentBranchTableCtx, parentCteRef, BuildPurpose.Expression, BuildFlags.ForSetProjection);
					var parentCtePhs   = CollectDistinctPlaceholders(parentBuiltCte, false);

					for (int c = 0; c < parentCtePhs.Count && c < mainPlaceholders.Count; c++)
					{
						var slotIdx = parentSlotMap[c];
						Expression access = parentBranchTableCtx.RegisterVirtualField(parentCtePhs[c]);

						if (access.Type != carrierTypes[slotIdx])
							access = Expression.Convert(access, carrierTypes[slotIdx]);
						parentArgs[slotIdx] = access;
					}
				}

				// Ensure all carrier args match expected types
				for (int s = 0; s < parentArgs.Length; s++)
				{
					if (parentArgs[s].Type != carrierTypes[s])
						parentArgs[s] = Expression.Convert(parentArgs[s], carrierTypes[s]);
				}

				var parentCarrierNew = BuildValueTupleNew(carrierType, parentArgs);
				var parentSelectLambda = Expression.Lambda(parentCarrierNew, parentParam);

				var parentBranchQuery = Expression.Call(
					Methods.Queryable.Select.MakeGenericMethod(sourceType, carrierType),
					new ContextRefExpression(typeof(IQueryable<>).MakeGenericType(sourceType), parentBranchCtx),
					Expression.Quote(parentSelectLambda));

				concatExpr = Expression.Call(Methods.Queryable.Concat.MakeGenericMethod(carrierType), concatExpr!, parentBranchQuery);
			}

			// Phase 5c: ORDER BY setId, RN, key for deterministic dispatch and row ordering.
			// RN comes before key so parent rows (single setId block) end up in user_rank order
			// (when an outer OrderBy was specified) or key-rank order (otherwise). Children are
			// matched into HarvesterResult by key, so cross-parent interleaving in the carrier is
			// harmless — within each parent's bucket, child carriers are added in RN order which
			// preserves child OrderBy semantics.
			//
			// Note: the older `setId, key, RN` order accessed slots 0, 1, 2 sequentially, which
			// avoids a wrapper-SELECT positional-resolution issue on Oracle/Informix UNION ALL.
			// `setId, RN, key` accesses 0, 2, 1 and may trigger that wrapper. Verify on those
			// providers; if it regresses, swap carrier slot positions so RN moves to slot 1 and
			// key to slot 2 (mechanical change across carrier construction sites).
			{
				var orderParam  = Expression.Parameter(carrierType, "ord");
				var setIdAccess = AccessValueTupleField(orderParam, 0);
				var keyAccess   = AccessValueTupleField(orderParam, 1); // slot 1 = key
				var rnAccess    = AccessValueTupleField(orderParam, 2); // slot 2 = RN

				concatExpr = Expression.Call(
					Methods.Queryable.OrderBy.MakeGenericMethod(carrierType, typeof(int)),
					concatExpr!,
					Expression.Quote(Expression.Lambda(setIdAccess, orderParam)));

				if (rnAccess.Type != typeof(long))
					rnAccess = Expression.Convert(rnAccess, typeof(long));

				concatExpr = Expression.Call(
					Methods.Queryable.ThenBy.MakeGenericMethod(carrierType, typeof(long)),
					concatExpr,
					Expression.Quote(Expression.Lambda(rnAccess, orderParam)));

				concatExpr = Expression.Call(
					Methods.Queryable.ThenBy.MakeGenericMethod(carrierType, carrierKeyType),
					concatExpr,
					Expression.Quote(Expression.Lambda(keyAccess, orderParam)));
			}

			// Phase 6: Build UNION ALL combined sequence
			var combinedSequence = BuildSequence(new BuildInfo((IBuildContext?)null, concatExpr,
				new SelectQuery()));

			if (useInlineMode)
			{
				// Phase 7a: Single-query mode — store UNION ALL info for Phase 2 (applied in BuildQuery).
				state.CteUnionInfo = new CteUnionPhase2Info
				{
					CombinedSequence   = combinedSequence,
					KeyType            = cteKeyType,
					CarrierType        = carrierType,
					CarrierTypes       = carrierTypes,
					Branches           = branches.ToArray(),
					SlotMaps           = slotMaps,
					ParentSetId        = parentSetId,
					ParentSlotMap      = parentSlotMap,
					SynthesizeParent   = synthesizeParent,
				};
				state.HasCteUnionQuery = true;

				// Request that the main query be marked finalized on commit — its statement shares the
				// SelectQuery with the CTE body and must not be finalized separately (mutations like
				// Oracle 11's ReplaceTakeSkipWithRowNum would corrupt the shared CTE body). The union
				// query built in SetupCteUnionQuery has its own independent finalization. The actual
				// _query.IsFinalized = true is applied only when CompleteEagerLoadingExpressions commits.
				state.QueryFinalizedRequested = true;
			}

			// Phase 7b: Build result expressions
			var results = new Dictionary<Expression, Expression>(ExpressionEqualityComparer.Instance);

			if (useInlineMode)
			{
				// Single-query mode: HarvesterResult access is resolved at runtime in Phase 2
				for (int b = 0; b < branches.Count; b++)
				{
					var branch     = branches[b];
					var detailType = branch.DetailType;

					// Use full allDependencies key to match carrier key.
					// Zero-dep case: synthesise constant 0 (mirrors parentArgs[1] / branchKeyBody / cteKeyType).
					var keyExpr = allDependencies.Count == 0
						? (Expression)Expression.Constant(0)
						: allDependencies.Count == 1
							? allDependencies[0]
							: GenerateKeyExpression(allDependencies.ToArray(), 0);

					var harvesterResultType = typeof(HarvesterResult<,>).MakeGenericType(cteKeyType, typeof(object));
					var getListMethod      = harvesterResultType.GetMethod(nameof(HarvesterResult<,>.GetList))!;

					Expression harvesterAccess = Expression.Convert(
						Expression.ArrayIndex(
							Expression.Convert(
								Expression.Call(ExecutionContextParam, SqlCommandExecutionContext.GetResultMethodInfo, ExpressionInstances.Int32(harvesters.Count)),
								typeof(object?[])),
							ExpressionInstances.Int32(b)),
						harvesterResultType);

					Expression resultExpr = Expression.Call(harvesterAccess, getListMethod, keyExpr);

					var objParam = Expression.Parameter(typeof(object), "o");
					var castLambda = Expression.Lambda(Expression.Convert(objParam, detailType), objParam);
					resultExpr = Expression.Call(
						typeof(Enumerable), nameof(Enumerable.Select),
						[typeof(object), detailType],
						resultExpr, castLambda);

					resultExpr = Expression.Call(
						typeof(Enumerable), nameof(Enumerable.ToList),
						[detailType],
						resultExpr);

					// Carrier sort (setId, RN, key) drives HarvesterResult bucket order through the
					// branch's RN field — no in-memory re-sort needed here, child OrderBy is already
					// preserved by RN encoding.

					resultExpr = SqlAdjustTypeExpression.AdjustType(resultExpr, branch.EagerLoad.Type, MappingSchema);
					results[branch.EagerLoad.SequenceExpression] = resultExpr;
				}

				harvesters.Add(new CteUnionPlaceholderHarvester());
			}
			else
			{
				// Harvester mode: create CteUnionHarvester that executes the UNION ALL as a child query
				Expression mainKeyExpression = allDependencies.Count == 0
					? Expression.Constant(0)
					: allDependencies.Count == 1
						? allDependencies[0]
						: GenerateKeyExpression(allDependencies.ToArray(), 0);

				var result = (Dictionary<Expression, Expression>)_buildCteUnionHarvesterMethodInfo
					.MakeGenericMethod(cteKeyType, carrierType)
					.InvokeExt<object>(this, new object?[]
					{
						combinedSequence,
						mainKeyExpression,
						queryParameter, harvesters,
						branches.ToArray(), slotMaps, carrierTypes,
					})!;

				foreach (var kvp in result)
					results[kvp.Key] = kvp.Value;
			}

			return results;
		}

		/// <summary>
		/// Builds the per-branch detail extractors that reconstruct each child detail from a carrier
		/// ValueTuple slot, resolving any nested harvester lookups. Shared by the harvester
		/// (BuildCteUnionHarvester) and inline (SetupCteUnionQuery) execution modes.
		/// </summary>
		Func<TCarrier, SqlCommandExecutionContext?, object>[] BuildCteUnionDetailExtractors<TCarrier>(CteUnionBranch[] branches, int[][] slotMaps, int harvesterIndex)
		{
			var detailExtractors = new Func<TCarrier, SqlCommandExecutionContext?, object>[branches.Length];

			for (int b = 0; b < branches.Length; b++)
			{
				var branch = branches[b];
				var cp     = Expression.Parameter(typeof(TCarrier), "vt");
				var pa     = Expression.Parameter(typeof(SqlCommandExecutionContext), "pa");

				// Reconstruct using builtDetailExpr: replace each SqlPlaceholderExpression
				// with the corresponding carrier VT field access
				var placeholderToSlot = new Dictionary<SqlPlaceholderExpression, int>(branch.Placeholders.Count);
				for (int c = 0; c < branch.Placeholders.Count; c++)
				{
					placeholderToSlot[branch.Placeholders[c]] = slotMaps[b][c];
				}

				var reconstructed = branch.BuiltDetailExpr.Transform(
					(placeholderToSlot, cp, pa, harvesterIndex),
					static (ctx, e) =>
					{
						if (e is SqlPlaceholderExpression spe && ctx.placeholderToSlot.TryGetValue(spe, out var slotIdx))
						{
							var access = AccessValueTupleField(ctx.cp, slotIdx);

							if (access.Type != spe.ConvertType)
								access = Expression.Convert(access, spe.ConvertType);

							return access;
						}

						// Resolve NestedHarvesterLookupExpression to a harvesterResults array lookup
						if (e is NestedHarvesterLookupExpression nple)
						{
							return Expression.Convert(
								Expression.ArrayIndex(
									Expression.Convert(
										Expression.Call(ctx.pa, SqlCommandExecutionContext.GetResultMethodInfo, ExpressionInstances.Int32(ctx.harvesterIndex)),
										typeof(object?[])),
									ExpressionInstances.Int32(nple.NestedSetId)),
								nple.HarvesterResultType);
						}

						return e;
					});

				// Finalize SqlGenericConstructorExpression nodes into compilable MemberInit/New
				reconstructed = FinalizeConstructors(branch.DetailContext, reconstructed);
				reconstructed = reconstructed.Transform(pa, static (ctx, e) => e == ExecutionContextParam ? ctx : e);

				if (reconstructed.Type != branch.DetailType)
					reconstructed = Expression.Convert(reconstructed, branch.DetailType);

				detailExtractors[b] = Expression.Lambda<Func<TCarrier, SqlCommandExecutionContext?, object>>(
					Expression.Convert(reconstructed, typeof(object)), cp, pa).CompileExpression();
			}

			return detailExtractors;
		}

		static readonly MethodInfo _buildCteUnionHarvesterMethodInfo =
			typeof(ExpressionBuilder).GetMethod(nameof(BuildCteUnionHarvester), BindingFlags.Instance | BindingFlags.NonPublic)
			?? throw new InvalidOperationException();

		Dictionary<Expression, Expression> BuildCteUnionHarvester<TKey, TCarrier>(
			IBuildContext       combinedSequence,
			Expression          keyExpression,
			ParameterExpression queryParameter,
			List<Harvester>     harvesters,
			CteUnionBranch[]    branches,
			int[][]             slotMaps,
			Type[]              carrierTypes)
			where TKey : notnull
		{
			var query = new Query<TCarrier>(DataContext);
			query.Init(combinedSequence);
			query.SetParametersAccessors(_parametersContext.CurrentSqlParameters.ToList());

			if (!BuildQuery(query, combinedSequence, queryParameter, ref harvesters!, []))
			{
				// Surface the specific translation error per eager load instead of a generic throw, matching
				// BuildHarvesterQueryAttached / BuildKeyedQueryHarvesterAttached so the real cause is reported.
				var errorResult = new Dictionary<Expression, Expression>(branches.Length);
				foreach (var branch in branches)
					errorResult[branch.EagerLoad.SequenceExpression] = query.ErrorExpression!;
				return errorResult;
			}

			// Build setId extractor
			var carrierParam   = Expression.Parameter(typeof(TCarrier), "vt");
			var setIdAccess    = AccessValueTupleField(carrierParam, 0);
			var setIdExtractor = Expression.Lambda<Func<TCarrier, int>>(setIdAccess, carrierParam).CompileExpression();

			// Build key extractor
			var keyAccess = AccessValueTupleField(carrierParam, 1);
			if (keyAccess.Type != typeof(TKey))
				keyAccess = Expression.Convert(keyAccess, typeof(TKey));
			var keyExtractor = Expression.Lambda<Func<TCarrier, TKey>>(keyAccess, carrierParam).CompileExpression();

			// Build detail extractors per branch — reconstruct detail from carrier VT slots
			var detailExtractors = BuildCteUnionDetailExtractors<TCarrier>(branches, slotMaps, harvesters.Count);

			// Create harvester — compute nested processing order (deepest first)
			int[]? nestedProcessingOrder = null;
			{
				List<int>? nestedIds = null;
				for (int b = 0; b < branches.Length; b++)
				{
					if (branches[b].IsNested)
					{
						nestedIds ??= new List<int>();
						nestedIds.Add(b);
					}
				}

				if (nestedIds != null)
				{
					nestedIds.Sort();
					nestedIds.Reverse(); // deepest first (BFS assigns higher indices to deeper levels)
					nestedProcessingOrder = nestedIds.ToArray();
				}
			}

			var idx       = harvesters.Count;
			var harvester = new CteUnionHarvester<TKey, TCarrier>(query, setIdExtractor, keyExtractor, detailExtractors, branches.Length, nestedProcessingOrder, idx);
			harvesters.Add(harvester);

			// Build result expressions for each branch
			var results = new Dictionary<Expression, Expression>(ExpressionEqualityComparer.Instance);

			for (int b = 0; b < branches.Length; b++)
			{
				var branch     = branches[b];
				var detailType = branch.DetailType;

				// Access: ((HarvesterResult<TKey, object>)((object?[])harvesters[idx])[b]).GetList(key)
				// Then cast each element to detailType
				var harvesterResultType = typeof(HarvesterResult<,>).MakeGenericType(typeof(TKey), typeof(object));
				var getListMethod      = harvesterResultType.GetMethod("GetList")!;

				Expression harvesterAccess = Expression.Convert(
					Expression.ArrayIndex(
						Expression.Convert(
							Expression.Call(ExecutionContextParam, SqlCommandExecutionContext.GetResultMethodInfo, ExpressionInstances.Int32(idx)),
							typeof(object?[])),
						ExpressionInstances.Int32(b)),
					harvesterResultType);

				Expression resultExpr = Expression.Call(harvesterAccess, getListMethod, keyExpression);

				// Cast List<object> to List<DetailType> via Select + Cast
				var objParam = Expression.Parameter(typeof(object), "o");
				var castLambda = Expression.Lambda(Expression.Convert(objParam, detailType), objParam);
				resultExpr = Expression.Call(
					typeof(Enumerable), nameof(Enumerable.Select),
					[typeof(object), detailType],
					resultExpr, castLambda);

				// ToList() to match expected List<T> type
				resultExpr = Expression.Call(
					typeof(Enumerable), nameof(Enumerable.ToList),
					[detailType],
					resultExpr);

				// Carrier sort (setId, RN, key) drives HarvesterResult bucket order through the
				// branch's RN field — no in-memory re-sort needed here, child OrderBy is already
				// preserved by RN encoding.

				resultExpr = SqlAdjustTypeExpression.AdjustType(resultExpr, branch.EagerLoad.Type, MappingSchema);

				results[branch.EagerLoad.SequenceExpression] = resultExpr;
			}

			return results;
		}

		/// <summary>
		/// Phase 2: Called from BuildQuery. Replaces the main query's GetResultEnumerable
		/// with a streaming iterator over the UNION ALL result.
		/// </summary>
		void SetRunQueryWithCteUnion<T>(
			Query<T>            query,
			IBuildContext       sequence,
			Expression          finalized,
			List<Harvester>     harvesters,
			int                 harvesterStartIndex,
			ParameterExpression queryParameter,
			CteUnionPhase2Info  info)
		{
			try
			{
				_setupCteUnionQueryMethodInfo
					.MakeGenericMethod(typeof(T), info.KeyType, info.CarrierType)
					.InvokeExt(this, [query, sequence, finalized, harvesters, harvesterStartIndex, info, queryParameter]);
			}
			catch (Exception ex) when (ex is not LinqToDBException)
			{
				throw new LinqToDBException($"CteUnion SetupCteUnionQuery failed: {ex.GetType().Name}: {ex.Message}\nInner: {ex.InnerException?.Message}", ex);
			}
		}

		static readonly MethodInfo _setupCteUnionQueryMethodInfo =
			typeof(ExpressionBuilder).GetMethod(nameof(SetupCteUnionQuery), BindingFlags.Instance | BindingFlags.NonPublic)
			?? throw new InvalidOperationException();

		void SetupCteUnionQuery<T, TKey, TCarrier>(
			Query<T>            query,
			IBuildContext       sequence,
			Expression          finalized,
			List<Harvester>     harvesters,
			int                 harvesterStartIndex,
			CteUnionPhase2Info  info,
			ParameterExpression queryParameter)
			where TKey : notnull
		{
			var branches     = info.Branches;
			var carrierTypes = info.CarrierTypes;

			// 1. Build UNION ALL query
			var unionQuery = new Query<TCarrier>(DataContext);
			unionQuery.Init(info.CombinedSequence);
			unionQuery.SetParametersAccessors(_parametersContext.CurrentSqlParameters.ToList());

			// Force all carrier fields into the UNION ALL's SELECT columns BEFORE BuildQuery.
			// Without this, SetOperationBuilder only registers columns from the first branch,
			// and parent-only columns get stripped by the optimizer.
			try
			{
				var combinedRef = new ContextRefExpression(typeof(TCarrier), info.CombinedSequence);
				for (int f = 0; f < info.CarrierTypes.Length; f++)
				{
					var fieldAccess = AccessValueTupleField(combinedRef, f);
					var built = BuildSqlExpression(info.CombinedSequence, fieldAccess, BuildPurpose.Sql, BuildFlags.ForKeys);
					if (built is SqlPlaceholderExpression ph)
						ToColumns(info.CombinedSequence.SelectQuery, ph);
				}
			}
			catch (Exception ex)
			{
				throw new LinqToDBException($"CteUnion: Force carrier fields failed: {ex.Message}", ex);
			}

			// Build the UNION ALL mapper
			try
			{
				if (!BuildQuery(unionQuery, info.CombinedSequence, queryParameter, ref harvesters!, []))
					throw new LinqToDBException("Failed to build CteUnion combined query.");
			}
			catch (LinqToDBException) { throw; }
			catch (Exception ex)
			{
				throw new LinqToDBException($"CteUnion: BuildQuery(unionQuery) failed: {ex.Message}", ex);
			}

				// 2. Build carrier extractors
			var carrierParam   = Expression.Parameter(typeof(TCarrier), "vt");
			var setIdAccess    = AccessValueTupleField(carrierParam, 0);
			var setIdExtractor = Expression.Lambda<Func<TCarrier, int>>(setIdAccess, carrierParam).CompileExpression();

			var keyAccess = AccessValueTupleField(carrierParam, 1);
			if (keyAccess.Type != typeof(TKey))
				keyAccess = Expression.Convert(keyAccess, typeof(TKey));
			var keyExtractor = Expression.Lambda<Func<TCarrier, TKey>>(keyAccess, carrierParam).CompileExpression();

						// 3. Build detail extractors per child branch (carrier slots -> detail; nested lookups resolved).
			var detailExtractors = BuildCteUnionDetailExtractors<TCarrier>(branches, info.SlotMaps, harvesterStartIndex);

			// 4. Build parent row reconstruction: replace SqlPlaceholderExpressions in the main
			//    expression with carrier slot access by positional matching.
			//    Collect placeholders from finalized in order — they correspond 1:1 to mainPlaceholders.
			var parentCarrierParam = Expression.Parameter(typeof(TCarrier), "pvt");

			var finalizedPlaceholders = CollectDistinctPlaceholders(finalized, false);
			var phToSlot = new Dictionary<SqlPlaceholderExpression, int>(finalizedPlaceholders.Count);
			for (int i = 0; i < finalizedPlaceholders.Count && i < info.ParentSlotMap.Length; i++)
				phToSlot[finalizedPlaceholders[i]] = info.ParentSlotMap[i];

			var parentReconstructed = finalized.Transform(
				(phToSlot, parentCarrierParam),
				static (ctx, e) =>
				{
					if (e is SqlPlaceholderExpression spe && ctx.phToSlot.TryGetValue(spe, out var slotIdx))
					{
						var access = AccessValueTupleField(ctx.parentCarrierParam, slotIdx);
						if (access.Type != spe.ConvertType)
							access = Expression.Convert(access, spe.ConvertType);
						return access;
					}

					return e;
				});

			// Replace ExecutionContextParam with a closure variable (populated at runtime)
			var harvesterArrayVar = Expression.Variable(typeof(SqlCommandExecutionContext), "executionContext");
			parentReconstructed = parentReconstructed.Transform(
				harvesterArrayVar,
				static (ctx, e) => e == ExecutionContextParam ? ctx : e);

			var parentMapper = Expression.Lambda<Func<IQueryExpressions, object?[]?, TCarrier, SqlCommandExecutionContext?, T>>(
				parentReconstructed,
				QueryExpressionContainerParam,
				ParametersParam,
				parentCarrierParam, harvesterArrayVar).CompileExpression();

			// 5. Determine which branches are nested and compute processing order (deepest first)
			HashSet<int>? nestedSetIds0 = null;
			int[]? nestedProcessingOrder0 = null;
			{
				List<int>? nestedIds0 = null;
				for (int b0 = 0; b0 < branches.Length; b0++)
				{
					if (branches[b0].IsNested)
					{
						nestedIds0 ??= new List<int>();
						nestedIds0.Add(b0);
					}
				}

				if (nestedIds0 != null)
				{
					nestedSetIds0 = [..nestedIds0];
					nestedIds0.Sort();
					nestedIds0.Reverse(); // deepest first (BFS assigns higher indices to deeper levels)
					nestedProcessingOrder0 = nestedIds0.ToArray();
				}
			}

			// 6. Replace GetResultEnumerable with UNION ALL-based iterator.
			var harvesterIdx0      = harvesterStartIndex;
			var branchCount0       = branches.Length;
			var parentSetId0       = info.ParentSetId;
			var synthesizeParent0  = info.SynthesizeParent;

			// Override GetResultEnumerable (no SetRunQuery: CteUnion uses path-based reconstruction,
			// not column indices, so the standard mapper is never needed)
			query.GetResultEnumerable = (db, expr, harvesterResults) =>
			{
				// Create HarvesterResults for child branches
				var childResults = CreateCteUnionBuckets<TKey>(branchCount0, nestedSetIds0);

				// Store in the execution context so HarvesterResult.GetList calls work
				if (harvesterResults != null && harvesterIdx0 < harvesterResults.Results.Length)
					harvesterResults.SetResult(harvesterIdx0, childResults);

				// Execute the UNION ALL query and buffer all rows
				var carriers = unionQuery.GetResultEnumerable(db, expr, harvesterResults).ToList();

				if (nestedProcessingOrder0 != null)
				{
					// Multi-pass: nested branches (deepest first), then non-nested
					RunNestedCteUnionPasses<TKey, TCarrier>(carriers, childResults, setIdExtractor, keyExtractor, detailExtractors, nestedProcessingOrder0, harvesterResults);

					foreach (var carrier in carriers)
					{
						AddNonNestedCarrier<TKey, TCarrier>(carrier, childResults, setIdExtractor, keyExtractor, detailExtractors, branchCount0, nestedSetIds0, harvesterResults);
					}
				}
				else
				{
					// Single pass: no nested branches
					foreach (var carrier in carriers)
					{
						AddNonNestedCarrier<TKey, TCarrier>(carrier, childResults, setIdExtractor, keyExtractor, detailExtractors, branchCount0, nestedSetIds0, harvesterResults);
					}
				}

				// Yield parent rows reconstructed with HarvesterResults. When the parent contributes
				// no scalar columns, no parent branch is in the UNION ALL — the iterator yields a
				// single synthetic row from default(TCarrier).
				return new CteUnionResultEnumerable<T, TCarrier>(
					carriers, setIdExtractor, parentSetId0, synthesizeParent0,
					expr, parentMapper, harvesterResults!);
			};

			// Apply element-selection semantics from the calling sequence context.
			// For First/Single/etc. this installs cardinality-aware delegates that wrap
			// the union-iterating GetResultEnumerable above; for collection queries
			// (.ToList() etc.) it's a no-op.
			sequence.SetElementSelection(query);
		}

		sealed class CteUnionResultEnumerable<T, TCarrier> : IResultEnumerable<T>
		{
			readonly List<TCarrier>                                                                _carriers;
			readonly Func<TCarrier, int>                                                           _getSetId;
			readonly int                                                                           _parentSetId;
			readonly bool                                                                          _synthesizeParent;
			readonly IQueryExpressions                                                             _expr;
			readonly Func<IQueryExpressions, object?[]?, TCarrier, SqlCommandExecutionContext?, T> _parentMapper;
			readonly SqlCommandExecutionContext?                                                   _harvesterResults;

			public CteUnionResultEnumerable(
				List<TCarrier>                                                                carriers,
				Func<TCarrier, int>                                                           getSetId,
				int                                                                           parentSetId,
				bool                                                                          synthesizeParent,
				IQueryExpressions                                                             expr,
				Func<IQueryExpressions, object?[]?, TCarrier, SqlCommandExecutionContext?, T> parentMapper,
				SqlCommandExecutionContext?                                                   harvesterResults)
			{
				_carriers         = carriers;
				_getSetId         = getSetId;
				_parentSetId      = parentSetId;
				_synthesizeParent = synthesizeParent;
				_expr             = expr;
				_parentMapper     = parentMapper;
				_harvesterResults = harvesterResults;
			}

			public IEnumerator<T> GetEnumerator()
			{
				if (_synthesizeParent)
				{
					// No parent branch contributes carriers. The constructed-root projection has
					// no SQL-driven scalars, so parentMapper is invoked once with default(TCarrier);
					// the only substitutions are HarvesterResult lookups.
					yield return _parentMapper(_expr, _harvesterResults?.Parameters, default!, _harvesterResults);
					yield break;
				}

				foreach (var carrier in _carriers)
				{
					if (_getSetId(carrier) == _parentSetId)
						yield return _parentMapper(_expr, _harvesterResults?.Parameters, carrier, _harvesterResults);
				}
			}

			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();

			public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
			{
				return new AsyncEnumeratorWrapper<T>(GetEnumerator(), cancellationToken);
			}
		}

		sealed class AsyncEnumeratorWrapper<T> : IAsyncEnumerator<T>
		{
			readonly IEnumerator<T>    _inner;
			readonly CancellationToken _ct;

			public AsyncEnumeratorWrapper(IEnumerator<T> inner, CancellationToken ct)
			{
				_inner = inner;
				_ct    = ct;
			}

			public T Current => _inner.Current;

			public ValueTask<bool> MoveNextAsync()
			{
				_ct.ThrowIfCancellationRequested();
				return new ValueTask<bool>(_inner.MoveNext());
			}

			public ValueTask DisposeAsync()
			{
				_inner.Dispose();
				return default;
			}
		}

		// Fields for Phase 2 (applied in BuildQuery)
		sealed class CteUnionPhase2Info
		{
			public IBuildContext                     CombinedSequence   = null!;
			public Type                              KeyType            = null!;
			public Type                              CarrierType        = null!;
			public Type[]                            CarrierTypes       = null!;
			public CteUnionBranch[]                  Branches           = null!;
			public int[][]                           SlotMaps           = null!;
			public int                               ParentSetId;
			public int[]                             ParentSlotMap      = null!;
			// When the parent contributes no scalars and has no dependencies, no parent branch
			// is built; the iterator yields a single row from default(TCarrier) instead.
			public bool                              SynthesizeParent;
		}

		/// <summary>
		/// Marker expression used in parent branch detail expressions to represent a nested HarvesterResult
		/// lookup. Resolved during detail extractor compilation by replacing with the actual childResults
		/// array access.
		/// </summary>
		sealed class NestedHarvesterLookupExpression : Expression
		{
			public int  NestedSetId         { get; }
			public Type HarvesterResultType { get; }

			public NestedHarvesterLookupExpression(int nestedSetId, Type harvesterResultType)
			{
				NestedSetId         = nestedSetId;
				HarvesterResultType = harvesterResultType;
			}

			public override ExpressionType NodeType  => ExpressionType.Extension;
			public override Type           Type      => HarvesterResultType;
			public override bool           CanReduce => false;

			protected override Expression VisitChildren(ExpressionVisitor visitor) => this;
		}

		/// <summary>Placeholder harvester that reserves a slot. Phase 2 fills it at runtime.</summary>
		sealed class CteUnionPlaceholderHarvester : Harvester
		{
			public override bool IsInlined => true;

			public override object Execute(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context)
				=> Array.Empty<object?>();

			public override Task<object> ExecuteAsync(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context, CancellationToken cancellationToken)
				=> Task.FromResult<object>(Array.Empty<object?>());

			public override void GetUsedParametersAndValues(ICollection<SqlParameter> parameters, ICollection<SqlValue> values) { }
		}

		/// <summary>Pass 1 branch metadata collected before root CTE creation.</summary>
		sealed class BranchInfo
		{
			public SqlEagerLoadExpression              EagerLoad          = null!;
			public Expression                          ExpandedSequence   = null!;
			public Type                                DetailType         = null!;
			public Expression[]                        MainKeys           = null!;
			public Expression                          MainKeyExpression  = null!;
		}

		/// <summary>Pass 2 branch with pre-built CTE and virtual fields.</summary>
		sealed class CteUnionBranch
		{
			public SqlEagerLoadExpression              EagerLoad          = null!;
			public Expression                          BuiltDetailExpr    = null!;
			public IBuildContext                        DetailContext      = null!;
			public Type                                DetailType         = null!;
			public Type                                KeyType            = null!;
			public Expression[]                        MainKeys           = null!;
			public int[]?                              MainKeyPlaceholderIndices; // indices into parent Placeholders
			public List<SqlPlaceholderExpression>       Placeholders       = null!;
			public List<MemberExpression>              PlaceholderVFs     = null!;
			public Expression?                         BranchCteExpr;
			public Type?                               BranchCteType;
			public FieldInfo?                          BranchEnvKeyField;
			public MemberExpression?                   RnVirtualField;
			public bool                                IsNested;
			public List<NestedEagerLoadInfo>?          NestedEagerLoads;
		}

		sealed class NestedEagerLoadInfo
		{
			public SqlEagerLoadExpression EagerLoad    = null!;
			public int                    NestedBranchIndex;
		}

		// Creates the per-branch HarvesterResult bucket array for a CteUnion result set: nested branches
		// use an object-keyed bucket, the rest a TKey-keyed one. Shared by the inline + harvester modes.
		static object?[] CreateCteUnionBuckets<TKey>(int branchCount, HashSet<int>? nestedSetIds)
			where TKey : notnull
		{
			var buckets = new object?[branchCount];
			for (int i = 0; i < branchCount; i++)
			{
				buckets[i] = nestedSetIds != null && nestedSetIds.Contains(i)
					? new HarvesterResult<object, object>(EqualityComparer<object>.Default)
					: new HarvesterResult<TKey, object>();
			}

			return buckets;
		}

		// Multi-pass dispatch: buckets each carrier whose setId is a nested branch, processing nested
		// branches deepest-first so their HarvesterResults are populated before parent detail extractors
		// look them up. Shared by the inline and harvester execution modes.
		static void RunNestedCteUnionPasses<TKey, TCarrier>(
			List<TCarrier>                                        carriers,
			object?[]                                             buckets,
			Func<TCarrier, int>                                   getSetId,
			Func<TCarrier, TKey>                                  getKey,
			Func<TCarrier, SqlCommandExecutionContext?, object>[] detailExtractors,
			int[]                                                 nestedProcessingOrder,
			SqlCommandExecutionContext?                           harvesterResults)
			where TKey : notnull
		{
			foreach (var nestedSetId in nestedProcessingOrder)
			{
				foreach (var carrier in carriers)
				{
					var setId = getSetId(carrier);
					if (setId == nestedSetId)
					{
						var key    = (object)getKey(carrier)!;
						var detail = detailExtractors[setId](carrier, harvesterResults);
						((HarvesterResult<object, object>)buckets[setId]!).Add(key, detail);
					}
				}
			}
		}

		// Dispatches a single carrier into its non-nested branch bucket. Serves both the single-pass
		// loops (nestedSetIds null) and the non-nested sweep of the multi-pass path (nested excluded).
		static void AddNonNestedCarrier<TKey, TCarrier>(
			TCarrier                                              carrier,
			object?[]                                             buckets,
			Func<TCarrier, int>                                   getSetId,
			Func<TCarrier, TKey>                                  getKey,
			Func<TCarrier, SqlCommandExecutionContext?, object>[] detailExtractors,
			int                                                   branchCount,
			HashSet<int>?                                         nestedSetIds,
			SqlCommandExecutionContext?                           harvesterResults)
			where TKey : notnull
		{
			var setId = getSetId(carrier);
			if (setId >= 0 && setId < branchCount && (nestedSetIds == null || !nestedSetIds.Contains(setId)))
			{
				var key    = getKey(carrier);
				var detail = detailExtractors[setId](carrier, harvesterResults);
				((HarvesterResult<TKey, object>)buckets[setId]!).Add(key, detail);
			}
		}

		sealed class CteUnionHarvester<TKey, TCarrier> : Harvester, IStepMaterializer
			where TKey : notnull
		{
			readonly Query<TCarrier>                                       _query;
			readonly Func<TCarrier, int>                                   _getSetId;
			readonly Func<TCarrier, TKey>                                  _getKey;
			readonly Func<TCarrier, SqlCommandExecutionContext?, object>[] _detailExtractors;
			readonly int                                                   _branchCount;
			readonly int[]?                                                _nestedProcessingOrder; // nested setIds in reverse depth order (deepest first)
			readonly int                                                   _harvesterIndex;

			public CteUnionHarvester(
				Query<TCarrier>                                       query,
				Func<TCarrier, int>                                   getSetId,
				Func<TCarrier, TKey>                                  getKey,
				Func<TCarrier, SqlCommandExecutionContext?, object>[] detailExtractors,
				int                                                   branchCount,
				int[]?                                                nestedProcessingOrder,
				int                                                   harvesterIndex)
			{
				_query                  = query;
				_getSetId               = getSetId;
				_getKey                 = getKey;
				_detailExtractors       = detailExtractors;
				_branchCount            = branchCount;
				_nestedProcessingOrder  = nestedProcessingOrder;
				_harvesterIndex         = harvesterIndex;
			}

			// Self-executing path (a non-combinable UNION-ALL harvester: separate round-trip). Same bucketing as the
			// combined-reader path below; only the carrier source differs.
			public override object Execute(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context)
				=> BuildResult(_query.GetResultEnumerable(dataContext, expressions, context), context);

			// IStepMaterializer: the UNION-ALL is a single statement, so it can join the combined command as one Reader step
			// whose result set is bucketed off the shared reader instead of a separate round-trip.
			public bool CanCombine => _query.GetResultFromReader != null;

			public QueryInfo? GetCombinableQueryInfo()
				=> _query.QueryInfo;

			public void AddCombinableParameterValues(SqlParameterValues values, IQueryExpressions expressions, IDataContext dataContext, object?[]? parameters, SqlCommandExecutionContext context)
			{
				QueryRunner.SetParameters(_query, expressions, dataContext, parameters, values, context);
			}

			public object MaterializeFromReader(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context, DbDataReader dataReader)
				=> BuildResult(_query.GetResultFromReader!(dataContext, expressions, context, dataReader), context);

			public Task<object> MaterializeFromReaderAsync(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context, DbDataReader dataReader, CancellationToken cancellationToken)
				=> BuildResultAsync(_query.GetResultFromReader!(dataContext, expressions, context, dataReader), context, cancellationToken);

			// Buckets the carrier stream (setId-routed) into the N-branch HarvesterResults; only the source enumerable differs
			// between the self-executing (GetResultEnumerable) and combined-reader (GetResultFromReader) paths. Results are
			// stored in the context slot early so nested-branch detail extractors can resolve sibling results while bucketing.
			object BuildResult(IEnumerable<TCarrier> carriers, SqlCommandExecutionContext? context)
			{
				var nestedSetIds = _nestedProcessingOrder != null ? new HashSet<int>(_nestedProcessingOrder) : null;

				var results = ExpressionBuilder.CreateCteUnionBuckets<TKey>(_branchCount, nestedSetIds);

				if (context != null)
				{
					// The context is always sized to the harvester count (EagerResultEnumerable / Query.GetEagerEnumerable),
					// so this slot must exist; fail loudly rather than silently dropping the nested-branch results a detail
					// extractor resolves below.
					if (_harvesterIndex >= context.Results.Length)
						throw new InvalidOperationException(
							"CteUnion harvester slot is outside the execution context - nested-branch results would be lost.");

					context.SetResult(_harvesterIndex, results);
				}

				if (_nestedProcessingOrder != null)
				{
					// Multi-pass: buffer all carriers, nested branches (deepest first), then non-nested,
					// so nested HarvesterResults are populated before parent extractors look them up.
					var buffered = carriers.ToList();

					ExpressionBuilder.RunNestedCteUnionPasses<TKey, TCarrier>(buffered, results, _getSetId, _getKey, _detailExtractors, _nestedProcessingOrder, context);

					foreach (var carrier in buffered)
						ExpressionBuilder.AddNonNestedCarrier<TKey, TCarrier>(carrier, results, _getSetId, _getKey, _detailExtractors, _branchCount, nestedSetIds, context);
				}
				else
				{
					// Single pass: stream, no nested branches.
					foreach (var carrier in carriers)
						ExpressionBuilder.AddNonNestedCarrier<TKey, TCarrier>(carrier, results, _getSetId, _getKey, _detailExtractors, _branchCount, nestedSetIds, context);
				}

				return results;
			}

			public override Task<object> ExecuteAsync(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context,
				CancellationToken cancellationToken)
				=> BuildResultAsync(_query.GetResultEnumerable(dataContext, expressions, context), context, cancellationToken);

			// Async sibling of BuildResult.
			async Task<object> BuildResultAsync(IAsyncEnumerable<TCarrier> carriers, SqlCommandExecutionContext? context, CancellationToken cancellationToken)
			{
				var nestedSetIds = _nestedProcessingOrder != null ? new HashSet<int>(_nestedProcessingOrder) : null;

				var results = ExpressionBuilder.CreateCteUnionBuckets<TKey>(_branchCount, nestedSetIds);

				if (context != null)
				{
					// The context is always sized to the harvester count (EagerResultEnumerable / Query.GetEagerEnumerable),
					// so this slot must exist; fail loudly rather than silently dropping the nested-branch results a detail
					// extractor resolves below.
					if (_harvesterIndex >= context.Results.Length)
						throw new InvalidOperationException(
							"CteUnion harvester slot is outside the execution context - nested-branch results would be lost.");

					context.SetResult(_harvesterIndex, results);
				}

				if (_nestedProcessingOrder != null)
				{
					var buffered = new List<TCarrier>();

					await foreach (var carrier in carriers.WithCancellation(cancellationToken).ConfigureAwait(false))
						buffered.Add(carrier);

					ExpressionBuilder.RunNestedCteUnionPasses<TKey, TCarrier>(buffered, results, _getSetId, _getKey, _detailExtractors, _nestedProcessingOrder, context);

					foreach (var carrier in buffered)
						ExpressionBuilder.AddNonNestedCarrier<TKey, TCarrier>(carrier, results, _getSetId, _getKey, _detailExtractors, _branchCount, nestedSetIds, context);
				}
				else
				{
					await foreach (var carrier in carriers.WithCancellation(cancellationToken).ConfigureAwait(false))
						ExpressionBuilder.AddNonNestedCarrier<TKey, TCarrier>(carrier, results, _getSetId, _getKey, _detailExtractors, _branchCount, nestedSetIds, context);
				}

				return results;
			}

			public override void GetUsedParametersAndValues(ICollection<SqlParameter> parameters, ICollection<SqlValue> values)
			{
				QueryHelper.CollectParametersAndValues(_query.QueryInfo.Statement, parameters, values);
			}
		}

	}
}
