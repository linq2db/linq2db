using System;
using System.Data.Common;
using System.Text;
using System.Globalization;

using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.DB2;

namespace LinqToDB.Internal.DataProvider.DB2
{
	public class DB2ProviderDetector() : ProviderDetectorBase<DB2ProviderDetector.Provider, DB2Version>(DB2Version.AutoDetect, DB2Version.LUW)
	{
		public enum Provider { }

		static readonly Lazy<IDataProvider> _db2DataProviderzOS = CreateDataProvider<DB2zOSDataProvider>();
		static readonly Lazy<IDataProvider> _db2DataProviderLUW = CreateDataProvider<DB2LUWDataProvider>();

		public override IDataProvider? DetectProvider(ConnectionOptions options)
		{
			// DB2 ODS provider could be used by Informix
			if (options.ConfigurationString?.Contains("Informix", StringComparison.Ordinal) == true)
				return null;

			switch (options.ProviderName)
			{
				case ProviderName.DB2LUW: return _db2DataProviderLUW.Value;
				case ProviderName.DB2zOS: return _db2DataProviderzOS.Value;

				case "":
				case null:

					if (string.Equals(options.ConfigurationString, "DB2", StringComparison.Ordinal))
						goto case ProviderName.DB2;
					break;

				case ProviderName.DB2:
				case DB2ProviderAdapter.NetFxClientNamespace:
				case DB2ProviderAdapter.CoreClientNamespace:

					if (options.ConfigurationString?.Contains("LUW", StringComparison.Ordinal) == true)
						return _db2DataProviderLUW.Value;
					if (options.ConfigurationString?.Contains("z/OS", StringComparison.Ordinal) == true || options.ConfigurationString?.Contains("zOS", StringComparison.Ordinal) == true)
						return _db2DataProviderzOS.Value;

					if (AutoDetectProvider)
					{
						try
						{
							var version = DetectServerVersion(options, default);

							return version != null ? GetDataProvider(options, default, version.Value) : null;
						}
						catch
						{
							return _db2DataProviderLUW.Value;
						}
					}

					return GetDataProvider(options, default, DefaultVersion);
			}

			return null;
		}

		public override IDataProvider GetDataProvider(ConnectionOptions options, Provider provider, DB2Version version)
		{
			return version switch
			{
				DB2Version.AutoDetect => GetDataProvider(options, default, DetectServerVersion(options, default) ?? DefaultVersion),
				DB2Version.LUW        => _db2DataProviderLUW.Value,
				DB2Version.zOS        => _db2DataProviderzOS.Value,
				_                     => _db2DataProviderLUW.Value,
			};
		}

		protected override DB2Version? DetectServerVersion(DbConnection connection, DbTransaction? transaction)
		{
			return DB2ProviderAdapter.Instance.ConnectionWrapper(connection).eServerType switch
			{
				DB2ProviderAdapter.DB2ServerTypes.DB2_390 => DB2Version.zOS,
				_                                         => DB2Version.LUW,
			};
		}

		protected override DbConnection CreateConnection(Provider provider, string connectionString)
		{
			return DB2ProviderAdapter.Instance.CreateConnection(connectionString);
		}

		internal override Encoding? GetIdentifierEncoding(DataOptions dataOptions) => dataOptions.FindOrDefault(DB2Options.Default).IdentifierEncoding;

		// SYSIBMADM.DBCFG is a LUW view; z/OS gets no read and stays unknown unless IdentifierEncoding is set.
		protected override IdentifierCharsets? DetectIdentifierCharsets(DbConnection connection, DbTransaction? transaction, DB2Version? serverVersion)
		{
			if ((serverVersion ?? DetectServerVersion(connection, transaction)) == DB2Version.zOS)
				return IdentifierCharsets.Unknown;

			var codePage = ExecuteScalar(connection, transaction, "SELECT VALUE FROM SYSIBMADM.DBCFG WHERE NAME = 'codepage'");

			return IdentifierCharsets.Of(MapIdentifierCharset(codePage == null ? null : Convert.ToString(codePage, CultureInfo.InvariantCulture)));
		}

		/// <summary>
		/// Maps a DB2 LUW database <c>codepage</c> value to the charset generated identifiers are checked against.
		/// </summary>
		public static IdentifierCharset MapIdentifierCharset(string? codePage)
		{
			return int.TryParse(codePage?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var cp)
				? cp switch
				{
					1208 or 1200 => IdentifierCharset.Unicode,
					// IBM CCSIDs whose .NET code page has another number
					819          => IdentifierCharset.FromCodePage(28591),
					912          => IdentifierCharset.FromCodePage(28592),
					915          => IdentifierCharset.FromCodePage(28595),
					813          => IdentifierCharset.FromCodePage(28597),
					916          => IdentifierCharset.FromCodePage(28598),
					920          => IdentifierCharset.FromCodePage(28599),
					923          => IdentifierCharset.FromCodePage(28605),
					943          => IdentifierCharset.FromVendorCodePage(932),
					954          => IdentifierCharset.FromVendorCodePage(51932),
					970          => IdentifierCharset.FromCodePage(51949),
					1363         => IdentifierCharset.FromCodePage(949),
					1386         => IdentifierCharset.FromCodePage(936),
					_            => IdentifierCharset.FromVendorCodePage(cp),
				}
				: IdentifierCharset.Unknown;
		}
	}
}
