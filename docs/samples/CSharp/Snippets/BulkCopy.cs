using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.PostgreSQL;

namespace DocsSamples.Snippets
{
	static class BulkCopySnippets
	{
		static async Task Simple(ShopDb db, IEnumerable<Product> products, CancellationToken cancellationToken)
		{
			// <simple>
			db.BulkCopy(products);

			// the same, asynchronously
			await db.BulkCopyAsync(products, cancellationToken);
			// </simple>
		}

		static void Options(ShopDb db, IEnumerable<Product> products)
		{
			// <options>
			var options = new BulkCopyOptions
			{
				TableName          = "ProductsImport",
				MaxBatchSize       = 5000,
				NotifyAfter        = 10000,
				RowsCopiedCallback = progress => Console.WriteLine($"{progress.RowsCopied} rows"),
			};

			var result = db.Products.BulkCopy(options, products);

			Console.WriteLine($"{result.RowsCopied} rows in total");
			// </options>
		}

		static DataOptions Default(string connectionString)
		{
			// <default>
			var options = new DataOptions()
				.UsePostgreSQL(connectionString, o => o with { BulkCopyType = BulkCopyType.ProviderSpecific });
			// </default>

			return options;
		}
	}
}
