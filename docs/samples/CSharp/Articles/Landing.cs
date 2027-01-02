using System;
using System.Collections;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Data;

namespace DocsSamples.Articles
{
	// The demo of docs/source/index.md: two panes side by side, so its SQL is laid out narrower.
	[Article("landing", SqlWidth = 56)]
	public static class Landing
	{
		[Sample("query")]
		public static IQueryable Query(ShopDb db)
		{
			// <sample query>
			var query =
				(from p in db.GetTable<Product>()
				 where p.Price > 100
					&& p.CategoryId == 1
				 orderby p.Name
				 select new
				 {
					 p.Name,
					 p.Price
				 })
				.Take(10);
			// </sample>

			return query;
		}

		[Sample("associations")]
		public static IQueryable Associations(ShopDb db)
		{
			// <sample associations>
			var query =
				from p in db.GetTable<Product>()
				select new
				{
					Product  = p.Name,
					Category = p.Category.Name,
					Orders   = p.OrderItems.Count()
				};
			// </sample>

			return query;
		}

		// <sample expression-method>
		// Reusable SQL expression
		[ExpressionMethod(nameof(Impl))]
		static decimal TotalRevenue(Product p)
			=> throw new InvalidOperationException();

		static Expression<Func<Product, decimal>>
			Impl() => p => p.OrderItems
				.Sum(oi => oi.Quantity * oi.UnitPrice);
		// </sample>

		[Sample("expression-method")]
		public static IQueryable ExpressionMethod(ShopDb db)
		{
			// <sample expression-method>
			// let avoids duplicate subqueries
			var query =
				from p in db.GetTable<Product>()
				let total = TotalRevenue(p)
				where total > 1000
				select new
				{
					p.Name,
					Revenue = total
				};
			// </sample>

			return query;
		}

		[Sample("cte")]
		public static IQueryable Cte(ShopDb db)
		{
			// <sample cte>
			var topProducts =
				db.GetTable<Product>()
				.Where(p => p.Price > 50)
				.Select(p => new
				{
					p.Id, p.Name,
					p.Price, p.CategoryId
				})
				.AsCte("TopProducts");

			// CTE reused in join + subquery
			var query =
				from tp in topProducts
				join c in db.GetTable<Category>()
					on tp.CategoryId equals c.Id
				select new
				{
					tp.Name, tp.Price,
					Category = c.Name,
					SameCategory = topProducts
						.Count(x => x.CategoryId
							== tp.CategoryId)
				};
			// </sample>

			return query;
		}

		[Sample("window-functions")]
		public static IQueryable WindowFunctions(ShopDb db)
		{
			// <sample window-functions>
			var query =
				from p in db.GetTable<Product>()
				select new
				{
					p.Name,
					p.Price,
					Category = p.Category.Name,
					RowNum = Sql.Window.RowNumber(w => w
						.PartitionBy(p.CategoryId)
						.OrderByDesc(p.Price)),
					Total  = Sql.Window.Sum(p.Price, w => w
						.PartitionBy(p.CategoryId))
				};
			// </sample>

			return query;
		}

		[Sample("merge",
			Unsupported     = [Db.MySql, Db.SQLite],
			Refusal         = "provider doesn't support SQL MERGE statement",
			UnsupportedText = "{0} has no MERGE statement.",
			NoFSharp        = "Updating a record in a merge does not work yet when the table has an identity key.")]
		public static void Merge(ShopDb db)
		{
			var source = new[]
			{
				new Product { Id = 1, Name = "Laptop", Price = 999, CategoryId = 1 },
				new Product { Id = 2, Name = "Tablet", Price = 499, CategoryId = 1 },
			};

			// <sample merge>
			db.GetTable<Product>()
				.Merge()
				.Using(source)
				.OnTargetKey()
				.UpdateWhenMatched(
					(target, src) => new Product
					{
						Name  = src.Name,
						Price = src.Price,
					})
				.InsertWhenNotMatched(
					src => new Product
					{
						Id         = src.Id,
						Name       = src.Name,
						Price      = src.Price,
						CategoryId = src.CategoryId,
					})
				.Merge();
			// </sample>
		}

		[Sample("upsert")]
		public static void Upsert(ShopDb db)
		{
			// <sample upsert>
			// add to the stock, or start it
			var item = new Stock
			{
				ProductId = 1,
				Quantity  = 5
			};

			db.GetTable<Stock>()
				.Upsert(item, u => u.Update(v => v.Set(
					x => x.Quantity,
					(t, s) => t.Quantity + s.Quantity)));
			// </sample>
		}

		// Other providers copy the rows without SQL when they really run it.
		[Sample("temp-table", Databases = [Db.SQLite])]
		public static IEnumerable TempTable(ShopDb db)
		{
			// <sample temp-table>
			// Populate temp table from data
			var ids = Enumerable
				.Range(1, 500)
				.Select(i => new { Id = i });

			using var tmp =
				db.CreateTempTable(
					"FilterIds", ids);

			// Join temp table in LINQ query
			var query =
				from p in db.GetTable<Product>()
				join t in tmp
					on p.Id equals t.Id
				orderby p.Name
				select new
				{
					p.Name,
					p.Price
				};

			var products = query.ToList();
			// </sample>

			return products;
		}
	}
}
