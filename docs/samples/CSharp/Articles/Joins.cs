using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;

namespace DocsSamples.Articles
{
	[Article("joins")]
	public static class Joins
	{
		[Sample("inner")]
		public static IQueryable Inner(ShopDb db)
		{
			// <sample inner>
			var query =
				from p in db.Products
				join c in db.Categories on p.CategoryId equals c.Id
				select new
				{
					Category = c.Name,
					Product  = p.Name
				};
			// </sample>

			return query;
		}

		[Sample("inner-method")]
		public static IQueryable InnerMethod(ShopDb db)
		{
			// <sample inner-method>
			var query =
				from i in db.OrderItems
				from p in db.Products.InnerJoin(p => p.Id == i.ProductId && p.Price > i.UnitPrice)
				select new
				{
					i.OrderId,
					Product = p.Name
				};
			// </sample>

			return query;
		}

		[Sample("composite-key")]
		public static IQueryable CompositeKey(ShopDb db)
		{
			// <sample composite-key>
			// order lines sold at the current price
			var query =
				from i in db.OrderItems
				join p in db.Products
					on     new { Id = i.ProductId, Price = i.UnitPrice }
					equals new { p.Id, p.Price }
				select new
				{
					i.OrderId,
					Product = p.Name
				};
			// </sample>

			return query;
		}

		[Sample("left")]
		public static IQueryable Left(ShopDb db)
		{
			// <sample left>
			// every customer, with their orders if they have any
			var query =
				from c in db.Customers
				from o in db.Orders.LeftJoin(o => o.CustomerId == c.Id)
				select new
				{
					Customer = c.Name,
					OrderId  = (int?)o.Id
				};
			// </sample>

			return query;
		}

		[Sample("left-linq")]
		public static IQueryable LeftLinq(ShopDb db)
		{
			// <sample left-linq>
			var query =
				from c in db.Customers
				join o in db.Orders on c.Id equals o.CustomerId into orders
				from o in orders.DefaultIfEmpty()
				select new
				{
					Customer = c.Name,
					OrderId  = (int?)o.Id
				};
			// </sample>

			return query;
		}

		[Sample("left-operator", NoFSharp = "Use leftOuterJoin, as in the previous sample.")]
		public static IQueryable LeftOperator(ShopDb db)
		{
			// <sample left-operator>
			var query = db.Customers
				.LeftJoin(
					db.Orders,
					c => c.Id,
					o => o.CustomerId,
					(c, o) => new { Customer = c.Name, OrderId = (int?)o!.Id });
			// </sample>

			return query;
		}

		[Sample("left-filter")]
		public static IQueryable LeftFilter(ShopDb db)
		{
			// <sample left-filter>
			// every customer, with their shipped orders if they have any
			var query =
				from c in db.Customers
				from o in db.Orders.LeftJoin(o => o.CustomerId == c.Id && o.Status == OrderStatus.Shipped)
				select new
				{
					Customer = c.Name,
					OrderId  = (int?)o.Id
				};
			// </sample>

			return query;
		}

		[Sample("not-matched")]
		public static IQueryable NotMatched(ShopDb db)
		{
			// <sample not-matched>
			// customers without orders
			var query =
				from c in db.Customers
				where !db.Orders.Any(o => o.CustomerId == c.Id)
				select c.Name;
			// </sample>

			return query;
		}

		[Sample("right")]
		public static IQueryable Right(ShopDb db)
		{
			// <sample right>
			// every product, with its stock if there is any
			var query =
				from s in db.Stock
				from p in db.Products.RightJoin(p => p.Id == s.ProductId)
				select new
				{
					Product  = p.Name,
					Quantity = (int?)s.Quantity
				};
			// </sample>

			return query;
		}

		// Linq To DB doesn't refuse it for MySQL, the server does
		[Sample("full", Databases = [Db.SqlServer, Db.PostgreSQL, Db.Oracle, Db.SQLite])]
		public static IQueryable Full(ShopDb db)
		{
			// <sample full>
			var query =
				from s in db.Stock
				from i in db.OrderItems.FullJoin(i => i.ProductId == s.ProductId)
				select new
				{
					OrderItemId = (int?)i.Id,
					StockOf     = (int?)s.ProductId
				};
			// </sample>

			return query;
		}

		[Sample("cross")]
		public static IQueryable Cross(ShopDb db)
		{
			// <sample cross>
			var query =
				from c in db.Customers
				from p in db.Products
				select new
				{
					Customer = c.Name,
					Product  = p.Name
				};
			// </sample>

			return query;
		}

		[Sample("lateral")]
		public static IQueryable Lateral(ShopDb db)
		{
			// <sample lateral>
			// the two latest orders of every customer
			var query =
				from c in db.Customers
				from o in db.Orders
					.Where(o => o.CustomerId == c.Id)
					.OrderByDescending(o => o.OrderedOn)
					.Take(2)
				select new
				{
					Customer = c.Name,
					o.Id
				};
			// </sample>

			return query;
		}
	}
}
