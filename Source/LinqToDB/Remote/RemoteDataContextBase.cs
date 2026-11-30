using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using JetBrains.Annotations;

using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.Expressions;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Async;
using LinqToDB.Internal.Cache;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Internal.Expressions;
using LinqToDB.Internal.Extensions;
using LinqToDB.Internal.Infrastructure;
using LinqToDB.Internal.Interceptors;
using LinqToDB.Internal.Remote;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;
using LinqToDB.Metrics;

namespace LinqToDB.Remote
{
	[PublicAPI]
	public abstract partial class RemoteDataContextBase : IDataContext,
		IInfrastructure<IServiceProvider>
	{
		protected RemoteDataContextBase(DataOptions options)
		{
			Options = options;

			options.Apply(this);
		}

		public string?          ConfigurationString
		{
			get;
			// TODO: Mark private in v7 and remove warning suppressions from callers
			[Obsolete("This API scheduled for removal in v7"), EditorBrowsable(EditorBrowsableState.Never)]
			set;
		}

		public void AddMappingSchema(MappingSchema mappingSchema)
		{
#pragma warning disable CS0618 // Type or member is obsolete
			MappingSchema    = MappingSchema.CombineSchemas(mappingSchema, MappingSchema);
			_configurationID = null;
		}

		void IDataContext.SetMappingSchema(MappingSchema mappingSchema)
		{
			MappingSchema    = mappingSchema;
#pragma warning restore CS0618 // Type or member is obsolete
			_configurationID = null;
		}

		protected void InitServiceProvider(SimpleServiceProvider serviceProvider)
		{
			var configurationInfo = GetConfigurationInfoForPublicApi();

			serviceProvider.AddService(configurationInfo.MemberTranslator);
			serviceProvider.AddService(configurationInfo.MemberConverter);
			serviceProvider.AddService(configurationInfo.IdentifierService);

			var dmlService = configurationInfo.DmlService;
			if (dmlService != null)
				serviceProvider.AddService(dmlService);
		}

		readonly Lock _guard = new();

		IServiceProvider IInfrastructure<IServiceProvider>.Instance
		{
			get
			{
				ThrowOnDisposed();

				if (field == null)
				{
					lock (_guard)
					{
						if (field == null)
						{
							var serviceProvider = new SimpleServiceProvider();
							InitServiceProvider(serviceProvider);
							field = serviceProvider;
						}
					}
				}

				return field;
			}
		}

		static class RemoteIdentifierService
		{
			static readonly MemoryCache<Type, IIdentifierService> _cache = new (new ());

			public static IIdentifierService GetOrCreate(Type identifierServiceType)
			{
				return _cache.GetOrCreate(
					identifierServiceType,
					static entry =>
					{
						entry.SlidingExpiration = Common.Configuration.Linq.CacheSlidingExpiration;
						return ActivatorExt.CreateInstance<IIdentifierService>(entry.Key);
					});
			}
		}

		sealed class ConfigurationInfo
		{
			public LinqServiceInfo    LinqServiceInfo   = null!;
			public MappingSchema      MappingSchema     = null!;
			public IMemberTranslator  MemberTranslator  = null!;
			public IMemberConverter   MemberConverter   = null!;
			public IIdentifierService IdentifierService = null!;
			public IDmlService?       DmlService;

			// set when the server's charsets answer was marked unreliable: kept only for the failure window
			public DateTime?          UnreliableAt;
		}

		static readonly ConcurrentDictionary<string,ConfigurationInfo> _configurations = new(StringComparer.Ordinal);

		static bool TryGetConfiguration(string? configurationString, [NotNullWhen(true)] out ConfigurationInfo? info)
		{
			if (_configurations.TryGetValue(configurationString ?? "", out info)
				&& (info.UnreliableAt is not { } at || DateTime.UtcNow - at < DatabaseInfoCache.FailedDetectionExpiration))
				return true;

			info = null;
			return false;
		}

		sealed class RemoteMappingSchema : MappingSchema
		{
			static readonly MemoryCache<(string contextIDPrefix, Type mappingSchemaType), MappingSchema> _cache = new (new ());

			public static MappingSchema GetOrCreate(string contextIDPrefix, Type mappingSchemaType)
			{
				return _cache.GetOrCreate(
					(contextIDPrefix, mappingSchemaType),
					static entry =>
					{
						entry.SlidingExpiration = Common.Configuration.Linq.CacheSlidingExpiration;
						return new RemoteMappingSchema(entry.Key.contextIDPrefix, GetMappingSchema(entry.Key.mappingSchemaType));
					});
			}

			static readonly string _sqlServerMappingSchemaNamespaceName = typeof(Internal.DataProvider.SqlServer.SqlServerMappingSchema).Namespace!;
			static readonly string _firebirdMappingSchemaNamespaceName  = typeof(Internal.DataProvider.Firebird.FirebirdMappingSchema).  Namespace!;
			static readonly string _oracleMappingSchemaNamespaceName    = typeof(Internal.DataProvider.Oracle.OracleMappingSchema).      Namespace!;

			static MappingSchema GetMappingSchema(Type type)
			{
				if (string.Equals(type.Namespace, _sqlServerMappingSchemaNamespaceName, StringComparison.Ordinal)) return Internal.DataProvider.SqlServer.SqlServerMappingSchema.GetRemoteMappingSchema(type);
				if (string.Equals(type.Namespace, _firebirdMappingSchemaNamespaceName, StringComparison.Ordinal))  return Internal.DataProvider.Firebird. FirebirdMappingSchema. GetRemoteMappingSchema(type);
				if (string.Equals(type.Namespace, _oracleMappingSchemaNamespaceName, StringComparison.Ordinal))    return Internal.DataProvider.Oracle.   OracleMappingSchema.   GetRemoteMappingSchema(type);

				return ActivatorExt.CreateInstance<MappingSchema>(type);
			}

			private RemoteMappingSchema(string configuration, MappingSchema mappingSchema)
				: base(configuration, mappingSchema)
			{
			}
		}

		sealed class RemoteMemberTranslator : IMemberTranslator
		{
			static readonly MemoryCache<Type, IMemberTranslator> _cache = new (new ());

			public IMemberTranslator ProviderTranslator { get; }

			public static IMemberTranslator GetOrCreate(Type methodCallTranslatorType)
			{
				return _cache.GetOrCreate(
					methodCallTranslatorType,
					static entry =>
					{
						entry.SlidingExpiration = Common.Configuration.Linq.CacheSlidingExpiration;
						return new RemoteMemberTranslator(ActivatorExt.CreateInstance<IMemberTranslator>(entry.Key));
					});
			}

			RemoteMemberTranslator(IMemberTranslator providerTranslator)
			{
				ProviderTranslator = providerTranslator;
			}

			public Expression? Translate(ITranslationContext translationContext, Expression memberExpression, TranslationFlags translationFlags)
				=> ProviderTranslator.Translate(translationContext, memberExpression, translationFlags);
		}

		sealed class RemoteMemberConverter : IMemberConverter
		{
			static readonly MemoryCache<Type, IMemberConverter> _cache = new (new ());

			public RemoteMemberConverter(IMemberConverter providerConverter)
			{
				ProviderConverter = providerConverter;
			}

			public IMemberConverter ProviderConverter { get; }

			public static IMemberConverter GetOrCreate(Type memberConverterType)
			{
				return _cache.GetOrCreate(
					memberConverterType,
					static entry =>
					{
						entry.SlidingExpiration = Common.Configuration.Linq.CacheSlidingExpiration;
						return new RemoteMemberConverter(ActivatorExt.CreateInstance<IMemberConverter>(entry.Key));
					});
			}

			public Expression Convert(Expression expression, IConvertContext context, out bool handled)
				=> ProviderConverter.Convert(expression, context, out handled);
		}

		sealed class RemoteDmlService : IDmlService
		{
			static readonly MemoryCache<Type, IDmlService> _cache = new (new ());

			RemoteDmlService(IDmlService providerService)
			{
				ProviderService = providerService;
			}

			IDmlService ProviderService { get; }

			public static IDmlService GetOrCreate(Type dmlServiceType)
			{
				return _cache.GetOrCreate(
					dmlServiceType,
					static entry =>
					{
						entry.SlidingExpiration = Common.Configuration.Linq.CacheSlidingExpiration;
						return new RemoteDmlService(ActivatorExt.CreateInstance<IDmlService>(entry.Key));
					});
			}

			public bool IsTableNotFoundException(Exception exception)
				=> ProviderService.IsTableNotFoundException(exception);

			public Internal.SqlProvider.SqlCommandScenario? BuildCommandScenario(Internal.SqlQuery.SqlStatement statement, Internal.SqlProvider.SqlProviderFlags flags, Linq.Translation.ISqlExpressionFactory factory)
				=> ProviderService.BuildCommandScenario(statement, flags, factory);

			public Internal.SqlProvider.SqlCommandGroupPlan PlanScenario(Internal.SqlProvider.SqlCommandScenario scenario, Internal.SqlProvider.SqlProviderFlags flags)
				=> ProviderService.PlanScenario(scenario, flags);
		}

		ConfigurationInfo? _configurationInfo;

		// call it only external sync calls
		// https://github.com/linq2db/linq2db/issues/4618
		// for internal use ensure we called PreloadConfigurationInfoAsync to preload it async
		ConfigurationInfo GetConfigurationInfoForPublicApi()
		{
			if (_configurationInfo != null || TryGetConfiguration(ConfigurationString, out _configurationInfo))
			{
				return _configurationInfo;
			}

			SafeAwaiter.Run(PreloadConfigurationInfoAsync);

			return _configurationInfo!;
		}

		// this cannot be used
		//[MemberNotNull(nameof(_configurationInfo))]
		async ValueTask PreloadConfigurationInfoAsync(CancellationToken cancellationToken)
		{
			if (_configurationInfo == null && !TryGetConfiguration(ConfigurationString, out _configurationInfo))
			{
				var client = GetClient();

				try
				{
					var info           = await client.GetInfoAsync(ConfigurationString, cancellationToken).ConfigureAwait(false);

					var type           = Type.GetType(info.MappingSchemaType)!;
					var ms             = RemoteMappingSchema.GetOrCreate(ContextIDPrefix, type);

					var translatorType = Type.GetType(info.MethodCallTranslatorType)!;
					var translator     = RemoteMemberTranslator.GetOrCreate(translatorType);

					var memberConverterType = Type.GetType(info.MemberConverterType)!;
					var memberConverter     = RemoteMemberConverter.GetOrCreate(memberConverterType);

					IDmlService? dmlService = null;
					if (info.DmlServiceType != null)
					{
						var dmlServiceType = Type.GetType(info.DmlServiceType)!;
						dmlService         = RemoteDmlService.GetOrCreate(dmlServiceType);
					}

					// The default service covers a missing type name, a type the client cannot load, one that is not
					// an identifier service, and one with no public parameterless constructor
					// (IdentifierServiceSimple(n)): the client copy only shapes GetSqlText, the server aliases the
					// executed statement with its own service.
					var identifierServiceType = info.IdentifierServiceType != null
						? Type.GetType(info.IdentifierServiceType, throwOnError: false)
						: null;

					IIdentifierService identifierService =
						identifierServiceType != null
						&& typeof(IIdentifierService).IsAssignableFrom(identifierServiceType)
						&& !identifierServiceType.IsAbstract
						&& identifierServiceType.GetConstructorEx(Type.EmptyTypes) != null
							? RemoteIdentifierService.GetOrCreate(identifierServiceType)
							: new DefaultIdentifierService();

					// The server's database charsets travel as data and are applied to the transported policy.
					if (IdentifierCharsets.FromWireString(info.IdentifierCharsets, out var unreliable) is { } charsets && identifierService is IdentifierServiceSimple simple)
						identifierService = simple.ForCharsets(charsets);

					_configurationInfo = new ConfigurationInfo()
					{
						LinqServiceInfo   = info,
						MappingSchema     = ms,
						MemberTranslator  = translator,
						MemberConverter   = memberConverter,
						IdentifierService = identifierService,
						DmlService        = dmlService,
						UnreliableAt      = unreliable ? DateTime.UtcNow : null,
					};

					_configurations[ConfigurationString ?? ""] = _configurationInfo;
				}
				finally
				{
					if (OwnsClient)
						await DisposeClientAsync(client).ConfigureAwait(false);
				}
			}
		}

		/// <summary>
		/// Preload configuration info asynchronously.
		/// </summary>
		/// <param name="cancellationToken">Cancellation token to cancel operation.</param>
		/// <returns>Task which completes when configuration info is loaded.</returns>
		public ValueTask ConfigureAsync(CancellationToken cancellationToken)
		{
			// preload _configurationInfo asynchronously if needed
			return PreloadConfigurationInfoAsync(cancellationToken);
		}

		/// <summary>
		/// Whether an instance returned by <see cref="GetClient"/> belongs to its caller, which disposes it
		/// when done with it. Override to return <see langword="false"/> when <see cref="GetClient"/> hands
		/// out an instance whose lifetime is managed elsewhere - a client shared by every query cannot be
		/// disposed after one of them.
		/// </summary>
		protected virtual bool OwnsClient => true;

		protected abstract ILinqService GetClient();
		protected abstract string       ContextIDPrefix { get; }

		string?            _contextName;
		string IDataContext.ContextName => _contextName ??= GetConfigurationInfoForPublicApi().MappingSchema.ConfigurationList[0];

		int  _msID;
		int? _configurationID;
		int IConfigurationID.ConfigurationID
		{
			get
			{
				if (_configurationID == null || _msID != ((IConfigurationID)MappingSchema).ConfigurationID)
				{
					using var idBuilder = new IdentifierBuilder();
					_configurationID = idBuilder
						.Add(_msID = ((IConfigurationID)MappingSchema).ConfigurationID)
						.Add(Options)
						.Add(GetType())
						.CreateID();
				}

				return _configurationID.Value;
			}
		}

		private MappingSchema? _providedMappingSchema;
		private MappingSchema? _mappingSchema;
		private MappingSchema? _serializationMappingSchema;

		public  MappingSchema   MappingSchema
		{
			get
			{
				ThrowOnDisposed();

				return _mappingSchema ??= _providedMappingSchema == null ? GetConfigurationInfoForPublicApi().MappingSchema : MappingSchema.CombineSchemas(_providedMappingSchema, GetConfigurationInfoForPublicApi().MappingSchema);
			}
			// TODO: Mark private in v7 and remove warning suppressions from callers
			[Obsolete("This API scheduled for removal in v7"), EditorBrowsable(EditorBrowsableState.Never)]
			set
			{
				ThrowOnDisposed();

				// Because setter could be called from constructor, we cannot build composite schemas here to avoid server calls on half-initialized context
				// Instead we reset schemas status and finish initialization in getters for MappingSchema and SerializationMappingSchema, when they are called
				if (!Equals(_providedMappingSchema, value))
				{
					_providedMappingSchema = value;
					// reset schemas
					_mappingSchema              = null;
					_serializationMappingSchema = null;
				}
			}
		}

		internal MappingSchema SerializationMappingSchema => _serializationMappingSchema ??= MappingSchema.CombineSchemas(Internal.Remote.SerializationMappingSchema.Instance, MappingSchema);

		public bool InlineParameters { get; set; }
		public bool CloseAfterUse    { get; set; }

		public List<string> QueryHints => field ??= new();
		public List<string> NextQueryHints => field ??= new();

		protected virtual Type SqlProviderType
		{
			get
			{
				ThrowOnDisposed();

				if (field == null)
				{
					var type = GetConfigurationInfoForPublicApi().LinqServiceInfo.SqlBuilderType;
					field = Type.GetType(type)!;
				}

				return field;
			}

			set
			{
				ThrowOnDisposed();

				field = value;
			}
		}

		protected virtual Type SqlOptimizerType
		{
			get
			{
				if (field == null)
				{
					var type = GetConfigurationInfoForPublicApi().LinqServiceInfo.SqlOptimizerType;
					field = Type.GetType(type)!;
				}

				return field;
			}

			set
			{
				ThrowOnDisposed();

				field = value;
			}
		}

		/// <summary>
		/// Current DataContext LINQ options
		/// </summary>
		public DataOptions Options { get; private set; }

		SqlProviderFlags IDataContext.SqlProviderFlags      => GetConfigurationInfoForPublicApi().LinqServiceInfo.SqlProviderFlags;
		TableOptions     IDataContext.SupportedTableOptions => GetConfigurationInfoForPublicApi().LinqServiceInfo.SupportedTableOptions;

		/// <summary>
		/// Identifier service mirroring the server-side provider's limit, so client-side SQL preview
		/// aliases a statement the same way the server does when it renders it for real.
		/// </summary>
		internal IIdentifierService IdentifierService => GetConfigurationInfoForPublicApi().IdentifierService;

		Type IDataContext.DataReaderType => typeof(RemoteDataReader);

		Expression IDataContext.GetReaderExpression(DbDataReader reader, int idx, Expression readerExpression, Type toType)
		{
			ThrowOnDisposed();

			var dataType   = reader.GetFieldType(idx);
			var methodInfo = GetReaderMethodInfo(dataType);

			Expression ex = Expression.Call(readerExpression, methodInfo, ExpressionInstances.Int32Array(idx));

			if (ex.Type != dataType)
				ex = Expression.Convert(ex, dataType);

			return ex;
		}

		static MethodInfo GetReaderMethodInfo(Type type)
		{
			switch (type.UnwrapNullableType().TypeCode)
			{
				case TypeCode.Boolean  : return MemberHelper.MethodOf<DbDataReader>(r => r.GetBoolean (0));
				case TypeCode.Byte     : return MemberHelper.MethodOf<DbDataReader>(r => r.GetByte    (0));
				case TypeCode.Char     : return MemberHelper.MethodOf<DbDataReader>(r => r.GetChar    (0));
				case TypeCode.Int16    : return MemberHelper.MethodOf<DbDataReader>(r => r.GetInt16   (0));
				case TypeCode.Int32    : return MemberHelper.MethodOf<DbDataReader>(r => r.GetInt32   (0));
				case TypeCode.Int64    : return MemberHelper.MethodOf<DbDataReader>(r => r.GetInt64   (0));
				case TypeCode.Single   : return MemberHelper.MethodOf<DbDataReader>(r => r.GetFloat   (0));
				case TypeCode.Double   : return MemberHelper.MethodOf<DbDataReader>(r => r.GetDouble  (0));
				case TypeCode.String   : return MemberHelper.MethodOf<DbDataReader>(r => r.GetString  (0));
				case TypeCode.Decimal  : return MemberHelper.MethodOf<DbDataReader>(r => r.GetDecimal (0));
				case TypeCode.DateTime : return MemberHelper.MethodOf<DbDataReader>(r => r.GetDateTime(0));
			}

			if (type == typeof(Guid))
				return MemberHelper.MethodOf<DbDataReader>(r => r.GetGuid(0));

			return MemberHelper.MethodOf<DbDataReader>(dr => dr.GetValue(0));
		}

		bool? IDataContext.IsDBNullAllowed(DbDataReader reader, int idx)
		{
			return null;
		}

		static readonly ConcurrentDictionary<
			(Type SqlProviderType, MappingSchema MappingSchema, Type SqlOptimizerType, SqlProviderFlags SqlProviderFlags, DataOptions Options),
			Func<ISqlBuilder>
		> _sqlBuilders = new ();

		Func<ISqlBuilder> IDataContext.CreateSqlBuilder
		{
			get
			{
				ThrowOnDisposed();

				return field ??= _sqlBuilders.GetOrAdd(
					(SqlProviderType, MappingSchema, SqlOptimizerType, ((IDataContext)this).SqlProviderFlags, Options),
					static (key, args) =>
					{
						return Expression.Lambda<Func<ISqlBuilder>>(
							Expression.New(
								key.SqlProviderType.GetConstructorEx(new[]
								{
									typeof(IDataProvider),
									typeof(MappingSchema),
									typeof(DataOptions),
									typeof(ISqlOptimizer),
									typeof(SqlProviderFlags),
								}) ?? throw new InvalidOperationException($"Constructor for type '{key.SqlProviderType.Name}' not found."),
								new Expression[]
								{
									Expression.Constant(null, typeof(IDataProvider)),
									Expression.Constant(args.mappingSchema, typeof(MappingSchema)),
									Expression.Constant(key.Options),
									Expression.Constant(args.sqlOptimizer),
									Expression.Constant(key.SqlProviderFlags),
								}))
							.CompileExpression();
					},
					(mappingSchema: MappingSchema, sqlOptimizer: ((IDataContext)this).GetSqlOptimizer(Options))
				);
			}
		}

		static readonly ConcurrentDictionary<(Type SqlOptimizerType, SqlProviderFlags SqlProviderFlags), Func<DataOptions,ISqlOptimizer>> _sqlOptimizers = new ();

		Func<DataOptions,ISqlOptimizer> IDataContext.GetSqlOptimizer
		{
			get
			{
				ThrowOnDisposed();

				return field ??= _sqlOptimizers.GetOrAdd(
					(SqlOptimizerType, ((IDataContext)this).SqlProviderFlags),
					static key =>
					{
						var p = Expression.Parameter(typeof(DataOptions));
						var c = key.SqlOptimizerType.GetConstructorEx(new[] {typeof(SqlProviderFlags)});

						if (c != null)
							return Expression
								.Lambda<Func<DataOptions, ISqlOptimizer>>(
									Expression.New(c, Expression.Constant(key.SqlProviderFlags)),
									p
								)
								.CompileExpression();

						return Expression
							.Lambda<Func<DataOptions, ISqlOptimizer>>(
								Expression.New(
									key.SqlOptimizerType.GetConstructorEx(new[] {typeof(SqlProviderFlags), typeof(DataOptions)})
										?? throw new InvalidOperationException($"Constructor for type '{key.SqlOptimizerType.Name}' not found."),
									Expression.Constant(key.SqlProviderFlags),
									p
								),
								p
							)
							.CompileExpression();
					}
				);
			}
		}

		List<string>? _queryBatch;
		int           _batchCounter;

		public void BeginBatch()
		{
			ThrowOnDisposed();

			_batchCounter++;

			_queryBatch ??= new List<string>();
		}

		public void CommitBatch() => SafeAwaiter.Run(CommitBatchAsync);

		public async Task CommitBatchAsync(CancellationToken cancellationToken = default)
		{
			ThrowOnDisposed();

			if (_batchCounter == 0)
				throw new InvalidOperationException();

			_batchCounter--;

			if (_batchCounter == 0)
			{
				var client = GetClient();

				try
				{
					await PreloadConfigurationInfoAsync(cancellationToken).ConfigureAwait(false);
					var data = LinqServiceSerializer.Serialize(SerializationMappingSchema, _queryBatch!.ToArray());
					await client.ExecuteBatchAsync(ConfigurationString, data, cancellationToken).ConfigureAwait(false);
				}
				finally
				{
					if (OwnsClient)
						await DisposeClientAsync(client).ConfigureAwait(false);

					_queryBatch = null;
				}
			}
		}

		private static void DisposeClient(ILinqService client)
		{
			if (client is IDisposable disposable)
				disposable.Dispose();
			else if (client is IAsyncDisposable asyncDisposable)
				SafeAwaiter.Run(asyncDisposable.DisposeAsync);
		}

		private static async ValueTask DisposeClientAsync(ILinqService client)
		{
			if (client is IAsyncDisposable asyncDisposable)
				await asyncDisposable.DisposeAsync().ConfigureAwait(false);
			else if (client is IDisposable disposable)
				disposable.Dispose();
		}

		protected bool Disposed { get; private set; }

		protected void ThrowOnDisposed()
		{
			if (Disposed)
				throw new ObjectDisposedException(GetType().FullName, "IDataContext is disposed, see https://github.com/linq2db/linq2db/wiki/Managing-data-connection");
		}

		void IDataContext.Close()
		{
			if (((IInterceptable<IDataContextInterceptor>)this).Interceptor != null)
			{
				using (ActivityService.Start(ActivityID.DataContextInterceptorOnClosing))
					((IInterceptable<IDataContextInterceptor>)this).Interceptor.OnClosing(new(this));

				using (ActivityService.Start(ActivityID.DataContextInterceptorOnClosed))
					((IInterceptable<IDataContextInterceptor>)this).Interceptor.OnClosed (new(this));
			}
		}

		async Task IDataContext.CloseAsync()
		{
			if (((IInterceptable<IDataContextInterceptor>)this).Interceptor != null)
			{
				await using (ActivityService.StartAndConfigureAwait(ActivityID.DataContextInterceptorOnClosingAsync))
					await ((IInterceptable<IDataContextInterceptor>)this).Interceptor.OnClosingAsync(new (this))
						.ConfigureAwait(false);

				await using (ActivityService.StartAndConfigureAwait(ActivityID.DataContextInterceptorOnClosedAsync))
					await ((IInterceptable<IDataContextInterceptor>)this).Interceptor.OnClosedAsync (new (this))
						.ConfigureAwait(false);
			}
		}

		public virtual void Dispose()
		{
			((IDataContext)this).Close();

			Disposed = true;
		}

		public virtual async ValueTask DisposeAsync()
		{
			await ((IDataContext)this).CloseAsync().ConfigureAwait(false);

			Disposed = true;
		}

		internal static class ConfigurationApplier
		{
			public static void Apply(RemoteDataContextBase dataContext, ConnectionOptions options)
			{
				if (options.ConfigurationString != null)
				{
#pragma warning disable CS0618 // Type or member is obsolete
					dataContext.ConfigurationString = options.ConfigurationString;
#pragma warning restore CS0618 // Type or member is obsolete
				}

				if (options.MappingSchema != null)
				{
#pragma warning disable CS0618 // Type or member is obsolete
					dataContext.MappingSchema = options.MappingSchema;
#pragma warning restore CS0618 // Type or member is obsolete
				}
				else if (dataContext.Options.LinqOptions.EnableContextSchemaEdit)
				{
#pragma warning disable CS0618 // Type or member is obsolete
					dataContext.MappingSchema = new(dataContext.MappingSchema);
#pragma warning restore CS0618 // Type or member is obsolete
				}
			}

			public static Action? Reapply(RemoteDataContextBase dataContext, ConnectionOptions options, ConnectionOptions? previousOptions)
			{
				// For ConnectionOptions we reapply only mapping schema and connection interceptor.
				// Connection string, configuration, data provider, etc. are not reapplyable.
				//
				if (!string.Equals(options.ConfigurationString, previousOptions?.ConfigurationString, StringComparison.Ordinal))       throw new LinqToDBException($"Option '{nameof(options.ConfigurationString)}' cannot be changed for context dynamically.");
				if (!string.Equals(options.ConnectionString, previousOptions?.ConnectionString, StringComparison.Ordinal))          throw new LinqToDBException($"Option '{nameof(options.ConnectionString)}' cannot be changed for context dynamically.");
				if (!string.Equals(options.ProviderName, previousOptions?.ProviderName, StringComparison.Ordinal))              throw new LinqToDBException($"Option '{nameof(options.ProviderName)}' cannot be changed for context dynamically.");
				if (options.DbConnection              != previousOptions?.DbConnection)              throw new LinqToDBException($"Option '{nameof(options.DbConnection)}' cannot be changed for context dynamically.");
				if (options.DbTransaction             != previousOptions?.DbTransaction)             throw new LinqToDBException($"Option '{nameof(options.DbTransaction)}' cannot be changed for context dynamically.");
				if (options.DisposeConnection         != previousOptions?.DisposeConnection)         throw new LinqToDBException($"Option '{nameof(options.DisposeConnection)}' cannot be changed for context dynamically.");
				if (options.DataProvider              != previousOptions?.DataProvider)              throw new LinqToDBException($"Option '{nameof(options.DataProvider)}' cannot be changed for context dynamically.");
				if (options.ConnectionFactory         != previousOptions?.ConnectionFactory)         throw new LinqToDBException($"Option '{nameof(options.ConnectionFactory)}' cannot be changed for context dynamically.");
				if (options.DataProviderFactory       != previousOptions?.DataProviderFactory)       throw new LinqToDBException($"Option '{nameof(options.DataProviderFactory)}' cannot be changed for context dynamically.");
				if (options.OnEntityDescriptorCreated != previousOptions?.OnEntityDescriptorCreated) throw new LinqToDBException($"Option '{nameof(options.OnEntityDescriptorCreated)}' cannot be changed for context dynamically.");

				Action? action = null;

				if (!ReferenceEquals(options.MappingSchema, previousOptions?.MappingSchema))
				{
					var mappingSchema              = dataContext._mappingSchema;
					var serializationMappingSchema = dataContext._serializationMappingSchema;

					dataContext._mappingSchema = null;

#pragma warning disable CS0618 // Type or member is obsolete
					if (options.MappingSchema != null)
					{
						dataContext.MappingSchema = options.MappingSchema;
					}
					else if (dataContext.Options.LinqOptions.EnableContextSchemaEdit)
					{
						dataContext.MappingSchema = new (dataContext.MappingSchema);
					}
#pragma warning restore CS0618 // Type or member is obsolete

					action += () =>
					{
						dataContext._mappingSchema              = mappingSchema;
						dataContext._serializationMappingSchema = serializationMappingSchema;
					};
				}

				return action;
			}

			public static void Apply(RemoteDataContextBase dataContext, DataContextOptions options)
			{
				if (options.Interceptors != null)
					foreach (var interceptor in options.Interceptors)
						dataContext.AddInterceptor(interceptor);
			}

			public static Action? Reapply(RemoteDataContextBase dataContext, DataContextOptions options, DataContextOptions? previousOptions)
			{
				Action? action = null;

				if (!ReferenceEquals(options.Interceptors, previousOptions?.Interceptors))
				{
					if (previousOptions?.Interceptors != null)
						foreach (var interceptor in previousOptions.Interceptors)
							dataContext.RemoveInterceptor(interceptor);

					if (options.Interceptors != null)
						foreach (var interceptor in options.Interceptors)
							dataContext.AddInterceptor(interceptor);

					action += () =>
					{
						if (options.Interceptors != null)
							foreach (var interceptor in options.Interceptors)
								dataContext.RemoveInterceptor(interceptor);

						if (previousOptions?.Interceptors != null)
							foreach (var interceptor in previousOptions.Interceptors)
								dataContext.AddInterceptor(interceptor);
					};
				}

				return action;
			}
		}

		/// <inheritdoc cref="IDataContext.UseOptions"/>
		public IDisposable? UseOptions(Func<DataOptions,DataOptions> optionsSetter)
		{
			var prevOptions = Options;
			var newOptions  = optionsSetter(Options) ?? throw new ArgumentNullException(nameof(optionsSetter));

			if (((IConfigurationID)prevOptions).ConfigurationID == ((IConfigurationID)newOptions).ConfigurationID)
				return null;

			var configurationID = _configurationID;

			Options          = newOptions;
			_configurationID = null;

			var action = Options.Reapply(this, prevOptions);

			action += () =>
			{
				Options          = prevOptions;
				_configurationID = configurationID;
			};

			return new DisposableAction(action);
		}

		/// <inheritdoc cref="IDataContext.UseMappingSchema"/>
		public IDisposable? UseMappingSchema(MappingSchema mappingSchema)
		{
			var oldSchema       = MappingSchema;
			var configurationID = _configurationID;

			AddMappingSchema(mappingSchema);

			return new DisposableAction(() =>
			{
				((IDataContext)this).SetMappingSchema(oldSchema);
				_configurationID = configurationID;
			});
		}
	}
}
