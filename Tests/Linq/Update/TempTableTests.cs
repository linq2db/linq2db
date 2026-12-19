using System;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.xUpdate
{
	[TestFixture]
	public class TempTableTests : TestBase
	{
		class Table1
		{
			[PrimaryKey]
			public int ID;
		}

		class Table2
		{
			[PrimaryKey]
			public int       ID;
			public DateTime? Date;
		}

		[Test]
		public void InsertTest([DataSources(false, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<Table1>([new Table1 { ID = 10 }]);
			using var t2 = db.CreateLocalTable<Table2>();

			t2.Insert(from t in t1 select new Table2 { ID = t.ID });

			var result = t2.ToList();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result,         Has.Count.EqualTo(1));
				Assert.That(result[0].ID,   Is.EqualTo(10));
				Assert.That(result[0].Date, Is.Null);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4389")]
		public async Task ClickHouseTempTableNotNullColumnBulkCopy([IncludeDataSources(ProviderName.ClickHouseDriver)] string context)
		{
			await using var db  = GetDataContext(context);

			await using var tmp = db.CreateTempTable("UniqueIdTmp",
				[ new { ID = 1 } ],
				fm => fm.Property(p => p.ID).IsNotNull());

			await tmp.BulkCopyAsync(new[] { new { ID = 2 } });

			await tmp.CountAsync();
		}

		sealed class StringCodeRow
		{
			[PrimaryKey]
			public int     ID   { get; set; }
			public string? Code { get; set; }
		}

		[ActiveIssue(4659, Configuration = TestProvName.AllSqlServerSystem, ErrorTypeName = "System.Data.SqlClient.SqlException", ErrorMessage = "Incorrect syntax near ')'",
			Details = "A temp table over primitive string generates invalid SQL; measured on SqlServer.2022")]
		[ActiveIssue(4659, Configuration = TestProvName.AllSqlServerMS, ErrorTypeName = "Microsoft.Data.SqlClient.SqlException", ErrorMessage = "Incorrect syntax near ')'",
			Details = "A temp table over primitive string generates invalid SQL; measured on SqlServer.2022 (System client), MS client CI-only")]
		[ActiveIssue(4659, Configuration = ProviderName.SQLiteClassic, ErrorTypeName = "System.Data.SQLite.SQLiteException", ErrorMessage = "near \")\": syntax error",
			Details = "A temp table over primitive string generates invalid SQL; measured on SQLite.Classic")]
		[ActiveIssue(4659, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "Microsoft.Data.Sqlite.SqliteException", ErrorMessage = "near \")\": syntax error",
			Details = "A temp table over primitive string generates invalid SQL; measured on SQLite.MS")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4659")]
		// SQL Server and SQLite: a temp table over a primitive string generates invalid SQL; both affected, direct only (one connection for the temp table)
		public void InPredicateWithPrimitiveStringTempTable([IncludeDataSources(false, TestProvName.AllSqlServer, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			var rows = Enumerable
				.Range(0, 200)
				.Select(i => new StringCodeRow { ID = i, Code = i.ToString() })
				.ToArray();

			var values = Enumerable
				.Range(0, 100)
				.Select(i => i.ToString())
				.ToArray();

			var expected = Enumerable
				.Range(0, 100)
				.ToArray();

			using var table = db.CreateLocalTable(rows);
			using var tmp   = db.CreateTempTable(values);

			var result = table
				.Where(e => e.Code.In(tmp))
				.Select(e => e.ID)
				.OrderBy(id => id)
				.ToArray();

			result.ShouldBe(expected);
		}
	}
}
