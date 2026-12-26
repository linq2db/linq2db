using System.Linq;
using System.Threading.Tasks;

namespace DocsSamples.Snippets.QuickStartProject
{
	// <model>
	using LinqToDB;
	using LinqToDB.Async;
	using LinqToDB.Data;
	using LinqToDB.Mapping;

	[Table("Categories")]
	public class Category
	{
		[PrimaryKey, Identity] public int    Id   { get; set; }
		[Column, NotNull]      public string Name { get; set; } = null!;
	}

	[Table("Products")]
	public class Product
	{
		[PrimaryKey, Identity] public int     Id         { get; set; }
		[Column, NotNull]      public string  Name       { get; set; } = null!;
		[Column]               public decimal Price      { get; set; }
		[Column]               public int     CategoryId { get; set; }

		[Association(ThisKey = nameof(CategoryId), OtherKey = nameof(Category.Id), CanBeNull = false)]
		public Category Category { get; set; } = null!;
	}

	public class ShopDb(DataOptions options) : DataConnection(options)
	{
		public ITable<Category> Categories => this.GetTable<Category>();
		public ITable<Product>  Products   => this.GetTable<Product>();
	}
	// </model>

	static class Use
	{
		static async Task Connect()
		{
			// <connect>
			var options = new DataOptions().UseSQLite("Data Source=shop.db");

			await using var db = new ShopDb(options);

			// for a new database; a real application uses a migration tool
			await db.CreateTableAsync<Category>(tableOptions: TableOptions.CheckExistence);
			await db.CreateTableAsync<Product>(tableOptions: TableOptions.CheckExistence);
			// </connect>
		}

		static async Task Read(IQueryable<Product> query)
		{
			// <read>
			var products = await query.ToListAsync();
			// </read>

			_ = products;
		}

		static async Task Change(ShopDb db)
		{
			// <change>
			var id = await db.InsertWithInt32IdentityAsync(new Product { Name = "Desk", Price = 250, CategoryId = 2 });

			await db.Products
				.Where(p => p.Id == id)
				.Set(p => p.Price, p => p.Price * 0.9m)
				.UpdateAsync();

			await db.Products
				.Where(p => p.Id == id)
				.DeleteAsync();
			// </change>
		}
	}
}
