using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;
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

		// SQL Server, MySQL, MariaDB and Access cannot put a row on the left of SET, YDB cannot translate the
		// correlation, and ClickHouse refuses a correlated UPDATE. The SQL CE server rejects any sub-query in SET.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSqlServer, TestProvName.AllMySql, TestProvName.AllMariaDB, TestProvName.AllAccess], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromSubqueryRowCorrelatedValues([DataSources] string context)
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

		// The refusals of UpdateFromSubqueryRowCorrelatedValues.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSqlServer, TestProvName.AllMySql, TestProvName.AllMariaDB, TestProvName.AllAccess], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromSubqueryRowCorrelatedValuesKeepsUnmatched([DataSources(false)] string context)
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

		// AssertRowUpdateOptimized checks the SQL of Oracle 12+, PostgreSQL 9.5+ and SQLite. SQL Server, MySQL 8 and LibRed cannot put
		// a row on the left of SET, MySQL 5.7, MariaDB and the Microsoft Access drivers cannot translate the APPLY, and ClickHouse the
		// correlation. The Oracle 11, DB2, Sybase and YDB servers do not see the target's column inside the sub-query, and the SQL
		// CE server rejects any sub-query in SET.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSqlServer, TestProvName.AllMySql80, TestProvName.AllAccessLibRed], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		[ThrowsRequiredOuterJoins(TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllNativeAccess)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		[ThrowsForProvider("Oracle.ManagedDataAccess.Client.OracleException", ProviderName.Oracle11Managed, ErrorMessage = "ORA-00904")]
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", ProviderName.DB2, ErrorMessage = "SQL0204N")]
		[ThrowsForProvider("AdoNetCore.AseClient.AseException", ProviderName.SybaseManaged, ErrorMessage = "The column prefix 'u1' does not match")]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "Column references are not allowed without FROM")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromSubqueryRowSingle([DataSources(false)] string context)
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

		// The refusals of UpdateFromSubqueryRowSingle.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSqlServer, TestProvName.AllMySql80, TestProvName.AllAccessLibRed], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		[ThrowsRequiredOuterJoins(TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllNativeAccess)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		[ThrowsForProvider("Oracle.ManagedDataAccess.Client.OracleException", ProviderName.Oracle11Managed, ErrorMessage = "ORA-00904")]
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", ProviderName.DB2, ErrorMessage = "SQL0204N")]
		[ThrowsForProvider("AdoNetCore.AseClient.AseException", ProviderName.SybaseManaged, ErrorMessage = "The column prefix 'u1' does not match")]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "Column references are not allowed without FROM")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromSubqueryRowSingleOrDefault([DataSources(false)] string context)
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

		// The refusals of UpdateFromSubqueryRowSingle, except that the Sybase server rejects the sub-query's TOP and the SAP HANA
		// server a limited sub-query.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSqlServer, TestProvName.AllMySql80, TestProvName.AllAccessLibRed], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		[ThrowsRequiredOuterJoins(TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllNativeAccess)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		[ThrowsForProvider("Oracle.ManagedDataAccess.Client.OracleException", ProviderName.Oracle11Managed, ErrorMessage = "ORA-00904")]
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", ProviderName.DB2, ErrorMessage = "SQL0204N")]
		[ThrowsForProvider("AdoNetCore.AseClient.AseException", ProviderName.SybaseManaged, ErrorMessage = "Incorrect syntax near the keyword 'TOP'")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "feature not supported: subqueries with TOP/LIMIT clauses")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "feature not supported: subqueries with TOP/LIMIT clauses")]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "Column references are not allowed without FROM")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromSubqueryRowFirst([DataSources(false)] string context)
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

		// AssertRowUpdateOptimized checks the SQL of Oracle 12+, PostgreSQL 9.5+ and SQLite. Unlifted, the `let` stays an APPLY,
		// which Oracle 11, DB2, Sybase, MySQL 5.7, MariaDB and Access refuse; YDB and ClickHouse refuse the correlation, and the
		// SQL CE server rejects any sub-query in SET.
		[Test]
		[ThrowsRequiredOuterJoins(TestProvName.AllOracle11, ProviderName.DB2, TestProvName.AllSybase, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllNativeAccess)]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromScalarSettersSharingSubquery([DataSources(false)] string context)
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

		// The assertion is SQL text for Oracle 12+, where the row lift keeps this shape free of EXISTS.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5413")]
		public void UpdateFromSubqueryRowShouldRemainSimple2([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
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
		// Oracle and SQLite: a correlated SelectQuery under DefaultIfEmpty was emitted as an uncorrelated LEFT JOIN; fixed, Oracle 11 and 19 and SQLite pass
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
			[Column] public string? Name  { get; set; }
			[Column] public string? Venue { get; set; }
		}

		[Table]
		sealed class RowUpdateEvent
		{
			[PrimaryKey] public int Id { get; set; }
		}

		[ActiveIssue(6337, Configuration = TestProvName.AllOracle12Plus, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should not contain (case insensitive comparison){0}\"EXISTS\"",
			Details = "The setter subquery is copied into the outer WHERE EXISTS; measured on CI: Oracle.12/18/19/21/23 Managed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6337")]
		// Oracle 12+: copies the setter sub-query into WHERE EXISTS; Oracle 11 has no APPLY for the correlated UNION ALL branch; SQLite is the control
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
				new RowUpdateShow { Name = "show", Venue = "hall" },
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
							.Select(x => new { x.Name, x.Venue })
							.UnionAll(
								from s in shows
								from ev in events.InnerJoin(e => b.ShowId == e.Id)
								select new { s.Name, s.Venue }
							)
							.Select(s => Sql.Row(s.Name, s.Venue))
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
			records[0].Venue.ShouldBe("hall");

			records[1].Name.ShouldBe("old");
			records[1].Venue.ShouldBe("old");
		}

		static readonly RowUpdateBooking[] UnionBookings =
		[
			new RowUpdateBooking { Id = 42, Name = "old", Venue = "old", ShowId = 1 },
			new RowUpdateBooking { Id = 43, Name = "old", Venue = "old", ShowId = 1 },
		];

		static readonly RowUpdateShow[] UnionShows = [new RowUpdateShow { Name = "show", Venue = "hall" }];

		// no event matches ShowId, so the inner join branch of the union yields no rows
		static readonly RowUpdateEvent[] UnionEvents = [new RowUpdateEvent { Id = 100 }];

		static string[] DumpRowBookings(ITable<RowUpdateBooking> bookings)
		{
			return bookings
				.ToList()
				.OrderBy(b => b.Id)
				.Select(b => $"{b.Id}:{b.Name ?? "-"}:{b.Venue ?? "-"}")
				.ToArray();
		}

		[ActiveIssue(6812, Configuration = TestProvName.AllSQLiteBase, ErrorMessage = "SELECTs to the left and right of UNION ALL do not have the same number of result columns",
			Details = "Only the first UNION ALL branch is cut to the column read, and the server rejects the SELECT. Measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6812, Configuration = ProviderName.PostgreSQL92, ErrorMessage = "each UNION query must have the same number of columns",
			Details = "The same SQL as on SQLite. Measured on PostgreSQL 9.2; 9.3 and later pass")]
		[ActiveIssue(6812, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42826]",
			Details = "The same SQL as on SQLite. Measured on DB2 LUW")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6812")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "SET operator in LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "SET operator in LATERAL")]
		// the providers the issue names for this sub-query; it reports the SELECT form on SQLite. SAP HANA gets a LATERAL join, in which its
		// server refuses a set operator. Informix is out: one reported run did not finish
		public void UnionAllSubqueryReadColumnByColumn([IncludeDataSources(true, TestProvName.AllSQLiteBase, ProviderName.DuckDB, TestProvName.AllDB2, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db       = GetDataContext(context);
			using var bookings = db.CreateLocalTable(UnionBookings);
			using var shows    = db.CreateLocalTable(UnionShows);
			using var events   = db.CreateLocalTable(UnionEvents);

			var query =
				from b in bookings
				let r = shows
					.Select(x => new { x.Name, x.Venue })
					.UnionAll(
						from s in shows
						from ev in events.InnerJoin(e => b.ShowId == e.Id)
						select new { s.Name, s.Venue })
					.SingleOrDefault()
				select new { b.Id, r!.Name, r.Venue };

			query
				.ToList()
				.OrderBy(x => x.Id)
				.Select(x => $"{x.Id}:{x.Name}:{x.Venue}")
				.ToArray()
				.ShouldBe(["42:show:hall", "43:show:hall"]);
		}

		[ActiveIssue(6812, Configuration = TestProvName.AllSQLiteBase, ErrorMessage = "row value misused",
			Details = "Only the first UNION ALL branch is cut to the column compared, and the server rejects the WHERE. Measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6812, Configuration = ProviderName.PostgreSQL92, ErrorMessage = "each UNION query must have the same number of columns",
			Details = "The same SQL as on SQLite. Measured on PostgreSQL 9.2; 9.3 and later pass")]
		[ActiveIssue(6812, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42826]",
			Details = "The same SQL as on SQLite. Measured on DB2 LUW")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6812")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "SET operator in LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "SET operator in LATERAL")]
		// the providers the issue names for this sub-query; it reports the WHERE form on SQLite. SAP HANA gets a LATERAL join, in which its
		// server refuses a set operator. Informix is out: one reported run did not finish
		public void UnionAllSubqueryFilteredColumnByColumn([IncludeDataSources(true, TestProvName.AllSQLiteBase, ProviderName.DuckDB, TestProvName.AllDB2, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db       = GetDataContext(context);
			using var bookings = db.CreateLocalTable(UnionBookings);
			using var shows    = db.CreateLocalTable(UnionShows);
			using var events   = db.CreateLocalTable(UnionEvents);

			var query =
				from b in bookings
				let r = shows
					.Select(x => new { x.Name, x.Venue })
					.UnionAll(
						from s in shows
						from ev in events.InnerJoin(e => b.ShowId == e.Id)
						select new { s.Name, s.Venue })
					.SingleOrDefault()
				select new { b, r };

			query
				.Where(x => x.r!.Name == "show" && x.r.Venue == "hall")
				.Select(x => x.b.Id)
				.ToList()
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([42, 43]);
		}

		[ActiveIssue(6812, Configuration = TestProvName.AllSQLiteBase, ErrorMessage = "SELECTs to the left and right of UNION ALL do not have the same number of result columns",
			Details = "Only the first UNION ALL branch is cut to the setter's column, and the server rejects the UPDATE. Measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6812, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Set operations can only apply to expressions with the same number of result columns",
			Details = "The same SET as on SQLite. Measured on DuckDB")]
		[ActiveIssue(6812, Configuration = TestProvName.AllPostgreSQL93Minus, ErrorMessage = "each UNION query must have the same number of columns",
			Details = "The same SET as on SQLite. Measured on PostgreSQL 9.2 and 9.3; 9.5 and later pass")]
		[ActiveIssue(6812, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42826]",
			Details = "The same SET as on SQLite. Measured on DB2 LUW")]
		[ActiveIssue(6812, Configuration = TestProvName.AllSapHana, ErrorMessage = "different number of columns in set clause such as UNION, INTERSECT and EXCEPT",
			Details = "The same SET as on SQLite. Measured on SAP HANA with the native client; ODBC is not measured")]
		[ActiveIssue(6812, Configuration = TestProvName.AllFirebird5Plus, ErrorMessage = "count of column list and variable list do not match",
			Details = "The same SET as on SQLite. Measured on Firebird 5")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6812")]
		// the providers the issue reports for two setters. Informix is out: one reported run did not finish
		public void UnionAllSubqueryReadByTwoSetters([IncludeDataSources(true, TestProvName.AllSQLiteBase, ProviderName.DuckDB, TestProvName.AllDB2, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db       = GetDataContext(context);
			using var bookings = db.CreateLocalTable(UnionBookings);
			using var shows    = db.CreateLocalTable(UnionShows);
			using var events   = db.CreateLocalTable(UnionEvents);

			var query =
				from b in bookings
				let r = shows
					.Select(x => new { x.Name, x.Venue })
					.UnionAll(
						from s in shows
						from ev in events.InnerJoin(e => b.ShowId == e.Id)
						select new { s.Name, s.Venue })
					.SingleOrDefault()
				select new { b, r };

			query
				.Set(x => x.b.Name,  x => x.r!.Name)
				.Set(x => x.b.Venue, x => x.r!.Venue)
				.Update();

			DumpRowBookings(bookings)
				.ShouldBe(["42:show:hall", "43:show:hall"]);
		}

		[ActiveIssue(6812, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Set operations can only apply to expressions with the same number of result columns",
			Details = "Only the first UNION ALL branch is cut to the row's column, and the server rejects the UPDATE. Measured on DuckDB")]
		[ActiveIssue(6812, Configuration = TestProvName.AllPostgreSQL93Minus, ErrorMessage = "each UNION query must have the same number of columns",
			Details = "The same SET as on DuckDB. Measured on PostgreSQL 9.2 and 9.3; 9.5 and later pass")]
		[ActiveIssue(6812, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42826]",
			Details = "Only the first UNION ALL branch is cut to the row's column. The row's first value also has no parentheses of its own, which is #6815. Measured on DB2 LUW")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6812")]
		// the issue reports a single Sql.Row setter on DuckDB, DB2 and PostgreSQL 9.2; 9.3 fails alike, and the other providers are controls.
		// Informix is out: one reported run did not finish
		public void UnionAllSubqueryReadByRowSetter([IncludeDataSources(true, TestProvName.AllSQLiteBase, ProviderName.DuckDB, TestProvName.AllDB2, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllFirebird5Plus)] string context)
		{
			using var db       = GetDataContext(context);
			using var bookings = db.CreateLocalTable(UnionBookings);
			using var shows    = db.CreateLocalTable(UnionShows);
			using var events   = db.CreateLocalTable(UnionEvents);

			bookings
				.Set(
					b => Sql.Row(b.Name, b.Venue),
					b => (
						shows
							.Select(x => new { x.Name, x.Venue })
							.UnionAll(
								from s in shows
								from ev in events.InnerJoin(e => b.ShowId == e.Id)
								select new { s.Name, s.Venue }
							)
							.Select(s => Sql.Row(s.Name, s.Venue))
					)
					.Single())
				.Update();

			DumpRowBookings(bookings)
				.ShouldBe(["42:show:hall", "43:show:hall"]);
		}

		[ActiveIssue(6664, Configuration = TestProvName.AllSQLite, SkipForLinqService = true, ErrorMessage = "2 columns assigned 1 values",
			Details = "The column read twice is selected once; measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6664, Configuration = TestProvName.AllPostgreSQL95Plus, SkipForLinqService = true, ErrorMessage = "number of columns does not match number of values",
			Details = "The column read twice is selected once; measured on PostgreSQL 18")]
		[ActiveIssue(6664, Configurations = [TestProvName.AllSQLite, TestProvName.AllPostgreSQL95Plus], SkipForNonLinqService = true, ErrorMessage = "Arity of row expression and subquery do not match",
			Details = "Remote: the same query fails while the server builds the SQL; measured on SQLite and PostgreSQL 18")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6664")]
		// SQLite and PostgreSQL 9.5+ take a row setter from a sub-query; Oracle and DB2 do too, pass and are the control
		public void UpdateSetRowReadingOneColumnTwice([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL95Plus, TestProvName.AllOracle, TestProvName.AllDB2)] string context)
		{
			using var db = GetDataContext(context);

			using var bookings = db.CreateLocalTable(
			[
				new RowUpdateBooking { Id = 42, Name = "old", Venue = "old", ShowId = 1 },
			]);

			using var shows = db.CreateLocalTable(
			[
				new RowUpdateShow { Name = "show", Venue = "hall" },
			]);

			bookings
				.Where(b => b.Id == 42)
				.Set(
					b => Sql.Row(b.Name, b.Venue),
					b => shows
						.Select(s => Sql.Row(s.Name, s.Name))
						.Single())
				.Update();

			var record = bookings.Single();

			record.Name.ShouldBe("show");
			record.Venue.ShouldBe("show");
		}

		[Table]
		sealed class RowUpdateKeyedShow
		{
			[PrimaryKey] public int     Id    { get; set; }
			[Column    ] public string? Name  { get; set; }
			[Column    ] public string? Venue { get; set; }
		}

		static readonly RowUpdateBooking[] KeyedBookings =
		[
			new RowUpdateBooking { Id = 42, Name = "old", Venue = "old", ShowId = 1   },
			new RowUpdateBooking { Id = 43, Name = "old", Venue = "old", ShowId = 100 },
		];

		static readonly RowUpdateKeyedShow[] KeyedShows = [new RowUpdateKeyedShow { Id = 1, Name = "show", Venue = "hall" }];

		[ActiveIssue(6813, Configurations = [TestProvName.AllOracle12Plus, ProviderName.DB2], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"42:-:old\", \"43:show:old\"]{1}but was",
			Details = "The booking without a match gets NULL in Venue instead of keeping its own value. Measured on Oracle 12, 18, 19, 21 and 23 (managed client) and DB2 LUW; the other Oracle clients are not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6813")]
		// the issue reports Oracle 12 and DB2; SQLite and DuckDB are its unaffected controls
		public void UpdateRowFromOwnQueryKeepsTargetValueWithoutMatch([IncludeDataSources(true, TestProvName.AllOracle12Plus, TestProvName.AllDB2, TestProvName.AllSQLiteBase, ProviderName.DuckDB)] string context)
		{
			using var db       = GetDataContext(context);
			using var bookings = db.CreateLocalTable(KeyedBookings);
			using var shows    = db.CreateLocalTable(KeyedShows);

			var query =
				from b in bookings
				let r = shows
					.Where(s => s.Id + 99 == b.ShowId)
					.Select(s => new { s.Name, s.Venue })
					.SingleOrDefault()
				select new { b, r };

			query
				.Set(
					x => Sql.Row(x.b.Name, x.b.Venue),
					x => (
						from s in shows
						where s.Id == 1
						select Sql.Row(x.r!.Name, x.b.Venue)
					)
					.Single())
				.Update();

			DumpRowBookings(bookings)
				.ShouldBe(["42:-:old", "43:show:old"]);
		}

		[ActiveIssue(6814, Configuration = TestProvName.AllOracle12Plus, ErrorMessage = "ORA-00904: \"S_1\".\"Name\": invalid identifier",
			Details = "A derived table in the SET sub-query reads the table joined next to it. Measured on Oracle 12, 18, 19, 21 and 23 (managed client); the other Oracle clients are not measured")]
		[ActiveIssue(6814, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42704]",
			Details = "The same SQL as on Oracle: s_1.Name is an undefined name. Measured on DB2 LUW")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6814")]
		// the issue reports Oracle 12 and DB2; SQLite and DuckDB are its unaffected controls
		public void UpdateRowFromOwnQueryWithJoinedValueAndConstant([IncludeDataSources(true, TestProvName.AllOracle12Plus, TestProvName.AllDB2, TestProvName.AllSQLiteBase, ProviderName.DuckDB)] string context)
		{
			using var db       = GetDataContext(context);
			using var bookings = db.CreateLocalTable(KeyedBookings);
			using var shows    = db.CreateLocalTable(KeyedShows);

			var query =
				from b in bookings
				let r = shows
					.Where(s => s.Id + 99 == b.ShowId)
					.Select(s => new { s.Name, s.Venue })
					.SingleOrDefault()
				select new { b, r };

			query
				.Set(
					x => Sql.Row(x.b.Name, x.b.Venue),
					x => (
						from s in shows
						where s.Id == 1
						select Sql.Row(x.r!.Name, (string?)"none")
					)
					.Single())
				.Update();

			DumpRowBookings(bookings)
				.ShouldBe(["42:-:none", "43:show:none"]);
		}

		[ActiveIssue(6815, Configuration = TestProvName.AllSQLiteBase, ErrorMessage = "2 columns assigned 1 values",
			Details = "The sub-query that is the row's first value has no parentheses of its own in SET. Measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6815, Configuration = TestProvName.AllPostgreSQL95Plus, ErrorMessage = "LIMIT #,# syntax is not supported",
			Details = "The same SET as on SQLite. Measured on PostgreSQL 9.5, 18 and 19; 10 to 17 are not measured")]
		[ActiveIssue(6815, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Parser Error: errhint NOT IMPLEMENTED",
			Details = "The same SET as on SQLite. Measured on DuckDB")]
		[ActiveIssue(6815, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42601]",
			Details = "The same SET as on SQLite. Measured on DB2 LUW")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6815")]
		// the providers of the issue's table; Oracle 12 runs this form by that report and is the control
		public void UpdateRowWithSubqueryAsFirstValue([IncludeDataSources(true, TestProvName.AllSQLiteBase, TestProvName.AllPostgreSQL95Plus, ProviderName.DuckDB, TestProvName.AllDB2, TestProvName.AllOracle12Plus)] string context)
		{
			using var db       = GetDataContext(context);
			using var bookings = db.CreateLocalTable(KeyedBookings);
			using var shows    = db.CreateLocalTable(KeyedShows);

			bookings
				.Set(
					b => Sql.Row(b.Name, b.Venue),
					b => Sql.Row(
						shows
							.Where(s => s.Id + 99 == b.ShowId)
							.Select(s => s.Name)
							.FirstOrDefault(),
						(string?)"none"))
				.Update();

			DumpRowBookings(bookings)
				.ShouldBe(["42:-:none", "43:show:none"]);
		}

		[ActiveIssue(6815, Configuration = TestProvName.AllSQLiteBase, ErrorMessage = "row value misused",
			Details = "The sub-query that is the row's first value has no parentheses of its own in WHERE. Measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6815, Configuration = TestProvName.AllPostgreSQL95Plus, ErrorMessage = "LIMIT #,# syntax is not supported",
			Details = "The same WHERE as on SQLite. Measured on PostgreSQL 9.5, 18 and 19; 10 to 17 are not measured")]
		[ActiveIssue(6815, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42601]",
			Details = "The same WHERE as on SQLite. Measured on DB2 LUW")]
		[ActiveIssue(6815, Configuration = TestProvName.AllOracle12Plus, ErrorMessage = "ORA-00936: missing expression",
			Details = "The same WHERE as on SQLite, limited by ROWNUM. Measured on Oracle 12, 18, 19, 21 and 23 (managed client); the other Oracle clients are not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6815")]
		// the providers of the issue's table; DuckDB runs this form by that report and is the control
		public void WhereRowWithSubqueryAsFirstValue([IncludeDataSources(true, TestProvName.AllSQLiteBase, TestProvName.AllPostgreSQL95Plus, ProviderName.DuckDB, TestProvName.AllDB2, TestProvName.AllOracle12Plus)] string context)
		{
			using var db       = GetDataContext(context);
			using var bookings = db.CreateLocalTable(KeyedBookings);
			using var shows    = db.CreateLocalTable(KeyedShows);

			bookings
				.Where(b => Sql.Row(shows.Where(s => s.Id + 99 == b.ShowId).Select(s => s.Name).FirstOrDefault(), b.Id) == Sql.Row("show", 43))
				.Set(b => b.Venue, "hit")
				.Update();

			DumpRowBookings(bookings)
				.ShouldBe(["42:old:old", "43:old:hit"]);
		}

		[ActiveIssue(6815, Configuration = TestProvName.AllSQLiteBase, ErrorMessage = "near \",\": syntax error",
			Details = "The UNION ALL sub-query that is the row's first value has no parentheses of its own in SET. Measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6815, Configurations = [TestProvName.AllDuckDB, TestProvName.AllPostgreSQL95Plus], ErrorMessage = "syntax error at or near \",\"",
			Details = "The same SET as on SQLite. Measured on DuckDB and PostgreSQL 9.5, 18 and 19; PostgreSQL 10 to 17 are not measured")]
		[ActiveIssue(6815, Configuration = ProviderName.DB2, ErrorMessage = "ERROR [42601]",
			Details = "The same SET as on SQLite. Measured on DB2 LUW")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6815")]
		// the issue reports a UNION ALL first value on SQLite and DuckDB; the others are the providers of its table. Oracle 12+ runs it and is the control
		public void UpdateRowWithUnionSubqueryAsFirstValue([IncludeDataSources(true, TestProvName.AllSQLiteBase, TestProvName.AllPostgreSQL95Plus, ProviderName.DuckDB, TestProvName.AllDB2, TestProvName.AllOracle12Plus)] string context)
		{
			using var db       = GetDataContext(context);
			using var bookings = db.CreateLocalTable(KeyedBookings);
			using var shows    = db.CreateLocalTable(KeyedShows);

			// the second branch matches no booking
			bookings
				.Set(
					b => Sql.Row(b.Name, b.Venue),
					b => Sql.Row(
						shows
							.Where(s => s.Id + 99 == b.ShowId)
							.Select(s => s.Name)
							.UnionAll(
								shows
									.Where(s => s.Id + 999 == b.ShowId)
									.Select(s => s.Name))
							.SingleOrDefault(),
						(string?)"none"))
				.Update();

			DumpRowBookings(bookings)
				.ShouldBe(["42:-:none", "43:show:none"]);
		}

		[ActiveIssue(6816, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"42:-:-\", \"43:-:-\"]{1}but was",
			Details = "Both bookings get the constant in Venue, although the row's query returns nothing. Measured on SQLite.MS, SQLite.Classic, DuckDB, PostgreSQL 9.5, 18 and 19, DB2 LUW, and Oracle 12, 18, 19, 21 and 23 (managed client)")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6816")]
		// the providers the issue measured; all of them are reported affected, so there is no control
		public void UpdateRowFromEmptyQueryStoresNoConstant([IncludeDataSources(true, TestProvName.AllSQLiteBase, ProviderName.DuckDB, TestProvName.AllPostgreSQL95Plus, TestProvName.AllDB2, TestProvName.AllOracle12Plus)] string context)
		{
			using var db       = GetDataContext(context);
			using var bookings = db.CreateLocalTable(KeyedBookings);
			using var shows    = db.CreateLocalTable(KeyedShows);

			// no show has Id > ShowId
			bookings
				.Set(
					b => Sql.Row(b.Name, b.Venue),
					b => (
						from s in shows
						where s.Id > b.ShowId
						select Sql.Row(s.Name, (string?)"none")
					)
					.SingleOrDefault())
				.Update();

			DumpRowBookings(bookings)
				.ShouldBe(["42:-:-", "43:-:-"]);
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

		[ActiveIssue(6422, Configurations = [TestProvName.AllDuckDB, TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllFirebird, TestProvName.AllOracle12Plus, TestProvName.AllDB2], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}null{1}but was",
			Details = "Coalesced row setter folds the LEFT JOIN condition below Take(1), so a non-matching row gets the top bid; measured on DuckDB, SQLite, PostgreSQL 9.2, 9.3 and 18, Firebird 2.5, 3 and 5, DB2 and Oracle 19")]
		[ActiveIssue(6422, Configuration = TestProvName.AllOracle11, ErrorMessage = "ORA-00904: \"MEMBER_1\".\"Name\": invalid identifier",
			Details = "The folded LEFT JOIN condition lands inside the ROWNUM wrapper, out of reach of the outer alias; measured on Oracle 11 Managed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6422")]
		// the providers of the issue, plus DuckDB; all measured affected, so there is no control
		public void UpdateFromLeftJoinTakeOneCoalescedSettersKeepOnCondition([IncludeDataSources(true, TestProvName.AllDuckDB, TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllOracle, TestProvName.AllDB2, TestProvName.AllFirebird)] string context)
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

		// The refusals of UpdateFromSubqueryRowFirst.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSqlServer, TestProvName.AllMySql80, TestProvName.AllAccessLibRed], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		[ThrowsRequiredOuterJoins(TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllNativeAccess)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		[ThrowsForProvider("Oracle.ManagedDataAccess.Client.OracleException", ProviderName.Oracle11Managed, ErrorMessage = "ORA-00904")]
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", ProviderName.DB2, ErrorMessage = "SQL0204N")]
		[ThrowsForProvider("AdoNetCore.AseClient.AseException", ProviderName.SybaseManaged, ErrorMessage = "Incorrect syntax near the keyword 'TOP'")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "feature not supported: subqueries with TOP/LIMIT clauses")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "feature not supported: subqueries with TOP/LIMIT clauses")]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "Column references are not allowed without FROM")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromSubqueryRowFirstOrDefault([DataSources(false)] string context)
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

				case string when context.IsAnyOf(TestProvName.AllPostgreSQL95Plus):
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

				// PostgreSQL before 9.5 and DuckDB fall through: FlattenRowConstructors repeats the sub-query per setter.
				// Informix/Firebird5 fall through: both now build valid SQL (FlattenRowConstructors
				// puts the row subquery's OUTER joins inside per-setter scalar subqueries, which both
				// accept), but their shapes differ enough that a shape assertion isn't meaningful here.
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
		sealed class UpdateRowFlagTarget
		{
			[PrimaryKey] public int     Id      { get; set; }
			[Column]     public int     Code    { get; set; }
			[Column]     public bool    Fatal   { get; set; }
			[Column]     public bool    Skip    { get; set; }
			[Column]     public string? Message { get; set; }
		}

		[Table]
		sealed class UpdateRowFlagSource
		{
			[PrimaryKey] public int Id   { get; set; }
			[Column]     public int Code { get; set; }
		}

		// Codes 1 and 3 have a source row (two for code 1), code 2 has none. Under the found / not-found setters every column
		// of every row changes; the Id > 10 / Id < 11 setters leave row 3's Fatal and Skip as seeded.
		static readonly UpdateRowFlagTarget[] FlagTargets =
		[
			new UpdateRowFlagTarget { Id = 1, Code = 1, Fatal = true,  Skip = false, Message = "stale" },
			new UpdateRowFlagTarget { Id = 2, Code = 2, Fatal = false, Skip = true,  Message = null    },
			new UpdateRowFlagTarget { Id = 3, Code = 3, Fatal = true,  Skip = false, Message = "stale" },
		];

		static readonly UpdateRowFlagSource[] FlagSources =
		[
			new UpdateRowFlagSource { Id = 10, Code = 1 },
			new UpdateRowFlagSource { Id = 11, Code = 1 },
			new UpdateRowFlagSource { Id = 12, Code = 3 },
		];

		static string[] DumpFlagTargets(ITable<UpdateRowFlagTarget> targets)
		{
			return targets
				.ToList()
				.OrderBy(t => t.Id)
				.Select(t => $"{t.Id}:{t.Fatal}:{t.Skip}:{t.Message ?? "-"}")
				.ToArray();
		}

		// Scalar setters that each read one column of a `let` over a FROM-less query with a correlated
		// `Take(1).DefaultIfEmpty()`. Its own join reads the UPDATE target, so it is not lifted into SET where the provider
		// cannot run that: Oracle 11 and Sybase then refuse the APPLY, YDB and ClickHouse the correlation, and the SAP HANA
		// server the nested LATERAL. The SQL CE server rejects any sub-query in SET; Access rejects the UPDATE itself.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6531")]
		[ThrowsRequiredOuterJoins(TestProvName.AllOracle11, TestProvName.AllSybase)]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "feature not supported: nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "feature not supported: nested LATERAL")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Operation must use an updateable query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Operation must use an updateable query")]
		public void UpdateFromScalarSettersSharingCorrelatedTakeSubquery([DataSources] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(FlagTargets);
			using var sources = db.CreateLocalTable(FlagSources);

			var query =
				from t in targets
				let r = (
					from _ in db.SelectQuery(() => 1)
					from s in sources
						.Where(s => s.Code == t.Code)
						.Take(1)
						.DefaultIfEmpty()
					let found = Sql.ToNullable(s.Id) != null
					select new
					{
						Fatal   = found ? false : true,
						Skip    = found ? true : false,
						Message = found ? null : "Duplicate found",
					}
				)
				.Single()
				select new { t, r };

			query.Update(x => x.t, x => new UpdateRowFlagTarget { Fatal = x.r.Fatal, Skip = x.r.Skip, Message = x.r.Message });

			DumpFlagTargets(targets)
				.ShouldBe(["1:False:True:-", "2:True:False:Duplicate found", "3:False:True:-"]);
		}

		// Two setters read columns of the `let`, a third reads an expression over another of its columns, so the two cannot
		// be lifted into SET alone. Unlifted, the `let` stays an APPLY: Oracle 11, DB2, MariaDB, MySQL 5.7, Sybase and the
		// Microsoft Access drivers refuse it, YDB and ClickHouse refuse the correlation, the SQL CE server rejects the
		// sub-query in SET, and the Informix server the target column linq2db's Informix fallback reads inside a derived table.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6531")]
		[ThrowsRequiredOuterJoins(TestProvName.AllOracle11, TestProvName.AllDB2, TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllSybase, TestProvName.AllNativeAccess)]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", TestProvName.AllInformix, ErrorMessage = "Column (code) not found")]
		public void UpdateFromScalarSettersSharingSubqueryWithDerivedSetter([DataSources] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(FlagTargets);
			using var sources = db.CreateLocalTable(FlagSources);

			var query =
				from t in targets
				let r = (
					from c in db.SelectQuery(() => t.Code)
					from s in sources.LeftJoin(s => s.Code == c && s.Id != 11)
					select new
					{
						Fatal = s.Id > 10,
						Skip  = s.Id < 11,
						Size  = s.Id > 10 ? "large" : "small",
					}
				)
				.Single()
				where t.Code != 2
				select new { t, r };

			query.Update(x => x.t, x => new UpdateRowFlagTarget { Fatal = x.r.Fatal, Skip = x.r.Skip, Message = x.r.Size + "!" });

			DumpFlagTargets(targets)
				.ShouldBe(["1:False:True:small!", "2:False:True:-", "3:True:False:large!"]);
		}

		// Two setters read columns of the `let`, the UPDATE's WHERE reads another of its columns, so the two cannot be
		// lifted into SET alone. Unlifted, the WHERE keeps the `let` an APPLY: SQLite, PostgreSQL 9.2, Oracle 11, DB2,
		// Informix, MariaDB, MySQL 5.7, Sybase, Firebird before 4 and the Microsoft Access drivers refuse it, YDB and
		// ClickHouse refuse the correlation, the SAP HANA server the correlated projection, and the SQL CE server the
		// sub-query in SET.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6531")]
		[ThrowsRequiredOuterJoins(TestProvName.AllSQLite, ProviderName.PostgreSQL92, TestProvName.AllOracle11, TestProvName.AllDB2, TestProvName.AllInformix, TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllSybase, TestProvName.AllFirebirdLess4, TestProvName.AllNativeAccess)]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "feature not supported: correlated projection in LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "feature not supported: correlated projection in LATERAL")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromScalarSettersSharingSubqueryFilteredByItsColumn([DataSources] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(FlagTargets);
			using var sources = db.CreateLocalTable(FlagSources);

			var query =
				from t in targets
				let r = (
					from c in db.SelectQuery(() => t.Code)
					from s in sources.LeftJoin(s => s.Code == c && s.Id != 11)
					select new
					{
						Fatal = s.Id > 10,
						Skip  = s.Id < 11,
						Size  = s.Id > 10 ? "large" : "small",
					}
				)
				.Single()
				where t.Code != 2 && r.Size != "none"
				select new { t, r };

			query.Update(x => x.t, x => new UpdateRowFlagTarget { Fatal = x.r.Fatal, Skip = x.r.Skip });

			DumpFlagTargets(targets)
				.ShouldBe(["1:False:True:stale", "2:False:True:-", "3:True:False:stale"]);
		}

		// Two `let`s, each read by two setters, where the second reads a column of the first. The first cannot be lifted
		// into SET while the second reads it, whichever group of setters comes first. Unlifted, it stays an APPLY: SQLite,
		// PostgreSQL 9.2, Oracle 11, DB2, MariaDB, MySQL 5.7, Sybase and the Microsoft Access drivers refuse it, YDB and
		// ClickHouse refuse the correlation, the SQL CE server the sub-query in SET, and the Informix server the target
		// column linq2db's Informix fallback reads inside a derived table. ThrowsCannotBeConverted lists the providers whose
		// error names no reason when the reader's setters come first.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6531")]
		[ThrowsRequiredOuterJoins(TestProvName.AllSQLite, ProviderName.PostgreSQL92)]
		[ThrowsCannotBeConverted(TestProvName.AllOracle11, TestProvName.AllDB2, TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllSybase, TestProvName.AllNativeAccess, TestProvName.AllClickHouse, TestProvName.AllYdb)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", TestProvName.AllInformix, ErrorMessage = "Column (code) not found")]
		public void UpdateFromScalarSettersSharingSubqueryReadByAnother([DataSources] string context, [Values] bool readerFirst)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(FlagTargets);
			using var sources = db.CreateLocalTable(FlagSources);

			var query =
				from t in targets
				let r1 = (
					from c in db.SelectQuery(() => t.Code)
					from s in sources.LeftJoin(s => s.Code == c && s.Id != 11)
					select new
					{
						Fatal = s.Id > 10,
						Skip  = s.Id < 11,
						SrcId = (int?)s.Id,
					}
				)
				.Single()
				let r2 = (
					from c in db.SelectQuery(() => r1.SrcId)
					from s in sources.LeftJoin(s => s.Id == c)
					select new
					{
						Message = s.Code > 2 ? "large" : "small",
						Code    = s.Code,
					}
				)
				.Single()
				where t.Code != 2
				select new { t, r1, r2 };

			var update = readerFirst
				? query
					.Set(x => x.t.Message, x => x.r2.Message)
					.Set(x => x.t.Code,    x => x.r2.Code)
					.Set(x => x.t.Fatal,   x => x.r1.Fatal)
					.Set(x => x.t.Skip,    x => x.r1.Skip)
				: query
					.Set(x => x.t.Fatal,   x => x.r1.Fatal)
					.Set(x => x.t.Skip,    x => x.r1.Skip)
					.Set(x => x.t.Message, x => x.r2.Message)
					.Set(x => x.t.Code,    x => x.r2.Code);

			update.Update();

			DumpFlagTargets(targets)
				.ShouldBe(["1:False:True:small", "2:False:True:-", "3:True:False:large"]);
		}

		// The same two `let`s, where the UPDATE's WHERE reads the first one, so Oracle 12+ takes the EXISTS form. The refusals
		// are those of UpdateFromScalarSettersSharingSubqueryFilteredByItsColumn, whose WHERE reads its only `let`.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6531")]
		[ThrowsRequiredOuterJoins(TestProvName.AllSQLite, ProviderName.PostgreSQL92, TestProvName.AllOracle11, TestProvName.AllDB2, TestProvName.AllInformix, TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllSybase, TestProvName.AllFirebirdLess4, TestProvName.AllNativeAccess)]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "feature not supported: correlated projection in LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "feature not supported: correlated projection in LATERAL")]
		public void UpdateFromScalarSettersSharingSubqueryReadingFilterSubquery([DataSources] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(FlagTargets);
			using var sources = db.CreateLocalTable(FlagSources);

			var query =
				from t in targets
				let r1 = (
					from c in db.SelectQuery(() => t.Code)
					from s in sources.LeftJoin(s => s.Code == c && s.Id != 11)
					select new
					{
						Fatal = s.Id > 10,
						SrcId = (int?)s.Id,
					}
				)
				.Single()
				let r2 = (
					from c in db.SelectQuery(() => r1.SrcId)
					from s in sources.LeftJoin(s => s.Id == c)
					select new
					{
						Message = s.Code > 2 ? "large" : "small",
						Code    = s.Code,
					}
				)
				.Single()
				where r1.SrcId != null
				select new { t, r1, r2 };

			query.Update(x => x.t, x => new UpdateRowFlagTarget { Message = x.r2.Message, Code = x.r2.Code, Fatal = x.r1.Fatal });

			DumpFlagTargets(targets)
				.ShouldBe(["1:False:False:small", "2:False:True:-", "3:True:False:large"]);
		}

		// A second source next to a row setter whose sub-query starts from a table and reads the target in a LEFT JOIN.
		// Expanded into one sub-query per column, the sub-query must not stay behind as a join: the UPDATE's FROM cannot
		// read the target on PostgreSQL before 9.5 and DuckDB. SQL Server, MySQL 8 and LibRed cannot put a row on the left of
		// SET, MySQL 5.7, MariaDB and the Microsoft Access drivers cannot translate the APPLY, and YDB and ClickHouse the
		// correlation. The Oracle 11 server does not see the target's column inside the sub-query, and the SQL CE server
		// rejects any sub-query in SET.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6553")]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSqlServer, TestProvName.AllMySql80, TestProvName.AllAccessLibRed], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		[ThrowsRequiredOuterJoins(TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllNativeAccess)]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("Oracle.ManagedDataAccess.Client.OracleException", ProviderName.Oracle11Managed, ErrorMessage = "ORA-00904")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromSubqueryRowWithSecondSource([DataSources] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(FlagTargets);
			using var sources = db.CreateLocalTable(FlagSources);

			var query =
				from t in targets
				from j in sources.InnerJoin(j => j.Code == t.Code && j.Id != 11)
				select new { t, j };

			query
				.Set(
					x => Sql.Row(x.t.Message, x.t.Code),
					x => (
						from s in sources
						from k in sources.LeftJoin(k => k.Code == x.t.Code && k.Id != 11)
						where s.Id == 10
						select Sql.Row(k.Id > 11 ? "large" : "small", s.Code)
					)
					.Single())
				.Set(x => x.t.Skip, x => x.j.Id > 11)
				.Update();

			DumpFlagTargets(targets)
				.ShouldBe(["1:True:False:small", "2:False:True:-", "3:True:True:large"]);
		}

		// Two setters read columns of the `let`, the OUTPUT clause reads another of its columns, so the two cannot be
		// lifted into SET alone. The providers UpdateWithOutputTests runs a multi-row OUTPUT of source expressions on
		// (FeatureUpdateOutputWithoutOldMultipleWithExpressions, which leaves out YDB). The DuckDB server refuses a
		// RETURNING that reads a joined table.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6531")]
		[ThrowsForProvider("DuckDB.NET.Data.DuckDBException", TestProvName.AllDuckDB, ErrorMessage = "Referenced table")]
		[ActiveIssue(6554, Configuration = TestProvName.AllFirebird5Plus, SkipForLinqService = true, ErrorMessage = "Table not found")]
		[ActiveIssue(6554, Configuration = TestProvName.AllFirebird5Plus, SkipForNonLinqService = true, ErrorMessage = "was not present in the dictionary")]
		public void UpdateWithOutputFromScalarSettersSharingSubquery([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllFirebird5Plus, TestProvName.AllPostgreSQL, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(FlagTargets);
			using var sources = db.CreateLocalTable(FlagSources);

			var query =
				from t in targets
				let r = (
					from c in db.SelectQuery(() => t.Code)
					from s in sources.LeftJoin(s => s.Code == c && s.Id != 11)
					select new
					{
						Fatal = s.Id > 10,
						Skip  = s.Id < 11,
						Size  = s.Id > 10 ? "large" : "small",
					}
				)
				.Single()
				where t.Code != 2
				select new { t, r };

			query
				.UpdateWithOutput(
					x => x.t,
					x => new UpdateRowFlagTarget { Fatal = x.r.Fatal, Skip = x.r.Skip },
					(x, deleted, inserted) => new { inserted.Id, x.r.Size })
				.OrderBy(o => o.Id)
				.Select(o => $"{o.Id}:{o.Size}")
				.ToArray()
				.ShouldBe(["1:small", "3:large"]);

			DumpFlagTargets(targets)
				.ShouldBe(["1:False:True:stale", "2:False:True:-", "3:True:False:stale"]);
		}

		// Scalar setters over the shape of UpdateFromSubqueryRowCorrelatedValues: the sub-query's own LEFT JOIN
		// condition reads the UPDATE target. ClickHouse refuses a correlated UPDATE, YDB the correlation, and the SQL CE
		// server the sub-query in SET.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6531")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromScalarSettersSharingCorrelatedJoinSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			using var sourceTable = db.CreateLocalTable(
			[
				new UpdateSubquerySourceTable { Id = 1, FirstName = "FirstTooth",  LastName = "FirstFairy"  },
				new UpdateSubquerySourceTable { Id = 2, FirstName = "SecondTooth", LastName = "SecondFairy" },
				new UpdateSubquerySourceTable { Id = 3, FirstName = "ThirdTooth",  LastName = "ThirdFairy"  }
			]);

			var query =
				from x in sourceTable
				let r = (
					from s in db.SelectQuery(() => 1)
					from canChange in sourceTable
						.Where(t => t.Id == x.Id + 1)
						.DefaultIfEmpty()
					select new
					{
						FirstName = canChange != null ? canChange.FirstName : x.FirstName,
						LastName  = canChange != null ? canChange.LastName  : x.LastName,
					}
				)
				.Single()
				where x.Id == 1
				select new { x, r };

			query.Update(q => q.x, q => new UpdateSubquerySourceTable { FirstName = q.r.FirstName, LastName = q.r.LastName });

			// PostgreSQL still coalesces the two setters, so its remote case is the one that serializes the dropped projection.
			if (context.IsAnyOf(TestProvName.AllPostgreSQL95Plus))
				LastQuery!.ShouldContain("(\"FirstName\", \"LastName\") =");

			sourceTable
				.ToList()
				.OrderBy(x => x.Id)
				.Select(x => $"{x.Id}:{x.FirstName}:{x.LastName}")
				.ToArray()
				.ShouldBe(["1:SecondTooth:SecondFairy", "2:SecondTooth:SecondFairy", "3:ThirdTooth:ThirdFairy"]);
		}

		// The same `let`, read by one row setter. SAP HANA's server rejects the lifted sub-query's correlated join, and the
		// SQL CE server the sub-query in SET. SQL Server, MySQL, MariaDB and Access have no row setter, Sybase no row
		// value, ClickHouse no correlated UPDATE, and YDB refuses the correlation.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6531")]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllAccess, TestProvName.AllMySql, TestProvName.AllSqlServer], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = "Sql.Row(...) cannot be top level expression.")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "invalid identifier")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "invalid identifier")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromRowSetterReadingCorrelatedTakeSubquery([DataSources] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(FlagTargets);
			using var sources = db.CreateLocalTable(FlagSources);

			var query =
				from t in targets
				let r = (
					from _ in db.SelectQuery(() => 1)
					from s in sources
						.Where(s => s.Code == t.Code)
						.Take(1)
						.DefaultIfEmpty()
					let found = Sql.ToNullable(s.Id) != null
					select Sql.Row(found ? false : true, found ? true : false)
				)
				.Single()
				select new { t, r };

			query
				.Set(x => Sql.Row(x.t.Fatal, x.t.Skip), x => x.r)
				.Update();

			DumpFlagTargets(targets)
				.ShouldBe(["1:False:True:stale", "2:True:False:-", "3:False:True:stale"]);
		}

		[Table]
		sealed class UpdateRowKeylessTarget
		{
			[Column] public int Code   { get; set; }
			[Column] public int Value1 { get; set; }
			[Column] public int Value2 { get; set; }
		}

		// Two equal rows: an UPDATE that joins the target to itself by all its columns fails on them.
		static readonly UpdateRowKeylessTarget[] KeylessTargets =
		[
			new UpdateRowKeylessTarget { Code = 1 },
			new UpdateRowKeylessTarget { Code = 1 },
			new UpdateRowKeylessTarget { Code = 3 },
		];

		static string[] DumpKeylessTargets(ITable<UpdateRowKeylessTarget> targets)
		{
			return targets
				.ToList()
				.OrderBy(t => t.Code)
				.Select(t => $"{t.Code}:{t.Value1}:{t.Value2}")
				.ToArray();
		}

		// The `let`'s own LEFT JOIN reads a target without a primary key. Oracle's flags refuse such a sub-query in a column,
		// but Oracle 12+ runs it in SET, so the two setters are still lifted there. Unlifted, the `let` stays an APPLY, which
		// Oracle 11, MariaDB, MySQL 5.7 and the Microsoft Access drivers refuse; ClickHouse refuses the correlation, and the
		// SQL CE server the sub-query in SET. YDB has no tables without a primary key.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6553")]
		[ThrowsRequiredOuterJoins(TestProvName.AllOracle11, TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllNativeAccess)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateKeylessTargetFromScalarSettersSharingJoinSubquery([DataSources(TestProvName.AllYdb)] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(KeylessTargets);
			using var sources = db.CreateLocalTable(FlagSources);

			var query =
				from t in targets
				let r = (
					from c in db.SelectQuery(() => 1)
					from s in sources.LeftJoin(s => s.Code == t.Code && s.Id != 11)
					select new { Id = (int?)s.Id ?? -1, Code = (int?)s.Code ?? -1 }
				)
				.Single()
				select new { t, r };

			query.Update(x => x.t, x => new UpdateRowKeylessTarget { Value1 = x.r.Id, Value2 = x.r.Code });

			DumpKeylessTargets(targets)
				.ShouldBe(["1:10:1", "1:10:1", "3:12:3"]);
		}

		// The same target under a limited `let`. Informix's flags refuse one in a column, but its server runs it in SET. Sybase
		// refuses both forms, ClickHouse a correlated UPDATE, and the SQL CE server the sub-query in SET; Access rejects the
		// UPDATE itself.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6553")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Operation must use an updateable query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Operation must use an updateable query")]
		// YDB has no tables without a primary key.
		public void UpdateKeylessTargetFromScalarSettersSharingTakeSubquery([DataSources(TestProvName.AllYdb)] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(KeylessTargets);
			using var sources = db.CreateLocalTable(FlagSources);

			var query =
				from t in targets
				let r = sources
					.Where(s => s.Id > 11)
					.Select(s => new { s.Id, s.Code })
					.FirstOrDefault()
				select new { t, r };

			query.Update(x => x.t, x => new UpdateRowKeylessTarget { Value1 = x.r!.Id, Value2 = x.r.Code });

			DumpKeylessTargets(targets)
				.ShouldBe(["1:12:3", "1:12:3", "3:12:3"]);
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
		// it must not become a plain LEFT JOIN referencing them out of scope. SQL Server, MySQL, MariaDB and Access cannot
		// put a row on the left of SET, YDB cannot join the sub-query without a condition, and ClickHouse cannot run a
		// correlated UPDATE. The SQL CE server rejects any sub-query in SET.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6326")]
		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSqlServer, TestProvName.AllMySql, TestProvName.AllMariaDB, TestProvName.AllAccess], ErrorMessage = ErrorHelper.Error_SqlRow_in_Update)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		public void UpdateFromSubqueryRowCorrelatedSelectQuery([DataSources(false)] string context)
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

			// both columns read `error`: the comparison is computed once, in the APPLY, where the provider has APPLY and a row SET
			if (!context.IsRemote())
			{
				var sql = ((DataConnection)db).LastQuery!;

				if (context.IsAnyOf(TestProvName.AllSQLite, TestProvName.AllFirebird5Plus))
				{
					sql.ShouldNotContainAny("APPLY", "LATERAL");
				}
				else if (context.IsAnyOf(TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL95Plus))
				{
					var applies = sql.Split(["APPLY", "LATERAL"], StringSplitOptions.None).Length - 1;

					applies.ShouldBe(1);
					sql.ShouldContain("Field2", Exactly.Times(2));
				}
			}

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
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		// The SQL is counted per provider: a row SET on Oracle 12+, PostgreSQL 9.5+ and SQLite, one sub-query per column on
		// Firebird 5, PostgreSQL before 9.5 and DuckDB; Informix rows only.
		public void UpdateFromSubqueryRowLetOverApplyIsNotCopied([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL, TestProvName.AllInformix, TestProvName.AllFirebird5Plus, TestProvName.AllDuckDB)] string context)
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
				LastQuery!.ShouldContain(nameof(UpdateRowDupSearch), Exactly.Times(context.IsAnyOf(TestProvName.AllFirebird, TestProvName.AllPostgreSQL93Minus, TestProvName.AllDuckDB) ? 3 : 1));

			DumpDupTargets(targets)
				.ShouldBe(["1:1:False:True:-", "2:2:True:False:Duplicate found", "3:3:False:True:-"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		// The SQL is counted per provider, as in UpdateFromSubqueryRowLetOverApplyIsNotCopied.
		public void UpdateFromSubqueryRowSelectQueryUsedTwiceIsNotCopied([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL, TestProvName.AllInformix, TestProvName.AllFirebird5Plus, TestProvName.AllDuckDB)] string context)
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
				LastQuery!.ShouldContain(nameof(UpdateRowDupSearch), Exactly.Times(context.IsAnyOf(TestProvName.AllFirebird, TestProvName.AllPostgreSQL93Minus, TestProvName.AllDuckDB) ? 2 : 1));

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
		// Access (ODBC, OleDb) rejects the subqueries in SET. The first `let` is the shape of #6531, so it is not lifted into SET where
		// the provider cannot run that: Oracle 11 and Sybase then refuse the APPLY, YDB and ClickHouse the correlation, and the SAP
		// HANA server the nested LATERAL. The SQL CE server rejects any sub-query in SET.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6338")]
		[ThrowsRequiredOuterJoins(TestProvName.AllOracle11, TestProvName.AllSybase)]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "feature not supported: nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "feature not supported: nested LATERAL")]
		[ThrowsForProvider("System.Data.SqlServerCe.SqlCeException", TestProvName.AllSqlCe, ErrorMessage = "There was an error parsing the query")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "updateable query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "updateable query")]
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
