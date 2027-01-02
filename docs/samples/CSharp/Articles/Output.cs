using System;
using System.Collections;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;

namespace DocsSamples.Articles
{
	[Article("output", Databases = [Db.SqlServer, Db.PostgreSQL, Db.SQLite, Db.DuckDB, Db.Firebird])]
	public static class Output
	{
		[Sample("insert")]
		public static IEnumerable Insert(ShopDb db)
		{
			// <sample insert>
			var added = db.Products
				.Value(p => p.Name,       "Desk")
				.Value(p => p.Price,      250)
				.Value(p => p.CategoryId, 2)
				.InsertWithOutput();
			// </sample>

			return new[] { added };
		}

		[Sample("insert-query")]
		public static IEnumerable InsertQuery(ShopDb db)
		{
			// <sample insert-query>
			// start the stock of the products that have none
			var started = db.Products
				.Where(p => !db.Stock.Any(s => s.ProductId == p.Id))
				.InsertWithOutput(
					db.Stock,
					p => new Stock { ProductId = p.Id, Quantity = 0 },
					inserted => inserted.ProductId)
				.ToList();
			// </sample>

			return started;
		}

		[Sample("update", Databases = [Db.SqlServer, Db.PostgreSQL, Db.Firebird])]
		public static IEnumerable Update(ShopDb db)
		{
			// <sample update>
			var changes = db.Products
				.Where(p => p.CategoryId == 2)
				.Set(p => p.Price, p => p.Price * 0.9m)
				.UpdateWithOutput((before, after) => new
				{
					after.Id,
					NewPrice = after.Price,
					OldPrice = before.Price
				})
				.ToList();
			// </sample>

			return changes;
		}

		[Sample("delete")]
		public static IEnumerable Delete(ShopDb db)
		{
			// <sample delete>
			var deleted = db.Orders
				.Where(o => o.Status == OrderStatus.Cancelled)
				.DeleteWithOutput(o => new { o.CustomerId, o.Id })
				.ToList();
			// </sample>

			return deleted;
		}

		[Sample("merge", Databases = [Db.SqlServer, Db.PostgreSQL, Db.DuckDB])]
		public static IEnumerable Merge(ShopDb db)
		{
			// <sample merge>
			var counted = new[]
			{
				new Stock { ProductId = 1, Quantity = 10 },
				new Stock { ProductId = 2, Quantity = 20 },
			};

			var changes = db.Stock
				.Merge()
				.Using(counted)
				.OnTargetKey()
				.UpdateWhenMatched()
				.InsertWhenNotMatched()
				.MergeWithOutput((action, before, after) => new
				{
					Action      = action,
					NewQuantity = after.Quantity,
					after.ProductId
				})
				.ToList();
			// </sample>

			return changes;
		}
	}
}
