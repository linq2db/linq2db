using LinqToDB.Data;
using LinqToDB.DataProvider;

namespace LinqToDB.Internal.DataProvider
{
	// The target of a ConnectionOptions.DataProviderFactory that also reads the context's other options.
	interface IDataOptionsProviderFactory
	{
		IDataProvider GetDataProvider(ConnectionOptions options, DataOptions? dataOptions);
	}
}
