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

		// Row values that are NULL whenever the LEFT JOIN finds no row keep the correlated SET subquery (no WHERE EXISTS).
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6421")]
		public void UpdateFromSubqueryRowNullPropagatingValuesKeepFold([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db          = GetDataContext(context);
			using var sourceTable = db.CreateLocalTable(
			[
				new UpdateSubquerySourceTable { Id = 1, FirstName = "FirstTooth",  LastName = "FirstFairy"  },
				new UpdateSubquerySourceTable { Id = 2, FirstName = "SecondTooth", LastName = "SecondFairy" },
				new UpdateSubquerySourceTable { Id = 3, FirstName = "ThirdTooth",  LastName = "ThirdFairy"  },
			]);

			sourceTable
				.Where(x => x.Id == 1 || x.Id == 3)
				.Set(
					x => Sql.Row(x.FirstName, x.LastName),
					x => (
						from s in db.SelectQuery(() => 1)
						from canChange in sourceTable
							.Where(t => t.Id == x.Id + 1)
							.DefaultIfEmpty()
						select Sql.Row(canChange.FirstName, canChange.LastName)
					)
					.Single())
				.Update();

			if (context.IsAnyOf(TestProvName.AllOracle))
				LastQuery!.ShouldNotContain("EXISTS");

			var records = sourceTable
				.OrderBy(x => x.Id)
				.ToList()
				.Select(x => $"{x.FirstName ?? "-"}:{x.LastName ?? "-"}")
				.ToArray();

			records.ShouldBe(["SecondTooth:SecondFairy", "SecondTooth:SecondFairy", "-:-"]);
		}

		// A row read from a query of its own (not flattened: its inner join is not on a key) beside a LEFT JOIN setter
		// reads no joined source, so it does not move the UPDATE to WHERE EXISTS on Oracle and DB2, which reach that check
		// through their row SET (RowFeature.Update).
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...)); DB2 for its row SET.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6421")]
		[ActiveIssue(6639, Configurations = [TestProvName.AllSQLite, TestProvName.AllPostgreSQL95Plus], ErrorType = typeof(LinqToDBException), ErrorMessage = "Table not found for")]
		public void UpdateFromSubqueryRowFromOwnQueryKeepsFold([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus, TestProvName.AllDB2)] string context)
		{
			using var db          = GetDataContext(context);
			using var diagnostics = db.CreateLocalTable(
			[
				new UpdateRowDiagnostic { Id = 1, Field1 = 1, Field2 = 2, ErrorMessage = "e1" },
				new UpdateRowDiagnostic { Id = 2, Field1 = 2, Field2 = 3, ErrorMessage = "e2" },
				new UpdateRowDiagnostic { Id = 3, Field1 = 3, Field2 = 4, ErrorMessage = "e3" },
			]);

			var query =
				from d in diagnostics
				from next in diagnostics.LeftJoin(n => n.Id == d.Id + 1)
				where d.Id == 1 || d.Id == 3
				select new { d, next };

			query
				.Set(
					r => Sql.Row(r.d.Field1, r.d.Field2),
					r => (
						from s in diagnostics
						from m in diagnostics.LeftJoin(m => m.Field1 == s.Field2)
						where s.Id == r.d.Id
						select Sql.Row(s.Field2, m.Field2)
					)
					.Single())
				.Set(r => r.d.ErrorMessage, r => r.next.ErrorMessage)
				.Update();

			if (context.IsAnyOf(TestProvName.AllOracle, TestProvName.AllDB2))
				LastQuery!.ShouldNotContain("EXISTS");

			var records = diagnostics
				.OrderBy(d => d.Id)
				.ToList()
				.Select(d => $"{d.Field1}:{d.Field2?.ToString() ?? "-"}:{d.ErrorMessage ?? "-"}")
				.ToArray();

			records.ShouldBe(["2:3:e2", "2:3:e2", "4:-:-"]);
		}

		// #5413's own shape: the fallback reads a FROM-less source, which always has a row, so the statement keeps its
		// simple form.
		// PostgreSQL 9.5+ (multi-column UPDATE ... = (SELECT ...))
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5413")]
		public void UpdateFromSubqueryRowFromLessSourceKeepsShape([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle, TestProvName.AllPostgreSQL95Plus, TestProvName.AllInformix, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db          = GetDataContext(context);
			using var sourceTable = db.CreateLocalTable(
			[
				new UpdateSubquerySourceTable { Id = 1, FirstName = "FirstTooth",  LastName = "FirstFairy"  },
				new UpdateSubquerySourceTable { Id = 2, FirstName = "SecondTooth", LastName = "SecondFairy" },
				new UpdateSubquerySourceTable { Id = 3, FirstName = "ThirdTooth",  LastName = "ThirdFairy"  },
			]);

			sourceTable
				.Where(x => x.Id == 1 || x.Id == 3)
				.Set(
					x => Sql.Row(x.FirstName, x.LastName),
					x => (
						from start in db.SelectQuery(() => 1)
						from canChange in db
							.SelectQuery(() => x.Id > 2)
							.DefaultIfEmpty()
						select Sql.Row(canChange ? "Tooth" : x.FirstName, canChange ? "Fairy" : x.LastName)
					)
					.Single())
				.Update();

			if (context.IsAnyOf(TestProvName.AllOracle, TestProvName.AllFirebird5Plus))
				LastQuery!.ShouldNotContain("EXISTS");

			var records = sourceTable
				.OrderBy(x => x.Id)
				.ToList()
				.Select(x => $"{x.FirstName}:{x.LastName}")
				.ToArray();

			records.ShouldBe(["FirstTooth:FirstFairy", "SecondTooth:SecondFairy", "Tooth:Fairy"]);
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

			// the literal stays outside the correlated SET subquery, so it does not move the UPDATE to WHERE EXISTS
			if (context.IsAnyOf(TestProvName.AllOracle))
				LastQuery!.ShouldNotContain("EXISTS");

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
