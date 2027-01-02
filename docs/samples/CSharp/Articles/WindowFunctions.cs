using System.Linq;

using LinqToDB;

namespace DocsSamples.Articles
{
	// docs/source/documentation/sql/window-functions-(analytic-functions).md
	//
	// Members of a projection are in alphabetical order: F# sorts those of an anonymous record, and the
	// columns of both versions have to come in the same order.
	[Article("window-functions", Databases =
	[
		Db.SqlServer, Db.PostgreSQL, Db.MySql, Db.Oracle, Db.SQLite, Db.ClickHouse, Db.DuckDB, Db.Firebird,
	])]
	public static class WindowFunctions
	{
		[Sample("first-example")]
		public static IQueryable FirstExample(ShopDb db)
		{
			// <sample first-example>
			var query =
				from p in db.Products
				select new
				{
					p.Name,
					Position = Sql.Window.RowNumber(w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)),
					PreviousPrice = Sql.Window.Lag(p.Price, w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)),
					RunningTotal = Sql.Window.Sum(p.Price, w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)),
				};
			// </sample>

			return query;
		}

		[Sample("call-syntax")]
		public static IQueryable CallSyntax(ShopDb db)
		{
			// <sample call-syntax>
			var query =
				from i in db.OrderItems
				join o in db.Orders on i.OrderId equals o.Id
				select new
				{
					Average = Sql.Window.Average(i.Quantity, w => w
						.PartitionBy(o.CustomerId, i.ProductId)
						.OrderBy(i.Quantity)),

					Count = Sql.Window.Count(i.Id, w => w
						.PartitionBy(o.CustomerId)
						.OrderBy(i.Quantity)
						.RangeBetween.Unbounded.And.CurrentRow),

					DenseRank = Sql.Window.DenseRank(w => w
						.PartitionBy(o.CustomerId, i.ProductId)
						.OrderBy(i.Quantity)),

					Rank = Sql.Window.Rank(w => w
						.PartitionBy(o.CustomerId, i.ProductId)
						.OrderBy(i.Quantity)
						.ThenBy(i.UnitPrice)),

					RowNumber = Sql.Window.RowNumber(w => w
						.PartitionBy(o.CustomerId, i.ProductId)
						.OrderByDesc(i.Quantity)
						.ThenBy(i.UnitPrice)
						.ThenByDesc(i.Id)),

					Sum = Sql.Window.Sum(i.Quantity, w => w
						.PartitionBy(o.CustomerId, i.ProductId)
						.OrderBy(i.Quantity)),
				};
			// </sample>

			return query;
		}

		[Sample("nulls-position")]
		public static IQueryable NullsPosition(ShopDb db)
		{
			// <sample nulls-position>
			var query =
				from o in db.Orders
				select new
				{
					o.Id,
					Position = Sql.Window.RowNumber(w => w
						.OrderBy(o.ShippedOn, Sql.NullsPosition.Last)
						.ThenBy(o.Id)),
				};
			// </sample>

			return query;
		}

		[Sample("frames")]
		public static IQueryable Frames(ShopDb db)
		{
			// <sample frames>
			var query =
				from p in db.Products
				select new
				{
					// the previous row, the current row and the next row
					MovingTotal = Sql.Window.Sum(p.Price, w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)
						.RowsBetweenValues(1, 1)),

					// the whole partition
					PartitionTotal = Sql.Window.Sum(p.Price, w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)
						.RowsBetween.Unbounded.And.Unbounded),

					// from the first row of the partition to the current row
					RunningTotal = Sql.Window.Sum(p.Price, w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)
						.RowsBetween.Unbounded.And.CurrentRow),
				};
			// </sample>

			return query;
		}

		// the first database is shown by default, and SQL Server refuses this query
		[Sample("range-offset", Databases =
		[
			Db.PostgreSQL, Db.MySql, Db.Oracle, Db.SQLite, Db.ClickHouse, Db.DuckDB, Db.Firebird, Db.SqlServer,
		])]
		[KnownIssue(Db.SqlServer, "https://github.com/linq2db/linq2db/issues/6707", "RANGE is only supported with UNBOUNDED and CURRENT ROW")]
		public static IQueryable RangeOffset(ShopDb db)
		{
			// <sample range-offset>
			var query =
				from i in db.OrderItems
				select new
				{
					i.Id,
					// items of the same order and of the one before it
					Quantity = Sql.Window.Sum(i.Quantity, w => w
						.OrderBy(i.OrderId)
						.RangeBetween.ValuePreceding(1).And.CurrentRow),
				};
			// </sample>

			return query;
		}

		[Sample("neighbours")]
		public static IQueryable Neighbours(ShopDb db)
		{
			// <sample neighbours>
			var query =
				from p in db.Products
				select new
				{
					Cheapest = Sql.Window.FirstValue(p.Price, w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)),

					Dearest = Sql.Window.LastValue(p.Price, w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)
						.RowsBetween.Unbounded.And.Unbounded),

					NextButOne = Sql.Window.Lead(p.Price, 2, w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)),

					Previous = Sql.Window.Lag(p.Price, w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)),

					PreviousOrOwn = Sql.Window.Lag(p.Price, 1, p.Price, w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)),
				};
			// </sample>

			return query;
		}

		[Sample("filter")]
		public static IQueryable Filter(ShopDb db)
		{
			// <sample filter>
			var query =
				from p in db.Products
				select new
				{
					Expensive = Sql.Window.Count(w => w
						.Filter(p.Price > 100)
						.PartitionBy(p.CategoryId)),
					p.Name,
				};
			// </sample>

			return query;
		}

		[Sample("define-window")]
		public static IQueryable DefineWindow(ShopDb db)
		{
			// <sample define-window>
			var query =
				from p in db.Products
				let wnd = Sql.Window.DefineWindow(w => w
					.PartitionBy(p.CategoryId)
					.OrderBy(p.Price))
				select new
				{
					p.Name,
					Position      = Sql.Window.RowNumber(w => w.UseWindow(wnd)),
					PreviousPrice = Sql.Window.Lag(p.Price, w => w.UseWindow(wnd)),
					RunningTotal  = Sql.Window.Sum(p.Price, w => w.UseWindow(wnd)),
				};
			// </sample>

			return query;
		}

		[Sample("ignore-nulls",
			Unsupported     = [Db.PostgreSQL, Db.MySql, Db.SQLite, Db.ClickHouse, Db.Firebird],
			Refusal         = "IGNORE NULLS is not supported by current provider.",
			UnsupportedText = "Linq To DB does not support IGNORE NULLS on {0}.")]
		public static IQueryable IgnoreNulls(ShopDb db)
		{
			// <sample ignore-nulls>
			var query =
				from o in db.Orders
				let wnd = Sql.Window.DefineWindow(w => w
					.PartitionBy(o.CustomerId)
					.OrderBy(o.Id))
				select new
				{
					o.Id,
					LastShipping = Sql.Window.Lag(o.ShippedOn, w => w
						.IgnoreNulls()
						.UseWindow(wnd)),
				};
			// </sample>

			return query;
		}

		[Sample("filter-by-window")]
		public static IQueryable FilterByWindow(ShopDb db)
		{
			// <sample filter-by-window>
			var ranked =
				from p in db.Products
				select new
				{
					Position = Sql.Window.RowNumber(w => w
						.PartitionBy(p.CategoryId)
						.OrderBy(p.Price)),
					Product  = p,
				};

			var cheapest =
				from r in ranked
				where r.Position == 1
				select r.Product;
			// </sample>

			return cheapest;
		}

		[Sample("keep", Databases = [Db.Oracle])]
		public static IQueryable Keep(ShopDb db)
		{
			// <sample keep>
			var query =
				from i in db.OrderItems
				select new
				{
					LastPrice = Sql.Window.Max(i.UnitPrice, w => w
						.KeepLast()
						.OrderBy(i.OrderId)),

					LowestInFirstOrder = Sql.Window.Min(i.UnitPrice, w => w
						.KeepFirst()
						.OrderBy(i.OrderId)
						.PartitionBy(i.ProductId)),

					Median = Sql.Window.PercentileCont(0.5, w => w
						.OrderBy(i.UnitPrice)
						.PartitionBy(i.ProductId)),
				};
			// </sample>

			return query;
		}

		[Sample("group-aggregates", Databases = [Db.Oracle, Db.PostgreSQL])]
		public static IQueryable GroupAggregates(ShopDb db)
		{
			// <sample group-aggregates>
			var query =
				from p in db.Products
				group p by p.CategoryId into g
				select new
				{
					CategoryId = g.Key,
					Median     = g.PercentileCont(0.5, (p, w) => w.OrderBy(p.Price)),
					RankOf300  = g.Rank(300m, (p, w) => w.OrderBy(p.Price)),
				};
			// </sample>

			return query;
		}

		[Sample("string-join")]
		public static IQueryable StringJoin(ShopDb db)
		{
			// <sample string-join>
			var query =
				from p in db.Products
				group p by p.CategoryId into g
				select new
				{
					CategoryId = g.Key,
					Products   = string.Join(", ", g
						.OrderBy(p => p.Name)
						.Select(p => p.Name)),
				};
			// </sample>

			return query;
		}
	}
}
