using System;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

namespace DocsSamples.Articles
{
	[Article("associations")]
	public static class Associations
	{
		[Sample("to-one")]
		public static IQueryable ToOne(ShopDb db)
		{
			// <sample to-one>
			var query =
				from o in db.Orders
				where o.Customer.City == "Kyiv"
				select new
				{
					Customer = o.Customer.Name,
					OrderId  = o.Id
				};
			// </sample>

			return query;
		}

		[Sample("nullable")]
		public static IQueryable Nullable(ShopDb db)
		{
			// <sample nullable>
			var query =
				from c in db.Categories
				select new
				{
					Category = c.Name,
					Parent   = c.Parent!.Name
				};
			// </sample>

			return query;
		}

		[Sample("to-many")]
		public static IQueryable ToMany(ShopDb db)
		{
			// <sample to-many>
			var query =
				from c in db.Customers
				where c.Orders.Any(o => o.Status == OrderStatus.New)
				select new
				{
					Customer = c.Name,
					Orders   = c.Orders.Count()
				};
			// </sample>

			return query;
		}

		[Sample("flatten")]
		public static IQueryable Flatten(ShopDb db)
		{
			// <sample flatten>
			var query =
				from c in db.Customers
				from o in c.Orders
				from i in o.Items
				select new
				{
					Customer = c.Name,
					Product  = i.Product.Name
				};
			// </sample>

			return query;
		}

		// <sample predicate>
		[Association(
			ThisKey             = nameof(Customer.Id),
			OtherKey            = nameof(Order.CustomerId),
			ExpressionPredicate = nameof(IsShipped))]
		public static IQueryable<Order> ShippedOrders(this Customer customer)
			=> throw new InvalidOperationException("Only for queries.");

		static Expression<Func<Customer, Order, bool>> IsShipped()
			=> (customer, order) => order.Status == OrderStatus.Shipped;
		// </sample>

		[Sample("predicate")]
		public static IQueryable Predicate(ShopDb db)
		{
			// <sample predicate>

			var query =
				from c in db.Customers
				from o in c.ShippedOrders()
				select new
				{
					Customer = c.Name,
					OrderId  = o.Id
				};
			// </sample>

			return query;
		}

		// <sample query>
		[Association(QueryExpressionMethod = nameof(LatestOrderQuery), CanBeNull = true)]
		public static Order? LatestOrder(this Customer customer)
			=> throw new InvalidOperationException("Only for queries.");

		static Expression<Func<Customer, IDataContext, IQueryable<Order>>> LatestOrderQuery()
			=> (customer, db) => db.GetTable<Order>()
				.Where(o => o.CustomerId == customer.Id)
				.OrderByDescending(o => o.OrderedOn)
				.Take(1);
		// </sample>

		[Sample("query", NoFSharp = "F# can't use a captured parameter in an association query yet.")]
		public static IQueryable Query(ShopDb db)
		{
			// <sample query>

			var query =
				from c in db.Customers
				select new
				{
					Customer = c.Name,
					Latest   = (DateTime?)c.LatestOrder()!.OrderedOn
				};
			// </sample>

			return query;
		}
	}
}
