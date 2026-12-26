using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Data.Common;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using JetBrains.Annotations;

using LinqToDB.Data;
using LinqToDB.Data.RetryPolicy;
using LinqToDB.DataProvider;
using LinqToDB.Interceptors;
using LinqToDB.Linq;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;

// ReSharper disable once CheckNamespace
namespace LinqToDB
{
	/// <summary>
	/// Set of extensions for <see cref="DataOptions"/>.
	/// </summary>
	[PublicAPI]
	public static partial class DataOptionsExtensions
	{
		#region LinqOptions

		/// <summary>
		/// Controls how group data for LINQ queries ended with GroupBy will be loaded:
		/// - if <see langword="true"/> - group data will be loaded together with main query, resulting in 1 + N queries, where N - number of groups;
		/// - if <see langword="false"/> - group data will be loaded when you call enumerator for specific group <see cref="System.Linq.IGrouping{TKey, TElement}"/>.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		// TODO: Remove in v7
		[Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static LinqOptions WithPreloadGroups(this LinqOptions options, bool preloadGroups)
		{
			return options;
		}

		/// <summary>
		/// Controls behavior of <c>linq2db</c> when there is no updateable fields in Update query:
		/// - if <see langword="true"/> - query not executed and Update operation returns 0 as number of affected records;
		/// - if <see langword="false"/> - <see cref="LinqToDBException"/> will be thrown.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithIgnoreEmptyUpdate(this LinqOptions options, bool ignoreEmptyUpdate)
		{
			return options with { IgnoreEmptyUpdate = ignoreEmptyUpdate };
		}

		/// <summary>
		/// Enables generation of test class for each LINQ query, executed while this option is enabled.
		/// This option could be useful for issue reporting, when you need to provide reproducible case.
		/// Test file will be placed to <c>linq2db</c> subfolder of temp folder and exact file path will be logged
		/// to data connection tracing infrastructure.
		/// See <see cref="DataConnection.TraceSwitch"/> for more details.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithGenerateExpressionTest(this LinqOptions options, bool generateExpressionTest)
		{
			return options with { GenerateExpressionTest = generateExpressionTest };
		}

		/// <summary>
		/// Enables logging of generated mapping expression to data connection tracing infrastructure.
		/// See <see cref="DataConnection.TraceSwitch"/> for more details.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithTraceMapperExpression(this LinqOptions options, bool traceMapperExpression)
		{
			return options with { TraceMapperExpression = traceMapperExpression };
		}

		/// <summary>
		/// Controls behavior, when LINQ query chain contains multiple <see cref="System.Linq.Queryable.OrderBy{TSource, TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> or <see cref="System.Linq.Queryable.OrderByDescending{TSource, TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> calls:
		/// <list type="bullet">
		/// <item>if <see langword="true"/> - non-first OrderBy* call will be treated as ThenBy* call;</item>
		/// <item>if <see langword="false"/> - OrderBy* call will place sort specifications, added by previous OrderBy* and ThenBy* calls, after current call.</item>
		/// </list>
		/// Default value: <see langword="false"/>.
		/// <para>
		/// Example:
		/// <code>
		/// query.OrderBy(r => r.FirstName).OrderBy(r => r.LastName)
		/// 
		/// // <c><paramref name="concatenateOrderBy"/>=true</c> - non-first OrderBy* calls treated as ordering continuation (non-standard)
		/// ORDER BY p.FIRST_NAME, p.LAST_NAME
		/// 
		/// // <c><paramref name="concatenateOrderBy"/>=false</c> - last OrderBy* calls have higher priority like they should per API documentation
		/// ORDER BY p.LAST_NAME, p.FIRST_NAME
		/// 
		/// // to completely discard old sort specification, use <see cref="LinqExtensions.RemoveOrderBy{TSource}(System.Linq.IQueryable{TSource})"/> API:
		/// query.OrderBy(r => r.FirstName).RemoveOrderBy().OrderBy(r => r.LastName)
		/// 
		/// // for any <paramref name="concatenateOrderBy"/> value will produce
		/// ORDER BY p.LAST_NAME
		/// </code>
		/// </para>
		/// </summary>
		[Pure]
		public static LinqOptions WithConcatenateOrderBy(this LinqOptions options, bool concatenateOrderBy)
		{
			return options with { ConcatenateOrderBy = concatenateOrderBy };
		}

		/// <summary>
		/// Controls behavior, when LINQ query chain contains multiple
		/// <see cref="System.Linq.Queryable.OrderBy          {TSource,TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> or
		/// <see cref="System.Linq.Queryable.OrderByDescending{TSource,TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> calls:
		/// - if <see langword="true"/> - non-first OrderBy* call will be treated as ThenBy* call;
		/// - if <see langword="false"/> - OrderBy* call will discard sort specifications, added by previous OrderBy* and ThenBy* calls.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		// TODO: Remove in v7
		[Obsolete("This API was renamed to WithConcatenateOrderBy. Compatibility alias will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static LinqOptions WithDoNotClearOrderBys(this LinqOptions options, bool doNotClearOrderBys)
		{
			return options with { ConcatenateOrderBy = doNotClearOrderBys };
		}

		/// <summary>
		/// If enabled, <c>linq2db</c> will try to reduce number of generated SQL JOINs for LINQ query.
		/// Attempted optimizations:
		/// - removes duplicate joins by unique target table key;
		/// - removes self-joins by unique key;
		/// - removes left joins if joined table is not used in query.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithOptimizeJoins(this LinqOptions options, bool optimizeJoins)
		{
			return options with { OptimizeJoins = optimizeJoins };
		}

		/// <summary>
		/// If set to <see cref="CompareNulls.LikeClr" /> nullable fields would be checked for <c>IS NULL</c> in Equal/NotEqual comparisons.
		/// If set to <see cref="CompareNulls.LikeSql" /> comparisons are compiled straight to equivalent SQL operators,
		/// which consider nulls values as not equal.
		/// <see cref="CompareNulls.LikeSqlExceptParameters" /> is a backward compatible option that works mostly as <see cref="CompareNulls.LikeSql" />,
		/// but sniffs parameters value and changes = into <c>IS NULL</c> when parameters are null.
		/// Comparisons to literal null are always compiled into <c>IS NULL</c>.
		/// This affects: Equal, NotEqual, Not Contains
		/// Default value: <see cref="CompareNulls.LikeClr" />.
		/// </summary>
		/// <example>
		/// <code>
		/// public class MyEntity
		/// {
		///     public int? Value;
		/// }
		///
		/// db.MyEntity.Where(e => e.Value != 10)
		///
		/// from e1 in db.MyEntity
		/// join e2 in db.MyEntity on e1.Value equals e2.Value
		/// select e1
		///
		/// var filter = new [] {1, 2, 3};
		/// db.MyEntity.Where(e => ! filter.Contains(e.Value))
		/// </code>
		///
		/// Would be converted to next queries under <see cref="CompareNulls.LikeClr" />:
		/// <code>
		/// SELECT Value FROM MyEntity WHERE Value IS NULL OR Value != 10
		///
		/// SELECT e1.Value
		/// FROM MyEntity e1
		/// INNER JOIN MyEntity e2 ON e1.Value = e2.Value OR (e1.Value IS NULL AND e2.Value IS NULL)
		///
		/// SELECT Value FROM MyEntity WHERE Value IS NULL OR NOT Value IN (1, 2, 3)
		/// </code>
		/// </example>
		[Pure]
		public static LinqOptions WithCompareNulls(this LinqOptions options, CompareNulls compareNulls)
		{
			return options with { CompareNulls = compareNulls };
		}

		[Pure]
		// TODO: Remove in v7
		[Obsolete("Use CompareNulls instead: true maps to LikeClr and false to LikeSqlExceptParameters. This option will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static LinqOptions WithCompareNullsAsValues(this LinqOptions options, bool compareNullsAsValues)
		{
			return options.WithCompareNulls(compareNullsAsValues ? CompareNulls.LikeClr : CompareNulls.LikeSqlExceptParameters);
		}

		/// <summary>
		/// Controls behavior of LINQ query, which ends with GroupBy call.
		/// - if <see langword="true"/> - <seealso cref="LinqToDBException"/> will be thrown for such queries;
		/// - if <see langword="false"/> - eager loading used.
		/// Default value: <see langword="true"/>.
		/// </summary>
		/// <remarks>
		/// <a href="https://github.com/linq2db/inq2db/issues/365">More details</a>.
		/// </remarks>
		[Pure]
		public static LinqOptions WithGuardGrouping(this LinqOptions options, bool guardGrouping)
		{
			return options with { GuardGrouping = guardGrouping };
		}

		/// <summary>
		/// With <see cref="ImplicitCollectionLoading.Throw"/>, an implicit eager load (a collection projected in a <c>Select</c> without
		/// being explicitly requested) throws <see cref="LinqToDBException"/> at build time. The guard is bypassed
		/// by an explicit <c>LoadWith</c>/<c>ThenLoad</c> (that collection only) or a root
		/// <c>WithUnionLoadStrategy</c>/<c>WithKeyedLoadStrategy</c>/<c>WithSeparateLoadStrategy</c> marker (whole
		/// query). Default: <see cref="ImplicitCollectionLoading.Allow"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithImplicitCollectionLoading(this LinqOptions options, ImplicitCollectionLoading implicitCollectionLoading)
		{
			return options with { ImplicitCollectionLoading = implicitCollectionLoading };
		}

		/// <summary>
		/// Sets the default <see cref="EagerLoadingStrategy"/> used for all LoadWith/ThenLoad eager-loading
		/// operations when no per-query strategy is set via <c>WithUnionLoadStrategy</c>, <c>WithKeyedLoadStrategy</c>, or <c>WithSeparateLoadStrategy</c>.
		/// Default: <see cref="EagerLoadingStrategy.Default"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithDefaultEagerLoadingStrategy(this LinqOptions options, EagerLoadingStrategy eagerLoadingStrategy)
		{
			return options with { DefaultEagerLoadingStrategy = eagerLoadingStrategy };
		}

		/// <summary>
		/// Used to disable LINQ expressions caching for queries.
		/// This cache reduces time, required for query parsing but have several side-effects:
		/// <para />
		/// - cached LINQ expressions could contain references to external objects as parameters, which could lead to memory leaks if those objects are not used anymore by other code
		/// <para />
		/// - cache access synchronization could lead to bigger latencies than it saves.
		/// <para />
		/// Default value: <see langword="false"/>.
		/// <para />
		/// It is not recommended to enable this option as it could lead to severe slowdown. Better approach will be
		/// to use <see cref="NoLinqCache"/> scope around queries, that produce severe memory leaks you need to fix.
		/// <para />
		/// <a href="https://github.com/linq2db/linq2db/issues/256">More details</a>.
		/// </summary>
		[Pure]
		public static LinqOptions WithDisableQueryCache(this LinqOptions options, bool disableQueryCache)
		{
			return options with { DisableQueryCache = disableQueryCache };
		}

		/// <summary>
		/// Specifies timeout when query will be evicted from cache since last execution of query.
		/// Default value is 1 hour.
		/// </summary>
		[Pure]
		public static LinqOptions WithCacheSlidingExpiration(this LinqOptions options, TimeSpan? cacheSlidingExpiration)
		{
			return options with { CacheSlidingExpiration = cacheSlidingExpiration };
		}

		/// <summary>
		/// Used to generate CROSS APPLY or OUTER APPLY if possible.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		// TODO: Remove in v7
		[Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static LinqOptions WithPreferApply(this LinqOptions options, bool preferApply)
		{
			return options;
		}

		/// <summary>
		/// Allows SQL generation to automatically transform
		/// <code>SELECT DISTINCT value FROM Table ORDER BY date</code>
		/// Into GROUP BY equivalent if syntax is not supported
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		// TODO: Remove in v7
		[Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static LinqOptions WithKeepDistinctOrdered(this LinqOptions options, bool keepDistinctOrdered)
		{
			return options;
		}

		/// <summary>
		/// Enables Take/Skip parameterization.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithParameterizeTakeSkip(this LinqOptions options, bool parameterizeTakeSkip)
		{
			return options with { ParameterizeTakeSkip = parameterizeTakeSkip };
		}

		/// <summary>
		/// If <see langword="true"/>, user could add new mappings to context mapping schems (<see cref="IDataContext.MappingSchema"/>).
		/// Otherwise, <see cref="LinqToDBException"/> will be generated on locked mapping schema edit attempt.
		/// It is not recommended to enable this option as it has performance implications.
		/// Proper approach is to create single <see cref="MappingSchema"/> instance once, configure mappings for it and use this <see cref="MappingSchema"/> instance for all context instances.
		/// </summary>
		[Pure]
		public static LinqOptions WithEnableContextSchemaEdit(this LinqOptions options, bool enableContextSchemaEdit)
		{
			return options with { EnableContextSchemaEdit = enableContextSchemaEdit };
		}

		/// <summary>
		/// Depending on this option <c>linq2db</c> generates different SQL for <c>sequence.Contains(value)</c>.<br/>
		/// <see langword="true"/> - <c>EXISTS (SELECT * FROM sequence WHERE sequence.key = value)</c>.<br/>
		/// <see langword="false"/> - <c>value IN (SELECT sequence.key FROM sequence)</c>.<br/>
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithPreferExistsForScalar(this LinqOptions options, bool preferExistsForScalar)
		{
			return options with { PreferExistsForScalar = preferExistsForScalar };
		}

		/// <summary>
		/// When enabled, computed expressions in the final projection are calculated on the client during
		/// materialization instead of being translated into additional SQL columns. Expressions that prefer or
		/// require server-side evaluation (for example, members or methods mapped with
		/// <see cref="Sql.ExpressionAttribute.PreferServerSide"/> or <see cref="Sql.ExpressionAttribute.ServerSideOnly"/>),
		/// and some members and methods with a built-in translation (for example, <c>Math.Max</c>, <c>Sql.Abs</c>,
		/// <c>Math.Truncate</c> and <c>Sql.Truncate</c>) are still translated to SQL.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithPreferClientCalculation(this LinqOptions options, bool preferClientCalculation)
		{
			return options with { PreferClientCalculation = preferClientCalculation };
		}

		/// <summary>
		/// Enables mapping expression to be compatible with <see cref="System.Data.CommandBehavior.SequentialAccess"/> behavior.
		/// Note that it doesn't switch linq2db to use <see cref="System.Data.CommandBehavior.SequentialAccess"/> behavior for
		/// queries, so this optimization could be used for <see cref="System.Data.CommandBehavior.Default"/> too.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithOptimizeForSequentialAccess(this LinqOptions options, bool optimizeForSequentialAccess)
		{
			return options with { OptimizeForSequentialAccess = optimizeForSequentialAccess };
		}

		/// <summary>
		/// Enables combined multi-statement execution: several statements of one logical operation are sent as a single
		/// database round-trip and their result sets read in order. Drives both eager loading (a main query plus its child
		/// collections collapse from N+1 round-trips to 1) and multi-step DML.
		/// <para>
		/// Enabling this is observable, not merely faster — see <see cref="LinqOptions.UseCombinedCommands"/> for what
		/// changes. A provider that does not report the required capabilities stays sequential regardless.
		/// </para>
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithCombinedCommands(this LinqOptions options, bool useCombinedCommands)
		{
			return options with { UseCombinedCommands = useCombinedCommands };
		}

		/// <summary>
		/// Selects the backend used for combined multi-statement execution: the ADO.NET <c>DbBatch</c> API when the
		/// provider supports it, or a single semicolon-concatenated command otherwise.
		/// <para>
		/// Has no effect where statements are not combined. Disabling it forces the
		/// concatenated command even on a batch-capable provider — see <see cref="LinqOptions.UseDbBatch"/> for the
		/// conditions under which the fallback is taken anyway.
		/// </para>
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithDbBatch(this LinqOptions options, bool useDbBatch)
		{
			return options with { UseDbBatch = useDbBatch };
		}

		/// <summary>
		/// Controls the transaction linq2db opens around an eager load, in which the main query and its child queries read
		/// the database. When disabled, no transaction is opened — see <see cref="LinqOptions.UseEagerLoadingTransaction"/>.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithEagerLoadingTransaction(this LinqOptions options, bool useEagerLoadingTransaction)
		{
			return options with { UseEagerLoadingTransaction = useEagerLoadingTransaction };
		}

		/// <summary>
		/// Sets the isolation level of the transaction opened around an eager load (see
		/// <see cref="LinqOptions.UseEagerLoadingTransaction"/>). When <see langword="null"/>, the data provider's default
		/// (<see cref="LinqToDB.Internal.SqlProvider.SqlProviderFlags.DefaultMultiQueryIsolationLevel"/>) is used.
		/// Default value: <see langword="null"/>.
		/// </summary>
		[Pure]
		public static LinqOptions WithEagerLoadingIsolationLevel(this LinqOptions options, IsolationLevel? eagerLoadingIsolationLevel)
		{
			return options with { EagerLoadingIsolationLevel = eagerLoadingIsolationLevel };
		}

		#endregion

		#region DataOptions.LinqOptions

		/// <summary>
		/// Controls how group data for LINQ queries ended with GroupBy will be loaded:
		/// - if <see langword="true"/> - group data will be loaded together with main query, resulting in 1 + N queries, where N - number of groups;
		/// - if <see langword="false"/> - group data will be loaded when you call enumerator for specific group <see cref="System.Linq.IGrouping{TKey, TElement}"/>.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		// TODO: Remove in v7
		[Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static DataOptions UsePreloadGroups(this DataOptions options, bool preloadGroups)
		{
			return options;
		}

		/// <summary>
		/// Controls behavior of <c>linq2db</c> when there is no updateable fields in Update query:
		/// - if <see langword="true"/> - query not executed and Update operation returns 0 as number of affected records;
		/// - if <see langword="false"/> - <see cref="LinqToDBException"/> will be thrown.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseIgnoreEmptyUpdate(this DataOptions options, bool ignoreEmptyUpdate)
		{
			return options.WithOptions<LinqOptions>(o => o with { IgnoreEmptyUpdate = ignoreEmptyUpdate });
		}

		/// <summary>
		/// Enables generation of test class for each LINQ query, executed while this option is enabled.
		/// This option could be useful for issue reporting, when you need to provide reproducible case.
		/// Test file will be placed to <c>linq2db</c> subfolder of temp folder and exact file path will be logged
		/// to data connection tracing infrastructure.
		/// See <see cref="DataConnection.TraceSwitch"/> for more details.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseGenerateExpressionTest(this DataOptions options, bool generateExpressionTest)
		{
			return options.WithOptions<LinqOptions>(o => o with { GenerateExpressionTest = generateExpressionTest });
		}

		/// <summary>
		/// Enables logging of generated mapping expression to data connection tracing infrastructure.
		/// See <see cref="DataConnection.TraceSwitch"/> for more details.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseTraceMapperExpression(this DataOptions options, bool traceMapperExpression)
		{
			return options.WithOptions<LinqOptions>(o => o with { TraceMapperExpression = traceMapperExpression });
		}

		/// <summary>
		/// Controls behavior, when LINQ query chain contains multiple <see cref="System.Linq.Queryable.OrderBy{TSource, TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> or <see cref="System.Linq.Queryable.OrderByDescending{TSource, TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> calls:
		/// <list type="bullet">
		/// <item>if <see langword="true"/> - non-first OrderBy* call will be treated as ThenBy* call;</item>
		/// <item>if <see langword="false"/> - OrderBy* call will place sort specifications, added by previous OrderBy* and ThenBy* calls, after current call.</item>
		/// </list>
		/// Default value: <see langword="false"/>.
		/// <para>
		/// Example:
		/// <code>
		/// query.OrderBy(r => r.FirstName).OrderBy(r => r.LastName)
		/// 
		/// // <c><paramref name="concatenateOrderBy"/>=true</c> - non-first OrderBy* calls treated as ordering continuation (non-standard)
		/// ORDER BY p.FIRST_NAME, p.LAST_NAME
		/// 
		/// // <c><paramref name="concatenateOrderBy"/>=false</c> - last OrderBy* calls have higher priority like they should per API documentation
		/// ORDER BY p.LAST_NAME, p.FIRST_NAME
		/// 
		/// // to completely discard old sort specification, use <see cref="LinqExtensions.RemoveOrderBy{TSource}(System.Linq.IQueryable{TSource})"/> API:
		/// query.OrderBy(r => r.FirstName).RemoveOrderBy().OrderBy(r => r.LastName)
		/// 
		/// // for any <paramref name="concatenateOrderBy"/> value will produce
		/// ORDER BY p.LAST_NAME
		/// </code>
		/// </para>
		/// </summary>
		[Pure]
		public static DataOptions UseConcatenateOrderBy(this DataOptions options, bool concatenateOrderBy)
		{
			return options.WithOptions<LinqOptions>(o => o with { ConcatenateOrderBy = concatenateOrderBy });
		}

		/// <summary>
		/// Controls behavior, when LINQ query chain contains multiple
		/// <see cref="System.Linq.Queryable.OrderBy          {TSource,TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> or
		/// <see cref="System.Linq.Queryable.OrderByDescending{TSource,TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> calls:
		/// - if <see langword="true"/> - non-first OrderBy* call will be treated as ThenBy* call;
		/// - if <see langword="false"/> - OrderBy* call will discard sort specifications, added by previous OrderBy* and ThenBy* calls.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		// TODO: Remove in v7
		[Obsolete("This API was renamed to UseConcatenateOrderBy. Compatibility alias will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static DataOptions UseDoNotClearOrderBys(this DataOptions options, bool doNotClearOrderBys)
		{
			return options.WithOptions<LinqOptions>(o => o with { ConcatenateOrderBy = doNotClearOrderBys });
		}

		/// <summary>
		/// If enabled, <c>linq2db</c> will try to reduce number of generated SQL JOINs for LINQ query.
		/// Attempted optimizations:
		/// - removes duplicate joins by unique target table key;
		/// - removes self-joins by unique key;
		/// - removes left joins if joined table is not used in query.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseOptimizeJoins(this DataOptions options, bool optimizeJoins)
		{
			return options.WithOptions<LinqOptions>(o => o with { OptimizeJoins = optimizeJoins });
		}

		/// <summary>
		/// If set to <see cref="CompareNulls.LikeClr" /> nullable fields would be checked for <c>IS NULL</c> in Equal/NotEqual comparisons.
		/// If set to <see cref="CompareNulls.LikeSql" /> comparisons are compiled straight to equivalent SQL operators,
		/// which consider nulls values as not equal.
		/// <see cref="CompareNulls.LikeSqlExceptParameters" /> is a backward compatible option that works mostly as <see cref="CompareNulls.LikeSql" />,
		/// but sniffs parameters value and changes = into <c>IS NULL</c> when parameters are null.
		/// Comparisons to literal null are always compiled into <c>IS NULL</c>.
		/// This affects: Equal, NotEqual, Not Contains
		/// Default value: <see cref="CompareNulls.LikeClr" />.
		/// </summary>
		/// <example>
		/// <code>
		/// public class MyEntity
		/// {
		///     public int? Value;
		/// }
		///
		/// db.MyEntity.Where(e => e.Value != 10)
		///
		/// from e1 in db.MyEntity
		/// join e2 in db.MyEntity on e1.Value equals e2.Value
		/// select e1
		///
		/// var filter = new [] {1, 2, 3};
		/// db.MyEntity.Where(e => ! filter.Contains(e.Value))
		/// </code>
		///
		/// Would be converted to next queries under <see cref="CompareNulls.LikeClr" />:
		/// <code>
		/// SELECT Value FROM MyEntity WHERE Value IS NULL OR Value != 10
		///
		/// SELECT e1.Value
		/// FROM MyEntity e1
		/// INNER JOIN MyEntity e2 ON e1.Value = e2.Value OR (e1.Value IS NULL AND e2.Value IS NULL)
		///
		/// SELECT Value FROM MyEntity WHERE Value IS NULL OR NOT Value IN (1, 2, 3)
		/// </code>
		/// </example>
		[Pure]
		public static DataOptions UseCompareNulls(this DataOptions options, CompareNulls compareNulls)
		{
			return options.WithOptions<LinqOptions>(o => o with { CompareNulls = compareNulls });
		}

		[Pure]
		// TODO: Remove in v7
		[Obsolete("Use CompareNulls instead: true maps to LikeClr and false to LikeSqlExceptParameters. This option will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static DataOptions UseCompareNullsAsValues(this DataOptions options, bool compareNullsAsValues)
		{
			return options.UseCompareNulls(compareNullsAsValues ? CompareNulls.LikeClr : CompareNulls.LikeSqlExceptParameters);
		}

		/// <summary>
		/// Controls behavior of LINQ query, which ends with GroupBy call.
		/// - if <see langword="true"/> - <seealso cref="LinqToDBException"/> will be thrown for such queries;
		/// - if <see langword="false"/> - eager loading used.
		/// Default value: <see langword="true"/>.
		/// </summary>
		/// <remarks>
		/// <a href="https://github.com/linq2db/linq2db/issues/365">More details</a>.
		/// </remarks>
		[Pure]
		public static DataOptions UseGuardGrouping(this DataOptions options, bool guardGrouping)
		{
			return options.WithOptions<LinqOptions>(o => o with { GuardGrouping = guardGrouping });
		}

		/// <summary>
		/// With <see cref="ImplicitCollectionLoading.Throw"/>, an implicit eager load (a collection projected in a <c>Select</c> without
		/// being explicitly requested) throws <see cref="LinqToDBException"/> at build time. The guard is bypassed
		/// by an explicit <c>LoadWith</c>/<c>ThenLoad</c> (that collection only) or a root
		/// <c>WithUnionLoadStrategy</c>/<c>WithKeyedLoadStrategy</c>/<c>WithSeparateLoadStrategy</c> marker (whole
		/// query). Default: <see cref="ImplicitCollectionLoading.Allow"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseImplicitCollectionLoading(this DataOptions options, ImplicitCollectionLoading implicitCollectionLoading)
		{
			return options.WithOptions<LinqOptions>(o => o with { ImplicitCollectionLoading = implicitCollectionLoading });
		}

		/// <summary>
		/// Sets the default <see cref="EagerLoadingStrategy"/> used for all LoadWith/ThenLoad eager-loading
		/// operations when no per-query strategy is set via <c>WithUnionLoadStrategy</c>, <c>WithKeyedLoadStrategy</c>, or <c>WithSeparateLoadStrategy</c>.
		/// Default: <see cref="EagerLoadingStrategy.Default"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseDefaultEagerLoadingStrategy(this DataOptions options, EagerLoadingStrategy eagerLoadingStrategy)
		{
			return options.WithOptions<LinqOptions>(o => o with { DefaultEagerLoadingStrategy = eagerLoadingStrategy });
		}

		/// <summary>
		/// Used to disable LINQ expressions caching for queries.
		/// This cache reduces time, required for query parsing but have several side-effects:
		/// <para />
		/// - cached LINQ expressions could contain references to external objects as parameters, which could lead to memory leaks if those objects are not used anymore by other code
		/// <para />
		/// - cache access synchronization could lead to bigger latencies than it saves.
		/// <para />
		/// Default value: <see langword="false"/>.
		/// <para />
		/// It is not recommended to enable this option as it could lead to severe slowdown. Better approach will be
		/// to use <see cref="NoLinqCache"/> scope around queries, that produce severe memory leaks you need to fix.
		/// <para />
		/// <a href="https://github.com/linq2db/linq2db/issues/256">More details</a>.
		/// </summary>
		[Pure]
		public static DataOptions UseDisableQueryCache(this DataOptions options, bool disableQueryCache)
		{
			return options.WithOptions<LinqOptions>(o => o with { DisableQueryCache = disableQueryCache });
		}

		/// <summary>
		/// Specifies timeout when query will be evicted from cache since last execution of query.
		/// Default value is 1 hour.
		/// </summary>
		[Pure]
		public static DataOptions UseCacheSlidingExpiration(this DataOptions options, TimeSpan? cacheSlidingExpiration)
		{
			return options.WithOptions<LinqOptions>(o => o with { CacheSlidingExpiration = cacheSlidingExpiration });
		}

		/// <summary>
		/// Used to generate CROSS APPLY or OUTER APPLY if possible.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		// TODO: Remove in v7
		[Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static DataOptions UsePreferApply(this DataOptions options, bool preferApply)
		{
			return options;
		}

		/// <summary>
		/// Allows SQL generation to automatically transform
		/// <code>SELECT DISTINCT value FROM Table ORDER BY date</code>
		/// Into GROUP BY equivalent if syntax is not supported
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		// TODO: Remove in v7
		[Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static DataOptions UseKeepDistinctOrdered(this DataOptions options, bool keepDistinctOrdered)
		{
			return options;
		}

		/// <summary>
		/// Enables Take/Skip parameterization.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseParameterizeTakeSkip(this DataOptions options, bool parameterizeTakeSkip)
		{
			return options.WithOptions<LinqOptions>(o => o with { ParameterizeTakeSkip = parameterizeTakeSkip });
		}

		/// <summary>
		/// If <see langword="true"/>, user could add new mappings to context mapping schems (<see cref="IDataContext.MappingSchema"/>).
		/// Otherwise, <see cref="LinqToDBException"/> will be generated on locked mapping schema edit attempt.
		/// It is not recommended to enable this option as it has performance implications.
		/// Proper approach is to create single <see cref="MappingSchema"/> instance once, configure mappings for it and use this <see cref="MappingSchema"/> instance for all context instances.
		/// </summary>
		[Pure]
		public static DataOptions UseEnableContextSchemaEdit(this DataOptions options, bool enableContextSchemaEdit)
		{
			return options.WithOptions<LinqOptions>(o => o with { EnableContextSchemaEdit = enableContextSchemaEdit });
		}

		/// <summary>
		/// Depending on this option <c>linq2db</c> generates different SQL for <c>sequence.Contains(value)</c>.<br/>
		/// <see langword="true"/> - <c>EXISTS (SELECT * FROM sequence WHERE sequence.key = value)</c>.<br/>
		/// <see langword="false"/> - <c>value IN (SELECT sequence.key FROM sequence)</c>.<br/>
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static DataOptions UsePreferExistsForScalar(this DataOptions options, bool preferExistsForScalar)
		{
			return options.WithOptions<LinqOptions>(o => o with { PreferExistsForScalar = preferExistsForScalar });
		}

		/// <summary>
		/// When enabled, computed expressions in the final projection are calculated on the client during
		/// materialization instead of being translated into additional SQL columns. Expressions that prefer or
		/// require server-side evaluation (for example, members or methods mapped with
		/// <see cref="Sql.ExpressionAttribute.PreferServerSide"/> or <see cref="Sql.ExpressionAttribute.ServerSideOnly"/>),
		/// and some members and methods with a built-in translation (for example, <c>Math.Max</c>, <c>Sql.Abs</c>,
		/// <c>Math.Truncate</c> and <c>Sql.Truncate</c>) are still translated to SQL.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static DataOptions UsePreferClientCalculation(this DataOptions options, bool preferClientCalculation)
		{
			return options.WithOptions<LinqOptions>(o => o with { PreferClientCalculation = preferClientCalculation });
		}

		/// <summary>
		/// Enables mapping expression to be compatible with <see cref="System.Data.CommandBehavior.SequentialAccess"/> behavior.
		/// Note that it doesn't switch linq2db to use <see cref="System.Data.CommandBehavior.SequentialAccess"/> behavior for
		/// queries, so this optimization could be used for <see cref="System.Data.CommandBehavior.Default"/> too.
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseOptimizeForSequentialAccess(this DataOptions options, bool optimizeForSequentialAccess)
		{
			return options.WithOptions<LinqOptions>(o => o with { OptimizeForSequentialAccess = optimizeForSequentialAccess });
		}

		/// <summary>
		/// Enables combined multi-statement execution: several statements of one logical operation are sent as a single
		/// database round-trip and their result sets read in order. Drives both eager loading (a main query plus its child
		/// collections collapse from N+1 round-trips to 1) and multi-step DML.
		/// <para>
		/// Enabling this is observable, not merely faster — see <see cref="LinqOptions.UseCombinedCommands"/> for what
		/// changes. A provider that does not report the required capabilities stays sequential regardless.
		/// </para>
		/// Default value: <see langword="false"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseCombinedCommands(this DataOptions options, bool useCombinedCommands)
		{
			return options.WithOptions<LinqOptions>(o => o with { UseCombinedCommands = useCombinedCommands });
		}

		/// <summary>
		/// Selects the backend used for combined multi-statement execution: the ADO.NET <c>DbBatch</c> API when the
		/// provider supports it, or a single semicolon-concatenated command otherwise.
		/// <para>
		/// Has no effect where statements are not combined. Disabling it forces the
		/// concatenated command even on a batch-capable provider — see <see cref="LinqOptions.UseDbBatch"/> for the
		/// conditions under which the fallback is taken anyway.
		/// </para>
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseDbBatch(this DataOptions options, bool useDbBatch)
		{
			return options.WithOptions<LinqOptions>(o => o with { UseDbBatch = useDbBatch });
		}

		/// <summary>
		/// Controls the transaction linq2db opens around an eager load, in which the main query and its child queries read
		/// the database. When disabled, no transaction is opened — see <see cref="LinqOptions.UseEagerLoadingTransaction"/>.
		/// Default value: <see langword="true"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseEagerLoadingTransaction(this DataOptions options, bool useEagerLoadingTransaction)
		{
			return options.WithOptions<LinqOptions>(o => o with { UseEagerLoadingTransaction = useEagerLoadingTransaction });
		}

		/// <summary>
		/// Sets the isolation level of the transaction opened around an eager load (see
		/// <see cref="LinqOptions.UseEagerLoadingTransaction"/>). When <see langword="null"/>, the data provider's default
		/// (<see cref="LinqToDB.Internal.SqlProvider.SqlProviderFlags.DefaultMultiQueryIsolationLevel"/>) is used.
		/// Default value: <see langword="null"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseEagerLoadingIsolationLevel(this DataOptions options, IsolationLevel? eagerLoadingIsolationLevel)
		{
			return options.WithOptions<LinqOptions>(o => o with { EagerLoadingIsolationLevel = eagerLoadingIsolationLevel });
		}

		#endregion

		#region ConnectionOptions

		/// <summary>
		/// Sets ConfigurationString option.
		/// </summary>
		[Pure]
		public static ConnectionOptions WithConfigurationString(this ConnectionOptions options, string? configurationString)
		{
			return options with { ConfigurationString = configurationString };
		}

		/// <summary>
		/// Sets ConnectionString option.
		/// </summary>
		[Pure]
		public static ConnectionOptions WithConnectionString(this ConnectionOptions options, string? connectionString)
		{
			return options with { ConnectionString = connectionString };
		}

		/// <summary>
		/// Sets DataProvider option.
		/// </summary>
		[Pure]
		public static ConnectionOptions WithDataProvider(this ConnectionOptions options, IDataProvider? dataProvider)
		{
			return options with { DataProvider = dataProvider };
		}

		/// <summary>
		/// Sets ProviderName option.
		/// </summary>
		[Pure]
		public static ConnectionOptions WithProviderName(this ConnectionOptions options, string providerName)
		{
			return options with { ProviderName = providerName };
		}

		/// <summary>
		/// Sets MappingSchema option.
		/// </summary>
		[Pure]
		public static ConnectionOptions WithMappingSchema(this ConnectionOptions options, MappingSchema mappingSchema)
		{
			return options with { MappingSchema = mappingSchema };
		}

		/// <summary>
		/// Sets DbConnection option.
		/// </summary>
		[Pure]
		public static ConnectionOptions WithDbConnection(this ConnectionOptions options, DbConnection? connection)
		{
			return options with { DbConnection = connection };
		}

		/// <summary>
		/// Sets DbTransaction option.
		/// </summary>
		[Pure]
		public static ConnectionOptions WithDbTransaction(this ConnectionOptions options, DbTransaction transaction)
		{
			return options with { DbTransaction = transaction };
		}

		/// <summary>
		/// Sets DisposeConnection option.
		/// </summary>
		[Pure]
		public static ConnectionOptions WithDisposeConnection(this ConnectionOptions options, bool? disposeConnection)
		{
			return options with { DisposeConnection = disposeConnection };
		}

		/// <summary>
		/// Sets ConnectionFactory option.
		/// </summary>
		[Pure]
		public static ConnectionOptions WithConnectionFactory(this ConnectionOptions options, Func<DataOptions, DbConnection> connectionFactory)
		{
			return options with { ConnectionFactory = connectionFactory };
		}

		/// <summary>
		/// Sets OnEntityDescriptorCreated option.
		/// </summary>
		[Pure]
		public static ConnectionOptions WithOnEntityDescriptorCreated(this ConnectionOptions options, Action<MappingSchema, IEntityChangeDescriptor> onEntityDescriptorCreated)
		{
			return options with { OnEntityDescriptorCreated = onEntityDescriptorCreated };
		}

		/// <summary>
		/// Sets DataProviderFactory option.
		/// </summary>
		[Pure]
		public static ConnectionOptions WithDataProviderFactory(this ConnectionOptions options, Func<ConnectionOptions, IDataProvider> dataProviderFactory)
		{
			return options with { DataProviderFactory = dataProviderFactory };
		}

		/// <summary>
		/// Sets custom actions, executed before connection opened.
		/// </summary>
		/// <param name="afterConnectionOpening">
		/// Action, executed before database connection opened.
		/// Accepts connection instance as parameter.
		/// </param>
		/// <param name="afterConnectionOpeningAsync">
		/// Action, executed after database connection opened from async execution path.
		/// Accepts connection instance as parameter.
		/// If this option is not set, <paramref name="afterConnectionOpening"/> synchronous action called.
		/// Use this option only if you need to perform async work from action, otherwise <paramref name="afterConnectionOpening"/> is sufficient.
		/// </param>
		[Pure]
		public static ConnectionOptions WithBeforeConnectionOpened(
			this ConnectionOptions                       options,
			Action<DbConnection>                         afterConnectionOpening,
			Func<DbConnection, CancellationToken, Task>? afterConnectionOpeningAsync = null)
		{
			return options with { ConnectionInterceptor = new(afterConnectionOpening, afterConnectionOpeningAsync, options.ConnectionInterceptor?.OnConnectionOpened, options.ConnectionInterceptor?.OnConnectionOpenedAsync) };
		}

		/// <summary>
		/// Sets custom actions, executed after connection opened.
		/// </summary>
		/// <param name="afterConnectionOpened">
		/// Action, executed for connection instance after <see cref="DbConnection.Open"/> call.
		/// Also called after <see cref="DbConnection.OpenAsync(CancellationToken)"/> call if <paramref name="afterConnectionOpenedAsync"/> action is not provided.
		/// Accepts connection instance as parameter.
		/// </param>
		/// <param name="afterConnectionOpenedAsync">
		/// Action, executed for connection instance from async execution path after <see cref="DbConnection.OpenAsync(CancellationToken)"/> call.
		/// Accepts connection instance as parameter.
		/// If this option is not set, <paramref name="afterConnectionOpened"/> synchronous action called.
		/// Use this option only if you need to perform async work from action, otherwise <paramref name="afterConnectionOpened"/> is sufficient.
		/// </param>
		[Pure]
		public static ConnectionOptions WithAfterConnectionOpened(
			this ConnectionOptions                       options,
			Action<DbConnection>                         afterConnectionOpened,
			Func<DbConnection, CancellationToken, Task>? afterConnectionOpenedAsync = null)
		{
			return options with { ConnectionInterceptor = new (options.ConnectionInterceptor?.OnConnectionOpening, options.ConnectionInterceptor?.OnConnectionOpeningAsync, afterConnectionOpened, afterConnectionOpenedAsync) };
		}

		#endregion

		#region DataOptions.ConnectionOptions

		/// <summary>
		/// Defines provider name and connection sting to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseConnectionString(this DataOptions options, string providerName, string connectionString)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { ProviderName = providerName, ConnectionString = connectionString });
		}

		/// <summary>
		/// Defines data provider and connection sting to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseConnectionString(this DataOptions options, IDataProvider dataProvider, string connectionString)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { DataProvider = dataProvider, ConnectionString = connectionString });
		}

		/// <summary>
		/// Defines connection sting to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseConnectionString(this DataOptions options, string connectionString)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { ConnectionString = connectionString });
		}

		/// <summary>
		/// Defines configuration sting to use with DataOptions.
		/// </summary>
		// TODO: Remove in v7
		[Obsolete("This API scheduled for removal in v7. Use UseConfiguration method instead"), EditorBrowsable(EditorBrowsableState.Never)]
		[Pure]
		public static DataOptions UseConfigurationString(this DataOptions options, string? configurationString)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { ConfigurationString = configurationString });
		}

		/// <summary>
		/// Defines configuration sting and MappingSchema to use with DataOptions.
		/// </summary>
		// TODO: Remove in v7
		[Obsolete("This API scheduled for removal in v7. Use UseConfiguration method instead"), EditorBrowsable(EditorBrowsableState.Never)]
		[Pure]
		public static DataOptions UseConfigurationString(this DataOptions options, string configurationString, MappingSchema mappingSchema)
		{
			return options
				.WithOptions<ConnectionOptions> (o => o with { ConfigurationString = configurationString, MappingSchema = mappingSchema });
		}

		/// <summary>
		/// Defines configuration sting to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseConfiguration(this DataOptions options, string? configurationString)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { ConfigurationString = configurationString });
		}

		/// <summary>
		/// Defines configuration sting and MappingSchema to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseConfiguration(this DataOptions options, string? configurationString, MappingSchema mappingSchema)
		{
			return options
				.WithOptions<ConnectionOptions> (o => o with { ConfigurationString = configurationString, MappingSchema = mappingSchema });
		}

		/// <summary>
		/// Defines DbConnection to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseConnection(this DataOptions options, DbConnection connection)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { DbConnection = connection });
		}

		/// <summary>
		/// Defines data provider and DbConnection to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseConnection(this DataOptions options, IDataProvider dataProvider, DbConnection connection)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { DataProvider = dataProvider, DbConnection = connection });
		}

		/// <summary>
		/// Defines data provider and DbConnection to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseConnection(this DataOptions options, IDataProvider dataProvider, DbConnection connection, bool? disposeConnection)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { DataProvider = dataProvider, DbConnection = connection, DisposeConnection = disposeConnection });
		}

		/// <summary>
		/// Defines provider name to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseProvider(this DataOptions options, string providerName)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { ProviderName = providerName });
		}

		/// <summary>
		/// Defines data provider to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseDataProvider(this DataOptions options, IDataProvider dataProvider)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { DataProvider = dataProvider });
		}

		/// <summary>
		/// Defines mapping schema to use with DataOptions. Replaces all previous registrations by both
		/// <see cref="UseMappingSchema"/> and <see cref="UseAdditionalMappingSchema"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseMappingSchema(this DataOptions options, MappingSchema mappingSchema)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { MappingSchema = mappingSchema });
		}

		/// <summary>
		/// Defines additional mapping schema to use with DataOptions.
		/// Adds information, and it combines mapping information with schemas added before by
		/// <see cref="UseMappingSchema"/> and <see cref="UseAdditionalMappingSchema"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseAdditionalMappingSchema(this DataOptions options, MappingSchema mappingSchema)
		{
			return options.WithOptions<ConnectionOptions>(o =>
			{
				var ms = o.MappingSchema == null
					? mappingSchema
					: MappingSchema.CombineSchemas(mappingSchema, o.MappingSchema);

				return o with { MappingSchema = ms };
			});
		}

		/// <summary>
		/// Defines connection factory to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseConnectionFactory(this DataOptions options, Func<DataOptions, DbConnection> connectionFactory)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { ConnectionFactory = connectionFactory });
		}

		/// <summary>
		/// Defines entity descriptor creation callback to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseOnEntityDescriptorCreated(this DataOptions options, Action<MappingSchema, IEntityChangeDescriptor> onEntityDescriptorCreated)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { OnEntityDescriptorCreated = onEntityDescriptorCreated });
		}

		/// <summary>
		/// Defines data provider and connection factory to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseConnectionFactory(this DataOptions options, IDataProvider dataProvider, Func<DataOptions, DbConnection> connectionFactory)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { DataProvider = dataProvider, ConnectionFactory = connectionFactory });
		}

		/// <summary>
		/// Sets DataProviderFactory option.
		/// </summary>
		[Pure]
		public static DataOptions UseDataProviderFactory(this DataOptions options, Func<ConnectionOptions, IDataProvider> dataProviderFactory)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { DataProviderFactory = dataProviderFactory });
		}

		/// <summary>
		/// Sets custom actions, executed before connection opened.
		/// </summary>
		/// <param name="afterConnectionOpening">
		/// Action, executed before database connection opened.
		/// Accepts connection instance as parameter.
		/// </param>
		/// <param name="afterConnectionOpeningAsync">
		/// Action, executed after database connection opened from async execution path.
		/// Accepts connection instance as parameter.
		/// If this option is not set, <paramref name="afterConnectionOpening"/> synchronous action called.
		/// Use this option only if you need to perform async work from action, otherwise <paramref name="afterConnectionOpening"/> is sufficient.
		/// </param>
		[Pure]
		public static DataOptions UseBeforeConnectionOpened(
			this DataOptions                             options,
			Action<DbConnection>                         afterConnectionOpening,
			Func<DbConnection, CancellationToken, Task>? afterConnectionOpeningAsync = null)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { ConnectionInterceptor = new(afterConnectionOpening, afterConnectionOpeningAsync, options.ConnectionOptions.ConnectionInterceptor?.OnConnectionOpened, options.ConnectionOptions.ConnectionInterceptor?.OnConnectionOpenedAsync) });
		}

		/// <summary>
		/// Sets custom actions, executed after connection opened.
		/// </summary>
		/// <param name="afterConnectionOpened">
		/// Action, executed for connection instance after <see cref="DbConnection.Open"/> call.
		/// Also called after <see cref="DbConnection.OpenAsync(CancellationToken)"/> call if <paramref name="afterConnectionOpenedAsync"/> action is not provided.
		/// Accepts connection instance as parameter.
		/// </param>
		/// <param name="afterConnectionOpenedAsync">
		/// Action, executed for connection instance from async execution path after <see cref="DbConnection.OpenAsync(CancellationToken)"/> call.
		/// Accepts connection instance as parameter.
		/// If this option is not set, <paramref name="afterConnectionOpened"/> synchronous action called.
		/// Use this option only if you need to perform async work from action, otherwise <paramref name="afterConnectionOpened"/> is sufficient.
		/// </param>
		[Pure]
		public static DataOptions UseAfterConnectionOpened(
			this DataOptions                             options,
			Action<DbConnection>                         afterConnectionOpened,
			Func<DbConnection, CancellationToken, Task>? afterConnectionOpenedAsync = null)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { ConnectionInterceptor = new(options.ConnectionOptions.ConnectionInterceptor?.OnConnectionOpening, options.ConnectionOptions.ConnectionInterceptor?.OnConnectionOpeningAsync, afterConnectionOpened, afterConnectionOpenedAsync) });
		}

		/// <summary>
		/// Defines data provider and transaction to use with DataOptions.
		/// </summary>
		[Pure]
		public static DataOptions UseTransaction(this DataOptions options, IDataProvider dataProvider, DbTransaction transaction)
		{
			return options.WithOptions<ConnectionOptions>(o => o with { DataProvider = dataProvider, DbTransaction = transaction });
		}

		#endregion

		#region DataContextOptions

		/// <summary>
		/// Command timeout in seconds or <see langword="null"/> for default timeout.
		/// Default value: <see langword="null"/>.
		/// </summary>
		[Pure]
		public static DataContextOptions WithCommandTimeout(this DataContextOptions options, int? commandTimeout)
		{
			return options with { CommandTimeout = commandTimeout };
		}

		/// <summary>
		/// Command timeout in seconds or <see langword="null"/> for default timeout.
		/// Default value: <see langword="null"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseCommandTimeout(this DataOptions options, int? commandTimeout)
		{
			return options.WithOptions<DataContextOptions>(o => o with { CommandTimeout = commandTimeout });
		}

		/// <summary>
		/// <para>
		/// Adds <see cref="IInterceptor" /> instances to those registered on the context.
		/// </para>
		/// <para>
		/// Interceptors can be used to view, change, or suppress operations taken by <c>linq2db</c>.
		/// See the specific implementations of <see cref="IInterceptor" /> for details. For example, 'ICommandInterceptor'.
		/// </para>
		/// <para>
		/// A single interceptor instance can implement multiple different interceptor interfaces. I will be registered as
		/// an interceptor for all interfaces that it implements.
		/// </para>
		/// <para>
		/// Extensions can also register multiple <see cref="IInterceptor" />s in the internal service provider.
		/// If both injected and application interceptors are found, then the injected interceptors are run in the
		/// order that they are resolved from the service provider, and then the application interceptors are run
		/// in the order that they were added to the context.
		/// </para>
		/// <para>
		/// Calling this method multiple times will result in all interceptors in every call being added to the context.
		/// Interceptors added in a previous call are not overridden by interceptors added in a later call.
		/// </para>
		/// </summary>
		/// <param name="interceptors"> The interceptors to add. </param>
		/// <returns>The new DataOptions instance.</returns>
		[Pure]
		public static DataOptions UseInterceptors(this DataOptions options, IEnumerable<IInterceptor> interceptors)
		{
			return options.WithOptions<DataContextOptions>(o =>
			{
				var list = new List<IInterceptor>();

				if (o.Interceptors != null)
					list.AddRange(o.Interceptors);
				list.AddRange(interceptors);

				return o with { Interceptors = list };
			});
		}

		/// <summary>
		/// <para>
		/// Adds <see cref="IInterceptor" /> instances to those registered on the context.
		/// </para>
		/// <para>
		/// Interceptors can be used to view, change, or suppress operations taken by <c>linq2db</c>.
		/// See the specific implementations of <see cref="IInterceptor" /> for details. For example, 'ICommandInterceptor'.
		/// </para>
		/// <para>
		/// Extensions can also register multiple <see cref="IInterceptor" />s in the internal service provider.
		/// If both injected and application interceptors are found, then the injected interceptors are run in the
		/// order that they are resolved from the service provider, and then the application interceptors are run
		/// in the order that they were added to the context.
		/// </para>
		/// <para>
		/// Calling this method multiple times will result in all interceptors in every call being added to the context.
		/// Interceptors added in a previous call are not overridden by interceptors added in a later call.
		/// </para>
		/// </summary>
		/// <param name="interceptors"> The interceptors to add. </param>
		/// <returns>The new DataOptions instance.</returns>
		[Pure]
		public static DataOptions UseInterceptors(this DataOptions options, params IInterceptor[] interceptors)
		{
			return options.WithOptions<DataContextOptions>(o =>
			{
				var list = new List<IInterceptor>();

				if (o.Interceptors != null)
					list.AddRange(o.Interceptors);
				list.AddRange(interceptors);

				return o with { Interceptors = list };
			});
		}

		/// <summary>
		/// <para>
		/// Adds <see cref="IInterceptor" /> instance to those registered on the context.
		/// </para>
		/// <para>
		/// Interceptors can be used to view, change, or suppress operations taken by <c>linq2db</c>.
		/// See the specific implementations of <see cref="IInterceptor" /> for details. For example, 'ICommandInterceptor'.
		/// </para>
		/// <para>
		/// Extensions can also register multiple <see cref="IInterceptor" />s in the internal service provider.
		/// If both injected and application interceptors are found, then the injected interceptors are run in the
		/// order that they are resolved from the service provider, and then the application interceptors are run
		/// in the order that they were added to the context.
		/// </para>
		/// <para>
		/// Calling this method multiple times will result in all interceptors in every call being added to the context.
		/// Interceptors added in a previous call are not overridden by interceptors added in a later call.
		/// </para>
		/// </summary>
		/// <param name="interceptor"> The interceptor to add. </param>
		/// <returns>The new DataOptions instance.</returns>
		[Pure]
		public static DataOptions UseInterceptor(this DataOptions options, IInterceptor interceptor)
		{
			return options.WithOptions<DataContextOptions>(o =>
			{
				var list = new List<IInterceptor>();

				if (o.Interceptors != null)
					list.AddRange(o.Interceptors);
				list.Add(interceptor);

				return o with { Interceptors = list };
			});
		}

		/// <summary>
		/// Removes <see cref="IInterceptor" /> instance from the context.
		/// </summary>
		/// <returns>The new DataOptions instance.</returns>
		[Pure]
		public static DataOptions RemoveInterceptor(this DataOptions options, IInterceptor interceptor)
		{
			return options.WithOptions<DataContextOptions>(o =>
			{
				var list = new List<IInterceptor>();

				if (o.Interceptors != null)
					foreach (var i in o.Interceptors)
						if (i != interceptor)
							list.Add(i);

				return o with { Interceptors = list };
			});
		}

		/// <summary>
		/// <para>
		/// Adds <see cref="IMemberTranslator" /> instance to those registered on the context.
		/// </para>
		/// <para>
		/// Translators can be used translate member expressions to SQL expressions.
		/// </para>
		/// </summary>
		/// <param name="options"></param>
		/// <param name="translator"></param>
		/// <returns>The new DataOptions instance.</returns>
		[Pure]
		public static DataOptions UseMemberTranslator(this DataOptions options, IMemberTranslator translator)
		{
			return options.WithOptions<DataContextOptions>(o =>
			{
				var list = new List<IMemberTranslator>(o.MemberTranslators?.Count ?? 0 + 1);

				if (o.MemberTranslators != null)
					list.AddRange(o.MemberTranslators);
				list.Add(translator);

				return o with { MemberTranslators = list };
			});
		}

		/// <summary>
		/// <para>
		/// Adds collection <see cref="IMemberTranslator" /> instance to those registered on the context.
		/// </para>
		/// <para>
		/// Translators can be used translate member expressions to SQL expressions.
		/// </para>
		/// </summary>
		/// <param name="options"></param>
		/// <param name="translators"></param>
		/// <returns>The new DataOptions instance.</returns>
		[Pure]
		public static DataOptions UseMemberTranslator(this DataOptions options, IEnumerable<IMemberTranslator> translators)
		{
			return options.WithOptions<DataContextOptions>(o =>
			{
				var list = new List<IMemberTranslator>();

				if (o.MemberTranslators != null)
					list.AddRange(o.MemberTranslators);
				list.AddRange(translators);

				return o with { MemberTranslators = list };
			});
		}

		/// <summary>
		/// Removes <see cref="IMemberTranslator" /> instance from the context.
		/// </summary>
		/// <returns>The new DataOptions instance.</returns>
		[Pure]
		public static DataOptions RemoveTranslator(this DataOptions options, IMemberTranslator translator)
		{
			return options.WithOptions<DataContextOptions>(o =>
			{
				var list = new List<IMemberTranslator>();

				if (o.MemberTranslators != null)
					foreach (var i in o.MemberTranslators)
						if (i != translator)
							list.Add(i);

				return o with { MemberTranslators = list };
			});
		}

		#endregion

		#region QueryTraceOptions

		/// <summary>
		/// Configure the database to use specified trace level.
		/// </summary>
		/// <returns>The builder instance so calls can be chained.</returns>
		[Pure]
		public static QueryTraceOptions WithTraceLevel(this QueryTraceOptions options, TraceLevel traceLevel)
		{
			return options with { TraceLevel = traceLevel };
		}

		/// <summary>
		/// Configure the database to use the specified callback for logging or tracing.
		/// </summary>
		/// <param name="onTrace">Callback, may not be called depending on the trace level.</param>
		/// <returns>The builder instance so calls can be chained.</returns>
		[Pure]
		public static QueryTraceOptions WithOnTrace(this QueryTraceOptions options, Action<TraceInfo> onTrace)
		{
			return options with { OnTrace = onTrace };
		}

		/// <summary>
		/// Configure the database to use the specified a string trace callback.
		/// </summary>
		/// <param name="write">Callback, may not be called depending on the trace level.</param>
		/// <returns>The builder instance so calls can be chained.</returns>
		[Pure]
		public static QueryTraceOptions WithWriteTrace(this QueryTraceOptions options, Action<string?,string?,TraceLevel> write)
		{
			return options with { WriteTrace = write };
		}

		#endregion

		#region DataOptions.DataTraceOptions

		/// <summary>
		/// Configure the database to use specified trace level.
		/// </summary>
		/// <returns>The builder instance so calls can be chained.</returns>
		[Pure]
		public static DataOptions UseTraceLevel(this DataOptions options, TraceLevel traceLevel)
		{
			return options.WithOptions<QueryTraceOptions>(o => o with { TraceLevel = traceLevel });
		}

		/// <summary>
		/// Configure the database to use the specified callback for logging or tracing.
		/// </summary>
		/// <param name="onTrace">Callback, may not be called depending on the trace level.</param>
		/// <returns>The builder instance so calls can be chained.</returns>
		[Pure]
		public static DataOptions UseTracing(this DataOptions options, Action<TraceInfo> onTrace)
		{
			return options.WithOptions<QueryTraceOptions>(o => o with { OnTrace = onTrace });
		}

		/// <summary>
		/// Configure the database connection to use the specified <see cref="TraceSwitch"/> for tracing.
		/// </summary>
		/// <param name="traceSwitch"><see cref="TraceSwitch"/> instance to use with connection.</param>
		/// <returns>The builder instance so calls can be chained.</returns>
		[Pure]
		public static DataOptions UseTraceSwitch(this DataOptions options, TraceSwitch traceSwitch)
		{
			return options.WithOptions<QueryTraceOptions>(o => o with { TraceSwitch = traceSwitch });
		}

		/// <summary>
		/// Configure the database to use the specified trace level and callback for logging or tracing.
		/// </summary>
		/// <param name="traceLevel">Trace level to use.</param>
		/// <param name="onTrace">Callback, may not be called depending on the trace level.</param>
		/// <returns>The builder instance so calls can be chained.</returns>
		[Pure]
		public static DataOptions UseTracing(this DataOptions options, TraceLevel traceLevel, Action<TraceInfo> onTrace)
		{
			return options.WithOptions<QueryTraceOptions>(o => o with { OnTrace = onTrace, TraceLevel = traceLevel });
		}

		/// <summary>
		/// Configure the database to use the specified a string trace callback.
		/// </summary>
		/// <param name="write">Callback, may not be called depending on the trace level.</param>
		/// <returns>The builder instance so calls can be chained.</returns>
		[Pure]
		public static DataOptions UseTraceWith(this DataOptions options, Action<string,string,TraceLevel> write)
		{
			return options.WithOptions<QueryTraceOptions>(o => o with { WriteTrace = write });
		}

		#endregion

		#region RetryPolicyOptions

		/// <summary>
		/// Uses retry policy
		/// </summary>
		[Pure]
		public static RetryPolicyOptions WithRetryPolicy(this RetryPolicyOptions options, IRetryPolicy retryPolicy)
		{
			return options with { RetryPolicy = retryPolicy };
		}

		/// <summary>
		/// Retry policy factory method, used to create retry policy for new <see cref="DataConnection"/> instance.
		/// If factory method is not set, retry policy is not used.
		/// Not set by default.
		/// </summary>
		[Pure]
		public static RetryPolicyOptions WithFactory(this RetryPolicyOptions options, Func<DataConnection,IRetryPolicy?>? factory)
		{
			return options with { Factory = factory };
		}

		/// <summary>
		/// The number of retry attempts.
		/// Default value: <c>5</c>.
		/// </summary>
		[Pure]
		public static RetryPolicyOptions WithMaxRetryCount(this RetryPolicyOptions options, int maxRetryCount)
		{
			return options with { MaxRetryCount = maxRetryCount };
		}

		/// <summary>
		/// The maximum time delay between retries, must be nonnegative.
		/// Default value: 30 seconds.
		/// </summary>
		[Pure]
		public static RetryPolicyOptions WithMaxDelay(this RetryPolicyOptions options, TimeSpan maxDelay)
		{
			return options with { MaxDelay = maxDelay };
		}

		/// <summary>
		/// The maximum random factor, must not be lesser than 1.
		/// Default value: <c>1.1</c>.
		/// </summary>
		[Pure]
		public static RetryPolicyOptions WithRandomFactor(this RetryPolicyOptions options, double randomFactor)
		{
			return options with { RandomFactor = randomFactor };
		}

		/// <summary>
		/// The base for the exponential function used to compute the delay between retries, must not be lesser than 1.
		/// Default value: <c>2</c>.
		/// </summary>
		[Pure]
		public static RetryPolicyOptions WithExponentialBase(this RetryPolicyOptions options, double exponentialBase)
		{
			return options with { ExponentialBase = exponentialBase };
		}

		/// <summary>
		/// The coefficient for the exponential function used to compute the delay between retries, must be nonnegative.
		/// Default value: 1 second.
		/// </summary>
		[Pure]
		public static RetryPolicyOptions WithCoefficient(this RetryPolicyOptions options, TimeSpan coefficient)
		{
			return options with { Coefficient = coefficient };
		}

		#endregion

		#region DataOptions.RetryPolicyOptions

		/// <summary>
		/// Uses retry policy.
		/// </summary>
		[Pure]
		public static DataOptions UseRetryPolicy(this DataOptions options, IRetryPolicy retryPolicy)
		{
			return options.WithOptions<RetryPolicyOptions>(o => o with { RetryPolicy = retryPolicy });
		}

		/// <summary>
		/// Uses default retry policy factory.
		/// </summary>
		[Pure]
		public static DataOptions UseDefaultRetryPolicyFactory(this DataOptions options)
		{
			return options.WithOptions<RetryPolicyOptions>(o => o with { Factory = DefaultRetryPolicyFactory.GetRetryPolicy });
		}

		/// <summary>
		/// Retry policy factory method, used to create retry policy for new <see cref="DataConnection"/> instance.
		/// If factory method is not set, retry policy is not used.
		/// Not set by default.
		/// </summary>
		[Pure]
		public static DataOptions UseFactory(this DataOptions options, Func<DataConnection,IRetryPolicy?>? factory)
		{
			return options.WithOptions<RetryPolicyOptions>(o => o with { Factory = factory });
		}

		/// <summary>
		/// The number of retry attempts.
		/// Default value: <c>5</c>.
		/// </summary>
		[Pure]
		public static DataOptions UseMaxRetryCount(this DataOptions options, int maxRetryCount)
		{
			return options.WithOptions<RetryPolicyOptions>(o => o with { MaxRetryCount = maxRetryCount });
		}

		/// <summary>
		/// The maximum time delay between retries, must be nonnegative.
		/// Default value: 30 seconds.
		/// </summary>
		[Pure]
		public static DataOptions UseMaxDelay(this DataOptions options, TimeSpan defaultMaxDelay)
		{
			return options.WithOptions<RetryPolicyOptions>(o => o with { MaxDelay = defaultMaxDelay });
		}

		/// <summary>
		/// The maximum random factor, must not be lesser than 1.
		/// Default value: <c>1.1</c>.
		/// </summary>
		[Pure]
		public static DataOptions UseRandomFactor(this DataOptions options, double randomFactor)
		{
			return options.WithOptions<RetryPolicyOptions>(o => o with { RandomFactor = randomFactor });
		}

		/// <summary>
		/// The base for the exponential function used to compute the delay between retries, must not be lesser than 1.
		/// Default value: <c>2</c>.
		/// </summary>
		[Pure]
		public static DataOptions UseExponentialBase(this DataOptions options, double exponentialBase)
		{
			return options.WithOptions<RetryPolicyOptions>(o => o with { ExponentialBase = exponentialBase });
		}

		/// <summary>
		/// The coefficient for the exponential function used to compute the delay between retries, must be nonnegative.
		/// Default value: 1 second.
		/// </summary>
		[Pure]
		public static DataOptions UseCoefficient(this DataOptions options, TimeSpan coefficient)
		{
			return options.WithOptions<RetryPolicyOptions>(o => o with { Coefficient = coefficient });
		}

		#endregion

		#region BulkCopyOptions

		/// <summary>
		/// Number of rows in each batch. At the end of each batch, the rows in the batch are sent to the server.
		/// Returns an integer value or zero if no value has been set.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithMaxBatchSize(this BulkCopyOptions options, int? maxBatchSize)
		{
			return options with { MaxBatchSize = maxBatchSize };
		}

		/// <summary>
		/// Number of seconds for the operation to complete before it times out.
		/// For native bulk copy this option works only for providers that support it:
		/// <list type="bullet">
		/// <item>DB2</item>
		/// <item>Informix</item>
		/// <item>MySql/MariaDB using MySqlConnector provider</item>
		/// <item>Oracle</item>
		/// <item>PostgreSQL</item>
		/// <item>SAP HANA</item>
		/// <item>SQL Server</item>
		/// <item>SAP/Sybase ASE</item>
		/// </list>
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithBulkCopyTimeout(this BulkCopyOptions options, int? bulkCopyTimeout)
		{
			return options with { BulkCopyTimeout = bulkCopyTimeout };
		}

		/// <summary>
		/// Bulk copy mode.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithBulkCopyType(this BulkCopyOptions options, BulkCopyType bulkCopyType)
		{
			return options with { BulkCopyType = bulkCopyType };
		}

		/// <summary>
		/// Checks constraints while data is being inserted.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithCheckConstraints(this BulkCopyOptions options, bool? checkConstraints)
		{
			return options with { CheckConstraints = checkConstraints };
		}

		/// <summary>
		/// If this option set to true, bulk copy will use values of columns, marked with IsIdentity flag.
		/// SkipOnInsert flag in this case will be ignored.
		/// Otherwise, those columns will be skipped and values will be generated by server.
		/// Not compatible with <see cref="BulkCopyType.RowByRow"/> mode.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithKeepIdentity(this BulkCopyOptions options, bool? keepIdentity)
		{
			return options with { KeepIdentity = keepIdentity };
		}

		/// <summary>
		/// Obtains a bulk update lock for the duration of the bulk copy operation.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithTableLock(this BulkCopyOptions options, bool? tableLock)
		{
			return options with { TableLock = tableLock };
		}

		/// <summary>
		/// Preserves null values in the destination table regardless of the settings for default values.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithKeepNulls(this BulkCopyOptions options, bool? keepNulls)
		{
			return options with { KeepNulls = keepNulls };
		}

		/// <summary>
		/// When specified, causes the server to fire the insert triggers for the rows being inserted into the database.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithFireTriggers(this BulkCopyOptions options, bool? fireTriggers)
		{
			return options with { FireTriggers = fireTriggers };
		}

		/// <summary>
		/// When specified, each batch of the bulk-copy operation will occur within a transaction.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithUseInternalTransaction(this BulkCopyOptions options, bool? useInternalTransaction)
		{
			return options with { UseInternalTransaction = useInternalTransaction };
		}

		/// <summary>
		/// Gets or sets explicit name of target server instead of one, configured for copied entity in mapping schema.
		/// See <see cref="LinqExtensions.ServerName{T}(ITable{T}, string)"/> method for support information per provider.
		/// Also note that it is not supported by provider-specific insert method.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithServerName(this BulkCopyOptions options, string? serverName)
		{
			return options with { ServerName = serverName };
		}

		/// <summary>
		/// Gets or sets explicit name of target database instead of one, configured for copied entity in mapping schema.
		/// See <see cref="LinqExtensions.DatabaseName{T}(ITable{T}, string)"/> method for support information per provider.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithDatabaseName(this BulkCopyOptions options, string? databaseName)
		{
			return options with { DatabaseName = databaseName };
		}

		/// <summary>
		/// Gets or sets explicit name of target schema/owner instead of one, configured for copied entity in mapping schema.
		/// See <see cref="LinqExtensions.SchemaName{T}(ITable{T}, string)"/> method for support information per provider.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithSchemaName(this BulkCopyOptions options, string? schemaName)
		{
			return options with { SchemaName = schemaName };
		}

		/// <summary>
		/// Gets or sets explicit name of target table instead of one, configured for copied entity in mapping schema.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithTableName(this BulkCopyOptions options, string? tableName)
		{
			return options with { TableName = tableName };
		}

		/// <summary>
		/// Gets or sets <see cref="TableOptions"/> flags overrides instead of configured for copied entity in mapping schema.
		/// See <see cref="TableExtensions.IsTemporary{T}(ITable{T}, bool)"/> method for support information per provider.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithTableOptions(this BulkCopyOptions options, TableOptions tableOptions)
		{
			return options with { TableOptions = tableOptions };
		}

		/// <summary>
		/// Gets or sets counter after how many copied records <see cref="BulkCopyOptions.RowsCopiedCallback"/> should be called.
		/// E.g. if you set it to 10, callback will be called after each 10 copied records.
		/// To disable callback, set this option to 0 (default value).
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithNotifyAfter(this BulkCopyOptions options, int notifyAfter)
		{
			return options with { NotifyAfter = notifyAfter };
		}

		/// <summary>
		/// Gets or sets callback method that will be called by BulkCopy operation after each <see cref="BulkCopyOptions.NotifyAfter"/> rows copied.
		/// This callback will not be used if <see cref="BulkCopyOptions.NotifyAfter"/> set to 0.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithRowsCopiedCallback(this BulkCopyOptions options, Action<BulkCopyRowsCopied>? rowsCopiedCallback)
		{
			return options with { RowsCopiedCallback = rowsCopiedCallback };
		}

		/// <summary>
		/// Gets or sets whether to always use Parameters for MultipleRowsCopy. Default is false.
		/// If True, provider-specific parameter limit per batch will be used to determine the maximum number of rows per insert,
		/// Unless overridden by <see cref="WithMaxParametersForBatch"/>.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithUseParameters(this BulkCopyOptions options, bool useParameters)
		{
			return options with { UseParameters = useParameters };
		}

		/// <summary>
		/// If set, will set the maximum parameters per batch statement. Also see <see cref="WithUseParameters"/>.
		/// Overrides the provider's own parameter limit in both directions, so raising it past what the driver
		/// accepts surfaces as a driver error rather than being silently clamped.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithMaxParametersForBatch(this BulkCopyOptions options, int? maxParametersForBatch)
		{
			return options with { MaxParametersForBatch = maxParametersForBatch };
		}

		/// <summary>
		/// If set, overrides the provider-specific limit on the length of the generated statement per batch,
		/// measured in characters of the generated SQL, not bytes. When <see langword="null"/> (the default),
		/// the provider's own limit is used.
		/// Honored by the MultipleRows copy path — <see cref="BulkCopyType.MultipleRows"/>, and also
		/// <see cref="BulkCopyType.Default"/> / <see cref="BulkCopyType.ProviderSpecific"/> on providers that have
		/// no native bulk copy or whose native path declines. Within that path it is not honored by Oracle's
		/// <c>AlternativeBulkCopy.InsertInto</c> mode, which array-binds a single fixed-length statement, nor on
		/// Access, Informix and SAP HANA, whose <see cref="BulkCopyType.MultipleRows"/> mode falls back to
		/// row-by-row inserts and so never reaches the batch splitter.
		/// A batch always contains at least one row, so a value below the length of a single rendered row does not
		/// truncate: it degrades to one statement per row.
		/// Provider defaults are conservative; raise this value if your database and driver accept longer statements.
		/// A batch is also capped at <see cref="BulkCopyOptions.MaxBatchSize"/> rows (1000 when unset), so raising
		/// this value alone has no effect once that row cap is the binding clamp.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithMaxSqlLengthForBatch(this BulkCopyOptions options, int? maxSqlLengthForBatch)
		{
			return options with { MaxSqlLengthForBatch = maxSqlLengthForBatch };
		}

		/// <summary>
		/// Implemented only by ClickHouse.Driver provider. Defines number of connections, used for parallel insert in <see cref="BulkCopyType.ProviderSpecific"/> mode.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithMaxDegreeOfParallelism(this BulkCopyOptions options, int? maxDegreeOfParallelism)
		{
			return options with { MaxDegreeOfParallelism = maxDegreeOfParallelism };
		}

		/// <summary>
		/// Implemented only by ClickHouse.Driver provider. When set, provider-specific bulk copy will use session-less connection even if called over connection with session.
		/// Note that session-less connections cannot be used with session-bound functionality like temporary tables.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithWithoutSession(this BulkCopyOptions options, bool withoutSession)
		{
			return options with { WithoutSession = withoutSession };
		}

		/// <summary>
		/// Specifies the action to take when conflicts occur during bulk copy operation.
		/// See <see cref="ConflictAction"/> for more details on supported databases and compatibility.
		/// </summary>
		[Pure]
		public static BulkCopyOptions WithConflictAction(this BulkCopyOptions options, ConflictAction conflictAction)
		{
			return options with { ConflictAction = conflictAction };
		}

		#endregion

		#region DataOptions.BulkCopyOptions

		/// <summary>
		/// Number of rows in each batch. At the end of each batch, the rows in the batch are sent to the server.
		/// Returns an integer value or zero if no value has been set.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyMaxBatchSize(this DataOptions options, int? maxBatchSize)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { MaxBatchSize = maxBatchSize });
		}

		/// <summary>
		/// Number of seconds for the operation to complete before it times out.
		/// For native bulk copy this option works only for providers that support it:
		/// <list type="bullet">
		/// <item>DB2</item>
		/// <item>Informix</item>
		/// <item>MySql/MariaDB using MySqlConnector provider</item>
		/// <item>Oracle</item>
		/// <item>PostgreSQL</item>
		/// <item>SAP HANA</item>
		/// <item>SQL Server</item>
		/// <item>SAP/Sybase ASE</item>
		/// </list>
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyTimeout(this DataOptions options, int? bulkCopyTimeout)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { BulkCopyTimeout = bulkCopyTimeout });
		}

		/// <summary>
		/// Specify bulk copy implementation type.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyType(this DataOptions options, BulkCopyType bulkCopyType)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { BulkCopyType = bulkCopyType });
		}

		/// <summary>
		/// Enables database constrains enforcement during bulk copy operation.
		/// Supported with <see cref="BulkCopyType.ProviderSpecific" /> bulk copy mode for following databases:
		/// <list type="bullet">
		/// <item>Oracle</item>
		/// <item>SQL Server</item>
		/// <item>SAP/Sybase ASE</item>
		/// </list>
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyCheckConstraints(this DataOptions options, bool? checkConstraints)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { CheckConstraints = checkConstraints });
		}

		/// <summary>
		/// If this option set to true, bulk copy will use values of columns, marked with IsIdentity flag.
		/// SkipOnInsert flag in this case will be ignored.
		/// Otherwise those columns will be skipped and values will be generated by server.
		/// Not compatible with <see cref="BulkCopyType.RowByRow"/> mode.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyKeepIdentity(this DataOptions options, bool? keepIdentity)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { KeepIdentity = keepIdentity });
		}

		/// <summary>
		/// Applies table lock during bulk copy operation.
		/// Supported with <see cref="BulkCopyType.ProviderSpecific" /> bulk copy mode for following databases:
		/// <list type="bullet">
		/// <item>DB2</item>
		/// <item>Informix (using DB2 provider)</item>
		/// <item>SQL Server</item>
		/// <item>SAP/Sybase ASE</item>
		/// </list>
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyTableLock(this DataOptions options, bool? tableLock)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { TableLock = tableLock });
		}

		/// <summary>
		/// Enables instert of <c>NULL</c> values instead of values from colum default constraint during bulk copy operation.
		/// Supported with <see cref="BulkCopyType.ProviderSpecific" /> bulk copy mode for following databases:
		/// <list type="bullet">
		/// <item>SQL Server</item>
		/// <item>SAP/Sybase ASE</item>
		/// </list>
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyKeepNulls(this DataOptions options, bool? keepNulls)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { KeepNulls = keepNulls });
		}

		/// <summary>
		/// Enables insert triggers during bulk copy operation.
		/// Supported with <see cref="BulkCopyType.ProviderSpecific" /> bulk copy mode for following databases:
		/// <list type="bullet">
		/// <item>Oracle</item>
		/// <item>SQL Server</item>
		/// <item>SAP/Sybase ASE</item>
		/// </list>
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyFireTriggers(this DataOptions options, bool? fireTriggers)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { FireTriggers = fireTriggers });
		}

		/// <summary>
		/// Enables automatic transaction creation during bulk copy operation.
		/// Supported with <see cref="BulkCopyType.ProviderSpecific" /> bulk copy mode for following databases:
		/// <list type="bullet">
		/// <item>Oracle</item>
		/// <item>SQL Server</item>
		/// <item>SAP/Sybase ASE</item>
		/// </list>
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyUseInternalTransaction(this DataOptions options, bool? useInternalTransaction)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { UseInternalTransaction = useInternalTransaction });
		}

		/// <summary>
		/// Gets or sets explicit name of target server instead of one, configured for copied entity in mapping schema.
		/// See <see cref="LinqExtensions.ServerName{T}(ITable{T}, string)"/> method for support information per provider.
		/// Also note that it is not supported by provider-specific insert method.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyServerName(this DataOptions options, string? serverName)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { ServerName = serverName });
		}

		/// <summary>
		/// Gets or sets explicit name of target database instead of one, configured for copied entity in mapping schema.
		/// See <see cref="LinqExtensions.DatabaseName{T}(ITable{T}, string)"/> method for support information per provider.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyDatabaseName(this DataOptions options, string? databaseName)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { DatabaseName = databaseName });
		}

		/// <summary>
		/// Gets or sets explicit name of target schema/owner instead of one, configured for copied entity in mapping schema.
		/// See <see cref="LinqExtensions.SchemaName{T}(ITable{T}, string)"/> method for support information per provider.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopySchemaName(this DataOptions options, string? schemaName)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { SchemaName = schemaName });
		}

		/// <summary>
		/// Gets or sets explicit name of target table instead of one, configured for copied entity in mapping schema.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyTableName(this DataOptions options, string? tableName)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { TableName = tableName });
		}

		/// <summary>
		/// Gets or sets <see cref="TableOptions"/> flags overrides instead of configured for copied entity in mapping schema.
		/// See <see cref="TableExtensions.IsTemporary{T}(ITable{T}, bool)"/> method for support information per provider.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyTableOptions(this DataOptions options, TableOptions tableOptions)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { TableOptions = tableOptions });
		}

		/// <summary>
		/// Gets or sets counter after how many copied records <see cref="BulkCopyOptions.RowsCopiedCallback"/> should be called.
		/// E.g. if you set it to 10, callback will be called after each 10 copied records.
		/// To disable callback, set this option to 0 (default value).
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyNotifyAfter(this DataOptions options, int notifyAfter)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { NotifyAfter = notifyAfter });
		}

		/// <summary>
		/// Gets or sets callback method that will be called by BulkCopy operation after each <see cref="BulkCopyOptions.NotifyAfter"/> rows copied.
		/// This callback will not be used if <see cref="BulkCopyOptions.NotifyAfter"/> set to 0.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyRowsCopiedCallback(this DataOptions options, Action<BulkCopyRowsCopied>? rowsCopiedCallback)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { RowsCopiedCallback = rowsCopiedCallback });
		}

		/// <summary>
		/// Gets or sets whether to always use Parameters for MultipleRowsCopy. Default is false.
		/// If True, provider-specific parameter limit per batch will be used to determine the maximum number of rows per insert,
		/// Unless overridden by <see cref="UseBulkCopyMaxParametersForBatch"/>.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyUseParameters(this DataOptions options, bool useParameters)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { UseParameters = useParameters });
		}

		/// <summary>
		/// If set, will set the maximum parameters per batch statement. Also see <see cref="UseBulkCopyUseParameters"/>.
		/// Overrides the provider's own parameter limit in both directions, so raising it past what the driver
		/// accepts surfaces as a driver error rather than being silently clamped.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyMaxParametersForBatch(this DataOptions options, int? maxParametersForBatch)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { MaxParametersForBatch = maxParametersForBatch });
		}

		/// <summary>
		/// If set, overrides the provider-specific limit on the length of the generated statement per batch,
		/// measured in characters of the generated SQL, not bytes. When <see langword="null"/> (the default),
		/// the provider's own limit is used.
		/// Honored by the MultipleRows copy path — <see cref="BulkCopyType.MultipleRows"/>, and also
		/// <see cref="BulkCopyType.Default"/> / <see cref="BulkCopyType.ProviderSpecific"/> on providers that have
		/// no native bulk copy or whose native path declines. Within that path it is not honored by Oracle's
		/// <c>AlternativeBulkCopy.InsertInto</c> mode, which array-binds a single fixed-length statement, nor on
		/// Access, Informix and SAP HANA, whose <see cref="BulkCopyType.MultipleRows"/> mode falls back to
		/// row-by-row inserts and so never reaches the batch splitter.
		/// A batch always contains at least one row, so a value below the length of a single rendered row does not
		/// truncate: it degrades to one statement per row.
		/// Provider defaults are conservative; raise this value if your database and driver accept longer statements.
		/// A batch is also capped at <see cref="BulkCopyOptions.MaxBatchSize"/> rows (1000 when unset), so raising
		/// this value alone has no effect once that row cap is the binding clamp.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyMaxSqlLengthForBatch(this DataOptions options, int? maxSqlLengthForBatch)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { MaxSqlLengthForBatch = maxSqlLengthForBatch });
		}

		/// <summary>
		/// Implemented only by ClickHouse.Driver provider. Defines number of connections, used for parallel insert in <see cref="BulkCopyType.ProviderSpecific"/> mode.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyMaxDegreeOfParallelism(this DataOptions options, int? maxDegreeOfParallelism)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { MaxDegreeOfParallelism = maxDegreeOfParallelism });
		}

		/// <summary>
		/// Implemented only by ClickHouse.Driver provider. When set, provider-specific bulk copy will use session-less connection even if called over connection with session.
		/// Note that session-less connections cannot be used with session-bound functionality like temporary tables.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyWithoutSession(this DataOptions options, bool withoutSession)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { WithoutSession = withoutSession });
		}

		/// <summary>
		/// Specifies the action to take when conflicts occur during bulk copy operation.
		/// See <see cref="ConflictAction"/> for more details on supported databases and compatibility.
		/// </summary>
		[Pure]
		public static DataOptions UseBulkCopyConflictAction(this DataOptions options, ConflictAction conflictAction)
		{
			return options.WithOptions<BulkCopyOptions>(o => o with { ConflictAction = conflictAction });
		}

		#endregion

		#region SqlOptions

		/// <summary>
		/// If <see langword="true"/>, linq2db will allow any constant expressions in ORDER BY clause.
		/// Default value: <see langword="false"/>.
		/// </summary>
		public static SqlOptions WithEnableConstantExpressionInOrderBy(this SqlOptions options, bool enableConstantExpressionInOrderBy)
		{
			return options with { EnableConstantExpressionInOrderBy = enableConstantExpressionInOrderBy };
		}

		/// <summary>
		/// Indicates whether SQL Builder should generate aliases for final projection.
		/// It is not required for correct query processing but simplifies SQL analysis.
		/// <para>
		/// Default value: <see langword="false"/>.
		/// </para>
		/// <example>
		/// For the query
		/// <code>
		/// var query = from child in db.Child
		///	   select new
		///	   {
		///       TrackId = child.ChildID,
		///	   };
		/// </code>
		/// When property is <see langword="true"/>
		/// <code>
		/// SELECT
		///	   [child].[ChildID] as [TrackId]
		/// FROM
		///	   [Child] [child]
		/// </code>
		/// Otherwise alias will be removed
		/// <code>
		/// SELECT
		///	   [child].[ChildID]
		/// FROM
		///	   [Child] [child]
		/// </code>
		/// </example>
		/// </summary>
		public static SqlOptions WithGenerateFinalAliases(this SqlOptions options, bool generateFinalAliases)
		{
			return options with { GenerateFinalAliases = generateFinalAliases };
		}

		/// <summary>
		/// Default position of <c>NULL</c> values in an <c>ORDER BY</c> clause for ordering keys that do not specify
		/// a <see cref="Sql.NullsPosition"/> explicitly.
		/// Default value: <see cref="Sql.NullsPosition.None"/>.
		/// </summary>
		public static SqlOptions WithDefaultNullsPosition(this SqlOptions options, Sql.NullsPosition defaultNullsPosition)
		{
			return options with { DefaultNullsPosition = defaultNullsPosition };
		}

		#endregion

		#region DataOptions.SqlOptions

		/// <summary>
		/// If <see langword="true"/>, linq2db will allow any constant expressions in ORDER BY clause.
		/// Default value: <see langword="false"/>.
		/// </summary>
		public static DataOptions UseEnableConstantExpressionInOrderBy(this DataOptions options, bool enableConstantExpressionInOrderBy)
		{
			return options.WithOptions<SqlOptions>(o => o with { EnableConstantExpressionInOrderBy = enableConstantExpressionInOrderBy });
		}

		/// <summary>
		/// Indicates whether SQL Builder should generate aliases for final projection.
		/// It is not required for correct query processing but simplifies SQL analysis.
		/// <para>
		/// Default value: <see langword="false"/>.
		/// </para>
		/// <example>
		/// For the query
		/// <code>
		/// var query = from child in db.Child
		///	   select new
		///	   {
		///       TrackId = child.ChildID,
		///	   };
		/// </code>
		/// When property is <see langword="true"/>
		/// <code>
		/// SELECT
		///	   [child].[ChildID] as [TrackId]
		/// FROM
		///	   [Child] [child]
		/// </code>
		/// Otherwise alias will be removed
		/// <code>
		/// SELECT
		///	   [child].[ChildID]
		/// FROM
		///	   [Child] [child]
		/// </code>
		/// </example>
		/// </summary>
		public static DataOptions UseGenerateFinalAliases(this DataOptions options, bool generateFinalAliases)
		{
			return options.WithOptions<SqlOptions>(o => o with { GenerateFinalAliases = generateFinalAliases });
		}

		/// <summary>
		/// Default position of <c>NULL</c> values in an <c>ORDER BY</c> clause for ordering keys that do not specify
		/// a <see cref="Sql.NullsPosition"/> explicitly.
		/// Default value: <see cref="Sql.NullsPosition.None"/>.
		/// </summary>
		public static DataOptions UseDefaultNullsPosition(this DataOptions options, Sql.NullsPosition defaultNullsPosition)
		{
			return options.WithOptions<SqlOptions>(o => o with { DefaultNullsPosition = defaultNullsPosition });
		}

		#endregion
	}
}
