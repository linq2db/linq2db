using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.ClickHouse;
using LinqToDB.DataProvider.MySql;
using LinqToDB.DataProvider.Oracle;
using LinqToDB.DataProvider.PostgreSQL;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.DataProvider.SqlServer;

namespace DocsSamples.Articles
{
	[Article("query-hints")]
	public static class QueryHints
	{
		[Sample("table")]
		public static IQueryable Table(ShopDb db)
		{
			// <sample table>
			var orders = db.Orders
				.AsSqlServer()
					.WithReadPast()
				.AsMySql()
					.UseIndexHint("PRIMARY")
				.AsOracle()
					.FullHint()
				.AsSQLite()
					.NotIndexedHint();

			var query =
				from o in orders
				where o.Status == OrderStatus.New
				select o.Id;
			// </sample>

			return query;
		}

		[Sample("statement", Databases = [Db.SqlServer, Db.MySql, Db.Oracle, Db.ClickHouse])]
		public static IQueryable Statement(ShopDb db)
		{
			// <sample statement>
			var query =
				(from o in db.Orders
				 group o by o.CustomerId into g
				 select new { CustomerId = g.Key, Orders = g.Count() })
				.AsSqlServer()
					.OptionRecompile()
					.OptionMaxDop(2)
				.AsMySql()
					.MaxExecutionTimeHint(1000)
				.AsOracle()
					.ParallelHint(2)
				.AsClickHouse()
					.SettingsHint("max_threads={0}", 2);
			// </sample>

			return query;
		}

		[Sample("lock", Databases = [Db.SqlServer, Db.PostgreSQL, Db.MySql])]
		public static IQueryable Lock(ShopDb db)
		{
			// <sample lock>
			// take ten new orders that nobody else is working on
			var query =
				db.Orders
					.AsSqlServer()
						.WithUpdLock()
						.WithReadPast()
					.Where(o => o.Status == OrderStatus.New)
					.Take(10)
				.AsPostgreSQL()
					.ForUpdateSkipLockedHint()
				.AsMySql()
					.ForUpdateSkipLockedHint();
			// </sample>

			return query;
		}

		[Sample("lock-oracle", Databases = [Db.Oracle])]
		public static IQueryable LockOracle(ShopDb db)
		{
			// <sample lock-oracle>
			var query =
				db.Orders
					.Where(o => o.Status == OrderStatus.New)
				.AsOracle()
					.ForUpdateSkipLockedHint();
			// </sample>

			return query;
		}

		[Sample("join", Databases = [Db.SqlServer, Db.Oracle])]
		public static IQueryable Join(ShopDb db)
		{
			// <sample join>
			var query =
				(from i in db.OrderItems.TableID("items")
				 join p in db.Products
					.AsSqlServer()
						.JoinHashHint()
					on i.ProductId equals p.Id
				 select new { p.Name, i.Quantity })
				.AsOracle()
					.UseHashHint(Sql.TableSpec("items"));
			// </sample>

			return query;
		}

		[Sample("scope", Databases = [Db.SqlServer])]
		public static IQueryable Scope(ShopDb db)
		{
			// <sample scope>
			var query =
				(from o in db.Orders
				 join c in db.Customers on o.CustomerId equals c.Id
				 select new { o.Id, c.Name })
				.AsSqlServer()
					.WithNoLockInScope();
			// </sample>

			return query;
		}

		[Sample("generic", Databases = [Db.SqlServer])]
		public static IQueryable Generic(ShopDb db)
		{
			// <sample generic>
			var query = db.Orders
				.TableHint("NOLOCK")
				.Where(o => o.Status == OrderStatus.New)
				.QueryHint("FAST 10");
			// </sample>

			return query;
		}
	}
}
