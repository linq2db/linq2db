using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.Interceptors;
using LinqToDB.Internal.Linq;
using LinqToDB.Internal.Remote;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.Metrics;

namespace LinqToDB.Remote
{
	public class LinqService : ILinqService
	{
		private MappingSchema? _serializationMappingSchema;

		/// <summary>
		/// Gets or sets a value indicating whether clients may run statements other than SELECT (insert, update, delete,
		/// merge, DDL). Default is <see langword="false"/>.
		/// </summary>
		/// <remarks>
		/// This filters statement types only and does not restrict the SQL text a client sends: with <see cref="TrustedClient"/>
		/// set, a SELECT can carry any SQL. Keep <see cref="TrustedClient"/> off for clients you do not control.
		/// </remarks>
		public bool    AllowUpdates    { get; set; }
		public string? RemoteClientTag { get; set; }

		/// <summary>
		/// Gets or sets a value indicating whether clients of this service are trusted to send any SQL.
		/// Default is <see langword="false"/>: requests are limited to allowed types, connection configurations and SQL text.
		/// This is independent of <see cref="AllowUpdates"/>.
		/// </summary>
		/// <remarks>
		/// The policy limits what SQL a client can run. It is not authorization: a permitted query can read any mapped table,
		/// so authenticate and authorize requests in the transport and use a database login with only the rights clients need.
		/// To accept the client project's own constant SQL text, set <c>LinqToDBSqlTextCatalog</c> to <see langword="true"/> in that project
		/// and register its assembly in <see cref="SqlTextAssemblies"/>; text built at run time must be added to <see cref="SqlText"/>.
		/// </remarks>
		public bool TrustedClient { get; set; }

		/// <summary>
		/// Gets connection configurations an untrusted client may select. When empty, only the default configuration
		/// (<see langword="null"/>) is accepted. When not empty, only listed values are accepted, including <see langword="null"/>.
		/// Not applied when <see cref="TrustedClient"/> is <see langword="true"/>.
		/// </summary>
		public ICollection<string?> AllowedConfigurations { get; } = new HashSet<string?>(StringComparer.Ordinal);

		/// <summary>
		/// Gets assemblies an untrusted client may name for entity, enum and extension builder types. Their
		/// <see cref="SqlTextCatalogAttribute"/> catalogs are read, including the argument roles an extension builder needs
		/// (<see cref="ISqlExtensionBuilderRoles"/>). A value type must still be a scalar type of the server schema.
		/// Not applied when <see cref="TrustedClient"/> is <see langword="true"/>.
		/// </summary>
		public ICollection<Assembly> MappingAssemblies => _mappingAssemblies;

		readonly VersionedSet<Assembly> _mappingAssemblies = new();
		readonly VersionedSet<Assembly> _sqlTextAssemblies = new();

		/// <summary>
		/// Gets assemblies whose <see cref="SqlTextCatalogAttribute"/> catalogs are read, typically a client assembly's generated
		/// catalog. No type of these assemblies is accepted from clients; use <see cref="MappingAssemblies"/> for that.
		/// When the server cannot load the assembly, export its catalog with <see cref="SqlTextCatalog.Export(System.IO.TextWriter, Assembly)"/>
		/// and load the file into <see cref="SqlText"/> instead.
		/// Not applied when <see cref="TrustedClient"/> is <see langword="true"/>.
		/// </summary>
		public ICollection<Assembly> SqlTextAssemblies => _sqlTextAssemblies;

		/// <summary>
		/// Gets host-maintained SQL text accepted from untrusted clients.
		/// Not applied when <see cref="TrustedClient"/> is <see langword="true"/>.
		/// </summary>
		public SqlTextCatalog SqlText { get; } = new();

		/// <summary>
		/// Gets or sets the deepest nesting a remote request may have, counted over the query elements it sends. A deeper request
		/// is rejected before the server walks it, so that it cannot exhaust the server's stack. Default is 512; <c>0</c> disables
		/// the check. Applies to trusted clients too.
		/// </summary>
		/// <remarks>
		/// A <c>CASE</c>, <c>COALESCE</c> or <c>ORDER BY</c> counts its items as depth, since some providers render them nested.
		/// </remarks>
		public int MaxQueryDepth { get; set; } = DefaultMaxQueryDepth;

		/// <summary>
		/// Gets or sets the work, in abstract units, the server may do for one remote request while it reads and renders it.
		/// The request is rejected once it needs more, so that a small request cannot keep the server busy for long. Default is
		/// 524,288; <c>0</c> disables the limit. Applies to trusted clients too.
		/// </summary>
		/// <remarks>
		/// Large text values cost units in proportion to their length each time the server copies or renders them.
		/// </remarks>
		public int MaxRequestWork { get; set; } = DefaultMaxRequestWork;

		/// <summary>
		/// Gets or sets how many distinct <c>Sql.SqlRow&lt;…&gt;</c> types, multi-argument driver struct types (such as a provider's
		/// generic range or tuple types) and closed generic types of <see cref="MappingAssemblies"/> (generic entities) untrusted
		/// clients together may make the process build. Built types are never unloaded, and their combinations of type arguments
		/// have no bound, so once the limit is reached a request naming a new one is rejected until restart; types already built
		/// stay accepted, and a closed generic type the server's mapping schema defines is never counted. Default is 4096;
		/// <c>0</c> removes the limit.
		/// </summary>
		public int MaxUntrustedConstructedTypes { get; set; } = DefaultMaxUntrustedConstructedTypes;

		internal const int DefaultMaxUntrustedConstructedTypes = 4096;

		// four times the deepest (66) and the most work (130,391) measured over legitimate requests, as powers of two
		internal const int DefaultMaxQueryDepth  = 512;
		internal const int DefaultMaxRequestWork = 1 << 19;

		void CheckConfiguration(string? configuration)
		{
			if (TrustedClient)
				return;

			var isAllowed = AllowedConfigurations.Count == 0
				? configuration == null
				: AllowedConfigurations.Contains(configuration);

			if (!isAllowed)
			{
				var rejection = new RemoteRejection(
					RemoteRejectionReason.ConfigurationNotAllowed,
					null,
					configuration ?? "<default>",
					"Configuration",
					"Add the configuration to LinqService.AllowedConfigurations if clients may use it.");

				throw new RemoteRequestRejectedException([rejection], false, null, configuration);
			}
		}

		// one budget per request, a batch included
		RemoteRequestBudget? CreateBudget() => MaxRequestWork > 0 ? new RemoteRequestBudget(MaxRequestWork) : null;

		RemoteQueryPolicy? CreatePolicy(DataConnection db, string? configuration)
		{
			if (TrustedClient)
				return null;

			var policy = RemoteQueryPolicy.Create(db, GetSharedPolicy(db), configuration, SqlText);

			policy.MaxConstructedTypes = MaxUntrustedConstructedTypes;

			ReportStaleRemovals(configuration, policy);

			return policy;
		}

		// the request-independent part of a policy is costly to build (the merged catalog alone has thousands of entries), and
		// depends only on the provider instance, the schema configuration and the two assembly lists
		readonly ConcurrentDictionary<(IDataProvider Provider, int SchemaID, int MappingVersion, int SqlTextVersion), RemoteQueryPolicy.Shared> _sharedPolicies = new();

		// a host that builds a schema per request would otherwise add an entry per request for the life of the service
		const int MaxSharedPolicies = 64;

		RemoteQueryPolicy.Shared GetSharedPolicy(DataConnection db)
		{
			var schemaID = ((IConfigurationID)db.MappingSchema).ConfigurationID;

			// a schema without a stable identity cannot be matched to a cached entry
			if (schemaID == -1)
				return RemoteQueryPolicy.CreateShared(db, MappingAssemblies, SqlTextAssemblies);

			var key = (db.DataProvider, schemaID, _mappingAssemblies.Version, _sqlTextAssemblies.Version);

			if (_sharedPolicies.TryGetValue(key, out var shared))
				return shared;

			if (_sharedPolicies.Count >= MaxSharedPolicies)
				_sharedPolicies.Clear();

			return _sharedPolicies.GetOrAdd(key, _ => RemoteQueryPolicy.CreateShared(db, MappingAssemblies, SqlTextAssemblies));
		}

		/// <summary>Gets the number of cached request-independent policy parts. For tests.</summary>
		internal int SharedPolicyCount => _sharedPolicies.Count;

		readonly ConcurrentDictionary<(string? Configuration, int Version), bool> _staleRemovalsReported = new();

		// once per configuration and catalog version: a removal that matches nothing is usually a typo that leaves the text allowed
		void ReportStaleRemovals(string? configuration, RemoteQueryPolicy policy)
		{
			if (!_staleRemovalsReported.TryAdd((configuration, SqlText.Version), true))
				return;

			foreach (var (kind, text) in SqlText.GetStaleRemovals(policy.TextSources))
			{
				DataConnection.WriteTraceLine(
					string.Create(CultureInfo.InvariantCulture, $"LinqService.SqlText removal matches no entry for configuration '{configuration ?? "<default>"}': {kind} '{text}'."),
					nameof(LinqService),
					TraceLevel.Warning);
			}
		}

		/// <summary>
		/// Lists the effective SQL text catalog for untrusted clients of <paramref name="configuration"/>: library, provider,
		/// <see cref="MappingAssemblies"/> and <see cref="SqlTextAssemblies"/> entries with their removal state, assembly removals
		/// under the assembly that declares them, host additions, and removals that match nothing.
		/// </summary>
		/// <param name="configuration">Connection configuration to list the catalog for.</param>
		/// <returns>Entries ordered by kind and text. Pass them to <see cref="SqlTextCatalog.Export(System.IO.TextWriter, IEnumerable{SqlTextEntry})"/> to save the full set.</returns>
		/// <remarks>Opens a data context for <paramref name="configuration"/> through <see cref="CreateDataContext"/>, without checking <see cref="AllowedConfigurations"/>.</remarks>
		public IReadOnlyList<SqlTextEntry> DumpSqlText(string? configuration = null)
		{
			using var db = CreateDataContext(configuration);

			return SqlText.Dump(RemoteQueryPolicy.GetTextSources(db, MappingAssemblies, SqlTextAssemblies), RemoteQueryPolicy.GetDialect(db));
		}

		public MappingSchema? MappingSchema
		{
			get;
			set
			{
				field = value;
				_serializationMappingSchema = value != null
					? MappingSchema.CombineSchemas(Internal.Remote.SerializationMappingSchema.Instance, value)
					: Internal.Remote.SerializationMappingSchema.Instance;
			}
		}

		internal MappingSchema SerializationMappingSchema => _serializationMappingSchema ??=
			MappingSchema != null
				? MappingSchema.CombineSchemas(Internal.Remote.SerializationMappingSchema.Instance, MappingSchema)
				: Internal.Remote.SerializationMappingSchema.Instance;

		public static Func<string, Type?> TypeResolver = _ => null;

		public LinqService()
		{
		}

		public LinqService(MappingSchema? mappingSchema)
		{
			MappingSchema = mappingSchema;
		}

		public virtual DataConnection CreateDataContext(string? configuration)
		{
			var dc = new DataConnection(configuration) { Tag = RemoteClientTag };
			if (MappingSchema != null)
				dc.AddMappingSchema(MappingSchema);
			return dc;
		}

		protected virtual void ValidateQuery(LinqServiceQuery query)
		{
			if (!AllowUpdates && query.Statement.QueryType != QueryType.Select)
				throw new LinqToDBException("Insert/Update/Delete requests are not allowed by the service policy.");
		}

		protected virtual void HandleException(Exception exception)
		{
		}

		#region ILinqService Members

		// transports call through the interface, so the configuration check holds even for an override that skips base
		async Task<LinqServiceInfo> ILinqService.GetInfoAsync(string? configuration, CancellationToken cancellationToken)
		{
			try
			{
				CheckConfiguration(configuration);

				return await GetInfoAsync(configuration, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception)
			{
				HandleException(exception);
				throw;
			}
		}

		[SuppressMessage("AsyncUsage", "AsyncFixer04:Fire-and-forget async call inside an using block", Justification = "False positive")]
		public virtual Task<LinqServiceInfo> GetInfoAsync(string? configuration, CancellationToken cancellationToken = default)
		{
			CheckConfiguration(configuration);

			using var ctx = CreateDataContext(configuration);

			var serviceProvider = ((IInfrastructure<IServiceProvider>)ctx.DataProvider).Instance;

			return Task.FromResult(new LinqServiceInfo()
			{
				MappingSchemaType        = ctx.DataProvider.MappingSchema.GetType().AssemblyQualifiedName!,
				MethodCallTranslatorType = serviceProvider.GetRequiredService<IMemberTranslator>().GetType().AssemblyQualifiedName!,
				MemberConverterType      = serviceProvider.GetRequiredService<IMemberConverter>().GetType().AssemblyQualifiedName!,
				DmlServiceType           = serviceProvider.GetService<IDmlService>()?.GetType().AssemblyQualifiedName,
				SqlBuilderType           = ctx.DataProvider.CreateSqlBuilder(ctx.MappingSchema, ctx.Options).GetType().AssemblyQualifiedName!,
				SqlOptimizerType         = ctx.DataProvider.GetSqlOptimizer(ctx.Options).GetType().AssemblyQualifiedName!,
				SqlProviderFlags         = ctx.DataProvider.SqlProviderFlags,
				SupportedTableOptions    = ctx.DataProvider.SupportedTableOptions,
			});
		}

		public async Task<int> ExecuteNonQueryAsync(
			string?           configuration,
			string            queryData,
			CancellationToken cancellationToken = default)
		{
			try
			{
				CheckConfiguration(configuration);

				var db = CreateDataContext(configuration);
				await using var _1 = db.ConfigureAwait(false);

				var budget = CreateBudget();
				var query  = LinqServiceSerializer.Deserialize(SerializationMappingSchema, db.MappingSchema, db.Options, queryData, CreatePolicy(db, configuration), db.DataProvider, MaxQueryDepth, budget);

				ValidateQuery(query);

				await using var _2 = (db.DataProvider.ExecuteScope(db) ?? EmptyIAsyncDisposable.Instance).ConfigureAwait(false);

				if (query.QueryHints?.Count > 0) db.NextQueryHints.AddRange(query.QueryHints);

				return await DataConnection.QueryRunner.ExecuteNonQueryAsync(
					db,
					new QueryContext(query.Statement, query.DataOptions),
					new SqlParameterValues(),
					budget,
					cancellationToken
				).ConfigureAwait(false);
			}
			catch (Exception exception)
			{
				HandleException(exception);
				throw;
			}
		}

		public async Task<string?> ExecuteScalarAsync(
			string? configuration,
			string queryData,
			CancellationToken cancellationToken = default)
		{
			try
			{
				CheckConfiguration(configuration);

				var db = CreateDataContext(configuration);
				await using var _1 = db.ConfigureAwait(false);

				var budget = CreateBudget();
				var query  = LinqServiceSerializer.Deserialize(SerializationMappingSchema, db.MappingSchema, db.Options, queryData, CreatePolicy(db, configuration), db.DataProvider, MaxQueryDepth, budget);

				ValidateQuery(query);

				await using var _2 = (db.DataProvider.ExecuteScope(db) ?? EmptyIAsyncDisposable.Instance).ConfigureAwait(false);

				if (query.QueryHints?.Count > 0) db.NextQueryHints.AddRange(query.QueryHints);

				var scalar = await DataConnection.QueryRunner.ExecuteScalarAsync(
					db,
					new QueryContext(query.Statement, query.DataOptions),
					parameterValues: null,
					budget,
					cancellationToken
				).ConfigureAwait(false);

				var result = ProcessScalar(scalar);

				return result;
			}
			catch (Exception exception)
			{
				HandleException(exception);
				throw;
			}
		}

		private string? ProcessScalar(object? scalar)
		{
			string? result = null;

			if (!scalar.IsNullValue)
			{
				var lsr = new LinqServiceResult
				{
					QueryID    = Guid.NewGuid(),
					FieldCount = 1,
					RowCount   = 1,
					FieldNames = ["scalar"],
					FieldTypes = [scalar.GetType()],
					Data       =
					[
						[
							SerializationConverter.Serialize(SerializationMappingSchema, scalar),
						],
					],
				};

				result = LinqServiceSerializer.Serialize(SerializationMappingSchema, lsr);
			}

			return result;
		}

		public async Task<string> ExecuteReaderAsync(
			string?           configuration,
			string            queryData,
			CancellationToken cancellationToken = default)
		{
			try
			{
				CheckConfiguration(configuration);

				var db = CreateDataContext(configuration);
				await using var _1 = db.ConfigureAwait(false);

				var policy = CreatePolicy(db, configuration);
				var budget = CreateBudget();
				var query  = LinqServiceSerializer.Deserialize(SerializationMappingSchema, db.MappingSchema, db.Options, queryData, policy, db.DataProvider, MaxQueryDepth, budget);

				ValidateQuery(query);

				await using var _2 = (db.DataProvider.ExecuteScope(db) ?? EmptyIAsyncDisposable.Instance).ConfigureAwait(false);

				if (query.QueryHints?.Count > 0) db.NextQueryHints.AddRange(query.QueryHints);

				var rd = await DataConnection.QueryRunner.ExecuteReaderAsync(
					db,
					new QueryContext(query.Statement, query.DataOptions),
					SqlParameterValues.Empty,
					budget,
					cancellationToken
				).ConfigureAwait(false);

				await using var _3 = rd.ConfigureAwait(false);

				LinqServiceResult ret;

				try
				{
					ret = ProcessDataReaderWrapper(query, db, rd, policy, budget, cancellationToken);
				}
				catch (Exception) when (IsCancelled(cancellationToken))
				{
					// Stop the command before the reader is disposed: some providers otherwise read the
					// remaining rows to the end on dispose, which is exactly the work the caller cancelled.
					CancelCommand(rd);
					throw;
				}

				return LinqServiceSerializer.Serialize(SerializationMappingSchema, ret);
			}
			catch (Exception exception)
			{
				HandleException(exception);

				// A provider may report the command it stopped for the caller's token with an error of its own, from a
				// read or from the disposal of the reader (MySqlConnector kills the query, and the next Read fails with
				// "Query execution was interrupted"): the caller cancelled, so the call ends as cancelled.
				if (exception is not OperationCanceledException && IsCancelled(cancellationToken))
					throw new OperationCanceledException(exception.Message, exception, cancellationToken);

				throw;
			}
		}

		public async Task<int> ExecuteBatchAsync(string? configuration, string queryData, CancellationToken cancellationToken = default)
		{
			try
			{
				CheckConfiguration(configuration);

				var db = CreateDataContext(configuration);
				await using var _1 = db.ConfigureAwait(false);

				var data    = LinqServiceSerializer.DeserializeStringArray(SerializationMappingSchema, db.MappingSchema, db.Options, queryData);
				var budget  = CreateBudget();
				var queries = data.Select(r => LinqServiceSerializer.Deserialize(SerializationMappingSchema, db.MappingSchema, db.Options, r, CreatePolicy(db, configuration), db.DataProvider, MaxQueryDepth, budget)).ToArray();

				foreach (var query in queries)
					ValidateQuery(query);

				await using var _2 = (db.DataProvider.ExecuteScope(db) ?? EmptyIAsyncDisposable.Instance).ConfigureAwait(false);

				// a batch with nothing to commit must not open a transaction: SQLite begins one with BEGIN IMMEDIATE, so a
				// read-only client would hold the database write lock for as long as its queries run
				var useTransaction = queries.Any(static q => q.Statement.QueryType != QueryType.Select);

				if (useTransaction)
					await db.BeginTransactionAsync(cancellationToken)
						.ConfigureAwait(false);

				foreach (var query in queries)
				{
					if (query.QueryHints?.Count > 0) db.NextQueryHints.AddRange(query.QueryHints);

					await DataConnection.QueryRunner.ExecuteNonQueryAsync(db, new QueryContext(query.Statement, query.DataOptions), null, budget, cancellationToken)
						.ConfigureAwait(false);
				}

				if (useTransaction)
					await db.CommitTransactionAsync(cancellationToken)
						.ConfigureAwait(false);

				return queryData.Length;
			}
			catch (Exception exception)
			{
				HandleException(exception);
				throw;
			}
		}

		#endregion

		// Whether a failure came after the caller cancelled the call, which then decides how the failure is reported.
		static bool IsCancelled(CancellationToken cancellationToken)
		{
#pragma warning disable RS0030 // The cancellation has happened already: there is nothing to throw here, only a failure to classify.
			return cancellationToken.IsCancellationRequested;
#pragma warning restore RS0030
		}

		static void CancelCommand(DataReaderWrapper rd)
		{
			try
			{
				rd.Command?.Cancel();
			}
			catch
			{
				// Best effort: the read is already being abandoned with OperationCanceledException, and a
				// provider that cannot cancel a command must not replace that with its own error.
			}
		}

		private LinqServiceResult ProcessDataReaderWrapper(LinqServiceQuery query, DataConnection db, DataReaderWrapper rd, RemoteQueryPolicy? policy, RemoteRequestBudget? budget, CancellationToken cancellationToken)
		{
			DbDataReader reader;

			if (db is IInterceptable<IUnwrapDataObjectInterceptor> { Interceptor: { } interceptor })
			{
				using (ActivityService.Start(ActivityID.UnwrapDataObjectInterceptorUnwrapDataReader))
					reader = interceptor.UnwrapDataReader(db, rd.DataReader!);
			}
			else
			{
				reader = rd.DataReader!;
			}

			var ret = new LinqServiceResult
			{
				QueryID    = Guid.NewGuid(),
				FieldCount = rd.DataReader!.FieldCount,
				FieldNames = new string[rd.DataReader!.FieldCount],
				FieldTypes = new Type  [rd.DataReader!.FieldCount],
				Data       = new List<string?[]>(),
			};

			var names             = new HashSet<string>(StringComparer.Ordinal);
			var selectExpressions = query.Statement.QueryType switch
			{
				QueryType.Select => query.Statement.SelectQuery!.Select.Columns.Select(c => c.Expression).ToList(),
				QueryType.Insert => ((SqlInsertStatement)query.Statement).Output!.OutputColumns!,
				QueryType.Delete => ((SqlDeleteStatement)query.Statement).Output!.OutputColumns!,
				QueryType.Update => ((SqlUpdateStatement)query.Statement).Output!.OutputColumns!,
				QueryType.Merge  => ((SqlMergeStatement )query.Statement).Output!.OutputColumns!,
				_ => throw new NotSupportedException($"Query type not supported: {query.Statement.QueryType}"),
			};

			for (var i = 0; i < ret.FieldCount; i++)
			{
				var name = rd.DataReader!.GetName(i);
				var idx  = 0;

				if (names.Contains(name))
				{
					while (names.Contains(name = string.Create(CultureInfo.InvariantCulture, $"c{++idx}")))
					{
					}
				}

				names.Add(name);

				ret.FieldNames[i] = name;
				// ugh...
				// still if it fails here due to empty columns - it is a bug in columns generation

				// a column without a type (a fragment) is read as the raw provider value
				Type fieldType;

				// the type walks follow the request's columns: charged to its budget
				using (RemoteRequestBudget.Enter(budget))
					fieldType = RemoteQueryPolicy.GetResultFieldType(db.MappingSchema, selectExpressions[i]) ?? typeof(object);

				// the type is checked here, where the reader is built for it: the server optimizer may have replaced the
				// column's expression since the request was validated
				policy?.CheckResultType(fieldType);

				ret.FieldTypes[i] = fieldType;
			}

			policy?.ThrowIfRejected();

			var columnReaders = new ConvertFromDataReaderExpression.ColumnReader[rd.DataReader!.FieldCount];

			for (var i = 0; i < ret.FieldCount; i++)
				columnReaders[i] = new ConvertFromDataReaderExpression.ColumnReader(db.MappingSchema,
					// converter must be null, see notes above
					ret.FieldTypes[i], i, converter: null, true);

			while (rd.DataReader!.Read())
			{
				// The rows are read synchronously, so this is the only point where a cancelled call stops
				// reading a large result.
				cancellationToken.ThrowIfCancellationRequested();

				var data = new string[rd.DataReader!.FieldCount];

				ret.RowCount++;

				for (var i = 0; i < ret.FieldCount; i++)
				{
					if (!reader.IsDBNull(i))
					{
						var value = columnReaders[i].GetValue(db, reader);

						if (value != null)
							data[i] = SerializationConverter.Serialize(SerializationMappingSchema, value);
					}
				}

				ret.Data.Add(data);
			}

			return ret;
		}

		#region private classes

		sealed class QueryContext(SqlStatement statement, DataOptions dataOptions) : IQueryContext
		{
			public SqlStatement    Statement       { get; } = statement;
			public object?         Context         { get; set; }
			public bool            IsContinuousRun { get; set; }
			public SqlParameter[]? Parameters      { get; set; }
			public AliasesContext? Aliases         { get; set; }
			public DataOptions     DataOptions     { get; } = dataOptions;
		}

		#endregion
	}
}
