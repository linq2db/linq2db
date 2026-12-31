using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Internal.Cache;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Interceptors;
using LinqToDB.Internal.Linq.Builder;
using LinqToDB.Internal.SqlProvider;

namespace LinqToDB.Internal.Linq
{
	sealed class CompiledTable<T> : ICompiledQuerySource<T>
		where T : notnull
	{
		public CompiledTable(Expression expression, int[] dependentArgumentIndexes)
		{
			_expression               = expression;
			_dependentArgumentIndexes = dependentArgumentIndexes;
		}

		readonly Expression _expression;

		// Grows when a build reports a slot the pre-expose scan could not see - expansion is recursive, so a
		// dependent position can appear only after several rewrites. Written under _learnLock, read unlocked.
		volatile int[] _dependentArgumentIndexes;

		readonly Lock _learnLock = new();

		// Whether a query built here has dynamic accessors to ask again: most have none, and Create then needs one cache
		// lookup only.
		volatile bool _hasStatefulAccessors;

		// Expose materialises a [SqlQueryDependent] argument read from the argument array, so the cached query
		// belongs to those values and not just to this fold site.
		static DependentArgumentValues GetDependentArgumentValues(int[] indexes, object?[] parameterValues)
		{
			if (indexes.Length == 0)
				return DependentArgumentValues.None;

			var values = new object?[indexes.Length];

			for (var i = 0; i < values.Length; i++)
				values[i] = parameterValues[indexes[i]];

			return new DependentArgumentValues(values);
		}

		public bool HasDependentArguments => _dependentArgumentIndexes.Length != 0;

		public Query<T> GetInfo(IDataContext dataContext, object?[] parameterValues, out IQueryExpressions expressions)
		{
			for (;;)
			{
				var indexes = _dependentArgumentIndexes;
				var query   = GetInfo(dataContext, parameterValues, indexes, out var unseenSlots, out expressions);

				if (unseenSlots == null)
					return query;

				lock (_learnLock)
					_dependentArgumentIndexes = Union(_dependentArgumentIndexes, unseenSlots);
			}
		}

		// Queries kept for one cache key, which does not tell apart what query interceptors, filter functions and association
		// members return: contexts that need different queries each keep their own instead of rebuilding on every switch. As
		// many as the query cache keeps in a bucket.
		const int MaxQueriesPerKey = 16;

		IStructuralEquatable GetCacheKey(IDataContext dataContext, DependentArgumentValues dependent)
		{
			return
				(
					operation: "CT",
					configurationID: dataContext.ConfigurationID,
					// Identity of this fold site, not a structural comparison: the cache is global per T,
					// and one compiled query can fold more than one table of the same type.
					table      : this,
					queryFlags : dataContext.GetQueryFlags(),
					dependent  : dependent
				);
		}

		Query<T> GetInfo(IDataContext dataContext, object?[] parameterValues, int[] indexes, out int[]? unseenSlots, out IQueryExpressions expressions)
		{
			var dependent = GetDependentArgumentValues(indexes, parameterValues);
			var cacheKey  = GetCacheKey(dataContext, dependent);

			QueryRunner.Cache<T>.QueryCache.TryGetValue(cacheKey, out var cached);

			if (cached != null)
			{
				// Queries of one key share the exposed tree: the dynamic accessors and the compared values tell them apart.
				var dynamicAccessorResults = new QueryCacheCompareInfo.DynamicAccessorResults(memoize: cached.Length > 1);

				foreach (var candidate in cached)
				{
					if (candidate.TryReuse(dataContext, parameterValues, ref dynamicAccessorResults, out expressions))
					{
						unseenSlots = null;

						return candidate;
					}
				}
			}

			// Built outside the cache on purpose. Routing this through GetOrCreate publishes the entry before
			// its key can be checked against what the build materialised, and a thread hitting it in that window
			// would run this query for its own argument values.
			var query = BuildQuery(dataContext, parameterValues, out var materializedSlots);

			expressions = query.CompiledExpressions!;

			if (!IsCovered(materializedSlots, indexes))
			{
				// A slot the pre-expose scan could not see took part in the build, so this key cannot tell two
				// argument values apart. Nothing is published - the caller widens the key and comes back.
				unseenSlots = materializedSlots;

				return query;
			}

			// Newest first; the oldest drops out past the limit. A concurrent publish for the same key may drop the other
			// thread's query, which only costs a rebuild.
			var count   = cached == null ? 0 : Math.Min(cached.Length, MaxQueriesPerKey - 1);
			var queries = new Query<T>[count + 1];

			queries[0] = query;

			if (count > 0)
				Array.Copy(cached!, 0, queries, 1, count);

			// Published under a copy of the arguments: a call finds these queries by the values the key holds, which a collection
			// changed in place would alter, and the cache keeps the key of an entry it updates.
			using (var entry = QueryRunner.Cache<T>.QueryCache.CreateEntry(GetCacheKey(dataContext, dependent.Snapshot())))
			{
				entry.SlidingExpiration = dataContext.Options.LinqOptions.CacheSlidingExpirationOrDefault;
				entry.Size              = queries.Length;
				entry.Value             = queries;
			}

			unseenSlots = null;

			return query;
		}

		Query<T> BuildQuery(IDataContext dataContext, object?[] parameterValues, out int[] materializedSlots)
		{
			var optimizationContext = new ExpressionTreeOptimizationContext(dataContext);
			var exposed = ExpressionBuilder.ExposeExpression(_expression, dataContext,
				optimizationContext, parameterValues, optimizeConditions : false, compactBinary : true,
				out materializedSlots);

			var query             = new Query<T>(dataContext);
			var expressions       = (IQueryExpressions)new RuntimeExpressionsContainer(exposed);
			var parametersContext = new ParametersContext(expressions, optimizationContext, dataContext);

			var validateSubqueries = !ExpressionBuilder.NeedsSubqueryValidation(dataContext);
			query = new ExpressionBuilder(query, validateSubqueries, optimizationContext, parametersContext, dataContext, exposed, parameterValues)
				.Build<T>(ref expressions);

			if (query.ErrorExpression != null)
			{
				if (!validateSubqueries)
				{
					query = new Query<T>(dataContext);

					query = new ExpressionBuilder(query, true, optimizationContext, parametersContext, dataContext, exposed, parameterValues)
						.Build<T>(ref expressions);
				}

				if (query.ErrorExpression != null)
					throw query.ErrorExpression.CreateException();
			}

			query.CompiledExpressions = expressions;
			query.CompiledSource      = this;

			if (query.CompareInfo is { HasStatefulAccessors: true })
				_hasStatefulAccessors = true;

			return query;
		}

		static bool IsCovered(int[] materializedSlots, int[] indexes)
		{
			foreach (var slot in materializedSlots)
				if (Array.IndexOf(indexes, slot) < 0)
					return false;

			return true;
		}

		static int[] Union(int[] indexes, int[] materializedSlots)
		{
			var union = new List<int>(indexes);

			foreach (var slot in materializedSlots)
				if (!union.Contains(slot))
					union.Add(slot);

			union.Sort();

			return union.ToArray();
		}

		public IQueryable<T> Create(object[] parameters)
		{
			var db = (IDataContext)parameters[0];

			// What the dynamic accessors return may differ by the time the IQueryable is enumerated: a kept query only
			// lends its tree here, and without expressions handed over the first enumeration resolves the query.
			if ((_hasStatefulAccessors || db.HasUntrustedQueryInterceptor()) && TryGetKept(db, parameters, out var kept))
			{
				return new Table<T>(db, kept.CompiledExpressions!.MainExpression)
				{
					Info       = kept,
					Parameters = parameters,
				};
			}

			var query = GetInfo(db, parameters, out var expressions);

			// The exposed tree, not _expression: Info carries parameter accessors built against it, and a
			// pre-set Info makes ExpressionQuery skip the expose that would otherwise reconcile the two.
			return new Table<T>(db, expressions.MainExpression)
			{
				Info                = query,
				Parameters          = parameters,
				CompiledExpressions = expressions,
			};
		}

		// The newest query kept for the cache key of this call, not checked against the context.
		bool TryGetKept(IDataContext dataContext, object?[] parameterValues, [NotNullWhen(true)] out Query<T>? query)
		{
			QueryRunner.Cache<T>.QueryCache.TryGetValue(GetCacheKey(dataContext, GetDependentArgumentValues(_dependentArgumentIndexes, parameterValues)), out var cached);

			query = cached?[0];

			return query != null;
		}

		public T Execute(object[] parameters)
		{
			var db    = (IDataContext)parameters[0];
			var query = GetInfo(db, parameters, out var expressions);

			query.ThrowIfQueryBatchHasQueryHints(db);

			using var transaction = query.StartLoadTransaction(db);

			// A batch combines its statements on the eager element path, as ExpressionQuery runs it.
			if (query.CombinedCommandsRequested && query.GetEagerElement != null)
			{
				var eagerValue = (T)query.GetEagerElement(db, expressions, parameters)!;

				transaction?.Complete();

				return eagerValue;
			}

			// A compiled query always carries its argument array, so InitHarvesters returns a context even when the
			// query has no eager-load harvesters - the mapper and parameter accessors read the compiled args from it.
			var context = query.InitHarvesters(db, expressions, parameters);

			var value = (T)query.GetElement(db, expressions, context)!;

			transaction?.Complete();

			return value;
		}

		public async Task<T> ExecuteAsync(object[] parameters, CancellationToken cancellationToken)
		{
			var db    = (IDataContext)parameters[0];
			var query = GetInfo(db, parameters, out var expressions);

			query.ThrowIfQueryBatchHasQueryHints(db);
			query.ThrowIfQueryBatchIsCancelled(cancellationToken);

			var transaction = await query.StartLoadTransactionAsync(db, cancellationToken).ConfigureAwait(false);
			await using var tr = (transaction ?? EmptyIAsyncDisposable.Instance).ConfigureAwait(false);

			if (query.CombinedCommandsRequested && query.GetEagerElementAsync != null)
			{
				var eagerValue = (T)(await query.GetEagerElementAsync(db, expressions, parameters, cancellationToken).ConfigureAwait(false))!;

				if (transaction != null)
					await transaction.CompleteAsync(cancellationToken).ConfigureAwait(false);

				return eagerValue;
			}

			var context = await query.InitHarvestersAsync(db, expressions, parameters, cancellationToken).ConfigureAwait(false);

			var value = (T)(await query.GetElementAsync(db, expressions, context, cancellationToken).ConfigureAwait(false))!;

			if (transaction != null)
				await transaction.CompleteAsync(cancellationToken).ConfigureAwait(false);

			return value;
		}
	}
}
