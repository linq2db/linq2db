using System;
using System.Collections;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;

namespace DocsSamples.Articles
{
	[Article("temp-tables")]
	public static class TempTables
	{
		[Sample("rows")]
		public static IEnumerable Rows(ShopDb db)
		{
			// <sample rows>
			var prices = new[]
			{
				new { Id = 1, Price = 949.00m },
				new { Id = 2, Price = 479.00m },
			};

			using var newPrices = db.CreateTempTable(
				"NewPrices",
				prices,
				new BulkCopyOptions { BulkCopyType = BulkCopyType.MultipleRows });

			// what would become cheaper?
			var cheaper =
				(from p in db.Products
				 join n in newPrices on p.Id equals n.Id
				 where n.Price < p.Price
				 select p.Name)
				.ToList();
			// </sample>

			return cheaper;
		}

		[Sample("query")]
		public static IEnumerable Query(ShopDb db)
		{
			// <sample query>
			var totals =
				from i in db.OrderItems
				group i by i.ProductId into g
				select new { ProductId = g.Key, Sold = g.Sum(i => i.Quantity) };

			using var sold = totals.IntoTempTable("Sold");

			// both queries read the rows that are in the table now
			var count = sold.Count();
			var top   = sold.OrderByDescending(s => s.Sold).ThenBy(s => s.ProductId).Take(3).ToList();
			// </sample>

			return new object[] { count }.Concat(top);
		}
	}
}
