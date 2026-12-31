using System;
using System.Collections;
using System.Collections.Generic;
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
using LinqToDB.Metrics;

namespace LinqToDB.Internal.Linq.Builder
{
	partial class ExpressionBuilder
	{
		/// <summary>Marker interface for KeyedQueryKeysHarvester, used during buffer setup.</summary>
		interface IKeyedQueryKeysHarvester
		{
			/// <summary>Extract distinct keys from the buffer and write them into the child harvester's execution-context slot.</summary>
			void SetKeysFromBuffer(SqlCommandExecutionContext context, IList buffer);

			/// <summary>Index of the corresponding KeyedQueryChildHarvester in the harvesters list; also the context slot the keys are written to.</summary>
			int ChildHarvesterIndex { get; set; }
		}

		/// <summary>
		/// KeyedQuery strategy: joins child records to a local key collection (VALUES table)
		/// instead of re-querying the parent table. Keys are provided at runtime through the shared
		/// execution context, written by a key-extraction harvester and read by the child's VALUES parameter.
		/// Inner eager loads within the child query fall back to Default strategy.
		/// </summary>
		/// <param name="projection">The parent's projection, which holds <paramref name="eagerLoad"/>.</param>
		Expression? ProcessEagerLoadingKeyedQuery(
			IBuildContext          buildContext,
			SqlEagerLoadExpression eagerLoad,
			Expression             projection,
			ParameterExpression    queryParameter,
			List<Harvester>        harvesters,
			Expression[]           previousKeys,
			EagerLoadState         state)
		{
			var cloningContext = new CloningContext();

			var itemType = eagerLoad.Type.GetItemType();

			if (itemType == null)
				throw new InvalidOperationException("Could not retrieve itemType for EagerLoading.");

			var dependencies = new HashSet<Expression>(ExpressionEqualityComparer.Instance);

			var sequenceExpression = eagerLoad.SequenceExpression;
			sequenceExpression     = ExpandContexts(buildContext, sequenceExpression);

			CollectDependencies(buildContext, sequenceExpression, dependencies);

			// For LoadWith associations, parent FK references live in eagerLoad.Predicate,
			// not in the sequence expression. Collect from both.
			if (eagerLoad.Predicate != null)
				CollectDependencies(buildContext, eagerLoad.Predicate, dependencies);

			// KeyedQuery requires all parent dependencies to appear exclusively inside simple
			// binary comparisons (==, >, >=, <, <=, !=) in the child's filter predicates.
			// Complex patterns (Contains/Any subqueries on parent collections, parent refs
			// in projections only) cannot be represented as VALUES keys.
			// Return null to trigger whole-strategy fallback to Default.
			if (dependencies.Count > 0 &&
				!HasOnlySimpleFilterDependencies(buildContext, sequenceExpression, eagerLoad.Predicate, dependencies, previousKeys))
			{
				state.FallbackReason = EagerLoadFallbackReason.ComplexParentReference;
				return null;
			}

			foreach (var dependency in dependencies)
			{
				if (IsNullKeyConverted(buildContext, dependency, eagerLoad, projection))
				{
					state.FallbackReason = EagerLoadFallbackReason.ConvertedNullKey;
					return null;
				}
			}

			var clonedParentContext = cloningContext.CloneContext(buildContext);
			clonedParentContext     = new EagerContext(new SubQueryContext(clonedParentContext), buildContext.ElementType);

			var correctedSequence  = cloningContext.CloneExpression(sequenceExpression);
			var correctedPredicate = cloningContext.CloneExpression(eagerLoad.Predicate);

			dependencies.AddRange(previousKeys);

			var mainKeys   = new Expression[dependencies.Count];
			var detailKeys = new Expression[dependencies.Count];
			var keyParts   = new EnumerableContext.ParentKeyPart[dependencies.Count];

			int i = 0;
			foreach (var dependency in dependencies)
			{
				// The database gets NULL for a key whose row can be absent, and so decides which children such a parent has.
				mainKeys[i]   = CanKeyBeAbsent(buildContext, dependency, eagerLoad, projection)
					? Expression.Convert(dependency, dependency.Type.MakeNullable())
					: dependency;
				detailKeys[i] = cloningContext.CloneExpression(dependency);
				keyParts[i]   = GetParentKeyPart(buildContext, dependency);
				++i;
			}

			Expression resultExpression;

			var mainType   = clonedParentContext.ElementType;
			var detailType = TypeHelper.GetEnumerableElementType(eagerLoad.Type);

			// The child is a query of its own, and a CteUnion batch nested in it numbers the child rows by the current
			// ordering. The parent's ordering must not be there: the child has none of its tables.
			using var orderByIsolation = IsolateOrderBy();

			if (dependencies.Count == 0)
			{
				// No dependencies — identical to Default for the detached case
				var detailSequence = BuildSequence(new BuildInfo((IBuildContext?)null, correctedSequence, new SelectQuery()));

				var parameters = new object[] { detailSequence, queryParameter, harvesters };

				resultExpression = _buildHarvesterQueryDetachedMethodInfo
					.MakeGenericMethod(detailType)
					.InvokeExt<Expression>(this, parameters);
			}
			else
			{
				if (correctedPredicate != null)
				{
					var predicateExpr = BuildSqlExpression(clonedParentContext, correctedPredicate);

					if (predicateExpr is not SqlPlaceholderExpression { Sql: ISqlPredicate predicateSql })
					{
						throw SqlErrorExpression.EnsureError(predicateExpr, correctedPredicate.Type).CreateException();
					}

					clonedParentContext.SelectQuery.Where.EnsureConjunction().Add(predicateSql);

					// Also apply the predicate to the child/detail query.
					// For Concat/Union, each branch may have a discriminator predicate
					// (e.g., different association conditions per branch) that must filter
					// the child results to match only the correct branch.
					var childElementType = TypeHelper.GetEnumerableElementType(correctedSequence.Type)
						?? correctedSequence.Type;
					var childParam = Expression.Parameter(childElementType, "p_pred");
					var predicateLambda = Expression.Lambda(
						correctedPredicate.Transform(
							(clonedParentContext.ElementType, childParam),
							static (ctx, e) => e is ContextRefExpression cre && cre.BuildContext.ElementType == ctx.ElementType
								? ctx.childParam
								: e),
						childParam);

					if (typeof(IQueryable).IsAssignableFrom(correctedSequence.Type))
					{
						correctedSequence = Expression.Call(
							Methods.Queryable.Where.MakeGenericMethod(childElementType),
							correctedSequence, Expression.Quote(predicateLambda));
					}
					else
					{
						correctedSequence = Expression.Call(
							Methods.Enumerable.Where.MakeGenericMethod(childElementType),
							correctedSequence, predicateLambda);
					}
				}

				var orderByToApply = CollectOrderBy(correctedSequence);

				// For single-key associations, use the bare type instead of ValueTuple<T> wrapping.
				// This avoids ITuple.Length appearing as a spurious column in VALUES tables.
				Expression mainKeyExpression;
				Expression detailKeyExpression;

				if (mainKeys.Length == 1)
				{
					mainKeyExpression   = mainKeys[0];
					detailKeyExpression = detailKeys[0];
				}
				else
				{
					mainKeyExpression   = GenerateKeyExpression(mainKeys, 0);
					detailKeyExpression = GenerateKeyExpression(detailKeys, 0);
				}

				var keyType          = mainKeyExpression.Type;
				var keyDetailType    = typeof(KeyDetailEnvelope<,>).MakeGenericType(keyType, detailType);
				var keyParameter     = Expression.Parameter(keyType, "k");
				var detailParameter  = Expression.Parameter(detailType, "d");

				// Reserve a dedicated execution-context slot for this keyed load's parent keys. The slot index is
				// baked as a scalar int constant into the keys accessor (below), which keeps sibling keyed children
				// as distinct cached queries — a reference-typed box would be parameterized out of the query-cache
				// key and collapse them. The slot is separate from the keys/child harvester slots, so buffer mode
				// (which repurposes the keys harvester slot) cannot clobber the keys.
				var keysDataIndex = harvesters.Count;
				harvesters.Add(new KeysDataSlotHarvester(keysDataIndex));
				_keyedQueryKeys[keysDataIndex] = keyParts;

				// Source: local key collection read from that dedicated slot (written by the keys step).
				var sourceExpr = _buildKeyedQueryKeysSourceMethodInfo
					.MakeGenericMethod(keyType)
					.InvokeExt<Expression>(null, new object[] { keysDataIndex });

				Expression? containsSequence = null;

				// Determine if we can use Contains optimization (single key with FK found as MemberExpression).
				// Also require that every reference to the detail key inside the child sequence appears as an
				// operand of an Equal binary — otherwise the Contains transform (which only rewrites Equal)
				// would leave a non-equality reference unresolved in the rewritten child query.
				// A chain Take/Skip is per parent; the Contains rewrite flattens all parents into one
				// result set, so the limit has to stay on the SelectMany + VALUES JOIN path (#5936).
				var canUseContains = false;
				Expression? childFkExpr = null;
				if (mainKeys.Length == 1 && !HasChainLimit(correctedSequence) && HasTerminalSelect(correctedSequence))
				{
					childFkExpr = FindChildFkExpression(correctedSequence, detailKeys[0]);

					if (childFkExpr is MemberExpression fkMember &&
						HasOnlyEqualityKeyReferences(correctedSequence, detailKeys[0]) &&
						CountKeyReferences(correctedSequence, detailKeys[0]) == 1)
					{
						canUseContains = true;
					}
				}

				if (canUseContains)
				{
					// --- Single key: use Contains → WHERE FK IN (...) ---
					// Replace the equality (childFK == parentKey) with keys.Contains(childFK),
					// then project to KeyDetailEnvelope using the child FK as the grouping key.
					var containsMethod = Methods.Enumerable.Contains.MakeGenericMethod(keyType);

					if (childFkExpr!.Type != keyType)
						childFkExpr = Expression.Convert(childFkExpr, keyType);

					// Replace the equality with Contains
					var capturedFk = childFkExpr;
					var modifiedSequence = correctedSequence.Transform(
						(detailKey: detailKeys[0], containsMethod, sourceExpr, capturedFk),
						static (ctx, e) =>
						{
							if (e is BinaryExpression { NodeType: ExpressionType.Equal } binary)
							{
								if (ExpressionEqualityComparer.Instance.Equals(binary.Right, ctx.detailKey))
									return Expression.Call(ctx.containsMethod, ctx.sourceExpr, ctx.capturedFk);

								if (ExpressionEqualityComparer.Instance.Equals(binary.Left, ctx.detailKey))
									return Expression.Call(ctx.containsMethod, ctx.sourceExpr, ctx.capturedFk);
							}

							return e;
						});

					// The key is carried as an SQL column from the query the filter is applied to;
					// see BuildKeyColumnDetailSequence. Built below, after the key extraction query.
					containsSequence = modifiedSequence;
				}

				Expression BuildCorrelatedChild()
				{
					// --- Composite key, inaccessible FK or a chain the key column cannot be carried through: SelectMany + VALUES JOIN ---
					var correctedSequenceWithLocalKey = ReplaceDetailKeysWithParameter(
						correctedSequence, detailKeys, keyParameter);

					// A key with 8+ members is a ValueTuple whose 8th slot (Rest) is itself a nested
					// ValueTuple. Projecting the whole key element back through entity construction would
					// read that nested Rest as a single column and truncate the carried grouping key to its
					// first 7 members. Instead carry the key as an explicit tuple rebuilt from its leaf
					// accessors (the same New-based shape used for the VALUES keys), so every leaf is carried
					// as its own scalar column and the client reconstructs the full nested key by index.
					// A member with a converted column is not a column of the tuple either, so it would be left out.
					var carriedKey = (Expression)keyParameter;
					if (mainKeys.Length >= ValueTupleTypes.Length || mainKeys.Length > 1 && Array.Exists(keyParts, part => part.ConvertedColumn != null))
					{
						var keyLeaves = new Expression[mainKeys.Length];
						for (var li = 0; li < mainKeys.Length; li++)
							keyLeaves[li] = AccessValueTupleField(keyParameter, li);

						carriedKey = GenerateKeyExpression(keyLeaves, 0);
					}

					var keyDetailExpression = Expression.New(
						keyDetailType.GetConstructorEx([keyType, detailType])!,
						carriedKey,
						detailParameter);
					var selector = Expression.Lambda(keyDetailExpression, keyParameter, detailParameter);

					var detailSelector = _buildSelectManyDetailSelectorInfo
						.MakeGenericMethod(keyType, detailType)
						.InvokeExt<LambdaExpression>(null, new object[] { correctedSequenceWithLocalKey, keyParameter });

					Expression sourceQuery = Expression.Call(
						Methods.Queryable.AsQueryable.MakeGenericMethod(keyType),
						sourceExpr);

					return Expression.Call(
						Methods.Queryable.SelectManyProjection.MakeGenericMethod(keyType, detailType, keyDetailType),
						sourceQuery, Expression.Quote(detailSelector), Expression.Quote(selector));
				}

				// --- Build key extraction query using a SEPARATE clone (Default-style) ---
				// Key extraction uses standard SQL tables (not VALUES) so it works at any nesting depth.
				// We create a fresh CloningContext for key extraction to avoid the outer VALUES table.
				var keyCloningContext      = new CloningContext();
				var keyClonedParent        = keyCloningContext.CloneContext(buildContext);
				keyClonedParent            = new EagerContext(new SubQueryContext(keyClonedParent), buildContext.ElementType);

				if (eagerLoad.Predicate != null)
				{
					// Apply the same predicate to the key extraction context
					var keyPredicateExpr = BuildSqlExpression(keyClonedParent, keyCloningContext.CloneExpression(eagerLoad.Predicate)!);

					if (keyPredicateExpr is SqlPlaceholderExpression { Sql: ISqlPredicate keyPredicateSql })
						keyClonedParent.SelectQuery.Where.EnsureConjunction().Add(keyPredicateSql);
				}

				var keyClonedParentRef = new ContextRefExpression(
					typeof(IQueryable<>).MakeGenericType(keyClonedParent.ElementType), keyClonedParent);

				var keyDetailKeys = new Expression[dependencies.Count];
				{
					int ki = 0;
					foreach (var dep in dependencies)
					{
						keyDetailKeys[ki] = keyCloningContext.CloneExpression(dep);
						if (keyDetailKeys[ki].Type != mainKeys[ki].Type)
							keyDetailKeys[ki] = Expression.Convert(keyDetailKeys[ki], mainKeys[ki].Type);
						++ki;
					}
				}

				var keyDetailKeyExpression = keyDetailKeys.Length == 1
					? keyDetailKeys[0]
					: GenerateKeyExpression(keyDetailKeys, 0);

				Expression keyExtractionQuery = keyClonedParentRef;
				if (!typeof(IQueryable<>).IsSameOrParentOf(keyExtractionQuery.Type))
					keyExtractionQuery = Expression.Call(Methods.Queryable.AsQueryable.MakeGenericMethod(mainType), keyExtractionQuery);

				var mainParameter = Expression.Parameter(mainType, "m");
				var keySelector   = Expression.Lambda(keyDetailKeyExpression, mainParameter);

				keyExtractionQuery = Expression.Call(
					Methods.Queryable.Select.MakeGenericMethod(mainType, keyType),
					keyExtractionQuery,
					Expression.Quote(keySelector));

				keyExtractionQuery = Expression.Call(Methods.LinqToDB.SelectDistinct.MakeGenericMethod(keyType), keyExtractionQuery);

				var saveVisitor = _buildVisitor;

				// Build key extraction sequence using its own cloning context
				var keyVisitor = _buildVisitor.Clone(keyCloningContext);
				_buildVisitor = keyVisitor;
				keyCloningContext.UpdateContextParents();

				var keyExtractionSequence = BuildSequence(new BuildInfo((IBuildContext?)null, keyExtractionQuery,
					keyClonedParentRef.BuildContext.SelectQuery));

				// Restore visitor before building child query — the child query uses
				// its own local keys (VALUES) and doesn't reference the outer context.
				_buildVisitor = saveVisitor;

				IBuildContext? detailSequence = null;
				var            skipNullKeys   = false;

				if (containsSequence != null)
				{
					var tagLines   = Tag?.Lines.Count ?? 0;
					var extensions = SqlQueryExtensions?.Count ?? 0;

					detailSequence = BuildKeyColumnDetailSequence(containsSequence, sourceExpr, childFkExpr!, keyType, detailType, keyDetailType, out var canFkBeNull);

					// The NULL key of an absent row matches the children whose foreign key is NULL, and here there are none.
					skipNullKeys = detailSequence != null && keyType != detailKeyExpression.Type && !canFkBeNull;

					if (detailSequence == null)
					{
						// The refused build has recorded the chain's query tags and hints; the correlated build records them again.
						if (Tag != null && Tag.Lines.Count > tagLines)
							Tag.Lines.RemoveRange(tagLines, Tag.Lines.Count - tagLines);

						if (SqlQueryExtensions != null && SqlQueryExtensions.Count > extensions)
							SqlQueryExtensions.RemoveRange(extensions, SqlQueryExtensions.Count - extensions);
					}
				}

				detailSequence ??= BuildSequence(new BuildInfo((IBuildContext?)null, BuildCorrelatedChild(),
					new SelectQuery()));

				var parameters = new object?[] { detailSequence, mainKeyExpression, queryParameter, harvesters, orderByToApply, detailKeys, keysDataIndex, skipNullKeys, keyExtractionSequence, state };

				resultExpression = _buildKeyedQueryHarvesterAttachedMethodInfo
					.MakeGenericMethod(keyType, detailType)
					.InvokeExt<Expression>(this, parameters);
			}

			if (resultExpression is SqlErrorExpression errorExpression)
				return errorExpression.WithType(eagerLoad.Type);

			resultExpression = SqlAdjustTypeExpression.AdjustType(resultExpression, eagerLoad.Type, MappingSchema);
			return resultExpression;
		}

		/// <summary>
		/// Checks that all parent dependencies appear exclusively inside simple binary comparison
		/// expressions (<c>==</c>, <c>></c>, <c>>=</c>, <c>&lt;</c>, <c>&lt;=</c>, <c>!=</c>)
		/// within the child's filter predicates (Where lambdas and association predicate).
		/// <para>
		/// Returns <see langword="false"/> (= fall back to Default) when:
		/// <list type="bullet">
		/// <item>A dependency appears only in a projection, not in a filter.</item>
		/// <item>A dependency appears in a complex filter expression (e.g., <c>.Contains()</c>,
		///   <c>.Any()</c>, subqueries referencing parent navigation collections).</item>
		/// <item>A dependency is compared under a conversion, and not every dependency is a column
		///   (see <see cref="IsKeyColumn"/>).</item>
		/// </list>
		/// </para>
		/// </summary>
		bool HasOnlySimpleFilterDependencies(
			IBuildContext       context,
			Expression          sequenceExpression,
			Expression?         predicate,
			HashSet<Expression> allDependencies,
			Expression[]        previousKeys)
		{
			var foundInSimpleBinary = new HashSet<Expression>(ExpressionEqualityComparer.Instance);
			var foundConverted      = new HashSet<Expression>(ExpressionEqualityComparer.Instance);
			foundInSimpleBinary.AddRange(previousKeys); // previousKeys are always acceptable

			// Check association predicate
			if (predicate != null)
				CollectSimpleBinaryDependencies(context, predicate, allDependencies, foundInSimpleBinary, foundConverted);

			// Walk Where lambdas in the method call chain
			var current = sequenceExpression;
			while (true)
			{
				if (current is MethodCallExpression mce)
				{
					if (!mce.IsQueryable)
						break;

					if (mce.Method.Name is nameof(Enumerable.Where) && mce.Arguments.Count >= 2)
					{
						var whereLambda = mce.Arguments[1].UnwrapLambda();
						if (whereLambda != null)
							CollectSimpleBinaryDependencies(context, whereLambda.Body, allDependencies, foundInSimpleBinary, foundConverted);
					}

					current = mce.Arguments[0];
				}
				else if (current is SqlAdjustTypeExpression adjustType)
				{
					current = adjustType.Expression;
				}
				else
				{
					break;
				}
			}

			// Every dependency must have been found in a simple binary comparison
			if (allDependencies.All(foundInSimpleBinary.Contains))
				return true;

			// Over a nullable foreign key the comparison converts the parent key, (int?)parent.Id == child.ParentId. That is
			// accepted only when every key is a column: other converted keys keep falling back to Default. So does native
			// Access, which the flag marks: it also rejects the FROM-less SELECT the keys are sent in.
			return !DataContext.SqlProviderFlags.IsFromRequiredForSubQueryColumn
				&& allDependencies.All(d => (foundInSimpleBinary.Contains(d) || foundConverted.Contains(d)) && IsKeyColumn(context, d));
		}

		/// <summary>
		/// Returns <see langword="true"/> when <paramref name="key"/> reads a column of a parent table.
		/// </summary>
		bool IsKeyColumn(IBuildContext context, Expression key)
		{
			return BuildSqlExpression(context, key, BuildPurpose.Sql, BuildFlags.ForKeys) is SqlPlaceholderExpression placeholder
				&& UnwrapColumn(placeholder.Sql) is SqlField;
		}

		/// <summary>
		/// Returns <see langword="true"/> when <paramref name="key"/> can be NULL in a parent row although its type has no value
		/// for that, usually because the key belongs to an optional row that is absent.
		/// A collection that is read only when that row is there, like one loaded into its entity, does not count: its key is
		/// not reported as nullable, which would make the join over a nullable foreign key slower.
		/// </summary>
		bool CanKeyBeAbsent(IBuildContext context, Expression key, SqlEagerLoadExpression eagerLoad, Expression projection)
		{
			if (!key.Type.IsValueType || MappingSchema.GetCanBeNull(key.Type))
				return false;

			if (BuildSqlExpression(context, key, BuildPurpose.Sql, BuildFlags.ForKeys) is not SqlPlaceholderExpression placeholder)
				return false;

			if (!placeholder.Sql.CanBeNullable(NullabilityContext.GetContext(placeholder.SelectQuery ?? context.SelectQuery)))
				return false;

			return UnwrapColumn(placeholder.Sql) is not SqlField { CanBeNull: false, Table: { } table } || !IsReadOnlyWithRow(table, eagerLoad, projection);
		}

		/// <summary>
		/// Returns <see langword="true"/> when <paramref name="projection"/> reads the collection only where the row of
		/// <paramref name="table"/> is there.
		/// </summary>
		static bool IsReadOnlyWithRow(ISqlTableSource table, SqlEagerLoadExpression eagerLoad, Expression projection)
		{
			var presentColumns = new PresentColumnsCollector().Collect(projection, eagerLoad.SequenceExpression);

			return presentColumns.Exists(sql => UnwrapColumn(sql) is SqlField present && ReferenceEquals(present.Table, table));
		}

		/// <summary>
		/// Returns <see langword="true"/> when the row of <paramref name="key"/> can be absent and the converter of its column
		/// has another stored value for NULL. The key is read converted, so that of an absent row is the same as the key of a
		/// row that has the value.
		/// </summary>
		bool IsNullKeyConverted(IBuildContext context, Expression key, SqlEagerLoadExpression eagerLoad, Expression projection)
		{
			if (BuildSqlExpression(context, key, BuildPurpose.Sql, BuildFlags.ForKeys) is not SqlPlaceholderExpression placeholder
				|| QueryHelper.GetValueConverter(placeholder.Sql) is not { HandlesNulls: true } converter)
			{
				return false;
			}

			var nullability = NullabilityContext.GetContext(placeholder.SelectQuery ?? context.SelectQuery);

			var canRowBeAbsent = UnwrapColumn(placeholder.Sql) is SqlField { IsNullOfAbsentRow: false, Table: { } table }
				? nullability.CanBeNullSource(table) != false && !IsReadOnlyWithRow(table, eagerLoad, projection)
				: placeholder.Sql.CanBeNullable(nullability);

			if (!canRowBeAbsent)
				return false;

			var providerType = converter.FromProviderExpression.Parameters[0].Type;
			var nullValue    = Expression.Constant(MappingSchema.GetDefaultValue(providerType), providerType);
			var modelValue   = InternalExtensions.ApplyLambdaToExpression(converter.FromProviderExpression, nullValue);

			return InternalExtensions.ApplyLambdaToExpression(converter.ToProviderExpression, modelValue).EvaluateExpression() != null;
		}

		/// <summary>
		/// Describes the column <paramref name="key"/> reads, for the table the keys are sent in.
		/// Whether the column can be NULL in a row that is there matters because the Default strategy builds the child filter
		/// from that alone: <c>fk &lt;&gt; key</c> gets no <c>OR key IS NULL</c> for a key that is NULL only because its row
		/// is absent.
		/// </summary>
		EnumerableContext.ParentKeyPart GetParentKeyPart(IBuildContext context, Expression key)
		{
			if (BuildSqlExpression(context, key, BuildPurpose.Sql, BuildFlags.ForKeys) is not SqlPlaceholderExpression placeholder)
				return default;

			var column = QueryHelper.GetColumnDescriptor(placeholder.Sql);

			return new(
				!placeholder.Sql.CanBeNullable(NullabilityContext.NonQuery),
				column?.ValueConverter != null || !MappingSchema.IsScalarType(key.Type) ? column : null);
		}

		/// <summary>
		/// Collects the columns that are known to be not NULL wherever a projection reads an eager-loaded collection:
		/// <c>parent == null ? null : new Parent { Children = collection }</c>.
		/// </summary>
		sealed class PresentColumnsCollector : ExpressionVisitorBase
		{
			readonly List<ISqlExpression> _present = new();

			Expression            _sequence = default!;
			List<ISqlExpression>? _result;

			public List<ISqlExpression> Collect(Expression projection, Expression sequenceExpression)
			{
				_sequence = sequenceExpression;

				Visit(projection);

				return _result ?? [];
			}

			internal override Expression VisitSqlEagerLoadExpression(SqlEagerLoadExpression node)
			{
				if (ExpressionEqualityComparer.Instance.Equals(node.SequenceExpression, _sequence))
				{
					// The collection can be read in several places, a column has to be there in all of them.
					if (_result == null)
						_result = [.. _present];
					else
						_result.RemoveAll(sql => !_present.Contains(sql));
				}

				return node;
			}

			protected override Expression VisitConditional(ConditionalExpression node)
			{
				Visit(node.Test);

				var count = _present.Count;

				AddPresent(node.Test, true);
				Visit(node.IfTrue);
				_present.RemoveRange(count, _present.Count - count);

				AddPresent(node.Test, false);
				Visit(node.IfFalse);
				_present.RemoveRange(count, _present.Count - count);

				return node;
			}

			void AddPresent(Expression test, bool isTrue)
			{
				switch (test)
				{
					case BinaryExpression { NodeType: ExpressionType.AndAlso } both when isTrue:
						AddPresent(both.Left, isTrue);
						AddPresent(both.Right, isTrue);
						break;

					case BinaryExpression { NodeType: ExpressionType.OrElse } neither when !isTrue:
						AddPresent(neither.Left, isTrue);
						AddPresent(neither.Right, isTrue);
						break;

					case UnaryExpression { NodeType: ExpressionType.Not } negation:
						AddPresent(negation.Operand, !isTrue);
						break;

					case MarkerExpression marker:
						AddPresent(marker.InnerExpression, isTrue);
						break;

					case BinaryExpression { NodeType: ExpressionType.Equal or ExpressionType.NotEqual } comparison
						when isTrue == (comparison.NodeType == ExpressionType.NotEqual):
					{
						var tested = comparison.Right.IsNullValue ? comparison.Left : comparison.Left.IsNullValue ? comparison.Right : null;

						if (tested?.UnwrapConvert() is SqlPlaceholderExpression placeholder)
							_present.Add(placeholder.Sql);

						break;
					}

					case SqlReaderIsNullExpression isNull when isTrue == isNull.IsNot:
						_present.Add(isNull.Placeholder.Sql);
						break;
				}
			}
		}

		/// <summary>
		/// Visits the expression and marks dependencies that appear as operands of simple binary
		/// comparison operators (Equal, GreaterThan, etc.). Dependencies found in other contexts
		/// (method calls, subqueries) are NOT marked. An operand that is a converted dependency
		/// is marked in <paramref name="foundConverted"/>.
		/// </summary>
		static void CollectSimpleBinaryDependencies(
			IBuildContext       context,
			Expression          expression,
			HashSet<Expression> allDependencies,
			HashSet<Expression> found,
			HashSet<Expression> foundConverted)
		{
			expression.Visit((allDependencies, found, foundConverted), static (ctx, e) =>
			{
				if (e is BinaryExpression binary &&
					binary.NodeType is ExpressionType.Equal
						or ExpressionType.NotEqual
						or ExpressionType.GreaterThan
						or ExpressionType.GreaterThanOrEqual
						or ExpressionType.LessThan
						or ExpressionType.LessThanOrEqual)
				{
					MarkDependency(ctx.allDependencies, ctx.found, ctx.foundConverted, binary.Left);
					MarkDependency(ctx.allDependencies, ctx.found, ctx.foundConverted, binary.Right);
				}
			});

			static void MarkDependency(HashSet<Expression> allDependencies, HashSet<Expression> found, HashSet<Expression> foundConverted, Expression operand)
			{
				if (allDependencies.Contains(operand))
				{
					found.Add(operand);
					return;
				}

				var unwrapped = operand.UnwrapConvert();
				if (allDependencies.Contains(unwrapped))
					foundConverted.Add(unwrapped);
			}
		}

		/// <summary>
		/// Returns <see langword="true"/> when the chain ends in a <c>Select</c>, with only ordering calls above it.
		/// A chain that returns the child rows as they are keeps the VALUES join: it carries the parent's key, so the
		/// children the database matched by a looser comparison than the CLR one stay with their parent (#6635).
		/// </summary>
		static bool HasTerminalSelect(Expression sequence)
		{
			var current = sequence;

			while (current is MethodCallExpression call)
			{
				if (call.Method.Name is nameof(Enumerable.Select))
					return true;

				if (!call.IsOrderByMethodName)
					break;

				current = call.Arguments[0];
			}

			return false;
		}

		/// <summary>
		/// Returns <see langword="true"/> when the child's outer method chain carries a <c>Take</c> or
		/// <c>Skip</c>. Such a limit is scoped to one parent, so it survives only on the correlated
		/// SelectMany + VALUES JOIN path — the Contains rewrite flattens all parents into one result set.
		/// A limit nested inside a lambda (e.g. <c>children.SelectMany(c =&gt; c.Sub.Take(2))</c>) is already
		/// scoped to its own sequence and is deliberately not matched.
		/// </summary>
		static bool HasChainLimit(Expression sequence)
		{
			var current = sequence.UnwrapConvert();

			while (true)
			{
				if (current is MethodCallExpression mce)
				{
					if (!mce.IsQueryable)
						return false;

					if (mce.Method.Name is nameof(Enumerable.Take) or nameof(Enumerable.Skip))
						return true;

					current = mce.Arguments[0].UnwrapConvert();
				}
				else if (current is SqlAdjustTypeExpression adjustType)
				{
					current = adjustType.Expression.UnwrapConvert();
				}
				else
				{
					return false;
				}
			}
		}

		/// <summary>
		/// Returns <see langword="true"/> when every reference to <paramref name="detailKey"/>
		/// in <paramref name="sequence"/> appears as an operand of an
		/// <see cref="ExpressionType.Equal"/> binary (i.e. each occurrence will be rewritten by
		/// the Contains transform). Returns <see langword="false"/> when at least one reference
		/// appears in a non-equality context (e.g. <c>></c>, <c>>=</c>, method-call argument):
		/// such references would survive the rewrite and leave an unresolved parent-key reference
		/// in the child query, so the caller must fall back to the SelectMany + VALUES JOIN path.
		/// </summary>
		static bool HasOnlyEqualityKeyReferences(Expression sequence, Expression detailKey)
		{
			var unresolved = false;

			sequence.Visit(e =>
			{
				if (unresolved)
					return false;

				// Operands of an Equal binary will be rewritten — no need to descend into them.
				if (e is BinaryExpression { NodeType: ExpressionType.Equal })
					return false;

				if (ExpressionEqualityComparer.Instance.Equals(e, detailKey))
				{
					unresolved = true;
					return false;
				}

				return true;
			});

			return !unresolved;
		}

		/// <summary>
		/// Finds the child FK expression from a pure equality like <c>childFK == parentKey</c>
		/// by matching the parentKey side against <paramref name="detailKey"/>.
		/// Does NOT descend into OrElse/Or nodes — Contains optimization only works when the
		/// equality is the sole/AND-conjunction predicate connecting parent and child.
		/// </summary>
		static Expression? FindChildFkExpression(Expression sequence, Expression detailKey)
		{
			Expression? result = null;

			sequence.Visit(e =>
			{
				if (result != null)
					return false;

				// Do not look for equalities inside OR predicates.
				// With OR, a single Contains cannot correctly group results by parent key.
				if (e is BinaryExpression { NodeType: ExpressionType.OrElse or ExpressionType.Or })
					return false;

				if (e is BinaryExpression { NodeType: ExpressionType.Equal } binary)
				{
					if (ExpressionEqualityComparer.Instance.Equals(binary.Right, detailKey))
					{
						result = binary.Left;
						return false;
					}

					if (ExpressionEqualityComparer.Instance.Equals(binary.Left, detailKey))
					{
						result = binary.Right;
						return false;
					}
				}

				return true;
			});

			return result;
		}

		/// <summary>
		/// Counts the references to <paramref name="detailKey"/> in <paramref name="sequence"/>. The Contains rewrite
		/// replaces every equality with the parent key by the same <c>keys.Contains(childFk)</c>, so it is correct
		/// only when the parent key is referenced exactly once.
		/// </summary>
		static int CountKeyReferences(Expression sequence, Expression detailKey)
		{
			var count = 0;

			sequence.Visit(e =>
			{
				if (ExpressionEqualityComparer.Instance.Equals(e, detailKey))
				{
					count++;
					return false;
				}

				return true;
			});

			return count;
		}

		/// <summary>
		/// Returns <see langword="true"/> when the rewritten <c>keys.Contains(childFk)</c> is a conjunct of
		/// <paramref name="body"/>, connected to the rest of the predicate by <c>&amp;&amp;</c> only.
		/// </summary>
		static bool IsTopLevelKeyConjunct(Expression body, Expression keysSource, Expression childFk)
		{
			if (body is BinaryExpression { NodeType: ExpressionType.AndAlso or ExpressionType.And } and)
				return IsTopLevelKeyConjunct(and.Left, keysSource, childFk) || IsTopLevelKeyConjunct(and.Right, keysSource, childFk);

			return body is MethodCallExpression { Method.Name: nameof(Enumerable.Contains), Arguments.Count: 2 } contains
				&& contains.Arguments[0] == keysSource
				&& contains.Arguments[1] == childFk;
		}

		/// <summary>
		/// Builds the keyed child for the <c>IN</c> path with the key carried as an SQL column.
		/// The chain is built up to the <c>Where</c> that holds <c>keys.Contains(childFk)</c>; the FK is translated
		/// in that query; the rest of the chain is built over it unchanged; and the last step projects
		/// <c>KeyDetailEnvelope(fk, detail)</c>, where the FK column is lifted from the filter's query.
		/// Returns <see langword="null"/> when the filter is not on the chain itself, is not a top-level conjunct,
		/// a call above the filter is not one of <see cref="IsStatelessAboveKeyFilter"/>, or a query between the filter and the result fails <see cref="CanCarryKeyColumn"/>.
		/// </summary>
		IBuildContext? BuildKeyColumnDetailSequence(
			Expression sequence,
			Expression keysSource,
			Expression childFk,
			Type       keyType,
			Type       detailType,
			Type       keyDetailType,
			out bool   canFkBeNull)
		{
			canFkBeNull = true;

			var fkRoot = childFk;

			while (true)
			{
				if (fkRoot is MemberExpression { Expression: { } memberOwner })
					fkRoot = memberOwner;
				else if (fkRoot is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked or ExpressionType.TypeAs } cast)
					fkRoot = cast.Operand;
				else
					break;
			}

			if (fkRoot is not ParameterExpression fkParameter)
				return null;

			// Find the key filter on the chain itself. Operators above it are not classified here: whether the
			// key can be carried past them is decided on the built SQL.
			MethodCallExpression?       filter       = null;
			LambdaExpression?           filterLambda = null;
			List<MethodCallExpression>? scopes       = null;
			string?                     tableAlias   = null;
			var                         current      = sequence;

			while (filter == null)
			{
				if (current is SqlAdjustTypeExpression adjustType)
				{
					current = adjustType.Expression;
				}
				else if (current is UnaryExpression { NodeType: ExpressionType.Convert } convert)
				{
					current = convert.Operand;
				}
				else if (current is MethodCallExpression { Arguments.Count: > 0 } call && call.IsQueryable)
				{
					if (call.Method.Name is nameof(Queryable.Where)
						&& call.Arguments.Count == 2
						&& call.Arguments[1].UnwrapLambda() is { Parameters.Count: 1 } lambda
						&& lambda.Parameters[0] == fkParameter)
					{
						filter       = call;
						filterLambda = lambda;
					}
					else
					{
						// The filter is built apart from the calls above it. A call whose builder keeps state for the
						// sequence below it (a tables-in-scope hint, DisableGuard) would lose it for the filter's tables,
						// and a CTE takes its source as a separate query. Only the calls known to keep none pass.
						if (IsTranslationModifierScope(call))
							(scopes ??= []).Add(call);
						else if (!IsStatelessAboveKeyFilter(call))
							return null;

						if (call.Method.Name is nameof(Queryable.Select))
							tableAlias ??= call.Arguments[1].UnwrapLambda().Parameters[0].Name;

						current = call.Arguments[0];
					}
				}
				else
				{
					return null;
				}
			}

			if (!IsTopLevelKeyConjunct(filterLambda!.Body, keysSource, childFk))
				return null;

			// The filter is built apart from the calls above it, so the ones that scope a translation modifier
			// (an association's modifier, IgnoreFilters, InlineParameters, a load strategy marker) are applied to it again.
			Expression filterExpression = filter;

			if (scopes != null)
			{
				if (!typeof(IQueryable<>).MakeGenericType(fkParameter.Type).IsAssignableFrom(filter.Type))
					return null;

				for (var i = scopes.Count - 1; i >= 0; i--)
				{
					var scope     = scopes[i];
					var arguments = scope.Arguments.ToArray();

					arguments[0]     = filterExpression;
					filterExpression = Expression.Call(
						scope.Method.GetGenericMethodDefinition().MakeGenericMethod(fkParameter.Type),
						arguments);
				}
			}

			// A chain a builder cannot build over the anchored reference takes the correlated path as well.
			var filterSequence = TryBuildSequence(new BuildInfo((IBuildContext?)null, filterExpression, new SelectQuery())).BuildContext;

			if (filterSequence == null)
				return null;

			var rowRef = new ContextRefExpression(fkParameter.Type, filterSequence);

			if (BuildSqlExpression(filterSequence, childFk.Replace(fkParameter, rowRef)) is not SqlPlaceholderExpression keyPlaceholder)
				return null;

			canFkBeNull = keyPlaceholder.Sql.CanBeNullable(NullabilityContext.GetContext(filterSequence.SelectQuery));

			// EagerContext keeps a reference to the built sequence from being expanded to the query below it,
			// which would bypass the filter.
			IBuildContext detailSequence = new EagerContext(filterSequence, filterSequence.ElementType);

			var filterRef = new ContextRefExpression(filter.Type, detailSequence);
			var built     = TryBuildSequence(new BuildInfo((IBuildContext?)null, sequence.Replace(filter, filterRef), filterSequence.SelectQuery)).BuildContext;

			if (built == null)
				return null;

			detailSequence = new EagerContext(built, built.ElementType);

			var detailRef       = new ContextRefExpression(typeof(IQueryable<>).MakeGenericType(detailType), detailSequence);
			// The filter is built first, so its parameter named the table. This replaces that name with the last Select's.
			var detailParameter = Expression.Parameter(detailType, tableAlias);

			Expression key = keyPlaceholder;
			if (key.Type != keyType)
				key = Expression.Convert(key, keyType);

			var envelopeLambda = Expression.Lambda(
				Expression.New(keyDetailType.GetConstructorEx([keyType, detailType])!, key, detailParameter),
				detailParameter);

			var envelopeSelect = Expression.Call(
				Methods.Queryable.Select.MakeGenericMethod(detailType, keyDetailType),
				detailRef,
				Expression.Quote(envelopeLambda));

			var envelopeSequence = TryBuildSequence(new BuildInfo((IBuildContext?)null, envelopeSelect, detailSequence.SelectQuery)).BuildContext;

			if (envelopeSequence == null)
				return null;

			// Translate the whole projection, which lifts the key column and puts every aggregate into its query,
			// and only then check the queries the key travelled through. The check reads the built query, before the
			// optimizer and the provider rewrites run.
			_ = BuildSqlExpression(envelopeSequence, new ContextRefExpression(keyDetailType, envelopeSequence));

			return CanCarryKeyColumn(envelopeSequence.SelectQuery, keyPlaceholder.SelectQuery ?? filterSequence.SelectQuery, UnwrapColumn(keyPlaceholder.Sql))
				? envelopeSequence
				: null;
		}

		/// <summary>
		/// Returns <see langword="true"/> for a call whose builder pushes a translation modifier for the sequence below it.
		/// </summary>
		static bool IsTranslationModifierScope(MethodCallExpression call)
		{
			if (call.Arguments.Count == 0 || !call.Method.IsGenericMethod || call.Method.GetGenericArguments().Length != 1)
				return false;

			if (call.IsSameGenericMethod(Methods.LinqToDB.ApplyModifierInternal))
				return true;

			return call.Method.DeclaringType == typeof(LinqExtensions)
				&& call.Method.Name is nameof(LinqExtensions.IgnoreFilters)
					or nameof(LinqExtensions.InlineParameters)
					or nameof(LinqExtensions.WithUnionLoadStrategy)
					or nameof(LinqExtensions.WithSeparateLoadStrategy)
					or nameof(LinqExtensions.WithKeyedLoadStrategy);
		}

		/// <summary>
		/// Returns <see langword="true"/> for a call whose builder keeps no builder state for the sequence below it,
		/// so the sequence can be built apart from the call.
		/// </summary>
		static bool IsStatelessAboveKeyFilter(MethodCallExpression call)
		{
			// An association's nested collections reach the chain as this internal form of LoadWith.
			if (call.IsSameGenericMethod(Methods.LinqToDB.LoadWithInternal))
				return true;

			// Built by PassThroughBuilder. Matched by identity: LinqExtensions.AsQueryable(source, dataContext) shares the name.
			if (call.IsSameGenericMethod(Methods.Queryable.AsQueryable) || call.IsSameGenericMethod(Methods.Enumerable.AsEnumerable))
				return true;

			var declaringType = call.Method.DeclaringType;

			if (declaringType != typeof(Queryable) && declaringType != typeof(Enumerable) && declaringType != typeof(LinqExtensions))
				return false;

			return call.IsOrderByMethodName
				|| call.Method.Name is nameof(Queryable.Select)
					or nameof(Queryable.Where)
					or nameof(Queryable.Distinct)
					or nameof(Queryable.SelectMany)
					or nameof(Queryable.Join)
					or nameof(Queryable.GroupJoin)
					or nameof(LinqExtensions.InnerJoin)
					or nameof(LinqExtensions.LeftJoin)
					or nameof(LinqExtensions.RightJoin)
					or nameof(LinqExtensions.FullJoin)
					or nameof(LinqExtensions.CrossJoin)
					or nameof(Queryable.DefaultIfEmpty)
					or nameof(Queryable.Cast)
					or nameof(LinqExtensions.LoadWith)
					or nameof(LinqExtensions.ThenLoad)
					or nameof(LinqExtensions.AsSubQuery)
					or nameof(LinqExtensions.TagQuery);
		}

		/// <summary>
		/// Returns <see langword="true"/> when a column of <paramref name="owner"/> can be added to every query from
		/// <paramref name="query"/> down to it without changing the rows: the path follows FROM sources only, and no
		/// query on it has DISTINCT ON, GROUP BY, HAVING, a set operation, Take/Skip, a RIGHT or FULL join, an aggregate
		/// or a window function that is not partitioned by the key. A plain DISTINCT is allowed.
		/// </summary>
		static bool CanCarryKeyColumn(SelectQuery query, SelectQuery owner, ISqlExpression key)
		{
			// A plain DISTINCT is safe: with the key in its list it is DISTINCT per parent. DISTINCT ON and Take/Skip
			// pick rows across all parents.
			if (query.Select.IsDistinctOn
				|| query.Select.TakeValue != null || query.Select.SkipValue != null
				|| !query.GroupBy.IsEmpty
				|| !query.Having.IsEmpty
				|| query.HasSetOperators)
			{
				return false;
			}

			// A RIGHT or FULL join adds rows that have no filtered row, so no key.
			foreach (var tableSource in query.From.Tables)
			{
				if (HasRowAddingJoin(tableSource))
					return false;
			}

			// An aggregate collapses the rows; a window function would be computed over every parent's rows,
			// unless it is partitioned by the key.
			// QueryHelper.IsAggregationQuery is not usable here: it answers false once the key column is present.
			foreach (var column in query.Select.Columns)
			{
				if (QueryHelper.IsAggregationOrWindowExpression(column.Expression) && !IsPartitionedByKey(column.Expression, key))
					return false;
			}

			if (ReferenceEquals(query, owner))
				return true;

			foreach (var tableSource in query.From.Tables)
			{
				if (tableSource.Source is SelectQuery subQuery && CanCarryKeyColumn(subQuery, owner, key))
					return true;
			}

			return false;
		}

		/// <summary>
		/// Returns <see langword="true"/> when every aggregate and window function of <paramref name="expression"/> is
		/// a window function partitioned by <paramref name="key"/>.
		/// </summary>
		static bool IsPartitionedByKey(ISqlExpression expression, ISqlExpression key)
		{
			var result = true;

			expression.VisitParentFirst(e =>
			{
				if (!result || e is SelectQuery or SqlColumn)
					return false;

				if (QueryHelper.IsWindowFunction(e))
					result = e is SqlExtendedFunction { PartitionBy: { } partitionBy } && partitionBy.Exists(p => UnwrapColumn(p).Equals(key));
				else if (QueryHelper.IsAggregationFunction(e))
					result = false;

				return result;
			});

			return result;
		}

		/// <summary>
		/// Follows a column to the expression it reads in the innermost query. A set operation column takes its value
		/// from every branch, so the chain stops there.
		/// </summary>
		static ISqlExpression UnwrapColumn(ISqlExpression expression)
		{
			while (true)
			{
				expression = QueryHelper.UnwrapNullablity(expression);

				if (expression is not SqlColumn { Parent: not { HasSetOperators: true } } column)
					return expression;

				expression = column.Expression;
			}
		}

		static bool HasRowAddingJoin(SqlTableSource tableSource)
		{
			foreach (var join in tableSource.Joins)
			{
				if (join.JoinType is JoinType.Right or JoinType.Full or JoinType.RightApply or JoinType.FullApply)
					return true;

				if (HasRowAddingJoin(join.Table))
					return true;
			}

			return false;
		}

		/// <summary>
		/// Replaces the parent keys in a child sequence with the members of <paramref name="keyParameter"/>.
		/// </summary>
		static Expression ReplaceDetailKeysWithParameter(
			Expression           expression,
			Expression[]         detailKeys,
			ParameterExpression  keyParameter)
		{
			var replacements = new Dictionary<Expression, Expression>(ExpressionEqualityComparer.Instance);
			for (var idx = 0; idx < detailKeys.Length; idx++)
			{
				// For single keys, keyParameter is the bare value; for composite, access ValueTuple fields.
				Expression keyAccess = detailKeys.Length == 1
					? keyParameter
					: AccessValueTupleField(keyParameter, idx);

				// Read by its member, a lifted key stays a member access as the key it stands for: a comparison treats an operand
				// under a conversion in its own way.
				if (keyAccess.Type != detailKeys[idx].Type)
					keyAccess = ExpressionHelper.Property(keyAccess, nameof(Nullable<>.Value));

				replacements[detailKeys[idx]] = keyAccess;
			}

			return expression.Transform(replacements, static (ctx, e) => ctx.TryGetValue(e, out var replacement) ? replacement : e)!;
		}

		// Canonicalize key order so the inlined VALUES table is identical regardless of which extraction
		// path produced the keys (client-side buffer vs SQL key query) or what order the database returned
		// rows in. Without this, direct and remote (LinqService) execution can emit divergent SQL for the
		// same query (#5664). Keys whose type is not orderable (e.g. a composite with a byte[] component)
		// keep their source order — eager load compares keys structurally for equality only, so no orderable
		// contract is otherwise required.
		static TKey[] SortKeysDeterministically<TKey>(TKey[] keys)
		{
			if (keys.Length < 2)
				return keys;

			try
			{
				// Sort in place — every caller passes a freshly-allocated array (.ToArray()) that
				// nothing else holds, so mutating it is safe.
				Array.Sort(keys, DeterministicKeyComparer<TKey>.Instance);
			}
			catch (InvalidOperationException)
			{
				// TKey (or one of its composite components) does not implement IComparable.
				// Such keys are not deterministically orderable, so they keep source order — eager
				// load compares keys structurally for equality only, no ordering contract is required.
				// A partial Array.Sort here is harmless: it only reorders (never drops) elements, and
				// the order of a non-orderable key class is non-deterministic between paths regardless.
			}

			return keys;
		}

		// Ordinal, culture-invariant key comparer. Comparer<TKey>.Default orders string keys (and string
		// components of composite ValueTuple keys) with string.CompareTo, i.e. a culture-sensitive linguistic
		// comparison. That is unsuitable for canonicalizing SQL text: it is not a stable total order over
		// distinct strings (canonically-equal but distinct values can tie, and Array.Sort is not stable, so
		// the two extraction paths could still order them differently), and it is machine-culture-dependent
		// (baselines would reorder across cultures). Both defeat the deterministic ordering this
		// canonicalization exists to provide (#5664), so strings are compared ordinally.
		static class DeterministicKeyComparer<TKey>
		{
			public static readonly IComparer<TKey> Instance = Create();

			static IComparer<TKey> Create()
			{
				if (typeof(TKey) == typeof(string))
					return (IComparer<TKey>)(object)StringComparer.Ordinal;

				// Composite key (ValueTuple implements IStructuralComparable) that may contain string
				// components: compare element-wise with ordinal string handling. Arrays also implement
				// IStructuralComparable but are excluded — a byte[] key keeps the not-orderable fallback,
				// as before. Non-tuple, non-string keys use the default order, which is already
				// culture-invariant and a total order for the scalar types used as keys.
				if (typeof(IStructuralComparable).IsAssignableFrom(typeof(TKey)) && !typeof(TKey).IsArray)
					return new OrdinalKeyComparer();

				return Comparer<TKey>.Default;
			}

			// IComparer (non-generic) is implemented so IStructuralComparable.CompareTo can drive the
			// element-wise comparison recursively — it passes each component pair back through Compare.
			sealed class OrdinalKeyComparer : IComparer<TKey>, IComparer
			{
				public int Compare(TKey? x, TKey? y) => CompareElement(x, y);

				int IComparer.Compare(object? x, object? y) => CompareElement(x, y);

				int CompareElement(object? a, object? b)
				{
					if (a is null) return b is null ? 0 : -1;
					if (b is null) return 1;

					if (a is string sa && b is string sb)
						return string.CompareOrdinal(sa, sb);

					// Recurse into nested tuples (ValueTuple/Tuple implement IStructuralComparable) so
					// string components at any depth compare ordinally. Arrays are excluded: a byte[]
					// component is left to Comparer<object>.Default, which throws — Array.Sort wraps that
					// as InvalidOperationException, which SortKeysDeterministically catches to fall back to
					// source order, preserving the prior behaviour for non-orderable key classes.
					if (a is IStructuralComparable structural and not Array)
						return structural.CompareTo(b, this);

					return Comparer<object>.Default.Compare(a, b);
				}
			}
		}

		static readonly MethodInfo _getKeysAtMethodInfo =
			typeof(ExpressionBuilder).GetMethod(nameof(GetKeysAt), BindingFlags.Static | BindingFlags.NonPublic)
			?? throw new InvalidOperationException();

		// Reads a keyed child's parent keys from its dedicated execution-context slot (written by the keys step).
		// context is null only when the accessor is evaluated without a live execution (e.g. SQL-text generation);
		// the value is unused there, so return null.
		static TKey[]? GetKeysAt<TKey>(SqlCommandExecutionContext? context, int index)
			=> context != null ? (TKey[]?)context.GetResult(index) : null;

		static readonly MethodInfo _buildKeyedQueryKeysSourceMethodInfo =
			typeof(ExpressionBuilder).GetMethod(nameof(BuildKeyedQueryKeysSource), BindingFlags.Static | BindingFlags.NonPublic)
			?? throw new InvalidOperationException();

		// Builds the keyed child's keys-source expression: read the parent keys from the dedicated execution-context
		// slot (keysDataIndex). The index is baked as a scalar int constant, NOT a reference-typed box:
		// ExpressionCacheHelpers.ShouldRemoveConstantFromCache keeps scalar constants in the query-cache key, so
		// sibling keyed children stay distinct cached queries. A reference box is instead parameterized out of the
		// key, collapsing siblings onto one compiled query that reads the wrong slot.
		static Expression BuildKeyedQueryKeysSource<TKey>(int keysDataIndex)
		{
			var getKeys = _getKeysAtMethodInfo.MakeGenericMethod(typeof(TKey));
			return Expression.Call(getKeys, ExecutionContextParam, ExpressionInstances.Int32(keysDataIndex));
		}

		// By the slot the keys are kept in.
		readonly Dictionary<int, EnumerableContext.ParentKeyPart[]> _keyedQueryKeys = new();

		/// <summary>
		/// Returns the parts of the parent keys, or <see langword="null"/> when <paramref name="expression"/> is not the keys
		/// source of a keyed eager load, see <see cref="BuildKeyedQueryKeysSource{TKey}"/>.
		/// </summary>
		internal EnumerableContext.ParentKeyPart[]? GetKeyedQueryKeys(Expression expression)
		{
			return expression is MethodCallExpression { Arguments: [_, ConstantExpression { Value: int keysDataIndex }] } call && call.IsSameGenericMethod(_getKeysAtMethodInfo)
				? _keyedQueryKeys[keysDataIndex]
				: null;
		}

		static readonly MethodInfo _buildKeyedQueryHarvesterAttachedMethodInfo =
			typeof(ExpressionBuilder).GetMethod(nameof(BuildKeyedQueryHarvesterAttached), BindingFlags.Instance | BindingFlags.NonPublic)
			?? throw new InvalidOperationException();

		Expression BuildKeyedQueryHarvesterAttached<TKey, T>(
			IBuildContext                   childSequence,
			Expression                      keyExpression,
			ParameterExpression             queryParameter,
			List<Harvester>                 harvesters,
			List<(LambdaExpression, bool)>? additionalOrderBy,
			Expression[]                    previousKeys,
			int                             keysDataIndex,
			bool                            skipNullKeys,
			IBuildContext                   keyExtractionSequence,
			EagerLoadState                  state)
			where TKey : notnull
		{
			// --- Step 1: Build key extraction harvester ---
			var keyQuery = new Query<TKey>(DataContext);
			keyQuery.Init(keyExtractionSequence);
			keyQuery.SetParametersAccessors(_parametersContext.CurrentSqlParameters.ToList());

			if (!BuildQuery(keyQuery, keyExtractionSequence, queryParameter, ref harvesters!, previousKeys))
				return keyQuery.ErrorExpression!;

			var keyHarvester = new KeyedQueryKeysHarvester<TKey>(keyQuery) { MainKeyExpression = keyExpression, KeysDataIndex = keysDataIndex, SkipNullKeys = skipNullKeys };
			harvesters.Add(keyHarvester);

			// --- Step 2: Build child query harvester ---
			var childQuery = new Query<KeyDetailEnvelope<TKey, T>>(DataContext);
			childQuery.Init(childSequence);
			childQuery.SetParametersAccessors(_parametersContext.CurrentSqlParameters.ToList());

			if (!BuildQuery(childQuery, childSequence, queryParameter, ref harvesters!, Array.Empty<Expression>()))
				return childQuery.ErrorExpression!;

			// Signal the CURRENT level's BuildQuery to set up buffer materialization
			state.HasKeyedQueryHarvesters = true;

			var idx            = harvesters.Count;
			var childHarvester = new KeyedQueryChildHarvester<TKey, T>(childQuery, keysDataIndex);
			harvesters.Add(childHarvester);

			// Record the child harvester index on the key harvester so buffer setup can match the two by index.
			// The keys themselves live in the dedicated keysDataIndex slot (written by the keys step, read by the
			// child) — the child's own slot holds its HarvesterResult for the projection.
			keyHarvester.ChildHarvesterIndex = idx;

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

		sealed class KeyedQueryKeysHarvester<TKey> : Harvester, IKeyedQueryKeysHarvester
			where TKey : notnull
		{
			readonly Query<TKey> _query;

			/// <summary>
			/// Set during buffer setup: extracts TKey from a buffer row (ValueTuple cast to object).
			/// Null when buffer is not used (fallback to SQL key extraction).
			/// </summary>
			public Func<object, TKey>? BufferKeyExtractor { get; set; }

			/// <summary>
			/// Set during buffer setup when a buffer row can have no key: tells whether it has one.
			/// It has none when the parent comes from an optional association and its row is absent.
			/// The collection is not read for such a row, see <see cref="CanKeyBeAbsent"/>.
			/// </summary>
			public Func<object, bool>? BufferHasKey { get; set; }

			/// <summary>
			/// The main key expression (composed of SqlPlaceholderExpressions) used to build BufferKeyExtractor.
			/// </summary>
			public Expression? MainKeyExpression { get; set; }

			/// <inheritdoc />
			public int ChildHarvesterIndex { get; set; }

			/// <summary>Dedicated execution-context slot this harvester writes the extracted keys into; the child reads them from there.</summary>
			public int KeysDataIndex { get; set; }

			/// <summary>Set when a NULL key matches no child, so it is not sent.</summary>
			public bool SkipNullKeys { get; set; }

			public KeyedQueryKeysHarvester(Query<TKey> query)
			{
				_query = query;
			}

			public override object Execute(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context)
			{
				var keys = PrepareKeys(_query.GetResultEnumerable(dataContext, expressions, context).ToArray());
				// The child reads its parent keys from the dedicated KeysDataIndex slot. See BuildKeyedQueryHarvesterAttached.
				context?.SetResult(KeysDataIndex, keys);
				return keys;
			}

			public override async Task<object> ExecuteAsync(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context, CancellationToken cancellationToken)
			{
				var keys = PrepareKeys(await _query.GetResultEnumerable(dataContext, expressions, context)
					.ToArrayAsync(cancellationToken).ConfigureAwait(false));
				context?.SetResult(KeysDataIndex, keys);
				return keys;
			}

			public void SetKeysFromBuffer(SqlCommandExecutionContext context, IList buffer)
			{
				if (BufferKeyExtractor == null)
				{
					// Extractor not set — buffer optimization not available for this harvester.
					// Fall back to SQL-based key extraction (Execute will be called normally).
					return;
				}

				var keySet     = new HashSet<TKey>(ValueComparer.GetDefaultValueComparer<TKey>(favorStructuralComparisons: true));
				var hasNullKey = false;

				foreach (var row in buffer)
				{
					// An absent parent has no key, and no children to load.
					if (BufferHasKey != null && !BufferHasKey(row))
						continue;

					var key = BufferKeyExtractor(row);

					// Kept apart: the comparer may call Equals of the key itself.
					if (key is null)
						hasNullKey = true;
					else
						keySet.Add(key);
				}

				TKey[] keys = hasNullKey ? [default!, .. keySet] : [.. keySet];

				// Write the (canonicalized) keys into the dedicated slot, exactly where the SQL key extraction
				// path would; the child reads them from there.
				context.SetResult(KeysDataIndex, PrepareKeys(keys));
			}

			TKey[] PrepareKeys(TKey[] keys)
			{
				if (SkipNullKeys)
					keys = Array.FindAll(keys, static key => key is not null);

				return SortKeysDeterministically(keys);
			}

			public override void GetUsedParametersAndValues(ICollection<SqlParameter> parameters, ICollection<SqlValue> values)
			{
				QueryHelper.CollectParametersAndValues(_query.QueryInfo.Statement, parameters, values);
			}

			public override IEnumerable<SqlStatement> GetStatements()
			{
				return [_query.QueryInfo.Statement];
			}
		}

		sealed class KeyedQueryChildHarvester<TKey, T> : Harvester
			where TKey : notnull
		{
			readonly Query<KeyDetailEnvelope<TKey, T>> _query;
			readonly int                               _keysDataIndex;

			public KeyedQueryChildHarvester(
				Query<KeyDetailEnvelope<TKey, T>> query,
				int                               keysDataIndex)
			{
				_query         = query;
				_keysDataIndex = keysDataIndex;
			}

			public override object Execute(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context)
			{
				var keys   = context is null ? null : (TKey[]?)context.GetResult(_keysDataIndex);
				var result = new HarvesterResult<TKey, T>();

				// Skip child query when there are no parent keys — no rows to load.
				if (keys is not { Length: > 0 })
					return result;

				foreach (var e in _query.GetResultEnumerable(dataContext, expressions, context))
				{
					result.Add(e.Key, e.Detail);
				}

				return result;
			}

			public override async Task<object> ExecuteAsync(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context, CancellationToken cancellationToken)
			{
				var keys   = context is null ? null : (TKey[]?)context.GetResult(_keysDataIndex);
				var result = new HarvesterResult<TKey, T>();

				// Skip child query when there are no parent keys — no rows to load.
				if (keys is not { Length: > 0 })
					return result;

				await foreach (var e in _query.GetResultEnumerable(dataContext, expressions, context)
					.WithCancellation(cancellationToken)
					.ConfigureAwait(false))
				{
					result.Add(e.Key, e.Detail);
				}

				return result;
			}

			public override void GetUsedParametersAndValues(ICollection<SqlParameter> parameters, ICollection<SqlValue> values)
			{
				QueryHelper.CollectParametersAndValues(_query.QueryInfo.Statement, parameters, values);
			}

			public override IEnumerable<SqlStatement> GetStatements()
			{
				return [_query.QueryInfo.Statement];
			}
		}

		#region KeyedQuery Buffer Materialization

		/// <summary>
		/// Sets up buffer materialization: the main SQL runs once as a harvester producing ValueTuple rows,
		/// keys are extracted client-side, and the main query iterates the buffer to reconstruct T.
		/// Called from BuildQuery when the committed <see cref="EagerLoadState.HasKeyedQueryHarvesters"/> is true.
		/// </summary>
		void SetRunQueryWithKeyedQueryBuffer<T>(Query<T> query, IBuildContext sequence, Expression finalized, List<Harvester> harvesters, int harvesterStartIndex = 0)
		{
			var selectQuery = sequence.SelectQuery;

			finalized = ReadLiftedPlaceholders(finalized);

			// 1. Collect unique resolved SqlPlaceholderExpressions
			var byIndex = new Dictionary<int, SqlPlaceholderExpression>();
			finalized.Visit(byIndex, static (byIndex, e) =>
			{
				if (e is SqlPlaceholderExpression { Index: { } index } p)
				{
					// A column read both with and without its NULL is buffered with it.
					if (!byIndex.TryGetValue(index, out var known) || p.ConvertType.IsNullableType && p.ConvertType.UnwrapNullableType() == known.ConvertType)
						byIndex[index] = p;
				}

				return true;
			});

			var placeholders = byIndex.Values.ToList();

			if (placeholders.Count == 0)
			{
				// No columns to buffer — fall back to normal SetRunQuery
				sequence.SetRunQuery(query, finalized);
				return;
			}

			// Sort by index to have stable ordering
			placeholders.Sort((a, b) => a.Index!.Value.CompareTo(b.Index!.Value));

			// 2. Build TBuffer = ValueTuple<col1Type, col2Type, ...>
			var colTypes   = placeholders.Select(p => p.ConvertType).ToArray();
			var bufferType = BuildValueTupleType(colTypes);

			// 3-7: Dispatch to generic method (needs TBuffer type parameter)
			_setupKeyedQueryBufferMethodInfo
				.MakeGenericMethod(typeof(T), bufferType)
				.InvokeExt(this, new object[] { query, sequence, finalized, harvesters, selectQuery, placeholders.ToArray(), colTypes, harvesterStartIndex });
		}

		/// <summary>
		/// A conversion of a column to a nullable type asks for its NULL, as in <see cref="ToReadExpression"/>.
		/// </summary>
		static Expression ReadLiftedPlaceholders(Expression expression)
		{
			return expression.Transform(static e =>
			{
				if (e is not UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Method: null, Type.IsNullableType: true } lift)
					return e;

				return lift.Operand switch
				{
					SqlPlaceholderExpression placeholder when placeholder.Type == lift.Type.UnwrapNullableType() =>
						placeholder.MakeNullable(),

					SqlPlaceholderExpression { Type.IsNullableOrReferenceType: false } placeholder =>
						Expression.Convert(placeholder.MakeNullable(), lift.Type),

					UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked, Operand: SqlPlaceholderExpression { Type.IsNullableOrReferenceType: false } converted } numeric
						when numeric.Type == lift.Type.UnwrapNullableType() && (numeric.Method == null || numeric.Method.DeclaringType == numeric.Type) =>
						Expression.Convert(converted.MakeNullable(), lift.Type, numeric.Method),

					_ => e,
				};
			});
		}

		static readonly MethodInfo _setupKeyedQueryBufferMethodInfo =
			typeof(ExpressionBuilder).GetMethod(nameof(SetupKeyedQueryBuffer), BindingFlags.Instance | BindingFlags.NonPublic)
			?? throw new InvalidOperationException();

		void SetupKeyedQueryBuffer<T, TBuffer>(
			Query<T>                    query,
			IBuildContext               sequence,
			Expression                  finalized,
			List<Harvester>             harvesters,
			SelectQuery                 selectQuery,
			SqlPlaceholderExpression[]  placeholders,
			Type[]                      colTypes,
			int                         harvesterStartIndex)
		{
			// 3. Build buffer mapper: new TBuffer(placeholder0, placeholder1, ...)
			var bufferBody  = BuildValueTupleNew(typeof(TBuffer), placeholders.Cast<Expression>().ToArray());
			var bufferMapper = BuildMapper<TBuffer>(selectQuery, bufferBody);

			// 4. Create Query<TBuffer> sharing the main SQL statement and parameter accessors.
			// Mark as parameter-dependent and continuous-run because the statement may contain
			// VALUES tables whose source is a SqlParameter (e.g., the keyed keys from the execution context).
			// Without this, the optimizer passes null ParameterValues to EvaluationContext,
			// making the SqlParameter unevaluable at SQL generation time.
			var bufferQuery = new Query<TBuffer>(DataContext);
			var bufferStatement = query.QueryInfo.Statement;
			bufferStatement.IsParameterDependent = true;
			bufferQuery.QueryInfo = new QueryInfo { Statement = bufferStatement, IsContinuousRun = true };
			QueryRunner.SetRunQuery(bufferQuery, bufferMapper);

			// 5. Build reconstruction using a visitor that handles all custom expression types.
			var placeholderMap = new Dictionary<int, int>();
			for (var i = 0; i < placeholders.Length; i++)
				placeholderMap[placeholders[i].Index!.Value] = i;

			var bufferRowParam = Expression.Parameter(typeof(TBuffer), "bufRow");
			var harvesterParam = Expression.Parameter(typeof(SqlCommandExecutionContext), "pr");

			var visitor = new BufferReconstructionVisitor(MappingSchema, placeholderMap, bufferRowParam, harvesterParam);
			var reconstructed = visitor.Visit(finalized)!;

			if (reconstructed.Type != typeof(T))
				reconstructed = Expression.Convert(reconstructed, typeof(T));

			var reconstructionLambda = Expression.Lambda<Func<IQueryExpressions, object?[]?, TBuffer, SqlCommandExecutionContext?, T>>(
				reconstructed,
				QueryExpressionContainerParam,
				ParametersParam,
				bufferRowParam, harvesterParam);
			var reconstructionFunc = reconstructionLambda.CompileExpression();

			// 6. Build key extractors for each KeyedQueryKeysHarvester and replace with buffer harvester
			// Only process harvesters at this BuildQuery level (from harvesterStartIndex onward).
			var keysHarvesters = new List<IKeyedQueryKeysHarvester>();
			var firstKeyIdx   = -1;

			for (var i = harvesterStartIndex; i < harvesters.Count; i++)
			{
				if (harvesters[i] is IKeyedQueryKeysHarvester kp)
				{
					keysHarvesters.Add(kp);
					if (firstKeyIdx == -1) firstKeyIdx = i;
				}
			}

			// Build key extractors: extract key expressions from the finalized expression
			// by finding HarvesterResult.GetList(keyExpr) calls for each child harvester index. The child-result
			// lookup is context.GetResult(idx) (was harvesterArray[idx] before the SqlCommandExecutionContext
			// threading), so match the GetResult call carrying the constant harvester index.
			var keyExpressions = new Dictionary<int, Expression>();
			finalized.Visit(keyExpressions, static (ctx, e) =>
			{
				if (e is MethodCallExpression { Method.Name: nameof(HarvesterResult<,>.GetList) } call
					&& call.Arguments.Count == 1
					&& call.Object is UnaryExpression { NodeType: ExpressionType.Convert, Operand: { } operand }
					&& operand is MethodCallExpression { Arguments: [ConstantExpression { Value: int idx }] } getResultCall
					&& getResultCall.Method == SqlCommandExecutionContext.GetResultMethodInfo)
				{
					ctx[idx] = call.Arguments[0];
				}

				return true;
			});

			// Verify ALL key harvesters at this level can get extractors. If not, skip buffer optimization.
			// Use ChildHarvesterIndex to find the corresponding GetList call (not pi + 1, since inner
			// harvesters may be inserted between the key harvester and its child harvester).
			var allExtractorsFound = true;
			for (var ki = 0; ki < keysHarvesters.Count && allExtractorsFound; ki++)
			{
				if (!keyExpressions.ContainsKey(keysHarvesters[ki].ChildHarvesterIndex))
					allExtractorsFound = false;
			}

			if (!allExtractorsFound)
			{
				// Can't build all key extractors — fall back to normal SetRunQuery
				sequence.SetRunQuery(query, finalized);
				return;
			}

			for (var ki = 0; ki < keysHarvesters.Count; ki++)
			{
				var kp     = keysHarvesters[ki];
				var kpType = kp.GetType();
				if (kpType.IsGenericType && kpType.GetGenericTypeDefinition() == typeof(KeyedQueryKeysHarvester<>))
				{
					var tKey = kpType.GetGenericArguments()[0];

					if (keyExpressions.TryGetValue(kp.ChildHarvesterIndex, out var keyExpr))
					{
						_setKeyExtractorMethodInfo
							.MakeGenericMethod(typeof(TBuffer), tKey)
							.InvokeExt(null, new object[] { MappingSchema, kp, keyExpr, placeholderMap });
					}
				}
			}

			// Replace first key harvester with BufferMaterializeHarvester, rest become no-ops
			if (firstKeyIdx >= 0)
			{
				harvesters[firstKeyIdx] = new BufferMaterializeHarvester<TBuffer>(bufferQuery, query, keysHarvesters.ToArray());
				for (var i = firstKeyIdx + 1; i < harvesters.Count; i++)
				{
					if (harvesters[i] is IKeyedQueryKeysHarvester)
						harvesters[i] = NoOpHarvester.Instance;
				}
			}

			// 7. Override GetResultEnumerable to iterate buffer
			var bufferHarvesterIdx = firstKeyIdx;

			query.GetResultEnumerable = (db, expr, harvesterResults) =>
			{
				using var _ = ActivityService.Start(ActivityID.GetIEnumerable);
				var buffer = (List<TBuffer>)harvesterResults!.GetResult(bufferHarvesterIdx)!;
				return new BufferResultEnumerable<TBuffer, T>(buffer, expr, reconstructionFunc, harvesterResults);
			};

			// 8. Apply element-selection semantics from the calling sequence context.
			//    For First/Single/etc. this installs cardinality-aware delegates that wrap
			//    the buffer-iterating GetResultEnumerable above; for collection queries
			//    (.ToList() etc.) it's a no-op.
			sequence.SetElementSelection(query);
		}

		static readonly MethodInfo _setKeyExtractorMethodInfo =
			typeof(ExpressionBuilder).GetMethod(nameof(SetKeyExtractorFromBuffer), BindingFlags.Static | BindingFlags.NonPublic)
			?? throw new InvalidOperationException();

		/// <summary>
		/// Builds and sets the BufferKeyExtractor on a KeyedQueryKeysHarvester.
		/// The extractor takes a buffer row (TBuffer as object) and returns TKey.
		/// </summary>
		static void SetKeyExtractorFromBuffer<TBuffer, TKey>(MappingSchema mappingSchema, KeyedQueryKeysHarvester<TKey> keysHarvester, Expression mainKeyExpression, Dictionary<int, int> placeholderMap)
			where TKey : notnull
		{
			var bufferRowParam = Expression.Parameter(typeof(object), "row");
			// Use a Convert expression as the "buffer row" so the visitor reads tuple fields from it
			var typedRow       = Expression.Convert(bufferRowParam, typeof(TBuffer));
			var dummyHarvester = Expression.Parameter(typeof(SqlCommandExecutionContext), "unused");

			var visitor = new BufferReconstructionVisitor(mappingSchema, placeholderMap, typedRow, dummyHarvester);
			var keyFromBuffer = visitor.Visit(mainKeyExpression)!;

			if (keyFromBuffer.Type != typeof(TKey))
				keyFromBuffer = Expression.Convert(keyFromBuffer, typeof(TKey));

			var lambda = Expression.Lambda<Func<object, TKey>>(keyFromBuffer, bufferRowParam);
			keysHarvester.BufferKeyExtractor = lambda.CompileExpression();

			var hasKey = BuildHasKey(mappingSchema, mainKeyExpression, visitor);
			if (hasKey != null)
				keysHarvester.BufferHasKey = Expression.Lambda<Func<object, bool>>(hasKey, bufferRowParam).CompileExpression();
		}

		/// <summary>
		/// Builds the check that a buffer row has a key, or returns <see langword="null"/> when it always has one.
		/// A key part that is not nullable in the key type is nullable in the buffer when its table is outer joined, and is
		/// NULL there when the row is absent. A part whose type has a value for NULL is not checked: such a parent can have
		/// children.
		/// </summary>
		static Expression? BuildHasKey(MappingSchema mappingSchema, Expression key, BufferReconstructionVisitor visitor)
		{
			switch (key)
			{
				case NewExpression newExpression:
				{
					Expression? hasKey = null;

					foreach (var argument in newExpression.Arguments)
					{
						var hasPart = BuildHasKey(mappingSchema, argument, visitor);
						if (hasPart != null)
							hasKey = hasKey == null ? hasPart : Expression.AndAlso(hasKey, hasPart);
					}

					return hasKey;
				}

				case UnaryExpression { NodeType: ExpressionType.Convert, Method: null } convert:
					return BuildHasKey(mappingSchema, convert.Operand, visitor);

				case SqlPlaceholderExpression placeholder
					when !mappingSchema.GetCanBeNull(placeholder.ConvertType) && visitor.GetBufferField(placeholder) is { Type.IsNullableType: true } field:
				{
					return Expression.NotEqual(field, Expression.Constant(null, field.Type));
				}

				default:
					return null;
			}
		}

		/// <summary>
		/// Visitor that transforms a finalized mapper expression into a reconstruction expression
		/// by replacing SqlPlaceholderExpressions with buffer field access and handling all
		/// other custom expression types (SqlAdjustType, SqlReaderIsNull, SqlGenericConstructor, etc.).
		/// </summary>
		sealed class BufferReconstructionVisitor : ExpressionVisitorBase
		{
			readonly MappingSchema         _mappingSchema;
			readonly Dictionary<int, int>  _placeholderMap;
			readonly Expression            _bufferRowExpr;
			readonly Expression            _harvesterExpr;

			public BufferReconstructionVisitor(
				MappingSchema        mappingSchema,
				Dictionary<int, int> placeholderMap,
				Expression           bufferRowExpr,
				Expression           harvesterExpr)
			{
				_mappingSchema  = mappingSchema;
				_placeholderMap = placeholderMap;
				_bufferRowExpr  = bufferRowExpr;
				_harvesterExpr  = harvesterExpr;
			}

			protected override Expression VisitParameter(ParameterExpression node)
			{
				// Replace ExecutionContextParam with our local execution-context expression
				if (ReferenceEquals(node, ExecutionContextParam))
					return _harvesterExpr;
				return base.VisitParameter(node);
			}

			public Expression? GetBufferField(SqlPlaceholderExpression node)
			{
				return node.Index != null && _placeholderMap.TryGetValue(node.Index.Value, out var pos)
					? AccessValueTupleField(_bufferRowExpr, pos)
					: null;
			}

			public override Expression VisitSqlPlaceholderExpression(SqlPlaceholderExpression node)
			{
				var field = GetBufferField(node);

				if (field == null)
					return Expression.Default(node.ConvertType);

				// NULL in a value that is not nullable is read as its default, as ConvertFromDataReaderExpression reads it.
				if (field.Type.IsNullableType && !node.ConvertType.IsNullableOrReferenceType)
					field = Expression.Coalesce(field, new DefaultValueExpression(_mappingSchema, field.Type.UnwrapNullableType()).Reduce());

				return field.Type == node.ConvertType ? field : Expression.Convert(field, node.ConvertType);
			}

			internal override Expression VisitSqlReaderIsNullExpression(SqlReaderIsNullExpression node)
			{
				if (node.Placeholder.Index != null && _placeholderMap.TryGetValue(node.Placeholder.Index.Value, out var pos))
				{
					var field = AccessValueTupleField(_bufferRowExpr, pos);
					if (field.Type.IsValueType && Nullable.GetUnderlyingType(field.Type) == null)
						return node.IsNot ? Expression.Constant(true) : Expression.Constant(false);
					return node.IsNot
						? (Expression)Expression.NotEqual(field, Expression.Constant(null, field.Type))
						: Expression.Equal(field, Expression.Constant(null, field.Type));
				}

				return Expression.Constant(!node.IsNot);
			}

			internal override Expression VisitSqlAdjustTypeExpression(SqlAdjustTypeExpression node)
			{
				// Visit the inner expression, then re-apply the SAME type adjustment the node carries.
				var inner = Visit(node.Expression);
				if (inner.Type == node.Type)
					return inner;

				// Reuse SqlAdjustTypeExpression's own coercion (node.Update -> AdjustType) so the
				// adjustment reduces to the correct shape at compile time — e.g. an IOrderedEnumerable
				// inner targeting an IOrderedQueryable member becomes AsQueryable(...) + Convert, exactly
				// like the CteUnion reconstruction (which preserves the node via Transform and reduces it).
				// The previous "soft adjust" dropped the adjustment for unrelated interface pairs
				// (IOrderedEnumerable vs IOrderedQueryable), feeding a mistyped value into the enclosing
				// New/MemberInit and throwing ArgumentException at Expression.New construction.
				return node.Update(inner);
			}

			internal override Expression VisitContextRefExpression(ContextRefExpression node)
			{
				// Should not appear in finalized expression — return default
				return Expression.Default(node.Type);
			}

			internal override Expression VisitSqlErrorExpression(SqlErrorExpression node)
			{
				return Expression.Default(node.Type);
			}

			internal override Expression VisitConvertFromDataReaderExpression(ConvertFromDataReaderExpression node)
			{
				// Should not appear before ToReadExpression — but handle just in case
				if (_placeholderMap.TryGetValue(node.Index, out var pos))
				{
					var field = AccessValueTupleField(_bufferRowExpr, pos);
					return field.Type == node.Type ? field : Expression.Convert(field, node.Type);
				}

				return Expression.Default(node.Type);
			}

			public override Expression VisitSqlGenericConstructorExpression(SqlGenericConstructorExpression node)
			{
				// This should have been resolved by FinalizeConstructors before we get here.
				// Visit children to resolve any nested placeholders.
				return base.VisitSqlGenericConstructorExpression(node);
			}

			internal override Expression VisitSqlGenericParamAccessExpression(SqlGenericParamAccessExpression node)
			{
				return Expression.Default(node.Type);
			}

			internal override Expression VisitSqlPathExpression(SqlPathExpression node)
			{
				return Expression.Default(node.Type);
			}

			public override Expression VisitSqlDefaultIfEmptyExpression(SqlDefaultIfEmptyExpression node)
			{
				return Visit(node.InnerExpression);
			}

			public override Expression VisitChangeTypeExpression(ChangeTypeExpression node)
			{
				var inner = Visit(node.Expression);
				if (inner.Type == node.Type)
					return inner;
				return Expression.Convert(inner, node.Type);
			}

			public override Expression VisitDefaultValueExpression(DefaultValueExpression node)
			{
				return Expression.Default(node.Type);
			}

			public override Expression VisitMarkerExpression(MarkerExpression node)
			{
				return Visit(node.InnerExpression);
			}

			public override Expression VisitSqlQueryRootExpression(SqlQueryRootExpression node)
			{
				return Expression.Default(node.Type);
			}

			public override Expression VisitConstantPlaceholder(ConstantPlaceholderExpression node)
			{
				return Expression.Default(node.Type);
			}

			internal override Expression VisitSqlEagerLoadExpression(SqlEagerLoadExpression node)
			{
				// Should have been resolved by CompleteEagerLoadingExpressions
				return Expression.Default(node.Type);
			}
		}

		sealed class NoOpHarvester : Harvester
		{
			public static readonly NoOpHarvester Instance = new();
			public override object Execute(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context) => null!;
			public override Task<object> ExecuteAsync(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context, CancellationToken cancellationToken) => Task.FromResult<object>(null!);
			public override void GetUsedParametersAndValues(ICollection<SqlParameter> parameters, ICollection<SqlValue> values) { }

			public override IEnumerable<SqlStatement> GetStatements() => [];
		}

		// Placeholder occupying a keyed load's dedicated keys slot. Its result preserves whatever the keys step
		// wrote into that slot rather than clobbering it: in buffer mode the buffer materializer fills every keyed
		// load's slot from one earlier harvester, so a slot belonging to a later load is already populated by the
		// time the interpreter reaches this placeholder — returning the current slot value makes the interpreter's
		// SetResult a no-op. In the non-buffer path this runs before the keys step and carries the still-empty slot
		// forward until the keys step fills it.
		sealed class KeysDataSlotHarvester : Harvester
		{
			readonly int _index;

			public KeysDataSlotHarvester(int index) => _index = index;

			public override object Execute(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context) => context?.GetResult(_index)!;
			public override Task<object> ExecuteAsync(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context, CancellationToken cancellationToken) => Task.FromResult(context?.GetResult(_index)!);
			public override void GetUsedParametersAndValues(ICollection<SqlParameter> parameters, ICollection<SqlValue> values) { }

			public override IEnumerable<SqlStatement> GetStatements() => [];
		}

		sealed class BufferMaterializeHarvester<TBuffer> : Harvester
		{
			readonly Query<TBuffer>             _bufferQuery;
			readonly Query                      _sourceQuery;
			readonly IKeyedQueryKeysHarvester[] _keysHarvesters;

			public BufferMaterializeHarvester(Query<TBuffer> bufferQuery, Query sourceQuery, IKeyedQueryKeysHarvester[] keysHarvesters)
			{
				_bufferQuery    = bufferQuery;
				_sourceQuery    = sourceQuery;
				_keysHarvesters = keysHarvesters;
			}

			public override object Execute(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context)
			{
				// Copy parameter accessors lazily — they may not be finalized at construction time.
				_bufferQuery.SetParametersAccessors(_sourceQuery.ParameterAccessors);
				var buffer = _bufferQuery.GetResultEnumerable(dataContext, expressions, context).ToList();
				var ilist  = (IList)buffer;
				// Buffer mode always runs on the sequential path with a live context; guard defensively so a
				// null context (e.g. SQL-text generation) can't NRE — keys simply aren't forwarded then.
				if (context != null)
				{
					foreach (var kp in _keysHarvesters)
						kp.SetKeysFromBuffer(context, ilist);
				}

				return buffer;
			}

			public override async Task<object> ExecuteAsync(IDataContext dataContext, IQueryExpressions expressions, SqlCommandExecutionContext? context, CancellationToken cancellationToken)
			{
				_bufferQuery.SetParametersAccessors(_sourceQuery.ParameterAccessors);
				var buffer = await _bufferQuery.GetResultEnumerable(dataContext, expressions, context)
					.ToListAsync(cancellationToken).ConfigureAwait(false);
				var ilist = (IList)buffer;
				if (context != null)
				{
					foreach (var kp in _keysHarvesters)
						kp.SetKeysFromBuffer(context, ilist);
				}

				return buffer;
			}

			public override void GetUsedParametersAndValues(ICollection<SqlParameter> parameters, ICollection<SqlValue> values)
			{
				QueryHelper.CollectParametersAndValues(_bufferQuery.QueryInfo.Statement, parameters, values);
			}

			public override IEnumerable<SqlStatement> GetStatements()
			{
				return [_bufferQuery.QueryInfo.Statement];
			}
		}

		sealed class BufferResultEnumerable<TBuffer, T> : IResultEnumerable<T>
		{
			readonly List<TBuffer>                                                                _buffer;
			readonly IQueryExpressions                                                            _expr;
			readonly Func<IQueryExpressions, object?[]?, TBuffer, SqlCommandExecutionContext?, T> _reconstruct;
			readonly SqlCommandExecutionContext?                                                  _context;

			public BufferResultEnumerable(
				List<TBuffer>                                                                buffer,
				IQueryExpressions                                                            expr,
				Func<IQueryExpressions, object?[]?, TBuffer, SqlCommandExecutionContext?, T> reconstruct,
				SqlCommandExecutionContext?                                                  context)
			{
				_buffer      = buffer;
				_expr        = expr;
				_reconstruct = reconstruct;
				_context     = context;
			}

			public IEnumerator<T> GetEnumerator()
			{
				// Mirror the pre-threading `?? Array.Empty<object>()` guard: a reconstruction that references the
				// execution context must never receive null, so substitute an empty context when none was supplied.
				var context = _context ?? new SqlCommandExecutionContext(0);
				foreach (var row in _buffer)
					yield return _reconstruct(_expr, context.Parameters, row, context);
			}

			IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

			public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default)
			{
				return new SyncToAsyncEnumerator(GetEnumerator());
			}

			sealed class SyncToAsyncEnumerator : IAsyncEnumerator<T>
			{
				readonly IEnumerator<T> _inner;
				public SyncToAsyncEnumerator(IEnumerator<T> inner) => _inner = inner;
				public T Current => _inner.Current;
				public ValueTask<bool> MoveNextAsync() => new(_inner.MoveNext());
				public ValueTask DisposeAsync() { _inner.Dispose(); return default; }
			}
		}

		#endregion
	}
}
