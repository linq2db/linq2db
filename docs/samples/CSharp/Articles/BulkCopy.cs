using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;

namespace DocsSamples.Articles
{
	[Article("bulk-copy")]
	public static class BulkCopy
	{
		[Sample("multiple-rows")]
		public static void MultipleRows(ShopDb db)
		{
			// <sample multiple-rows>
			var products = new[]
			{
				new Product { Name = "Desk",  Price = 250, CategoryId = 2 },
				new Product { Name = "Chair", Price = 120, CategoryId = 2 },
			};

			db.BulkCopy(
				new BulkCopyOptions { BulkCopyType = BulkCopyType.MultipleRows },
				products);
			// </sample>
		}

		[Sample("conflict", Databases = [Db.PostgreSQL, Db.MySql, Db.SQLite, Db.DuckDB])]
		public static void Conflict(ShopDb db)
		{
			// <sample conflict>
			var stock = new[]
			{
				new Stock { ProductId = 1, Quantity = 10 },
				new Stock { ProductId = 2, Quantity = 20 },
			};

			// keep the rows that are in the table already
			db.BulkCopy(
				new BulkCopyOptions
				{
					BulkCopyType   = BulkCopyType.MultipleRows,
					ConflictAction = ConflictAction.Ignore
				},
				stock);
			// </sample>
		}
	}
}
