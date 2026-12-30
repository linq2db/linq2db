using System.Linq;

using LinqToDB;
using LinqToDB.Internal.Common;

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

		// YDB rejects the null-aware equality in ON (a = b OR a IS NULL AND b IS NULL)
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "JOIN ON expression must be a conjunction of equality predicates")]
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
				).Distinct()
				select new { p.ParentID, r.ChildID };

			AssertQuery(query);
		}

		// The refusal is made while the query is built, so one provider covers it.
		[Test]
		public void TakeAfterFilterThatKeepsDefaultRowIsRefused([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Where(c => c == null || c.ChildID > 30)
					.Take(1)
					.Select(c => (int?)c!.ChildID)
				select new { p.ParentID, ChildID = id };

			// the filter can be moved out of the collection, Take is what blocks it
			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("'Take'"));
		}

		// The refusal is made while the query is built, so one provider covers it.
		[Test]
		public void TakeAfterSelectAfterDefaultIfEmptyIsRefused([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from id in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
					.Select(c => (int?)c!.ChildID)
					.Take(1)
				select new { p.ParentID, ChildID = id };

			Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("Take"));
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
