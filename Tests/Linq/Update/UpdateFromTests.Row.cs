using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	public partial class UpdateFromTests
	{
		[Table]
		sealed class UpdateSubquerySourceTable
		{
			[PrimaryKey] public int Id { get; set; }
			[Column] public string? FirstName { get; set; }
			[Column] public string? LastName { get; set; }
		}

		[Test]
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		public void UpdateFromSubqueryRowCorrelatedValues([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);

			using var _ = new DeletePerson(db);

			using var sourceTable = db.CreateLocalTable(
			[
				new UpdateSubquerySourceTable { Id = 1, FirstName = "FirstTooth", LastName = "FirstFairy" },
				new UpdateSubquerySourceTable { Id = 2, FirstName = "SecondTooth", LastName = "SecondFairy" },
				new UpdateSubquerySourceTable { Id = 3, FirstName = "ThirdTooth", LastName = "ThirdFairy" }
			]);

			var affectedCount = sourceTable
				.Where(x => x.Id == 1)
				.Set(
					x => Sql.Row(x.FirstName, x.LastName),
					x => (
						from s in db.SelectQuery(() => 1)
						from canChange in sourceTable.Where(t => t.Id == x.Id + 1).DefaultIfEmpty()
						select Sql.Row(
							canChange != null ? canChange.FirstName! : x.FirstName,
							canChange != null ? canChange.LastName!  : x.LastName
						)
					).Single()
				)
				.Update();

			affectedCount.ShouldBe(1);

			var records = sourceTable.OrderBy(x => x.Id).ToList();

			records[0].FirstName.ShouldBe("SecondTooth");
			records[0].LastName.ShouldBe("SecondFairy");

			records[1].FirstName.ShouldBe("SecondTooth");
			records[1].LastName.ShouldBe("SecondFairy");

			records[2].FirstName.ShouldBe("ThirdTooth");
			records[2].LastName.ShouldBe("ThirdFairy");
		}

		[ActiveIssue(6241, Configurations = [TestProvName.AllOracle11], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}\"ThirdTooth\"{1}but was")]
		[Test]
		public void UpdateFromSubqueryRowCorrelatedValuesKeepsUnmatched([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);

			using var sourceTable = db.CreateLocalTable(
			[
				new UpdateSubquerySourceTable { Id = 1, FirstName = "FirstTooth",  LastName = "FirstFairy"  },
				new UpdateSubquerySourceTable { Id = 2, FirstName = "SecondTooth", LastName = "SecondFairy" },
				new UpdateSubquerySourceTable { Id = 3, FirstName = "ThirdTooth",  LastName = "ThirdFairy"  }
			]);

			var affectedCount = sourceTable
				.Where(x => x.Id == 3)
				.Set(
					x => Sql.Row(x.FirstName, x.LastName),
					x => (
						from s in db.SelectQuery(() => 1)
						from canChange in sourceTable
							.Where(t => t.Id == x.Id + 1)
							.DefaultIfEmpty()
						select Sql.Row(
							canChange != null ? canChange.FirstName! : x.FirstName,
							canChange != null ? canChange.LastName!  : x.LastName
						)
					)
					.Single()
				)
				.Update();

			affectedCount.ShouldBe(1);

			var records = sourceTable
				.OrderBy(x => x.Id)
				.ToList();

			records[2].FirstName.ShouldBe("ThirdTooth");
			records[2].LastName.ShouldBe("ThirdFairy");
		}

		[Test]
		public void UpdateFromSubqueryRowMixedIndependentAndDependent([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);

			using var sourceTable = db.CreateLocalTable(
			[
				new UpdateSubquerySourceTable { Id = 1, FirstName = "FirstTooth",  LastName  = "FirstFairy"  },
				new UpdateSubquerySourceTable { Id = 2, FirstName = "SecondTooth", LastName  = "SecondFairy" },
				new UpdateSubquerySourceTable { Id = 3, FirstName = "ThirdTooth",  LastName  = "ThirdFairy"  }
			]);

			// (FirstName, LastName) = ("literal", (subquery on next row).LastName)
			// FirstName side is independent of other tables; LastName side depends on a
			// correlated subquery. Exercises the independent/dependent split in
			// ProcessUpdateItemsWithRows — earlier code emitted (col, col) = (col, col)
			// for the independent slot, dropping the literal value.
			var affectedCount = sourceTable
				.Where(x => x.Id == 1)
				.Set(
					x => Sql.Row(x.FirstName, x.LastName),
					x => Sql.Row(
						(string?)"literalFirst",
						sourceTable.Where(t => t.Id == x.Id + 1).Select(t => t.LastName).First()))
				.Update();

			affectedCount.ShouldBe(1);

			var records = sourceTable.OrderBy(x => x.Id).ToList();

			records[0].FirstName.ShouldBe("literalFirst");
			records[0].LastName .ShouldBe("SecondFairy");

			records[1].FirstName.ShouldBe("SecondTooth");
			records[1].LastName .ShouldBe("SecondFairy");

			records[2].FirstName.ShouldBe("ThirdTooth");
			records[2].LastName .ShouldBe("ThirdFairy");
		}

		[Test]
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		public void UpdateFromSubqueryRowSingle([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<NewEntities>();
			using var table2 = db.CreateLocalTable<UpdatedEntities>();
			using var table3 = db.CreateLocalTable<UpdateRelation>();

			table1
				.Where(u1 => u1.id == 7)
				.Set(
					u1 => Sql.Row(u1.Value1, u1.Value2),
					u1 => (
						from c in db.SelectQuery(() => u1.Value3 + 10)
						from n2 in table2.LeftJoin(n2 => n2.id == c)
						from n3 in table3.LeftJoin(n3 => n2.RelationId == n3.id)
						where n3.RelatedValue3 < 1000
						select Sql.Row(n2.Value1, n3.RelatedValue2))
						.Single()
				)
				.Update();

			AssertRowUpdateOptimized(context);
		}

		[Test]
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		public void UpdateFromSubqueryRowSingleOrDefault([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<NewEntities>();
			using var table2 = db.CreateLocalTable<UpdatedEntities>();
			using var table3 = db.CreateLocalTable<UpdateRelation>();

			table1
				.Where(u1 => u1.id == 7)
				.Set(
					u1 => Sql.Row(u1.Value1, u1.Value2),
					u1 => (
						from c in db.SelectQuery(() => u1.Value3 + 10)
						from n2 in table2.LeftJoin(n2 => n2.id == c)
						from n3 in table3.LeftJoin(n3 => n2.RelationId == n3.id)
						where n3.RelatedValue3 < 1000
						select Sql.Row(n2.Value1, n3.RelatedValue2))
						.SingleOrDefault()
				)
				.Update();

			AssertRowUpdateOptimized(context);
		}

		[Test]
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		public void UpdateFromSubqueryRowFirst([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<NewEntities>();
			using var table2 = db.CreateLocalTable<UpdatedEntities>();
			using var table3 = db.CreateLocalTable<UpdateRelation>();

			table1
				.Where(u1 => u1.id == 7)
				.Set(
					u1 => Sql.Row(u1.Value1, u1.Value2),
					u1 => (
						from c in db.SelectQuery(() => u1.Value3 + 10)
						from n2 in table2.LeftJoin(n2 => n2.id == c)
						from n3 in table3.LeftJoin(n3 => n2.RelationId == n3.id)
						where n3.RelatedValue3 < 1000
						select Sql.Row(n2.Value1, n3.RelatedValue2))
						.First()
				)
				.Update();

			AssertRowUpdateOptimized(context);
		}

		[Test]
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		public void UpdateFromScalarSettersSharingSubquery([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<NewEntities>();
			using var table2 = db.CreateLocalTable<UpdatedEntities>();
			using var table3 = db.CreateLocalTable<UpdateRelation>();

			var query =
				from u1 in table1
				let row = (from c in db.SelectQuery(() => u1.Value3 + 10)
						from n2 in table2.LeftJoin(n2 => n2.id         == c)
						from n3 in table3.LeftJoin(n3 => n2.RelationId == n3.id)
						where n3.RelatedValue3 < 1000
						select new { A = n2.Value1, B = n3.RelatedValue2 })
					.Single()
				where u1.id == 7
				select new { Data = u1, row };

			query
				.Set(x => x.Data.Value1, x => x.row.A)
				.Set(x => x.Data.Value2, x => x.row.B)
				.Update();

			AssertRowUpdateOptimized(context);
		}

		[Test]
		public void UpdateFromScalarSettersTwoSharedSubqueries([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<UpdatedEntities>();
			using var table2 = db.CreateLocalTable<UpdateRelation>();

			var query =
				from u in table1
				let row1 = (from r in table2 where r.id == u.RelationId select new { A = r.RelatedValue1, B = r.RelatedValue2 }).Single()
				let row2 = (from r in table2 where r.id == u.RelationId select new { A = r.RelatedValue3, B = (int?)r.id    }).Single()
				where u.id == 1
				select new { Data = u, row1, row2 };

			query
				.Set(x => x.Data.Value1,     x => x.row1.A)
				.Set(x => x.Data.Value2,     x => x.row1.B)
				.Set(x => x.Data.Value3,     x => x.row2.A)
				.Set(x => x.Data.RelationId, x => x.row2.B)
				.Update();

			LastQuery!.ShouldNotContain("EXISTS");
		}

		[Test]
		public void UpdateFromScalarSettersSharedSubqueryAndPlainScalar([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<UpdatedEntities>();
			using var table2 = db.CreateLocalTable<UpdateRelation>();

			var query =
				from u in table1
				let row = (from r in table2 where r.id == u.RelationId select new { A = r.RelatedValue1, B = r.RelatedValue2 }).Single()
				where u.id == 1
				select new { Data = u, row };

			query
				.Set(x => x.Data.Value1, x => x.row.A)
				.Set(x => x.Data.Value2, x => x.row.B)
				.Set(x => x.Data.Value3, 42)
				.Update();

			LastQuery!.ShouldNotContain("EXISTS");
			LastQuery!.ShouldContain("Value3", AtLeast.Once());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5413")]
		public void UpdateFromSubqueryRowShouldRemainSimple1([IncludeDataSources(TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<NewEntities>();
			using var table2 = db.CreateLocalTable<UpdatedEntities>();
			using var table3 = db.CreateLocalTable<UpdateRelation>();

			table1
				.Where(u1 => u1.id == 7)
				.Set(
					u1 => Sql.Row(u1.Value1, u1.Value2),
					u1 => (
						from c in db.SelectQuery(() => 1)
						from n2 in table2.Where(n2 => n2.id == u1.id).DefaultIfEmpty().Take(1)
						from n3 in table3.Where(n3 => Sql.ToNullable(n2.id) != null && u1.Value1 == n3.id && n3.RelatedValue3 == n2.Value3).DefaultIfEmpty().Take(1)
						select Sql.Row(n3.RelatedValue1, n3.RelatedValue2 + n2.Value2))
						.Single()
				)
				.Update();

			LastQuery!.ShouldNotContain("EXISTS");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5413")]
		public void UpdateFromSubqueryRowShouldRemainSimple2([IncludeDataSources(TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<NewEntities>();
			using var table2 = db.CreateLocalTable<UpdatedEntities>();
			using var table3 = db.CreateLocalTable<UpdateRelation>();

			// Optimizer transformation is sensitive to exact patterns,
			// this is another test case for the same issues as previous test.

			table1
				.Set(
					u1 => Sql.Row(u1.Value1, u1.Value2),
					u1 => (
						from n2 in table2
						// Note: it's important that the join condition is not based on PK, it changes optimizer behavior
						from n3 in table3.LeftJoin(n3 => n3.RelatedValue1 == n2.RelationId)
						where n2.id == u1.id
						select Sql.Row(n2.Value1, n3.RelatedValue2))
						.Single()
				)
				.Update();

			LastQuery!.ShouldNotContain("EXISTS");
		}

		[Table]
		sealed class RowUpdateDiagnostic
		{
			[PrimaryKey] public int     Id           { get; set; }
			[Column    ] public int     Status       { get; set; }
			[Column    ] public string? ErrorMessage { get; set; }
			[Column    ] public int?    Field1       { get; set; }
			[Column    ] public int?    Field2       { get; set; }
		}

		[Table]
		sealed class RowUpdateCheck
		{
			[PrimaryKey] public int  Id     { get; set; }
			[Column    ] public int? Field1 { get; set; }
			[Column    ] public int? Field2 { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6326")]
		public void UpdateSetRowFromSelectQueryAsSubQueryDefaultIfEmptyCorrelated([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			using var diagnostics = db.CreateLocalTable(
			[
				new RowUpdateDiagnostic { Id = 1, Status = 0, Field1 = 1, Field2 = 2 },
				new RowUpdateDiagnostic { Id = 2, Status = 0, Field1 = 1, Field2 = 3 },
				new RowUpdateDiagnostic { Id = 3, Status = 5, Field1 = 1, Field2 = 3 },
			]);

			using var checks = db.CreateLocalTable(
			[
				new RowUpdateCheck { Id = 1, Field1 = 1, Field2 = 2 },
			]);

			var affected = diagnostics
				.Where(d => d.Status == 0)
				.Set(
					d => Sql.Row(d.Status, d.ErrorMessage),
					d => (
						from c in checks
						from error in db
							.SelectQuery(() => c.Field1.IsDistinctFrom(d.Field1) || c.Field2.IsDistinctFrom(d.Field2) ? "bad" : null)
							.AsSubQuery()
							.DefaultIfEmpty()
						select Sql.Row(error != null ? 1 : 2, (string?)error)
					)
					.Single()
				)
				.Update();

			affected.ShouldBe(2);

			var records = diagnostics
				.OrderBy(d => d.Id)
				.ToList();

			// row 1 matches the check (no difference), row 2 differs, row 3 is outside the filter
			records[0].Status.ShouldBe(2);
			records[0].ErrorMessage.ShouldBeNull();

			records[1].Status.ShouldBe(1);
			records[1].ErrorMessage.ShouldBe("bad");

			records[2].Status.ShouldBe(5);
			records[2].ErrorMessage.ShouldBeNull();
		}

		[Table]
		sealed class RowUpdateBooking
		{
			[PrimaryKey] public int     Id     { get; set; }
			[Column    ] public string? Name   { get; set; }
			[Column    ] public string? Venue  { get; set; }
			[Column    ] public int     ShowId { get; set; }
		}

		[Table]
		sealed class RowUpdateShow
		{
			[Column] public string? Name { get; set; }
		}

		[Table]
		sealed class RowUpdateEvent
		{
			[PrimaryKey] public int Id { get; set; }
		}

		[ActiveIssue(6337, Configuration = TestProvName.AllSQLite, ErrorMessage = "2 columns assigned 1 values",
			Details = "Sql.Row(s.Name, s.Name) collapses to one column, a different defect than the issue's WHERE EXISTS; measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6337, Configuration = TestProvName.AllOracle12Plus, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should not contain (case insensitive comparison){0}\"EXISTS\"{1}but did",
			Details = "The setter subquery is copied into the outer WHERE EXISTS; measured on CI: Oracle.12/18/19/21/23 Managed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6337")]
		// Oracle 11: no APPLY support for the correlated UNION ALL branch
		public void UpdateSetRowUnionAllInnerJoinKeepsSimpleWhere([IncludeDataSources(TestProvName.AllOracle12Plus, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			using var bookings = db.CreateLocalTable(
			[
				new RowUpdateBooking { Id = 42, Name = "old", Venue = "old", ShowId = 1 },
				new RowUpdateBooking { Id = 43, Name = "old", Venue = "old", ShowId = 1 },
			]);

			using var shows = db.CreateLocalTable(
			[
				new RowUpdateShow { Name = "show" },
			]);

			// no event matches ShowId, so the inner join branch of the union yields no rows and Single() sees one row
			using var events = db.CreateLocalTable(
			[
				new RowUpdateEvent { Id = 100 },
			]);

			var affected = bookings
				.Where(b => b.Id == 42)
				.Set(
					b => Sql.Row(b.Name, b.Venue),
					b => (
						shows
							.Select(x => new { x.Name })
							.UnionAll(
								from s in shows
								from ev in events.InnerJoin(e => b.ShowId == e.Id)
								select new { s.Name }
							)
							.Select(s => Sql.Row(s.Name, s.Name))
					)
					.Single()
				)
				.Update();

			// the outer WHERE must stay "id = 42" and not copy the setter subquery into WHERE EXISTS
			if (context.IsAnyOf(TestProvName.AllOracle))
				LastQuery!.ShouldNotContain("EXISTS");

			affected.ShouldBe(1);

			var records = bookings
				.OrderBy(b => b.Id)
				.ToList();

			records[0].Name.ShouldBe("show");
			records[0].Venue.ShouldBe("show");

			records[1].Name.ShouldBe("old");
			records[1].Venue.ShouldBe("old");
		}

		[Table]
		sealed class RowUpdateMember
		{
			[PrimaryKey, NotNull] public string  Name         { get; set; } = null!;
			[Column             ] public int?    WinningBidId { get; set; }
			[Column             ] public int?    PriceToPay   { get; set; }
		}

		[Table]
		sealed class RowUpdateBid
		{
			[PrimaryKey] public int    Id     { get; set; }
			[Column    ] public string Bidder { get; set; } = null!;
			[Column    ] public int    Amount { get; set; }
		}

		[ActiveIssue(6422, Configurations = [TestProvName.AllSQLite, TestProvName.AllPostgreSQL95Plus, TestProvName.AllFirebird, TestProvName.AllOracle12Plus, TestProvName.AllDB2], SkipForLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}null{1}but was",
			Details = "Coalesced row setter folds the LEFT JOIN condition below Take(1), so a non-matching row gets the top bid; measured on SQLite, PostgreSQL 18, Firebird 5, DB2 and Oracle 12+ from the issue's SQL; CI also: Firebird 2.5, 3, 4")]
		[ActiveIssue(6422, Configuration = TestProvName.AllPostgreSQL93Minus, SkipForLinqService = true, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "42601: syntax error at or near \"SELECT\"",
			Details = "PostgreSQL before 9.5 rejects the generated UPDATE; measured on CI: PostgreSQL.9.2, PostgreSQL.9.3")]
		[ActiveIssue(6422, Configuration = TestProvName.AllOracle11, SkipForLinqService = true, ErrorMessage = "ORA-00904: \"MEMBER_1\".\"Name\": invalid identifier",
			Details = "The folded LEFT JOIN condition lands inside the ROWNUM wrapper, out of reach of the outer alias; measured on Oracle 11 Managed")]
		[ActiveIssue(6422, SkipForNonLinqService = true, ErrorTypeName = "System.Collections.Generic.KeyNotFoundException", ErrorMessage = "SqlField",
			Details = "Remote only: the coalesced row setter fails to resolve a field while the query is built; measured on every included provider's LinqService context")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6422")]
		// DuckDB: rejects a multi-column SET from a sub-query
		public void UpdateFromLeftJoinTakeOneCoalescedSettersKeepOnCondition([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllOracle, TestProvName.AllDB2, TestProvName.AllFirebird)] string context)
		{
			using var db = GetDataContext(context);

			using var members = db.CreateLocalTable(
			[
				new RowUpdateMember { Name = "alice" },
				new RowUpdateMember { Name = "mallory" },
			]);

			using var bids = db.CreateLocalTable(
			[
				new RowUpdateBid { Id = 1, Bidder = "alice",   Amount = 100 },
				new RowUpdateBid { Id = 2, Bidder = "mallory", Amount = 1   },
			]);

			var highestBid = bids
				.OrderByDescending(b => b.Amount)
				.Take(1);

			var award =
				from member in members
				from bid in highestBid.LeftJoin(b => b.Bidder == member.Name)
				select new { member, bid };

			// only the highest bid (alice's) may be joined; mallory has no match and must get NULLs
			award
				.Set(a => a.member.WinningBidId, a => (int?)a.bid.Id)
				.Set(a => a.member.PriceToPay,   a => (int?)a.bid.Amount)
				.Update();

			var records = members
				.OrderBy(m => m.Name)
				.ToList();

			records[0].Name.ShouldBe("alice");
			records[0].WinningBidId.ShouldBe(1);
			records[0].PriceToPay.ShouldBe(100);

			records[1].Name.ShouldBe("mallory");
			records[1].WinningBidId.ShouldBeNull();
			records[1].PriceToPay.ShouldBeNull();
		}

		[Test]
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		public void UpdateFromScalarSettersSharingSubqueryPostgreSql([IncludeDataSources(TestProvName.AllPostgreSQL95Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<NewEntities>();
			using var table2 = db.CreateLocalTable<UpdatedEntities>();
			using var table3 = db.CreateLocalTable<UpdateRelation>();

			var query =
				from u1 in table1
				let row = (from c in db.SelectQuery(() => u1.Value3 + 10)
						from n2 in table2.LeftJoin(n2 => n2.id         == c)
						from n3 in table3.LeftJoin(n3 => n2.RelationId == n3.id)
						where n3.RelatedValue3 < 1000
						select new { A = n2.Value1, B = n3.RelatedValue2 })
					.Single()
				where u1.id == 7
				select new { Data = u1, row };

			query
				.Set(x => x.Data.Value1, x => x.row.A)
				.Set(x => x.Data.Value2, x => x.row.B)
				.Update();

			LastQuery!.ShouldContain("(\"Value1\", \"Value2\")", AtLeast.Once());
		}

		[Test]
		public void UpdateFromScalarSettersSharingSubqueryNoRowFlattened([IncludeDataSources(TestProvName.AllFirebird5Plus, TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var sourceTable = db.CreateLocalTable<UpdateSubquerySourceTable>();

			var query =
				from x in sourceTable
				let row = (from t in sourceTable where t.Id == x.Id + 1 select new { A = t.FirstName, B = t.LastName }).Single()
				where x.Id == 1
				select new { Data = x, row };

			query
				.Set(x => x.Data.FirstName, x => x.row.A)
				.Set(x => x.Data.LastName,  x => x.row.B)
				.Update();

			LastQuery!.ShouldNotContain(") =");
		}

		[Test]
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		public void UpdateFromSubqueryRowFirstOrDefault([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<NewEntities>();
			using var table2 = db.CreateLocalTable<UpdatedEntities>();
			using var table3 = db.CreateLocalTable<UpdateRelation>();

			table1
				.Where(u1 => u1.id == 7)
				.Set(
					u1 => Sql.Row(u1.Value1, u1.Value2),
					u1 => (
						from c in db.SelectQuery(() => u1.Value3 + 10)
						from n2 in table2.LeftJoin(n2 => n2.id == c)
						from n3 in table3.LeftJoin(n3 => n2.RelationId == n3.id)
						where n3.RelatedValue3 < 1000
						select Sql.Row(n2.Value1, n3.RelatedValue2))
						.FirstOrDefault()
				)
				.Update();

			AssertRowUpdateOptimized(context);
		}

		// Per-provider shape assertions for the #5413 row-subquery UPDATE: verifies the query is
		// "reasonably optimized" for each provider family the shape lift reaches.
		//
		// Common invariant across all supported providers: the two inner tables (UpdatedEntities,
		// UpdateRelation) appear exactly once each — the #5413 bug added a duplicate `FROM
		// NewEntities x_1` reference inside the subquery; absence of that is the core regression
		// check. The UPDATE target (NewEntities) count varies because Oracle aliases the target
		// (u1) while PostgreSQL emits the bare identifier everywhere.
		void AssertRowUpdateOptimized(string context)
		{
			switch (context)
			{
				case string when context.IsAnyOf(TestProvName.AllOracle):
					// Oracle aliases the UPDATE target — NewEntities itself appears only once
					// (in the UPDATE clause). Strictest form of the assertion.
					LastQuery!.ShouldContain("NewEntities",     Exactly.Once());
					LastQuery!.ShouldContain("UpdatedEntities", Exactly.Once());
					LastQuery!.ShouldContain("UpdateRelation",  Exactly.Once());
					LastQuery!.ShouldNotContain("EXISTS");
					break;

				case string when context.IsAnyOf(TestProvName.AllPostgreSQL):
					// PostgreSQL emits the UPDATE target unaliased, so NewEntities appears
					// multiple times by name (UPDATE, inner correlation, outer WHERE). Only the
					// inner tables must be exactly once each.
					LastQuery!.ShouldContain("UpdatedEntities", Exactly.Once());
					LastQuery!.ShouldContain("UpdateRelation",  Exactly.Once());
					LastQuery!.ShouldNotContain("EXISTS");
					break;

				case string when context.IsAnyOf(TestProvName.AllSQLite):
					// SQLite routes through GetAlternativeUpdatePostgreSqlite — different shape,
					// but still no EXISTS fallback.
					LastQuery!.ShouldNotContain("EXISTS");
					break;

				// Informix/Firebird5 fall through: both now build valid SQL (FlattenRowConstructors
				// puts the row subquery's OUTER joins inside per-setter scalar subqueries, which both
				// accept), but their shapes differ (Informix keeps an EXISTS filter) enough that a
				// shape assertion isn't meaningful here.
			}
		}

		[Test]
		public void UpdateFromSubqueryMultipleRowSetters([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<UpdatedEntities>();
			using var table2 = db.CreateLocalTable<UpdateRelation>();

			table1
				.Where(u => u.id == 1)
				.Set(
					u => Sql.Row(u.Value1, u.Value2),
					u => (from r in table2 where r.id == u.RelationId select Sql.Row(r.RelatedValue1, r.RelatedValue2)).Single())
				.Set(
					u => Sql.Row(u.Value3, u.RelationId),
					u => (from r in table2 where r.id == u.RelationId select Sql.Row(r.RelatedValue3, (int?)r.id)).Single())
				.Update();

			LastQuery!.ShouldNotContain("EXISTS");
		}

		[Test]
		public void UpdateFromSubqueryMixedRowAndScalar([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<UpdatedEntities>();
			using var table2 = db.CreateLocalTable<UpdateRelation>();

			table1
				.Where(u => u.id == 1)
				.Set(
					u => Sql.Row(u.Value1, u.Value2),
					u => (from r in table2 where r.id == u.RelationId select Sql.Row(r.RelatedValue1, r.RelatedValue2)).Single())
				.Set(
					u => u.Value3,
					42)
				.Update();

			LastQuery!.ShouldNotContain("EXISTS");
			LastQuery!.ShouldContain("Value3", AtLeast.Once());
		}

		[Test]
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		public void UpdateFromSubqueryRowOnPostgreSQL([IncludeDataSources(TestProvName.AllPostgreSQL95Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<NewEntities>();
			using var table2 = db.CreateLocalTable<UpdatedEntities>();
			using var table3 = db.CreateLocalTable<UpdateRelation>();

			table1
				.Where(u1 => u1.id == 7)
				.Set(
					u1 => Sql.Row(u1.Value1, u1.Value2),
					u1 => (
						from c in db.SelectQuery(() => u1.Value3 + 10)
						from n2 in table2.LeftJoin(n2 => n2.id == c)
						from n3 in table3.LeftJoin(n3 => n2.RelationId == n3.id)
						where n3.RelatedValue3 < 1000
						select Sql.Row(n2.Value1, n3.RelatedValue2))
						.Single()
				)
				.Update();

			// PG supports subquery-row natively — the lifted SelectQuery stays as
			// `SET ("Value1", "Value2") = (SELECT ...)`.
			LastQuery!.ShouldContain("(\"Value1\", \"Value2\")", AtLeast.Once());
		}

		[Test]
		public void UpdateFromSubqueryRowFlattened([IncludeDataSources(TestProvName.AllFirebird5Plus, TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var sourceTable = db.CreateLocalTable<UpdateSubquerySourceTable>();

			sourceTable
				.Where(x => x.Id == 1)
				.Set(
					x => Sql.Row(x.FirstName, x.LastName),
					x => (from t in sourceTable where t.Id == x.Id + 1 select Sql.Row(t.FirstName, t.LastName)).Single()
				)
				.Update();

			// Firebird5 / Sybase lack RowFeature.Update and RowFeature.UpdateLiteral — the lift
			// output must be flattened into individual `<col> = <value>` setters. The row-form
			// signature `(<cols>) = (<rhs>)` has a distinctive `) =` segment between the column
			// list and the rhs — that must not appear.
			LastQuery!.ShouldNotContain(") =");
		}

		[Table]
		sealed class UpdateRowDiagnostic
		{
			[PrimaryKey] public int     Id           { get; set; }
			[Column]     public int     Status       { get; set; }
			[Column]     public string? ErrorMessage { get; set; }
			[Column]     public int?    Field1       { get; set; }
			[Column]     public int?    Field2       { get; set; }
		}

		[Table]
		sealed class UpdateRowCheck
		{
			[PrimaryKey] public int  Id     { get; set; }
			[Column]     public int? Field1 { get; set; }
			[Column]     public int? Field2 { get; set; }
		}

		// The SelectQuery is correlated to the check row and to the updated row; kept as its own query by AsSubQuery,
		// it must not become a plain LEFT JOIN referencing them out of scope.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6326")]
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		public void UpdateFromSubqueryRowCorrelatedSelectQuery([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db          = GetDataContext(context);
			using var diagnostics = db.CreateLocalTable(
			[
				new UpdateRowDiagnostic { Id = 1, Status = 0, Field1 = 1, Field2 = 2 },
				new UpdateRowDiagnostic { Id = 2, Status = 0, Field1 = 1, Field2 = 3 },
				new UpdateRowDiagnostic { Id = 3, Status = 1, Field1 = 5, Field2 = 5 },
			]);
			using var checks      = db.CreateLocalTable([new UpdateRowCheck { Id = 1, Field1 = 1, Field2 = 2 }]);

			var updated = diagnostics
				.Where(d => d.Status == 0)
				.Set(
					d => Sql.Row(d.Status, d.ErrorMessage),
					d => (
						from c in checks
						from error in db.SelectQuery(() =>
								c.Field1.IsDistinctFrom(d.Field1) || c.Field2.IsDistinctFrom(d.Field2)
									? "bad"
									: null)
							.AsSubQuery()
							.DefaultIfEmpty()
						select Sql.Row(error != null ? 5 : 3, (string?)error)
					).Single())
				.Update();

			updated.ShouldBe(2);

			var rows = diagnostics
				.OrderBy(d => d.Id)
				.Select(d => new { d.Id, d.Status, d.ErrorMessage })
				.ToArray();

			rows.ShouldBe(
			[
				new { Id = 1, Status = 3, ErrorMessage = (string?)null  },
				new { Id = 2, Status = 5, ErrorMessage = (string?)"bad" },
				new { Id = 3, Status = 1, ErrorMessage = (string?)null  },
			]);
		}

		[Table]
		sealed class UpdateRowDupTarget
		{
			[PrimaryKey] public int     Id      { get; set; }
			[Column]     public int     Code    { get; set; }
			[Column]     public bool    Fatal   { get; set; }
			[Column]     public bool    Skip    { get; set; }
			[Column]     public string? Message { get; set; }
		}

		[Table]
		sealed class UpdateRowDupSearch
		{
			[PrimaryKey] public int Id   { get; set; }
			[Column]     public int Code { get; set; }
		}

		static readonly UpdateRowDupTarget[] DupTargets =
		[
			new UpdateRowDupTarget { Id = 1, Code = 1 },
			new UpdateRowDupTarget { Id = 2, Code = 2 },
			new UpdateRowDupTarget { Id = 3, Code = 3 },
		];

		static readonly UpdateRowDupSearch[] DupSearch =
		[
			new UpdateRowDupSearch { Id = 10, Code = 1 },
			new UpdateRowDupSearch { Id = 11, Code = 1 },
			new UpdateRowDupSearch { Id = 12, Code = 3 },
		];

		static string[] DumpDupTargets(ITable<UpdateRowDupTarget> targets)
		{
			return targets
				.ToList()
				.OrderBy(t => t.Id)
				.Select(t => $"{t.Id}:{t.Code}:{t.Fatal}:{t.Skip}:{t.Message ?? "-"}")
				.ToArray();
		}

		// The search runs once: a `let` over an OUTER APPLY of a FROM-less anchor used in every Row slot.
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		public void UpdateFromSubqueryRowLetOverApplyIsNotCopied([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(DupTargets);
			using var search  = db.CreateLocalTable(DupSearch);

			targets
				.Set(
					t => Sql.Row(t.Fatal, t.Skip, t.Message),
					t => (
						from _ in db.SelectQuery(() => 1)
						from dup in search
							.Where(d => d.Code == t.Code)
							.Take(1)
							.DefaultIfEmpty()
						let found = Sql.ToNullable(dup.Id) != null
						select Sql.Row(found ? false : true, found ? true : false, found ? null : "Duplicate found")
					)
					.Single())
				.Update();

			// without a row SET (no RowFeature.Update) every column gets its own subquery; Informix is not measured, rows only
			if (!context.IsAnyOf(TestProvName.AllInformix))
				LastQuery!.ShouldContain(nameof(UpdateRowDupSearch), Exactly.Times(context.IsAnyOf(TestProvName.AllFirebird) ? 3 : 1));

			DumpDupTargets(targets)
				.ShouldBe(["1:1:False:True:-", "2:2:True:False:Duplicate found", "3:3:False:True:-"]);
		}

		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...)); Informix stores NULL instead of the setter's value for a row
		// without a match, with and without this fix.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ActiveIssue(6421, Configuration = ProviderName.InformixDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "Cannot insert a null")]
		public void UpdateFromSubqueryRowSelectQueryUsedTwiceIsNotCopied([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(DupTargets);
			using var search  = db.CreateLocalTable(DupSearch);

			targets
				.Set(
					t => Sql.Row(t.Fatal, t.Message),
					t => (
						from x in db
							.SelectQuery(() => search
								.Where(d => d.Code == t.Code)
								.Select(d => (int?)d.Id)
								.FirstOrDefault())
							.DefaultIfEmpty()
						select Sql.Row(x == null, x != null ? null : "Duplicate found")
					)
					.Single())
				.Update();

			// without a row SET (no RowFeature.Update) every column gets its own subquery; Informix is not measured, rows only
			if (!context.IsAnyOf(TestProvName.AllInformix))
				LastQuery!.ShouldContain(nameof(UpdateRowDupSearch), Exactly.Times(context.IsAnyOf(TestProvName.AllFirebird) ? 2 : 1));

			DumpDupTargets(targets)
				.ShouldBe(["1:1:False:False:-", "2:2:True:False:Duplicate found", "3:3:False:False:-"]);
		}

		// A FROM-less source used twice at the statement's own query is merged as usual: refusing it there would move the
		// UPDATE / DELETE to its self-join form (WHERE EXISTS). The providers cover the UPDATE forms BasicSqlOptimizer picks
		// between: UPDATE ... FROM (SQLite, PostgreSQL), correlated SET (Oracle), UPDATE over a join (SQL Server).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		public void DmlStatementQueryKeepsSelectQuerySourceMerge([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus, TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataContext(context);

			using (var targets = db.CreateLocalTable(DupTargets))
			using (var search  = db.CreateLocalTable(DupSearch))
			{
				var query =
					from t in targets
					from x in db.SelectQuery(() => search.Max(d => (int?)d.Id))
					select new { t, x };

				query
					.Set(r => r.t.Code,    r => r.x + r.t.Id)
					.Set(r => r.t.Message, r => r.x > 11 ? "big" : "small")
					.Update();

				LastQuery!.ShouldNotContain("EXISTS");

				DumpDupTargets(targets)
					.ShouldBe(["1:13:False:False:big", "2:14:False:False:big", "3:15:False:False:big"]);
			}

			using (var targets = db.CreateLocalTable(DupTargets))
			using (var search  = db.CreateLocalTable(DupSearch))
			{
				var query =
					from t in targets
					from x in db
						.SelectQuery(() => search
							.Where(d => d.Code == t.Code)
							.Select(d => (int?)d.Id)
							.FirstOrDefault())
						.DefaultIfEmpty()
					select new { t, x };

				query
					.Set(r => r.t.Fatal,   r => r.x == null)
					.Set(r => r.t.Message, r => r.x != null ? null : "Duplicate found")
					.Update();

				LastQuery!.ShouldNotContain("EXISTS");

				DumpDupTargets(targets)
					.ShouldBe(["1:1:False:False:-", "2:2:True:False:Duplicate found", "3:3:False:False:-"]);
			}
		}

		// On PostgreSQL and SQLite linq2db renders this DELETE invalid with and without the fix (`DELETE FROM (subquery)` / a
		// subquery as the DELETE target) - a linq2db bug, not a provider limit.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsForProvider("Npgsql.PostgresException", TestProvName.AllPostgreSQL95Plus, ErrorMessage = "syntax error at or near")]
		[ThrowsForProvider(typeof(InvalidOperationException), TestProvName.AllSQLite, ErrorMessage = "Unexpected table type SqlQuery")]
		public void DeleteStatementQueryKeepsSelectQuerySourceMerge([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus, TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(DupTargets);
			using var search  = db.CreateLocalTable(DupSearch);

			var query =
				from t in targets
				from x in db
					.SelectQuery(() => search
						.Where(d => d.Code == t.Code)
						.Select(d => (int?)d.Id)
						.FirstOrDefault())
					.DefaultIfEmpty()
				where x != null && x > 9
				select t;

			query.Delete();

			LastQuery!.ShouldNotContain("EXISTS");

			DumpDupTargets(targets)
				.ShouldBe(["2:2:False:False:-"]);
		}

		// The same holds for a query the UPDATE selects from: a derived table there would hide the UPDATE's target, which
		// BasicSqlOptimizer then joins back to the source by its keys.
		// Access (ODBC, OleDb) rejects the subqueries in SET. Oracle 11, SAP HANA, SQL CE and YDB fail through the row-setter coalescing
		// of #6531: the provider rejects the SQL, and over LinqService the client fails before sending it (Informix over LinqService
		// too).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		[ThrowsCannotBeConverted(TestProvName.AllSybase)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "updateable query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "updateable query")]
		[ActiveIssue(6531, Configuration = ProviderName.Oracle11Managed, SkipForLinqService = true, ErrorTypeName = "Oracle.ManagedDataAccess.Client.OracleException", ErrorMessage = "ORA-00904")]
		[ActiveIssue(6531, Configuration = ProviderName.SapHanaNative, SkipForLinqService = true, ErrorTypeName = "Sap.Data.Hana.HanaException", ErrorMessage = "invalid identifier")]
		[ActiveIssue(6531, Configuration = ProviderName.SapHanaOdbc, SkipForLinqService = true, ErrorTypeName = "System.Data.Odbc.OdbcException", ErrorMessage = "invalid identifier")]
		[ActiveIssue(6531, Configuration = ProviderName.SqlCe, SkipForLinqService = true, ErrorTypeName = "System.Data.SqlServerCe.SqlCeException", ErrorMessage = "error parsing the query")]
		[ActiveIssue(6531, Configuration = TestProvName.AllYdb, SkipForLinqService = true, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "unknown corellation name")]
		[ActiveIssue(6531, Configurations = [ProviderName.Oracle11Managed, TestProvName.AllSapHana, ProviderName.SqlCe, TestProvName.AllYdb, ProviderName.InformixDB2], SkipForNonLinqService = true, ErrorType = typeof(System.Collections.Generic.KeyNotFoundException), ErrorMessage = "given key")]
		public void DmlStatementSourceQueryKeepsSelectQuerySourceMerge([DataSources] string context)
		{
			using var db = GetDataContext(context);

			using (var targets = db.CreateLocalTable(DupTargets))
			using (var search  = db.CreateLocalTable(DupSearch))
			{
				var query =
					from t in targets
					let r = (
						from _ in db.SelectQuery(() => 1)
						from dup in search
							.Where(d => d.Code == t.Code)
							.Take(1)
							.DefaultIfEmpty()
						let found = Sql.ToNullable(dup.Id) != null
						select new
						{
							Fatal   = found ? false : true,
							Skip    = found ? true : false,
							Message = found ? null : "Duplicate found",
						}
					)
					.Single()
					select new { t, r };

				query.Update(x => x.t, x => new UpdateRowDupTarget { Fatal = x.r.Fatal, Skip = x.r.Skip, Message = x.r.Message });

				// Informix is not measured, rows only
				if (!context.IsAnyOf(TestProvName.AllInformix))
					LastQuery!.ShouldNotContain("EXISTS");

				DumpDupTargets(targets)
					.ShouldBe(["1:1:False:True:-", "2:2:True:False:Duplicate found", "3:3:False:True:-"]);
			}

			using (var targets = db.CreateLocalTable(DupTargets))
			using (var search  = db.CreateLocalTable(DupSearch))
			{
				var query =
					from t in targets
					let r = (
						from x in db
							.SelectQuery(() => search
								.Where(d => d.Code == t.Code)
								.Select(d => (int?)d.Id)
								.FirstOrDefault())
							.DefaultIfEmpty()
						select new { Fatal = x == null, Message = x != null ? null : "Duplicate found" }
					)
					.Single()
					select new { t, r };

				query.Update(x => x.t, x => new UpdateRowDupTarget { Fatal = x.r.Fatal, Message = x.r.Message });

				if (!context.IsAnyOf(TestProvName.AllInformix))
					LastQuery!.ShouldNotContain("EXISTS");

				DumpDupTargets(targets)
					.ShouldBe(["1:1:False:False:-", "2:2:True:False:Duplicate found", "3:3:False:False:-"]);
			}
		}

		// A DELETE that selects from such a query: the derived table would become the DELETE target.
		// Oracle 11, Sybase and Informix cannot translate the limited correlated source; SAP HANA rejects the nested LATERAL.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsCannotBeConverted(TestProvName.AllOracle11, TestProvName.AllSybase, ProviderName.InformixDB2)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		public void DeleteStatementSourceQueryKeepsSelectQuerySourceMerge([DataSources] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(DupTargets);
			using var search  = db.CreateLocalTable(DupSearch);

			var query =
				from t in targets
				let r = (
					from _ in db.SelectQuery(() => 1)
					from dup in search
						.Where(d => d.Code == t.Code)
						.Take(1)
						.DefaultIfEmpty()
					let found = Sql.ToNullable(dup.Id) != null
					select new { A = found ? 1 : 0, B = found ? 2 : 0 }
				)
				.Single()
				where r.A + r.B > 0
				select t;

			query.Delete();

			DumpDupTargets(targets)
				.ShouldBe(["2:2:False:False:-"]);
		}

		// The UPDATE source shapes in which the APPLY lift into the SET subquery has extra preconditions; providers with a
		// multi-column UPDATE ... = (SELECT ...), where that lift runs.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		public void UpdateFromSubqueryRowLetOverApplyWithJoinedSource([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus)] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(DupTargets);
			using var search  = db.CreateLocalTable(DupSearch);

			var source =
				from t in targets
				join o in targets on t.Id equals o.Id
				select t;

			source
				.Set(
					t => Sql.Row(t.Fatal, t.Skip, t.Message),
					t => (
						from _ in db.SelectQuery(() => 1)
						from dup in search
							.Where(d => d.Code == t.Code)
							.Take(1)
							.DefaultIfEmpty()
						let found = Sql.ToNullable(dup.Id) != null
						select Sql.Row(found ? false : true, found ? true : false, found ? null : "Duplicate found")
					)
					.Single())
				.Update();

			DumpDupTargets(targets)
				.ShouldBe(["1:1:False:True:-", "2:2:True:False:Duplicate found", "3:3:False:True:-"]);
		}

		// For a limited UPDATE source linq2db renders a row SET that PostgreSQL and SQLite reject, with and without this fix -
		// a linq2db bug, not a provider limit. PostgreSQL 9.5 rejects its `SET (..) = <column>` as a syntax error.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsForProvider("Npgsql.PostgresException", TestProvName.AllPostgreSQL10Plus, ErrorMessage = "subquery must return only one column")]
		[ThrowsForProvider("Npgsql.PostgresException", ProviderName.PostgreSQL95, ErrorMessage = "syntax error at or near")]
		[ThrowsForProvider("Microsoft.Data.Sqlite.SqliteException", ProviderName.SQLiteMS, ErrorMessage = "3 columns assigned 1 values")]
		[ThrowsForProvider("System.Data.SQLite.SQLiteException", TestProvName.AllSQLiteClassic, ErrorMessage = "3 columns assigned 1 values")]
		public void UpdateFromSubqueryRowLetOverApplyWithLimitedSource([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus)] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(DupTargets);
			using var search  = db.CreateLocalTable(DupSearch);

			targets
				.OrderBy(t => t.Id)
				.Take(2)
				.Set(
					t => Sql.Row(t.Fatal, t.Skip, t.Message),
					t => (
						from _ in db.SelectQuery(() => 1)
						from dup in search
							.Where(d => d.Code == t.Code)
							.Take(1)
							.DefaultIfEmpty()
						let found = Sql.ToNullable(dup.Id) != null
						select Sql.Row(found ? false : true, found ? true : false, found ? null : "Duplicate found")
					)
					.Single())
				.Update();

			DumpDupTargets(targets)
				.ShouldBe(["1:1:False:True:-", "2:2:True:False:Duplicate found", "3:3:False:False:-"]);
		}

		// Same lift preconditions, with the WHERE reading the subquery result.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		public void UpdateFromSubqueryRowLetOverApplyFilteredByResult([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus)] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(DupTargets);
			using var search  = db.CreateLocalTable(DupSearch);

			var source =
				from t in targets
				let r = (
					from _ in db.SelectQuery(() => 1)
					from dup in search
						.Where(d => d.Code == t.Code)
						.Take(1)
						.DefaultIfEmpty()
					let found = Sql.ToNullable(dup.Id) != null
					select new { Found = found, Message = found ? "dup" : "none" }
				)
				.Single()
				where r.Found
				select new { t, r };

			source
				.Set(x => x.t.Message, x => x.r.Message)
				.Set(x => x.t.Fatal,   x => !x.r.Found)
				.Update();

			DumpDupTargets(targets)
				.ShouldBe(["1:1:False:False:dup", "2:2:False:False:-", "3:3:False:False:dup"]);
		}
	}
}
