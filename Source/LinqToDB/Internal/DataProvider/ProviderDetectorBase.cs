using System;
using System.Data;
using System.Data.Common;
using System.Text;
using System.Threading;

using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.Internal.Cache;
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
		/// detector does not answer that question, <see cref="IdentifierCharsets.Failed"/> when reading them failed.</param>
		public sealed record DatabaseInfo(TVersion? Version, bool VersionProbed, IdentifierCharsets? IdentifierCharsets);

		[Flags]
		enum Facts
		{
			Version  = 1,
			Charsets = 2,
		}

		// What one probe answered. CharsetsFailedAt: the database could not answer (retried after the failure window).
		// CharsetsProvisional: the read failed for the context's own connection (already open or busy, or its open refused)
		// - kept by that context only, never covering the charsets for the key.
		sealed record SlotValue(DatabaseInfo Info, DateTime? CharsetsFailedAt, bool CharsetsProvisional = false);

		// One slot per database; it supplies only the facts it was created to answer, a failed charset read only within the
		// failure window. The outcome is produced inside the Lazy, so whoever sees IsValueCreated sees it.
		sealed class Slot(Lazy<SlotValue> lazy, Facts answers)
		{
			public Lazy<SlotValue> Lazy    { get; } = lazy;
			public Facts           Answers { get; } = answers;

			public bool Covers(Facts facts)
			{
				if (!Answers.HasFlag(facts))
					return false;

				if (!facts.HasFlag(Facts.Charsets) || !Lazy.IsValueCreated)
					return true;

				var value = Lazy.Value;

				return !value.CharsetsProvisional
					&& (value.CharsetsFailedAt is not { } failedAt || DateTime.UtcNow - failedAt < DatabaseInfoCache.FailedDetectionExpiration);
			}

			public Facts Effective => (Covers(Facts.Version) ? Facts.Version : 0) | (Covers(Facts.Charsets) ? Facts.Charsets : 0);

			public bool CharsetsOk => Lazy.IsValueCreated && Lazy.Value.CharsetsFailedAt == null && Covers(Facts.Charsets);
		}

		// Static on the closed generic, so each provider's detector type has its own store.
		static readonly MemoryCache<string,Slot>   _infoCache   = new(new());
		static readonly MemoryCache<string,string> _strippedKey = new(new());
		static readonly Lock                       _sync        = new();

		static ProviderDetectorBase()
		{
			DatabaseInfoCache.Register(ClearCache);
			DatabaseInfoCache.Register(_strippedKey.Clear);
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
				version = slot.Lazy.Value.Info.Version;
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
					? ProbeVersion(options, supplied, options.DbTransaction, probes).Info.Version
					: GetOrProbe(key, Facts.Version, probes, () => ProbeVersion(options, supplied, options.DbTransaction, probes), () => GetSuppliedConnectionKey(supplied)).Info.Version;
			}

			var connectionString = TryGetConnectionString(options);

			if (connectionString == null)
				throw new InvalidOperationException("Connection string is not provided.");

			// the connection string answers the charsets itself (Firebird's charset key): ask the version alone
			if (GetIdentifierCharsets(connectionString) != null)
				probes = Facts.Version;

			return GetOrProbe(connectionString, Facts.Version, probes, () =>
			{
				using var conn = CreateConnection(provider, connectionString);
				return ProbeVersion(options, conn, null, probes);
			}).Info.Version;
		}

		SlotValue ProbeVersion(ConnectionOptions options, DbConnection cn, DbTransaction? transaction, Facts probes)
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
					return new(new(version, true, null), null);

				try
				{
					return new(new(version, true, DetectIdentifierCharsets(cn, transaction, version)), null);
				}
				catch
				{
					// the version is kept; a connection the caller had open (busy, EF Core's) leaves the charsets unanswered
					return wasClosed
						? new(new(version, true, IdentifierCharsets.Failed), DateTime.UtcNow)
						: new(new(version, true, IdentifierCharsets.Failed), null, CharsetsProvisional: true);
				}
			}
			finally
			{
				if (wasClosed && cn.State != ConnectionState.Closed)
					cn.Close();
			}
		}

		/// <summary>
		/// Charsets the database behind <paramref name="dataConnection"/> applies to generated identifiers: the answer
		/// <see cref="GetIdentifierCharsets(string)"/> gives without I/O, else the cached one, else - when
		/// <paramref name="probe"/> is set - a probe on the context's own connection through
		/// <see cref="DetectIdentifierCharsets"/>. A failure to create or open the context's connection for the probe
		/// propagates - it is the query's own open; nothing else throws.
		/// </summary>
		/// <param name="dataConnection">The context whose database is asked.</param>
		/// <param name="probe"><see langword="false"/> for an SQL preview, which never opens a connection.</param>
		/// <returns>The charsets; <see cref="IdentifierCharsets.Provisional"/> when there is no answer for this render
		/// (a preview on a cold key, a re-entrant call); <see cref="IdentifierCharsets.Failed"/> when reading them failed -
		/// read again after <see cref="DatabaseInfoCache.FailedDetectionExpiration"/> when the database refused the read,
		/// kept by this context only when its own connection caused the failure. Both render ASCII aliases.</returns>
		public IdentifierCharsets GetIdentifierCharsets(DataConnection dataConnection, bool probe)
		{
			if (GetIdentifierCharsets(dataConnection.ConnectionString) is { } direct)
				return direct;

			var openFailed = false;

			try
			{
				var options = dataConnection.Options.ConnectionOptions;

				Func<string?>? aliasKey = null;
				string?        key;

				if ((options.DbConnection ?? options.DbTransaction?.Connection) is { } supplied)
				{
					key      = GetSuppliedConnectionKey(supplied);
					aliasKey = () => GetSuppliedConnectionKey(supplied);
				}
				else if (dataConnection.ConnectionString is { Length: > 0 } connectionString)
				{
					key = connectionString;
				}
				else if (options.ConnectionFactory != null)
				{
					// the context's own connection: created (not opened) only when a probe may follow
					DbConnection? connection;

					if (probe)
					{
						try
						{
							connection = dataConnection.GetOrCreateConnection().Connection;
						}
						catch
						{
							openFailed = true;
							throw;
						}
					}
					else
					{
						connection = dataConnection.CurrentConnection;
					}

					if (connection == null)
						return IdentifierCharsets.Provisional;

					key      = GetSuppliedConnectionKey(connection);
					aliasKey = () => GetSuppliedConnectionKey(connection);
				}
				else
				{
					key = null;
				}

				if (key == null)
					return probe ? IdentifierCharsets.Unknown : IdentifierCharsets.Provisional;

				if (!probe)
				{
					return _infoCache.TryGetValue(key, out var slot) && slot.Lazy.IsValueCreated && slot.Covers(Facts.Charsets)
						? slot.Lazy.Value.Info.IdentifierCharsets ?? IdentifierCharsets.Unknown
						: IdentifierCharsets.Provisional;
				}

				var contextCaused = false;

				var value = GetOrProbe(
					key,
					Facts.Charsets,
					Facts.Charsets,
					() => ProbeCharsets(
						() => dataConnection.ProbeOnConnection(ReadCharsets, () => contextCaused = true, () => openFailed = true),
						() => contextCaused,
						() => openFailed),
					aliasKey,
					out var created);

				// a failure of the context's own connection: the creator keeps it for its life, a waiter for this render
				if (value.CharsetsProvisional)
					return created ? IdentifierCharsets.Failed : IdentifierCharsets.Provisional;

				return value.Info.IdentifierCharsets ?? IdentifierCharsets.Unknown;
			}
			catch when (!openFailed)
			{
				// a re-entrant call (Lazy recursion) or a waiter on a faulted probe: no answer for this render
				return IdentifierCharsets.Provisional;
			}
		}

		IdentifierCharsets? ReadCharsets(DbConnection connection, DbTransaction? transaction) => DetectIdentifierCharsets(connection, transaction, null);

		// openFailed: the context's connection could not be opened - that is the query's own failure, so it propagates and
		// the faulted slot is removed rather than answered.
		static SlotValue ProbeCharsets(Func<IdentifierCharsets?> probe, Func<bool> contextCaused, Func<bool> openFailed)
		{
			using var _ = ActivityService.Start(ActivityID.DetectDatabaseInfo);

			try
			{
				return new(new(null, false, probe()), null);
			}
			catch when (!openFailed())
			{
				return contextCaused()
					? new(new(null, false, IdentifierCharsets.Failed), null, CharsetsProvisional: true)
					: new(new(null, false, IdentifierCharsets.Failed), DateTime.UtcNow);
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

			return StripPassword(connectionString) + "\0" + database;
		}

		// Memoized per string value: a factory-route context derives its key on every first render.
		static string StripPassword(string connectionString)
		{
			if (_strippedKey.TryGetValue(connectionString, out var stripped))
				return stripped;

			try
			{
				var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };

				builder.Remove("Password");
				builder.Remove("Pwd");

				stripped = builder.ConnectionString;
			}
			catch (ArgumentException)
			{
				// not in key=value form: use it as is
				stripped = connectionString;
			}

			using var entry = _strippedKey.CreateEntry(connectionString);

			entry.SlidingExpiration = LinqToDB.Common.Configuration.Linq.CacheSlidingExpiration;
			entry.Value             = stripped;

			return stripped;
		}

		// Single-flight per key: the Lazy is published under the lock, the probe runs outside it. aliasKey, re-read once the
		// probe completes, also files the slot under the key the probe left behind (Npgsql rewrites ConnectionString on
		// first open) - only while the store still holds that slot.
		static SlotValue GetOrProbe(string key, Facts need, Facts probes, Func<SlotValue> probe, Func<string?>? aliasKey = null)
			=> GetOrProbe(key, need, probes, probe, aliasKey, out _);

		// created: this call ran the probe (rather than waiting on, or hitting, someone else's).
		static SlotValue GetOrProbe(string key, Facts need, Facts probes, Func<SlotValue> probe, Func<string?>? aliasKey, out bool created)
		{
			if (_infoCache.TryGetValue(key, out var hit) && hit.Lazy.IsValueCreated && hit.Covers(need))
			{
				created = false;
				return hit.Lazy.Value;
			}

			Slot slot;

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

			SlotValue value;

			try
			{
				value = slot.Lazy.Value;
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
				return value;

			lock (_sync)
			{
				if (_infoCache.TryGetValue(key, out var current) && ReferenceEquals(current, slot)
					&& (!_infoCache.TryGetValue(alias, out var other) || ReplacesAlias(slot, other)))
				{
					using var entry = _infoCache.CreateEntry(alias);

					entry.SlidingExpiration = LinqToDB.Common.Configuration.Linq.CacheSlidingExpiration;
					entry.Value             = slot;
				}
			}

			return value;
		}

		// An entry already under the alias stays unless this slot covers strictly more now, or covers the same with charsets
		// read where the other's read failed.
		static bool ReplacesAlias(Slot slot, Slot other)
		{
			var mine   = slot.Effective;
			var theirs = other.Effective;

			if (mine != theirs)
				return mine.HasFlag(theirs);

			return slot.CharsetsOk && !other.CharsetsOk;
		}

		// A completed entry being replaced passes on the facts it still covers that the new probe does not ask (a failed
		// charset read with its failure time), so neither is lost.
		static Slot CreateSlot(Slot? existing, Facts probes, Func<SlotValue> probe)
		{
			var known   = existing is { Lazy.IsValueCreated: true } ? existing.Lazy.Value : null;
			var carried = known != null ? existing!.Effective & ~probes : 0;

			Func<SlotValue> run = carried == 0 ? probe : () =>
			{
				var value = probe();

				return carried.HasFlag(Facts.Version)
					? value with { Info = value.Info with { Version = known!.Info.Version, VersionProbed = true } }
					: value with { Info = value.Info with { IdentifierCharsets = known!.Info.IdentifierCharsets }, CharsetsFailedAt = known.CharsetsFailedAt };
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
		/// detector does not answer that question (the default). An exception answers <see cref="IdentifierCharsets.Failed"/>
		/// (ASCII aliases): read again after <see cref="DatabaseInfoCache.FailedDetectionExpiration"/> when the read ran on a
		/// connection the probe opened, kept by that context only when the context's own connection was already open.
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
