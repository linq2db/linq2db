using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Configuration;
using LinqToDB.Data;
using LinqToDB.DataProvider.SqlServer;

namespace DocsSamples.Snippets.Connections
{
	static class Use
	{
		static async Task Options(string connectionString)
		{
			// <options>
			var options = new DataOptions()
				.UseSqlServer(connectionString);

			await using var db = new ShopDb(options);

			var customers = await db.Customers.ToListAsync();
			// </options>

			_ = customers;
		}

		static async Task GenerateTest(string connectionString)
		{
			// <generate-test>
			var options = new DataOptions()
				.UseSqlServer(connectionString)
				.UseGenerateExpressionTest(true);

			await using var db = new ShopDb(options);

			// run the query
			var orders = await db.Orders.Where(o => o.Id > 111).ToListAsync();
			// </generate-test>

			_ = orders;
		}

		static DataOptions Version(string connectionString)
		{
			// <version>
			var options = new DataOptions()
				.UseSqlServer(
					connectionString,
					SqlServerVersion.v2022,
					SqlServerProvider.MicrosoftDataSqlClient);
			// </version>

			return options;
		}

		static DataOptions Session(string connectionString)
		{
			// <session>
			var options = new DataOptions()
				.UseSqlServer(connectionString)
				.UseCommandTimeout(60)
				.UseAfterConnectionOpened(connection =>
				{
					using var command = connection.CreateCommand();

					command.CommandText = "SET LOCK_TIMEOUT 5000";
					command.ExecuteNonQuery();
				});
			// </session>

			return options;
		}

		static DataOptions Tracing(DataOptions options)
		{
			// <tracing>
			options = options.UseTracing(TraceLevel.Info, info =>
			{
				if (info.TraceInfoStep == TraceInfoStep.BeforeExecute)
					Console.WriteLine(info.SqlText);

				if (info.TraceInfoStep == TraceInfoStep.Error)
					Console.WriteLine(info.Exception);
			});
			// </tracing>

			return options;
		}

		static DataOptions Retry(DataOptions options)
		{
			// <retry>
			options = options
				.UseDefaultRetryPolicyFactory()
				.UseMaxRetryCount(5);
			// </retry>

			return options;
		}

		static async Task Transaction(ShopDb db, Order order, OrderItem[] items)
		{
			// <transaction>
			await using var transaction = await db.BeginTransactionAsync();

			var orderId = await db.InsertWithInt32IdentityAsync(order);

			foreach (var item in items)
				item.OrderId = orderId;

			await db.OrderItems.BulkCopyAsync(items);

			// without this call, leaving the method rolls everything back
			await transaction.CommitAsync();
			// </transaction>
		}

		static void Existing(DbConnection connection, DbTransaction transaction)
		{
			// <existing>
			var provider = SqlServerTools.GetDataProvider(SqlServerVersion.v2022);

			using var db = new ShopDb(new DataOptions().UseTransaction(provider, transaction));
			// </existing>

			_ = connection;
		}

		static void Named(string connectionString)
		{
			// <named>
			// once, when the application starts
			DataConnection.SetConnectionStrings(
			[
				new ConnectionStringSettings("Shop", connectionString, ProviderName.SqlServer),
			]);

			DataConnection.DefaultConfiguration = "Shop";

			using var db = new DataConnection("Shop");
			// </named>
		}
	}

	static class Dispose
	{
		// <right>
		static async Task<List<Product>> GetProducts(DataOptions options)
		{
			await using var db = new ShopDb(options);

			return await db.Products.ToListAsync();
		}
		// </right>
	}

	static class Contexts
	{
		static async Task Keep(DataOptions options)
		{
			// <data-context>
			await using var db = new DataContext(options);

			// each query opens and closes its own connection
			var products  = await db.GetTable<Product>().ToListAsync();
			var customers = await db.GetTable<Customer>().ToListAsync();

			// from here on, the connection stays open
			await db.SetKeepConnectionAliveAsync(true);
			// </data-context>

			_ = products;
			_ = customers;
		}
	}
}
