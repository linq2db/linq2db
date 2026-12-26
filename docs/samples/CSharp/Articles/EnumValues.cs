using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

namespace DocsSamples.Articles
{
	[Article("enum-values")]
	public static class EnumValues
	{
		[Sample("number")]
		public static IQueryable Number(ShopDb db)
		{
			// <sample number>
			var query =
				from o in db.Orders
				where o.Status == OrderStatus.Shipped
				select new { o.Id, o.Status };
			// </sample>

			return query;
		}

		// <sample map-value>
		public enum City
		{
			[MapValue("Kyiv")]     Kyiv,
			[MapValue("Lisbon")]   Lisbon,
			[MapValue("New York")] NewYork,
		}

		[Table("Customers")]
		public class CityCustomer
		{
			[PrimaryKey, Identity] public int    Id   { get; set; }
			[Column, NotNull]      public string Name { get; set; } = null!;
			[Column]               public City?  City { get; set; }
		}
		// </sample>

		[Sample("map-value")]
		public static IQueryable MapValue(ShopDb db)
		{
			// <sample map-value>

			var query =
				from c in db.GetTable<CityCustomer>()
				where c.City == City.Kyiv
				select new { c.City, c.Name };
			// </sample>

			return query;
		}
	}
}
