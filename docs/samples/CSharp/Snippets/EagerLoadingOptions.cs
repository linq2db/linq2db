using LinqToDB;

namespace DocsSamples.Snippets
{
	static class EagerLoadingOptions
	{
		static DataOptions Strategy(string connectionString)
		{
			// <strategy>
			var options = new DataOptions()
				.UseSqlServer(connectionString)
				.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.KeyedQuery);
			// </strategy>

			return options;
		}
	}
}
