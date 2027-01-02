using System.Linq;

using LinqToDB;
using LinqToDB.DataProvider.Access;
using LinqToDB.DataProvider.MySql;
using LinqToDB.DataProvider.Oracle;
using LinqToDB.DataProvider.PostgreSQL;
using LinqToDB.DataProvider.SqlCe;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Linq;

using Tests.Model;

namespace Tests.Extensions
{
	[TestFixture]
	public class QueryExtensionTests : TestBase
	{
		[Test]
		public void SelfJoinWithDifferentHintTest([NorthwindDataContext] string context)
		{
			using var db = new NorthwindDB(context);

			var query =
				from p in db.GetTable<JoinOptimizeTests.AdressEntity>().TableHint("NOLOCK")
				join a in db.GetTable<JoinOptimizeTests.AdressEntity>()
					on p.Id equals a.Id //PK column
				select p;

			BaselinesManager.LogQuery(query.ToSqlQuery().Sql);

			Assert.That(query.GetTableSource().Joins, Has.Count.EqualTo(1));
		}

		[Test]
		public void SelfJoinWithDifferentHintTest2([NorthwindDataContext(true)] string context)
		{
			using var db = new NorthwindDB(context);
			using var tb = db.CreateLocalTable<JoinOptimizeTests.AdressEntity>();

			var query =
				from p in db.GetTable<JoinOptimizeTests.AdressEntity>().TableHint("NOLOCK")
				join a in db.GetTable<JoinOptimizeTests.AdressEntity>().TableHint("READUNCOMMITTED")
					on p.Id equals a.Id //PK column
				select p;

			query.ToArray();

			Assert.That(query.GetTableSource().Joins, Has.Count.EqualTo(1));
		}

		[Test]
		public void DatabaseSpecificTest([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var q =
			(
				from t in db.Child.TableID("ch")
					.AsSqlServer()
						.WithNoLock()
						.WithNoWait()
					.AsSqlCe()
						.WithNoLock()
					.AsOracle()
						.FullHint()
						.HashHint()
					.AsMySql()
						.UseIndexHint("IX_ChildIndex")
					.AsSQLite()
						.NotIndexedHint()
				select t
			)
			.AsSqlServer()
				.WithReadUncommittedInScope()
				.OptionRecompile()
			.AsOracle()
				.ParallelHint(2)
			.AsAccess()
				.WithOwnerAccessOption()
			.AsMySql()
				.MaxExecutionTimeHint(1000)
			.AsPostgreSQL()
				.ForShareHint(Sql.TableAlias("ch"));

			_ = q.ToList();

			string sqlCeHints, sqlServerHints, oracleHints, mySqlHints, accessHints, postgreSQLHints, sqliteHints;

			var testSql = new[]
			{
				accessHints     = "WITH OWNERACCESS OPTION",
				oracleHints     = "SELECT /*+ FULL(t) HASH(t) PARALLEL(2) */",
				mySqlHints      = "SELECT /*+ MAX_EXECUTION_TIME(1000) */",
				sqlCeHints      = "[Child] [t] WITH (NoLock)",
				sqlServerHints  = "[Child] [t] WITH (NoLock, NoWait, ReadUncommitted)",
				postgreSQLHints = "FOR SHARE OF t",
				sqliteHints     = "NOT INDEXED",
			};

			string? current = null;

			if      (context.IsAnyOf(TestProvName.AllAccess    )) current = accessHints;
			else if (context.IsAnyOf(TestProvName.AllOracle    )) current = oracleHints;
			else if (context.IsAnyOf(TestProvName.AllMySql     )) current = mySqlHints;
			else if (context.IsAnyOf(ProviderName.SqlCe        )) current = sqlCeHints;
			else if (context.IsAnyOf(TestProvName.AllSqlServer )) current = sqlServerHints;
			else if (context.IsAnyOf(TestProvName.AllPostgreSQL)) current = postgreSQLHints;
			else if (context.IsAnyOf(TestProvName.AllSQLite    )) current = sqliteHints;

			if (current != null)
			{
				foreach (var sql in testSql)
				{
					if (sql == current) Assert.That(LastQuery, Contains.Substring(sql));
					else                Assert.That(LastQuery, Is.Not.Contains(sql));
				}
			}
		}

		[Test]
		public void UnionTest([DataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);

			var q =
			(
				from t in db.Child.TableID("ch")
				select t
			)
			.Union
			(
				from t in db.Child
				where t.ChildID < 10
				select t
			)
			.AsSqlServer()
				.WithReadUncommittedInScope()
				.OptionRecompile()
			.AsOracle()
				.ParallelHint(2)
			.AsAccess()
				.WithOwnerAccessOption()
			.AsMySql()
				.MaxExecutionTimeHint(1000)
			;

			_ = q.ToList();
		}

		[Table]
		sealed class LockRow
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Value { get; set; }
		}

		// ForUpdateHint is the PostgreSQL and MySQL specific API, and the report measured both: there is no control provider.
		[ActiveIssue(6703, ErrorMessage = "String containing \"FOR UPDATE\"{0}But was",
			Details = "The SQL has neither the join nor FOR UPDATE. Measured on PostgreSQL 9.5, 18 and 19, MySQL 5.7 and 8 (MySqlConnector) and MariaDB 11; the other versions and MySql.Data were not run. A refusal turns this red too")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6703")]
		public void LeftJoinRemovalKeepsForUpdateHint(
			[IncludeDataSources(true, TestProvName.AllPostgreSQL95Plus, TestProvName.AllMySql)] string context,
			[Values] bool alwaysFalseCondition)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new LockRow { Id = 1, Value = 1 },
				new LockRow { Id = 2, Value = 0 },
			});

			var locked = context.IsAnyOf(TestProvName.AllMySql)
				? table
					.AsQueryable()
					.AsMySql()
					.ForUpdateHint()
				: (IQueryable<LockRow>)table
					.AsPostgreSQL()
					.ForUpdateHint();

			var query = alwaysFalseCondition
				? from x in table
				  from y in locked.LeftJoin(y => false)
				  select x
				: from x in table
				  from y in locked
						.HasUniqueKey(r => r.Id)
						.LeftJoin(y => y.Id == x.Value)
				  select x;

			var ids = query
				.ToList()
				.Select(r => r.Id)
				.OrderBy(id => id)
				.ToList();

			ids.ShouldBe([1, 2]);
			Assert.That(LastQuery, Does.Contain("FOR UPDATE"));
		}

		// SQLite is the provider of the report. On SQL Server the hint is active, which is the control.
		[ActiveIssue(6761, Configuration = TestProvName.AllSQLite, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "could not be converted to SQL.{0}.WithNoLock()",
			Details = "The compiled query throws instead of ignoring the SQL Server table hint. Measured on SQLite.MS and SQLite.Classic; the MiniProfiler configurations were not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6761")]
		public void InactiveProviderHintIsIgnored([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var query = CompiledQuery.Compile((IDataContext dc) => dc
				.GetTable<Parent>()
				.AsSqlServer()
				.WithNoLock()
				.ToList());

			var ids = query(db)
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			// the first use of Parent in a run loads it and replaces LastQuery
			var sql = LastQuery;

			ids.ShouldBe(Parent.Select(p => p.ParentID).OrderBy(id => id));
			Assert.That(sql, context.IsAnyOf(TestProvName.AllSqlServer) ? Does.Contain("NoLock") : Does.Not.Contain("NoLock"));
		}

		// SQLite is the provider of the report. On SQL Server the hint is active, which is the control.
		[ActiveIssue(6761, Configuration = TestProvName.AllSQLite, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "could not be converted to SQL.{0}.WithNoLockInScope()",
			Details = "The compiled query throws instead of ignoring the SQL Server tables-in-scope hint. Measured on SQLite.MS and SQLite.Classic; the MiniProfiler configurations were not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6761")]
		public void InactiveProviderInScopeHintIsIgnoredInCompiledQuery([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var query = CompiledQuery.Compile((IDataContext dc) => dc
				.GetTable<Parent>()
				.Where(p => p.ParentID > 1)
				.AsSqlServer()
				.WithNoLockInScope()
				.ToList());

			var ids = query(db)
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			// the first use of Parent in a run loads it and replaces LastQuery
			var sql = LastQuery;

			var expected = Parent
				.Where(p => p.ParentID > 1)
				.Select(p => p.ParentID)
				.OrderBy(id => id);

			ids.ShouldBe(expected);
			Assert.That(sql,context.IsAnyOf(TestProvName.AllSqlServer) ? Does.Contain("NoLock") : Does.Not.Contain("NoLock"));
		}

		// SQLite is the provider of the report. On SQL Server the hint is active, which is the control.
		[ActiveIssue(6761, Configuration = TestProvName.AllSQLite, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "could not be converted to SQL.{0}.WithNoLockInScope(){1}.Any()",
			Details = "The query throws instead of ignoring the SQL Server tables-in-scope hint of the correlated subquery. Measured on SQLite.MS and SQLite.Classic; the MiniProfiler configurations were not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6761")]
		public void InactiveProviderHintIsIgnoredInCorrelatedSubquery([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => db.Child
					.Where(c => c.ParentID == p.ParentID)
					.AsSqlServer()
					.WithNoLockInScope()
					.Any());

			var ids = query
				.ToList()
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			// the first use of Parent and Child in a run loads them and replaces LastQuery
			var sql = LastQuery;

			var expected = Parent
				.Where(p => Child.Any(c => c.ParentID == p.ParentID))
				.Select(p => p.ParentID)
				.OrderBy(id => id);

			ids.ShouldBe(expected);
			Assert.That(sql,context.IsAnyOf(TestProvName.AllSqlServer) ? Does.Contain("NoLock") : Does.Not.Contain("NoLock"));
		}

		// The report runs this shape on SQL Server, where one of the two hint providers is the active one.
		[ActiveIssue(6761, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "could not be converted to SQL.{0}.NoBkaHint()",
			Details = "The compiled query throws instead of ignoring the MySQL hint beside the SQL Server one. Measured on SQL Server 2017, 2022 and 2025 (Microsoft.Data.SqlClient); the other versions and System.Data.SqlClient were not run")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6761")]
		public void InactiveProviderHintIsIgnoredBesideActiveOne([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);

			var query = CompiledQuery.Compile((IDataContext dc) => dc
				.GetTable<Parent>()
				.AsSqlServer()
				.WithNoLock()
				.AsMySql()
				.NoBkaHint()
				.ToList());

			var ids = query(db)
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			// the first use of Parent in a run loads it and replaces LastQuery
			var sql = LastQuery;

			ids.ShouldBe(Parent.Select(p => p.ParentID).OrderBy(id => id));
			Assert.That(sql, Does.Contain("NoLock"));
			Assert.That(sql, Does.Not.Contain("NO_BKA"));
		}
	}
}
