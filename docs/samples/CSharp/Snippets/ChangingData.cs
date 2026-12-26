using System.Linq;

using LinqToDB;

namespace DocsSamples.Snippets
{
	static class ChangingDataSnippets
	{
		static void Set(ShopDb db, int id, string? name, decimal? price)
		{
			// <set>
			var update = db.Products
				.Where(p => p.Id == id)
				.AsUpdatable();

			if (name  != null) update = update.Set(p => p.Name,  name);
			if (price != null) update = update.Set(p => p.Price, price.Value);

			update.Update();
			// </set>
		}
	}
}
