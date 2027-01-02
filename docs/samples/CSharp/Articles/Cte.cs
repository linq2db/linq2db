using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;

namespace DocsSamples.Articles
{
	[Article("cte")]
	public static class Cte
	{
		[Sample("simple")]
		public static IQueryable Simple(ShopDb db)
		{
			// <sample simple>
			var totals =
				(from i in db.OrderItems
				 group i by i.ProductId into g
				 select new
				 {
					 ProductId = g.Key,
					 Sold      = g.Sum(i => i.Quantity)
				 })
				.AsCte("Totals");

			// products sold more often than the average one
			var query =
				from t in totals
				join p in db.Products on t.ProductId equals p.Id
				where t.Sold > totals.Average(x => x.Sold)
				select new
				{
					Product = p.Name,
					t.Sold
				};
			// </sample>

			return query;
		}

		[Sample("chained")]
		public static IQueryable Chained(ShopDb db)
		{
			// <sample chained>
			var shipped = db.Orders
				.Where(o => o.Status == OrderStatus.Shipped)
				.Select(o => new { o.CustomerId, o.Id })
				.AsCte("Shipped");

			var perCustomer =
				(from o in shipped
				 group o by o.CustomerId into g
				 select new
				 {
					 CustomerId = g.Key,
					 Orders     = g.Count()
				 })
				.AsCte("PerCustomer");

			var query =
				from c in db.Customers
				join s in perCustomer on c.Id equals s.CustomerId
				select new
				{
					Customer = c.Name,
					s.Orders
				};
			// </sample>

			return query;
		}

		// <sample recursive>
		public class CategoryLevel
		{
			public int    Id    { get; set; }
			public string Name  { get; set; } = null!;
			public int    Level { get; set; }
		}
		// </sample>

		[Sample("recursive")]
		public static IQueryable Recursive(ShopDb db)
		{
			// <sample recursive>
			var tree = db.GetCte<CategoryLevel>("Tree", tree =>
				// the top categories
				(from c in db.Categories
				 where c.ParentId == null
				 select new CategoryLevel { Id = c.Id, Name = c.Name, Level = 1 })
				.Concat(
					// and the ones below those found so far
					from c in db.Categories
					join t in tree on c.ParentId equals t.Id
					select new CategoryLevel { Id = c.Id, Name = c.Name, Level = t.Level + 1 }));

			var query =
				from t in tree
				orderby t.Level, t.Name
				select t;
			// </sample>

			return query;
		}

		[Sample("materialized", Databases = [Db.PostgreSQL, Db.SQLite, Db.DuckDB])]
		public static IQueryable Materialized(ShopDb db)
		{
			// <sample materialized>
			var expensive = db.Products
				.Where(p => p.Price > 100)
				.AsCte(cte => cte
					.HasName("Expensive")
					.IsMaterialized());

			var query =
				from p in expensive
				where p.CategoryId == 1
				select p.Name;
			// </sample>

			return query;
		}
	}
}
