using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Internal.Common;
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

		static string Items<T>(IEnumerable<T>? items)
		{
			if (items == null)
				return "null";

			var values = items
				.Select(i => i?.ToString() ?? "null")
				.OrderBy(s => s, StringComparer.Ordinal);

			return "[" + string.Join(",", values) + "]";
		}

		static string GrandChildIds(IEnumerable<GrandChild?>? grandChildren)
		{
			return Items(grandChildren?.Select(g => g?.GrandChildID));
		}

		// The child ids of each parent of the shared model, one list per collection, with the default element given for
		// parent 5, which has no children.
		static IEnumerable<string> ExpectedChildIds(params string[] defaultItems)
		{
			string?[] ids = ["[11]", "[21,22]", "[31,32,33]", "[41,42,43,44]", null, "[61,62,63,64,65,66]", "[77]"];

			for (var i = 0; i < ids.Length; i++)
			{
				var lists = defaultItems.Select(item => ids[i] ?? "[" + item + "]");

				yield return (i + 1) + "=" + string.Concat(lists);
			}
		}

		// Each collection ends in DefaultIfEmpty: it is loaded without it and DefaultIfEmpty runs over the loaded list, so no
		// detail query outer-joins its keys. Parent 5 has no children.
		[Test]
		public void EagerLoadedDefaultIfEmptyLoadsWithoutOuterJoin([DataSources] string context, [Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Nullable = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => (int?)c.ChildID)
						.DefaultIfEmpty()
						.ToList(),
					WithValue = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => c.ChildID)
						.DefaultIfEmpty(-1)
						.ToArray(),
					Bare = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => (int?)c.ChildID)
						.DefaultIfEmpty(),
					FromParent = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => c.ChildID)
						.DefaultIfEmpty(p.ParentID * 100)
						.ToList(),
				};

			var result = AssertQuery(query);

			// The bare collection reads the loaded list, not a Queryable.DefaultIfEmpty compiled again for every row.
			result
				.Select(r => r.Bare.Expression.NodeType)
				.ShouldAllBe(nodeType => nodeType == ExpressionType.Constant);

			var sql = GetCurrentBaselines();

			sql.ShouldNotContain("LEFT JOIN");
			sql.ShouldNotContain("not_null");
		}

		// The entity as the element: the default element is a null entity.
		// Native Access refuses the FROM-less UNION ALL key set the keyed strategies build for an entity collection (#6740).
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Query input must contain at least one table or query",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Query input must contain at least one table or query",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.CteUnion)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Query input must contain at least one table or query",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Query input must contain at least one table or query",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.CteUnion)]
		[Test]
		public void EagerLoadedEntityDefaultIfEmptyLoadsWithoutOuterJoin([DataSources] string context, [Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Children = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.DefaultIfEmpty()
						.ToList(),
				};

			AssertQuery(query);

			var sql = GetCurrentBaselines();

			sql.ShouldNotContain("LEFT JOIN");
			sql.ShouldNotContain("not_null");
		}

		// A nested collection that ends in DefaultIfEmpty beside one that keeps it in SQL (AsEnumerable after it).
		// Native Access refuses the FROM-less UNION ALL key set the keyed strategies build for the collection kept in SQL (#6740).
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Query input must contain at least one table or query",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Query input must contain at least one table or query",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.CteUnion)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Query input must contain at least one table or query",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.KeyedQuery)]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Query input must contain at least one table or query",
			AlsoWhenParameter = "strategy", AlsoWhenValue = EagerLoadingStrategy.CteUnion)]
		[Test]
		public void EagerLoadedNestedDefaultIfEmptyBesideOneKeptInSql([DataSources] string context, [Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Children = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => new
						{
							c.ChildID,
							GrandChildIds = db.GrandChild
								.Where(g => g.ChildID == c.ChildID)
								.OrderBy(g => g.GrandChildID)
								.Select(g => g.GrandChildID)
								.DefaultIfEmpty()
								.ToList(),
						})
						.DefaultIfEmpty()
						.ToList(),
					KeptInSql = db.Child
						.Where(c => c.ParentID == p.ParentID && c.ChildID > 25)
						.OrderBy(c => c.ChildID)
						.Select(c => (int?)c.ChildID)
						.DefaultIfEmpty()
						.AsEnumerable()
						.ToList(),
				};

			AssertQuery(query);

			// SQLite builds the kept collection with an outer join; under CteUnion the nested collection keeps one too
			if (context.IsAnyOf(TestProvName.AllSQLite) && strategy != EagerLoadingStrategy.CteUnion)
			{
				GetCurrentBaselines()
					.ShouldContain("LEFT JOIN");
			}
		}

		// The Enumerable overload, over a navigation.
		[Test]
		public void EagerLoadedEnumerableDefaultIfEmptyLoadsWithoutOuterJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Nullable = p.Children
						.Select(c => (int?)c.ChildID)
						.DefaultIfEmpty()
						.ToList(),
					WithValue = p.Children
						.Select(c => c.ChildID)
						.DefaultIfEmpty(-1)
						.ToArray(),
				})
				.ToList();

			// not AssertQuery: its expected side reads the parents back without their children
			result
				.Select(r => r.ParentID + "=" + Items(r.Nullable) + Items(r.WithValue))
				.ShouldBe(ExpectedChildIds("null", "-1"), ignoreOrder: true);

			var sql = GetCurrentBaselines();

			sql.ShouldNotContain("LEFT JOIN");
			sql.ShouldNotContain("not_null");
		}

		sealed class ParentIds
		{
			public int        ParentID { get; set; }
			public List<int>? Ids      { get; set; }
		}

		// The default value is read for each run, and the second value reuses the cached query.
		[Test, QueryCacheTest]
		public void EagerLoadedDefaultIfEmptyReadsCapturedValueEachRun([DataSources] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<ParentIds> Query(int defaultValue)
			{
				return db.Parent
					.Select(p => new ParentIds
					{
						ParentID = p.ParentID,
						Ids      = db.Child
							.Where(c => c.ParentID == p.ParentID)
							.OrderBy(c => c.ChildID)
							.Select(c => c.ChildID)
							.DefaultIfEmpty(defaultValue)
							.ToList(),
					});
			}

			AssertQuery(Query(-2));

			var misses = Query(-3)
				.GetCacheMissCount();

			AssertQuery(Query(-3));

			Query(-3)
				.GetCacheMissCount()
				.ShouldBe(misses);

			GetCurrentBaselines()
				.ShouldNotContain("LEFT JOIN");
		}

		[Test]
		public void EagerLoadedDefaultIfEmptyReadsCompiledParameter([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = CompiledQuery.Compile((ITestDataContext dc, int defaultValue) => dc.Parent
				.Select(p => new ParentIds
				{
					ParentID = p.ParentID,
					Ids      = dc.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => c.ChildID)
						.DefaultIfEmpty(defaultValue)
						.ToList(),
				}));

			var firstQuery = query(db, -2);
			var info       = firstQuery.GetCompiledQueryInfo();

			var first = firstQuery
				.ToList();

			// the second value reuses the compiled query
			var secondQuery = query(db, -3);

			secondQuery
				.GetCompiledQueryInfo()
				.ShouldBeSameAs(info);

			var second = secondQuery
				.ToList();

			// not AssertQuery: the query comes from a compiled query, which its expected side cannot run
			first
				.Select(r => r.ParentID + "=" + Items(r.Ids))
				.ShouldBe(ExpectedChildIds("-2"), ignoreOrder: true);

			second
				.Select(r => r.ParentID + "=" + Items(r.Ids))
				.ShouldBe(ExpectedChildIds("-3"), ignoreOrder: true);

			GetCurrentBaselines()
				.ShouldNotContain("LEFT JOIN");
		}

		static class UserDefaultIfEmpty
		{
			// Named like the BCL operator and marked [IsQueryable], so linq2db builds it as DefaultIfEmpty in SQL; this body,
			// which always appends a default element, is not run.
			[IsQueryable]
			public static IEnumerable<T> DefaultIfEmpty<T>(IEnumerable<T> source)
			{
				return source.Concat(new T[] { default! });
			}
		}

		// Only the BCL DefaultIfEmpty moves to the client. The recogniser runs before any provider step, and SQLite builds the
		// user method in SQL.
		[Test]
		public void EagerLoadedUserDefaultIfEmptyKeepsServerReading([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Ids = UserDefaultIfEmpty
						.DefaultIfEmpty(db.Child
							.Where(c => c.ParentID == p.ParentID)
							.Select(c => (int?)c.ChildID))
						.ToList(),
				})
				.ToList();

			// not AssertQuery: its expected side would run the method's body, which linq2db does not run
			result
				.Select(r => r.ParentID + "=" + Items(r.Ids))
				.ShouldBe(ExpectedChildIds("null"), ignoreOrder: true);

			// the detail query still builds it with an outer join
			GetCurrentBaselines()
				.ShouldContain("LEFT JOIN");
		}

		// Set-operation parts keep DefaultIfEmpty in SQL: SQL Server and PostgreSQL build it there with an outer join.
		[ActiveIssue(6739, Configuration = ProviderName.PostgreSQL92, ErrorMessage = "type \"int32\" does not exist", Details = "PostgreSQL 9.2 has no LATERAL, so the parts run DefaultIfEmpty on the client and lift its default as (-1)::Int32, Array[]")]
		[Test]
		public void EagerLoadedDefaultIfEmptyInConcatParts([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var firstPart = db.Parent
				.Where(p => p.ParentID < 4)
				.Select(p => new
				{
					p.ParentID,
					Ids = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => c.ChildID)
						.DefaultIfEmpty(-1)
						.ToList(),
				});

			var secondPart = db.Parent
				.Where(p => p.ParentID >= 4)
				.Select(p => new
				{
					p.ParentID,
					Ids = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.Select(c => c.ChildID)
						.DefaultIfEmpty(-2)
						.ToList(),
				});

			var query = firstPart
				.Concat(secondPart);

			AssertQuery(query);

			if (context.IsAnyOf(TestProvName.AllSqlServer2008Plus, TestProvName.AllPostgreSQL95Plus))
			{
				GetCurrentBaselines()
					.ShouldContain("LEFT JOIN");
			}
		}

		// Read through an outer-joined row that is missing (parent 5), a collection whose DefaultIfEmpty runs on the client reads
		// DefaultIfEmpty of an empty list, as a bare collection reads an empty list; a ToList over it reads null.
		[Test]
		public void EagerLoadedDefaultIfEmptyThroughMissingOuterRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => new
					{
						c.ChildID,
						Nullable = db.GrandChild
							.Where(g => g.ChildID == c.ChildID)
							.Select(g => g.GrandChildID)
							.DefaultIfEmpty(),
						Cast = (IEnumerable<int?>)db.GrandChild
							.Where(g => g.ChildID == c.ChildID)
							.Select(g => g.GrandChildID)
							.DefaultIfEmpty(),
						Navigation = c.GrandChildren
							.Select(g => g.GrandChildID)
							.DefaultIfEmpty(),
						NavigationEntity = c.GrandChildren
							.DefaultIfEmpty(),
						Entity = db.GrandChild
							.Where(g => g.ChildID == c.ChildID)
							.DefaultIfEmpty(),
						WithValue = db.GrandChild
							.Where(g => g.ChildID == c.ChildID)
							.Select(g => g.GrandChildID)
							.DefaultIfEmpty(-1),
						NonNullable = db.GrandChild
							.Where(g => g.ChildID == c.ChildID)
							.Select(g => g.GrandChildID ?? 0)
							.DefaultIfEmpty(),
						FromRow = db.GrandChild
							.Where(g => g.ChildID == c.ChildID)
							.Select(g => g.GrandChildID ?? 0)
							.DefaultIfEmpty(c.ChildID),
						Listed = db.GrandChild
							.Where(g => g.ChildID == c.ChildID)
							.Select(g => g.GrandChildID)
							.DefaultIfEmpty()
							.ToList(),
					})
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					c.ChildID,
					c.Nullable,
					c.Cast,
					c.Navigation,
					c.NavigationEntity,
					c.Entity,
					c.WithValue,
					c.NonNullable,
					c.FromRow,
					c.Listed,
				};

			var rows = query
				.ToList();

			var result = rows
				.Select(r => string.Join(
					" ",
					r.ParentID,
					r.ChildID,
					Items(r.Nullable),
					Items(r.Cast),
					Items(r.Navigation),
					GrandChildIds(r.NavigationEntity),
					GrandChildIds(r.Entity),
					Items(r.WithValue),
					Items(r.NonNullable),
					Items(r.FromRow),
					Items(r.Listed)));

			// not AssertQuery: its expected side reads the collections of a missing child as null where the database reads
			// DefaultIfEmpty of an empty list, and reads the navigations back without their items
			var expected = new List<string>();

			foreach (var p in Parent)
			{
				var children = Child
					.Where(c => c.ParentID == p.ParentID)
					.ToList();

				if (children.Count == 0)
				{
					expected.Add($"{p.ParentID} 0 [null] [null] [null] [null] [null] [-1] [0] [0] null");
				}

				foreach (var c in children)
				{
					var ids = GrandChild
						.Where(g => g.ChildID == c.ChildID)
						.Select(g => g.GrandChildID)
						.ToList();

					var nonNullable = ids.ConvertAll(id => id ?? 0);
					var nullable    = Items(ids.DefaultIfEmpty());

					expected.Add(string.Join(
						" ",
						p.ParentID,
						c.ChildID,
						nullable,
						nullable,
						nullable,
						nullable,
						nullable,
						Items(ids.DefaultIfEmpty(-1)),
						Items(nonNullable.DefaultIfEmpty()),
						Items(nonNullable.DefaultIfEmpty(c.ChildID)),
						nullable));
				}
			}

			result
				.ShouldBe(expected, ignoreOrder: true);
		}

		// Set-operation parts read null for the DefaultIfEmpty collection of a missing outer-joined row (parent 5, in both
		// parts) where SQL could not build it: SQLite, and native Access through its own missing-row marker. SQL Server and
		// PostgreSQL build it in SQL and read [0]; the other providers are not probed for this shape.
		[Test]
		public void EagerLoadedDefaultIfEmptyInConcatPartsThroughMissingOuterRow([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var firstPart =
				from p in db.Parent
				where p.ParentID <= 5
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => new
					{
						c.ChildID,
						Ids = db.GrandChild
							.Where(g => g.ChildID == c.ChildID)
							.OrderBy(g => g.GrandChildID)
							.Select(g => g.GrandChildID ?? 0)
							.DefaultIfEmpty(),
					})
					.DefaultIfEmpty()
				select new { p.ParentID, c.Ids };

			var secondPart =
				from p in db.Parent
				where p.ParentID >= 5
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => new
					{
						c.ChildID,
						Ids = db.GrandChild
							.Where(g => g.ChildID == c.ChildID)
							.OrderBy(g => g.GrandChildID)
							.Select(g => g.GrandChildID ?? 0)
							.DefaultIfEmpty(),
					})
					.DefaultIfEmpty()
				select new { p.ParentID, c.Ids };

			var result = AssertQuery(firstPart.Concat(secondPart));

			result
				.Where(r => r.ParentID == 5)
				.Select(r => Items(r.Ids))
				.ShouldBe(["null", "null"]);
		}

		// DefaultIfEmpty() gives default(T), as LINQ to Objects does, whatever SetDefaultValue maps for the type.
		[Test]
		public void EagerLoadedDefaultIfEmptyIgnoresMappedDefault([DataSources] string context)
		{
			var ms = new MappingSchema();
			ms.SetDefaultValue(typeof(int), -5);

			using var db = GetDataContext(context, ms);

			var result = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Ids = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => c.ChildID)
						.DefaultIfEmpty()
						.ToList(),
					Navigation = p.Children
						.Select(c => c.ChildID)
						.DefaultIfEmpty()
						.ToList(),
				})
				.ToList();

			// not AssertQuery: its expected side reads the parents back without their children
			result
				.Select(r => r.ParentID + "=" + Items(r.Ids) + Items(r.Navigation))
				.ShouldBe(ExpectedChildIds("0", "0"), ignoreOrder: true);
		}
	}
}
