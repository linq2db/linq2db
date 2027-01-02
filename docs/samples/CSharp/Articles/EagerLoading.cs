using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;

namespace DocsSamples.Articles
{
	[Article("eager-loading")]
	public static class EagerLoading
	{
		const string NoLoadWith = "The records of this model have no fields for the associated rows, so there is nothing to fill. Select what you need instead, as above.";

		[Sample("projection")]
		public static IQueryable Projection(ShopDb db)
		{
			// <sample projection>
			var query =
				from c in db.Customers
				select new
				{
					Customer = c.Name,
					Orders   = c.Orders
						.Where(o => o.Status == OrderStatus.Shipped)
						.OrderBy(o => o.OrderedOn)
						.Select(o => new { o.Id, o.OrderedOn })
						.ToList()
				};
			// </sample>

			return query;
		}

		[Sample("load-with", NoFSharp = NoLoadWith)]
		public static IQueryable LoadWith(ShopDb db)
		{
			// <sample load-with>
			// orders with their customer, their lines and the products of the lines
			var query = db.Orders
				.LoadWith(o => o.Customer)
				.LoadWith(o => o.Items)
					.ThenLoad(i => i.Product);
			// </sample>

			return query;
		}

		[Sample("load-with-filter", NoFSharp = NoLoadWith)]
		public static IQueryable LoadWithFilter(ShopDb db)
		{
			// <sample load-with-filter>
			// customers with their shipped orders, the latest first
			var query = db.Customers
				.LoadWith(
					c => c.Orders,
					orders => orders
						.Where(o => o.Status == OrderStatus.Shipped)
						.OrderByDescending(o => o.OrderedOn));
			// </sample>

			return query;
		}

		[Sample("union", NoRows = true)]
		public static IQueryable Union(ShopDb db)
		{
			// <sample union>
			var query =
				(from p in db.Products
				 select new
				 {
					 p.Name,
					 OrderIds = p.OrderItems
						 .Select(i => i.OrderId)
						 .ToList(),
					 Similar  = db.Products
						 .Where(s => s.CategoryId == p.CategoryId)
						 .Select(s => s.Name)
						 .ToList()
				 })
				.WithUnionLoadStrategy();
			// </sample>

			return query;
		}
	}
}
