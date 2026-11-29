using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;

using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Cache;
using LinqToDB.Internal.Interceptors;
using LinqToDB.Metrics;

namespace LinqToDB.Internal.DataProvider
{
	public abstract class ProviderDetectorBase<TProvider> : ProviderDetectorBase<TProvider, ProviderDetectorBase<TProvider>.NoDialect>
		where TProvider : struct, Enum
	{
		public enum NoDialect { }

		protected override NoDialect? DetectServerVersion(DbConnection connection, DbTransaction? transaction) => default(NoDialect);
	}

	public abstract class ProviderDetectorBase<TProvider,TVersion>
		where TProvider   : struct, Enum
		where TVersion    : struct, Enum
	{
		readonly bool _hasVersioning;

		/// <summary>
		/// Creates provider instance factory with instance registration it in <see cref="DataConnection"/>.
		/// </summary>
		protected internal static Lazy<IDataProvider> CreateDataProvider<T>()
			where T : IDataProvider, new()
		{
			return new(() =>
			{
				var provider = new T();
				DataConnection.AddDataProvider(provider);
				return provider;
			}, true);
		}

		protected ProviderDetectorBase()
		{
			_hasVersioning = false;
		}

		protected ProviderDetectorBase(TVersion autoDetectVersion, TVersion defaultVersion)
		{
			AutoDetectVersion = autoDetectVersion;
			DefaultVersion    = defaultVersion;
			_hasVersioning    = true;
		}

		public TVersion AutoDetectVersion  { get; set; }
		public TVersion DefaultVersion     { get; set; }
		public bool     AutoDetectProvider { get; set; } = true;

		/// <summary>
		/// Facts a probe of one database answered.
		/// </summary>
		/// <param name="Version">Detected server version; <see langword="null"/> when the probe could not tell.</param>
		/// <param name="VersionProbed">Whether <paramref name="Version"/> was asked; an entry created for the charsets alone
		/// never supplies a version.</param>
		/// <param name="IdentifierCharsets">Charsets the database applies to identifiers; <see langword="null"/> when this
		/// detector does not answer that question, <see cref="IdentifierCharsets.Unknown"/> when reading them failed.</param>
		public sealed record DatabaseInfo(TVersion? Version, bool VersionProbed, IdentifierCharsets? IdentifierCharsets);

		[Flags]
		enum Facts
		{
			Version  = 1,
			Charsets = 2,
		}

		// One slot per database; it supplies only the facts it was created to answer.
		sealed class Slot(Lazy<DatabaseInfo> lazy, Facts answers)
		{
			public Lazy<DatabaseInfo> Lazy    { get; } = lazy;
			public Facts              Answers { get; } = answers;

			public bool Covers(Facts facts) => Answers.HasFlag(facts);
		}

		// Static on the closed generic, so each provider's detector type has its own store.
		static readonly MemoryCache<string,Slot>                   _infoCache   = new(new());
		static readonly Lock                                       _sync        = new();
		static readonly ConditionalWeakTable<Delegate,string>      _factoryKeys = new();

		static ProviderDetectorBase()
		{
			DatabaseInfoCache.Register(ClearCache);
		}

		/// <summary>
		/// Clears provider version cache.
		/// </summary>
		public static void ClearCache()
		{
			lock (_sync)
				_infoCache.Clear();
		}

		public bool TryGetCachedServerVersion(string connectionString, out TVersion? version)
		{
			if (_infoCache.TryGetValue(connectionString, out var slot) && slot.Covers(Facts.Version) && slot.Lazy.IsValueCreated)
			{
				version = slot.Lazy.Value.Version;
				return true;
			}

			version = null;
			return false;
		}

		/// <summary>
		/// Connects to database and parses version information.
		/// </summary>
		/// <returns>Detected database server/dialect version.</returns>
		/// <remarks>Uses cache to avoid unwanted connections to Database.</remarks>
		public TVersion? DetectServerVersion(ConnectionOptions options, TProvider provider) => DetectServerVersion(options, provider, null);

		// dataOptions: the context's options, when known; a set IdentifierEncoding leaves the charsets unread.
		internal TVersion? DetectServerVersion(ConnectionOptions options, TProvider provider, DataOptions? dataOptions)
		{
			provider = DetectProvider(options, provider);

			var probes = dataOptions != null && GetIdentifierEncoding(dataOptions) != null ? Facts.Version : Facts.Version | Facts.Charsets;

			var supplied = options.DbConnection ?? options.DbTransaction?.Connection;

			if (supplied != null)
			{
				var key = GetSuppliedConnectionKey(supplied);

				return key == null
					? ProbeVersion(options, supplied, options.DbTransaction, probes).Version
					: GetOrProbe(key, Facts.Version, probes, () => ProbeVersion(options, supplied, options.DbTransaction, probes), () => GetSuppliedConnectionKey(supplied)).Version;
			}

			var connectionString = TryGetConnectionString(options);

			if (connectionString == null)
				throw new InvalidOperationException("Connection string is not provided.");

			return GetOrProbe(connectionString, Facts.Version, probes, () =>
			{
				using var conn = CreateConnection(provider, connectionString);
				return ProbeVersion(options, conn, null, probes);
			}).Version;
		}

		DatabaseInfo ProbeVersion(ConnectionOptions options, DbConnection cn, DbTransaction? transaction, Facts probes)
		{
			using var _ = ActivityService.Start(ActivityID.DetectDatabaseInfo);

			// When the connection is supplied by the caller (e.g. EF Core's shared connection) we must
			// leave it in the state we found it - opening it here and not closing it leaks an open
			// connection back to the caller (issue #5296).
			var wasClosed = cn.State != ConnectionState.Open;

			try
			{
				if (wasClosed)
				{
					if (options.ConnectionInterceptor == null)
					{
						cn.Open();
					}
					else
					{
						using (ActivityService.Start(ActivityID.ConnectionInterceptorConnectionOpening))
							options.ConnectionInterceptor.ConnectionOpening(new(null), cn);

						cn.Open();

						using (ActivityService.Start(ActivityID.ConnectionInterceptorConnectionOpened))
							options.ConnectionInterceptor.ConnectionOpened(new(null), cn);
					}
				}

				var version = DetectServerVersion(cn, transaction);

				if (!probes.HasFlag(Facts.Charsets))
					return new(version, true, null);

				IdentifierCharsets? charsets;

				try
				{
					charsets = DetectIdentifierCharsets(cn, transaction, version);
				}
				catch
				{
					// not retried: ASCII aliases until the user sets IdentifierEncoding
					charsets = IdentifierCharsets.Unknown;
				}

				return new(version, true, charsets);
			}
			finally
			{
				if (wasClosed && cn.State != ConnectionState.Closed)
					cn.Close();
			}
		}

		/// <summary>
		/// Charsets the database behind <paramref name="dataConnection"/> applies to identifiers. Answered without a
		/// connection when <see cref="GetIdentifierCharsets(string)"/> can, else from the cache, else by a probe on
		/// the context's own connection. A failed probe answers <see cref="IdentifierCharsets.Unknown"/>; this method
		/// does not throw.
		/// </summary>
		public IdentifierCharsets GetIdentifierCharsets(DataConnection dataConnection)
		{
			var options = dataConnection.Options.ConnectionOptions;

			if (GetIdentifierCharsets(dataConnection.ConnectionString) is { } direct)
				return direct;

			try
			{
				var supplied = options.DbConnection ?? options.DbTransaction?.Connection;

				if (supplied != null)
				{
					var key = GetSuppliedConnectionKey(supplied);

					return key == null
						? IdentifierCharsets.Unknown
						: GetOrProbe(key, Facts.Charsets, Facts.Charsets, () => ProbeCharsets(() => dataConnection.ProbeOnConnection(ReadCharsets)), () => GetSuppliedConnectionKey(supplied)).IdentifierCharsets ?? IdentifierCharsets.Unknown;
				}

				if (dataConnection.ConnectionString is { Length: > 0 } connectionString)
					return GetOrProbe(connectionString, Facts.Charsets, Facts.Charsets, () => ProbeCharsets(() => dataConnection.ProbeOnConnection(ReadCharsets))).IdentifierCharsets ?? IdentifierCharsets.Unknown;

				if (options.ConnectionFactory is { } factory)
					return GetFactoryCharsets(dataConnection, factory);
			}
			catch
			{
				// a waiter on someone else's faulted (or re-entered) probe: answer for this context only
			}

			return IdentifierCharsets.Unknown;
		}

		IdentifierCharsets GetFactoryCharsets(DataConnection dataConnection, Func<DataOptions,DbConnection> factory)
		{
			if (_factoryKeys.TryGetValue(factory, out var knownKey))
			{
				// an empty key: this factory's connections give none, so it is not called again
				return knownKey.Length == 0
					? IdentifierCharsets.Unknown
					: GetOrProbe(knownKey, Facts.Charsets, Facts.Charsets, () => ProbeCharsets(() => ProbeFactoryConnection(dataConnection, factory, null))).IdentifierCharsets ?? IdentifierCharsets.Unknown;
			}

			var cn  = factory(dataConnection.Options);
			var key = GetSuppliedConnectionKey(cn);

			if (key == null)
			{
				_factoryKeys.GetValue(factory, _ => string.Empty);
				ReleaseFactoryConnection(dataConnection, cn);
				return IdentifierCharsets.Unknown;
			}

			_factoryKeys.GetValue(factory, _ => key);

			var used = false;

			try
			{
				return GetOrProbe(key, Facts.Charsets, Facts.Charsets, () =>
				{
					used = true;
					return ProbeCharsets(() => ProbeFactoryConnection(dataConnection, factory, cn));
				}).IdentifierCharsets ?? IdentifierCharsets.Unknown;
			}
			finally
			{
				if (!used)
					ReleaseFactoryConnection(dataConnection, cn);
			}
		}

		// The context's own connection is never created early on this route: the probe uses a connection of its own from
		// the factory and disposes it, unless the context does not own what the factory returns (DisposeConnection == false).
		IdentifierCharsets? ProbeFactoryConnection(DataConnection dataConnection, Func<DataOptions,DbConnection> factory, DbConnection? created)
		{
			var cn = created ?? factory(dataConnection.Options);

			try
			{
				var wasClosed   = cn.State == ConnectionState.Closed;
				var interceptor = ((IInterceptable<IConnectionInterceptor>)dataConnection).Interceptor;

				try
				{
					if (wasClosed)
					{
						interceptor?.ConnectionOpening(new(dataConnection), cn);
						cn.Open();
						interceptor?.ConnectionOpened(new(dataConnection), cn);
					}

					return DetectIdentifierCharsets(cn, null, null);
				}
				finally
				{
					if (wasClosed && cn.State != ConnectionState.Closed)
						cn.Close();
				}
			}
			finally
			{
				ReleaseFactoryConnection(dataConnection, cn);
			}
		}

		IdentifierCharsets? ReadCharsets(DbConnection connection, DbTransaction? transaction) => DetectIdentifierCharsets(connection, transaction, null);

		static void ReleaseFactoryConnection(DataConnection dataConnection, DbConnection cn)
		{
			if (dataConnection.Options.ConnectionOptions.DisposeConnection != false)
				((IDisposable)cn).Dispose();
		}

		static DatabaseInfo ProbeCharsets(Func<IdentifierCharsets?> probe)
		{
			using var _ = ActivityService.Start(ActivityID.DetectDatabaseInfo);

			try
			{
				return new(null, false, probe());
			}
			catch
			{
				return new(null, false, IdentifierCharsets.Unknown);
			}
		}

		// Database is in the key: after ChangeDatabase a connection may answer differently (SQL Server's compatibility level).
		// The password is not: drivers drop it from ConnectionString once opened. A getter that throws gives no key.
		static string? GetSuppliedConnectionKey(DbConnection connection)
		{
			string? connectionString;
			string? database;

			try
			{
				connectionString = connection.ConnectionString;
				database         = connection.Database;
			}
			catch
			{
				return null;
			}

			if (string.IsNullOrEmpty(connectionString))
				return null;

			try
			{
				var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };

				builder.Remove("Password");
				builder.Remove("Pwd");

				connectionString = builder.ConnectionString;
			}
			catch (ArgumentException)
			{
				// not in key=value form: use it as is
			}

			return connectionString + "\0" + database;
		}

		// Single-flight per key: the Lazy is published under the lock, the probe runs outside it. aliasKey, re-read once the
		// probe completes, also files the slot under the key the probe left behind (Npgsql rewrites ConnectionString on
		// first open) - only while the store still holds that slot.
		static DatabaseInfo GetOrProbe(string key, Facts need, Facts probes, Func<DatabaseInfo> probe, Func<string?>? aliasKey = null)
		{
			if (_infoCache.TryGetValue(key, out var hit) && hit.Covers(need) && hit.Lazy.IsValueCreated)
				return hit.Lazy.Value;

			Slot slot;
			bool created;

			lock (_sync)
			{
				if (_infoCache.TryGetValue(key, out var existing) && existing.Covers(need))
				{
					slot    = existing;
					created = false;
				}
				else
				{
					slot    = CreateSlot(existing, probes, probe);
					created = true;

					using var entry = _infoCache.CreateEntry(key);
					entry.SlidingExpiration = LinqToDB.Common.Configuration.Linq.CacheSlidingExpiration;
					entry.Value             = slot;
				}
			}

			if (!created)
				return slot.Lazy.Value;

			DatabaseInfo info;

			try
			{
				info = slot.Lazy.Value;
			}
			catch
			{
				lock (_sync)
				{
					if (_infoCache.TryGetValue(key, out var current) && ReferenceEquals(current, slot))
						_infoCache.Remove(key);
				}

				throw;
			}

			var alias = aliasKey?.Invoke();

			if (alias == null || string.Equals(alias, key, StringComparison.Ordinal))
				return info;

			lock (_sync)
			{
				// an entry already under the alias stays unless this slot answers strictly more
				if (_infoCache.TryGetValue(key, out var current) && ReferenceEquals(current, slot)
					&& (!_infoCache.TryGetValue(alias, out var other) || (slot.Covers(other.Answers) && slot.Answers != other.Answers)))
				{
					using var entry = _infoCache.CreateEntry(alias);

					entry.SlidingExpiration = LinqToDB.Common.Configuration.Linq.CacheSlidingExpiration;
					entry.Value             = slot;
				}
			}

			return info;
		}

		// A completed entry being replaced passes on the facts the new probe does not ask, so neither is lost.
		static Slot CreateSlot(Slot? existing, Facts probes, Func<DatabaseInfo> probe)
		{
			var known   = existing is { Lazy.IsValueCreated: true } ? existing.Lazy.Value : null;
			var carried = known != null ? existing!.Answers & ~probes : 0;

			Func<DatabaseInfo> run = carried == 0 ? probe : () =>
			{
				var info = probe();

				return carried.HasFlag(Facts.Version)
					? info with { Version = known!.Version, VersionProbed = true }
					: info with { IdentifierCharsets = known!.IdentifierCharsets };
			};

			return new(new(run, LazyThreadSafetyMode.ExecutionAndPublication), probes | carried);
		}

		public DataOptions CreateOptions(DataOptions options, TVersion dialect, TProvider provider)
		{
			provider = DetectProvider(options.ConnectionOptions, provider);

			if (_hasVersioning && dialect.Equals(AutoDetectVersion))
			{
				var connectionString = TryGetConnectionString(options.ConnectionOptions);

				if (connectionString == null)
					throw new InvalidOperationException("Connection string is not provided.");

				if (TryGetCachedServerVersion(connectionString, out var version))
					dialect = version ?? DefaultVersion;
				else
					return options.WithOptions<ConnectionOptions>(o => o with
					{
						DataProviderFactory = new AutoDetectFactory(this, provider).GetDataProvider,
					});
			}

			return options.UseDataProvider(GetDataProvider(options.ConnectionOptions, provider, dialect));
		}

		sealed class AutoDetectFactory(ProviderDetectorBase<TProvider,TVersion> detector, TProvider provider) : IDataOptionsProviderFactory
		{
			public IDataProvider GetDataProvider(ConnectionOptions options) => GetDataProvider(options, null);

			public IDataProvider GetDataProvider(ConnectionOptions options, DataOptions? dataOptions)
			{
				var version = detector.DetectServerVersion(options, provider, dataOptions);
				return detector.GetDataProvider(options, provider, version ?? detector.DefaultVersion);
			}
		}

		private static string? TryGetConnectionString(ConnectionOptions options)
		{
			return options.ConnectionString
								?? (options.ConfigurationString != null
									? DataConnection.GetConnectionString(options.ConfigurationString)
									: null);
		}

		public    abstract IDataProvider? DetectProvider     (ConnectionOptions options);
		public    abstract IDataProvider  GetDataProvider    (ConnectionOptions options, TProvider provider, TVersion version);
		protected abstract TVersion?      DetectServerVersion(DbConnection connection, DbTransaction? transaction);
		protected abstract DbConnection   CreateConnection   (TProvider provider, string connectionString);
		protected virtual  TProvider      DetectProvider     (ConnectionOptions options, TProvider provider) => provider;

		/// <summary>
		/// Reads the charsets the database applies to identifiers over an open connection; <see langword="null"/> when this
		/// detector does not answer that question (the default). Exceptions are caught by the caller and answer
		/// <see cref="IdentifierCharsets.Unknown"/>.
		/// </summary>
		/// <param name="connection">Open connection to read over.</param>
		/// <param name="transaction">Transaction the read runs in, if any.</param>
		/// <param name="serverVersion">Version detected by the same probe; <see langword="null"/> on a probe that reads the
		/// charsets alone.</param>
		protected virtual IdentifierCharsets? DetectIdentifierCharsets(DbConnection connection, DbTransaction? transaction, TVersion? serverVersion) => null;

		// The provider's IdentifierEncoding option in dataOptions; when set, no probe reads the charsets.
		internal virtual Encoding? GetIdentifierEncoding(DataOptions dataOptions) => null;

		/// <summary>
		/// Answers the identifier charsets from the resolved connection string alone, when the provider can (Firebird's
		/// <c>charset</c> key); <see langword="null"/> (the default) means a probe is needed.
		/// </summary>
		protected virtual IdentifierCharsets? GetIdentifierCharsets(string? connectionString) => null;

		/// <summary>
		/// Runs a scalar query for a detection read.
		/// </summary>
		protected static object? ExecuteScalar(DbConnection connection, DbTransaction? transaction, string sql)
		{
			using var cmd = connection.CreateCommand();

			if (transaction != null)
				cmd.Transaction = transaction;

			cmd.CommandText = sql;

			return cmd.ExecuteScalar();
		}
	}
}
