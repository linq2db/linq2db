using System;
using System.ComponentModel;
using System.Data;
using System.Linq.Expressions;
using System.Threading.Tasks;

using JetBrains.Annotations;

using LinqToDB.Data;
using LinqToDB.Data.RetryPolicy;
using LinqToDB.Internal.Mapping;
using LinqToDB.Linq;

#if SUPPORTS_COMPOSITE_FORMAT
using System.Text;
#endif

namespace LinqToDB.Common
{
	/// <summary>
	/// Contains global linq2db settings.
	/// </summary>
	[PublicAPI]
	public static class Configuration
	{
		/// <summary>
		/// If <see langword="true" /> - structures (except primitive values including enums) will be treated as scalar types during mapping;
		/// otherwise they will be treated the same way as classes.
		/// Default value: <see langword="false"/>.
		/// </summary>
		// TODO: Remove in v7
		[Obsolete("This API planned for removal in version 7. Use MappingSchema.SetScalarType or ScalarTypeAttribute to configure scalar structs"), EditorBrowsable(EditorBrowsableState.Never)]
		public static bool IsStructIsScalarType = false;

		/// <summary>
		/// If <see langword="true" /> - Enum values are stored as by calling ToString().
		/// Default value: <see langword="true" />.
		/// </summary>
		[Obsolete("This API doesn't have any effect and planned for removal in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static bool UseEnumValueNameForStringColumns = true;

		/// <summary>
		///	<b>Obsolete</b>: All <see cref="Task"/>s are now awaited using <c>ConfigureAwait(false)</c>. Please remove references to this property.
		/// </summary>
		// TODO: Remove in v7
		[Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
		public static bool ContinueOnCapturedContext;

		/// <summary>
		/// Enables mapping expression to be compatible with <see cref="CommandBehavior.SequentialAccess"/> behavior.
		/// Note that it doesn't switch linq2db to use <see cref="CommandBehavior.SequentialAccess"/> behavior for
		/// queries, so this optimization could be used for <see cref="CommandBehavior.Default"/> too.
		/// Default value: <see langword="false"/>.
		/// </summary>
		/// <remarks>
		/// This is a process-global default for the <see cref="LinqOptions.OptimizeForSequentialAccess"/> context option;
		/// prefer setting it per-context via <see cref="DataOptionsExtensions.UseOptimizeForSequentialAccess"/> when
		/// different contexts (e.g. parallel test lanes) need different values.
		/// </remarks>
		public static bool OptimizeForSequentialAccess
		{
			get => Linq.Options.OptimizeForSequentialAccess;
			set
			{
				if (Linq.Options.OptimizeForSequentialAccess != value)
					Linq.Options = Linq.Options with { OptimizeForSequentialAccess = value };
			}
		}

		/// <summary>
		/// Determines the length after which logging of binary data in SQL will be truncated.
		/// This is to avoid Out-Of-Memory exceptions when getting SqlText from <see cref="TraceInfo"/>.
		/// </summary>
		/// <remarks>
		/// This value defaults to 100.
		/// Use a value of -1 to disable and always log full binary.
		/// Set to 0 to truncate all binary data.
		/// </remarks>
		public static int MaxBinaryParameterLengthLogging { get; set; } = 100;

		/// <summary>
		/// Determines the length after which logging of string data in SQL will be truncated.
		/// This is to avoid Out-Of-Memory exceptions when getting SqlText from <see cref="TraceInfo"/>.
		/// </summary>
		/// <remarks>
		/// This value defaults to 200.
		/// Use a value of -1 to disable and always log full string.
		/// Set to 0 to truncate all string data.
		/// </remarks>
		public static int MaxStringParameterLengthLogging { get; set; } = 200;

		/// <summary>
		/// Determines number of items after which logging of collection data in SQL will be truncated.
		/// This is to avoid Out-Of-Memory exceptions when getting SqlText from <see cref="TraceInfo"/>.
		/// </summary>
		/// <remarks>
		/// This value defaults to 8 elements.
		/// Use a value of -1 to disable and always log full collection.
		/// Set to 0 to truncate all data.
		/// </remarks>
		public static int MaxArrayParameterLengthLogging { get; set; } = 8;

		/// <summary>
		/// Whether or not Nullable Reference Types annotations from C#
		/// are read and taken into consideration to determine if a
		/// column or association can be null.
		/// Nullable Types can be overriden with explicit CanBeNull
		/// annotations in [Column], [Association], or [Nullable].
		/// </summary>
		/// <remarks>Defaults to false.</remarks>
		public static bool UseNullableTypesMetadata
		{
			get;
			set
			{
				// Can't change the default value of "false" on platforms where nullable metadata is unavailable.
				if (value) Nullability.EnsureSupport();
				field = value;
			}
		}

		/// <summary>
		/// Enables tracing of object materialization activity. It can significantly break performance if tracing consumer performs slow, so it is disabled by default.
		/// </summary>
		public static bool TraceMaterializationActivity { get; set; }

		/// <summary>
		/// Maximum number of hops to other threads during translation.
		/// When all threads used up, application will throw <see cref="InsufficientExecutionStackException"/>.
		/// To disable this feature and produce <see cref="StackOverflowException"/> when stack is used up, set -1 as value.
		/// Default value: 5.
		/// </summary>
		public static int TranslationThreadMaxHopCount { get; set; } = 5;

		public static class Data
		{
			/// <summary>
			/// Enables throwing of <see cref="ObjectDisposedException"/> when access disposed <see cref="DataConnection"/> instance.
			/// Default value: <see langword="true" />.
			/// </summary>
			// TODO: Remove in v7
			[Obsolete("This API scheduled for removal in v7"), EditorBrowsable(EditorBrowsableState.Never)]
			public static bool ThrowOnDisposed = true;

			/// <summary>
			/// Controls behavior of bulk copy timeout if <see cref="BulkCopyOptions.BulkCopyTimeout"/> is not provided.
			/// - if <see langword="true" /> - the currently set command timeout on the <see cref="DataConnection"/> is used
			/// - if <see langword="false"/> - command timeout is infinite.
			/// Default value: <see langword="false"/>.
			/// </summary>
			public static bool BulkCopyUseConnectionCommandTimeout;
		}

		// N: supported in options

		/// <summary>
		/// LINQ query settings.
		/// </summary>
		[PublicAPI]
		public static class Linq
		{
			/// <summary>
			/// Default <see cref="LinqOptions"/> options. Automatically synchronized with other settings in <see cref="Linq"/> class.
			/// </summary>
			public  static LinqOptions Options
			{
				get => LinqOptions.Default;
				set => LinqOptions.Default = value;
			}

			/// <summary>
			/// Controls how group data for LINQ queries ended with GroupBy will be loaded:
			/// - if <see langword="true"/> - group data will be loaded together with main query, resulting in 1 + N queries, where N - number of groups;
			/// - if <see langword="false"/> - group data will be loaded when you call enumerator for specific group <see cref="System.Linq.IGrouping{TKey, TElement}"/>.
			/// Default value: <see langword="false"/>.
			/// </summary>
			// TODO: Remove in v7
			[Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
			public static bool PreloadGroups { get; set; }

			/// <summary>
			/// Controls behavior of linq2db when there is no updateable fields in Update query:
			/// - if <see langword="true"/> - query not executed and Update operation returns 0 as number of affected records;
			/// - if <see langword="false"/> - <see cref="LinqToDBException"/> will be thrown.
			/// Default value: <see langword="false"/>.
			/// </summary>
			public static bool IgnoreEmptyUpdate
			{
				get => Options.IgnoreEmptyUpdate;
				set
				{
					if (Options.IgnoreEmptyUpdate != value)
						Options = Options with { IgnoreEmptyUpdate = value };
				}
			}

			/// <summary>
			/// Enables generation of test class for each LINQ query, executed while this option is enabled.
			/// This option could be useful for issue reporting, when you need to provide reproducible case.
			/// Test file will be placed to <c>linq2db</c> subfolder of temp folder and exact file path will be logged
			/// to data connection tracing infrastructure.
			/// See <see cref="DataConnection.TraceSwitch"/> for more details.
			/// Default value: <see langword="false"/>.
			/// </summary>
			public static bool GenerateExpressionTest
			{
				get => Options.GenerateExpressionTest;
				set
				{
					if (Options.GenerateExpressionTest != value)
						Options = Options with { GenerateExpressionTest = value };
				}
			}

			/// <summary>
			/// Enables logging of generated mapping expression to data connection tracing infrastructure.
			/// See <see cref="DataConnection.TraceSwitch"/> for more details.
			/// Default value: <see langword="false"/>.
			/// </summary>
			public static bool TraceMapperExpression
			{
				get => Options.TraceMapperExpression;
				set
				{
					if (Options.TraceMapperExpression != value)
						Options = Options with { TraceMapperExpression = value };
				}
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
			/// // <c><see cref="ConcatenateOrderBy"/>=true</c> - non-first OrderBy* calls treated as ordering continuation (non-standard)
			/// ORDER BY p.FIRST_NAME, p.LAST_NAME
			/// 
			/// // <c><see cref="ConcatenateOrderBy"/>=false</c> - last OrderBy* calls have higher priority like they should per API documentation
			/// ORDER BY p.LAST_NAME, p.FIRST_NAME
			/// 
			/// // to completely discard old sort specification, use <see cref="LinqExtensions.RemoveOrderBy{TSource}(System.Linq.IQueryable{TSource})"/> API:
			/// query.OrderBy(r => r.FirstName).RemoveOrderBy().OrderBy(r => r.LastName)
			/// 
			/// // for any <see cref="ConcatenateOrderBy"/> value will produce
			/// ORDER BY p.LAST_NAME
			/// </code>
			/// </para>
			/// </summary>
			public static bool ConcatenateOrderBy
			{
				get => Options.ConcatenateOrderBy;
				set
				{
					if (Options.ConcatenateOrderBy != value)
						Options = Options with { ConcatenateOrderBy = value };
				}
			}

			/// <summary>
			/// Controls behavior, when LINQ query chain contains multiple <see cref="System.Linq.Queryable.OrderBy{TSource, TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> or <see cref="System.Linq.Queryable.OrderByDescending{TSource, TKey}(System.Linq.IQueryable{TSource}, Expression{Func{TSource, TKey}})"/> calls:
			/// - if <see langword="true"/> - non-first OrderBy* call will be treated as ThenBy* call;
			/// - if <see langword="false"/> - OrderBy* call will discard sort specifications, added by previous OrderBy* and ThenBy* calls.
			/// Default value: <see langword="false"/>.
			/// </summary>
			// TODO: Remove in v7
			[property: Obsolete("This API was renamed to ConcatenateOrderBy. Compatibility alias will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
			public static bool DoNotClearOrderBys
			{
				get => Options.ConcatenateOrderBy;
				set
				{
					if (Options.ConcatenateOrderBy != value)
						Options = Options with { ConcatenateOrderBy = value };
				}
			}

			/// <summary>
			/// If enabled, linq2db will try to reduce number of generated SQL JOINs for LINQ query.
			/// Attempted optimizations:
			/// - removes duplicate joins by unique target table key;
			/// - removes self-joins by unique key;
			/// - removes left joins if joined table is not used in query.
			/// Default value: <see langword="true"/>.
			/// </summary>
			public static bool OptimizeJoins
			{
				get => Options.OptimizeJoins;
				set
				{
					if (Options.OptimizeJoins != value)
						Options = Options with { OptimizeJoins = value };
				}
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
			public static CompareNulls CompareNulls
			{
				get => Options.CompareNulls;
				set
				{
					if (Options.CompareNulls != value)
						Options = Options with { CompareNulls = value };
				}
			}

			// TODO: Remove in v7
			[Obsolete("Use CompareNulls instead: true maps to LikeClr and false to LikeSqlExceptParameters. This option will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
			public static bool CompareNullsAsValues
			{
				get => CompareNulls == CompareNulls.LikeClr;
				set => CompareNulls = value ? CompareNulls.LikeClr : CompareNulls.LikeSqlExceptParameters;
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
			public static bool GuardGrouping
			{
				get => Options.GuardGrouping;
				set
				{
					if (Options.GuardGrouping != value)
						Options = Options with { GuardGrouping = value };
				}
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
			public static bool DisableQueryCache
			{
				get => Options.DisableQueryCache;
				set
				{
					if (Options.DisableQueryCache != value)
						Options = Options with { DisableQueryCache = value };
				}
			}

			/// <summary>
			/// Specifies timeout when query will be evicted from cache since last execution of query.
			/// Default value is 1 hour.
			/// </summary>
			public static TimeSpan CacheSlidingExpiration
			{
				get => Options.CacheSlidingExpirationOrDefault;
				set
				{
					if (Options.CacheSlidingExpiration != value)
						Options = Options with { CacheSlidingExpiration = value };
				}
			}

			/// <summary>
			/// Used to generate CROSS APPLY or OUTER APPLY if possible.
			/// Default value: <see langword="true"/>.
			/// </summary>
			// TODO: Remove in v7
			[Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
			public static bool PreferApply { get; set; }

			/// <summary>
			/// Allows SQL generation to automatically transform
			/// <code>SELECT DISTINCT value FROM Table ORDER BY date</code>
			/// Into GROUP BY equivalent if syntax is not supported
			/// Default value: <see langword="true"/>.
			/// </summary>
			// TODO: Remove in v7
			[Obsolete("This API doesn't have effect anymore and will be removed in version 7"), EditorBrowsable(EditorBrowsableState.Never)]
			public static bool KeepDistinctOrdered { get; set; }

			/// <summary>
			/// Enables Take/Skip parameterization.
			/// Default value: <see langword="true"/>.
			/// </summary>
			public static bool ParameterizeTakeSkip
			{
				get => Options.ParameterizeTakeSkip;
				set
				{
					if (Options.ParameterizeTakeSkip != value)
						Options = Options with { ParameterizeTakeSkip = value };
				}
			}

			/// <summary>
			/// If <see langword="true"/>, user could add new mappings to context mapping schems (<see cref="IDataContext.MappingSchema"/>).
			/// Otherwise <see cref="LinqToDBException"/> will be generated on locked mapping schema edit attempt.
			/// It is not recommended to enable this option as it has performance implications.
			/// Proper approach is to create single <see cref="Mapping.MappingSchema"/> instance once, configure mappings for it and use this <see cref="Mapping.MappingSchema"/> instance for all context instances.
			/// Default value: <see langword="false"/>.
			/// </summary>
			public static bool EnableContextSchemaEdit
			{
				get => Options.EnableContextSchemaEdit;
				set
				{
					if (Options.EnableContextSchemaEdit != value)
						Options = Options with { EnableContextSchemaEdit = value };
				}
			}

			/// <summary>
			/// When enabled, computed expressions in the final projection are calculated on the client during
			/// materialization instead of being translated into additional SQL columns. Which expressions move is
			/// described on <see cref="LinqOptions.PreferClientCalculation"/>.
			/// Default value: <see langword="false"/>.
			/// </summary>
			/// <remarks>
			/// This is a process-global default for the <see cref="LinqOptions.PreferClientCalculation"/> context option;
			/// prefer setting it per-context via <see cref="DataOptionsExtensions.UsePreferClientCalculation"/> when
			/// different contexts (e.g. parallel test lanes) need different values.
			/// </remarks>
			public static bool PreferClientCalculation
			{
				get => Options.PreferClientCalculation;
				set
				{
					if (Options.PreferClientCalculation != value)
						Options = Options with { PreferClientCalculation = value };
				}
			}

			/// <summary>
			/// Enables combined multi-statement execution: several statements of one logical operation are sent as a single
			/// database round-trip and their result sets read in order. Drives both eager loading (a main query plus its child
			/// collections collapse from N+1 round-trips to 1) and multi-step DML.
			/// Default value: <see langword="false"/>.
			/// </summary>
			/// <remarks>
			/// This is a process-global default for the <see cref="LinqOptions.UseCombinedCommands"/> context option; prefer
			/// setting it per-context via <see cref="DataOptionsExtensions.UseCombinedCommands"/> when different contexts need
			/// different values. Enabling it is observable, not merely faster — <see cref="LinqOptions.UseCombinedCommands"/>
			/// documents what changes, and it is planned to default to <see langword="true"/> in version 7.
			/// </remarks>
			public static bool UseCombinedCommands
			{
				get => Options.UseCombinedCommands;
				set
				{
					if (Options.UseCombinedCommands != value)
						Options = Options with { UseCombinedCommands = value };
				}
			}

			/// <summary>
			/// Selects the backend used for combined multi-statement execution: the ADO.NET <c>DbBatch</c> API when the
			/// provider supports it, or a single semicolon-concatenated command otherwise. Has no effect where statements are
			/// not combined.
			/// Default value: <see langword="true"/>.
			/// </summary>
			/// <remarks>
			/// This is a process-global default for the <see cref="LinqOptions.UseDbBatch"/> context option; prefer setting it
			/// per-context via <see cref="DataOptionsExtensions.UseDbBatch"/> when different contexts need different values.
			/// </remarks>
			public static bool UseDbBatch
			{
				get => Options.UseDbBatch;
				set
				{
					if (Options.UseDbBatch != value)
						Options = Options with { UseDbBatch = value };
				}
			}

			/// <summary>
			/// Controls the transaction linq2db opens around an eager load, in which the main query and its child queries
			/// read the database. When disabled, no transaction is opened.
			/// Default value: <see langword="true"/>.
			/// </summary>
			/// <remarks>
			/// This is a process-global default for the <see cref="LinqOptions.UseEagerLoadingTransaction"/> context option;
			/// prefer setting it per-context via <see cref="DataOptionsExtensions.UseEagerLoadingTransaction"/> when different
			/// contexts need different values.
			/// </remarks>
			public static bool UseEagerLoadingTransaction
			{
				get => Options.UseEagerLoadingTransaction;
				set
				{
					if (Options.UseEagerLoadingTransaction != value)
						Options = Options with { UseEagerLoadingTransaction = value };
				}
			}

			/// <summary>
			/// Isolation level of the transaction opened around an eager load (see <see cref="UseEagerLoadingTransaction"/>).
			/// When <see langword="null"/>, the data provider's default
			/// (<see cref="LinqToDB.Internal.SqlProvider.SqlProviderFlags.DefaultMultiQueryIsolationLevel"/>) is used.
			/// Default value: <see langword="null"/>.
			/// </summary>
			/// <remarks>
			/// This is a process-global default for the <see cref="LinqOptions.EagerLoadingIsolationLevel"/> context option;
			/// prefer setting it per-context via <see cref="DataOptionsExtensions.UseEagerLoadingIsolationLevel"/> when
			/// different contexts need different values.
			/// </remarks>
			public static IsolationLevel? EagerLoadingIsolationLevel
			{
				get => Options.EagerLoadingIsolationLevel;
				set
				{
					if (Options.EagerLoadingIsolationLevel != value)
						Options = Options with { EagerLoadingIsolationLevel = value };
				}
			}
		}

		/// <summary>
		/// SqlServer specific global settings.
		/// </summary>
		[PublicAPI]
		public static class SqlServer
		{
			/// <summary>
			/// if set to <see langword="true" />, SchemaProvider uses <see cref="CommandBehavior.SchemaOnly"/> to get metadata.
			/// Otherwise, the <c>sp_describe_first_result_set</c> sproc is used.
			/// Default value: <see langword="false"/>.
			/// </summary>
			public static bool UseSchemaOnlyToGetSchema;
		}

		/// <summary>
		/// Remote context global settings.
		/// </summary>
		[PublicAPI]
		public static class LinqService
		{
			/// <summary>
			/// Controls format of type name, sent over remote context:
			/// - if <see langword="true" /> - name from <see cref="Type.AssemblyQualifiedName"/> used;
			/// - if <see langword="false"/> - name from <see cref="Type.FullName"/> used.
			/// Default value: <see langword="false"/>.
			/// </summary>
			public static bool SerializeAssemblyQualifiedName;

			/// <summary>
			/// Controls behavior of Linq To DB, when it cannot load <see cref="Type"/> by type name on query deserialization:
			/// - if <see langword="true" /> - <see cref="LinqToDBException"/> will be thrown;
			/// - if <see langword="false"/> - type load error will be ignored.
			/// Default value: <see langword="false"/>.
			/// </summary>
			public static bool ThrowUnresolvedTypeException;

			/// <summary>
			/// Digits of the longest <see cref="System.Numerics.BigInteger"/> value a remote context reads from text: on the
			/// server from a trusted client's request (an untrusted client is limited to 4096 digits regardless), and on the
			/// client from the server's response. Parsing takes time quadratic in the digits on .NET Framework. Values read from a
			/// database are not limited. <c>0</c> means no limit.
			/// Default value: <c>4096</c>, wider than every provider's widest integer.
			/// </summary>
			public static int MaxBigIntegerDigits = 4096;

			/// <summary>
			/// Most namespace declarations (<c>xmlns</c>) in an XML value a remote context reads from text, as an
			/// <see cref="System.Xml.Linq.XDocument"/>, <see cref="System.Xml.Linq.XElement"/> or <see cref="System.Xml.XmlDocument"/>:
			/// on the server from a trusted client's request (an untrusted client is limited to 1024 regardless), and on the client
			/// from the server's response. Parsing takes time that grows faster than the text with nested namespace scopes. Values
			/// read from a database are not limited. <c>0</c> means no limit.
			/// Default value: <c>1024</c>.
			/// </summary>
			public static int MaxXmlNamespaceDeclarations = 1024;
		}

		/// <summary>
		/// Retry policy global settings.
		/// </summary>
		[PublicAPI]
		public static class RetryPolicy
		{
			/// <summary>
			/// Default <see cref="RetryPolicyOptions"/> options. Automatically synchronized with other settings in <see cref="RetryPolicy"/> class.
			/// </summary>
			public static  RetryPolicyOptions Options
			{
				get => RetryPolicyOptions.Default;
				set => RetryPolicyOptions.Default = value;
			}

			/// <summary>
			/// Retry policy factory method, used to create retry policy for new <see cref="DataConnection"/> instance.
			/// If factory method is not set, retry policy is not used.
			/// Not set by default.
			/// </summary>
			public static Func<DataConnection,IRetryPolicy?>? Factory
			{
				get => Options.Factory;
				set => Options = Options with { Factory = value };
			}

			/// <summary>
			/// Status of use of default retry policy.
			/// Getter returns <see langword="true"/> if default retry policy used, and false if custom retry policy used or retry policy is not set.
			/// Setter sets <see cref="Factory"/> to default retry policy factory if <paramref name="value"/> is <see langword="true"/>, otherwise removes retry policy.
			/// </summary>
			public static bool UseDefaultPolicy
			{
				get => Factory == DefaultRetryPolicyFactory.GetRetryPolicy;
				set => Factory = value ? DefaultRetryPolicyFactory.GetRetryPolicy : null;
			}

			/// <summary>
			/// The default number of retry attempts.
			/// Default value: <c>5</c>.
			/// </summary>
			public static int DefaultMaxRetryCount
			{
				get => Options.MaxRetryCount;
				set => Options = Options with { MaxRetryCount = value };
			}

			/// <summary>
			/// The default maximum time delay between retries, must be nonnegative.
			/// Default value: 30 seconds.
			/// </summary>
			public static TimeSpan DefaultMaxDelay
			{
				get => Options.MaxDelay;
				set => Options = Options with { MaxDelay = value };
			}

			/// <summary>
			/// The default maximum random factor, must not be lesser than 1.
			/// Default value: <c>1.1</c>.
			/// </summary>
			public static double DefaultRandomFactor
			{
				get => Options.RandomFactor;
				set => Options = Options with { RandomFactor = value };
			}

			/// <summary>
			/// The default base for the exponential function used to compute the delay between retries, must not be lesser than 1.
			/// Default value: <c>2</c>.
			/// </summary>
			public static double DefaultExponentialBase
			{
				get => Options.ExponentialBase;
				set => Options = Options with { ExponentialBase = value };
			}

			/// <summary>
			/// The default coefficient for the exponential function used to compute the delay between retries, must be nonnegative.
			/// Default value: 1 second.
			/// </summary>
			public static TimeSpan DefaultCoefficient
			{
				get => Options.Coefficient;
				set => Options = Options with { Coefficient = value };
			}
		}

		/// <summary>
		/// SQL generation global settings.
		/// </summary>
		[PublicAPI]
		public static class Sql
		{
			/// <summary>
			/// Default <see cref="SqlOptions"/> options. Automatically synchronized with other settings in <see cref="Sql"/> class.
			/// </summary>
			public static SqlOptions Options
			{
				get => SqlOptions.Default;
				set => SqlOptions.Default = value;
			}

			/// <summary>
			/// Format for association alias.
			/// <para>
			/// Default value: <c>"a_{0}"</c>.
			/// </para>
			/// <example>
			/// In the following query
			/// <code>
			/// var query = from child in db.Child
			///    select new
			///    {
			///       child.ChildID,
			///       child.Parent.Value1
			///    };
			/// </code>
			/// for association <c>Parent</c> will be generated association <c>A_Parent</c> in resulting SQL.
			/// <code>
			/// SELECT
			///	   [child].[ChildID],
			///	   [a_Parent].[Value1]
			/// FROM
			///	   [Child] [child]
			///       LEFT JOIN [Parent] [a_Parent] ON ([child].[ParentID] = [a_Parent].[ParentID])
			/// </code>
			/// </example>
			/// <remarks>
			/// Set this value to <see langword="null"/> to disable special alias generation queries.
			/// </remarks>
			/// </summary>
			public static string? AssociationAlias
			{
#if SUPPORTS_COMPOSITE_FORMAT
				get => AssociationAliasFormat?.Format;
				set
				{
					AssociationAliasFormat = string.IsNullOrEmpty(value) ? null : CompositeFormat.Parse(value);
				}
#else
				get => AssociationAliasFormat;
				set
				{
					AssociationAliasFormat = string.IsNullOrEmpty(value) ? null : value;
				}
#endif
			}

#if SUPPORTS_COMPOSITE_FORMAT
			internal static CompositeFormat? AssociationAliasFormat { get; private set; } = CompositeFormat.Parse("a_{0}");
#else
			internal static string? AssociationAliasFormat { get; private set; } = "a_{0}";
#endif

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
			public static bool GenerateFinalAliases
			{
				get => Options.GenerateFinalAliases;
				set => Options = Options with { GenerateFinalAliases = value };
			}

			/// <summary>
			/// If <see langword="true"/>, linq2db will allow any constant expressions in ORDER BY clause.
			/// Default value: <see langword="false"/>.
			/// </summary>
			public static bool EnableConstantExpressionInOrderBy
			{
				get => Options.EnableConstantExpressionInOrderBy;
				set => Options = Options with { EnableConstantExpressionInOrderBy = value };
			}

			/// <summary>
			/// Default position of <c>NULL</c> values in an <c>ORDER BY</c> clause for ordering keys that do not
			/// specify a <see cref="LinqToDB.Sql.NullsPosition"/> explicitly.
			/// Default value: <see cref="LinqToDB.Sql.NullsPosition.None"/>.
			/// </summary>
			public static LinqToDB.Sql.NullsPosition DefaultNullsPosition
			{
				get => Options.DefaultNullsPosition;
				set => Options = Options with { DefaultNullsPosition = value };
			}
		}

		/// <summary>
		/// Bulk copy global settings.
		/// </summary>
		[PublicAPI]
		public static class BulkCopy
		{
			/// <summary>
			/// Default <see cref="BulkCopyOptions"/> options.
			/// </summary>
			public static BulkCopyOptions Options
			{
				get => BulkCopyOptions.Default;
				set => BulkCopyOptions.Default = value;
			}
		}

		/// <summary>
		/// DataContext global settings.
		/// </summary>
		[PublicAPI]
		public static class DataContext
		{
			/// <summary>
			/// Default <see cref="DataContextOptions"/> options.
			/// </summary>
			public static DataContextOptions Options
			{
				get => DataContextOptions.Default;
				set => DataContextOptions.Default = value;
			}
		}

		/// <summary>
		/// Connection global settings.
		/// </summary>
		[PublicAPI]
		public static class Connection
		{
			/// <summary>
			/// Default <see cref="ConnectionOptions"/> options.
			/// </summary>
			public static ConnectionOptions Options
			{
				get => ConnectionOptions.Default;
				set => ConnectionOptions.Default = value;
			}
		}

		/// <summary>
		/// QueryTrace global settings.
		/// </summary>
		[PublicAPI]
		public static class QueryTrace
		{
			/// <summary>
			/// Default <see cref="QueryTraceOptions"/> options.
			/// </summary>
			public static QueryTraceOptions Options
			{
				get => QueryTraceOptions.Default;
				set => QueryTraceOptions.Default = value;
			}
		}
	}
}
