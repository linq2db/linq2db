using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

#region ReSharper disable
// ReSharper disable ConvertToConstant.Local
#endregion

namespace Tests.xUpdate
{
	[TestFixture]
	public class DeleteTests : TestBase
	{
		[Test]
		public void Delete1([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var parent = new Parent1 { ParentID = 1001, Value1 = 1001 };

				db.Delete(parent);
				db.Insert(parent);

				Assert.That(db.Parent.Count(p => p.ParentID == parent.ParentID), Is.EqualTo(1));
				var cnt = db.Parent.Delete(p => p.ParentID == parent.ParentID);
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));
				Assert.That(db.Parent.Count(p => p.ParentID == parent.ParentID), Is.Zero);
			}
		}

		[Test]
		public void Delete2([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				var parent = new Parent1 { ParentID = 1001, Value1 = 1001 };

				db.Delete(parent);
				db.Insert(parent);

				Assert.That(db.Parent.Count(p => p.ParentID == parent.ParentID), Is.EqualTo(1));
				var cnt = db.Parent.Where(p => p.ParentID == parent.ParentID).Delete();
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(1));
				Assert.That(db.Parent.Count(p => p.ParentID == parent.ParentID), Is.Zero);
			}
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void Delete3([DataSources(TestProvName.AllInformix, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				db.Child.Delete(c => new[] { 1001, 1002 }.Contains(c.ChildID));

				db.Child.Insert(() => new Child { ParentID = 1, ChildID = 1001 });
				db.Child.Insert(() => new Child { ParentID = 1, ChildID = 1002 });
				using (Assert.EnterMultipleScope())
				{
					Assert.That(db.Child.Count(c => c.ParentID == 1), Is.EqualTo(3));
					Assert.That(db.Child.Where(c => c.Parent!.ParentID == 1 && new[] { 1001, 1002 }.Contains(c.ChildID)).Delete(), Is.EqualTo(2));
				}

				Assert.That(db.Child.Count(c => c.ParentID == 1), Is.EqualTo(1));
			}
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void Delete4([DataSources(TestProvName.AllInformix, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (new RestoreBaseTables(db))
			{
				db.GrandChild1.Delete(gc => new[] { 1001, 1002 }.Contains(gc.GrandChildID!.Value));

				db.GrandChild.Insert(() => new GrandChild { ParentID = 1, ChildID = 1, GrandChildID = 1001 });
				db.GrandChild.Insert(() => new GrandChild { ParentID = 1, ChildID = 2, GrandChildID = 1002 });
				using (Assert.EnterMultipleScope())
				{
					Assert.That(db.GrandChild1.Count(gc => gc.ParentID == 1), Is.EqualTo(3));
					Assert.That(db.GrandChild1.Where(gc => gc.Parent!.ParentID == 1 && new[] { 1001, 1002 }.Contains(gc.GrandChildID!.Value)).Delete(), Is.EqualTo(2));
				}

				Assert.That(db.GrandChild1.Count(gc => gc.ParentID == 1), Is.EqualTo(1));
			}
		}

		[Test]
		public void Delete5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var values = new[] { 1001, 1002 };

			db.Parent.Delete(_ => _.ParentID > 1000);

			try
			{
				db.Parent.Delete(_ => _.ParentID > 1000);
			}
			finally
			{
				db.Parent.Insert(() => new Parent { ParentID = values[0], Value1 = 1 });
				db.Parent.Insert(() => new Parent { ParentID = values[1], Value1 = 1 });

				Assert.That(db.Parent.Count(_ => _.ParentID > 1000), Is.EqualTo(2));
				var cnt = db.Parent.Delete(_ => values.Contains(_.ParentID));
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(2));
				Assert.That(db.Parent.Count(_ => _.ParentID > 1000), Is.Zero);
			}
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void AlterDelete([DataSources(false, TestProvName.AllInformix, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var q =
				from p in db.Parent
				join ch in db.Child on p.ParentID equals ch.ParentID into lj1
				from ch in lj1.DefaultIfEmpty()
				where (ch != null && ch.ParentID == -1) || (ch == null && p.ParentID == -1)
				select p;

			q.Delete();
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedDelete)]
		public void DeleteMany1([DataSources(false)] string context)
		{
			using var db = GetDataContext(context);
			db.Parent.Insert(() => new Parent { ParentID = 1001 });
			db.Child.Insert(() => new Child { ParentID = 1001, ChildID = 1 });
			db.Child.Insert(() => new Child { ParentID = 1001, ChildID = 2 });

			try
			{
				var q =
					from p in db.Parent
					where p.ParentID >= 1000
					select p;

				var n = q.SelectMany(p => p.Children).Delete();

				Assert.That(n, Is.GreaterThanOrEqualTo(2));
			}
			finally
			{
				db.Child.Delete(c => c.ParentID >= 1000);
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		// Not the table name: the direct run trips on /local/GrandChild and the remote one on /local/Parent.
		[ActiveIssue(5597, Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "Conflict with existing key.")]
		[Test]
		public void DeleteMany2([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			// The seeding inserts belong inside the try: this test is gated on a failure that happens while
			// seeding, and rows written before it would otherwise outlive the run and poison the next one.
			try
			{
				db.Parent.Insert(() => new Parent { ParentID = 1001 });
				db.Child.Insert(() => new Child { ParentID = 1001, ChildID = 1 });
				db.GrandChild.Insert(() => new GrandChild { ParentID = 1001, ChildID = 1, GrandChildID = 1 });
				db.GrandChild.Insert(() => new GrandChild { ParentID = 1001, ChildID = 1, GrandChildID = 2 });
				db.GrandChild.Insert(() => new GrandChild { ParentID = 1001, ChildID = 1, GrandChildID = 3 });
				db.Child.Insert(() => new Child { ParentID = 1001, ChildID = 2 });
				db.GrandChild.Insert(() => new GrandChild { ParentID = 1001, ChildID = 2, GrandChildID = 1 });
				db.GrandChild.Insert(() => new GrandChild { ParentID = 1001, ChildID = 2, GrandChildID = 2 });
				db.GrandChild.Insert(() => new GrandChild { ParentID = 1001, ChildID = 2, GrandChildID = 3 });

				var q =
					from p in db.Parent
					where p.ParentID >= 1000
					select p;

				var n1 = q.SelectMany(p => p.Children.SelectMany(c => c.GrandChildren)).Delete();
				var n2 = q.SelectMany(p => p.Children).                                 Delete();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(n1, Is.EqualTo(6));
					Assert.That(n2, Is.EqualTo(2));
				}
			}
			finally
			{
				db.GrandChild.Delete(c => c.ParentID >= 1000);
				db.Child.Delete(c => c.ParentID >= 1000);
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedDelete)]
		[Test]
		public void DeleteMany3([DataSources] string context)
		{
			var ids = new[] { 1001 };

			using var db = GetDataContext(context);
			db.GrandChild.Delete(c => c.ParentID >= 1000);
			db.Child.Delete(c => c.ParentID >= 1000);
			db.Parent.Delete(c => c.ParentID >= 1000);

			db.Parent.Insert(() => new Parent { ParentID = 1001 });
			db.Child.Insert(() => new Child { ParentID = 1001, ChildID = 1 });
			db.GrandChild.Insert(() => new GrandChild { ParentID = 1001, ChildID = 1, GrandChildID = 1 });
			db.GrandChild.Insert(() => new GrandChild { ParentID = 1001, ChildID = 1, GrandChildID = 2 });

			try
			{
				var q =
					from p in db.Parent
					where ids.Contains(p.ParentID)
					select p;

				var n1 = q.SelectMany(p => p.Children).SelectMany(gc => gc.GrandChildren).Delete();

				Assert.That(n1, Is.EqualTo(2));
			}
			finally
			{
				db.GrandChild.Delete(c => c.ParentID >= 1000);
				db.Child.Delete(c => c.ParentID >= 1000);
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2549")]
		public void DeleteTakeNotOrdered(
			[DataSources(
				TestProvName.AllAccess,
				TestProvName.AllClickHouse,
				TestProvName.AllInformix,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSapHana,
				ProviderName.SqlCe,
				TestProvName.AllYdb,
				TestProvName.AllDuckDB,
				TestProvName.AllSQLite
			)]
			string context)
		{
			using var db = GetDataContext(context);
			try
			{
				db.Parent.Delete(c => c.ParentID >= 1000);

				for (var i = 0; i < 10; i++)
					db.Insert(new Parent { ParentID = 1000 + i, Value1 = 1000 + i });

				var rowsAffected = db.Parent
						.Where(p => p.ParentID >= 1000)
						.Take(5)
						.Delete();

				Assert.That(rowsAffected, Is.EqualTo(5));
			}
			finally
			{
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2549")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_DeleteWithTopOrderBy)]
		public void DeleteTakeOrdered([DataSources(
				TestProvName.AllAccess,
				TestProvName.AllClickHouse,
				TestProvName.AllInformix,
				ProviderName.SqlCe,
				TestProvName.AllYdb,
				TestProvName.AllDuckDB,
				TestProvName.AllSQLite,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSapHana,
				TestProvName.AllOracle
			)] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				using (new DisableLogging())
				{
					db.Parent.Delete(c => c.ParentID >= 1000);
					for (var i = 0; i < 10; i++)
						db.Insert(new Parent { ParentID = 1000 + i, Value1 = 1000 + i });
				}

				var entities =
					from x in db.Parent
					where x.ParentID > 1000
					orderby x.ParentID descending
					select x;

				var rowsAffected = entities
						.Take(5)
						.Delete();

				Assert.That(rowsAffected, Is.EqualTo(5));
				var data = db.Parent.Where(p => p.ParentID >= 1000).OrderBy(p => p.ParentID).Select(r => r.Value1!.Value).ToArray();
				Assert.That(data, Is.EqualTo(new int[] { 1000, 1001, 1002, 1003, 1004 }));
			}
			finally
			{
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_DeleteWithTopOrderBy)]
		public void DeleteSkipTakeOrdered([DataSources(
				TestProvName.AllAccess,
				TestProvName.AllClickHouse,
				TestProvName.AllInformix,
				ProviderName.SqlCe,
				TestProvName.AllYdb,
				TestProvName.AllDuckDB,
				TestProvName.AllSQLite,
				TestProvName.AllMySql,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSapHana,
				TestProvName.AllOracle
			)] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				using (new DisableLogging())
				{
					db.Parent.Delete(c => c.ParentID >= 1000);
					for (var i = 0; i < 10; i++)
						db.Insert(new Parent { ParentID = 1000 + i, Value1 = 1000 + i });
				}

				var entities =
					from x in db.Parent
					where x.ParentID > 1000
					orderby x.ParentID descending
					select x;

				var rowsAffected = entities
					.Skip(2)
					.Take(5)
					.Delete();

				Assert.That(rowsAffected, Is.EqualTo(5));
				var data = db.Parent.Where(p => p.ParentID >= 1000).OrderBy(p => p.ParentID).Select(r => r.Value1!.Value).ToArray();
				Assert.That(data, Is.EqualTo(new int[] { 1000, 1001, 1002, 1008, 1009 }));
			}
			finally
			{
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Sybase.Error_DeleteWithSkip)]
		public void DeleteSkipTakeNotOrdered([DataSources(
				TestProvName.AllAccess,
				TestProvName.AllClickHouse,
				TestProvName.AllInformix,
				ProviderName.SqlCe,
				TestProvName.AllYdb,
				TestProvName.AllDuckDB,
				TestProvName.AllSQLite,
				TestProvName.AllMySql,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSapHana,
				TestProvName.AllOracle
			)] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				using (new DisableLogging())
				{
					db.Parent.Delete(c => c.ParentID >= 1000);
					for (var i = 0; i < 10; i++)
						db.Insert(new Parent { ParentID = 1000 + i, Value1 = 1000 + i });
				}

				var entities =
					from x in db.Parent
					where x.ParentID > 1000
					select x;

				var rowsAffected = entities
						.Skip(6)
						.Take(5)
						.Delete();

				Assert.That(rowsAffected, Is.EqualTo(3));
			}
			finally
			{
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		[ActiveIssue(6394, Configuration = TestProvName.AllFirebird, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}7{1}but was",
			Details = "Skip(2) without Take is dropped from the Firebird DELETE, so all 9 matching rows are deleted; measured on Firebird 5")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6394")]
		// Firebird: BuildOffsetLimit renders paging for UPDATE and DELETE only with a Take, so a Skip alone is dropped; DuckDB cannot be the control
		public void DeleteSkipWithoutTakeFirebird([IncludeDataSources(true, TestProvName.AllFirebird)] string context)
		{
			using var db = GetDataContext(context);
			using var _  = new RestoreBaseTables(db);
			try
			{
				using (new DisableLogging())
				{
					db.Parent.Delete(c => c.ParentID >= 1000);
					for (var i = 0; i < 10; i++)
						db.Insert(new Parent { ParentID = 1000 + i, Value1 = 1000 + i });
				}

				var entities =
					from x in db.Parent
					where x.ParentID > 1000
					orderby x.ParentID descending
					select x;

				var rowsAffected = entities
					.Skip(2)
					.Delete();

				rowsAffected.ShouldBe(7);

				var data = db.Parent
					.Where(p => p.ParentID >= 1000)
					.OrderBy(p => p.ParentID)
					.Select(r => r.Value1!.Value)
					.ToArray();

				data.ShouldBe(new int[] { 1000, 1008, 1009 });
			}
			finally
			{
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		[ActiveIssue(6411, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}8{1}but was",
			Details = "Skip(2) without Take is dropped from the SQLite DELETE, so all 10 rows are deleted; measured on SQLite.MS and SQLite.Classic")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6411")]
		// SQLite: it cannot render Skip without Take, so a Skip-only DELETE removes every row; DuckDB cannot be the control (invalid DELETE ... OFFSET)
		public void DeleteSkipWithoutTakeNotSilentlyDropped([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var _  = new RestoreBaseTables(db);
			try
			{
				using (new DisableLogging())
				{
					db.Parent.Delete(c => c.ParentID >= 1000);
					for (var i = 0; i < 10; i++)
						db.Insert(new Parent { ParentID = 1000 + i, Value1 = 1000 + i });
				}

				// unordered: SQLite rejects DELETE ... ORDER BY, so only the row count is deterministic
				var entities =
					from x in db.Parent
					where x.ParentID >= 1000
					select x;

				var rowsAffected = entities
					.Skip(2)
					.Delete();

				rowsAffected.ShouldBe(8);

				db.Parent
					.Count(p => p.ParentID >= 1000)
					.ShouldBe(2);
			}
			finally
			{
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		[ActiveIssue(6419, Configurations = [TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllFirebird, TestProvName.AllOracle12Plus], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}2{1}but was",
			Details = "Take(2) is lost in the correlated EXISTS rewrite, so all 5 matching rows are deleted; measured on SQLite.MS, SQLite.Classic, PostgreSQL 18, Firebird 5; CI also: Oracle 12+ Managed")]
		[ActiveIssue(6419, Configuration = TestProvName.AllDuckDB, ErrorTypeName = "DuckDB.NET.Data.DuckDBException", ErrorMessage = "Non-constant limit not supported in correlated subquery",
			Details = "The correlated EXISTS rewrite carries the parameterized LIMIT, which DuckDB rejects; measured on DuckDB")]
		[ActiveIssue(6419, Configuration = ProviderName.Oracle11Managed, ErrorTypeName = "Oracle.ManagedDataAccess.Client.OracleException", ErrorMessage = "ORA-00904",
			Details = "The correlated EXISTS rewrite nests the outer DELETE alias below the ROWNUM subquery, beyond Oracle 11's correlation depth; measured on Oracle.11.Managed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6419")]
		public void DeleteTakeOverAssociationJoin([IncludeDataSources(
				true,
				TestProvName.AllSQLite,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracle,
				TestProvName.AllFirebird,
				TestProvName.AllDuckDB
			)] string context)
		{
			using var db = GetDataContext(context);
			using var _  = new RestoreBaseTables(db);
			try
			{
				using (new DisableLogging())
				{
					db.Child.Delete(c => c.ParentID >= 1000);
					db.Parent.Delete(c => c.ParentID >= 1000);
					db.Insert(new Parent { ParentID = 1000, Value1 = 1000 });
					for (var i = 1; i <= 5; i++)
						db.Insert(new Child { ParentID = 1000, ChildID = i });
				}

				var query =
					from c in db.Child
					where c.Parent!.Value1 == 1000
					orderby c.ChildID
					select c;

				var rowsAffected = query
					.Take(2)
					.Delete();

				rowsAffected.ShouldBe(2);

				var data = db.Child
					.Where(c => c.ParentID == 1000)
					.OrderBy(c => c.ChildID)
					.Select(c => c.ChildID)
					.ToArray();

				data.ShouldBe(new int[] { 3, 4, 5 });
			}
			finally
			{
				db.Child.Delete(c => c.ParentID >= 1000);
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		sealed class ProjectedDeleteMain
		{
			[PrimaryKey] public int     Id    { get; set; }
			[Column]     public string? Field { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ProjectedDeleteAssoc.Id), ExpressionPredicate = nameof(FlagPredicate), CanBeNull = true)]
			public ProjectedDeleteAssoc? Assoc { get; set; }

			static Expression<Func<ProjectedDeleteMain, ProjectedDeleteAssoc, bool>> FlagPredicate => (m, a) => a.Flag;
		}

		sealed class ProjectedDeleteAssoc
		{
			[PrimaryKey] public int     Id   { get; set; }
			[Column]     public bool    Flag { get; set; }
			[Column]     public string? Note { get; set; }
		}

		[ActiveIssue(6239,
			Configurations = [TestProvName.AllAccess, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllOracle, TestProvName.AllPostgreSQL, ProviderName.SqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllYdb, TestProvName.AllInformix, TestProvName.AllSapHana],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 2, 3]{1}but was",
			Details = "Delete() over Select(m => m.Assoc) deletes the root table row instead of the association row; measured on Access ACE OleDb, ClickHouse, DB2, DuckDB, Firebird 5, Oracle 11, PostgreSQL 18, SqlCe, SQLite, SQL Server 2022, YDB; CI also: Informix.DB2, SapHana.Native/ODBC")]
		[ActiveIssue(6239, Configuration = TestProvName.AllMySqlData, ErrorTypeName = "MySql.Data.MySqlClient.MySqlException", ErrorMessage = "Unknown table 'a_Assoc' in MULTI DELETE",
			Details = "The association join is removed but the DELETE still targets its alias; measured on CI: MySql.5.7, MySql.8.0")]
		[ActiveIssue(6239, Configuration = TestProvName.AllMySqlConnector, ErrorTypeName = "MySqlConnector.MySqlException", ErrorMessage = "Unknown table 'a_Assoc' in MULTI DELETE",
			Details = "The association join is removed but the DELETE still targets its alias; measured on MySqlConnector 8.0")]
		[ActiveIssue(6239, Configuration = TestProvName.AllSybase, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 2",
			Details = "Delete() over Select(m => m.Assoc) leaves the wrong rows; for id 3 the association assertion fails instead of the root one; measured on Sybase.Managed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6239")]
		public void DeleteOverProjectedOptionalAssociation([DataSources] string context, [Values(2, 3)] int id)
		{
			using var db = GetDataContext(context);

			var mains = new[]
			{
				new ProjectedDeleteMain { Id = 1, Field = "a" },
				new ProjectedDeleteMain { Id = 2, Field = "b" },
				new ProjectedDeleteMain { Id = 3, Field = "c" },
			};

			var assocs = new[]
			{
				new ProjectedDeleteAssoc { Id = 1, Flag = true,  Note = "x" },
				new ProjectedDeleteAssoc { Id = 2, Flag = false, Note = "y" },
				new ProjectedDeleteAssoc { Id = 3, Flag = true,  Note = "z" },
			};

			using var mainTable  = db.CreateLocalTable(mains);
			using var assocTable = db.CreateLocalTable(assocs);

			// id 3 passes the association predicate (PAssoc 3 is deleted); id 2 fails it (nothing is deleted)
			mainTable
				.Where(m => m.Id == id)
				.Select(m => m.Assoc!)
				.Delete();

			mainTable
				.OrderBy(m => m.Id)
				.Select(m => m.Id)
				.ToArray()
				.ShouldBe(new[] { 1, 2, 3 });

			var expected = id == 3 ? new[] { 1, 2 } : new[] { 1, 2, 3 };

			assocTable
				.OrderBy(a => a.Id)
				.Select(a => a.Id)
				.ToArray()
				.ShouldBe(expected);
		}

		[Test]
		public void DeleteOrdered([DataSources(
				TestProvName.AllNativeAccess,
				TestProvName.AllClickHouse,
				ProviderName.SqlCe,
				TestProvName.AllYdb,
				TestProvName.AllDB2,
				TestProvName.AllInformix,
				TestProvName.AllSQLite,
				TestProvName.AllOracle,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSqlServer,
				TestProvName.AllSybase
			)] string context)
		{
			using var db = GetDataContext(context);
			try
			{
				using (new DisableLogging())
				{
					db.Parent.Delete(c => c.ParentID >= 1000);
					for (var i = 0; i < 10; i++)
						db.Insert(new Parent { ParentID = 1000 + i, Value1 = 1000 + i });
				}

				var entities =
					from x in db.Parent
					where x.ParentID > 1000
					orderby x.ParentID descending
					select x;

				var rowsAffected = entities
					.Delete();

				Assert.That(rowsAffected, Is.EqualTo(9));
				var data = db.Parent.Where(p => p.ParentID >= 1000).OrderBy(p => p.ParentID).Select(r => r.Value1!.Value).ToArray();
				Assert.That(data, Is.EqualTo(new int[] { 1000 }));
			}
			finally
			{
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		string ContainsJoin1Impl(TestDataConnection db, int[] arr)
		{
			var id = 1000;

			(
				from p in db.Parent
				join c in db.Child on p.ParentID equals c.ParentID
				where c.ParentID == id && !arr.Contains(c.ChildID)
				select p
			).Delete();

			return db.LastQuery!;
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void ContainsJoin1([DataSources(false, TestProvName.AllInformix, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataConnection(context))
			using (new RestoreBaseTables(db))
			{
				var id = 1000;

				db.Insert(new Parent { ParentID = id });

				for (var i = 0; i < 3; i++)
					db.Insert(new Child { ParentID = id, ChildID = 1000 + i });

				var sql1 = ContainsJoin1Impl(db, new [] { 1000, 1001 });
				var sql2 = ContainsJoin1Impl(db, new [] { 1002       });

				Assert.That(sql1, Is.Not.EqualTo(sql2));
			}
		}

		[Test]
		public void MultipleDelete([DataSources(false, TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			db.Parent.Delete(c => c.ParentID >= 1000);

			try
			{
				var list = new[] { new Parent { ParentID = 1000 }, new Parent { ParentID = 1001 } };

				db.BulkCopy(GetDefaultBulkCopyOptions(context), list);

				var ret = db.Parent.Delete(p => list.Contains(p) );

				if (context.SupportsRowcount())
					Assert.That(ret, Is.EqualTo(2));
			}
			finally
			{
				db.Parent.Delete(c => c.ParentID >= 1000);
			}
		}

		[Test]
		public void DeleteByTableName([DataSources] string context)
		{
			var tableName  = "xxPerson";

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<Person>(tableName);

			var iTable = (ITable<Person>)table;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(iTable.TableName, Is.EqualTo(tableName));
				Assert.That(iTable.SchemaName, Is.Null);
			}

			var person = new Person()
			{
				FirstName = "Steven",
				LastName = "King",
				Gender = Gender.Male,
			};

			// insert a row into the table
			db.Insert(person, tableName);
			var newCount = table.Count();
			Assert.That(newCount, Is.EqualTo(1));

			var personForDelete = table.Single();

			db.Delete(personForDelete, tableName);

			Assert.That(table.Count(), Is.Zero);
		}

		[Test]
		public async Task DeleteByTableNameAsync([DataSources] string context)
		{
			const string? schemaName = null;
			var tableName  = "xxPerson";

			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<Person>(tableName, schemaName: schemaName);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(table.TableName, Is.EqualTo(tableName));
				Assert.That(table.SchemaName, Is.EqualTo(schemaName));
			}

			var person = new Person()
			{
				FirstName = "Steven",
				LastName  = "King",
				Gender    = Gender.Male,
			};

			// insert a row into the table
			await db.InsertAsync(person, tableName: tableName, schemaName: schemaName);
			var newCount = await table.CountAsync();
			Assert.That(newCount, Is.EqualTo(1));

			var personForDelete = await table.SingleAsync();

			await db.DeleteAsync(personForDelete, tableName: tableName, schemaName: schemaName);

			Assert.That(await table.CountAsync(), Is.Zero);
		}

		// based on TestDeleteFrom test in EFCore tests project, it should be reenabled after fix
		// Sybase is governed by the ThrowsForProvider below, which ActiveIssue defers to. The rest split by
		// where the delete dies: linq2db refuses the shape outright on the providers that cannot express a
		// derived table at all, and the others emit SQL their server then rejects.
		[ActiveIssue(Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException",
			ErrorMessage = "syntax error at or near \"(\"", Details = "no-issue: based on TestDeleteFrom in the EFCore tests; the derived table is emitted where the server will not take one.")]
		[ActiveIssue(Configurations = [TestProvName.AllInformix, TestProvName.AllMySql, ProviderName.SqlCe, TestProvName.AllSQLite, TestProvName.AllYdb],
			ErrorTypeName = "System.InvalidOperationException",
			ErrorMessage = "Unexpected table type SqlQuery", Details = "no-issue: linq2db refuses the shape itself on these rather than emitting SQL.")]
		[ActiveIssue(Configuration = TestProvName.AllFirebird, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException",
			ErrorMessage = "Dynamic SQL Error", Details = "no-issue: as the PostgreSQL half.")]
		[ActiveIssue(Configuration = TestProvName.AllDuckDB, ErrorTypeName = "DuckDB.NET.Data.DuckDBException",
			ErrorMessage = "Parser Error: syntax error at or near \"(\"", Details = "no-issue: as the PostgreSQL half.")]
		[ActiveIssue(Configuration = TestProvName.AllSapHana, ErrorMessage = "sql syntax error: incorrect syntax near \"(\"",
			Details = "no-issue: as the PostgreSQL half. Type-less because the ODBC and native HANA drivers raise their own.")]
		[ActiveIssue(Configuration = TestProvName.AllClickHouse,
			Details = "no-declaration: the three ClickHouse drivers fail two different ways - a server syntax error, and Octonica losing the connection - with no text in common.")]
		[ActiveIssue(Configuration = TestProvName.AllOracle,
			ErrorMessage = "ORA-01732: data manipulation operation not legal on this view",
			Details = "no-issue: the emulation deletes through a derived table Oracle will not accept as a DML target. Type-less because the managed and Devart drivers raise their own.")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[Test]
		public void DeleteFromWithTake([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var _ = new RestoreBaseTables(db);

			db.Insert(new Parent() { ParentID = 1001 });
			db.Insert(new Parent() { ParentID = 1002 });
			db.Insert(new Parent() { ParentID = 1003 });

			var query = db.Parent.OrderBy(c => c.ParentID).Where(c => c.ParentID > 1000).Take(2);

			// note how query used twice
			var cnt = query.Where(p => query.Select(c => c.ParentID).Contains(p.ParentID)).Delete();

			var left = db.Parent.Count(c => c.ParentID > 1000);
			var deleted = db.Parent.Delete(c => c.ParentID == 1003) == 1;
			using (Assert.EnterMultipleScope())
			{
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(2));
				Assert.That(left, Is.EqualTo(1));
				if (context.SupportsRowcount())
					Assert.That(deleted, Is.True);
			}
		}

		// As DeleteFromWithTake, with Sybase declared here because this one carries no ThrowsForProvider.
		[ActiveIssue(Configuration = TestProvName.AllPostgreSQL, ErrorTypeName = "Npgsql.PostgresException",
			ErrorMessage = "syntax error at or near \"(\"", Details = "no-issue: as DeleteFromWithTake.")]
		[ActiveIssue(Configurations = [TestProvName.AllInformix, TestProvName.AllMySql, ProviderName.SqlCe, TestProvName.AllSQLite, TestProvName.AllYdb],
			ErrorTypeName = "System.InvalidOperationException",
			ErrorMessage = "Unexpected table type SqlQuery", Details = "no-issue: as DeleteFromWithTake.")]
		[ActiveIssue(Configuration = TestProvName.AllFirebird, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException",
			ErrorMessage = "Dynamic SQL Error", Details = "no-issue: as DeleteFromWithTake.")]
		[ActiveIssue(Configuration = TestProvName.AllDuckDB, ErrorTypeName = "DuckDB.NET.Data.DuckDBException",
			ErrorMessage = "Parser Error: syntax error at or near \"(\"", Details = "no-issue: as DeleteFromWithTake.")]
		[ActiveIssue(Configuration = TestProvName.AllSapHana, ErrorMessage = "sql syntax error: incorrect syntax near \"(\"",
			Details = "no-issue: as DeleteFromWithTake.")]
		[ActiveIssue(Configuration = TestProvName.AllSybase, ErrorTypeName = "AdoNetCore.AseClient.AseException",
			ErrorMessage = "cannot use a derived table", Details = "no-issue: ASE rejects the derived table by name.")]
		[ActiveIssue(Configuration = TestProvName.AllClickHouse,
			Details = "no-declaration: as DeleteFromWithTake - two failure modes across the three drivers, no common text.")]
		[ActiveIssue(Configuration = TestProvName.AllOracle,
			ErrorMessage = "ORA-01732: data manipulation operation not legal on this view",
			Details = "no-issue: as DeleteFromWithTake.")]
		[Test]
		public void DeleteFromWithTake_NoSort([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var _ = new RestoreBaseTables(db);

			db.Insert(new Parent() { ParentID = 1001 });
			db.Insert(new Parent() { ParentID = 1002 });
			db.Insert(new Parent() { ParentID = 1003 });

			var query = db.Parent.Where(c => c.ParentID > 1000).Take(2);

			// note how query used twice
			var cnt = query.Where(p => query.Select(c => c.ParentID).Contains(p.ParentID)).Delete();

			var left = db.Parent.Count(c => c.ParentID > 1000);
			var deleted = db.Parent.Delete(c => c.ParentID > 1000) == 1;
			using (Assert.EnterMultipleScope())
			{
				if (context.SupportsRowcount())
					Assert.That(cnt, Is.EqualTo(2));
				Assert.That(left, Is.EqualTo(1));
				if (context.SupportsRowcount())
					Assert.That(deleted, Is.True);
			}
		}

		[ActiveIssue(ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "does not have primary key",
			Details = "no-issue: #2743's own repro is InsertTests.InsertProjectedComplexObjectIntoOtherTable, which passes. This delete variant is an adjacent shape added beside it and has no tracker of its own - a delete through a projection over a complex object cannot resolve the target table.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2743")]
		public void DeleteProjectedComplexObject([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using (db.CreateLocalTable<MessageEventDTO>())
			using (db.CreateLocalTable<MessageEventDTO>(tableName: "MessageEventDTOTb2"))
			{
				var evtQry = db.GetTable<MessageEventDTO>();
				var q = from evt in evtQry
						select new MessageEventCombinedWithoutTranslationDTO
						{
							MessageEventDTO = evt,
						};

				var query = q.Select(x => x.MessageEventDTO!);

				var rows = db.Delete(query);
			}
		}

		[Table]
		sealed class DeleteKeylessTarget
		{
			[Column] public int     Id   { get; set; }
			[Column] public string? Name { get; set; }
		}

		// A DELETE over a join removes each target row through a copy of the table, matched on every column of a keyless
		// target, NULLs included, under every CompareNulls mode: Id 1 with a NULL is deleted, its twin that differs only by
		// that NULL is kept, and so is the row without a parent. YDB is left out: it needs a primary key on every table, and
		// this target must have none.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedDelete)]
		public void DeleteJoinedKeylessTargetRowWithNull([DataSources(TestProvName.AllYdb)] string context, [Values] CompareNulls compareNulls)
		{
			using var db      = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var targets = db.CreateLocalTable(
			[
				new DeleteKeylessTarget { Id = 1,   Name = null },
				new DeleteKeylessTarget { Id = 1,   Name = "B"  },
				new DeleteKeylessTarget { Id = 100, Name = null },
			]);

			var query =
				from t in targets
				from p in db.Parent.InnerJoin(p => p.ParentID == t.Id)
				where t.Name == null
				select t;

			query.Delete();

			var records = targets
				.ToList()
				.Select(t => $"{t.Id}:{t.Name ?? "-"}")
				.OrderBy(t => t, StringComparer.Ordinal)
				.ToArray();

			records.ShouldBe(["100:-", "1:B"]);
		}

		[Table]
		sealed class DeleteAllNullableTarget
		{
			[Column] public int?    Id   { get; set; }
			[Column] public string? Name { get; set; }
		}

		// The target on the NULL-extended side of a LEFT JOIN, every column nullable: parent 1 finds its row, which is
		// deleted; the other parents find none, and the all-NULL row must not stand in for that missing row. YDB is left
		// out, as above; Sybase refuses a DELETE from the inner table of an outer join.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedDelete)]
		[ThrowsForProvider("AdoNetCore.AseClient.AseException", ProviderName.SybaseManaged, ErrorMessage = "inner table of an outerjoin")]
		public void DeleteOuterJoinedKeylessTargetKeepsAllNullRow([DataSources(TestProvName.AllYdb)] string context)
		{
			using var db      = GetDataContext(context);
			using var targets = db.CreateLocalTable(
			[
				new DeleteAllNullableTarget { Id = null, Name = null },
				new DeleteAllNullableTarget { Id = 1,    Name = "B"  },
			]);

			var query =
				from p in db.Parent
				from t in targets.LeftJoin(t => t.Id == p.ParentID)
				where p.ParentID == 1 || p.ParentID == 2
				select t;

			query.Delete();

			var records = targets
				.ToList()
				.Select(t => $"{t.Id?.ToString() ?? "-"}:{t.Name ?? "-"}")
				.ToArray();

			records.ShouldBe(["-:-"]);
		}

		[Table]
		class MessageEventDTO
		{
			[PrimaryKey]
			public int Id { get; set; }
		}

		class MessageEventCombinedWithoutTranslationDTO
		{
			public virtual MessageEventDTO? MessageEventDTO { get; set; }

		}

		[Table]
		sealed class DeleteJoinedParent
		{
			[PrimaryKey] public int  Id    { get; set; }
			[Column]     public int? Value { get; set; }

			public static readonly DeleteJoinedParent[] TestData =
			[
				new DeleteJoinedParent { Id = 1, Value = 1 },
				new DeleteJoinedParent { Id = 2, Value = 1 },
				new DeleteJoinedParent { Id = 3 },
			];
		}

		[Table]
		sealed class DeleteJoinedChild
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int ParentId { get; set; }

			// Parent 2 has no children
			public static readonly DeleteJoinedChild[] TestData =
			[
				new DeleteJoinedChild { Id = 1, ParentId = 1 },
				new DeleteJoinedChild { Id = 2, ParentId = 1 },
				new DeleteJoinedChild { Id = 3, ParentId = 3 },
			];
		}

		public enum JoinedSubqueryForm
		{
			Compared,
			Arithmetic,
			OverCte,
		}

		// With the subquery left in the condition, Oracle raises ORA-01799; only Oracle 11 accepts the arithmetic, so it stays there.
		// If Oracle merges it back into the arithmetic, every parent is deleted
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void DeleteJoinedOnSubquery([IncludeDataSources(true, TestProvName.AllOracle)] string context, [Values] JoinedSubqueryForm form)
		{
			using var db       = GetDataContext(context);
			using var children = db.CreateLocalTable(DeleteJoinedChild.TestData);
			using var parents  = db.CreateLocalTable(DeleteJoinedParent.TestData);

			var cte = children.AsCte();

			var query = form switch
			{
				JoinedSubqueryForm.Compared =>
					from p in parents
					from c in children
						.LeftJoin(c => c.ParentId == p.Id && c.Id == children
							.Where(x => x.ParentId == p.Id)
							.Max(x => (int?)x.Id))
					where c == null
					select p,

				JoinedSubqueryForm.Arithmetic =>
					from p in parents
					from c in children
						.LeftJoin(c => c.ParentId == p.Id && c.Id - children
							.Where(x => x.ParentId == p.Id)
							.Max(x => (int?)x.Id) == 0)
					where c == null
					select p,

				_ =>
					from p in parents
					from c in children
						.LeftJoin(c => c.ParentId == p.Id && c.Id == cte
							.Where(x => x.ParentId == p.Id)
							.Max(x => (int?)x.Id))
					where c == null
					select p,
			};

			query.Delete();

			var ids = parents
				.OrderBy(p => p.Id)
				.Select(p => p.Id)
				.ToArray();

			ids.ShouldBe([1, 3]);
		}

		// With IS [NOT] NULL for the check, Oracle 12 deletes wrong parents. The limit of DML is a ROWNUM condition.
		// Oracle 12+: linq2db refuses the first row of a correlated subquery on 11
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void DeleteJoinedOnFirstRowCheckingOuterRow([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context, [Values] bool isNull)
		{
			using var db       = GetDataContext(context);
			using var children = db.CreateLocalTable(DeleteJoinedChild.TestData);
			using var parents  = db.CreateLocalTable(DeleteJoinedParent.TestData);

			var query = isNull
				? from p in parents
				  from c in children
					.LeftJoin(c => c.Id == children
						.Where(x => x.ParentId == p.Id && p.Value == null)
						.OrderByDescending(x => x.Id)
						.Select(x => (int?)x.Id)
						.FirstOrDefault())
				  where c == null
				  select p
				: from p in parents
				  from c in children
					.LeftJoin(c => c.Id == children
						.Where(x => x.ParentId == p.Id && p.Value != null)
						.OrderByDescending(x => x.Id)
						.Select(x => (int?)x.Id)
						.FirstOrDefault())
				  where c == null
				  select p;

			query.Delete();

			var ids = parents
				.Select(p => p.Id)
				.ToArray();

			ids.ShouldBe([isNull ? 3 : 1]);
		}

		// With the subquery moved to a derived table, every parent is deleted
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		[ThrowsForProvider("Oracle.ManagedDataAccess.Client.OracleException", TestProvName.AllOracleManaged, ErrorMessage = "ORA-01799")]
		public void DeleteByCountOverJoinComparedWithFirstRow([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db       = GetDataContext(context);
			using var children = db.CreateLocalTable(DeleteJoinedChild.TestData);
			using var parents  = db.CreateLocalTable(DeleteJoinedParent.TestData);

			var query =
				from p in parents
				where
					(
						from d in children
						from c in children
							.LeftJoin(c => c.Id == children
								.Where(x => x.ParentId == d.ParentId && x.Id > p.Value)
								.OrderByDescending(x => x.Id)
								.Select(x => (int?)x.Id)
								.FirstOrDefault())
						where d.ParentId == p.Id
						select c
					)
					.Count(c => c != null) > 0
				select p;

			query.Delete();

			var ids = parents
				.OrderBy(p => p.Id)
				.Select(p => p.Id)
				.ToArray();

			ids.ShouldBe([2, 3]);
		}
	}
}
