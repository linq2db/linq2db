using System;
using System.Data.Common;
using System.Text;

using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.PostgreSQL;

namespace LinqToDB.Internal.DataProvider.PostgreSQL
{
	public class PostgreSQLProviderDetector() : ProviderDetectorBase<PostgreSQLProviderDetector.Provider,PostgreSQLVersion>(PostgreSQLVersion.AutoDetect, PostgreSQLVersion.v92)
	{
		public enum Provider {}

		static readonly Lazy<IDataProvider> _postgreSQLDataProvider92 = CreateDataProvider<PostgreSQLDataProvider92>();
		static readonly Lazy<IDataProvider> _postgreSQLDataProvider93 = CreateDataProvider<PostgreSQLDataProvider93>();
		static readonly Lazy<IDataProvider> _postgreSQLDataProvider95 = CreateDataProvider<PostgreSQLDataProvider95>();
		static readonly Lazy<IDataProvider> _postgreSQLDataProvider11 = CreateDataProvider<PostgreSQLDataProvider11>();
		static readonly Lazy<IDataProvider> _postgreSQLDataProvider12 = CreateDataProvider<PostgreSQLDataProvider12>();
		static readonly Lazy<IDataProvider> _postgreSQLDataProvider13 = CreateDataProvider<PostgreSQLDataProvider13>();
		static readonly Lazy<IDataProvider> _postgreSQLDataProvider15 = CreateDataProvider<PostgreSQLDataProvider15>();
		static readonly Lazy<IDataProvider> _postgreSQLDataProvider18 = CreateDataProvider<PostgreSQLDataProvider18>();
		static readonly Lazy<IDataProvider> _postgreSQLDataProvider19 = CreateDataProvider<PostgreSQLDataProvider19>();

		public override IDataProvider? DetectProvider(ConnectionOptions options)
		{
			switch (options.ProviderName)
			{
				case ProviderName.PostgreSQL92 : return _postgreSQLDataProvider92.Value;
				case ProviderName.PostgreSQL93 : return _postgreSQLDataProvider93.Value;
				case ProviderName.PostgreSQL95 : return _postgreSQLDataProvider95.Value;
				case ProviderName.PostgreSQL11 : return _postgreSQLDataProvider11.Value;
				case ProviderName.PostgreSQL12 : return _postgreSQLDataProvider12.Value;
				case ProviderName.PostgreSQL13 : return _postgreSQLDataProvider13.Value;
				case ProviderName.PostgreSQL15 : return _postgreSQLDataProvider15.Value;
				case ProviderName.PostgreSQL18 : return _postgreSQLDataProvider18.Value;
				case ProviderName.PostgreSQL19 : return _postgreSQLDataProvider19.Value;
				case ""                        :
				case null                      :
					if (string.Equals(options.ConfigurationString, "PostgreSQL", StringComparison.Ordinal))
						goto case NpgsqlProviderAdapter.ClientNamespace;
					break;
				case NpgsqlProviderAdapter.ClientNamespace :
				case var providerName when providerName.Contains("PostgreSQL", StringComparison.Ordinal) || providerName.Contains(NpgsqlProviderAdapter.AssemblyName, StringComparison.Ordinal):
					if (options.ConfigurationString != null)
					{
						if (options.ConfigurationString.Contains("19", StringComparison.Ordinal))
							return _postgreSQLDataProvider19.Value;

						if (options.ConfigurationString.Contains("18", StringComparison.Ordinal))
							return _postgreSQLDataProvider18.Value;

						if (options.ConfigurationString.Contains("15", StringComparison.Ordinal)
							|| options.ConfigurationString.Contains("16", StringComparison.Ordinal)
							|| options.ConfigurationString.Contains("17", StringComparison.Ordinal))
						{
							return _postgreSQLDataProvider15.Value;
						}

						if (options.ConfigurationString.Contains("14", StringComparison.Ordinal)
							|| options.ConfigurationString.Contains("13", StringComparison.Ordinal))
						{
							return _postgreSQLDataProvider13.Value;
						}

						if (options.ConfigurationString.Contains("12", StringComparison.Ordinal))
							return _postgreSQLDataProvider12.Value;

						if (options.ConfigurationString.Contains("11", StringComparison.Ordinal))
							return _postgreSQLDataProvider11.Value;

						if (options.ConfigurationString.Contains("92", StringComparison.Ordinal) || options.ConfigurationString.Contains("9.2", StringComparison.Ordinal))
							return _postgreSQLDataProvider92.Value;

						if (options.ConfigurationString.Contains("93", StringComparison.Ordinal) || options.ConfigurationString.Contains("9.3", StringComparison.Ordinal) ||
							options.ConfigurationString.Contains("94", StringComparison.Ordinal) || options.ConfigurationString.Contains("9.4", StringComparison.Ordinal))
							return _postgreSQLDataProvider93.Value;

						if (options.ConfigurationString.Contains("95", StringComparison.Ordinal) || options.ConfigurationString.Contains("9.5", StringComparison.Ordinal) ||
							options.ConfigurationString.Contains("96", StringComparison.Ordinal) || options.ConfigurationString.Contains("9.6", StringComparison.Ordinal) ||
							options.ConfigurationString.Contains("10", StringComparison.Ordinal))
							return _postgreSQLDataProvider95.Value;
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
							return _postgreSQLDataProvider92.Value;
						}
					}

					return GetDataProvider(options, default, DefaultVersion);
			}

			return null;
		}

		public override IDataProvider GetDataProvider(ConnectionOptions options, Provider provider, PostgreSQLVersion version)
		{
			return version switch
			{
				PostgreSQLVersion.AutoDetect => GetDataProvider(options, default, DetectServerVersion(options, default) ?? DefaultVersion),
				PostgreSQLVersion.v19        => _postgreSQLDataProvider19.Value,
				PostgreSQLVersion.v18        => _postgreSQLDataProvider18.Value,
				PostgreSQLVersion.v15        => _postgreSQLDataProvider15.Value,
				PostgreSQLVersion.v13        => _postgreSQLDataProvider13.Value,
				PostgreSQLVersion.v12        => _postgreSQLDataProvider12.Value,
				PostgreSQLVersion.v11        => _postgreSQLDataProvider11.Value,
				PostgreSQLVersion.v95        => _postgreSQLDataProvider95.Value,
				PostgreSQLVersion.v93        => _postgreSQLDataProvider93.Value,
				_                            => _postgreSQLDataProvider92.Value,
			};
		}

		protected override PostgreSQLVersion? DetectServerVersion(DbConnection connection, DbTransaction? transaction)
		{
			return NpgsqlProviderAdapter.GetInstance().ConnectionWrapper(connection).PostgreSqlVersion switch
			{
				{ Major: >= 19 } => PostgreSQLVersion.v19,
				{ Major: >= 18 } => PostgreSQLVersion.v18,
				{ Major: >= 15 } => PostgreSQLVersion.v15,
				{ Major: >= 13 } => PostgreSQLVersion.v13,
				{ Major: >= 12 } => PostgreSQLVersion.v12,
				{ Major: >= 11 } => PostgreSQLVersion.v11,
				{ Major: > 9 } or { Major: 9, Minor: > 4 } => PostgreSQLVersion.v95,
				{ Major: 9, Minor: > 2 } => PostgreSQLVersion.v93,
				_ => DefaultVersion,
			};
		}

		protected override DbConnection CreateConnection(Provider provider, string connectionString)
		{
			return NpgsqlProviderAdapter.GetInstance().CreateConnection(connectionString);
		}

		internal override Encoding? GetIdentifierEncoding(DataOptions dataOptions) => dataOptions.FindOrDefault(PostgreSQLOptions.Default).IdentifierEncoding;

		// The server encoding decides: identifiers are converted to it and truncated by its bytes (client_encoding is UTF8).
		// Npgsql keeps it from the startup parameters, so no SQL runs (inside a user transaction too); SHOW otherwise.
		protected override IdentifierCharsets? DetectIdentifierCharsets(DbConnection connection, DbTransaction? transaction, PostgreSQLVersion? serverVersion)
		{
			return IdentifierCharsets.Of(MapIdentifierCharset(GetStartupServerEncoding(connection) ?? ExecuteScalar(connection, transaction, "SHOW server_encoding") as string));
		}

		static string? GetStartupServerEncoding(DbConnection connection)
		{
			var adapter = NpgsqlProviderAdapter.GetInstance();

			if (!adapter.ConnectionType.IsInstanceOfType(connection))
				return null;

			try
			{
				return adapter.ConnectionWrapper(connection).PostgresParameters is { } parameters && parameters.TryGetValue("server_encoding", out var encoding)
					? encoding
					: null;
			}
			catch
			{
				return null;
			}
		}

		/// <summary>
		/// Maps a PostgreSQL <c>server_encoding</c> name to the charset generated identifiers are checked against.
		/// </summary>
		public static IdentifierCharset MapIdentifierCharset(string? serverEncoding)
		{
			return serverEncoding?.ToUpperInvariant() switch
			{
				// SQL_ASCII passes bytes through unchecked, so the client's UTF-8 bytes are what the server stores
				"UTF8" or "SQL_ASCII" => IdentifierCharset.Unicode,
				"LATIN1"              => IdentifierCharset.FromCodePage(28591),
				"LATIN2"              => IdentifierCharset.FromCodePage(28592),
				"LATIN3"              => IdentifierCharset.FromCodePage(28593),
				"LATIN4"              => IdentifierCharset.FromCodePage(28594),
				"LATIN5"              => IdentifierCharset.FromCodePage(28599),
				"LATIN7"              => IdentifierCharset.FromCodePage(28603),
				"LATIN9"              => IdentifierCharset.FromCodePage(28605),
				"ISO_8859_5"          => IdentifierCharset.FromCodePage(28595),
				"ISO_8859_6"          => IdentifierCharset.FromCodePage(28596),
				"ISO_8859_7"          => IdentifierCharset.FromCodePage(28597),
				"ISO_8859_8"          => IdentifierCharset.FromCodePage(28598),
				"WIN866"              => IdentifierCharset.FromCodePage(866),
				"WIN874"              => IdentifierCharset.FromCodePage(874),
				"WIN1250"             => IdentifierCharset.FromCodePage(1250),
				"WIN1251"             => IdentifierCharset.FromCodePage(1251),
				"WIN1252"             => IdentifierCharset.FromCodePage(1252),
				"WIN1253"             => IdentifierCharset.FromCodePage(1253),
				"WIN1254"             => IdentifierCharset.FromCodePage(1254),
				"WIN1255"             => IdentifierCharset.FromCodePage(1255),
				"WIN1256"             => IdentifierCharset.FromCodePage(1256),
				"WIN1257"             => IdentifierCharset.FromCodePage(1257),
				"WIN1258"             => IdentifierCharset.FromCodePage(1258),
				"KOI8R"               => IdentifierCharset.FromCodePage(20866),
				"KOI8U"               => IdentifierCharset.FromCodePage(21866),
				"EUC_JP"              => IdentifierCharset.FromVendorCodePage(51932),
				"EUC_KR"              => IdentifierCharset.FromCodePage(51949),
				"EUC_CN"              => IdentifierCharset.FromVendorCodePage(51936),
				_                     => IdentifierCharset.Unknown,
			};
		}
	}
}
