#if NET10_0_OR_GREATER

using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class LeftJoinMethodTests : TestBase
	{
		[Table]
		public class Order
		{
			[PrimaryKey] public int    Id         { get; set; }
			[Column]     public int    CustomerId { get; set; }
			[Column]     public string Name       { get; set; } = null!;
		}

		[Table]
		public class Customer
		{
			[PrimaryKey] public int    Id   { get; set; }
			[Column]     public string Name { get; set; } = null!;
		}

		static readonly Customer[] Customers =
		[
			new() { Id = 1, Name = "Alice" },
			new() { Id = 2, Name = "Bob" },
			new() { Id = 3, Name = "Carol" },
		];

		// CustomerId=1: 2 orders (matched)
		// CustomerId=2: 1 order  (matched)
		// CustomerId=3: 0 orders (unmatched — null on right)
		static readonly Order[] Orders =
		[
			new() { Id = 10, CustomerId = 1, Name = "Order-A" },
			new() { Id = 20, CustomerId = 1, Name = "Order-B" },
			new() { Id = 30, CustomerId = 2, Name = "Order-C" },
		];

		[Test]
		public void LeftJoinSimple([DataSources] string context)
		{
			using var db        = GetDataContext(context);
			using var customers = db.CreateLocalTable(Customers);
			using var orders    = db.CreateLocalTable(Orders);

			var query = customers
				.LeftJoin(orders, c => c.Id, o => o.CustomerId, (c, o) => new { c.Name, OrderName = o!.Name });

			AssertQuery(query);
		}

		[Test]
		public void LeftJoinWithFilter([DataSources] string context)
		{
			using var db        = GetDataContext(context);
			using var customers = db.CreateLocalTable(Customers);
			using var orders    = db.CreateLocalTable(Orders);

			var query = customers
				.Where(c => c.Id >= 2)
				.LeftJoin(orders, c => c.Id, o => o.CustomerId, (c, o) => new { c.Name, OrderName = o!.Name });

			AssertQuery(query);
		}

		[Test]
		public void LeftJoinWithSubquery([DataSources(TestProvName.AllSybase)] string context)
		{
			using var db        = GetDataContext(context);
			using var customers = db.CreateLocalTable(Customers);
			using var orders    = db.CreateLocalTable(Orders);

			var actual = customers
				.Where(c => c.Id > 0)
				.Take(10)
				.LeftJoin(
					orders,
					c => c.Id,
					o => o.CustomerId,
					(c, o) => new { CustomerId = (int?)c!.Id, OrderId = (int?)o!.Id })
				.ToList();

			var expected = customers.ToList()
				.Where(c => c.Id > 0)
				.Take(10)
				.LeftJoin(
					orders,
					c => c.Id,
					o => o.CustomerId,
					(c, o) => new { CustomerId = (int?)c!.Id, OrderId = o?.Id })
				.ToList();

			AreEqual(expected, actual);
		}

		[Test]
		public void LeftJoinWithProjection([DataSources] string context)
		{
			using var db        = GetDataContext(context);
			using var customers = db.CreateLocalTable(Customers);
			using var orders    = db.CreateLocalTable(Orders);

			var actual = customers
				.LeftJoin(orders, c => c.Id, o => o.CustomerId, (c, o) => new { c, o })
				.Select(x => new { CustomerName = x.c.Name, OrderId = (int?)x.o!.Id })
				.ToList();

			var expected = customers.ToList()
				.LeftJoin(orders, c => c.Id, o => o.CustomerId, (c, o) => new { c, o })
				.Select(x => new { CustomerName = x.c.Name, OrderId = x.o?.Id })
				.ToList();

			AreEqual(expected, actual);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6310")]
		public void LeftJoinWithNullComparer([DataSources] string context)
		{
			using var db        = GetDataContext(context);
			using var customers = db.CreateLocalTable(Customers);
			using var orders    = db.CreateLocalTable(Orders);

			var query = customers
				.LeftJoin(orders, c => c.Id, o => o.CustomerId, (c, o) => new { c.Name, OrderName = o!.Name }, null);

			AssertQuery(query);
		}

		[Table]
		public sealed class LeftJoinCteItem
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Value { get; set; }
		}

		public sealed class LeftJoinCteKey
		{
			public int Id { get; set; }
		}

		[ActiveIssue(6508, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[0, 0, 1, 1]{1}but was",
			Details = "LeftJoin row != null over a CTE with a non-nullable key folds to a constant; measured on every local CTE provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6508")]
		public void LeftJoinToCteRowNullCheckNonNullableKey([CteContextSource] string context)
		{
			using var db    = GetDataContext(context);
			using var items = db.CreateLocalTable(
				"LjCteItem",
				new LeftJoinCteItem[]
				{
					new() { Id = 1, Value = 1 },
					new() { Id = 2, Value = 2 },
					new() { Id = 3, Value = 3 },
					new() { Id = 4, Value = 4 },
				});
			using var tiers = db.CreateLocalTable(
				"LjCteItem2",
				new LeftJoinCteItem[]
				{
					new() { Id = 1, Value = 1 },
					new() { Id = 2, Value = 2 },
				});

			var tier = tiers
				.Select(e => new LeftJoinCteKey { Id = e.Id })
				.AsCte("tier");

			var query =
				from b in items
				from k in tier.LeftJoin(k => k.Id == b.Id)
				select new { b.Id, InTier = k != null ? 0 : 1 };

			var result = query
				.OrderBy(r => r.Id)
				.ToList();

			result
				.Select(r => r.Id)
				.ShouldBe(new[] { 1, 2, 3, 4 });

			result
				.Select(r => r.InTier)
				.ShouldBe(new[] { 0, 0, 1, 1 });
		}

		// DuckDB is not a control: it rejects the shape ("Non-inner join on correlated columns not supported")
		[ActiveIssue(6537, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}{ ChildID = 77, GrandChildID = , P =  }]{1}is missing",
			Details = "The inner projection reads the outer source's value on unmatched rows; measured on PostgreSQL.18 and SqlServer.2022")]
		[ActiveIssue(6537, Configuration = ProviderName.PostgreSQL92, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "The LINQ expression could not be converted to SQL",
			Details = "PostgreSQL 9.2 has no lateral join, so the query cannot be translated; measured on CI: PostgreSQL.9.2")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6537")]
		public void LeftJoinInnerProjectsOuterSourceValueOnUnmatchedRow([IncludeDataSources(
			true,
			TestProvName.AllPostgreSQL,
			TestProvName.AllSqlServer2022)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.LeftJoin(
						db.GrandChild.Select(g => new { g.ChildID, g.GrandChildID, P = (int?)p.ParentID }),
						(c, g) => c.ChildID == g.ChildID && g.P == c.ParentID,
						(c, g) => new { c.ChildID, g!.GrandChildID, g.P })
				select r;

			var actual = query.ToList();

			var expected =
				(
					from p in Parent
					from c in Child
					where c.ParentID == p.ParentID
					join gc in GrandChild on (int?)c.ChildID equals gc.ChildID into gs
					from g in gs.DefaultIfEmpty()
					select new
					{
						c.ChildID,
						GrandChildID = g?.GrandChildID,
						P            = g == null ? null : (int?)p.ParentID,
					}
				)
				.ToList();

			actual.ShouldBe(expected, ignoreOrder: true);
		}

#if NET11_0_OR_GREATER
		// called as a static method: the extension form binds to the test-only ExpressionTestExtensions.LeftJoin
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6311")]
		public void LeftJoinTupleOverload([DataSources] string context)
		{
			using var db        = GetDataContext(context);
			using var customers = db.CreateLocalTable(Customers);
			using var orders    = db.CreateLocalTable(Orders);

			var query = Queryable.LeftJoin(customers, orders, c => c.Id, o => o.CustomerId)
				.Select(t => new { t.Outer.Name, OrderName = t.Inner!.Name });

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6311")]
		public void LeftJoinTupleOverloadUnmatched([DataSources] string context)
		{
			using var db        = GetDataContext(context);
			using var customers = db.CreateLocalTable(Customers);
			using var orders    = db.CreateLocalTable(Orders);

			var query = Queryable.LeftJoin(customers, orders, c => c.Id, o => o.CustomerId)
				.Where(t => t.Inner == null)
				.Select(t => t.Outer.Name);

			AssertQuery(query);
		}
#endif
	}
}

#endif
