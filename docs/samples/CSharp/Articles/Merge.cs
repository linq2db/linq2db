using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;

namespace DocsSamples.Articles
{
	[Article("merge")]
	public static class Merge
	{
		const string NoMerge     = "provider doesn't support SQL MERGE statement";
		const string NoMergeText = "{0} has no MERGE statement.";

		[Sample("first", Unsupported = [Db.MySql, Db.SQLite], Refusal = NoMerge, UnsupportedText = NoMergeText)]
		public static void First(ShopDb db)
		{
			// <sample first>
			var counted = new[]
			{
				new Stock { ProductId = 1, Quantity = 10 },
				new Stock { ProductId = 2, Quantity = 20 },
			};

			db.Stock
				.Merge()
				.Using(counted)
				.OnTargetKey()
				.UpdateWhenMatched()
				.InsertWhenNotMatched()
				.Merge();
			// </sample>
		}

		[Sample("setter",
			Unsupported     = [Db.MySql, Db.SQLite],
			Refusal         = NoMerge,
			UnsupportedText = NoMergeText,
			NoFSharp        = "In a merge, copying a record still writes all of its columns, and Oracle refuses to update the column of the match condition.")]
		public static void Setter(ShopDb db)
		{
			// <sample setter>
			// take the products of an order out of the stock
			var ordered =
				from i in db.OrderItems
				where i.OrderId == 1
				group i by i.ProductId into g
				select new { ProductId = g.Key, Quantity = g.Sum(i => i.Quantity) };

			db.Stock
				.Merge()
				.Using(ordered)
				.On(stock => stock.ProductId, item => item.ProductId)
				.UpdateWhenMatched((stock, item) => new Stock
				{
					Quantity = stock.Quantity - item.Quantity
				})
				.Merge();
			// </sample>
		}

		[Sample("conditions", Databases = [Db.SqlServer, Db.PostgreSQL, Db.Firebird, Db.DuckDB])]
		public static void Conditions(ShopDb db)
		{
			// <sample conditions>
			var counted = new[]
			{
				new Stock { ProductId = 1, Quantity = 0  },
				new Stock { ProductId = 2, Quantity = 20 },
			};

			db.Stock
				.Merge()
				.Using(counted)
				.OnTargetKey()
				.DeleteWhenMatchedAnd((stock, count) => count.Quantity == 0)
				.UpdateWhenMatched()
				.InsertWhenNotMatchedAnd(count => count.Quantity > 0)
				.Merge();
			// </sample>
		}

		[Sample("by-source", Databases = [Db.SqlServer, Db.PostgreSQL, Db.Firebird])]
		public static void BySource(ShopDb db)
		{
			// <sample by-source>
			var counted = new[]
			{
				new Stock { ProductId = 1, Quantity = 10 },
				new Stock { ProductId = 2, Quantity = 20 },
			};

			db.Stock
				.Merge()
				.Using(counted)
				.OnTargetKey()
				.UpdateWhenMatched()
				.InsertWhenNotMatched()
				.DeleteWhenNotMatchedBySource()
				.Merge();
			// </sample>
		}

		[Sample("then-delete", Databases = [Db.Oracle])]
		public static void ThenDelete(ShopDb db)
		{
			// <sample then-delete>
			var counted = new[]
			{
				new Stock { ProductId = 1, Quantity = 0  },
				new Stock { ProductId = 2, Quantity = 20 },
			};

			db.Stock
				.Merge()
				.Using(counted)
				.OnTargetKey()
				.UpdateWhenMatchedThenDelete((stock, count) => stock.Quantity == 0)
				.Merge();
			// </sample>
		}
	}
}
