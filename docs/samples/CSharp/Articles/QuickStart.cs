using System.Linq;

using LinqToDB;

namespace DocsSamples.Articles
{
	[Article("quick-start")]
	public static class QuickStart
	{
		[Sample("query")]
		public static IQueryable Query(ShopDb db)
		{
			// <sample query>
			var query =
				from p in db.Products
				where p.Price < 100
				orderby p.Name
				select new
				{
					Category = p.Category.Name,
					p.Name,
					p.Price
				};
			// </sample>

			return query;
		}

		[Sample("group")]
		public static IQueryable Group(ShopDb db)
		{
			// <sample group>
			var query =
				from i in db.OrderItems
				group i by i.ProductId into g
				select new
				{
					Income    = g.Sum(i => i.Quantity * i.UnitPrice),
					ProductId = g.Key
				};
			// </sample>

			return query;
		}

		[Sample("compose")]
		public static IQueryable Compose(ShopDb db)
		{
			// <sample compose>
			IQueryable<Product> Search(string? name, decimal? maxPrice, int page)
			{
				var query = db.Products.AsQueryable();

				if (name != null)
					query = query.Where(p => p.Name.Contains(name));

				if (maxPrice != null)
					query = query.Where(p => p.Price <= maxPrice);

				return query
					.OrderBy(p => p.Id)
					.Skip((page - 1) * 20)
					.Take(20);
			}

			var found = Search("board", null, 1);
			// </sample>

			return found;
		}
	}
}
