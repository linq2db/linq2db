#if NET5_0_OR_GREATER

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class DistinctByMethodTests : TestBase
	{
		public class TestData
		{
			public int      Id       { get; set; }
			public string   Name     { get; set; } = null!;
			public string   Group    { get; set; } = null!;
			// YDB requires a primary key on every table; Id has intentional duplicates, so key on the unique Date column.
			[PrimaryKey]
			public DateTime Date     { get; set; }
			public decimal  Amount   { get; set; }
			public bool     IsActive { get; set; }
			public int?     Priority { get; set; }

			public static List<TestData> Seed()
			{
				return
				[
					new TestData { Id = 1, Name = "Alice", Group   = "A", Date = new DateTime(2023, 1, 1), Amount  = 100.0m, IsActive = true,  Priority = 5    },
					new TestData { Id = 2, Name = "Bob", Group     = "B", Date = new DateTime(2023, 1, 2), Amount  = 200.0m, IsActive = false, Priority = null },
					new TestData { Id = 1, Name = "Alice", Group   = "A", Date = new DateTime(2023, 1, 3), Amount  = 150.0m, IsActive = true,  Priority = null },
					new TestData { Id = 3, Name = "Charlie", Group = "A", Date = new DateTime(2023, 1, 4), Amount  = 300.0m, IsActive = true,  Priority = 3    },
					new TestData { Id = 4, Name = "David", Group   = "B", Date = new DateTime(2023, 1, 5), Amount  = 400.0m, IsActive = false, Priority = 1    },
					new TestData { Id = 2, Name = "Bob", Group     = "B", Date = new DateTime(2023, 1, 6), Amount  = 250.0m, IsActive = false, Priority = 2    },
					new TestData { Id = 5, Name = "Eve", Group     = "C", Date = new DateTime(2023, 1, 7), Amount  = 500.0m, IsActive = true,  Priority = null },
					new TestData { Id = 6, Name = "Frank", Group   = "C", Date = new DateTime(2023, 1, 8), Amount  = 600.0m, IsActive = true,  Priority = 4    },
					new TestData { Id = 5, Name = "Eve", Group     = "C", Date = new DateTime(2023, 1, 9), Amount  = 550.0m, IsActive = true,  Priority = 6    },
					new TestData { Id = 7, Name = "Grace", Group   = "D", Date = new DateTime(2023, 1, 10), Amount = 700.0m, IsActive = false, Priority = null }
				];
			}
		}

		public class NullableKeyData
		{
			[PrimaryKey]
			public int     Id         { get; set; }
			public string  CustomerId { get; set; } = null!;
			[Nullable]
			public string? Country    { get; set; }
			public string  Region     { get; set; } = null!;

			public static List<NullableKeyData> Seed()
			{
				return
				[
					// Excluded by the DST filter, and ordered first by Id, by CustomerId and by Region while sharing
					// UK with DST01/DST03 — so if a preceding Where is ever dropped without throwing, this row wins
					// the UK partition and the result set changes. Without it a dropped filter is invisible to most
					// of the tests below, because OTH01 never wins its partition.
					new NullableKeyData { Id = 0, CustomerId = "AAA01", Country = "UK",     Region = "East"  },
					new NullableKeyData { Id = 1, CustomerId = "DST01", Country = "UK",     Region = "North" },
					new NullableKeyData { Id = 2, CustomerId = "DST02", Country = "USA",    Region = "South" },
					new NullableKeyData { Id = 3, CustomerId = "DST03", Country = "UK",     Region = "North" },
					new NullableKeyData { Id = 4, CustomerId = "DST04", Country = null,     Region = "South" },
					new NullableKeyData { Id = 5, CustomerId = "DST05", Country = "France", Region = "North" },
					new NullableKeyData { Id = 6, CustomerId = "OTH01", Country = "USA",    Region = "South" },
					new NullableKeyData { Id = 7, CustomerId = "DST06", Country = null,     Region = "North" }
				];
			}
		}

		public class RelatedData
		{
			[PrimaryKey]
			public int    Id      { get; set; }
			public int    OwnerId { get; set; }
			public string Tag     { get; set; } = null!;

			public static List<RelatedData> Seed()
			{
				return
				[
					new RelatedData { Id = 1, OwnerId = 1, Tag = "a" },
					new RelatedData { Id = 2, OwnerId = 1, Tag = "b" },
					new RelatedData { Id = 3, OwnerId = 2, Tag = "c" },
					new RelatedData { Id = 4, OwnerId = 3, Tag = "d" },
					new RelatedData { Id = 5, OwnerId = 5, Tag = "e" },
					new RelatedData { Id = 6, OwnerId = 7, Tag = "f" }
				];
			}
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByNullableKeyAfterWhere([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			// A nullable key column combined with a preceding Where: the ROW_NUMBER rewrite must not leave a
			// dangling column reference behind ("Table not found for '...'" at SQL-build time).
			var query = table
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.OrderBy(c => c.CustomerId)
				.DistinctBy(c => c.Country);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByNullableKeyNoFilter([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			// Breadth, not a regression pin: with no preceding operator there is no wrapper for the ROW_NUMBER
			// re-entry to peel, so this shape passed before the fix too.
			var query = table
				.OrderBy(c => c.CustomerId)
				.DistinctBy(c => c.Country);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByNonNullableKeyAfterWhere([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			var query = table
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.OrderBy(c => c.Id)
				.DistinctBy(c => c.CustomerId);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByFilterAfterOrderBy([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			// Same wrappers as DistinctByNullableKeyAfterWhere, stacked in the other order. Breadth, not a
			// regression pin: the Where lands on the wrapper the OrderBy already created, so nothing is lost
			// when that wrapper is peeled and this shape passed before the fix too.
			var query = table
				.OrderBy(c => c.CustomerId)
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.DistinctBy(c => c.Country);

			AssertQuery(query);
		}

		[ActiveIssue(6217, Configuration = TestProvName.AllSQLiteBase, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[3, 6]{1}but was", Details = "ROW_NUMBER lowering ranks by the last OrderBy only under ConcatenateOrderBy; measured on SQLite.MS and SQLite.Classic")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6217")]
		// SQLite: the ROW_NUMBER lowering of DistinctBy ranks by the last OrderBy only under ConcatenateOrderBy; DuckDB is the control
		public void DistinctByWithConcatenateOrderBy([IncludeDataSources(true, TestProvName.AllSQLiteBase, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context, o => o.UseConcatenateOrderBy(true));

			// concatenated ordering: 6, 3, 7, 5, 4, 2, 1 -> first even is 6, first odd is 3
			var query = db.Parent
				.OrderBy(p => p.ParentID % 3 == 0 ? 0 : 1)
				.OrderByDescending(p => p.ParentID)
				.DistinctBy(p => p.ParentID % 2)
				.Select(p => p.ParentID);

			query
				.ToList()
				.OrderBy(id => id)
				.ShouldBe([3, 6]);
		}

		[ActiveIssue(6218, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "could not be converted to SQL.{0}.DistinctBy(c => c.ParentID)", Details = "DistinctBy inside Contains loses its preceding OrderBy and is rejected; measured on SQLite, DuckDB and PostgreSQL 18")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6218")]
		// SQLite, DuckDB and PostgreSQL 18: DistinctBy inside Contains loses its preceding OrderBy and is rejected; all three fail, no healthy control
		public void DistinctByAfterOrderByInsideContains([IncludeDataSources(true, TestProvName.AllSQLiteBase, ProviderName.DuckDB, ProviderName.PostgreSQL18)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => db.Child
					.OrderBy(c => c.ChildID)
					.DistinctBy(c => c.ParentID)
					.Select(c => c.ChildID)
					.Contains(p.ParentID * 10 + 1));

			var expected = Parent
				.Where(p => Child
					.OrderBy(c => c.ChildID)
					.DistinctBy(c => c.ParentID)
					.Select(c => c.ChildID)
					.Contains(p.ParentID * 10 + 1))
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			query
				.Select(p => p.ParentID)
				.ToList()
				.OrderBy(id => id)
				.ShouldBe(expected);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[ActiveIssue(6245, Configurations = [TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllFirebird3Plus, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllSqlServer, TestProvName.AllYdb, TestProvName.AllAccessLibRed], ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "The LINQ expression 'e.RowNumber == 1' could not be converted to SQL.", Details = "Whole anonymous-row key is not flattened into the ROW_NUMBER partition; measured on SQLite, ClickHouse, DB2, Firebird 5, MySQL 8, Oracle 11, SQL Server 2022, YDB; measured on CI: Access LibRed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6245")]
		public void DistinctByWholeAnonymousRowKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Select(p => new { p.ParentID, p.Value1 })
				.DistinctBy(x => x);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[ActiveIssue(6245, Configurations = [TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllFirebird3Plus, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllSqlServer, TestProvName.AllYdb, TestProvName.AllAccessLibRed], ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "The LINQ expression 'e.RowNumber == 1' could not be converted to SQL.", Details = "Nested anonymous key is not flattened into the ROW_NUMBER partition; measured on SQLite, ClickHouse, DB2, Firebird 5, MySQL 8, Oracle 11, SQL Server 2022, YDB; measured on CI: Access LibRed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6245")]
		public void DistinctByNestedAnonymousKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Select(p => new { p.ParentID, Inner = new { p.Value1 } })
				.DistinctBy(x => x.Inner);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[ActiveIssue(6245, Configurations = [TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllFirebird3Plus, TestProvName.AllInformix, TestProvName.AllMySql8Plus, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllSqlServer, TestProvName.AllYdb, TestProvName.AllAccessLibRed], ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "The LINQ expression 'e.RowNumber == 1' could not be converted to SQL.", Details = "Grouped anonymous row key is not flattened into the ROW_NUMBER partition; measured on SQLite, ClickHouse, DB2, Firebird 5, MySQL 8, Oracle 11, SQL Server 2022, YDB; measured on CI: Access LibRed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6245")]
		public void DistinctByGroupedAnonymousRowKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.GroupBy(p => p.Value1)
				.Select(g => new { g.Key, Count = g.Count() })
				.OrderBy(x => x.Key)
				.DistinctBy(x => x);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllAccessLibRed, ErrorMessage = "do not supports Common Table Expressions")]
		[ActiveIssue(6284, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}3:31{0}4:41{0}6:61{0}7:77{1}but was", Details = "DistinctBy ranks by the correlated collection's OrderBy instead of the ordered CTE; measured on every local provider that runs it")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6284")]
		public void DistinctByOrderedCteWithCorrelatedOrderedCollection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Take(1000)
				.AsCte();

			var query =
				from p in cte
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.OrderBy(c => c.ChildID)
				select new
				{
					p.ParentID,
					p.Value1,
					c.ChildID,
				};

			// the CTE's descending order ranks first; LINQ to Objects keeps 7:77, 6:61, 4:41, 3:31
			query
				.DistinctBy(x => x.Value1)
				.ToList()
				.OrderBy(x => x.ParentID)
				.Select(x => x.ParentID + ":" + x.ChildID)
				.ShouldBe(["3:31", "4:41", "6:61", "7:77"]);
		}

		[Test]
		public void DistinctByAfterWhereKeepsFilterAndSingleTable([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			var query = table
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.OrderBy(c => c.Id)
				.DistinctBy(c => c.Country);

			AssertQuery(query);

			// The ROW_NUMBER rewrite re-enters the builder with a reference to the already-built source. Resolving
			// that reference used to peel every SubQueryContext wrapper off it, dropping the wrapper that carried the
			// preceding Where and leaving the OVER clause pointing at a query no longer in the tree. Pin both halves:
			// the filter still reaches the SQL, and the source is built once (a second build would leak an extra
			// table reference into the ROW_NUMBER subquery).
			var sql = query.ToSqlQuery().Sql;

			Assert.That(sql, Does.Contain("ROW_NUMBER"));
			Assert.That(sql, Does.Contain("LIKE"));
			Assert.That(sql.Split("NullableKeyData").Length - 1, Is.EqualTo(1));
		}

		// Each test below stacks a different wrapper shape between the source and DistinctBy. The ROW_NUMBER
		// rewrite re-enters the builder with a reference to the already-built sequence, so every wrapper in
		// that stack has to survive the re-entry — dropping one silently loses whatever it carried.
		//
		// Most of these reproduce the "Table not found" failure on pre-fix source. DistinctByAfterProjection and
		// DistinctByAfterJoin do not — those shapes leave no wrapper for the re-entry to peel — so treat them as
		// breadth rather than regression pins when bisecting this area.

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByAfterTwoFilters([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			var query = table
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.Where  (c => c.Id > 1)
				.OrderBy(c => c.Id)
				.DistinctBy(c => c.Country);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByAfterProjection([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			// SelectContext + an IsSelectWrapper SubQueryContext between the filter and DistinctBy.
			var query = table
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.Select (c => new { c.Id, c.Country, c.Region })
				.OrderBy(x => x.Id)
				.DistinctBy(x => x.Country);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByAfterAsSubQuery([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			var query = table
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.AsSubQuery()
				.OrderBy(c => c.Id)
				.DistinctBy(c => c.Country);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByAfterDistinct([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			var query = table
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.Select (c => new { c.Country, c.Region })
				.Distinct()
				.OrderBy(x => x.Region)
				.DistinctBy(x => x.Country);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByCompositeKeyAfterWhere([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			var query = table
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.OrderBy(c => c.Id)
				.DistinctBy(c => new { c.Country, c.Region });

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByAfterJoin([DataSources] string context)
		{
			using var db      = GetDataContext(context);
			using var table   = db.CreateLocalTable(NullableKeyData.Seed());
			using var related = db.CreateLocalTable(RelatedData.Seed());

			var query =
				(from c in table
				 join r in related on c.Id equals r.OwnerId
				 where c.CustomerId.StartsWith("DST")
				 orderby c.Id, r.Id
				 select new { c.Id, c.Country, r.Tag })
				.DistinctBy(x => x.Country);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByFilteredOnBothSides([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			// A filter before the rewrite (inside the ROW_NUMBER subquery) and one after it (outside).
			var query = table
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.OrderBy(c => c.Id)
				.DistinctBy(c => c.Country)
				.Where  (c => c.Id > 1);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void NestedDistinctByWithFilters([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			var query = table
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.OrderBy(c => c.Id)
				.DistinctBy(c => c.Country)
				.Where  (c => c.Id < 100)
				.OrderBy(c => c.CustomerId)
				.DistinctBy(c => c.Region);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByAfterWhereThenTake([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NullableKeyData.Seed());

			var query = table
				.Where  (c => c.CustomerId.StartsWith("DST"))
				.OrderBy(c => c.Id)
				.DistinctBy(c => c.Country)
				.OrderBy(c => c.Id)
				.Take(2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctBy([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			var query = table
				.OrderBy(t => t.Name)
				.ThenByDescending(t => t.Date)
				.DistinctBy(x => new { x.Id, x.Name });

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByOrderByNulls(
			[DataSources] string context,
			[Values(Sql.NullsPosition.First, Sql.NullsPosition.Last)] Sql.NullsPosition nulls,
			[Values] bool descending)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			// DistinctBy lowers the preceding OrderBy into ROW_NUMBER(); the NULLS position must reach the OVER
			// clause and select which row survives per group.
			var ordered = descending
				? table.OrderByDescending(t => t.Priority, nulls)
				: table.OrderBy          (t => t.Priority, nulls);

			var query = ordered
				.ThenBy(t => t.Id)
				.ThenBy(t => t.Date)
				.DistinctBy(x => x.Group);

			AssertQuery(query);
		}

		[Test]
		public void DistinctByEmulatedNullsOrderingHasNoRedundantOrderByKey([IncludeDataSources(TestProvName.AllSqlServer2012Plus)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			// NULLS LAST on an ascending key is not SQL Server's natural order, so the position has to be emulated.
			var query = table
				.OrderBy(t => t.Priority, Sql.NullsPosition.Last)
				.ThenBy (t => t.Id)
				.DistinctBy(x => x.Group);

			AssertQuery(query);

			var sql = query.ToSqlQuery().Sql;

			Assert.That(sql, Does.Contain("ROW_NUMBER"), sql);

			// Guard against a vacuous pass: the assertion below is only meaningful while the position is emulated.
			Assert.That(sql, Does.Contain("IIF("), sql);

			// On a provider that emulates NULLS ordering the position is lowered into a synthetic CASE/IIF key, which
			// the outer ORDER BY already carries inlined as its leading term. That key must not additionally be
			// projected out of the ROW_NUMBER subquery and re-appended as a trailing outer key: a trailing key equal
			// to a preceding one can never affect the ordering, so it is dead payload in the emitted SQL.
			var outerOrderBy = sql.Substring(sql.LastIndexOf("ORDER BY", StringComparison.Ordinal));

			Assert.That(outerOrderBy, Does.Not.Match(@"\[c\d+\]"), sql);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test]
		public void DistinctByDefaultNullsPosition([DataSources] string context)
		{
			// The preceding plain OrderBy is extracted for the ROW_NUMBER rewrite and bypasses OrderByBuilder,
			// so the configured default NULLS position must still be applied — same survivor per group as the
			// explicit Sql.NullsPosition.Last overload.
			using var db    = GetDataContext(context, o => o.UseDefaultNullsPosition(Sql.NullsPosition.Last));
			using var table = db.CreateLocalTable(TestData.Seed());

			var byDefault = table
				.OrderBy(t => t.Priority).ThenBy(t => t.Id)
				.DistinctBy(x => x.Group)
				.OrderBy(x => x.Group).Select(x => x.Id).ToList();

			var byExplicit = table
				.OrderBy(t => t.Priority, Sql.NullsPosition.Last).ThenBy(t => t.Id)
				.DistinctBy(x => x.Group)
				.OrderBy(x => x.Group).Select(x => x.Id).ToList();

			byDefault.ShouldBe(byExplicit);
		}

		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test]
		public void DistinctByNoOrder([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			var query = table
				.DistinctBy(x => new { x.Id, x.Name });

			AssertQuery(query);
		}

		[Test]
		[ThrowsCannotBeConverted]
		public void DistinctByWithComparerShouldFail([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			var comparer = EqualityComparer<int>.Default;

			_ = table
				.OrderBy(t => t.Name)
				.DistinctBy(x => x.Id, comparer)
				.ToList();
		}

		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test]
		public void DistinctByWithComparerOrderShouldFail([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			// A preceding OrderBy that carries a custom IComparer<T> has no SQL form, so it must not be
			// extracted as a plain ordering for the ROW_NUMBER rewrite (which would silently drop the comparer).
			var query = table
				.OrderBy(t => t.Name, StringComparer.Ordinal)
				.DistinctBy(x => x.Group);

			AssertQuery(query);
		}

		[Test]
		public void DistinctByEmitsDistinctOn([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			var query = table
				.OrderBy(t => t.Group)
				.ThenBy(t => t.Date)
				.DistinctBy(x => x.Group);

			AssertQuery(query);

			var sql = query.ToSqlQuery().Sql;
			Assert.That(sql, Does.Contain("DISTINCT ON"));
			Assert.That(sql, Does.Not.Contain("ROW_NUMBER"));
		}

		[Test]
		public void DistinctByCompositeKeyEmitsDistinctOn([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			var query = table
				.OrderBy(t => t.Name)
				.ThenByDescending(t => t.Date)
				.DistinctBy(x => new { x.Id, x.Name });

			AssertQuery(query);

			// Both composite-key columns must reach the ON list: a bare Does.Contain("DISTINCT ON") would still
			// pass if one key column were dropped (DISTINCT ON (Id) instead of DISTINCT ON (Id, Name)).
			Assert.That(query.ToSqlQuery().Sql, Does.Match(@"DISTINCT ON \([^)]*\bId\b[^)]*,[^)]*\bName\b[^)]*\)"));
		}

		[Test]
		public void DistinctByUsesRowNumberWhenDistinctOnUnsupported([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			var query = table
				.OrderBy(t => t.Group)
				.ThenBy(t => t.Date)
				.DistinctBy(x => x.Group);

			AssertQuery(query);

			var sql = query.ToSqlQuery().Sql;
			Assert.That(sql, Does.Not.Contain("DISTINCT ON"));
			Assert.That(sql, Does.Contain("ROW_NUMBER"));
		}

		[Test]
		public void DistinctByConstantKeyFallsBackToRowNumber([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			// A constant key collects to an empty ON list, which has no valid DISTINCT ON form — even on a
			// DISTINCT-ON-capable provider it must fall back to the ROW_NUMBER emulation, not emit DISTINCT ON ().
			var query = table
				.OrderBy(t => t.Group)
				.ThenBy(t => t.Date)
				.DistinctBy(x => 1);

			AssertQuery(query);

			var sql = query.ToSqlQuery().Sql;
			Assert.That(sql, Does.Not.Contain("DISTINCT ON"));
			Assert.That(sql, Does.Contain("ROW_NUMBER"));
			// The constant-key fall-through must reuse the single built sequence; a second build would leak an extra
			// table reference into the ROW_NUMBER subquery (FROM TestData e, TestData e_1 — a cartesian product).
			Assert.That(sql.Split("TestData").Length - 1, Is.EqualTo(1));
		}

		[Test]
		public void DistinctByThenTake([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			// DISTINCT ON followed by an outer ORDER BY + LIMIT: the inner ON ordering must survive.
			var query = table
				.OrderBy(t => t.Group)
				.ThenBy(t => t.Date)
				.DistinctBy(x => x.Group)
				.OrderBy(x => x.Group)
				.Take(2);

			AssertQuery(query);
			Assert.That(query.ToSqlQuery().Sql, Does.Contain("DISTINCT ON"));
		}

		[Test]
		public void DistinctByThenWhere([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			// A filter applied after DistinctBy must wrap the DISTINCT ON query as a subquery, not push into it.
			var query = table
				.OrderBy(t => t.Group)
				.ThenBy(t => t.Date)
				.DistinctBy(x => x.Group)
				.Where(x => x.Amount > 100m);

			AssertQuery(query);
			Assert.That(query.ToSqlQuery().Sql, Does.Contain("DISTINCT ON"));
		}

		[Test]
		public void DistinctByInSubQuery([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			// Forcing the DISTINCT ON result into a derived table must preserve its ORDER BY (the optimizer
			// must not strip a DISTINCT ON query's ordering when it becomes a subquery).
			var query = table
				.OrderBy(t => t.Group)
				.ThenBy(t => t.Date)
				.DistinctBy(x => x.Group)
				.AsSubQuery()
				.Where(x => x.Amount > 100m);

			AssertQuery(query);
			Assert.That(query.ToSqlQuery().Sql, Does.Contain("DISTINCT ON"));
		}

		[Test]
		public void NestedDistinctBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData.Seed());

			// Two stacked DistinctBy stages: the inner DISTINCT ON must remain a nested derived table.
			var query = table
				.OrderBy(t => t.Date)
				.DistinctBy(x => x.Group)
				.OrderBy(x => x.Id)
				.DistinctBy(x => x.Name);

			AssertQuery(query);
			// Both stages must survive as separate DISTINCT ON queries: a bare Does.Contain would pass even if the
			// optimizer collapsed the two nested DISTINCT ONs into one.
			Assert.That(query.ToSqlQuery().Sql.Split("DISTINCT ON").Length - 1, Is.EqualTo(2));
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterTake([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Take(3)
				.DistinctBy(p => p.Value1);

			AssertQuery(query);
		}

		// The wrap of a limited sequence and the SQL assertion belong to the DISTINCT ON lowering; Skip without Take in a
		// subquery is refused on SQLite.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterSkip([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Skip(2)
				.DistinctBy(p => p.Value1);

			AssertQuery(query);

			var sql = query.ToSqlQuery().Sql;

			sql.ShouldContain("DISTINCT ON");
			sql.ShouldNotContain("ROW_NUMBER");
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterTakeAndProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Take(7)
				.Select(p => new { p.ParentID, p.Value1 })
				.DistinctBy(x => x.Value1);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterTakeSubQueryAndProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Take(7)
				.AsSubQuery()
				.Select(p => new { p.ParentID, p.Value1 })
				.DistinctBy(x => x.Value1);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterTakeWithComputedOrdering([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.Value1 ?? 0)
				.ThenByDescending(p => p.ParentID)
				.Take(4)
				.DistinctBy(p => p.Value1);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterTakeKeepsNullsPosition([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.Value1, Sql.NullsPosition.First)
				.ThenBy(p => p.ParentID)
				.Take(7)
				.Select(p => new { p.ParentID, p.Value1 })
				.DistinctBy(x => x.ParentID % 2);

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByRequiresOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// ParentID is not a grouping key, so its ordering does not survive the grouping.
			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.GroupBy(p => p.Value1)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Count);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByKeepsKeyOrdering([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.ParentID % 3)
				.GroupBy(p => p.ParentID % 3)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByLeadingNonKeyOrderingRequiresOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// The groups are ordered by Value1 first, which has no SQL form above the grouping, so the key that follows
			// cannot order them either.
			var query = db.Parent
				.OrderBy(p => p.Value1)
				.ThenBy(p => p.ParentID % 3)
				.GroupBy(p => p.ParentID % 3)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Count);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByKeepsLeadingKeyOrdering([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.ParentID % 3)
				.ThenByDescending(p => p.Value1)
				.GroupBy(p => p.ParentID % 3)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByThenOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.GroupBy(p => p.ParentID % 3)
				.Select(g => new { g.Key })
				.OrderByDescending(x => x.Key)
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterJoinWithOrderedInner([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var joined =
				from p in db.Parent.OrderByDescending(p => p.ParentID)
				join c in db.Child.OrderBy(c => c.ChildID) on p.ParentID equals c.ParentID
				select new { p.ParentID, p.Value1, c.ChildID };

			var query = joined.DistinctBy(x => x.Value1);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterSelectManyWithOrderedCollection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var joined =
				from p in db.Parent.OrderByDescending(p => p.ParentID)
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.OrderBy(c => c.ChildID)
				select new { p.ParentID, p.Value1, c.ChildID };

			var query = joined.DistinctBy(x => x.Value1);

			AssertQuery(query);
		}

		// DuckDB: reported; PostgreSQL: reported as wrong, not checked by the reporter; SQLite: control.
		[ActiveIssue(5937, Configurations = [TestProvName.AllDuckDB, ProviderName.PostgreSQL93, ProviderName.PostgreSQL95], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}2:[22,21]; 3:[33,32,31]; 4:[42,41]{1}but was",
			Details = "The child collections lose their descending order. Measured on DuckDB, PostgreSQL 9.3 and 9.5; PostgreSQL 9.2 and 10 to 19 return the expected order.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5937")]
		public void DistinctByKeepsDescendingOrderOfEagerCollection([IncludeDataSources(true, ProviderName.DuckDB, TestProvName.AllPostgreSQL, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Kids =
						(
							from c in db.Child
								.Where(c => c.ParentID == p.ParentID)
								.OrderByDescending(c => c.ChildID)
							join g in db.GrandChild on (int?)c.ChildID equals g.ChildID
							select new { c.ChildID, g.GrandChildID }
						)
						.DistinctBy(x => x.ChildID)
						.ToList(),
				});

			var actual = query
				.ToList()
				.Select(p => $"{p.ParentID}:[{string.Join(",", p.Kids.Select(k => k.ChildID))}]");

			// Only the order of ChildID is checked: the GrandChildID kept for each ChildID is not determined.
			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Select(p =>
				{
					var ids =
						from c in Child
							.Where(c => c.ParentID == p.ParentID)
							.OrderByDescending(c => c.ChildID)
						join g in GrandChild on (int?)c.ChildID equals g.ChildID
						select c.ChildID;

					return $"{p.ParentID}:[{string.Join(",", ids.Distinct())}]";
				});

			string
				.Join("; ", actual)
				.ShouldBe(string.Join("; ", expected));
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterInnerJoinWithOrderedInner([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.InnerJoin(
					db.Child.OrderBy(c => c.ChildID),
					(p, c) => p.ParentID == c.ParentID,
					(p, c) => new { p.ParentID, p.Value1, c.ChildID })
				.DistinctBy(x => x.Value1);

			// AssertQuery cannot run the InnerJoin extension over the in-memory tables.
			var joined =
				from p in Parent.OrderByDescending(p => p.ParentID)
				join c in Child.OrderBy(c => c.ChildID) on p.ParentID equals c.ParentID
				select new { p.ParentID, p.Value1, c.ChildID };

			var expected = joined
				.DistinctBy(x => x.Value1)
				.ToList();

			query
				.ToList()
				.ShouldBe(expected, ignoreOrder: true);
		}

#if NET10_0_OR_GREATER
		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterRightJoinKeepsInnerOrderFirst([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// RightJoin enumerates the inner sequence, so the inner ordering ranks first.
			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.RightJoin(
					db.Child.OrderBy(c => c.ChildID),
					p => p.ParentID,
					c => c.ParentID,
					(p, c) => new { ParentID = (int?)p!.ParentID, Value1 = p!.Value1, c.ChildID })
				.DistinctBy(x => x.Value1);

			AssertQuery(query);
		}
#endif

		// The ordering is anchored inside the CTE body, which the DISTINCT ON query cannot reach; the ROW_NUMBER path fails
		// this shape with an SQL error (on master too).
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterCteRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.AsCte()
				.Where(p => p.ParentID > 0)
				.DistinctBy(p => p.Value1)
				.Select(p => p.ParentID);

			query.ToList();
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByThenTakeKeepsSourceOrder([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.DistinctBy(p => p.Value1)
				.Take(2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByKeepsSourceOrder([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.DistinctBy(p => p.Value1)
				.Select(p => p.ParentID);

			var expected = Parent
				.OrderByDescending(p => p.ParentID)
				.DistinctBy(p => p.Value1)
				.Select(p => p.ParentID)
				.ToList();

			// In order: AssertQuery ignores the order of the rows.
			query
				.ToList()
				.ShouldBe(expected);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByKeepsNullsFirstOrder([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.Value1, Sql.NullsPosition.First)
				.DistinctBy(p => p.ParentID % 2)
				.Select(p => p.Value1);

			// In order, AssertQuery ignores it: the even group keeps a null Value1, the odd one 1, and NULLS FIRST puts the
			// null first.
			query
				.ToList()
				.ShouldBe(new int?[] { null, 1 });
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByThenFirstKeepsSourceOrder([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Parent
				.OrderBy(p => p.ParentID)
				.DistinctBy(p => -p.ParentID)
				.First();

			db.Parent
				.OrderBy(p => p.ParentID)
				.DistinctBy(p => -p.ParentID)
				.First()
				.ShouldBe(expected);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterProjectionKeepsSourceOrder([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Select(p => new { p.Value1 })
				.DistinctBy(x => x.Value1)
				.Select(x => x.Value1);

			var expected = Parent
				.OrderByDescending(p => p.ParentID)
				.Select(p => new { p.Value1 })
				.DistinctBy(x => x.Value1)
				.Select(x => x.Value1)
				.ToList();

			// In order: AssertQuery ignores the order of the rows.
			query
				.ToList()
				.ShouldBe(expected);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterDistinctByKeepsOrdering([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.DistinctBy(p => p.Value1)
				.DistinctBy(p => p.ParentID % 2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterDistinctByOnLeadingKeyKeepsOrdering([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.ParentID % 3)
				.ThenByDescending(p => p.ParentID)
				.DistinctBy(p => p.ParentID % 3)
				.DistinctBy(p => p.ParentID % 2);

			AssertQuery(query);

			if (context.IsAnyOf(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB))
			{
				query
					.ToSqlQuery()
					.Sql
					.Split("DISTINCT ON")
					.Length
					.ShouldBe(3);
			}
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByOnLeadingKeyThenTake([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.ParentID % 3)
				.ThenByDescending(p => p.ParentID)
				.DistinctBy(p => p.ParentID % 3)
				.Take(2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByCompositeKeyPermutedAgainstOrderingKeepsOrder([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// Every key member is in the ordering, but in another order: DISTINCT ON orders by ParentID, Value1, so only the
			// ordered wrapper above it restores the Value1, ParentID order. AssertQuery ignores order, so it is compared here.
			var result = db.Parent
				.OrderBy(p => p.Value1, Sql.NullsPosition.First)
				.ThenBy(p => p.ParentID)
				.DistinctBy(p => new { p.ParentID, p.Value1 })
				.Select(p => p.ParentID)
				.ToList();

			result.ShouldBe(new[] { 2, 4, 1, 7, 3, 5, 6 });
		}

		// Inside Contains the ordering is ignored (IgnoreOrderBy), and the Take keeps a captured ordering below it; the rows are
		// compared here, while the SQL shape (no ordered wrapper above DISTINCT ON inside IN) is recorded by the baseline only.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterTakeInContains([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => db.Parent
					.OrderByDescending(c => c.ParentID)
					.Take(4)
					.DistinctBy(c => c.Value1)
					.Select(c => c.ParentID)
					.Contains(p.ParentID));

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByConditionOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.ParentID == 1 ? 0 : 1)
				.ThenByDescending(p => p.ParentID)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByComparisonOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID > 2)
				.ThenBy(p => p.ParentID)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByConditionOfNonKeyRequiresOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.Value1 == 1 ? 0 : 1)
				.ThenBy(p => p.ParentID)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByComparisonOfNonKeyRequiresOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.Value1 > 2)
				.ThenBy(p => p.ParentID)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByFunctionOfNonKeyRequiresOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => -p.Value1)
				.ThenBy(p => p.ParentID)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByFunctionOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => -p.ParentID)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByConcatOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// Descending, so a fallback to the key order (ascending) picks other rows.
			var query = db.Person
				.OrderByDescending(p => p.FirstName + "x")
				.GroupBy(p => p.FirstName)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Length);

			AssertQuery(query);
		}

		// An entry that is not kept cuts the ordering before the key tie-break, so the whole ordering is dropped and DistinctBy
		// throws.
		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByCompareToOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.OrderBy(p => p.FirstName.CompareTo("K"))
				.ThenByDescending(p => p.FirstName)
				.GroupBy(p => p.FirstName)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Length);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByStartsWithOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.OrderByDescending(p => p.FirstName.StartsWith("J"))
				.ThenByDescending(p => p.FirstName)
				.GroupBy(p => p.FirstName)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Length);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByLikeOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.OrderByDescending(p => Sql.Like(p.FirstName, "J%"))
				.ThenByDescending(p => p.FirstName)
				.GroupBy(p => p.FirstName)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Length);

			var expected = Person
				.OrderByDescending(p => p.FirstName.StartsWith("J"))
				.ThenByDescending(p => p.FirstName)
				.GroupBy(p => p.FirstName)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Length);

			query
				.ToList()
				.ShouldBe(expected.ToList(), ignoreOrder: true);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByDateDifferenceOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var baseDate = new DateTime(2000, 1, 1);

			var query = db.Types
				.OrderByDescending(t => t.DateTimeValue - baseDate)
				.ThenBy(t => t.DateTimeValue)
				.GroupBy(t => t.DateTimeValue)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Year > 0);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3, TestProvName.AllInformix])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByDateDifferencePartOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var baseDate = new DateTime(2000, 1, 1);

			var query = db.Types
				.OrderByDescending(t => (t.DateTimeValue - baseDate).TotalDays)
				.ThenBy(t => t.DateTimeValue)
				.GroupBy(t => t.DateTimeValue)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Year > 0);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSapHana, TestProvName.AllDB2], ErrorMessage = ErrorHelper.Error_Interval_Shift)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByDateShiftOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var baseDate = new DateTime(2000, 1, 1);

			var query = db.Types
				.OrderByDescending(t => t.DateTimeValue + (t.DateTimeValue - baseDate))
				.ThenBy(t => t.DateTimeValue)
				.GroupBy(t => t.DateTimeValue)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Year > 0);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByDateAddOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Types
				.OrderByDescending(t => t.DateTimeValue.AddDays(1))
				.GroupBy(t => t.DateTimeValue)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Year);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByDateShiftByParameterOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var days = 2;

			var query = db.Types
				.OrderByDescending(t => t.DateTimeValue.AddHours(-3 * days))
				.GroupBy(t => t.DateTimeValue)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Year);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByYearOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Types
				.OrderByDescending(t => t.DateTimeValue.Year)
				.ThenByDescending(t => t.DateTimeValue)
				.GroupBy(t => t.DateTimeValue)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Year);

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByConcatOfNonKeyRequiresOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.OrderByDescending(p => p.LastName + "x")
				.GroupBy(p => p.FirstName)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key.Length);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByCoalesceOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.Value1 ?? 0)
				.GroupBy(p => p.Value1)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => (x.Key ?? 0) % 2);

			AssertQuery(query);
		}

		// The ordering covers only Parity before a non-key entry, so it does not order the (Parity, Value1) groups.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByPartialKeyOrderingRequiresOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.ParentID % 2)
				.ThenByDescending(p => p.ParentID)
				.GroupBy(p => new { Parity = p.ParentID % 2, p.Value1 })
				.Select(g => new { g.Key.Parity, g.Key.Value1 })
				.DistinctBy(k => k.Parity);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByFullCompositeKeyPrefix([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.ParentID % 2)
				.ThenBy(p => p.Value1, Sql.NullsPosition.First)
				.ThenByDescending(p => p.ParentID)
				.GroupBy(p => new { Parity = p.ParentID % 2, p.Value1 })
				.Select(g => new { g.Key.Parity, g.Key.Value1 })
				.DistinctBy(k => k.Parity);

			AssertQuery(query);
		}

		// The ordering computed from the key is rebuilt as its own placeholder, which Distinct does not find in its projection.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByKeyDistinctOrderedByFunctionOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => -p.ParentID)
				.GroupBy(p => p.ParentID)
				.Select(g => g.Key)
				.Distinct()
				.Select(k => new { Key = k })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		// The outer-key skip belongs to the DISTINCT ON lowering's re-translation of the captured ordering.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByInSubQueryWithOuterOrderingKey([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			// The Select wraps the ordered query, so the DISTINCT ON query re-translates the captured ordering, whose leading
			// entry is constant per outer row.
			var query = db.Parent
				.Select(p => db.Child
					.Where(c => c.ParentID == p.ParentID)
					.OrderBy(c => p.ParentID)
					.ThenByDescending(c => c.ChildID)
					.Select(c => new { c.ParentID, c.ChildID })
					.DistinctBy(c => c.ParentID)
					.Select(c => c.ChildID)
					.FirstOrDefault());

			AssertQuery(query);

			// A rejected subquery falls back to eager loading, which returns the same rows.
			query
				.ToSqlQuery()
				.Sql
				.ShouldContain("DISTINCT ON");
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterJoinThenGroupByKeepsKeyOrdering([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var source =
				from p in db.Parent.OrderBy(p => p.ParentID)
				join c in db.Child on p.ParentID equals c.ParentID
				select new { p.ParentID, c.ChildID };

			var query = source
				.GroupBy(x => x.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterSecondGroupByOrderedByFunctionOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => -p.ParentID)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, C = g.Count() })
				.GroupBy(x => x.Key)
				.Select(g => new { g.Key, C = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		// CTE-capable providers covering both the DISTINCT ON and the ROW_NUMBER lowering.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterCteThenGroupByRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.AsCte()
				.Where(p => p.ParentID > 0)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			query.ToList();
		}

		// As DistinctByAfterCteThenGroupByRequiresOrderBy.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterCteOrderedByNonKeyThenGroupByRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.AsCte()
				.OrderBy(p => p.Value1)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, C = g.Count() })
				.DistinctBy(x => x.Key % 2);

			query.ToList();
		}

		// As DistinctByAfterCteThenGroupByRequiresOrderBy; the grouping runs inside a second CTE body, read by the Where.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByOverReadCteOfGroupedCteRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.AsCte()
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.AsCte()
				.Where(x => x.Key > 0)
				.DistinctBy(x => x.Key % 2);

			query.ToList();
		}

		// As DistinctByAfterCteThenGroupByRequiresOrderBy; the second grouping drops the joined ordering, which is not in a CTE.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterCteDropThenJoinedDropRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var grouped = db.Parent
				.OrderByDescending(p => p.ParentID)
				.AsCte()
				.Where(p => p.ParentID > 0)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() });

			var query =
				from g in grouped
				join c in db.Child.OrderBy(c => c.ChildID) on g.Key equals c.ParentID
				select new { g.Key, c.ChildID };

			var result = query
				.GroupBy(x => x.Key)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			result.ToList();
		}

		// As DistinctByAfterCteThenGroupByRequiresOrderBy; Any builds a subquery between the grouping and DistinctBy.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterCteDropAcrossAnyRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.AsCte()
				.Where(p => p.ParentID > 0)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.Where(x => db.Child.Any(c => c.ParentID == x.Key))
				.DistinctBy(x => x.Key % 2);

			query.ToList();
		}

		// As DistinctByAfterCteThenGroupByRequiresOrderBy; the ordering sits on a limited query below the body's top query.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterLimitedCteThenGroupByRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Take(100)
				.Where(p => p.ParentID > 0)
				.AsCte()
				.Where(p => p.ParentID > 0)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			query.ToList();
		}

		// As DistinctByAfterCteThenGroupByRequiresOrderBy, ordered by a function of the key inside the body.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterCteOrderedByFunctionOfKeyInBodyThenGroupByRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => -p.ParentID)
				.AsCte()
				.Where(p => p.ParentID > 0)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			query.ToList();
		}

		// As DistinctByAfterCteThenGroupByRequiresOrderBy, ordered by a non-key inside the body: ordering after AsCte() would
		// not help, see DistinctByAfterCteOrderedByNonKeyThenGroupByRequiresOrderBy.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterCteOrderedByNonKeyInBodyThenGroupByRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.Value1)
				.AsCte()
				.Where(p => p.ParentID > 0)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			query.ToList();
		}

		// As DistinctByAfterCteThenGroupByRequiresOrderBy; the later OrderBy replaces the dropped ordering and Distinct prunes it.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterCteDropThenOrderByThenDistinctRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.ParentID)
				.AsCte()
				.Where(p => p.ParentID > 0)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.OrderBy(x => x.Count)
				.Select(x => x.Key)
				.Distinct()
				.DistinctBy(k => k % 2);

			query.ToList();
		}

		// As DistinctByAfterCteThenGroupByRequiresOrderBy; the joined DistinctBy has no ordering of its own.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByJoinedToCteDropRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var grouped = db.Parent
				.OrderByDescending(p => p.ParentID)
				.AsCte()
				.Where(p => p.ParentID > 0)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() });

			var query = grouped
				.Join(
					db.Child.DistinctBy(c => c.ParentID),
					g => g.Key,
					c => c.ParentID,
					(g, c) => new { g.Key, c.ChildID });

			query.ToList();
		}

		// As DistinctByAfterCteThenGroupByRequiresOrderBy; an unordered CTE read in the join keeps the dropped ordering's cause.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterCteDropJoinedToUnorderedCteRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var grouped = db.Parent
				.OrderByDescending(p => p.ParentID)
				.AsCte()
				.Where(p => p.ParentID > 0)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() });

			var query =
				from g in grouped
				join c in db.Child.AsCte() on g.Key equals c.ParentID
				select new { g.Key, c.ChildID };

			var result = query
				.DistinctBy(x => x.Key % 2);

			result.ToList();
		}

		// As DistinctByAfterCteThenGroupByRequiresOrderBy; the body's own grouping drops an ordering written before it.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByOverCteOfGroupedSourceRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => p.Value1)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.AsCte()
				.Where(x => x.Key > 0)
				.DistinctBy(x => x.Key % 2);

			query.ToList();
		}

		// A CTE body is built on first use, while the outer ordering is current: its GroupBy must leave that ordering alone.
		// ShouldBe checks the row order, which AssertQuery does not; CTE-capable providers covering both the DISTINCT ON and the ROW_NUMBER lowering.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterJoinToGroupedCteKeepsOuterOrdering([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.AsCte();

			var query =
				from p in db.Parent.OrderByDescending(p => p.ParentID)
				join c in cte on p.ParentID equals c.Key
				select new { p.ParentID, p.Value1, c.Count };

			var counts = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.ToList();

			var joined =
				from p in Parent.OrderByDescending(p => p.ParentID)
				join c in counts on p.ParentID equals c.Key
				select new { p.ParentID, p.Value1, c.Count };

			var expected = joined
				.DistinctBy(x => x.Value1)
				.ToList();

			query
				.DistinctBy(x => x.Value1)
				.ToList()
				.ShouldBe(expected);
		}

		// As DistinctByAfterJoinToGroupedCteKeepsOuterOrdering; the body's own OrderBy must not replace the outer ordering.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterJoinToOrderedCteKeepsOuterOrdering([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Child
				.OrderBy(c => c.ChildID)
				.Take(1000)
				.AsCte();

			var query =
				from p in db.Parent.OrderByDescending(p => p.ParentID)
				join c in cte on p.ParentID equals c.ParentID
				select new { p.ParentID, p.Value1 };

			var joined =
				from p in Parent.OrderByDescending(p => p.ParentID)
				join c in Child on p.ParentID equals c.ParentID
				select new { p.ParentID, p.Value1 };

			var expected = joined
				.DistinctBy(x => x.Value1)
				.ToList();

			query
				.DistinctBy(x => x.Value1)
				.ToList()
				.ShouldBe(expected);
		}

		// As DistinctByAfterJoinToGroupedCteKeepsOuterOrdering, with an ordering inside the grouped body.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterJoinToOrderedGroupedCteKeepsOuterOrdering([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Child
				.OrderBy(c => c.ParentID)
				.GroupBy(c => c.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.AsCte();

			var query =
				from p in db.Parent.OrderByDescending(p => p.ParentID)
				join c in cte on p.ParentID equals c.Key
				select new { p.ParentID, p.Value1, c.Count };

			var counts = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.ToList();

			var joined =
				from p in Parent.OrderByDescending(p => p.ParentID)
				join c in counts on p.ParentID equals c.Key
				select new { p.ParentID, p.Value1, c.Count };

			var expected = joined
				.DistinctBy(x => x.Value1)
				.ToList();

			query
				.DistinctBy(x => x.Value1)
				.ToList()
				.ShouldBe(expected);
		}

		// As DistinctByAfterJoinToGroupedCteKeepsOuterOrdering; the body's Distinct must not prune the outer ordering.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterJoinToDistinctCteKeepsOuterOrdering([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Child
				.Select(c => new { c.ParentID })
				.Distinct()
				.AsCte();

			var query =
				from p in db.Parent.OrderByDescending(p => p.ParentID)
				join c in cte on p.ParentID equals c.ParentID
				select new { p.ParentID, p.Value1 };

			var parentIds = Child
				.Select(c => new { c.ParentID })
				.Distinct()
				.ToList();

			var joined =
				from p in Parent.OrderByDescending(p => p.ParentID)
				join c in parentIds on p.ParentID equals c.ParentID
				select new { p.ParentID, p.Value1 };

			var expected = joined
				.DistinctBy(x => x.Value1)
				.ToList();

			query
				.DistinctBy(x => x.Value1)
				.ToList()
				.ShouldBe(expected);
		}

		// The body's ordering leads here and cannot be lifted out of the CTE, so a joined side's ordering must not stand in for
		// it. The ROW_NUMBER path fails this shape with an SQL error, on master too.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByOverOrderedCteJoinedToOrderedSourceRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Take(1000)
				.AsCte();

			var query =
				from p in cte
				join c in db.Child.OrderBy(c => c.ChildID) on p.ParentID equals c.ParentID
				select new { p.ParentID, p.Value1, c.ChildID };

			query
				.DistinctBy(x => x.Value1)
				.ToList();
		}

		// As DistinctByOverOrderedCteJoinedToOrderedSourceRequiresOrderBy, read first inside the collection's own build.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByOverOrderedCteWithOrderedCollectionRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Take(1000)
				.AsCte();

			var query =
				from p in cte
				from c in db.Child
					.OrderBy(c => c.ChildID)
					.Where(c => c.ParentID == p.ParentID)
				select new { p.ParentID, p.Value1, c.ChildID };

			query
				.DistinctBy(x => x.Value1)
				.ToList();
		}

		// The body is built after the ordered side was joined and must not prune that side's ordering, the only one there is.
		// ShouldBe checks the row order, which AssertQuery does not; CTE-capable providers covering both the DISTINCT ON and the ROW_NUMBER lowering.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByOverGroupedCteJoinedToOrderedSourceKeepsItsOrdering([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.AsCte();

			var query =
				from c in cte
				join p in db.Parent.OrderByDescending(p => p.ParentID) on c.Key equals p.ParentID
				select new { p.ParentID, p.Value1, c.Count };

			var counts = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.ToList();

			var joined =
				from p in Parent.OrderByDescending(p => p.ParentID)
				join c in counts on p.ParentID equals c.Key
				select new { p.ParentID, p.Value1, c.Count };

			var expected = joined
				.DistinctBy(x => x.Value1)
				.ToList();

			query
				.DistinctBy(x => x.Value1)
				.ToList()
				.ShouldBe(expected);
		}

		// As DistinctByOverGroupedCteJoinedToOrderedSourceKeepsItsOrdering, read first inside the collection's own build.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByOverGroupedCteWithOrderedCollectionKeepsItsOrdering([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.AsCte();

			var query =
				from c in cte
				from p in db.Parent
					.OrderByDescending(p => p.ParentID)
					.Where(p => p.ParentID == c.Key)
				select new { p.ParentID, p.Value1, c.Count };

			var counts = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.ToList();

			var joined =
				from p in Parent.OrderByDescending(p => p.ParentID)
				join c in counts on p.ParentID equals c.Key
				select new { p.ParentID, p.Value1, c.Count };

			var expected = joined
				.DistinctBy(x => x.Value1)
				.ToList();

			query
				.DistinctBy(x => x.Value1)
				.ToList()
				.ShouldBe(expected);
		}

		// The joined CTE's ordering is the only one: published, it is reported. Discarded, a correlated subquery would fall back
		// to client-side evaluation with an arbitrary row. The ROW_NUMBER path fails this shape with an SQL error, on master too.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByInProjectionOverSourceJoinedToOrderedCteRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Parent
				.OrderByDescending(p => p.ParentID)
				.Take(1000)
				.AsCte();

			var query = db.Parent
				.Select(p => db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Join(cte, c => c.ParentID, q => q.ParentID, (c, q) => new { c.ChildID, q.ParentID })
					.DistinctBy(x => x.ChildID % 2)
					.Select(x => x.ParentID)
					.FirstOrDefault());

			query.ToList();
		}

		// A is not a grouping key: a union column takes its value from every leg, so it does not match the key B.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterUnionThenGroupByRequiresOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => new { A = p.ParentID, B = p.ParentID })
				.Union(db.Child.Select(c => new { A = c.ChildID, B = c.ParentID }))
				.OrderBy(x => x.A)
				.GroupBy(x => x.B)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterRollupOrderedByFunctionOfKeyRequiresOrderBy([IncludeDataSources(
			TestProvName.AllSqlServer2008Plus,
			TestProvName.AllPostgreSQL95Plus,
			TestProvName.AllOracle,
			TestProvName.AllSapHana,
			TestProvName.AllMySql,
			TestProvName.AllClickHouse,
			TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderBy(p => -p.ParentID)
				.GroupBy(p => Sql.GroupBy.Rollup(new { p.ParentID }))
				.Select(g => new { g.Key.ParentID, C = g.Count() })
				.DistinctBy(x => x.ParentID % 2);

			query.ToList();
		}

		// Value1 repeats, so the row DISTINCT ON keeps per key reaches the Contains result.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByOrderingInCte)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterCteInContainsRequiresOrderBy([IncludeDataSources(TestProvName.AllPostgreSQL, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => db.Parent
					.OrderByDescending(c => c.ParentID)
					.AsCte()
					.Where(c => c.ParentID > 0)
					.DistinctBy(c => c.Value1)
					.Select(c => c.ParentID)
					.Contains(p.ParentID));

			query.ToList();
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOrderedByProjectedFunctionOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => new { N = -p.ParentID, p.ParentID })
				.OrderBy(x => x.N)
				.GroupBy(x => x.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllMariaDB, TestProvName.AllOracle11, TestProvName.AllYdb, TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByInSubQueryAfterGroupByWithOuterOrderingKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => db.Child
					.Where(c => c.ParentID == p.ParentID)
					.OrderBy(c => p.ParentID)
					.ThenBy(c => c.ChildID)
					.GroupBy(c => c.ChildID)
					.Select(g => g.Key)
					.DistinctBy(k => k % 2)
					.Sum());

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllMariaDB, TestProvName.AllOracle11, TestProvName.AllYdb, TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[ActiveIssue(6234, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Each GROUP BY expression must contain at least one column that is not an outer reference")]
		[ActiveIssue(6234, Configuration = TestProvName.AllFirebird3Plus, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException", ErrorMessage = "Cannot use an aggregate or window function in a GROUP BY clause")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByInSubQueryAfterGroupByOuterAndInnerKeyOrderedByFunctionOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => db.Child
					.Where(c => c.ParentID == p.ParentID)
					.OrderBy(c => -c.ChildID)
					.GroupBy(c => new { p.ParentID, c.ChildID })
					.Select(g => g.Key.ChildID)
					.DistinctBy(k => k % 2)
					.Sum());

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByInCorrelatedAggregateAfterGroupByRequiresOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// Neither ordering survives the GroupBy (the outer one is constant per row, the tie-break is not a key), so the
			// groups have no order; the subquery must not fall back to the client-side aggregate.
			var query = db.Parent
				.Select(p => db.Child
					.OrderBy(c => -p.ParentID)
					.ThenByDescending(c => c.ChildID)
					.GroupBy(c => c.ChildID % 3)
					.Select(g => new { g.Key })
					.DistinctBy(x => x.Key > 0)
					.Count());

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByInCorrelatedSubQueryAfterGroupByRequiresOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// As DistinctByInCorrelatedAggregateAfterGroupByRequiresOrderBy; eager loading would pick an arbitrary group.
			var query = db.Parent
				.Select(p => db.Child
					.OrderBy(c => -p.ParentID)
					.ThenByDescending(c => c.ChildID)
					.GroupBy(c => c.ChildID % 3)
					.Select(g => new { g.Key })
					.DistinctBy(x => x.Key > 0)
					.Select(x => x.Key)
					.FirstOrDefault());

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByWithoutOrderingInCorrelatedSubQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// Every child of a parent has the same ParentID, so any surviving row gives the expected key.
			var query = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Key = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.DistinctBy(c => c.ParentID)
						.Select(c => (int?)c.ParentID)
						.FirstOrDefault(),
				});

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByWithoutOrderingInEagerLoadedCollection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					ChildIDs = p.Children
						.DistinctBy(c => c.ChildID)
						.Select(c => c.ChildID)
						.ToList(),
				})
				.ToList()
				.Select(r => new { r.ParentID, ChildIDs = string.Join(",", r.ChildIDs.OrderBy(id => id)) })
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.Select(p => new { p.ParentID, ChildIDs = string.Join(",", p.Children.Select(c => c.ChildID).OrderBy(id => id)) })
				.OrderBy(r => r.ParentID)
				.ToList();

			result.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public async Task DistinctByWithoutOrderingInEagerLoadedCollectionAsync([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var loaded = await db.Parent
				.Select(p => new
				{
					p.ParentID,
					ChildIDs = p.Children
						.DistinctBy(c => c.ChildID)
						.Select(c => c.ChildID)
						.ToList(),
				})
				.ToListAsync();

			var result = loaded
				.Select(r => new { r.ParentID, ChildIDs = string.Join(",", r.ChildIDs.OrderBy(id => id)) })
				.OrderBy(r => r.ParentID)
				.ToList();

			var expected = Parent
				.Select(p => new { p.ParentID, ChildIDs = string.Join(",", p.Children.Select(c => c.ChildID).OrderBy(id => id)) })
				.OrderBy(r => r.ParentID)
				.ToList();

			result.ShouldBe(expected);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByOnAggregateAfterGroupByOrderedByFunctionOfKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.Value1 ?? 0)
				.GroupBy(p => p.Value1)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Count);

			AssertQuery(query);
		}

		// The ordering a DistinctBy re-applies is what the GroupBy above it keeps.
		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByOverDistinctBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.OrderByDescending(p => p.Value1 ?? 0)
				.ThenByDescending(p => p.ParentID)
				.DistinctBy(p => p.Value1 ?? 0)
				.GroupBy(p => p.Value1 ?? 0)
				.Select(g => new { g.Key, Max = g.Max(p => p.ParentID) })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByOnAggregateOrderedByAggregateAfterGroupBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.GroupBy(p => p.Value1)
				.Select(g => new { g.Key, Count = g.Count() })
				.OrderByDescending(x => x.Count)
				.ThenByDescending(x => x.Key ?? 0)
				.DistinctBy(x => x.Count);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByOverOrderedScalarSequence([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => p.ParentID)
				.OrderByDescending(id => id)
				.DistinctBy(id => id % 2);

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[ActiveIssue(6260, Configurations = [TestProvName.AllPostgreSQL, TestProvName.AllDuckDB], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}{ ParentID = 2, ChildID = 22 }, { ParentID = 2, ChildID = 21 }{1}but was")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByKeepsEarlierOrderingAsTieBreaker([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Child
				.OrderByDescending(c => c.ChildID)
				.Select(c => new { c.ParentID, c.ChildID })
				.OrderBy(c => c.ParentID)
				.DistinctBy(c => c.ChildID)
				.ToList();

			var expected = Child
				.OrderByDescending(c => c.ChildID)
				.Select(c => new { c.ParentID, c.ChildID })
				.OrderBy(c => c.ParentID)
				.DistinctBy(c => c.ChildID)
				.ToList();

			result.ShouldBe(expected);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[ActiveIssue(6260, Configurations = [TestProvName.AllPostgreSQL, TestProvName.AllDuckDB], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}{ Key = 7, Count = 1 }, { Key = 6, Count = 1 }{1}but was")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6192")]
		public void DistinctByAfterGroupByKeepsPreGroupOrderingAsTieBreaker([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Parent
				.OrderByDescending(p => p.ParentID)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.OrderBy(x => x.Count)
				.DistinctBy(x => x.Key)
				.ToList();

			var expected = Parent
				.OrderByDescending(p => p.ParentID)
				.GroupBy(p => p.ParentID)
				.Select(g => new { g.Key, Count = g.Count() })
				.OrderBy(x => x.Count)
				.DistinctBy(x => x.Key)
				.ToList();

			result.ShouldBe(expected);
		}

		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[ActiveIssue(6223, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "could not be converted to SQL.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6223")]
		public void DistinctByAfterLeftJoinThenGroupByInnerKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var source =
				from p in db.Parent
				join c in db.Child.OrderBy(c => c.ChildID) on p.ParentID equals c.ParentID into g
				from c in g.DefaultIfEmpty()
				select new { p.ParentID, ChildID = c == null ? (int?)null : c.ChildID };

			var query = source
				.GroupBy(x => x.ChildID)
				.Select(g => new { g.Key, Count = g.Count() })
				.DistinctBy(x => x.Key % 2);

			AssertQuery(query);
		}

		// Unpivot over several columns is a UNION ALL, which has no order of its own, as for Concat.
		[ThrowsForProvider(typeof(LinqToDBException), ErrorMessage = ErrorHelper.Error_DistinctByRequiresOrderBy)]
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6197")]
		public void DistinctByAfterUnpivotOfOrderedSourceRequiresOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.OrderByDescending(c => c.ChildID)
				.Unpivot((row, name, value) => new { row.ChildID, Name = name, Value = value }, c => c.ParentID, c => c.ChildID)
				.DistinctBy(x => x.Name);

			query.ToList();
		}

		// AssertQuery cannot run Unpivot.
		[ThrowsCannotBeConverted([TestProvName.AllNativeAccess, ProviderName.SqlCe, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllFirebirdLess3])]
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6197")]
		public void DistinctByAfterSingleColumnUnpivotKeepsSourceOrder([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Child
				.OrderByDescending(c => c.ChildID)
				.Unpivot((row, name, value) => new { row.ChildID, Value = value }, c => c.ParentID)
				.DistinctBy(x => x.Value)
				.ToList();

			var expected = Child
				.OrderByDescending(c => c.ChildID)
				.Select(c => new { c.ChildID, Value = c.ParentID })
				.DistinctBy(x => x.Value)
				.ToList();

			result.ShouldBe(expected);
		}
	}
}

#endif
