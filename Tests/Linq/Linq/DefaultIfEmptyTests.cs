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

		sealed class JoinedValue
		{
			public int? Key   { get; set; }
			public int? Value { get; set; }
		}

		// The value of a left-joined source is NULL on a missing row wherever it is read: parents 6 and 7 have children and
		// no grandchildren.
		void AssertNestedReads(ITestDataContext db, IQueryable<JoinedValue> values)
		{
			var scalar =
				from p in db.Parent
				from v in values.LeftJoin(v => v.Key == p.ParentID)
				select new
				{
					p.ParentID,
					First = (
						from c in db.Child
						where c.ParentID == p.ParentID
						orderby c.ChildID
						select c.ChildID * 10 + (v.Value ?? 7))
						.FirstOrDefault(),
					Sum = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Sum(c => c.ChildID + (v.Value ?? 7)),
					Missing = db.Child
						.Where(c => c.ParentID == p.ParentID && v.Value == null)
						.Count(),
				};

			AssertQuery(scalar);

			var twoLevels =
				from p in db.Parent
				from v in values.LeftJoin(v => v.Key == p.ParentID)
				select new
				{
					p.ParentID,
					Missing = db.Child
						.Where(c => c.ParentID == p.ParentID && db.GrandChild.Any(g => g.ChildID != c.ChildID && v.Value == null))
						.Count(),
				};

			AssertQuery(twoLevels);

			var laterSource =
				from p in db.Parent
				from v in values.LeftJoin(v => v.Key == p.ParentID)
				from c in db.Child.Where(c => c.ParentID == p.ParentID && v.Value == null)
				select new { p.ParentID, c.ChildID };

			AssertQuery(laterSource);

			var laterLeftSource =
				from p in db.Parent
				from v in values.LeftJoin(v => v.Key == p.ParentID)
				from c in db.Child.LeftJoin(c => c.ParentID == p.ParentID && v.Value == null)
				select new { p.ParentID, ChildID = (int?)c.ChildID };

			AssertQuery(laterLeftSource);
		}

		// A builder decision, the same on every provider: SQLite covers the providers without APPLY, DuckDB those with it
		[Test]
		public void NestedQueryReadsJoinedConstantAsNullOnMissingRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var values =
				from g in db.GrandChild
				group g by g.ParentID into gr
				select new JoinedValue { Key = gr.Key, Value = 3 };

			AssertNestedReads(db, values);
		}

		// SQLite and DuckDB, as NestedQueryReadsJoinedConstantAsNullOnMissingRow: a builder decision
		[Test]
		public void NestedQueryReadsJoinedParameterAsNullOnMissingRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var value = 3;

			var values =
				from g in db.GrandChild
				group g by g.ParentID into gr
				select new JoinedValue { Key = gr.Key, Value = Sql.Parameter(value) };

			AssertNestedReads(db, values);
		}

		// SQLite and DuckDB, as NestedQueryReadsJoinedConstantAsNullOnMissingRow: a builder decision
		[Test]
		public void NestedQueryReadsJoinedComputedValueAsNullOnMissingRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var values =
				from g in db.GrandChild
				group g by g.ParentID into gr
				select new JoinedValue { Key = gr.Key, Value = gr.Max(g => g.GrandChildID) ?? 5 };

			AssertNestedReads(db, values);
		}

		// SQLite and DuckDB, as NestedQueryReadsJoinedConstantAsNullOnMissingRow: a builder decision
		[Test]
		public void NestedQuerySeesMissingRowThroughConstantMarker([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			// The constant is the only value of the source that is never NULL, so it is what tells a missing row
			var firstGrandChildren =
				from g in db.GrandChild
				where g.ChildID == g.ParentID * 10 + 1 && g.GrandChildID == g.ParentID * 100 + 11
				select new { g.ParentID, g.GrandChildID, One = 1 };

			var isNull =
				from p in db.Parent
				from f in firstGrandChildren.LeftJoin(f => f.ParentID == p.ParentID)
				select new
				{
					p.ParentID,
					Missing = db.Child
						.Where(c => c.ParentID == p.ParentID && f == null)
						.Count(),
				};

			AssertQuery(isNull);

			var defaultValue =
				from p in db.Parent
				from f in firstGrandChildren
					.Where(f => f.ParentID == p.ParentID)
					.DefaultIfEmpty(new { ParentID = (int?)0, GrandChildID = (int?)9, One = 0 })
				select new
				{
					p.ParentID,
					Missing = db.Child
						.Where(c => c.ParentID == p.ParentID && f.GrandChildID == 9)
						.Count(),
				};

			AssertQuery(defaultValue);
		}

		// SQLite and DuckDB, as NestedQueryReadsJoinedConstantAsNullOnMissingRow: a builder decision
		[Test]
		public void SelectManyWithoutResultSelectorReadsJoinedConstantAsNullOnMissingRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var values =
				from g in db.GrandChild
				group g by g.ParentID into gr
				select new { gr.Key, Value = (int?)3 };

			var joined = db.Parent
				.SelectMany(p => values.LeftJoin(v => v.Key == p.ParentID));

			var flat = joined
				.Select(v => new { v.Value });

			AssertQuery(flat);

			var nested =
				from v in joined
				select new
				{
					v.Value,
					Missing = db.Child
						.Where(c => v.Value == null)
						.Count(),
				};

			AssertQuery(nested);
		}

		// SQLite and DuckDB, as NestedQueryReadsJoinedConstantAsNullOnMissingRow: a builder decision
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6943")]
		public void SelectManyWithoutResultSelectorSeesMissingRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var joined = db.Parent
				.SelectMany(p => db.GrandChild
					.Where(g => g.ParentID == p.ParentID)
					.DefaultIfEmpty());

			var matched = joined
				.Where(g => g != null)
				.Select(g => new { g!.GrandChildID });

			AssertQuery(matched);

			var missing = joined
				.Where(g => g == null)
				.Select(g => new { One = 1 });

			AssertQuery(missing);

			var all = joined
				.Select(g => new
				{
					Flag = g == null ? 0 : 1,
					Id   = g == null ? -1 : g.GrandChildID,
				});

			AssertQuery(all);
		}

		// SQLite and DuckDB read the value through a derived table of the nested query, Oracle computes the aggregate there as it is
		[Test]
		public void NestedAggregateOfJoinedConstantKeepsRows([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var values =
				from g in db.GrandChild
				group g by g.ParentID into gr
				select new JoinedValue { Key = gr.Key, Value = 3 };

			var query =
				from p in db.Parent
				from v in values.LeftJoin(v => v.Key == p.ParentID)
				select new
				{
					p.ParentID,
					Max = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Max(c => (int?)(v.Value ?? 7)),
					Sum = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Sum(c => v.Value ?? 7),
				};

			AssertQuery(query);

			// Each of these parents has its row in the joined source
			AssertQuery(query.Where(r => r.ParentID < 4));
		}

		[ActiveIssue(6534, Configuration = TestProvName.AllNativeAccess, Details = "The joined constant keeps its value on a missing row")]
		[ActiveIssue(6717, Configuration = TestProvName.AllMySql57, Details = "The server loses the joined constant under DISTINCT, and the keys of the detail query are DISTINCT")]
		[Test]
		public void NestedCollectionReadsJoinedConstantAsNullOnMissingRow(
			[DataSources]                                                           string               context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var values =
				from g in db.GrandChild
				group g by g.ParentID into gr
				select new JoinedValue { Key = gr.Key, Value = 3 };

			var projected =
				from p in db.Parent
				from v in values.LeftJoin(v => v.Key == p.ParentID)
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Values = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => v.Value ?? 7)
						.ToList(),
				};

			AssertQuery(projected);

			var filtered =
				from p in db.Parent
				from v in values.LeftJoin(v => v.Key == p.ParentID)
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Children = db.Child
						.Where(c => c.ParentID == p.ParentID && v.Value == null)
						.OrderBy(c => c.ChildID)
						.Select(c => c.ChildID)
						.ToList(),
				};

			AssertQuery(filtered);

			var nestedObjects =
				from c in db.Child
				where c.ChildID == 11 || c.ChildID == 21
				select new { c.ParentID, Inner = new { c.ChildID } };

			var ofNestedObject =
				from p in db.Parent
				from v in nestedObjects.LeftJoin(v => v.ParentID == p.ParentID)
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Values = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => (int?)v.Inner.ChildID)
						.ToList(),
				};

			AssertQuery(ofNestedObject);
		}

		[ActiveIssue(6536, Configuration = TestProvName.AllSQLite, ErrorMessage = "no such column",
			Details = "The ROW_NUMBER derived table selects the outer query's columns out of scope; measured on SQLite.MS and SQLite.Classic")]
		[Test]
		// SQLite and DuckDB, as NestedQueryReadsJoinedConstantAsNullOnMissingRow: a builder decision. DuckDB runs it as a LATERAL join
		public void NestedObjectReadsJoinedValueAsNullOnMissingRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var constants =
				from g in db.GrandChild
				group g by g.ParentID into gr
				select new JoinedValue { Key = gr.Key, Value = 3 };

			AssertNestedObject(constants);

			var computedValues =
				from g in db.GrandChild
				group g by g.ParentID into gr
				select new JoinedValue { Key = gr.Key, Value = gr.Max(g => g.GrandChildID) ?? 5 };

			AssertNestedObject(computedValues);

			void AssertNestedObject(IQueryable<JoinedValue> values)
			{
				var query =
					from p in db.Parent
					from v in values.LeftJoin(v => v.Key == p.ParentID)
					select new
					{
						p.ParentID,
						First = (
							from c in db.Child
							where c.ParentID == p.ParentID
							orderby c.ChildID
							select new { c.ChildID, Value = v.Value ?? 7 })
							.FirstOrDefault(),
					};

				AssertQuery(query);
			}
		}
	}
}
