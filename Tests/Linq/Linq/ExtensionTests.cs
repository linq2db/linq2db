using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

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

		[Table("ItemsWithNames", Schema = "dbo")]
		sealed class TableWithSchema
		{
			[Column, PrimaryKey] public int Id;
		}

		[ActiveIssue(6449, ErrorTypeName = "System.ArgumentException", ErrorMessage = "Expression of type 'System.Object' cannot be used for parameter of type 'System.String'",
			Details = "resetting SchemaName to null builds an untyped null constant and throws before any query runs; measured on all local providers")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6449")]
		public void ResetNamePartsToNull([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var table = db.GetTable<TableWithSchema>();

			var noSchema = table.SchemaName(null);
			var noDatabase = table
				.DatabaseName("db")
				.DatabaseName(null);
			var noServer = table
				.ServerName("srv")
				.ServerName(null);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(noSchema.SchemaName, Is.Null);
				Assert.That(noDatabase.DatabaseName, Is.Null);
				Assert.That(noServer.ServerName, Is.Null);
			}
		}

		[Test]
		public void GetTableNameTest([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var tableName = db.GetTable<ParenTable>().TableName;

			Assert.That(tableName, Is.Not.Null);
		}
	}
}
