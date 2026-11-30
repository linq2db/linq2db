using System;
using System.Data.Common;

using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.Sybase;
using LinqToDB.Internal.Common;

namespace LinqToDB.Internal.DataProvider.Sybase
{
	public class SybaseProviderDetector : ProviderDetectorBase<SybaseProvider>
	{
		static readonly Lazy<IDataProvider> _sybaseNativeDataProvider  = CreateDataProvider<SybaseDataProviderNative>();
		static readonly Lazy<IDataProvider> _sybaseManagedDataProvider = CreateDataProvider<SybaseDataProviderManaged>();

		public override IDataProvider? DetectProvider(ConnectionOptions options)
		{
			// don't merge this method and DetectProvider(provider type) logic because this method could return null
			// and other method returns default provider type
			switch (options.ProviderName)
			{
				case SybaseProviderAdapter.ManagedClientNamespace:
				case ProviderName.SybaseManaged                  : return _sybaseManagedDataProvider.Value;
				case "Sybase.Native"                             :
				case SybaseProviderAdapter.NativeClientNamespace :
				case SybaseProviderAdapter.NativeAssemblyName    : return _sybaseNativeDataProvider.Value;
				case ""                                          :
				case null                                        :
					if (options.ConfigurationString?.Contains("Sybase", StringComparison.Ordinal) == true)
						goto case ProviderName.Sybase;
					break;
				case ProviderName.Sybase                         :
					if (options.ConfigurationString?.Contains("Managed", StringComparison.Ordinal) == true)
						return _sybaseManagedDataProvider.Value;
					if (options.ConfigurationString?.Contains("Native", StringComparison.Ordinal) == true)
						return _sybaseNativeDataProvider.Value;
					return GetDataProvider(options, DetectProvider(options, SybaseProvider.AutoDetect), default);
			}

			return null;
		}

		public override IDataProvider GetDataProvider(ConnectionOptions options, SybaseProvider provider, NoDialect version)
		{
			provider = DetectProvider(options, provider);

			return provider switch
			{
				SybaseProvider.Unmanaged => _sybaseNativeDataProvider.Value,
				_                        => _sybaseManagedDataProvider.Value,
			};
		}

		protected override DbConnection CreateConnection(SybaseProvider provider, string connectionString)
		{
			return SybaseProviderAdapter.GetInstance(provider).CreateConnection(connectionString);
		}

		// The server's default character set (@@charsetname does not exist on ASE).
		protected override IdentifierCharsets? DetectIdentifierCharsets(DbConnection connection, DbTransaction? transaction, NoDialect? serverVersion)
		{
			var charset = ExecuteScalar(connection, transaction,
				"SELECT c.name FROM master..syscharsets c WHERE c.id = (SELECT CONVERT(int, value) FROM master..sysconfigures WHERE comment = 'default character set id')");

			return IdentifierCharsets.Of(MapIdentifierCharset(charset as string));
		}

		/// <summary>
		/// Maps a Sybase ASE character set name to the charset generated identifiers are checked against.
		/// </summary>
		public static IdentifierCharset MapIdentifierCharset(string? charset)
		{
			return charset?.Trim().ToLowerInvariant() switch
			{
				"utf8"               => IdentifierCharset.Unicode,
				"iso_1"              => IdentifierCharset.FromCodePage(28591),
				"iso15"              => IdentifierCharset.FromCodePage(28605),
				"cp1250"             => IdentifierCharset.FromCodePage(1250),
				"cp1251"             => IdentifierCharset.FromCodePage(1251),
				"cp1252"             => IdentifierCharset.FromCodePage(1252),
				"cp437"              => IdentifierCharset.FromCodePage(437),
				"cp850"              => IdentifierCharset.FromCodePage(850),
				"cp866"              => IdentifierCharset.FromCodePage(866),
				"sjis"               => IdentifierCharset.FromVendorCodePage(932),
				"gb18030"            => IdentifierCharset.FromCodePage(54936),
				"big5"               => IdentifierCharset.FromVendorCodePage(950),
				"koi8"               => IdentifierCharset.FromCodePage(20866),
				"ascii_8" or "ascii" => IdentifierCharset.FromCodePage(20127),
				_                    => IdentifierCharset.Unknown,
			};
		}

		protected override SybaseProvider DetectProvider(ConnectionOptions options, SybaseProvider provider)
		{
			if (provider is SybaseProvider.DataAction or SybaseProvider.Unmanaged)
				return provider;

			switch (options.ProviderName)
			{
				case SybaseProviderAdapter.ManagedClientNamespace:
				case ProviderName.SybaseManaged                  :
					return SybaseProvider.DataAction;

				case "Sybase.Native"                             :
				case SybaseProviderAdapter.NativeClientNamespace :
				case SybaseProviderAdapter.NativeAssemblyName    :
					return SybaseProvider.Unmanaged;

				default                                          :
					if (options.ConfigurationString?.Contains("Managed", StringComparison.Ordinal) == true)
						return SybaseProvider.DataAction;
					if (options.ConfigurationString?.Contains("Native", StringComparison.Ordinal) == true)
						return SybaseProvider.Unmanaged;
					break;
			}

			return Common.Tools.IsProviderAssemblyPresent(SybaseProviderAdapter.NativeAssemblyName)
				? SybaseProvider.Unmanaged
				: SybaseProvider.DataAction;
		}
	}
}
