using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Linq.Translation;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	public class DefaultIfEmptyTests : TestBase
	{
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void WithoutDefault([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse, TestProvName.AllInformix, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			var children = db.Child
				.Take(0)
				.DefaultIfEmpty()
				.ToList();

			children.Count.ShouldBe(1);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void WithDefault([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse, TestProvName.AllInformix, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			var defaultValue = new Child{ Parent1 = new Parent1()};

			var children = db.Child
				.Take(0)
				.DefaultIfEmpty(defaultValue)
				.ToList();

			children.Count.ShouldBe(1);

			children[0].Parent1.ShouldBeSameAs(defaultValue.Parent1);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllMySql57, TestProvName.AllOracle11, TestProvName.AllMariaDB, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void WithDefaultInSubquery([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				select new
				{
					Sum = p.Children.DefaultIfEmpty(new Child { ParentID = -100 })
						.Select(c => c.ParentID)
						.Sum()
				};

			AssertQuery(query);
		}

		[Test]
		public void WithDefaultInSelectMany([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children)
				from c in p.Children.DefaultIfEmpty(new Child { ChildID = -100 })
				select new { Parent = p.ParentID, Child = c }
				into s
				where s.Child.ChildID < 0
				select s;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6535")]
		public void DefaultIfEmptyCapturedValueWhereNull([DataSources(true)] string context)
		{
			int? local = 77;

			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => local)
					.DefaultIfEmpty()
				where v == null
				select new { c.ChildID };

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6539")]
		public void DefaultIfEmptyValueComputedFromOuterSourceIsNullOnMissingRow([DataSources(true)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => p.Value1 + 1)
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(query);
		}

		[ActiveIssue(6539, Configuration = TestProvName.AllSqlServerSystem, ErrorTypeName = "System.Data.SqlClient.SqlException", ErrorMessage = "The multi-part identifier \"p.ParentID\" could not be bound",
			Details = "The derived table references the outer source out of scope; measured on SqlServer.2022")]
		[ActiveIssue(6539, Configuration = TestProvName.AllSqlServerMS, ErrorTypeName = "Microsoft.Data.SqlClient.SqlException", ErrorMessage = "The multi-part identifier \"p.ParentID\" could not be bound",
			Details = "The derived table references the outer source out of scope; measured on SqlServer.2022 (System client), MS client CI-only")]
		[ActiveIssue(6539, Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "invalid reference to FROM-clause entry for table \"p\"",
			Details = "The derived table references the outer source out of scope; measured on PostgreSQL.18")]
		[ActiveIssue(6539, Configuration = TestProvName.AllSQLiteClassic, ErrorTypeName = "System.Data.SQLite.SQLiteException", ErrorMessage = "no such column: p.ParentID",
			Details = "The derived table references the outer source out of scope; measured on SQLite.Classic")]
		[ActiveIssue(6539, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "Microsoft.Data.Sqlite.SqliteException", ErrorMessage = "no such column: p.ParentID",
			Details = "The derived table references the outer source out of scope; measured on SQLite.MS")]
		[ActiveIssue(6539, Configuration = TestProvName.AllOracleManaged, ErrorTypeName = "Oracle.ManagedDataAccess.Client.OracleException", ErrorMessage = "ORA-00904: \"P\".\"ParentID\": invalid identifier",
			Details = "The derived table references the outer source out of scope; measured on Oracle.11.Managed")]
		[ActiveIssue(6539, Configuration = TestProvName.AllFirebird, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException", ErrorMessage = "Column unknown{0}p.ParentID",
			Details = "The derived table references the outer source out of scope; measured on Firebird.5")]
		[ActiveIssue(6539, Configuration = TestProvName.AllMySqlConnector, ErrorTypeName = "MySqlConnector.MySqlException", ErrorMessage = "Unknown column 'p.ParentID'",
			Details = "The derived table references the outer source out of scope; measured on MySqlConnector.8.0")]
		[ActiveIssue(6539, Configuration = TestProvName.AllAccessOleDb, ErrorTypeName = "System.Data.OleDb.OleDbException", ErrorMessage = "No value given for one or more required parameters",
			Details = "The derived table references the outer source out of scope, so Access reads it as a parameter; measured on Access.Ace.OleDb")]
		[ActiveIssue(6539, Configuration = TestProvName.AllSqlCe, ErrorTypeName = "System.Data.SqlServerCe.SqlCeException", ErrorMessage = "Node name (if any) = p,Column name = ParentID",
			Details = "The derived table references the outer source out of scope; measured on SqlCe")]
		[ActiveIssue(6539, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "42704",
			Details = "The derived table references the outer source out of scope (SQLSTATE 42704, undefined name); measured on DB2")]
		[ActiveIssue(6539, Configuration = TestProvName.AllSybase, ErrorTypeName = "AdoNetCore.AseClient.AseException", ErrorMessage = "The column prefix 'sub' does not match",
			Details = "The derived table references a prefix out of scope; measured on Sybase.Managed")]
		[ActiveIssue(6539, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "Type annotation",
			Details = "YDB rejects the generated projection at type annotation; measured on YDB")]
		[ActiveIssue(6539, Configuration = TestProvName.AllInformix, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "Column (parentid) not found in any table in the query",
			Details = "The derived table references the outer source out of scope; measured on CI: Informix.DB2")]
		[ActiveIssue(6539, Configuration = TestProvName.AllMySqlData, ErrorTypeName = "MySql.Data.MySqlClient.MySqlException", ErrorMessage = "Unknown column 'p.ParentID'",
			Details = "The derived table references the outer source out of scope; measured on CI: MySql.5.7, MySql.8.0")]
		[ActiveIssue(6539, Configuration = TestProvName.AllSapHana, ErrorMessage = "invalid column name: p.ParentID",
			Details = "The derived table references the outer source out of scope; measured on CI: SapHana.Native, SapHana.Odbc")]
		[ActiveIssue(6539, Configuration = TestProvName.AllAccessLibRed, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Column 'sub.ParentID' was not found",
			Details = "The derived table references the outer source out of scope; measured on CI: Access.LibRed.Accdb/Mdb")]
		[ActiveIssue(6539, Configuration = TestProvName.AllAccessOdbc, ErrorMessage = "Too few parameters. Expected 1",
			Details = "The derived table references the outer source out of scope, so Access reads it as a parameter; measured on CI: Access.Ace.Odbc, Access.Jet.Odbc")]
		[ActiveIssue(6539, Configuration = TestProvName.AllClickHouse, ErrorMessage = "Correlated subqueries are not supported in JOINs",
			Details = "The derived table references the outer source out of scope, which ClickHouse reads as a correlated join; measured on ClickHouse.Driver")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6539")]
		public void DefaultIfEmptyValueComputedFromOuterKeyStaysInScope([DataSources(true)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				from v in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => (int?)(p.ParentID * 2))
					.DefaultIfEmpty()
				select new { c.ChildID, V = v };

			AssertQuery(query);
		}

		[ActiveIssue(6628, ErrorMessage = "property Count equal to 17{0}But was:{1}16", Details = "The unmatched LEFT JOIN row is lost: the later source's != has no IS NULL arm; measured on every local provider that runs it")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6628")]
		// Native Access rejects the generated join ("JOIN expression not supported")
		public void NotEqualOnLeftJoinedMemberInLaterSourceKeepsUnmatchedRows([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				from p2 in db.Parent.Where(p2 => p2.ParentID == p.ParentID && c.ChildID != 11)
				select new { p2.ParentID, ChildID = (int?)c.ChildID };

			// not AssertQuery: LINQ to Objects throws on the member of a missing child, the database reads it as NULL
			var expected =
				from p in Parent
				from c in Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				from p2 in Parent.Where(p2 => p2.ParentID == p.ParentID && (c == null ? (int?)null : c.ChildID) != 11)
				select new { p2.ParentID, ChildID = c == null ? (int?)null : c.ChildID };

			AreEqual(expected, query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6666")]
		public void SelectAfterDefaultIfEmptyKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6666")]
		public void SelectAfterDefaultIfEmptyReturnsObjectForUnmatchedRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Select(c => new { ID = (int?)c!.ChildID })
				select new { p.ParentID, Row = r };

			var result = query
				.ToList()
				.Single(r => r.ParentID == 5);

			result.Row.ShouldNotBeNull();
			result.Row.ID.ShouldBeNull();
		}

		[Test]
		public void SelectAfterDefaultIfEmptyWithoutResultSelector([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.SelectMany(p => db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Select(c => new { p.ParentID, ChildID = (int?)c!.ChildID }));

			AssertQuery(query);
		}

		[Test]
		public void WhereThenSelectAfterDefaultIfEmptyFiltersUnmatchedRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Where(c => c == null || c.ChildID > 30)
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			AssertQuery(query);
		}

		[Test]
		public void SelectThenWhereAfterDefaultIfEmptyFiltersUnmatchedRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Select(c => new { ID = (int?)c!.ChildID })
					.Where(r => r.ID == null || r.ID > p.ParentID * 10 + 1)
				select new { p.ParentID, r.ID };

			AssertQuery(query);
		}

		[Test]
		public void JoinOnOuterKeyAfterDefaultIfEmptyKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Join(db.Parent, c => p.ParentID, p2 => p2.ParentID, (c, p2) => new { ChildID = (int?)c!.ChildID, p2.Value1 })
				select new { p.ParentID, r.ChildID, r.Value1 };

			AssertQuery(query);
		}

		[Test]
		public void JoinOnInnerKeyAfterDefaultIfEmptyDropsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Join(db.GrandChild, c => (int?)c!.ChildID, g => g.ChildID, (c, g) => new { ChildID = (int?)c!.ChildID, g.GrandChildID })
				select new { p.ParentID, r.ChildID, r.GrandChildID };

			AssertQuery(query);

			// native Access rejects LEFT JOIN followed by INNER JOIN on the optional table
			if (context.IsAnyOf(TestProvName.AllSQLite, TestProvName.AllDuckDB))
			{
				query
					.ToSqlQuery()
					.Sql
					.ShouldNotContain("LEFT JOIN");
			}
		}

		[Test]
		public void JoinOnInnerKeyOfDefaultIfEmptyGroupDropsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// the tree the F# compiler builds for leftOuterJoin followed by join
			var query = db.Parent
				.GroupJoin(db.Child, p => p.ParentID, c => c.ParentID, (p, cs) => new { p, cs = cs.DefaultIfEmpty() })
				.SelectMany(
					a => a.cs.Join(db.GrandChild, c => (int?)c!.ChildID, g => g.ChildID, (c, g) => new { c, g }),
					(a, r) => new { a.p.ParentID, ChildID = (int?)r.c!.ChildID, r.g.GrandChildID });

			AssertQuery(query);
		}

		[Test]
		// Native Access rejects LEFT JOIN followed by INNER JOIN on the optional table ("JOIN expression not supported").
		// YDB 26.2 loses the unmatched row itself when the key of INNER JOIN is Coalesce or CASE over a left-joined column.
		public void JoinOnReplacedInnerKeyAfterDefaultIfEmptyKeepsUnmatchedRows([DataSources(TestProvName.AllNativeAccess, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			// the key of the default row is 11, which has a match
			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Join(db.GrandChild, c => (int?)c!.ChildID ?? 11, g => g.ChildID, (c, g) => new { ChildID = (int?)c!.ChildID, g.GrandChildID })
				select new { p.ParentID, r.ChildID, r.GrandChildID };

			AssertQuery(query);
		}

		// YDB rejects the null-aware equality in ON (a = b OR a IS NULL AND b IS NULL)
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "JOIN ON expression must be a conjunction of equality predicates")]
		[Test]
		public void ChainedGroupJoinsInsideCollectionSelectorKeepUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// the tree the F# compiler builds for two leftOuterJoin
			var query = db.Parent
				.GroupJoin(db.Child, p => p.ParentID, c => c.ParentID, (p, cs) => new { p, cs = cs.DefaultIfEmpty() })
				.SelectMany(
					a => a.cs
						.GroupJoin(db.GrandChild, c => (int?)c!.ChildID, g => g.ChildID, (c, gs) => new { c, gs = gs.DefaultIfEmpty() })
						.SelectMany(b => b.gs, (b, g) => new { b.c, g }),
					(a, r) => new { a.p.ParentID, ChildID = (int?)r.c!.ChildID, r.g!.GrandChildID });

			AssertQuery(query);
		}

		[Test]
		public void SelectManyAfterDefaultIfEmptyKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.SelectMany(c => db.Parent.Where(p2 => p2.ParentID == p.ParentID), (c, p2) => new { ChildID = (int?)c!.ChildID, p2.Value1 })
				select new { p.ParentID, r.ChildID, r.Value1 };

			AssertQuery(query);
		}

		[Test]
		public void SelectAfterDefaultIfEmptyWithValueKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => c.ChildID)
					.DefaultIfEmpty(-1)
					.Select(id => id + 100)
				select new { p.ParentID, ID = id };

			AssertQuery(query);
		}

		[Test]
		public void SelectAfterLeftJoinExtensionKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			// not AssertQuery: LeftJoin(predicate) has no LINQ to Objects implementation
			var expected =
				from p in Parent
				from id in Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				select new { p.ParentID, ChildID = id };

			AreEqual(expected, query);
		}

		[ThrowsRequiredOuterJoins(TestProvName.AllSybase)]
		[Test]
		public void TakeAfterDefaultIfEmptyInSelectManyKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.OrderBy(c => c.ChildID)
					.DefaultIfEmpty()
					.Take(1)
				select new { p.ParentID, ChildID = (int?)c!.ChildID };

			AssertQuery(query);
		}

		[Test]
		public void DistinctAfterDefaultIfEmptyInSelectManyKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ParentID)
					.DefaultIfEmpty()
					.Distinct()
				select new { p.ParentID, ID = id };

			AssertQuery(query);
		}

		[Test]
		// Native Access rejects a join whose condition reads two of the previous tables, an inner join too ("JOIN expression not supported")
		public void CorrelatedJoinSourceAfterDefaultIfEmpty([DataSources(TestProvName.AllNativeAccess)] string context, [Values] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			// parents 2 and 4 have no Value1, parents 5 and 7 have no children: a null key matches nothing
			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Join(db.Parent.Where(p2 => p2.ParentID <= p.ParentID), c => (int?)c!.ParentID, p2 => p2.Value1, (c, p2) => new { ChildID = (int?)c!.ChildID, ID = p2.ParentID })
				select new { p.ParentID, r.ChildID, r.ID };

			AssertQuery(query);
		}

		// YDB rejects a join key that reads two tables
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "each equality predicate argument must depend on exactly one JOIN input", AlsoWhenParameter = nameof(compareNulls), AlsoWhenValue = CompareNulls.LikeSql)]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "each equality predicate argument must depend on exactly one JOIN input", AlsoWhenParameter = nameof(compareNulls), AlsoWhenValue = CompareNulls.LikeSqlExceptParameters)]
		[Test]
		// Native Access rejects a join whose condition reads two of the previous tables, an inner join too ("JOIN expression not supported")
		public void CorrelatedJoinKeyAfterDefaultIfEmpty([DataSources(TestProvName.AllNativeAccess)] string context, [Values] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Join(db.Parent, c => (int?)c!.ParentID + p.ParentID, p2 => p2.Value1 + p.ParentID, (c, p2) => new { ChildID = (int?)c!.ChildID, ID = p2.ParentID })
				select new { p.ParentID, r.ChildID, r.ID };

			AssertQuery(query);
		}

		// The missing child has no key, so it does not match the parents 2 and 4, which have no Value1. The comparison is written while the query is built, so two providers cover it.
		[Test]
		public void NotNullableCorrelatedJoinKeyAfterDefaultIfEmpty([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context, [Values] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var expected =
				from p in Parent
				join c in Child on p.ParentID equals c.ParentID
				join p2 in Parent on c.ParentID equals p2.Value1
				select new { p.ParentID, ChildID = (int?)c.ChildID, ID = p2.ParentID };

			var join =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Join(db.Parent, c => c!.ParentID + p.ParentID, p2 => p2.Value1!.Value + p.ParentID, (c, p2) => new { ChildID = (int?)c!.ChildID, ID = p2.ParentID })
				select new { p.ParentID, r.ChildID, r.ID };

			var groupJoin =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.GroupJoin(db.Parent, c => c!.ParentID + p.ParentID, p2 => p2.Value1!.Value + p.ParentID, (c, ps) => new { c, ps })
					.SelectMany(x => x.ps, (x, p2) => new { ChildID = (int?)x.c!.ChildID, ID = p2.ParentID })
				select new { p.ParentID, r.ChildID, r.ID };

			AreEqual(expected, join);
			AreEqual(expected, groupJoin);
		}

		[Test]
		// Native Access rejects a join whose condition reads two of the previous tables, an inner join too ("JOIN expression not supported")
		public void CorrelatedCompositeJoinKeyAfterDefaultIfEmpty([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			// in a composite key a null member equals a null member
			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Join(
						db.Parent.Where(p2 => p2.ParentID <= p.ParentID),
						c  => new { ID = (int?)c!.ParentID, Outer = p.ParentID },
						p2 => new { ID = p2.Value1, Outer = p.ParentID },
						(c, p2) => new { ChildID = (int?)c!.ChildID, ID = p2.ParentID })
				select new { p.ParentID, r.ChildID, r.ID };

			AssertQuery(query);
		}

		[Test]
		// Native Access rejects a join whose condition reads two of the previous tables, an inner join too ("JOIN expression not supported")
		public void CorrelatedGroupJoinSourceAfterDefaultIfEmpty([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.GroupJoin(db.GrandChild.Where(g => g.ParentID == p.ParentID), c => (int?)c!.ChildID, g => g.ChildID, (c, gs) => new { c, gs })
					.SelectMany(x => x.gs.DefaultIfEmpty(), (x, g) => new { x.c, g })
				select new { p.ParentID, ChildID = (int?)r.c!.ChildID, r.g!.GrandChildID };

			AssertQuery(query);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void SelectAfterDefaultIfEmptyInsideAny([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				where
					(
						from p2 in db.Parent
						from id in db.Child
							.Where(c => c.ParentID == p2.ParentID)
							.DefaultIfEmpty()
							.Select(c => (int?)c!.ChildID)
						where p2.ParentID == p.ParentID && id == null
						select p2
					)
					.Any()
				select new { p.ParentID };

			AssertQuery(query);
		}

		// YDB rejects the null-aware equality in ON (a = b OR a IS NULL AND b IS NULL)
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "JOIN ON expression must be a conjunction of equality predicates")]
		[Test]
		public void ChainedGroupJoinsAfterDefaultIfEmptyOverCte([CteContextSource] string context)
		{
			using var db = GetDataContext(context);

			var cte = db.Parent
				.Select(p => new { p.ParentID })
				.AsCte();

			var query =
				from p in cte
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.GroupJoin(db.GrandChild, c => (int?)c!.ChildID, g => g.ChildID, (c, gs) => new { c, gs })
					.SelectMany(x => x.gs.DefaultIfEmpty(), (x, g) => new { x.c, g })
				select new { p.ParentID, ChildID = (int?)r.c!.ChildID, r.g!.GrandChildID };

			AssertQuery(query);
		}

		[Test]
		public void CapturedValueInSelectAfterDefaultIfEmpty([DataSources] string context, [Values(1, 2)] int increment)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Select(c => (int?)c!.ChildID + increment)
				select new { p.ParentID, ID = id };

			AssertQuery(query);
		}

		[Test]
		public void SelectAfterDefaultIfEmptyOverGroupingWithAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from g in db.Child.GroupBy(c => c.ParentID)
				from value in db.Parent
					.Where(p => p.ParentID == g.Key + 1)
					.DefaultIfEmpty()
					.Select(p => p!.Value1)
				select new { g.Key, Count = g.Count(), Max = g.Max(c => c.ChildID), Value = value };

			AssertQuery(query);
		}

		[Test]
		public void SelectAfterDefaultIfEmptyOverFilteredGroupingWithAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from g in db.Child
					.GroupBy(c => c.ParentID)
					.Where(g => g.Count() > 1)
				from value in db.Parent
					.Where(p => p.ParentID == g.Key + 1)
					.DefaultIfEmpty()
					.Select(p => p!.Value1)
				where g.Count() < 4
				select new { g.Key, Count = g.Count(), Value = value };

			AssertQuery(query);
		}

		[Test]
		public void JoinAfterDefaultIfEmptyOverGroupRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from g in db.Child.GroupBy(c => c.ParentID)
				from id in g
					.DefaultIfEmpty()
					.Join(db.GrandChild, c => (int?)c!.ChildID, gc => gc.ChildID, (c, gc) => gc.GrandChildID)
				select new { g.Key, ID = id };

			AssertQuery(query);
		}

		[Test]
		public void SelectAfterDefaultIfEmptyOverGroupRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from g in db.Child.GroupBy(c => c.ParentID)
				from id in g
					.DefaultIfEmpty()
					.Select(c => (int?)c!.ChildID)
				select new { g.Key, ID = id };

			AssertQuery(query);
		}

		[Test]
		public void OrderByAfterFilterThatDropsDefaultRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Where(c => c != null && c.ChildID > 11)
					.OrderBy(c => c!.ChildID)
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			AssertQuery(query);
		}

		[Test]
		public void OrderByAfterProjectedFilterThatDropsDefaultRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in
				(
					from c in db.Child
						.Where(c => c.ParentID == p.ParentID)
						.DefaultIfEmpty()
					from g in db.GrandChild
					where g.ChildID == c.ChildID && c.ChildID > 0
					orderby g.GrandChildID
					select new { c.ChildID, g.GrandChildID }
				)
				select new { p.ParentID, r.ChildID, r.GrandChildID };

			AssertQuery(query);
		}

		[Test]
		public void DistinctAfterJoinThatDropsDefaultRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from r in
				(
					from c in db.Child
						.Where(c => c.ParentID == p.ParentID)
						.DefaultIfEmpty()
					join g in db.GrandChild on (int?)c.ChildID equals g.ChildID
					select new { c.ParentID, g.ChildID }
				)
				.Distinct()
				select new { p.ParentID, r.ChildID };

			AssertQuery(query);
		}

		const string ProvidersWithApply = $"{TestProvName.WithApplyJoin},{TestProvName.AllDuckDB},{TestProvName.AllAccessLibRed}";

		// The other databases have no correlated joins, SQLite covers the refusal.
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSQLite, ErrorMessage = "The outer join of 'DefaultIfEmpty' cannot be kept when 'OrderBy' follows it")]
		[Test]
		public void OrderByAfterFilterThatKeepsDefaultRow([IncludeDataSources(true, ProvidersWithApply, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Where(c => c == null || c.ChildID > 30)
					.OrderBy(c => c!.ChildID)
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			AssertQuery(query);
		}

		// The other databases have no correlated joins, SQLite covers the refusal.
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSQLite, ErrorMessage = "The outer join of 'DefaultIfEmpty' cannot be kept when 'Take' follows it")]
		[Test]
		public void TakeAfterFilterThatKeepsDefaultRow([IncludeDataSources(true, ProvidersWithApply, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			// the filter can be moved out of the collection, Take is what blocks it
			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.OrderBy(c => c.ChildID)
					.DefaultIfEmpty()
					.Where(c => c == null || c.ChildID > 30)
					.Take(1)
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			AssertQuery(query);
		}

		[Test]
		public void OrderByAfterLeftJoinExtensionKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID)
					.OrderBy(c => c!.ChildID)
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			var expected =
				from p in Parent
				from id in Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				select new { p.ParentID, ChildID = id };

			AreEqual(expected, query);
		}

		// The other databases have no correlated joins, SQLite covers the refusal.
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSQLite, ErrorMessage = "The outer join of 'LeftJoin' cannot be kept when 'OrderBy' follows it")]
		[Test]
		public void OrderByAfterFilteredLeftJoinExtensionKeepsUnmatchedRows([IncludeDataSources(true, ProvidersWithApply, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID)
					.Where(c => c == null || c.ChildID > 30)
					.OrderBy(c => c!.ChildID)
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			var expected =
				from p in Parent
				from id in Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
					.Where(id => id == null || id > 30)
				select new { p.ParentID, ChildID = id };

			AreEqual(expected, query);
		}

		[Test]
		public void OrderByAfterDefaultIfEmptyWithValueKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => c.ChildID)
					.DefaultIfEmpty(-1)
					.OrderBy(id => id)
					.Select(id => id + 1)
				select new { p.ParentID, ChildID = id };

			AssertQuery(query);
		}

		// The refusal is made while the query is built, so one provider covers it.
		[Test]
		public void SelectAfterRightJoinExtensionIsRefused([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.RightJoin(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c!.ChildID)
				select new { ParentID = (int?)p.ParentID, ChildID = id };

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("RightJoin"));
		}

		enum KindWithNull
		{
			[MapValue(null)] None,
			[MapValue("A")]  A,
		}

		enum KindWithEmpty
		{
			[MapValue("")]  None,
			[MapValue("A")] A,
		}

		sealed class ZeroToNullConverter() : ValueConverter<int, int?>(v => v == 0 ? null : v, v => v ?? 0, handlesNulls: true);

		[Table]
		sealed class DefaultRowTable
		{
			[PrimaryKey]                                                public int           Id           { get; set; }
			[Column]                                                    public int           ParentID     { get; set; }
			[Column]                                                    public int?          Number       { get; set; }
			[Column, Nullable]                                          public bool          Flag         { get; set; }
			[Column(Length = 10)]                                       public string?       Name         { get; set; }
			[Column(DataType = DataType.VarChar, Length = 1), Nullable] public KindWithNull  Kind         { get; set; }
			[Column(DataType = DataType.VarChar, Length = 1)]           public KindWithNull? NullableKind { get; set; }
			[Column(DataType = DataType.VarChar, Length = 1), Nullable] public KindWithEmpty EmptyKind    { get; set; }
			[Column(DataType = DataType.Int64), Nullable]               public long          Code         { get; set; }
			[Column(DataType = DataType.Int64), Nullable]               public uint          Unsigned     { get; set; }
			[Column]                                                    public DateTime      Created      { get; set; }

			[Column, Nullable, ValueConverter(ConverterType = typeof(ZeroToNullConverter))]
			public int Converted { get; set; }

			// a schema that writes 0 of long as null
			public static MappingSchema CreateSchema()
			{
				var schema = new MappingSchema();

				schema.SetConverter<long, DataParameter>(v => new DataParameter(null, v == 0 ? null : v, DataType.Int64));
				schema.SetConvertExpression<uint, DataParameter>(v => new DataParameter(null, (long)v, DataType.Int64));

				return schema;
			}

			// the parents from 3 on have no rows
			public static DefaultRowTable[] Seed() =>
			[
				new DefaultRowTable { Id = 1, ParentID = 1, Unsigned = 1, Created = new DateTime(2019, 1, 1) },
				new DefaultRowTable
				{
					Id           = 2,
					ParentID     = 2,
					Number       = 5,
					Flag         = true,
					Name         = "John",
					Kind         = KindWithNull.A,
					NullableKind = KindWithNull.A,
					EmptyKind    = KindWithEmpty.A,
					Code         = 5,
					Unsigned     = 2,
					Converted    = 5,
					Created      = new DateTime(2020, 2, 3),
				},
			];
		}

		static IQueryable<int?> Filter(IDataContext db, IQueryable<DefaultRowTable> table, Expression<Func<DefaultRowTable, bool>> predicate)
		{
			return
				from p in db.GetTable<Parent>()
				from id in table
					.Where(t => t.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Where(predicate!)
					.Select(t => (int?)t!.Id)
				select id;
		}

		static IQueryable<int?> OrderByAfterFilter(IDataContext db, IQueryable<DefaultRowTable> table, Expression<Func<DefaultRowTable, bool>> predicate)
		{
			return
				from p in db.GetTable<Parent>()
				from id in table
					.Where(t => t.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Where(predicate!)
					.OrderBy(t => t!.Id)
					.Select(t => (int?)t!.Id)
				select id;
		}

		static void AssertRefused<T>(IQueryable<T> query, string operatorName)
		{
			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains($"cannot be kept when '{operatorName}' follows it"), query.Expression.ToString());
		}

		// SQLite has no correlated joins, so it runs a query only when the default row is known to be dropped.
		[Test]
		public void FilterThatDropsDefaultRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context, DefaultRowTable.CreateSchema());
			using var table = db.CreateLocalTable(DefaultRowTable.Seed());

			var  id     = 2;
			int? number = 5;
			var  ids    = new[] { 2, 7 };
			var  list   = new List<int> { 2 };

			Check(t => t.Id == id);
			Check(t => t.Id > 1);
			Check(t => t.Number > 3);
			Check(t => t.Number!.Value > 3);
			Check(t => t.Number >= number);
			Check(t => t.Number > number.Value - 1);
			Check(t => t.Number != null);
			Check(t => t.Number.HasValue);
			Check(t => !(t.Number == null));
			Check(t => t.Number == 5 || t.Id > 3);
			Check(t => t.Flag);
			Check(t => t.Flag == true);
			Check(t => t.Flag == false, 1);
			Check(t => t.Flag && t.Number != 3);
			Check(t => true == (t.Id > 1));
			Check(t => true == (t.Number != null));
			Check(t => true == (t.Number != null) || t.Id > 3);
			Check(t => t.Name == "John");
			Check(t => t.Name != null && t.Name != "Jane");
			Check(t => t.Name!.StartsWith("J"));
			Check(t => t.Name!.Contains("oh"));
			Check(t => !string.IsNullOrEmpty(t.Name));
			Check(t => ids.Contains(t.Id));
			Check(t => list.Contains(t.Id));
			Check(t => t.Kind == KindWithNull.A);
			Check(t => KindWithNull.A == t.Kind);
			Check(t => t.Kind == KindWithNull.A || t.Kind == (KindWithNull)7);
			Check(t => t.NullableKind == KindWithNull.A);
			Check(t => t.NullableKind != null);
			Check(t => (object?)t.Kind != null);
			Check(t => (object?)t.Kind != null || t.Number > 3);
			Check(t => t.EmptyKind == KindWithEmpty.A);
			Check(t => t.Code == 5);

			// computed from the row
			Check(t => t.Id + 1 > 2);
			Check(t => t.Id % 2 == 0);
			Check(t => t.Id * 3 == 6);
			Check(t => t.Id == 2L);
			Check(t => t.Name!.ToLower() == "john");
			Check(t => t.Name!.Length == 4);
			Check(t => t.Name!.ToLower().Contains("oh"));
			Check(t => string.Compare(t.Name, "Jane") > 0);
			Check(t => t.Name!.CompareTo("John") == 0);
			Check(t => Sql.Like(t.Name, "J%"));
			Check(t => !Sql.Like(t.Name, "A%"));
			Check(t => Sql.Between(t.Number, 1, 6));
			Check(t => Sql.NotBetween(t.Number, 1, 3));
			Check(t => t.Created.Date == new DateTime(2020, 2, 3));
			Check(t => db.Parent.Any(p => p.ParentID == t.Id + 1 && t.Number == 5));

			// the row itself
			Check(t => t != null && t.Id > 1);
			Check(t => !(t == null) && t.Id > 1);

			void Check(Expression<Func<DefaultRowTable, bool>> predicate, int expectedId = 2)
			{
				var query  = OrderByAfterFilter(db, table, predicate);
				var result = query.ToList();
				var sql    = query.ToSqlQuery().Sql;

				result.ShouldBe([expectedId], predicate.ToString());
				sql.ShouldNotContain("LATERAL", Case.Insensitive, predicate.ToString());
			}
		}

		// SQLite has no correlated joins and cannot return the default row here.
		[Test]
		public void FilterThatCanKeepDefaultRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context, DefaultRowTable.CreateSchema());
			using var table = db.CreateLocalTable(DefaultRowTable.Seed());

			int?    missing     = null;
			string? missingName = null;
			var     empty       = "";
			var     numbers     = new int?[] { 5, null };
			var     ids         = new[] { 2, 7 };
			var     kinds       = new[] { KindWithNull.A, KindWithNull.None };

			Check(t => t.Number == null);
			Check(t => t.Number != 5);
			Check(t => !(t.Number > 3));
			Check(t => false == (t.Number > 3));
			Check(t => t.Number == missing);
			Check(t => t.Number == 5 || t.Number == null);
			Check(t => (t.Number ?? 5) == 5);
			Check(t => (t.Number == null ? 7 : t.Number) == 7);
			Check(t => t.Name + "x" == "x");
			Check(t => string.Compare(t.Name, "John") <= 0);
			Check(t => db.Parent.Any(p => p.Value1 == t.Id));
			Check(t => !db.Parent.Any(p => p.ParentID == t.Id));
			Check(t => db.Parent.All(p => p.ParentID != t.Id));
			Check(t => db.Parent.All(p => t.Number == null));
			Check(t => numbers.Contains(t.Number));
			Check(t => !ids.Contains(t.Id));
			Check(t => !t.Flag);
			Check(t => t.Flag != true);
			Check(t => t.Name != "John");
			Check(t => t.Name == null || t.Name.StartsWith(empty));
			Check(t => t.Name!.StartsWith(missingName!));
			Check(t => string.IsNullOrEmpty(t.Name));

			// these values are written as NULL
			Check(t => t.Kind == KindWithNull.None);
			Check(t => t.NullableKind == KindWithNull.None);
			Check(t => t.NullableKind == null);
			Check(t => (object?)t.Kind == null);
			Check(t => kinds.Contains(t.Kind));
			Check(t => t.Code == 0);

			// the check of an asserted value is removed from the query, and the rest does not need a correlated join
			var asserted = OrderByAfterFilter(db, table, t => Sql.AsNotNull(t.Name) != null);
			var result   = asserted.ToList();

			result.ShouldContain((int?)null);

			// the row itself
			Check(t => t == null);
			Check(t => t == null || t.Id > 1);
			Check(t => !(t != null && t.Id > 1));

			void Check(Expression<Func<DefaultRowTable, bool>> predicate)
			{
				var query = OrderByAfterFilter(db, table, predicate);

				if (context.IsAnyOf(TestProvName.AllSQLite))
				{
					AssertRefused(query, "OrderBy");
					return;
				}

				var withoutOrderBy = Filter(db, table, predicate);
				var expected       = withoutOrderBy.ToList();
				var actual         = query.ToList();

				expected.ShouldContain((int?)null, predicate.ToString());
				actual.ShouldBe(expected, ignoreOrder: true, predicate.ToString());
			}
		}

		// The value is known only when the query runs, and the next one can be NULL. SQLite has no correlated joins and refuses these queries.
		// Not remote: it renders the command for each value, direct access keeps '= NULL' for a value that a converter writes as NULL.
		[Test]
		public void FilterByValueThatCanBeNull([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db    = GetDataContext(context, DefaultRowTable.CreateSchema());
			using var table = db.CreateLocalTable(DefaultRowTable.Seed());

			foreach (var name in new[] { "John", null })
				Check(t => t.Name == name);

			foreach (var number in new int?[] { 5, null })
				Check(t => t.Number == number);

			foreach (var kind in new[] { KindWithNull.A, KindWithNull.None })
				Check(t => t.Kind == kind);

			foreach (var code in new[] { 5L, 0L })
				Check(t => t.Code == code);

			foreach (var converted in new[] { 5, 0 })
				Check(t => t.Converted == converted);

			void Check(Expression<Func<DefaultRowTable, bool>> predicate)
			{
				var query = OrderByAfterFilter(db, table, predicate);

				if (context.IsAnyOf(TestProvName.AllSQLite))
				{
					AssertRefused(query, "OrderBy");
					return;
				}

				var withoutOrderBy = Filter(db, table, predicate);
				var expected       = withoutOrderBy.ToList();
				var result         = query.ToList();

				result.ShouldBe(expected, ignoreOrder: true, predicate.ToString());
			}
		}

		static bool IsAtLeast(int? value, int bound) => value is null || value >= bound;

		sealed class AtLeastTranslator : MemberTranslatorBase
		{
			public AtLeastTranslator()
			{
				Registration.RegisterMethod(() => IsAtLeast(0, 0), Translate);
			}

			static Expression? Translate(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			{
				if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[0], out var value)
					|| !translationContext.TranslateToSqlExpression(methodCall.Arguments[1], out var bound))
				{
					return null;
				}

				var factory   = translationContext.ExpressionFactory;
				var condition = factory.SearchCondition();

				condition.Add(factory.GreaterOrEqual(value, bound));

				return translationContext.CreatePlaceholder(condition, methodCall);
			}
		}

		// The factory's '>=' accepts NULL. SQLite has no correlated joins and cannot return the default row here.
		[Test]
		public void FilterOfCustomTranslatorThatCanKeepDefaultRow([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			var schema     = DefaultRowTable.CreateSchema();
			var translator = new AtLeastTranslator();

			using var db = GetDataContext(context, o => o
				.UseMappingSchema(schema)
				.UseMemberTranslator(translator));

			using var table = db.CreateLocalTable(DefaultRowTable.Seed());

			var query = OrderByAfterFilter(db, table, t => IsAtLeast(t.Number, 3));

			if (context.IsAnyOf(TestProvName.AllSQLite))
			{
				AssertRefused(query, "OrderBy");
				return;
			}

			var withoutOrderBy = Filter(db, table, t => IsAtLeast(t.Number, 3));
			var expected       = withoutOrderBy.ToList();
			var result         = query.ToList();

			expected.ShouldContain((int?)null);
			result.ShouldBe(expected, ignoreOrder: true);
		}

		// SQLite has no correlated joins and cannot return the default row here.
		[Test]
		public void OperatorsThatCanKeepDefaultRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			// the other value belongs to a row that can be missing too
			Check(
				"OrderBy",
				from p in db.Parent
				from p2 in db.Parent
					.Where(r => r.ParentID == p.ParentID + 1)
					.DefaultIfEmpty()
				from id in db.Parent
					.Where(r => r.ParentID == p.ParentID + 1)
					.DefaultIfEmpty()
					.Where(r => (r == null ? null : (int?)r.ParentID) == (p2 == null ? null : (int?)p2.ParentID))
					.OrderBy(r => r!.ParentID)
					.Select(r => (int?)r!.ParentID)
				select new { p.ParentID, ID = id });

			// the filter does not read the default row
			Check(
				"OrderBy",
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Where(c => p.ParentID > 2)
					.OrderBy(c => c!.ChildID)
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ID = id });

			// the default row of a value type is not null
			Check(
				"OrderBy",
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => c.ChildID)
					.DefaultIfEmpty()
					.Where(id => id <= 0)
					.OrderBy(id => id)
					.Select(id => id + 1)
				select new { p.ParentID, ID = (int?)id });

			Check(
				"OrderBy",
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty(-1)
					.Where(id => id == -1)
					.OrderBy(id => id)
					.Select(id => id + 1)
				select new { p.ParentID, ID = id });

			// Skip drops the default row only while it is the only row
			Check(
				"OrderBy",
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.SelectMany(c => db.Parent.Where(p2 => p2.ParentID <= 2 || c != null && p2.ParentID == c.ParentID), (c, p2) => p2.ParentID)
					.OrderBy(id => id)
					.Skip(1)
				select new { p.ParentID, ID = (int?)id });

			Check(
				"OrderBy",
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Select(c => (int?)c!.ChildID)
					.OrderBy(id => id)
					.Skip(0)
				select new { p.ParentID, ID = id });

			// the default row of the second DefaultIfEmpty is dropped, not that of the first one
			Check(
				"OrderBy",
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Select(c => new { ID = c == null ? -1 : c.ChildID })
					.Take(100)
					.DefaultIfEmpty()
					.Where(r => r != null)
					.OrderBy(r => r!.ID)
					.Select(r => r!.ID)
				select new { p.ParentID, ID = (int?)id });

			void Check<T>(string operatorName, IQueryable<T> query)
			{
				if (context.IsAnyOf(TestProvName.AllSQLite))
					AssertRefused(query, operatorName);
				else
					AssertQuery(query);
			}
		}

		// SQLite has no correlated joins and cannot return the default row here.
		[Test]
		public void JoinedSourceThatHasRowsForDefaultRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var expected =
				from p in Parent
				from p2 in Parent
				select new { p.ParentID, ID = (int?)p2.ParentID };

			// the filter leaves no grandchildren, the other side of the join stays
			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.SelectMany(c => db.GrandChild
						.Where(g => c != null)
						.RightJoin(db.Parent, (g, p2) => g.ParentID == p2.ParentID, (g, p2) => (int?)p2.ParentID))
					.Distinct()
				select new { p.ParentID, ID = id };

			if (context.IsAnyOf(TestProvName.AllSQLite))
			{
				AssertRefused(query, "Distinct");
				return;
			}

			AreEqual(expected, query);
		}

		// SQLite has no correlated joins and cannot return the default row here.
		[Test]
		public void NullCheckIsReadOutsideCollection([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			Check(db.Parent.SelectMany(p => db.Child
				.Where(c => c.ParentID == p.ParentID)
				.DefaultIfEmpty()
				.Select(c => c == null ? -1 : c.ChildID)
				.Distinct()));

			Check(
				from p in db.Parent
				where db.Parent
					.Where(p2 => p2.ParentID == p.ParentID)
					.SelectMany(p2 => db.Child
						.Where(c => c.ParentID == p2.ParentID)
						.DefaultIfEmpty()
						.Select(c => c == null ? -1 : c.ChildID)
						.Distinct())
					.Any(id => id == -1)
				select p.ParentID);

			Check(
				from p in db.Parent
				select db.Parent
					.Where(p2 => p2.ParentID == p.ParentID)
					.SelectMany(p2 => db.Child
						.Where(c => c.ParentID == p2.ParentID)
						.DefaultIfEmpty()
						.Select(c => c == null ? -1 : c.ChildID)
						.Distinct())
					.Count(id => id == -1));

			Check(
				from p in db.Parent
				select db.Parent
					.Where(p2 => p2.ParentID == p.ParentID)
					.SelectMany(p2 => db.Child
						.Where(c => c.ParentID == p2.ParentID)
						.DefaultIfEmpty()
						.Select(c => c == null ? -1 : c.ChildID)
						.Distinct())
					.Max());

			void Check(IQueryable<int> query)
			{
				if (context.IsAnyOf(TestProvName.AllSQLite))
					Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>(), query.Expression.ToString());
				else
					AssertQuery(query);
			}
		}

		// The rows without a parent are lost, not the default row. The decision is made while the query is built, so one provider covers it.
		[Test]
		public void OrderByAfterRightJoinExtensionIsRefused([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.RightJoin(c => c.ParentID == p.ParentID)
					.Where(c => c!.ChildID == 11)
					.OrderBy(c => c!.ChildID)
					.Select(c => (int?)c!.ChildID)
				select id;

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("The outer join of 'RightJoin' cannot be kept"));
		}

		// SQLite has no correlated joins, so it runs a query only when the default row is known to be dropped.
		[Test]
		public void OperatorsThatDropDefaultRow([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var nullableRow =
				from p in db.Parent
				from v in db.Parent
					.Where(r => r.ParentID == p.ParentID)
					.Select(r => r.Value1)
					.DefaultIfEmpty()
					.Where(v => v > 1)
					.OrderBy(v => v)
					.Select(v => v + 1)
				select new { p.ParentID, V = v };

			AssertQuery(nullableRow);

			var selectMany =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.SelectMany(c => db.GrandChild.Where(g => c != null && g.ChildID == c.ChildID && c.ChildID > 11))
					.OrderBy(g => g.GrandChildID)
					.Select(g => g.GrandChildID)
				select new { p.ParentID, ID = id };

			AssertQuery(selectMany);

			var leftJoinExpected =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID && c.ChildID > 30)
				select new { p.ParentID, ChildID = (int?)c.ChildID };

			var leftJoin =
				from p in db.Parent
				from id in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID)
					.Where(c => c!.ChildID > 30)
					.OrderBy(c => c!.ChildID)
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			AreEqual(leftJoinExpected, leftJoin);

			var innerJoinExpected =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID && c.ChildID > 11)
				from g in db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
				select new { p.ParentID, c.ChildID, g.GrandChildID };

			var innerJoin =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.InnerJoin(db.GrandChild, (c, g) => g.ChildID == c!.ChildID && c.ChildID > 11, (c, g) => new { c!.ChildID, g.GrandChildID })
				select new { p.ParentID, r.ChildID, r.GrandChildID };

			AreEqual(innerJoinExpected, innerJoin);

			var join =
				from p in db.Parent
				from r in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Join(db.GrandChild, SqlJoinType.Inner, (c, g) => g.ChildID == c!.ChildID && c.ChildID > 11, (c, g) => new { c!.ChildID, g.GrandChildID })
				select new { p.ParentID, r.ChildID, r.GrandChildID };

			AreEqual(innerJoinExpected, join);
		}

		// SQLite has no correlated joins, so it runs a query only when the default row is known to be dropped.
		[Test]
		public void FilterByCompiledQueryArgumentThatDropsDefaultRow([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = CompiledQuery.Compile((ITestDataContext db, int childId) =>
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Where(c => c!.ChildID == childId)
					.OrderBy(c => c!.ChildID)
					.Select(c => (int?)c!.ChildID)
				select id);

			var first  = query(db, 21);
			var second = query(db, 22);

			AreEqual([21], first);
			AreEqual([22], second);
		}

		// SQLite has no correlated joins and numbers the rows instead, DuckDB joins them.
		[Test]
		public void SkipThatDropsDefaultRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.OrderBy(c => c.ChildID)
					.DefaultIfEmpty()
					.Select(c => (int?)c!.ChildID)
					.Skip(1)
				select new { p.ParentID, ID = id };

			AssertQuery(query);
		}

		// SQLite and DuckDB cover the two ways to build the collection.
		[Test]
		public void TagInsideCollectionIsWrittenOnce([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.TagQuery("collection tag")
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.OrderBy(c => c!.ChildID)
					.Where(c => c != null)
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			AssertQuery(query);
			AssertWrittenOnce(query.ToSqlQuery().Sql);

			if (!context.IsAnyOf(TestProvName.AllDuckDB))
				return;

			var keepsDefaultRow =
				from p in db.Parent
				from id in db.Child
					.TagQuery("collection tag")
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Select(c => (int?)c!.ChildID)
					.Distinct()
				select new { p.ParentID, ChildID = id };

			AssertQuery(keepsDefaultRow);
			AssertWrittenOnce(keepsDefaultRow.ToSqlQuery().Sql);

			static void AssertWrittenOnce(string sql)
			{
				var first  = sql.IndexOf("collection tag", StringComparison.Ordinal);
				var second = sql.IndexOf("collection tag", first + 1, StringComparison.Ordinal);

				first.ShouldBeGreaterThanOrEqualTo(0);
				second.ShouldBe(-1);
			}
		}

		// The hint is recorded while the query is built and the query is not run, so one provider covers it.
		[Test]
		public void HintInsideCollectionIsRecordedOnce([IncludeDataSources(TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.QueryHint("collection hint")
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Select(c => (int?)c!.ChildID)
					.Distinct()
				select new { p.ParentID, ChildID = id };

			query.GetStatement().SqlQueryExtensions!.Count.ShouldBe(1);
		}

		// The join type is chosen while the query is built, so one provider covers it.
		[Test]
		public void JoinOnEnumValueStoredAsNullKeepsUnmatchedRows([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(DefaultRowTable.Seed());

			// the value of the missing row reads as None
			var literal =
				from p in db.Parent.Where(p => p.ParentID <= 3)
				from id in table
					.Where(t => t.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Join(db.Parent.Where(p2 => p2.ParentID == 1), t => t!.Kind, p2 => KindWithNull.None, (t, p2) => (int?)t!.Id)
				orderby p.ParentID
				select new { p.ParentID, Id = id };

			var projected =
				from p in db.Parent.Where(p => p.ParentID <= 3)
				from id in table
					.Where(t => t.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Join(
						db.Parent
							.Where(p2 => p2.ParentID == 1)
							.Select(p2 => new { p2.ParentID, Kind = KindWithNull.None }),
						t => t!.Kind,
						p2 => p2.Kind,
						(t, p2) => (int?)t!.Id)
				orderby p.ParentID
				select new { p.ParentID, Id = id };

			var expected = new[] { new { ParentID = 1, Id = (int?)1 }, new { ParentID = 3, Id = (int?)null } };

			AreEqual(expected, literal);
			AreEqual(expected, projected);
		}

		[Test]
		public void SelectAfterDefaultIfEmptyOverAssociationKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in p.Children
					.DefaultIfEmpty()
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			var expected =
				from p in Parent
				from id in Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				select new { p.ParentID, ChildID = id };

			AreEqual(expected, query);
		}
	}
}
