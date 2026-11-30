using System;
using System.Data.Common;
using System.Text;
using System.Runtime.CompilerServices;

using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.Firebird;
using LinqToDB.Internal.Cache;

namespace LinqToDB.Internal.DataProvider.Firebird
{
	public class FirebirdProviderDetector() : ProviderDetectorBase<FirebirdProviderDetector.Provider, FirebirdVersion>(FirebirdVersion.AutoDetect, FirebirdVersion.v25)
	{
		public enum Provider {}

		static readonly Lazy<IDataProvider> _firebirdDataProvider25 = CreateDataProvider<FirebirdDataProvider25>();
		static readonly Lazy<IDataProvider> _firebirdDataProvider3  = CreateDataProvider<FirebirdDataProvider3 >();
		static readonly Lazy<IDataProvider> _firebirdDataProvider4  = CreateDataProvider<FirebirdDataProvider4 >();
		static readonly Lazy<IDataProvider> _firebirdDataProvider5  = CreateDataProvider<FirebirdDataProvider5 >();

		public override IDataProvider? DetectProvider(ConnectionOptions options)
		{
			switch (options.ProviderName)
			{
				case ProviderName.Firebird25 : return _firebirdDataProvider25.Value;
				case ProviderName.Firebird3  : return _firebirdDataProvider3.Value;
				case ProviderName.Firebird4  : return _firebirdDataProvider4.Value;
				case ProviderName.Firebird5  : return _firebirdDataProvider5.Value;
				case ""                      :
				case null                    :
					if (options.ConfigurationString?.Contains(ProviderName.Firebird, StringComparison.Ordinal) == true)
						goto case FirebirdProviderAdapter.ClientNamespace;
					break;
				case FirebirdProviderAdapter.ClientNamespace :
				case var providerName when providerName.Contains(ProviderName.Firebird, StringComparison.Ordinal) || providerName.Contains(FirebirdProviderAdapter.AssemblyName, StringComparison.Ordinal):
					if (options.ConfigurationString != null)
					{
						if (options.ConfigurationString.Contains("2.5", StringComparison.Ordinal) || options.ConfigurationString.Contains("25", StringComparison.Ordinal))
							return _firebirdDataProvider25.Value;

						if (options.ConfigurationString.Contains('5', StringComparison.Ordinal))
							return _firebirdDataProvider5.Value;

						if (options.ConfigurationString.Contains('4', StringComparison.Ordinal))
							return _firebirdDataProvider4.Value;

						if (options.ConfigurationString.Contains('3', StringComparison.Ordinal))
							return _firebirdDataProvider3.Value;
					}

					if (AutoDetectProvider)
					{
						try
						{
							var dv = DetectServerVersion(options, default);

							return dv != null ? GetDataProvider(options, default, dv.Value) : null;
						}
						catch
						{
							return _firebirdDataProvider25.Value;
						}
					}

					return GetDataProvider(options, default, DefaultVersion);
			}

			return null;
		}

		public override IDataProvider GetDataProvider(ConnectionOptions options, Provider provider, FirebirdVersion version)
		{
			return version switch
			{
				FirebirdVersion.AutoDetect => GetDataProvider(options, default, DetectServerVersion(options, default) ?? DefaultVersion),
				FirebirdVersion.v25        => _firebirdDataProvider25.Value,
				FirebirdVersion.v3         => _firebirdDataProvider3 .Value,
				FirebirdVersion.v4         => _firebirdDataProvider4 .Value,
				FirebirdVersion.v5         => _firebirdDataProvider5 .Value,
				_                          => _firebirdDataProvider25.Value,
			};
		}

		protected override FirebirdVersion? DetectServerVersion(DbConnection connection, DbTransaction? transaction)
		{
			using var cmd = connection.CreateCommand();
			if (transaction != null)
				cmd.Transaction = transaction;

			// note: query requires FB 2.1+, for older versions user should specify 2.5 provider explicitly
			cmd.CommandText = "SELECT rdb$get_context('SYSTEM', 'ENGINE_VERSION') from rdb$database";

			if (cmd.ExecuteScalar() is not string versionString || !Version.TryParse(versionString, out var version))
				return null;

			return version.Major switch
			{
				< 3 => FirebirdVersion.v25,
				< 4 => FirebirdVersion.v3,
				< 5 => FirebirdVersion.v4,
				_ => FirebirdVersion.v5,
			};
		}

		protected override DbConnection CreateConnection(Provider provider, string connectionString)
		{
			return FirebirdProviderAdapter.Instance.CreateConnection(connectionString);
		}

		// The connection charset decides which characters reach the server (the client substitutes '?' for the rest);
		// lengths are counted in the metadata charset (UNICODE_FSS / UTF8), so they stay UTF-8.
		// Asked on every DataConnection construction: the parse costs microseconds, a hit on the string's value does not.
		static readonly MemoryCache<string,StrongBox<IdentifierCharsets?>> _byConnectionString = CreateConnectionStringCache();

		static MemoryCache<string,StrongBox<IdentifierCharsets?>> CreateConnectionStringCache()
		{
			var cache = new MemoryCache<string,StrongBox<IdentifierCharsets?>>(new());

			DatabaseInfoCache.Register(cache.Clear);

			return cache;
		}

		protected override IdentifierCharsets? GetIdentifierCharsets(string? connectionString)
		{
			if (connectionString is not { Length: > 0 })
				return null;

			if (_byConnectionString.TryGetValue(connectionString, out var known))
				return known.Value;

			var charsets = ParseIdentifierCharsets(connectionString);

			using var entry = _byConnectionString.CreateEntry(connectionString);

			entry.SlidingExpiration = LinqToDB.Common.Configuration.Linq.CacheSlidingExpiration;
			entry.Value             = new(charsets);

			return charsets;
		}

		static IdentifierCharsets? ParseIdentifierCharsets(string connectionString)
		{
			DbConnectionStringBuilder builder;

			try
			{
				builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
			}
			catch (ArgumentException)
			{
				// not in key=value form: no answer here, the probe on the connection answers
				return null;
			}

			return builder.TryGetValue("charset", out var charset) || builder.TryGetValue("character set", out charset)
				? new IdentifierCharsets(MapIdentifierCharset(charset as string), IdentifierCharset.Unicode)
				: null;
		}

		internal override Encoding? GetIdentifierEncoding(DataOptions dataOptions) => dataOptions.FindOrDefault(FirebirdOptions.Default).IdentifierEncoding;

		protected override IdentifierCharsets? DetectIdentifierCharsets(DbConnection connection, DbTransaction? transaction, FirebirdVersion? serverVersion)
		{
			var charset = ExecuteScalar(connection, transaction,
				"SELECT TRIM(c.RDB$CHARACTER_SET_NAME) FROM MON$ATTACHMENTS a JOIN RDB$CHARACTER_SETS c ON c.RDB$CHARACTER_SET_ID = a.MON$CHARACTER_SET_ID WHERE a.MON$ATTACHMENT_ID = CURRENT_CONNECTION");

			return new IdentifierCharsets(MapIdentifierCharset(charset as string), IdentifierCharset.Unicode);
		}

		/// <summary>
		/// Maps a Firebird connection character set name to the charset generated identifiers are checked against.
		/// </summary>
		public static IdentifierCharset MapIdentifierCharset(string? charset)
		{
			return charset?.Trim().ToUpperInvariant() switch
			{
				"UTF8" or "UNICODE_FSS" => IdentifierCharset.Unicode,
				// the client's byte handling for NONE depends on its default encoding, which differs per runtime
				"NONE"                  => IdentifierCharset.Unknown,
				_                       => GetCodePage(charset) is { } codePage ? IdentifierCharset.FromVendorCodePage(codePage) : IdentifierCharset.Unknown,
			};
		}

		static int? GetCodePage(string? charset)
		{
			return charset?.Trim().ToUpperInvariant() switch
			{
				"ASCII"     => 20127,
				"ISO8859_1" => 28591,
				"ISO8859_2" => 28592,
				"ISO8859_3" => 28593,
				"ISO8859_4" => 28594,
				"ISO8859_5" => 28595,
				"ISO8859_6" => 28596,
				"ISO8859_7" => 28597,
				"ISO8859_8" => 28598,
				"ISO8859_9" => 28599,
				"WIN1250"   => 1250,
				"WIN1251"   => 1251,
				"WIN1252"   => 1252,
				"WIN1253"   => 1253,
				"WIN1254"   => 1254,
				"WIN1255"   => 1255,
				"WIN1256"   => 1256,
				"WIN1257"   => 1257,
				"WIN1258"   => 1258,
				"SJIS_0208" => 932,
				"KOI8R"     => 20866,
				"KOI8U"     => 21866,
				_           => null,
			};
		}
	}
}
