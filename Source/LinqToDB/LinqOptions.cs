using System;
using System.ComponentModel;
using System.Data;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Options;
using LinqToDB.Linq;

namespace LinqToDB
{
	/// <param name="PreloadGroups">
	/// Controls how group data for LINQ queries ended with GroupBy will be loaded:
	/// - if <see langword="true"/> - group data will be loaded together with main query, resulting in 1 + N queries, where N - number of groups;
	/// - if <see langword="false"/> - group data will be loaded when you call enumerator for specific group <see cref="System.Linq.IGrouping{TKey, TElement}"/>.
	/// Default value: <see langword="false"/>.
	/// </param>
	/// <param name="IgnoreEmptyUpdate">
	/// Controls behavior of linq2db when there is no updateable fields in Update query:
	/// - if <see langword="true"/> - query not executed and Update operation returns 0 as number of affected records;
	/// - if <see langword="false"/> - <see cref="LinqToDBException"/> will be thrown.
	/// Default value: <see langword="false"/>.
	/// </param>
	/// <param name="GenerateExpressionTest">
	/// Enables generation of test class for each LINQ query, executed while this option is enabled.
	/// This option could be useful for issue reporting, when you need to provide reproducible case.
	/// Test file will be placed to <c>linq2db</c> subfolder of temp folder and exact file path will be logged
	/// to data connection tracing infrastructure.
	/// See <see cref="DataConnection.TraceSwitch"/> for more details.
	/// Default value: <see langword="false"/>.
	/// </param>
	/// <param name="TraceMapperExpression">
	/// Enables logging of generated mapping expression to data connection tracing infrastructure.
	/// See <see cref="DataConnection.TraceSwitch"/> for more details.
	/// Default value: <see langword="false"/>.
	/// </param>
	/// <param name="ConcatenateOrderBy">
	/// Controls behavior, when LINQ query chain contains multiple <see cref="System.Linq.Queryable.OrderBy{TSource, TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> or <see cref="System.Linq.Queryable.OrderByDescending{TSource, TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> calls:
	/// - if <see langword="true"/> - non-first OrderBy* call will be treated as ThenBy* call;
	/// - if <see langword="false"/> - OrderBy* call will discard sort specifications, added by previous OrderBy* and ThenBy* calls.
	/// Default value: <see langword="false"/>.
	/// </param>
	/// <param name="OptimizeJoins">
	/// If enabled, linq2db will try to reduce number of generated SQL JOINs for LINQ query.
	/// Attempted optimizations:
	/// - removes duplicate joins by unique target table key;
	/// - removes self-joins by unique key;
	/// - removes left joins if joined table is not used in query.
	/// Default value: <see langword="true"/>.
	/// </param>
	/// <param name="CompareNulls">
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
	/// </param>
	/// <param name="GuardGrouping">
	/// <summary>
	/// Controls behavior of LINQ query, which ends with GroupBy call.
	/// - if <see langword="true"/> - <seealso cref="LinqToDBException"/> will be thrown for such queries;
	/// - if <see langword="false"/> - eager loading used.
	/// Default value: <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// <a href="https://github.com/linq2db/linq2db/issues/365">More details</a>.
	/// </remarks>
	/// </param>
	/// <param name="DisableQueryCache">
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
	/// </param>
	/// <param name="CacheSlidingExpiration">
	/// Specifies timeout when query will be evicted from cache since last execution of query.
	/// Default value is 1 hour.
	/// </param>
	/// <param name="PreferApply">
	/// Used to generate CROSS APPLY or OUTER APPLY if possible.
	/// Default value: <see langword="true"/>.
	/// </param>
	/// <param name="KeepDistinctOrdered">
	/// Allows SQL generation to automatically transform
	/// <code>SELECT DISTINCT value FROM Table ORDER BY date</code>
	/// Into GROUP BY equivalent if syntax is not supported
	/// Default value: <see langword="true"/>.
	/// </param>
	/// <param name="ParameterizeTakeSkip">
	/// Enables Take/Skip parameterization.
	/// Default value: <see langword="true"/>.
	/// </param>
	/// <param name="EnableContextSchemaEdit">
	/// If <see langword="true"/>, user could add new mappings to context mapping schems (<see cref="IDataContext.MappingSchema"/>).
	/// Otherwise, <see cref="LinqToDBException"/> will be generated on locked mapping schema edit attempt.
	/// It is not recommended to enable this option as it has performance implications.
	/// Proper approach is to create single <see cref="Mapping.MappingSchema"/> instance once, configure mappings for it and use this <see cref="Mapping.MappingSchema"/> instance for all context instances.
	/// Default value: <see langword="false"/>.
	/// </param>
	/// <param name="PreferExistsForScalar">
	/// If <see langword="true"/>, EXISTS operator will be generated instead of IN operator for scalar values.
	/// <code>
	/// SELECT Value FROM MyEntity e WHERE EXISTS(SELECT * FROM MyEntity2 e2 WHERE e2.Value = e.Value)
	/// </code>
	/// vs
	/// <code>
	/// SELECT Value FROM MyEntity e WHERE Value IN (SELECT Value FROM MyEntity2 e2)
	/// </code>
	/// Default value: <see langword="false"/>.
	/// </param>
	/// <param name="PreferClientCalculation">
	/// When enabled, computed expressions in the final projection (arithmetic, conditionals, unary operations, and
	/// mapped members/methods that do not prefer server-side evaluation) are calculated on the client during
	/// materialization instead of being translated into additional SQL columns. Real database columns,
	/// already-built subqueries, expressions that prefer or require server-side evaluation (for example,
	/// members or methods mapped with <see cref="Sql.ExpressionAttribute.PreferServerSide"/> or
	/// <see cref="Sql.ExpressionAttribute.ServerSideOnly"/>), and some members and methods with a built-in translation
	/// (for example, <c>Math.Max</c>, <c>Sql.Abs</c>, <c>Math.Truncate</c> and <c>Sql.Truncate</c>) are still translated to SQL.
	/// Default value: <see langword="false"/>.
	/// </param>
	/// <param name="UpsertEmulationPolicy">
	/// Controls what happens when an <c>Upsert</c> cannot be expressed as a native single-statement upsert
	/// or <c>MERGE</c> for the target provider and would fall back to an emulated multi-statement
	/// <c>SELECT → UPDATE → INSERT</c> sequence (the three statements run as independent commands — wrap the
	/// call in a transaction if atomicity is required).
	/// <list type="bullet">
	///   <item><see cref="UpsertEmulationPolicy.Allow"/> (default) — perform the emulated fallback.</item>
	///   <item><see cref="UpsertEmulationPolicy.Throw"/> — reject it with <see cref="LinqToDBException"/> at build time.</item>
	/// </list>
	/// </param>
	/// <param name="DefaultEagerLoadingStrategy">
	/// Specifies the default <see cref="EagerLoadingStrategy"/> used for all LoadWith/ThenLoad eager-loading
	/// operations when no per-query strategy is set via <c>WithUnionLoadStrategy</c>, <c>WithKeyedLoadStrategy</c>, or <c>WithSeparateLoadStrategy</c>.
	/// Default value: <see cref="EagerLoadingStrategy.Default"/>.
	/// </param>
	/// <param name="ImplicitCollectionLoading">
	/// With <see cref="LinqToDB.ImplicitCollectionLoading.Throw"/>, a query that triggers an implicit eager load — a collection projected
	/// in a <c>Select</c> without being explicitly requested — throws <see cref="LinqToDBException"/> at
	/// build time; with <see cref="LinqToDB.ImplicitCollectionLoading.Allow"/> (the default) it is loaded as usual.
	/// <para>
	/// The guard is bypassed when the eager load is explicit: <c>LoadWith</c>/<c>ThenLoad</c> allows that
	/// one collection (other unmarked collections in the same query still throw), while a root
	/// <c>WithUnionLoadStrategy</c>/<c>WithKeyedLoadStrategy</c>/<c>WithSeparateLoadStrategy</c> marker opts
	/// the whole query in.
	/// </para>
	/// </param>
	/// <param name="OptimizeForSequentialAccess">
	/// Enables mapping expression to be compatible with <see cref="System.Data.CommandBehavior.SequentialAccess"/> behavior.
	/// Note that it doesn't switch linq2db to use <see cref="System.Data.CommandBehavior.SequentialAccess"/> behavior for
	/// queries, so this optimization could be used for <see cref="System.Data.CommandBehavior.Default"/> too.
	/// Default value: <see langword="false"/>.
	/// </param>
	/// <param name="UseDbBatch">
	/// When enabled and the provider supports the ADO.NET batching API (<c>DbConnection.CanCreateBatch</c>),
	/// combined multi-statement execution (for example eager loading run as one round-trip) is sent as a
	/// <c>DbBatch</c> — each statement carrying its own parameters — instead of one
	/// semicolon-concatenated command. Falls back to the concatenated command when the provider cannot batch, on target
	/// frameworks without the API (.NET Framework, .NET Standard 2.0), or when an <see cref="LinqToDB.Interceptors.ICommandInterceptor"/>
	/// is registered (batched commands bypass command interceptors).
	/// Default value: <see langword="true"/>.
	/// </param>
	/// <param name="UseCombinedCommands">
	/// Master switch for combined multi-statement execution: sending several statements of one logical operation as a
	/// single database round-trip and reading their result sets in order. It drives both consumers — eager loading
	/// (a main query plus its child collections collapse from N+1 round-trips to 1) and multi-step DML.
	/// <para>
	/// Off by default in 6.x because enabling it is observable, not merely faster: the emitted SQL changes shape
	/// (statements joined by <c>;</c>, sharing one parameter scope with deduplicated names), and with
	/// <see cref="UseDbBatch"/> the command travels a different ADO.NET path, which changes traced output. The
	/// read-consistency transaction around an eager load (<see cref="UseEagerLoadingTransaction"/>,
	/// <see cref="EagerLoadingIsolationLevel"/>) is not affected by this option. Planned to default to
	/// <see langword="true"/> in version 7.
	/// </para>
	/// <para>
	/// Still bounded by provider capability — a provider that does not report
	/// <see cref="LinqToDB.Internal.SqlProvider.SqlProviderFlags.IsMultiStatementBatchSupported"/> and
	/// <see cref="LinqToDB.Internal.SqlProvider.SqlProviderFlags.IsMultipleResultSetsSupported"/> stays sequential
	/// regardless of this option. <see cref="UseDbBatch"/> selects the backend wherever statements are combined.
	/// </para>
	/// <para>
	/// A query that runs while the context carries pending query hints stays sequential, eager load and multi-step DML
	/// alike: a hint applies to one command. An eager load also stays sequential when the context's type overrides
	/// <c>DataConnection.ProcessQuery</c>, which is applied by the per-command path the combined executor replaces, so
	/// combining would drop it from part of the load rather than all of it. Eager loads are combined only when the query
	/// runs on a <see cref="LinqToDB.Data.DataConnection"/> or a <see cref="LinqToDB.DataContext"/> (a remote context
	/// loads them sequentially), and never for a compiled query that returns a single element; children loaded by the
	/// KeyedQuery strategy always run as separate commands. Multi-step DML is combined on every context, a remote one
	/// included.
	/// </para>
	/// Default value: <see langword="false"/>.
	/// </param>
	/// <param name="UseEagerLoadingTransaction">
	/// Controls the transaction linq2db opens around an eager load — a query that loads child collections
	/// (<c>LoadWith</c>/<c>ThenLoad</c> or a collection projected in <c>Select</c>) — so that the main query and its
	/// child queries read the database in one transaction, protected from concurrent changes as far as its isolation
	/// level allows:
	/// - if <see langword="true"/> - the transaction is opened at <see cref="EagerLoadingIsolationLevel"/> unless one is
	/// already active (an explicit transaction or a <c>TransactionScope</c>);
	/// - if <see langword="false"/> - no transaction is opened.
	/// Default value: <see langword="true"/>.
	/// </param>
	/// <param name="EagerLoadingIsolationLevel">
	/// Isolation level of the transaction opened around an eager load (see <see cref="UseEagerLoadingTransaction"/>).
	/// When <see langword="null"/>, the data provider's default
	/// (<see cref="LinqToDB.Internal.SqlProvider.SqlProviderFlags.DefaultMultiQueryIsolationLevel"/>) is used.
	/// Default value: <see langword="null"/>.
	/// </param>
	public sealed record LinqOptions
	(
		// TODO: Remove in v7
		[property: Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		bool                      PreloadGroups               = false,
		bool                      IgnoreEmptyUpdate           = false,
		bool                      GenerateExpressionTest      = false,
		bool                      TraceMapperExpression       = false,
		bool                      ConcatenateOrderBy          = false,
		bool                      OptimizeJoins               = true,
		CompareNulls              CompareNulls                = CompareNulls.LikeClr,
		bool                      GuardGrouping               = true,
		bool                      DisableQueryCache           = false,
		TimeSpan?                 CacheSlidingExpiration      = default,
		// TODO: Remove in v7
		[property: Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		bool                      PreferApply                 = true,
		// TODO: Remove in v7
		[property: Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		bool                      KeepDistinctOrdered         = true,
		bool                      ParameterizeTakeSkip        = true,
		bool                      EnableContextSchemaEdit     = false,
		bool                      PreferExistsForScalar       = default,
		bool                      PreferClientCalculation     = default,
		UpsertEmulationPolicy     UpsertEmulationPolicy       = UpsertEmulationPolicy.Allow,
		EagerLoadingStrategy      DefaultEagerLoadingStrategy = EagerLoadingStrategy.Default,
		ImplicitCollectionLoading ImplicitCollectionLoading   = ImplicitCollectionLoading.Allow,
		bool                      OptimizeForSequentialAccess = false,
		bool                      UseDbBatch                  = true,
		// TODO: Default to true in v7 (#6214)
		bool                      UseCombinedCommands         = false,
		bool                      UseEagerLoadingTransaction  = true,
		IsolationLevel?           EagerLoadingIsolationLevel  = null
		// If you add another parameter here, don't forget to update
		// LinqOptions copy constructor and IConfigurationID.ConfigurationID,
		// and to keep a shipped signature as a binary-compat constructor / Deconstruct pair (see below).
	)
		: IOptionSet
	{
		public LinqOptions() : this(CacheSlidingExpiration : TimeSpan.FromHours(1))
		{
		}

		// Not dead code: this user-declared copy constructor replaces the compiler-synthesized one that every
		// `with` expression on this record invokes (see Configuration / DataOptionsExtensions). It intentionally
		// omits the [Obsolete] no-effect parameters (PreloadGroups, PreferApply, KeepDistinctOrdered) so synthesized
		// `with` paths don't reference obsolete members. Keep it in sync with new parameters (see note above).
		LinqOptions(LinqOptions original)
		{
			IgnoreEmptyUpdate           = original.IgnoreEmptyUpdate;
			GenerateExpressionTest      = original.GenerateExpressionTest;
			TraceMapperExpression       = original.TraceMapperExpression;
			ConcatenateOrderBy          = original.ConcatenateOrderBy;
			OptimizeJoins               = original.OptimizeJoins;
			CompareNulls                = original.CompareNulls;
			GuardGrouping               = original.GuardGrouping;
			DisableQueryCache           = original.DisableQueryCache;
			CacheSlidingExpiration      = original.CacheSlidingExpiration;
			ParameterizeTakeSkip        = original.ParameterizeTakeSkip;
			EnableContextSchemaEdit     = original.EnableContextSchemaEdit;
			PreferExistsForScalar       = original.PreferExistsForScalar;
			PreferClientCalculation     = original.PreferClientCalculation;
			UpsertEmulationPolicy       = original.UpsertEmulationPolicy;
			DefaultEagerLoadingStrategy = original.DefaultEagerLoadingStrategy;
			ImplicitCollectionLoading   = original.ImplicitCollectionLoading;
			OptimizeForSequentialAccess = original.OptimizeForSequentialAccess;
			UseDbBatch                  = original.UseDbBatch;
			UseCombinedCommands         = original.UseCombinedCommands;
			UseEagerLoadingTransaction  = original.UseEagerLoadingTransaction;
			EagerLoadingIsolationLevel  = original.EagerLoadingIsolationLevel;
		}

		/// <summary>
		/// Binary-compatibility overload of the record's positional constructor — mirrors the
		/// public ctor signature as it was before <see cref="UpsertEmulationPolicy"/> and the later options were added,
		/// so assemblies compiled against the previous linq2db release continue to load.
		/// </summary>
		// TODO: remove in v7 (binary-compat shim — drop together with the matching Deconstruct overload).
		[EditorBrowsable(EditorBrowsableState.Never)]
		public LinqOptions(
			bool         preloadGroups,
			bool         ignoreEmptyUpdate,
			bool         generateExpressionTest,
			bool         traceMapperExpression,
			bool         concatenateOrderBy,
			bool         optimizeJoins,
			CompareNulls compareNulls,
			bool         guardGrouping,
			bool         disableQueryCache,
			TimeSpan?    cacheSlidingExpiration,
			bool         preferApply,
			bool         keepDistinctOrdered,
			bool         parameterizeTakeSkip,
			bool         enableContextSchemaEdit,
			bool         preferExistsForScalar)
			: this(
				preloadGroups, ignoreEmptyUpdate, generateExpressionTest, traceMapperExpression,
				concatenateOrderBy, optimizeJoins, compareNulls, guardGrouping, disableQueryCache,
				cacheSlidingExpiration, preferApply, keepDistinctOrdered, parameterizeTakeSkip,
				enableContextSchemaEdit, preferExistsForScalar,
				PreferClientCalculation: default, UpsertEmulationPolicy: UpsertEmulationPolicy.Allow, OptimizeForSequentialAccess: default)
		{
		}

		/// <summary>
		/// Binary-compatibility overload of the record's <c>Deconstruct</c> — mirrors the
		/// method signature as it was before <see cref="UpsertEmulationPolicy"/> and the later options were added.
		/// </summary>
		// TODO: remove in v7 (binary-compat shim — drop together with the matching constructor overload).
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void Deconstruct(
			out bool         preloadGroups,
			out bool         ignoreEmptyUpdate,
			out bool         generateExpressionTest,
			out bool         traceMapperExpression,
			out bool         concatenateOrderBy,
			out bool         optimizeJoins,
			out CompareNulls compareNulls,
			out bool         guardGrouping,
			out bool         disableQueryCache,
			out TimeSpan?    cacheSlidingExpiration,
			out bool         preferApply,
			out bool         keepDistinctOrdered,
			out bool         parameterizeTakeSkip,
			out bool         enableContextSchemaEdit,
			out bool         preferExistsForScalar)
		{
			Deconstruct(
				out preloadGroups, out ignoreEmptyUpdate, out generateExpressionTest, out traceMapperExpression,
				out concatenateOrderBy, out optimizeJoins, out compareNulls, out guardGrouping, out disableQueryCache,
				out cacheSlidingExpiration, out preferApply, out keepDistinctOrdered, out parameterizeTakeSkip,
				out enableContextSchemaEdit, out preferExistsForScalar,
				out _, out _, out _, out _, out _, out _, out _, out _, out _);
		}

		/// <summary>
		/// Binary-compatibility overload of the record's positional constructor — mirrors the
		/// public ctor signature as it was before <see cref="UseDbBatch"/> and <see cref="UseCombinedCommands"/> were added,
		/// so assemblies compiled against the previous linq2db release continue to load.
		/// </summary>
		// TODO: remove in v7 (binary-compat shim — drop together with the matching Deconstruct overload).
		[EditorBrowsable(EditorBrowsableState.Never)]
		public LinqOptions(
			bool                      preloadGroups,
			bool                      ignoreEmptyUpdate,
			bool                      generateExpressionTest,
			bool                      traceMapperExpression,
			bool                      concatenateOrderBy,
			bool                      optimizeJoins,
			CompareNulls              compareNulls,
			bool                      guardGrouping,
			bool                      disableQueryCache,
			TimeSpan?                 cacheSlidingExpiration,
			bool                      preferApply,
			bool                      keepDistinctOrdered,
			bool                      parameterizeTakeSkip,
			bool                      enableContextSchemaEdit,
			bool                      preferExistsForScalar,
			bool                      preferClientCalculation,
			UpsertEmulationPolicy     upsertEmulationPolicy,
			EagerLoadingStrategy      defaultEagerLoadingStrategy,
			ImplicitCollectionLoading implicitCollectionLoading,
			bool                      optimizeForSequentialAccess)
			: this(
				preloadGroups, ignoreEmptyUpdate, generateExpressionTest, traceMapperExpression,
				concatenateOrderBy, optimizeJoins, compareNulls, guardGrouping, disableQueryCache,
				cacheSlidingExpiration, preferApply, keepDistinctOrdered, parameterizeTakeSkip,
				enableContextSchemaEdit, preferExistsForScalar, preferClientCalculation, upsertEmulationPolicy,
				defaultEagerLoadingStrategy, implicitCollectionLoading, optimizeForSequentialAccess,
				UseDbBatch: true, UseCombinedCommands: false)
		{
		}

		/// <summary>
		/// Binary-compatibility overload of the record's <c>Deconstruct</c> — mirrors the
		/// method signature as it was before <see cref="UseDbBatch"/> and <see cref="UseCombinedCommands"/> were added.
		/// </summary>
		// TODO: remove in v7 (binary-compat shim — drop together with the matching constructor overload).
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void Deconstruct(
			out bool                      preloadGroups,
			out bool                      ignoreEmptyUpdate,
			out bool                      generateExpressionTest,
			out bool                      traceMapperExpression,
			out bool                      concatenateOrderBy,
			out bool                      optimizeJoins,
			out CompareNulls              compareNulls,
			out bool                      guardGrouping,
			out bool                      disableQueryCache,
			out TimeSpan?                 cacheSlidingExpiration,
			out bool                      preferApply,
			out bool                      keepDistinctOrdered,
			out bool                      parameterizeTakeSkip,
			out bool                      enableContextSchemaEdit,
			out bool                      preferExistsForScalar,
			out bool                      preferClientCalculation,
			out UpsertEmulationPolicy     upsertEmulationPolicy,
			out EagerLoadingStrategy      defaultEagerLoadingStrategy,
			out ImplicitCollectionLoading implicitCollectionLoading,
			out bool                      optimizeForSequentialAccess)
		{
			Deconstruct(
				out preloadGroups, out ignoreEmptyUpdate, out generateExpressionTest, out traceMapperExpression,
				out concatenateOrderBy, out optimizeJoins, out compareNulls, out guardGrouping, out disableQueryCache,
				out cacheSlidingExpiration, out preferApply, out keepDistinctOrdered, out parameterizeTakeSkip,
				out enableContextSchemaEdit, out preferExistsForScalar, out preferClientCalculation, out upsertEmulationPolicy,
				out defaultEagerLoadingStrategy, out implicitCollectionLoading, out optimizeForSequentialAccess,
				out _, out _, out _, out _);
		}

		/// <summary>
		/// Binary-compatibility overload of the record's positional constructor — mirrors the
		/// public ctor signature as it was before <see cref="UseEagerLoadingTransaction"/> and <see cref="EagerLoadingIsolationLevel"/>
		/// were added, so assemblies compiled against the previous linq2db release continue to load.
		/// </summary>
		// TODO: remove in v7 (binary-compat shim — drop together with the matching Deconstruct overload).
		[EditorBrowsable(EditorBrowsableState.Never)]
		public LinqOptions(
			bool                      preloadGroups,
			bool                      ignoreEmptyUpdate,
			bool                      generateExpressionTest,
			bool                      traceMapperExpression,
			bool                      concatenateOrderBy,
			bool                      optimizeJoins,
			CompareNulls              compareNulls,
			bool                      guardGrouping,
			bool                      disableQueryCache,
			TimeSpan?                 cacheSlidingExpiration,
			bool                      preferApply,
			bool                      keepDistinctOrdered,
			bool                      parameterizeTakeSkip,
			bool                      enableContextSchemaEdit,
			bool                      preferExistsForScalar,
			bool                      preferClientCalculation,
			UpsertEmulationPolicy     upsertEmulationPolicy,
			EagerLoadingStrategy      defaultEagerLoadingStrategy,
			ImplicitCollectionLoading implicitCollectionLoading,
			bool                      optimizeForSequentialAccess,
			bool                      useDbBatch,
			bool                      useCombinedCommands)
			: this(
				preloadGroups, ignoreEmptyUpdate, generateExpressionTest, traceMapperExpression,
				concatenateOrderBy, optimizeJoins, compareNulls, guardGrouping, disableQueryCache,
				cacheSlidingExpiration, preferApply, keepDistinctOrdered, parameterizeTakeSkip,
				enableContextSchemaEdit, preferExistsForScalar, preferClientCalculation, upsertEmulationPolicy,
				defaultEagerLoadingStrategy, implicitCollectionLoading, optimizeForSequentialAccess,
				useDbBatch, useCombinedCommands,
				UseEagerLoadingTransaction: true, EagerLoadingIsolationLevel: null)
		{
		}

		/// <summary>
		/// Binary-compatibility overload of the record's <c>Deconstruct</c> — mirrors the
		/// method signature as it was before <see cref="UseEagerLoadingTransaction"/> and <see cref="EagerLoadingIsolationLevel"/>
		/// were added.
		/// </summary>
		// TODO: remove in v7 (binary-compat shim — drop together with the matching constructor overload).
		[EditorBrowsable(EditorBrowsableState.Never)]
		public void Deconstruct(
			out bool                      preloadGroups,
			out bool                      ignoreEmptyUpdate,
			out bool                      generateExpressionTest,
			out bool                      traceMapperExpression,
			out bool                      concatenateOrderBy,
			out bool                      optimizeJoins,
			out CompareNulls              compareNulls,
			out bool                      guardGrouping,
			out bool                      disableQueryCache,
			out TimeSpan?                 cacheSlidingExpiration,
			out bool                      preferApply,
			out bool                      keepDistinctOrdered,
			out bool                      parameterizeTakeSkip,
			out bool                      enableContextSchemaEdit,
			out bool                      preferExistsForScalar,
			out bool                      preferClientCalculation,
			out UpsertEmulationPolicy     upsertEmulationPolicy,
			out EagerLoadingStrategy      defaultEagerLoadingStrategy,
			out ImplicitCollectionLoading implicitCollectionLoading,
			out bool                      optimizeForSequentialAccess,
			out bool                      useDbBatch,
			out bool                      useCombinedCommands)
		{
			Deconstruct(
				out preloadGroups, out ignoreEmptyUpdate, out generateExpressionTest, out traceMapperExpression,
				out concatenateOrderBy, out optimizeJoins, out compareNulls, out guardGrouping, out disableQueryCache,
				out cacheSlidingExpiration, out preferApply, out keepDistinctOrdered, out parameterizeTakeSkip,
				out enableContextSchemaEdit, out preferExistsForScalar, out preferClientCalculation, out upsertEmulationPolicy,
				out defaultEagerLoadingStrategy, out implicitCollectionLoading, out optimizeForSequentialAccess,
				out useDbBatch, out useCombinedCommands,
				out _, out _);
		}

		int? _configurationID;
		int IConfigurationID.ConfigurationID
		{
			get
			{
				if (_configurationID == null)
				{
					using var idBuilder = new IdentifierBuilder();
					_configurationID = idBuilder
						.Add(IgnoreEmptyUpdate)
						.Add(GenerateExpressionTest)
						.Add(TraceMapperExpression)
						.Add(ConcatenateOrderBy)
						.Add(OptimizeJoins)
						.Add((int)CompareNulls)
						.Add(GuardGrouping)
						.Add(DisableQueryCache)
						.Add(CacheSlidingExpiration)
						.Add(ParameterizeTakeSkip)
						.Add(EnableContextSchemaEdit)
						.Add(PreferExistsForScalar)
						.Add(PreferClientCalculation)
						.Add((int)UpsertEmulationPolicy)
						.Add((int)DefaultEagerLoadingStrategy)
						.Add((int)ImplicitCollectionLoading)
						.Add(OptimizeForSequentialAccess)
						.Add(UseDbBatch)
						.Add(UseCombinedCommands)
						.Add(UseEagerLoadingTransaction)
						.Add((int?)EagerLoadingIsolationLevel)
						.CreateID();
				}

				return _configurationID.Value;
			}
		}

		public TimeSpan CacheSlidingExpirationOrDefault => CacheSlidingExpiration ?? TimeSpan.FromHours(1);

		#region Default Options

		static LinqOptions _default = new();

		/// <summary>
		/// Gets default <see cref="LinqOptions"/> instance.
		/// </summary>
		public static LinqOptions Default
		{
			get => _default;
			set
			{
				_default = value;
				DataConnection.ResetDefaultOptions();
				DataConnection.ConnectionOptionsByConfigurationString.Clear();
			}
		}

		/// <inheritdoc />
		IOptionSet IOptionSet.Default => Default;

		#endregion

		#region IEquatable implementation

		public bool Equals([NotNullWhen(true)] LinqOptions? other)
		{
			if (ReferenceEquals(null, other)) return false;
			if (ReferenceEquals(this, other)) return true;

			return ((IOptionSet)this).ConfigurationID == ((IOptionSet)other).ConfigurationID;
		}

		public override int GetHashCode()
		{
			return ((IOptionSet)this).ConfigurationID;
		}

		#endregion
	}
}
