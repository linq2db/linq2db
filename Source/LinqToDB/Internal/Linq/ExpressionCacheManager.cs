using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Expressions;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Expressions.ExpressionVisitors;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.Linq.Builder;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

using static LinqToDB.Internal.Linq.QueryCacheCompareInfo;

namespace LinqToDB.Internal.Linq
{
	sealed class ExpressionCacheManager
	{
		readonly IUniqueIdGenerator<ExpressionCacheManager> _generator;

		public Expression MainExpression { get; }

		public Dictionary<Expression, DynamicExpressionInfo>?      DynamicAccessors         { get; private set; }
		public Dictionary<int, Dictionary<Expression, Expression>> AccessorsMapping         { get; } = new();
		public HashSet<Expression>                                 NonComparableExpressions { get; } = [];

		List<(object? value, Expression accessor, Expression? source)>? _byValueCompare;
		List<(SqlValue value, Expression accessor, Expression source)>? _bySqlValueCompare;
		Dictionary<int, (Expression main, Expression other)>?           _duplicateParametersCheck;
		Dictionary<int, (Expression param, ParameterCacheEntry entry)>? _parameterEntries;
		Dictionary<Expression, List<Expression>>?                       _composedSources;

		List<SqlParameter>? _nonQueryParameters;

		public Expression RootPath      { get; set; } = ExpressionBuilder.QueryExpressionContainerParam;
		public bool       HasParameters => _parameterEntries  != null;
		public bool       HasConstants  => _bySqlValueCompare != null;

		public ExpressionCacheManager(Expression mainExpression, IUniqueIdGenerator<ExpressionCacheManager> generator)
		{
			MainExpression = mainExpression;
			_generator     = generator;

			// ensure not zero
			_generator.GetNext();

			// initialize main expression accessors
			AccessorsMapping.Add(0, mainExpression.GetExpressionAccessors(Expression.PropertyOrField(RootPath, nameof(IQueryExpressions.MainExpression))));
		}

		/// <summary>
		/// Used for comparing query in cache to resolve whether generated expressions are equal.
		/// </summary>
		/// <param name="forExpression">Expression which is used as key to do not generate duplicate comparers.</param>
		/// <param name="dataContext">DataContext which is used to execute <paramref name="accessorFunc"/>.</param>
		/// <param name="accessorFunc">Function, which will used for retrieving current expression during cache comparison.</param>
		/// <returns>Result of execution of accessorFunc</returns>
		public Expression RegisterDynamicExpressionAccessor(Expression forExpression, IDataContext dataContext, MappingSchema mappingSchema,
			ExpressionAccessorFunc           accessorFunc)
		{
			var result = accessorFunc(dataContext, mappingSchema);

			DynamicAccessors ??= new(ExpressionEqualityComparer.Instance);

			if (!DynamicAccessors.TryGetValue(forExpression, out var info))
			{
				info = new DynamicExpressionInfo(_generator.GetNext(), forExpression, ExpressionEqualityComparer.Instance.GetHashCode(forExpression), result, mappingSchema, accessorFunc);
				DynamicAccessors.Add(forExpression, info);

				AccessorsMapping.Add(info.ExpressionId, result.GetExpressionAccessors(GetDynamicExpressionRoot(info.ExpressionId)));
			}
			else if (!ReferenceEquals(info.Used, result) && info.Used.EqualsTo(result))
			{
				// Another reference with the same key gets a new tree of the same shape. Its constants map to the same paths,
				// so that they are read from the executing context, as the first reference's are, instead of kept as built.
				var mapping = AccessorsMapping[info.ExpressionId];

				foreach (var pair in result.GetExpressionAccessors(GetDynamicExpressionRoot(info.ExpressionId)))
					mapping.TryAdd(pair.Key, pair.Value);
			}

			return result;
		}

		Expression GetDynamicExpressionRoot(int expressionId)
		{
			return Expression.Call(RootPath, nameof(IQueryExpressions.GetQueryExpression), Type.EmptyTypes, Expression.Constant(expressionId));
		}

		public bool GetAccessorExpression(Expression expression, [NotNullWhen(true)] out Expression? accessor)
		{
			foreach (var mapping in AccessorsMapping.Values)
			{
				if (mapping.TryGetValue(expression, out accessor))
				{
					return true;
				}
			}

			accessor = null;
			return false;
		}

		public Expression ApplyAccessors(Expression expression)
		{
			return ApplyAccessors(expression, NonComparableExpressions);
		}

		public Expression ApplyAccessors(Expression expression, HashSet<Expression> modified)
		{
			var transformed = expression.Transform(
				(modified, paramContext : this),
				static (context, expr) =>
				{
					// TODO: !!! Code should be synched with ReplaceParameter !!!
					if (expr.NodeType == ExpressionType.ArrayIndex && ((BinaryExpression)expr).Left == ExpressionBuilder.ParametersParam)
					{
						return new TransformInfo(expr, true);
					}

					if (expr is ConstantExpression { Value: not null } && context.paramContext.GetAccessorExpression(expr, out var accessor))
					{
						 context.modified.Add(expr);

						if (accessor.Type != expr.Type)
							accessor = Expression.Convert(accessor, expr.Type);

						return new TransformInfo(accessor);
					}

					return new TransformInfo(expr);
				});

			return transformed;
		}

		public void RegisterDuplicateCheck(int parameterId, Expression mainParam, Expression otherParam)
		{
			_duplicateParametersCheck ??= new();
			if (_duplicateParametersCheck.ContainsKey(parameterId))
				return;

			_duplicateParametersCheck.Add(parameterId, (mainParam, otherParam));
		}

		public void RegisterParameterEntry(Expression paramExpr, ParameterCacheEntry entry)
		{
			_parameterEntries ??= new();

			if (_parameterEntries.ContainsKey(entry.ParameterId))
				return;

			_parameterEntries.Add(entry.ParameterId, (paramExpr, entry));
		}

		public bool TryFindParameterEntry(Expression paramExpr, [NotNullWhen(true)] out ParameterCacheEntry? entry)
		{
			if (_parameterEntries == null)
			{
				entry = null;
				return false;
			}

			foreach (var pair in _parameterEntries.Values)
			{
				if (ReferenceEquals(pair.param, paramExpr))
				{
					entry = pair.entry;
					return true;
				}
			}

			entry = null;
			return false;
		}

		/// <summary>
		/// Registers parameter entry in cache. Searches for duplicates and registers them.
		/// </summary>
		/// <param name="paramExpr">Expression the parameter value is read from.</param>
		/// <param name="paramEntry">Cache entry being registered.</param>
		/// <param name="evaluator">Evaluates an occurrence to its current value, used to confirm that two
		/// occurrences agree before they share a parameter. <see langword="null"/> when no evaluator is
		/// available, in which case structurally equal occurrences are shared unchecked.</param>
		/// <param name="allowNameLookup">Whether the by-parameter-path-name lookup may run. It compares
		/// occurrences that are <i>not</i> structurally equal, which only makes sense for scalar values.</param>
		/// <param name="finalParameterId">Id of the parameter to use - an existing one when a duplicate was
		/// found, otherwise <paramref name="paramEntry"/>'s own.</param>
		public void RegisterParameterEntry(Expression paramExpr, ParameterCacheEntry paramEntry, Func<Expression, object?>? evaluator, bool allowNameLookup, out int finalParameterId)
		{
			void EnsureEvaluated(ParameterCacheEntry localEntry, Expression expr)
			{
				if (localEntry.IsEvaluated)
					return;

				localEntry.SetEvaluatedValue(evaluator(expr));
			}

			// Confirming that two occurrences agree means running the user's own code at build time. When
			// that throws, the pair simply is not proven equal: each occurrence keeps its own parameter and
			// the original exception still surfaces later, from the accessor that actually needs the value.
			// Letting the throw escape instead would be read by the caller as "this is not a parameter" and
			// resurface as "the LINQ expression could not be converted to SQL", hiding the real cause.
			bool TryProveEqual(ParameterCacheEntry firstEntry, Expression firstExpr, ParameterCacheEntry secondEntry, Expression secondExpr)
			{
				if (evaluator == null)
					return false;

				try
				{
					EnsureEvaluated(firstEntry,  firstExpr);
					EnsureEvaluated(secondEntry, secondExpr);
				}
				catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
				{
					return false;
				}

				return Equals(firstEntry.EvaluatedValue, secondEntry.EvaluatedValue);
			}

			_parameterEntries ??= new();

			foreach (var (param, entry) in _parameterEntries.Values)
			{
				if (ExpressionEqualityComparer.Instance.Equals(param, paramExpr)
					&& entry.DbDataType.Equals(paramEntry.DbDataType)
					&& ExpressionEqualityComparer.Instance.Equals(entry.ClientValueGetter, paramEntry.ClientValueGetter)
				    && ExpressionEqualityComparer.Instance.Equals(entry.ClientToProviderConverter, paramEntry.ClientToProviderConverter)
				    && ExpressionEqualityComparer.Instance.Equals(entry.ItemAccessor, paramEntry.ItemAccessor)
				    && ExpressionEqualityComparer.Instance.Equals(entry.DbDataTypeAccessor, paramEntry.DbDataTypeAccessor))
				{
					// Structural equality alone does not mean both occurrences produce the same value: a
					// method call or an impure getter can return something different each time. Sharing a
					// parameter in that case leaves the duplicate check below permanently unsatisfied, so
					// the cached query is rejected on every execution while the plan still carries a single
					// parameter - the second occurrence silently reuses the first value and the accessors
					// are re-evaluated more times on each rebuild. Confirm the values agree first, exactly
					// as the by-name-and-value lookup below already does. Without an evaluator there is nothing
					// to compare with, so structurally equal occurrences are still shared unchecked.
					if (evaluator != null && !ReferenceEquals(param, paramExpr) && !TryProveEqual(entry, param, paramEntry, paramExpr))
						continue;

					// found duplicate, we have to register value comparison

					finalParameterId = entry.ParameterId;

					// register for duplicates only non the same parameter expressions
					if (!ReferenceEquals(param, paramExpr))
					{
						RegisterDuplicateCheck(entry.ParameterId, entry.ClientValueGetter, paramEntry.ClientValueGetter);
					}

					return;
				}
			}

			// find duplicates by name and value
			if (allowNameLookup && evaluator != null)
			{
				var paramName = BuildParameterPath(paramExpr);
				if (paramName != null)
				{
					foreach (var (param, entry) in _parameterEntries.Values)
					{
						if (CanBeDuplicate(paramEntry, paramExpr, paramName, param, entry, BuildParameterPath(param))
							&& TryProveEqual(entry, param, paramEntry, paramExpr))
						{
							// found duplicate, we have to register value comparison

							finalParameterId = entry.ParameterId;
							RegisterDuplicateCheck(entry.ParameterId, entry.ClientValueGetter, paramEntry.ClientValueGetter);

							return;
						}
					}
				}
			}

			_parameterEntries.Add(paramEntry.ParameterId, (paramExpr, paramEntry));
			finalParameterId = paramEntry.ParameterId;

			static bool CanBeDuplicate(ParameterCacheEntry paramEntry, Expression paramExpression, string paramName, Expression testedExprExpression, ParameterCacheEntry testedEntry, string? testedName)
			{
				return string.Equals(paramName, testedName, StringComparison.Ordinal) && paramExpression.Type.UnwrapNullableType() == testedExprExpression.Type.UnwrapNullableType()
					   && !ExpressionEqualityComparer.Instance.Equals(paramExpression, testedExprExpression)
				       && testedEntry.DbDataType.EqualsDbOnly(paramEntry.DbDataType)
				       && ExpressionEqualityComparer.Instance.Equals(testedEntry.ClientToProviderConverter, paramEntry.ClientToProviderConverter)
				       && ExpressionEqualityComparer.Instance.Equals(testedEntry.ItemAccessor, paramEntry.ItemAccessor)
				       && ExpressionEqualityComparer.Instance.Equals(testedEntry.DbDataTypeAccessor, paramEntry.DbDataTypeAccessor);
			}
		}

		/// <summary>
		/// Suggests a display name for a parameter built from <paramref name="expression"/>, taken from the
		/// member the value is read from rather than from the column it is compared against - a parameter
		/// carries a value, so it reads better named after that value's source. When the expression is not
		/// itself a member access, the walk follows the value's own spine and returns the first member access
		/// it reaches: through unary operators, into the array or container of an element read, and into the
		/// target of a parameterless <c>GetValueOrDefault</c>.
		/// Only that spine is walked - indices and call arguments are not - so <c>dict[key]</c> is named after
		/// <c>dict</c>. The index itself must not reach the name: it is substituted out of the query-cache
		/// key, so a cached query would carry the index of whichever call site built it first.
		/// A method call that <i>computes</i> a new value would give a name that describes the wrong thing -
		/// the parameter behind <c>today.AddDays(-7)</c> is not <c>today</c> - so those keep returning
		/// <see langword="null"/> and are named the way they were before source-based naming existed.
		/// </summary>
		public static string? SuggestParameterDisplayName(Expression? expression)
		{
			return expression switch
			{
				MemberExpression member when member.Member.IsNullableValueMember() =>
					SuggestParameterDisplayName(member.Expression) ?? member.Member.Name,

				MemberExpression { Member.Name: var name } => name,

				UnaryExpression { Operand: var operand } =>
					SuggestParameterDisplayName(operand),

				// values[0] over an array - name after the array, not the target column
				BinaryExpression { NodeType: ExpressionType.ArrayIndex, Left: var array } =>
					SuggestParameterDisplayName(array),

				// list[0], dict[key], value.GetValueOrDefault() - the call returns what the target holds
				MethodCallExpression { Object: { } target } call when IsValuePreservingCall(call) =>
					SuggestParameterDisplayName(target),

				_ => null,
			};

			static bool IsValuePreservingCall(MethodCallExpression call)
			{
				var method = call.Method;

				// An indexer read hands back an element the container already holds. Matching the shape - a
				// special-name getter taking at least one argument - rather than the name get_Item keeps
				// [IndexerName]-renamed indexers in, string's Chars above all, and plain getters out. An explicit
				// interface implementation's getter carries the interface name in front: "...IList<T>.get_Item".
				if (method.IsSpecialName
					&& (method.Name.StartsWith("get_", StringComparison.Ordinal) || method.Name.Contains(".get_", StringComparison.Ordinal))
					&& call.Arguments.Count > 0)
					return true;

				// Nullable<T>.GetValueOrDefault() returns the target's own value - but the overload taking a
				// default can return that argument instead, so it must not lend the target's name.
				return string.Equals(method.Name, nameof(Nullable<>.GetValueOrDefault), StringComparison.Ordinal)
					&& call.Arguments.Count == 0
					&& method.DeclaringType is { IsGenericType: true } declaringType
					&& declaringType.GetGenericTypeDefinition() == typeof(Nullable<>);
			}
		}

		static string? BuildParameterPath(Expression? expression)
		{
			return expression switch
			{
				MemberExpression member when member.Member.IsNullableValueMember() =>
					BuildParameterPath(member.Expression),

				MemberExpression member => BuildParameterPathCore(member),

				UnaryExpression unary => BuildParameterPath(unary.Operand),

				_ => null,
			};

			static string? BuildParameterPathCore(MemberExpression member)
			{
				var result = member.Member.Name;

				var next = member.Expression;
				while (next is MemberExpression nextMember)
				{
					result = nextMember.Member.Name + "_" + result;
					next   = nextMember.Expression;
				}

				if (next != null && next.NodeType != ExpressionType.Constant)
					return null;

				return result;
			}
		}

		public static Expression CorrectAccessorExpression(Expression accessorExpression, IDataContext dataContext)
		{
			// see #820
			accessorExpression = accessorExpression.Transform(dataContext, static (context, e) =>
			{
				switch (e.NodeType)
				{
					case ExpressionType.MemberAccess:
					{
						var ma = (MemberExpression) e;

						if (ma.Member.IsNullableValueMember())
						{
							return Expression.Condition(
								Expression.Equal(ma.Expression!, Expression.Constant(null, ma.Expression!.Type)),
								Expression.Default(e.Type),
								e);
						}

						return e;
					}
					case ExpressionType.Convert:
					case ExpressionType.ConvertChecked:
					{
						var ce = (UnaryExpression) e;
						if (ce.Operand.Type.IsNullableType && !ce.Type.IsNullableType)
						{
							return Expression.Condition(
								Expression.Equal(ce.Operand, Expression.Constant(null, ce.Operand.Type)),
								Expression.Default(e.Type),
								e);
						}

						return e;
					}

					case ExpressionType.Extension:
					{
						if (e is SqlQueryRootExpression root)
						{
							var newExpr = (Expression)ExpressionConstants.DataContextParam;
							if (newExpr.Type != e.Type)
								newExpr = Expression.Convert(newExpr, e.Type);
							return newExpr;
						}

						return e;
					}
					default:
						return e;
				}
			})!;

			return accessorExpression;
		}

		[return: NotNullIfNotNull(nameof(expression))]
		Expression? PrepareExpressionAccessors(IDataContext dc, Expression? expression, HashSet<Expression> modified)
		{
			if (expression == null)
				return null;

			var transformed = ApplyAccessors(expression, modified);
			transformed = CorrectAccessorExpression(transformed, dc);
			return transformed;
		}

		/// <summary>
		/// All non-value type expressions and parameterized expressions will be transformed to ConstantPlaceholderExpression. It prevents from caching big reference classes in cache.
		/// </summary>
		/// <param name="expression"></param>
		/// <param name="nonComparable"></param>
		/// <param name="newParameterized"></param>
		/// <returns></returns>
		Expression ReplaceParameterizedAndClosures(Expression expression, HashSet<Expression> nonComparable, Dictionary<Expression, ConstantPlaceholderExpression>? newParameterized, MappingSchema mappingSchema)
		{
			var result = expression.Transform((nonComparable, newParameterized, mappingSchema), static (ctx, e) =>
			{
				if (ctx.newParameterized != null && ctx.newParameterized.TryGetValue(e, out var constantPlaceholder))
				{
					return new TransformInfo(constantPlaceholder, true);
				}

				if (ctx.nonComparable.Contains(e) && e is not ConstantExpression { Value: null })
				{
					var newValue = new ConstantPlaceholderExpression(e.Type);
					ctx.newParameterized![e] = newValue;
					return new TransformInfo(newValue, true);
				}

				if (e.NodeType == ExpressionType.Constant)
				{
					var c = (ConstantExpression)e;

					if (ExpressionCacheHelpers.ShouldRemoveConstantFromCache(c, ctx.mappingSchema))
					{
						var replacement = new ConstantPlaceholderExpression(e.Type);
						ctx.newParameterized![e] = replacement;
						return new TransformInfo(replacement);
					}
				}

				return new TransformInfo(e);
			});

			return result;
		}

		/// <summary>
		/// Builds <see cref="QueryCacheCompareInfo"/> for current cache state.
		/// </summary>
		/// <param name="dc"></param>
		/// <param name="parameterExpressions"></param>
		/// <param name="parameters"></param>
		/// <param name="sqlValues"></param>
		/// <returns></returns>
		public (QueryCacheCompareInfo compareInfo, List<ParameterAccessor>? parameterAccessors, IQueryExpressions expressions) BuildQueryCacheCompareInfo(IExpressionEvaluator evaluator, IDataContext dc,
			IQueryExpressions parameterExpressions, List<SqlParameter>? parameters, HashSet<SqlValue>? sqlValues)
		{
			List<SqlParameter>? knownParameters = null;
			if (parameters != null)
			{
				if (_nonQueryParameters == null)
					knownParameters = parameters;
				else
					knownParameters = parameters.Concat(_nonQueryParameters).ToList();
			}
			else
			{
				knownParameters = _nonQueryParameters;
			}

			List<ParameterAccessor>? parameterAccessors = null;
			// A per-call copy: FinalizeQueryCacheInformation runs twice per build, and one pass's compare placeholders
			// must not reach the next pass's dynamic trees.
			var nonComparable = new HashSet<Expression>(NonComparableExpressions);

			List<(SqlValue value, Expression accessor, Expression source)>? sqlValueCompares = null;

			if (_bySqlValueCompare != null && sqlValues != null)
			{
				foreach (var entry in _bySqlValueCompare)
				{
					if (sqlValues.Contains(entry.value))
						(sqlValueCompares ??= []).Add(entry);
				}
			}

			List<(Expression param, ParameterCacheEntry entry)>? usedEntries = null;
			if (_parameterEntries != null && knownParameters != null)
				usedEntries = _parameterEntries.Where(e => knownParameters.Exists(p => p.AccessorId == e.Key)).Select(e => e.Value).ToList();

			var compared = new ComparedAccessors(MainExpression, Expression.PropertyOrField(RootPath, nameof(IQueryExpressions.MainExpression)), DynamicAccessors?.Values);

			if (usedEntries != null)
			{
				foreach (var (paramExpr, entry) in usedEntries)
				{
					compared.Roots.Add(paramExpr);
					compared.Roots.Add(entry.ClientValueGetter);

					if (_composedSources != null && _composedSources.TryGetValue(paramExpr, out var parts))
						compared.Roots.UnionWith(parts);
				}
			}

			if (_duplicateParametersCheck != null)
			{
				foreach (var (main, other) in _duplicateParametersCheck.Values)
				{
					compared.Roots.Add(main);
					compared.Roots.Add(other);
				}
			}

			if (_byValueCompare != null)
			{
				foreach (var (_, accessor, source) in _byValueCompare)
				{
					compared.Roots.Add(accessor);

					// A translator's synthesized accessor is not in the query tree; the node it reads is.
					if (source != null)
						compared.Roots.Add(source);
				}
			}

			if (sqlValueCompares != null)
			{
				// The accessor carries the column's conversions, so the query tree holds its source node instead.
				foreach (var (_, accessor, source) in sqlValueCompares)
				{
					compared.Roots.Add(accessor);
					compared.Roots.Add(source);

					// A source the builder composed (merged client conditions) is not in the query tree; its parts are.
					if (_composedSources != null && _composedSources.TryGetValue(source, out var parts))
						compared.Roots.UnionWith(parts);
				}
			}

			if (usedEntries is { Count: > 0 })
			{
				{
					parameterAccessors = new List<ParameterAccessor>(usedEntries.Count);
					foreach (var (paramExpr, entry) in usedEntries)
					{
						var sqlParameter = knownParameters!.First(p => p.AccessorId == entry.ParameterId);

						var clientValueGetterExpr = PrepareParameterAccessor(dc, entry.ClientValueGetter, nonComparable, compared);
						var clientToProviderConverterExpr = PrepareExpressionAccessors(dc, entry.ClientToProviderConverter, nonComparable);
						var itemAccessorExpr = PrepareExpressionAccessors(dc, entry.ItemAccessor, nonComparable);
						var dbDataTypeAccessorExpr = PrepareExpressionAccessors(dc, entry.DbDataTypeAccessor, nonComparable);

						var clientValueGetterLambda = Expression.Lambda<Func<IQueryExpressions, IDataContext?, object?[]?, SqlCommandExecutionContext?, object?>>(clientValueGetterExpr.EnsureType<object>(),
							ExpressionBuilder.QueryExpressionContainerParam, ExpressionConstants.DataContextParam, ExpressionBuilder.ParametersParam, ExpressionBuilder.ExecutionContextParam);

						var clientValueGetter = clientValueGetterLambda.CompileExpression();

						Func<object?,object?>?    clientToProviderConverter = null;
						Func<object?,object?>?    itemAccessor              = null;
						Func<object?,DbDataType>? dbDataTypeAccessor        = null;

						if (clientToProviderConverterExpr != null)
						{
							var clientToProviderConverterLambda = Expression.Lambda<Func<object?, object?>>(clientToProviderConverterExpr.EnsureType<object>(), ParametersContext.ItemParameter);
							clientToProviderConverter = clientToProviderConverterLambda.CompileExpression();
						}

						if (itemAccessorExpr != null)
						{
							var itemAccessorLambda = Expression.Lambda<Func<object?, object?>>(itemAccessorExpr.EnsureType<object>(), ParametersContext.ItemParameter);
							itemAccessor = itemAccessorLambda.CompileExpression();
						}

						if (dbDataTypeAccessorExpr != null)
						{
							var dbDataTypeAccessorLambda = Expression.Lambda<Func<object?, DbDataType>>(dbDataTypeAccessorExpr.EnsureType<DbDataType>(), ParametersContext.ItemParameter);
							dbDataTypeAccessor = dbDataTypeAccessorLambda.CompileExpression();
						}

						var accessor = new ParameterAccessor(
							entry.ParameterId,
							clientValueGetter,
							clientToProviderConverter,
							itemAccessor,
							dbDataTypeAccessor,
							sqlParameter)
#if DEBUG
							{
								AccessorExpr = clientValueGetterLambda,
							}
#endif
							;

						parameterAccessors.Add(accessor);
					}
				}
			}

			List<DynamicExpressionInfo>? dynamicAccessors     = null;
			List<DependentValueCheck>?   dependentValueChecks = null;

			var replacements = new Dictionary<Expression, ConstantPlaceholderExpression>();

			if (DynamicAccessors != null)
			{
				var runtimeExpressions = new RuntimeExpressionsContainer(parameterExpressions.MainExpression);
				dynamicAccessors = new List<DynamicExpressionInfo>(DynamicAccessors.Count);

				foreach (var da in DynamicAccessors.Values)
				{
					runtimeExpressions.AddExpression(da.ExpressionId, da.Used);

					AddDependentValueChecks(dc, da.Used, nonComparable, ref dependentValueChecks);

					var replaced = ReplaceParameterizedAndClosures(da.Used, nonComparable, replacements, dc.MappingSchema);

					dynamicAccessors.Add(da with { Used = replaced });
				}

				parameterExpressions = runtimeExpressions;
			}

			List<ValueCompareFunc>? comparisionFunctions = null;

			if (_duplicateParametersCheck != null)
			{
				foreach (var (main, other) in _duplicateParametersCheck.Values)
				{
					var mainValueExpr  = PrepareParameterAccessor(dc, main, nonComparable, compared);
					var otherValueExpr = PrepareParameterAccessor(dc, other, nonComparable, compared);

					comparisionFunctions ??= [];
					comparisionFunctions.Add(BuildValueComparison(mainValueExpr, otherValueExpr));
				}
			}

			if (_byValueCompare != null)
			{
				foreach (var (value, accessor, _) in _byValueCompare)
				{
					var otherValueExpr = PrepareComparedAccessor(dc, accessor, nonComparable, compared);

					comparisionFunctions ??= [];
					comparisionFunctions.Add(BuildValueComparison(ValueConstant(value, otherValueExpr.Type), otherValueExpr));
				}
			}

			void AddSqlValueCompare(Expression accessor)
			{
				var otherValueExpr = PrepareComparedAccessor(dc, accessor, nonComparable, compared);

				comparisionFunctions ??= [];
				comparisionFunctions.Add(BuildValueComparison(ValueConstant(evaluator.Evaluate(accessor), otherValueExpr.Type), otherValueExpr));
			}

			if (sqlValueCompares != null)
			{
				foreach (var (_, accessor, _) in sqlValueCompares)
					AddSqlValueCompare(accessor);
			}

			if (_bySqlValueCompare != null)
			{
				// A value folded out of the SQL still decided its shape. CanBeConstant admits only values the key determines,
				// unless another use (a parameter, the projection) took one of its constants out of the key. A bare constant
				// is read by that use itself.
				foreach (var (value, accessor, _) in _bySqlValueCompare)
				{
					if (sqlValues?.Contains(value) == true || accessor.Unwrap() is ConstantExpression)
						continue;

					if (accessor.Find(nonComparable, static (set, e) => e is ConstantExpression && set.Contains(e)) != null)
						AddSqlValueCompare(accessor);
				}
			}

			if (compared.PositionCompares != null)
			{
				foreach (var (first, other) in compared.PositionCompares)
				{
					comparisionFunctions ??= [];
					comparisionFunctions.Add(BuildValueComparison(first, other));
				}
			}

			AddDependentValueChecks(dc, MainExpression, nonComparable, ref dependentValueChecks);

			var mainExpression = ReplaceParameterizedAndClosures(MainExpression, nonComparable, replacements, dc.MappingSchema);
			var compareInfo    = new QueryCacheCompareInfo(mainExpression, dynamicAccessors, comparisionFunctions, dependentValueChecks);

			return (compareInfo, parameterAccessors, parameterExpressions);
		}

		static Expression ValueConstant(object? value, Type type)
		{
			return value != null && value.GetType() == type
				? Expression.Constant(value, type)
				: Expression.Constant(value);
		}

		/// <summary>
		/// Compiles the comparison of a value the query was built with against the current one. Two values of one type with
		/// a known value equality (see <see cref="HasPlainValueEquality"/>) are compared with
		/// <see cref="EqualityComparer{T}.Default"/>, which does not box them; anything else goes through
		/// <see cref="ExpressionEqualityComparer.CompareValues"/> (sequences by content, queryables as opaque, other values
		/// by <see cref="object.Equals(object)"/>).
		/// </summary>
		static ValueCompareFunc BuildValueComparison(Expression main, Expression other)
		{
			Expression body;

			if (main.Type == other.Type && HasPlainValueEquality(main.Type))
				body = Expression.Call(_valuesEqualMethod.MakeGenericMethod(main.Type), main, other);
			else
				body = Expression.Call(_compareValuesMethod, main.EnsureType<object>(), other.EnsureType<object>());

			// IQueryExpressions queryExpressions, IDataContext dataContext, object?[]? compiledParameters
			return Expression.Lambda<ValueCompareFunc>(body, ExpressionBuilder.QueryExpressionContainerParam, ExpressionConstants.DataContextParam,
					ExpressionBuilder.ParametersParam)
				.CompileExpression();
		}

		// Types whose IEquatable<T>.Equals agrees with Equals(object), so the typed comparison gives the result
		// CompareValues gives. A user struct may implement the two differently, and must keep the old comparison.
		static bool HasPlainValueEquality(Type type)
		{
			type = Nullable.GetUnderlyingType(type) ?? type;

			if (type.IsPrimitive || type.IsEnum)
				return true;

			return type == typeof(decimal)
				|| type == typeof(DateTime)
				|| type == typeof(DateTimeOffset)
				|| type == typeof(TimeSpan)
				|| type == typeof(Guid)
#if SUPPORTS_DATEONLY
				|| type == typeof(DateOnly)
				|| type == typeof(TimeOnly)
#endif
				;
		}

		static bool ValuesEqual<TValue>(TValue value1, TValue value2)
		{
			return EqualityComparer<TValue>.Default.Equals(value1, value2);
		}

		static readonly System.Reflection.MethodInfo _valuesEqualMethod   = MemberHelper.MethodOfGeneric<int>(v => ValuesEqual(v, v));
		static readonly System.Reflection.MethodInfo _compareValuesMethod = MemberHelper.MethodOf(() => ExpressionEqualityComparer.CompareValues(null, null));

		/// <summary>
		/// A <see cref="SqlQueryDependentAttribute"/> argument selects the query by its value. The cached tree does not
		/// compare one that becomes a placeholder - a collection the mapping schema does not treat as scalar, an object, a
		/// value a parameter reads - and compares a collection it keeps by reference first, which misses a change made in
		/// place. Such an argument is checked against a copy of the value the query was built for instead.
		/// </summary>
		void AddDependentValueChecks(IDataContext dc, Expression expression, HashSet<Expression> nonComparable, ref List<DependentValueCheck>? checks)
		{
			var found = new List<(ConstantExpression argument, SqlQueryDependentAttribute attribute)>();

			expression.Visit((nonComparable, mappingSchema: dc.MappingSchema, found), static (ctx, e) =>
			{
				if (e is not MethodCallExpression mc)
					return;

				var attributes = SqlQueryDependentAttributeHelper.GetQueryDependentAttributes(mc.Method);

				if (attributes == null)
					return;

				for (var i = 0; i < mc.Arguments.Count; i++)
				{
					if (attributes[i] is { } attribute
						&& mc.Arguments[i] is ConstantExpression { Value: not null } argument
						&& (IsCollection(argument.Value) || ctx.nonComparable.Contains(argument) || ExpressionCacheHelpers.ShouldRemoveConstantFromCache(argument, ctx.mappingSchema)))
					{
						ctx.found.Add((argument, attribute));
					}
				}
			});

			foreach (var (argument, attribute) in found)
			{
				var currentExpr = PrepareExpressionAccessors(dc, argument, nonComparable).EnsureType<object>();

				var current = Expression.Lambda<ValueAccessorFunc>(currentExpr, ExpressionBuilder.QueryExpressionContainerParam, ExpressionConstants.DataContextParam,
						ExpressionBuilder.ParametersParam)
					.CompileExpression();

				checks ??= [];
				checks.Add(new DependentValueCheck(GetDependentValueSnapshot(argument.Value!, attribute), current, attribute));
			}
		}

		// Not a query: copying one would run it.
		static bool IsCollection(object value)
		{
			return value is IEnumerable and not string and not IQueryable;
		}

		// A custom ObjectsEqual gets a collection other than an array itself, as it may expect its type.
		static object GetDependentValueSnapshot(object value, SqlQueryDependentAttribute attribute)
		{
			return value is Array || !HasCustomObjectsEqual(attribute.GetType())
				? GetValueSnapshot(value)!
				: value;
		}

		static readonly ConcurrentDictionary<Type, bool> _customObjectsEqual = new();

		static bool HasCustomObjectsEqual(Type attributeType)
		{
			return _customObjectsEqual.GetOrAdd(attributeType, static type =>
				type.GetMethodEx(nameof(SqlQueryDependentAttribute.ObjectsEqual), BindingFlags.Public | BindingFlags.Instance, typeof(object), typeof(object))!
					.DeclaringType != typeof(SqlQueryDependentAttribute));
		}

		// The caller may change a collection in place after the build, so a comparison keeps a copy: an array of the same
		// type, any other collection as an object array, which is compared by content.
		static object? GetValueSnapshot(object? value)
		{
			if (value is Array array)
				return array.Clone();

			if (value != null && IsCollection(value))
				return ((IEnumerable)value).Cast<object?>().ToArray();

			return value;
		}

		/// <summary>
		/// Prepares the accessor of a by-value compare. Only constants the key would not compare by value leave the key: a
		/// derived value such as <c>c == null</c> can be equal for constants that shaped the SQL differently, and the key
		/// matches an equal scalar by value anyway.
		/// </summary>
		Expression PrepareComparedAccessor(IDataContext dc, Expression accessor, HashSet<Expression> nonComparable, ComparedAccessors compared)
		{
			var replaced = new HashSet<Expression>();
			var prepared = PrepareExpressionAccessors(dc, accessor, replaced);

			foreach (var e in replaced)
			{
				var constant = (ConstantExpression)e;

				if (ExpressionCacheHelpers.IsComparedByValueInKey(constant, dc.MappingSchema))
					continue;

				if (!ExpressionCacheHelpers.ShouldRemoveConstantFromCache(constant, dc.MappingSchema))
				{
					// A kept collection is compared by reference in the key. A use outside every compare (a dependent or
					// extension argument, a LINQ-level fold) relies on that, so it stays in the key: at worst a miss.
					if (compared.IsUsedOutside(e))
						continue;

					// The compare reads the node's first position only; the key no longer sees that the others hold it.
					compared.ComparePositions(e);
				}

				nonComparable.Add(e);
			}

			return prepared;
		}

		/// <summary>
		/// Prepares a parameter accessor. Its constants leave the key, since the parameter reads them on every run, except a
		/// kept collection another use relies on the key to compare; a shared collection read at its first position only gets
		/// its other positions compared.
		/// </summary>
		Expression PrepareParameterAccessor(IDataContext dc, Expression accessor, HashSet<Expression> nonComparable, ComparedAccessors compared)
		{
			var replaced = new HashSet<Expression>();
			var prepared = PrepareExpressionAccessors(dc, accessor, replaced);

			foreach (var e in replaced)
			{
				var constant = (ConstantExpression)e;

				if (!ExpressionCacheHelpers.ShouldRemoveConstantFromCache(constant, dc.MappingSchema) && !ExpressionCacheHelpers.IsComparedByValueInKey(constant, dc.MappingSchema))
				{
					if (compared.IsUsedOutside(e))
						continue;

					compared.ComparePositions(e);
				}

				nonComparable.Add(e);
			}

			return prepared;
		}

		sealed class ComparedAccessors(Expression mainExpression, Expression mainPath, IEnumerable<DynamicExpressionInfo>? dynamicAccessors)
		{
			public readonly HashSet<Expression> Roots = [];

			public List<(Expression first, Expression other)>? PositionCompares;

			HashSet<Expression>?                     _usedOutside;
			Dictionary<Expression, List<Expression>>? _positions;
			HashSet<Expression>?                     _positionsCompared;

			public void ComparePositions(Expression constant)
			{
				if (_positions == null)
				{
					_positions = new();

					// The same walk as GetExpressionAccessors, which keeps only the first position of a node.
					mainExpression.Path(mainPath, _positions, static (positions, e, p) =>
					{
						if (e is ConstantExpression { Value: IEnumerable and not string })
						{
							if (!positions.TryGetValue(e, out var paths))
								positions.Add(e, paths = []);

							paths.Add(Expression.Property(p, ReflectionHelper.Constant.Value));
						}
					});
				}

				if (!_positions.TryGetValue(constant, out var found) || found.Count < 2 || !(_positionsCompared ??= []).Add(constant))
					return;

				for (var i = 1; i < found.Count; i++)
					(PositionCompares ??= []).Add((found[0], found[i]));
			}

			public bool IsUsedOutside(Expression constant)
			{
				if (_usedOutside == null)
				{
					_usedOutside = [];

					var ctx = (roots: Roots, usedOutside: _usedOutside);

					mainExpression.Visit(ctx, Walk);

					// A query filter or association expansion is a separate tree, and a placeholder in it hides a use there too.
					if (dynamicAccessors != null)
					{
						foreach (var da in dynamicAccessors)
							da.Used.Visit(ctx, Walk);
					}

					static bool Walk((HashSet<Expression> roots, HashSet<Expression> usedOutside) ctx, Expression e)
					{
						if (ctx.roots.Contains(e))
							return false;

						if (e is ConstantExpression { Value: IEnumerable and not string })
							ctx.usedOutside.Add(e);

						return true;
					}
				}

				return _usedOutside.Contains(constant);
			}
		}

		/// <summary>
		/// Registers parameter which is used in non-query operation and not present in result SQL. Like handling Skip in Providers which do not support it.
		/// </summary>
		/// <param name="parameter"></param>
		public void RegisterNonQueryParameter(SqlParameter parameter)
		{
			_nonQueryParameters ??= new();
			_nonQueryParameters.Add(parameter);
		}

		bool _cteConstantsPatternRegistered;

		/// <summary>
		/// Registers the constants pattern of CTE-defining calls (see <see cref="CteConstantsPattern"/>) once: the cache
		/// manager outlives a builder retry and is finalized more than once per build.
		/// </summary>
		public void RegisterCteConstantsPattern()
		{
			if (_cteConstantsPatternRegistered)
				return;

			_cteConstantsPatternRegistered = true;

			if (CteConstantsPattern.TryCreate(MainExpression, Expression.PropertyOrField(RootPath, nameof(IQueryExpressions.MainExpression)), out var accessor, out var pattern))
				MarkAsValue(accessor, pattern);
		}

		/// <summary>
		/// Registers expression as value. It will be replaced with constant placeholder during cache comparison.
		/// </summary>
		/// <param name="expression"></param>
		public void MarkAsValue(Expression expression, object? currentValue, Expression? source = null)
		{
			_byValueCompare ??= new();
			_byValueCompare.Add((GetValueSnapshot(currentValue), expression, source));
		}

		public void RegisterSqlValue(Expression constantExpr, SqlValue value, Expression source)
		{
			_bySqlValueCompare ??= new();
			_bySqlValueCompare.Add((value, constantExpr, source));
		}

		public void RegisterComposedSource(Expression composed, List<Expression> parts)
		{
			_composedSources ??= new();
			_composedSources[composed] = parts;
		}

	}
}
