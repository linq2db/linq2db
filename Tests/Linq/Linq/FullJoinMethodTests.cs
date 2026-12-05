#if NET11_0_OR_GREATER
using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class FullJoinMethodTests : TestBase
	{
		[Test]
		public void FullJoinSimple([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				db.Parent.FullJoin(db.Child, p => p.ParentID, c => c.ParentID, (p, c) => new { ParentID = (int?)p!.ParentID, ChildID = (int?)c!.ChildID });

			AssertQuery(query);
		}

		[Test]
		public void FullJoinUnmatchedOnBothSides([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				db.Parent
					.Where(p => p.ParentID < 3)
					.FullJoin(
						db.Child.Where(c => c.ParentID > 1),
						p => p.ParentID,
						c => c.ParentID,
						(p, c) => new { ParentID = (int?)p!.ParentID, ChildID = (int?)c!.ChildID });

			AssertQuery(query);
		}

		[Test]
		public void FullJoinEntities([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				db.Parent
					.Where(p => p.ParentID < 3)
					.FullJoin(
						db.Child.Where(c => c.ParentID > 1),
						p => p.ParentID,
						c => c.ParentID,
						(p, c) => new { p, c });

			AssertQuery(query);
		}

		[Test]
		public void FullJoinWithCompositeKey([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));

			var query =
				db.Parent.FullJoin(
					db.Child,
					p => new { p.ParentID, ID2 = p.Value1 ?? 0 },
					c => new { c.ParentID, ID2 = c.ParentID },
					(p, c) => new { p, c });

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6311")]
		public void FullJoinTupleOverload([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => p.ParentID < 3)
				.FullJoin(db.Child.Where(c => c.ParentID > 1), p => p.ParentID, c => c.ParentID);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6311")]
		public void FullJoinTupleOverloadComposed([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => p.ParentID < 3)
				.FullJoin(db.Child.Where(c => c.ParentID > 1), p => p.ParentID, c => c.ParentID)
				.Select(t => new { ParentID = (int?)t.Outer!.ParentID, ChildID = (int?)t.Inner!.ChildID });

			AssertQuery(query);
		}

		[Table]
		public sealed class FullJoinCteItem
		{
			[PrimaryKey] public int  Id    { get; set; }
			[Column]     public int  Value { get; set; }
			[Column]     public long Big   { get; set; }

			public static FullJoinCteItem[] Seed(int first, int last)
			{
				return Enumerable
					.Range(first, last - first + 1)
					.Select(i => new FullJoinCteItem { Id = i, Value = 10 - i, Big = i })
					.ToArray();
			}
		}

		public sealed class FullJoinCteRow
		{
			public int  Id     { get; set; }
			public long Weight { get; set; }
		}

		[ActiveIssue(6506, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 2, 3, 4]{1}but was",
			Details = "FullJoin of two CTEs drops the x != null check and returns Ids 0, 1, 2, 3; measured on every local provider with FULL JOIN")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6506")]
		public void FullJoinOfCtesKeepsNullChecks([DataSources(
			true,
			TestProvName.AllAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable("FjItemA", FullJoinCteItem.Seed(1, 3));
			using var t2 = db.CreateLocalTable("FjItemB", FullJoinCteItem.Seed(2, 4));

			var a = t1
				.Select(e => new FullJoinCteRow { Id = e.Id, Weight = e.Big })
				.AsCte("a");

			var b = t2
				.Select(e => new FullJoinCteRow { Id = e.Id, Weight = e.Big })
				.AsCte("b");

			var query = a.FullJoin(
				b,
				(x, y) => x.Id == y.Id,
				(x, y) => new
				{
					Id   = x != null ? x.Id : y.Id,
					HasX = x != null,
					HasY = y != null,
				});

			var result = query
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			result
				.Select(r => r.Id)
				.ShouldBe(new[] { 1, 2, 3, 4 });

			result
				.Select(r => r.HasX)
				.ShouldBe(new[] { true, true, true, false });

			result
				.Select(r => r.HasY)
				.ShouldBe(new[] { false, true, true, true });
		}

		// DuckDB is left out: "Non-inner join on correlated columns not supported"
		[ActiveIssue(6538, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[(1, 1, 11, 111), (2, 2, 21, 211){1}but",
			Details = "The outer-dependent filter is moved into the FULL JOIN ON and extra rows come back; measured on PostgreSQL 18 and SQL Server 2022")]
		[ActiveIssue(6538, Configuration = ProviderName.PostgreSQL92, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "invalid reference to FROM-clause entry for table \"p\"",
			Details = "The outer-dependent filter is moved into the FULL JOIN ON and PostgreSQL 9.2 rejects the outer reference; measured on CI: PostgreSQL.9.2")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6538")]
		public void FullJoinFilteredByOuterSourceKeepsFilterOutsideOn([IncludeDataSources(
			true,
			TestProvName.AllPostgreSQL,
			TestProvName.AllSqlServer2022)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from x in
					(
						from c in db.Child
							.Where(c => c.ParentID == p.ParentID)
							.Select(c => new { c.ChildID, P = (int?)p.ParentID })
						from g in db.GrandChild
							.Where(g => g.ParentID == p.ParentID)
							.FullJoin(g => g.ChildID == c.ChildID)
						select new { c.P, CID = (int?)c.ChildID, g.GrandChildID }
					)
				select new { p.ParentID, x.P, x.CID, x.GrandChildID };

			var actual = query
				.ToList()
				.Select(r => (r.ParentID, r.P, r.CID, r.GrandChildID))
				.ToList();

			var expected = new List<(int ParentID, int? P, int? CID, int? GrandChildID)>();

			foreach (var p in Parent)
			{
				var children      = Child
					.Where(c => c.ParentID == p.ParentID)
					.ToList();
				var grandChildren = GrandChild
					.Where(g => g.ParentID == p.ParentID)
					.ToList();

				foreach (var c in children)
				{
					var matches = grandChildren
						.Where(g => g.ChildID == c.ChildID)
						.ToList();

					if (matches.Count == 0)
						expected.Add((p.ParentID, p.ParentID, c.ChildID, null));
					else
						expected.AddRange(matches.Select(g => (p.ParentID, (int?)p.ParentID, (int?)c.ChildID, g.GrandChildID)));
				}

				// right-only rows: no child on the left side, so P and CID are null
				foreach (var orphan in grandChildren.Where(g => !children.Any(c => c.ChildID == g.ChildID)))
					expected.Add((p.ParentID, null, null, orphan.GrandChildID));
			}

			actual.ShouldBe(expected, ignoreOrder: true);
		}
	}
}
#endif
