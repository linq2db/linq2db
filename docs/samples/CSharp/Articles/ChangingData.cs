using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;

namespace DocsSamples.Articles
{
	[Article("changing-data")]
	public static class ChangingData
	{
		const string NoRecords = "This overload can't write F# records yet.";

		[Sample("insert")]
		public static void Insert(ShopDb db)
		{
			// <sample insert>
			var id = db.InsertWithInt32Identity(
				new Product { Name = "Desk", Price = 250, CategoryId = 2 });
			// </sample>

			_ = id;
		}

		[Sample("insert-values")]
		public static void InsertValues(ShopDb db)
		{
			// <sample insert-values>
			db.Orders
				.Value(o => o.CustomerId, 1)
				.Value(o => o.OrderedOn,  () => Sql.CurrentTimestamp)
				.Value(o => o.Status,     OrderStatus.New)
				.Insert();
			// </sample>
		}

		[Sample("insert-query")]
		public static void InsertQuery(ShopDb db)
		{
			// <sample insert-query>
			// start the stock of the products that have none
			db.Products
				.Where(p => !db.Stock.Any(s => s.ProductId == p.Id))
				.Into(db.Stock)
				.Value(s => s.ProductId, p => p.Id)
				.Value(s => s.Quantity,  0)
				.Insert();
			// </sample>
		}

		[Sample("update")]
		public static void Update(ShopDb db)
		{
			// <sample update>
			var product = new Product { Id = 1, Name = "Laptop", Price = 999, CategoryId = 1 };

			db.Update(product);
			// </sample>
		}

		[Sample("update-ignore", NoFSharp = NoRecords + " Use Set, as in the next sample.")]
		public static void UpdateIgnore(ShopDb db)
		{
			// <sample update-ignore>
			var product = new Product { Id = 1, Name = "Laptop", Price = 999 };

			// keep the category that is in the table
			db.Products.Update(product, u => u.Ignore(p => p.CategoryId));
			// </sample>
		}

		[Sample("update-set")]
		public static void UpdateSet(ShopDb db)
		{
			// <sample update-set>
			db.Products
				.Where(p => p.Category.Name == "Accessories")
				.Set(p => p.Price, p => p.Price * 0.9m)
				.Update();
			// </sample>
		}

		[Sample("delete")]
		public static void Delete(ShopDb db)
		{
			// <sample delete>
			db.OrderItems
				.Where(i => i.Order.Status == OrderStatus.Cancelled)
				.Delete();

			db.Orders
				.Where(o => o.Status == OrderStatus.Cancelled)
				.Delete();
			// </sample>
		}

		[Sample("upsert")]
		public static void Upsert(ShopDb db)
		{
			// <sample upsert>
			var delivered = new Stock { ProductId = 1, Quantity = 5 };

			// a new product gets the quantity, a known one gets it added
			db.Stock.Upsert(delivered, u => u
				.Update(v => v
					.Set(s => s.Quantity, (target, source) => target.Quantity + source.Quantity)));
			// </sample>
		}

		[Sample("upsert-many",
			Unsupported     = [Db.MySql, Db.SQLite],
			Refusal         = "Upsert configuration requires MERGE lowering",
			UnsupportedText = "{0} has no MERGE statement.",
			NoFSharp        = NoRecords + " Use Merge.")]
		public static void UpsertMany(ShopDb db)
		{
			// <sample upsert-many>
			var counted = new[]
			{
				new Stock { ProductId = 1, Quantity = 10 },
				new Stock { ProductId = 2, Quantity = 20 },
			};

			db.Stock.Upsert(counted, u => u.Match((target, source) => target.ProductId == source.ProductId));
			// </sample>
		}
	}
}
