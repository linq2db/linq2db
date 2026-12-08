using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class ExtensionTests : TestBase
	{
		public class ParenTable
		{
			public int  ParentID;
			public int? Value1;
		}

		[Test]
		public void TableName([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<ParenTable>().TableName("Parent").ToList();
		}

		[Test]
		public void DatabaseName([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<Parent>().DatabaseName(TestUtils.GetDatabaseName(db, context)).ToList();
		}

		[Test]
		public void SchemaName([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<Parent>().SchemaName("dbo").ToList();
		}

		[Test]
		public void AllNames([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			db.GetTable<ParenTable>()
				.DatabaseName(TestUtils.GetDatabaseName(db, context))
				.SchemaName("dbo")
				.TableName("Parent")
				.ToList();
		}

		[Test]
		public void TableNameImmutable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var table1 = db.GetTable<ParenTable>();
			var table2 = table1.TableName("Parent2");
			var table3 = table2.TableName("Parent3");
			using (Assert.EnterMultipleScope())
			{
				Assert.That(table1.TableName, Is.EqualTo("ParenTable"));
				Assert.That(table2.TableName, Is.EqualTo("Parent2"));
				Assert.That(table3.TableName, Is.EqualTo("Parent3"));
			}
		}

		[Test]
		public void DatabaseNameImmutable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var table1 = db.GetTable<ParenTable>();
			var table2 = table1.DatabaseName("db2");
			var table3 = table2.DatabaseName("db3");
			using (Assert.EnterMultipleScope())
			{
				Assert.That(table1.DatabaseName, Is.Null);
				Assert.That(table2.DatabaseName, Is.EqualTo("db2"));
				Assert.That(table3.DatabaseName, Is.EqualTo("db3"));
			}
		}

		[Test]
		public void SchemaNameImmutable([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var table1 = db.GetTable<ParenTable>();
			var table2 = table1.SchemaName("schema2");
			var table3 = table2.SchemaName("schema3");
			using (Assert.EnterMultipleScope())
			{
				Assert.That(table1.SchemaName, Is.Null);
				Assert.That(table2.SchemaName, Is.EqualTo("schema2"));
				Assert.That(table3.SchemaName, Is.EqualTo("schema3"));
			}
		}

		[Test]
		public void GetTableNameTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var tableName = db.GetTable<ParenTable>().TableName;

			Assert.That(tableName, Is.Not.Null);
		}

		[Table("Parent", Server = "srv6449", Database = "db6449", Schema = "sch6449")]
		public class ParentWithFullName
		{
			[Column] public int  ParentID;
			[Column] public int? Value1;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6449")]
		public void ResetMappedNamesToNull([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var mapped     = db.GetTable<ParentWithFullName>();
			var noServer   = mapped.ServerName(null);
			var noDatabase = noServer.DatabaseName(null);
			var reset      = noDatabase.SchemaName(null);

			noServer.ServerName.ShouldBeNull();
			noServer.DatabaseName.ShouldBe("db6449");
			noDatabase.DatabaseName.ShouldBeNull();
			noDatabase.SchemaName.ShouldBe("sch6449");
			reset.SchemaName.ShouldBeNull();

			mapped.ServerName.ShouldBe("srv6449");
			mapped.DatabaseName.ShouldBe("db6449");
			mapped.SchemaName.ShouldBe("sch6449");

			var sql = reset.ToSqlQuery().Sql;
			sql.ShouldNotContain("6449");

			var ids = reset
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			var expected = Parent
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			ids.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6449")]
		public void ResetNamesToNull([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var named = db.GetTable<Parent>()
				.ServerName("srv6449")
				.DatabaseName("db6449")
				.SchemaName("sch6449");

			var reset = named
				.ServerName(null)
				.DatabaseName(null)
				.SchemaName(null);

			reset.ServerName.ShouldBeNull();
			reset.DatabaseName.ShouldBeNull();
			reset.SchemaName.ShouldBeNull();

			named.ServerName.ShouldBe("srv6449");
			named.DatabaseName.ShouldBe("db6449");
			named.SchemaName.ShouldBe("sch6449");

			var sql = reset.ToSqlQuery().Sql;
			sql.ShouldNotContain("6449");

			AreEqual(Parent, reset);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6614")]
		public void EmptyNamesMeanNoName([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var empty = db.GetTable<ParentWithFullName>()
				.ServerName("")
				.DatabaseName("")
				.SchemaName("");

			empty.ServerName.ShouldBeNull();
			empty.DatabaseName.ShouldBeNull();
			empty.SchemaName.ShouldBeNull();

			var sql = empty.ToSqlQuery().Sql;
			sql.ShouldNotContain("6449");

			var ids = empty
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			var expected = Parent
				.Select(p => p.ParentID)
				.OrderBy(id => id)
				.ToList();

			ids.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6614")]
		public void EmptyNamesInQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var empty = "";

			var query =
				from c in db.Child
				where db.GetTable<Parent>()
					.ServerName(empty)
					.DatabaseName(empty)
					.SchemaName("")
					.Any(p => p.ParentID == c.ParentID)
				select c;

			AreEqual(
				from c in Child
				where Parent.Any(p => p.ParentID == c.ParentID)
				select c,
				query);
		}

		[Table("Parent", Schema = "", Database = "")]
		public class ParentEmptyNames
		{
			[Column] public int  ParentID;
			[Column] public int? Value1;
		}

		[Table("EmptyNameItem")]
		public class EmptyNameItem
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column    ] public int Value { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6614")]
		public void EmptyNamesFromMappingAndArguments([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var mapped = db.GetTable<ParentEmptyNames>();

			mapped.SchemaName.ShouldBeNull();
			mapped.DatabaseName.ShouldBeNull();

			var mappedName   = mapped.GetTableName();
			var expectedName = db.Parent.GetTableName();

			mappedName.ShouldBe(expectedName);

			var mappedCount   = mapped.Count();
			var expectedCount = Parent.Count();

			mappedCount.ShouldBe(expectedCount);

			using (var tb = db.CreateLocalTable<EmptyNameItem>())
			{
				db.Insert(new EmptyNameItem { Id = 1, Value = 1 }, schemaName: "", databaseName: "");
				db.Update(new EmptyNameItem { Id = 1, Value = 2 }, schemaName: "", databaseName: "");

				var updated = tb.Single();

				updated.Value.ShouldBe(2);

				db.Delete(new EmptyNameItem { Id = 1 }, schemaName: "", databaseName: "");

				var left = tb.Count();

				left.ShouldBe(0);
			}

			db.DropTable<EmptyNameItem>("EmptyNameItem2", schemaName: "", databaseName: "", throwExceptionIfNotExists: false);
			db.CreateTable<EmptyNameItem>("EmptyNameItem2", schemaName: "", databaseName: "");
			db.DropTable<EmptyNameItem>("EmptyNameItem2", schemaName: "", databaseName: "");
		}

		[Table("BulkCopyResetNames", Schema = "sch6449", Database = "db6449")]
		public class BulkCopyMappedNames
		{
			[PrimaryKey] public int  Id;
			[Column    ] public int? Value;
		}

		[Table("BulkCopyResetNames")]
		public class BulkCopyPlainNames
		{
			[PrimaryKey] public int  Id;
			[Column    ] public int? Value;
		}

		// every BulkCopy mode writes to the table name the query source has, not back to the mapped one
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6449")]
		public async Task BulkCopyAfterResettingMappedNames(
			[DataSources(false)] string context,
			[Values(BulkCopyType.RowByRow, BulkCopyType.MultipleRows, BulkCopyType.ProviderSpecific)] BulkCopyType copyType)
		{
			using var db = GetDataConnection(context);
			using var tb = db.CreateLocalTable<BulkCopyPlainNames>();

			var reset = db.GetTable<BulkCopyMappedNames>()
				.DatabaseName(null)
				.SchemaName(null)
				.ServerName(null);

			var options = new BulkCopyOptions { BulkCopyType = copyType };

			reset.BulkCopy(options, [new BulkCopyMappedNames { Id = 1, Value = 1 }]);
			await reset.BulkCopyAsync(options, [new BulkCopyMappedNames { Id = 2, Value = 2 }]);
			await reset.BulkCopyAsync(options, AsAsync([new BulkCopyMappedNames { Id = 3, Value = 3 }]));

			var ids = tb
				.OrderBy(r => r.Id)
				.Select(r => r.Id)
				.ToArray();

			ids.ShouldBe([1, 2, 3]);

			static async IAsyncEnumerable<BulkCopyMappedNames> AsAsync(BulkCopyMappedNames[] items)
			{
				foreach (var item in items)
				{
					await Task.Yield();
					yield return item;
				}
			}
		}

		// the table CreateTable returns has the name the table was created with, not the mapped one
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6614")]
		public async Task CreateTableWithEmptyNamesOverMappedNames([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			db.DropTable<BulkCopyPlainNames>(throwExceptionIfNotExists: false);

			try
			{
				var created = db.CreateTable<BulkCopyMappedNames>(schemaName: "", databaseName: "", serverName: "");

				created.SchemaName.ShouldBeNull();
				created.DatabaseName.ShouldBeNull();
				created.ServerName.ShouldBeNull();

				created.Insert(() => new BulkCopyMappedNames { Id = 1 });
				created.DropTable();

				var createdAsync = await db.CreateTableAsync<BulkCopyMappedNames>(schemaName: "", databaseName: "", serverName: "");

				createdAsync.SchemaName.ShouldBeNull();
				createdAsync.DatabaseName.ShouldBeNull();
				createdAsync.ServerName.ShouldBeNull();

				createdAsync.Insert(() => new BulkCopyMappedNames { Id = 1 });
				await createdAsync.DropTableAsync();
			}
			finally
			{
				db.DropTable<BulkCopyPlainNames>(throwExceptionIfNotExists: false);
			}
		}

		// ITable<T>.DropTable drops the table the query source names, not the mapped one
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6449")]
		public async Task DropTableAfterResettingMappedNames([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var reset = db.GetTable<BulkCopyMappedNames>()
				.DatabaseName(null)
				.SchemaName(null)
				.ServerName(null);

			db.DropTable<BulkCopyPlainNames>(throwExceptionIfNotExists: false);

			try
			{
				db.CreateTable<BulkCopyPlainNames>();
				reset.DropTable();

				// fails when the table above is still there
				db.CreateTable<BulkCopyPlainNames>();
				await reset.DropTableAsync();

				db.CreateTable<BulkCopyPlainNames>();
			}
			finally
			{
				db.DropTable<BulkCopyPlainNames>(throwExceptionIfNotExists: false);
			}
		}
	}
}
