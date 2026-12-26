using System;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Mapping;

namespace DocsSamples.Articles
{
	[Article("expression-method")]
	public static class ExpressionMethods
	{
		// <sample method>
		[ExpressionMethod(nameof(TotalExpression))]
		public static decimal Total(this Order order)
			=> order.Items.Sum(i => i.Quantity * i.UnitPrice);

		static Expression<Func<Order, decimal>> TotalExpression()
			=> order => order.Items.Sum(i => i.Quantity * i.UnitPrice);
		// </sample>

		[Sample("method")]
		public static IQueryable Method(ShopDb db)
		{
			// <sample method>

			var query =
				from o in db.Orders
				where o.Total() > 1000
				select new { o.Id, o.OrderedOn };
			// </sample>

			return query;
		}

		// <sample parameters>
		[ExpressionMethod(nameof(IsOrderedInExpression))]
		public static bool IsOrderedIn(this Order order, int year)
			=> order.OrderedOn.Year == year;

		static Expression<Func<Order, int, bool>> IsOrderedInExpression()
			=> (order, year) =>
				order.OrderedOn >= new DateTime(year, 1, 1) &&
				order.OrderedOn <  new DateTime(year + 1, 1, 1);
		// </sample>

		[Sample("parameters")]
		public static IQueryable Parameters(ShopDb db)
		{
			// <sample parameters>

			var query =
				from o in db.Orders
				where o.IsOrderedIn(2026)
				select new { o.Id, o.OrderedOn };
			// </sample>

			return query;
		}

		// <sample column>
		[Table("Orders")]
		public class OrderWithTotal
		{
			[PrimaryKey, Identity] public int      Id        { get; set; }
			[Column]               public DateTime OrderedOn { get; set; }

			[ExpressionMethod(nameof(TotalExpression), IsColumn = true)]
			public decimal Total { get; set; }

			static Expression<Func<OrderWithTotal, IDataContext, decimal>> TotalExpression()
				=> (order, db) => db.GetTable<OrderItem>()
					.Where(i => i.OrderId == order.Id)
					.Sum(i => i.Quantity * i.UnitPrice);
		}
		// </sample>

		[Sample("column", NoFSharp = "It needs a property that can be set, and a record has none.")]
		public static IQueryable Column(ShopDb db)
		{
			// <sample column>

			var query = db.GetTable<OrderWithTotal>();
			// </sample>

			return query;
		}
	}
}
