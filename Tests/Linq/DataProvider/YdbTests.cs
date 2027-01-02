using System;
using System.Data.Common;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.DataProvider.Ydb;
using NUnit.Framework;
using Shouldly;

using LinqToDB.Internal.DataProvider.Ydb;
using LinqToDB.Mapping;
using LinqToDB.SchemaProvider;
using LinqToDB.SqlQuery;

namespace Tests.DataProvider
{
	[TestFixture]
	public class YdbTests : DataProviderTestBase
	{
		[Table]
		public class SimpleEntity
		{
			[Column, PrimaryKey] public int Id { get; set; }
			[Column] public int IntVal { get; set; }
			[Column] public decimal DecVal { get; set; }
			[Column] public string? StrVal { get; set; }
			[Column] public bool BoolVal { get; set; }
			[Column] public DateTime DtVal { get; set; }
		}

		#region SchemaProviderTests
		[Test]
		public void SchemaProvider_ReturnsCreatedTable([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable<SimpleEntity>();

			var schema = db.DataProvider.GetSchemaProvider()
				.GetSchema(db, new GetSchemaOptions
				{
					GetProcedures = false,
					GetTables     = true,
					LoadTable     = t => t.Name == nameof(SimpleEntity)
				});

			Assert.That(schema.Tables, Has.Count.EqualTo(1));
			var tbl = schema.Tables.Single();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(tbl.TableName, Is.EqualTo(nameof(SimpleEntity)));
				Assert.That(tbl.Columns, Has.Count.EqualTo(6)); // Id, IntVal, DecVal, StrVal, BoolVal, DtVal
			}
		}

		[Test]
		public void SchemaProvider_ReturnsCorrectColumnMetadata([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable<SimpleEntity>();

			var schema = db.DataProvider.GetSchemaProvider()
				.GetSchema(db, new GetSchemaOptions
				{
					GetProcedures = false,
					GetTables     = true,
					LoadTable     = t => t.Name == nameof(SimpleEntity)
				});

			var cols = schema.Tables.Single().Columns;

			var intCol  = cols.Single(c => c.ColumnName == nameof(SimpleEntity.IntVal));
			var decCol  = cols.Single(c => c.ColumnName == nameof(SimpleEntity.DecVal));
			var boolCol = cols.Single(c => c.ColumnName == nameof(SimpleEntity.BoolVal));
			var dtCol   = cols.Single(c => c.ColumnName == nameof(SimpleEntity.DtVal));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(intCol.DataType, Is.EqualTo(DataType.Int32));
				Assert.That(decCol.DataType, Is.EqualTo(DataType.Decimal));
				Assert.That(dtCol.DataType, Is.EqualTo(DataType.DateTime2));
				Assert.That(boolCol.DataType, Is.EqualTo(DataType.Boolean));

				Assert.That(intCol.IsNullable, Is.False);
				Assert.That(decCol.IsNullable, Is.False);
				Assert.That(boolCol.IsNullable, Is.False);
				Assert.That(dtCol.IsNullable, Is.False);
			}
		}

		[Test]
		public void SchemaProvider_DetectsPrimaryKey([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable<SimpleEntity>();

			var schema = db.DataProvider.GetSchemaProvider()
				.GetSchema(db, new GetSchemaOptions
				{
					GetProcedures = false,
					GetTables     = true,
					LoadTable     = t => t.Name == nameof(SimpleEntity)
				});

			var tbl = schema.Tables.Single();
			var pks = tbl.Columns
				.Where(c => c.IsPrimaryKey)
				.Select(c => c.ColumnName)
				.ToArray();

			Assert.That(pks, Is.EqualTo(new[] { nameof(SimpleEntity.Id) }));
		}

		[Test]
		[NoBaselines("multi-threading")]
		public void SchemaProvider_TableDroppedConcurrently([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			// Every schema step lists the tables first and then describes each one. Tables dropped by another
			// connection in between must be left out of the result, not fail the whole read with SchemeError.
			const int workers   = 2;
			const int minCycles = 10;

			using var cts = new CancellationTokenSource();

			var cycles = 0;

			var ddl = Enumerable.Range(0, workers)
				.Select(i => Task.Run(() =>
				{
					var name = FormattableString.Invariant($"{nameof(SchemaProvider_TableDroppedConcurrently)}_{i}");

					using var ddb = GetDataConnection(context);

					try
					{
						while (!cts.IsCancellationRequested)
						{
							ddb.DropTable<SimpleEntity>(name, throwExceptionIfNotExists: false);
							ddb.CreateTable<SimpleEntity>(name);
							Interlocked.Increment(ref cycles);
						}
					}
					finally
					{
						ddb.DropTable<SimpleEntity>(name, throwExceptionIfNotExists: false);
					}
				}))
				.ToArray();

			var readCompleted = false;

			try
			{
				using var db = GetDataConnection(context);

				var minEnd = DateTime.UtcNow.AddSeconds(5);
				var maxEnd = DateTime.UtcNow.AddSeconds(60);

				// run for at least 5 seconds and at least minCycles DDL cycles, so a slow worker start cannot
				// make the test pass without any concurrent DDL
				while ((DateTime.UtcNow < minEnd || Volatile.Read(ref cycles) < minCycles)
					&& DateTime.UtcNow < maxEnd
					&& !ddl.Any(t => t.IsCompleted))
				{
					db.DataProvider.GetSchemaProvider().GetSchema(db, new GetSchemaOptions { GetProcedures = false });
				}

				readCompleted = true;
			}
			finally
			{
				cts.Cancel();

				try
				{
					// bounded: lets the workers drop their tables before the next test runs
					Task.WaitAll(ddl, TimeSpan.FromSeconds(30));
				}
				catch (AggregateException) when (!readCompleted)
				{
					// the schema read failed: that exception is the one to report, not a worker's
				}
			}

			Assert.That(cycles, Is.GreaterThanOrEqualTo(minCycles));
		}
		#endregion

		[Table]
		sealed class YqlKeywordColumns
		{
			[PrimaryKey] public int Id       { get; set; }
			[Column]     public int Optional { get; set; }
			[Column]     public int List     { get; set; }
			[Column]     public int Dict     { get; set; }
			[Column]     public int Set      { get; set; }
			[Column]     public int Struct   { get; set; }
			[Column]     public int Tuple    { get; set; }
			[Column]     public int Variant  { get; set; }
			[Column]     public int Callable { get; set; }
			[Column]     public int Resource { get; set; }
			[Column]     public int Stream   { get; set; }
			[Column]     public int Flow     { get; set; }
			[Column]     public int Tagged   { get; set; }
		}

		[ActiveIssue(5749, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "no viable alternative at input",
			Details = "a column named after a YQL type keyword (Optional, ...) is emitted unquoted in CREATE TABLE; measured on YDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5749")]
		// YDB: a column named after a YQL type keyword is emitted unquoted in CREATE TABLE; YDB-specific quoting, no control
		public void CreateTableWithColumnNamedAsYqlTypeKeyword([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
				new[]
				{
					new YqlKeywordColumns
					{
						Id       = 1,
						Optional = 2,
						List     = 3,
						Dict     = 4,
						Set      = 5,
						Struct   = 6,
						Tuple    = 7,
						Variant  = 8,
						Callable = 9,
						Resource = 10,
						Stream   = 11,
						Flow     = 12,
						Tagged   = 13,
					}
				});

			var row = table
				.Single();

			row
				.Optional
				.ShouldBe(2);
			row
				.Tagged
				.ShouldBe(13);
		}

		[Table]
		sealed class PrecisionOnlyDecimalRow
		{
			[PrimaryKey]             public int     Id    { get; set; }
			[Column(Precision = 30)] public decimal Value { get; set; }
		}

		[ActiveIssue(6063, ErrorMessage = "does not fit Decimal(30, 0)",
			Details = "a Precision-only decimal parameter gets scale 0 and rejects the fraction; measured on YDB, direct and remote")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6063")]
		// YDB: a Precision-only decimal is written through a Decimal(P, 0) parameter; other providers create it with scale 0, so there is no control
		public void PrecisionOnlyDecimalWrittenThroughParameter([IncludeDataSources(true, TestProvName.AllYdb)] string context)
		{
			// no control provider: others create a Precision-only decimal with scale 0 and would round the fraction
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<PrecisionOnlyDecimalRow>();

			// CreateLocalTable(items) writes literals on a direct connection
			db.Insert(new PrecisionOnlyDecimalRow { Id = 1, Value = 123456789012345678.125m });

			var value = table
				.Select(r => r.Value)
				.Single();

			value.ShouldBe(123456789012345678.125m);
		}

		[Table]
		sealed class DateLiteralRow
		{
			[Column(DataType = DataType.Date)]   public DateTimeOffset Date   { get; set; }
			[Column(DataType = DataType.Date32)] public DateTimeOffset Date32 { get; set; }
		}

		[ActiveIssue(6368, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should contain (case insensitive comparison){0}\"2024-05-11\"",
			Details = "the Date literal for a DateTimeOffset takes the local day instead of the UTC day the parameter uses; measured on YDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6368")]
		// YDB: the Date literal for a DateTimeOffset takes the local day while the parameter path takes the UTC day; no control
		public void DateLiteralForDateTimeOffsetMatchesParameterDay([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			using var db = GetDataConnection(context);

			db.InlineParameters = true;

			// 2024-05-10 12:00 at -12:00 is 2024-05-11 00:00 UTC, which is what the parameter path writes
			var value = new DateTimeOffset(2024, 5, 10, 12, 0, 0, TimeSpan.FromHours(-12));

			var query =
				from r in db.GetTable<DateLiteralRow>()
				where r.Date == value && r.Date32 == value
				select r;

			var sql = query
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("2024-05-11");
			sql.ShouldNotContain("2024-05-10");
		}

		[Test]
		public void CteNamedLikeTable_Works([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			// A YDB CTE renders as a named query variable `$Parent`, distinct from the `Parent` table,
			// so naming them alike must not trigger name-conflict resolution or break the query.
			var cte   = db.Child.Where(c => c.ChildID > 0).AsCte("Parent");
			var query = cte.Where(c => c.ParentID > 0);

			query.ToList();
		}

		[Test]
		public void CteNameCollidesWithParameter([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			// A YDB CTE and a query parameter share the `$`-name bucket, so a CTE named like the parameter
			// must be renamed to avoid `$p` (CTE) colliding with `$p` (parameter).
			var p     = 1;
			var cte   = db.Child.Where(c => c.ChildID > 0).AsCte("p");
			var query = cte.Where(c => c.ParentID == p);

			query.ToList();
		}

		[Table("BulkCopyTarget")]
		sealed class BulkCopyTargetRow
		{
			[PrimaryKey] public int Id { get; set; }
		}

		// YDB: the driver takes one path, made of the database, the folder and the table
		[Test]
		public async Task BulkCopyTargetFromOptions(
			[IncludeDataSources(false, TestProvName.AllYdb)] string  context,
			[Values(null, "BulkCopyTargetOther")]            string? tableName,
			[Values(null, "BulkCopyTargetFolder")]           string? schemaName,
			[Values(null, "local")]                          string? databaseName,
			[Values]                                         bool    isAsync)
		{
			using var db     = GetDataConnection(context);
			using var mapped = db.CreateLocalTable<BulkCopyTargetRow>();
			using var other  = tableName == null && schemaName == null ? null : db.CreateLocalTable<BulkCopyTargetRow>(tableName, schemaName);

			var rows    = new[] { new BulkCopyTargetRow { Id = 1 }, new BulkCopyTargetRow { Id = 2 } };
			var options = new BulkCopyOptions
			{
				BulkCopyType = BulkCopyType.ProviderSpecific,
				TableName    = tableName,
				SchemaName   = schemaName,
				DatabaseName = databaseName,
			};

			if (isAsync)
				await db.BulkCopyAsync(options, rows);
			else
				db.BulkCopy(options, rows);

			(other ?? mapped)
				.Count()
				.ShouldBe(2);

			if (other != null)
			{
				mapped
					.Count()
					.ShouldBe(0);
			}
		}

		// YDB: the driver adds the database only to a path that doesn't start with the same text
		[Test]
		public void BulkCopyTargetNamedLikeDatabase(
			[IncludeDataSources(false, TestProvName.AllYdb)] string  context,
			[Values("local", "/local")]                      string  connectionDatabase,
			[Values(null, "local")]                          string? schemaName,
			[Values(null, "local")]                          string? databaseName)
		{
			const string tableName = "localBulkCopyTarget";

			var connectionString = new DbConnectionStringBuilder
			{
				ConnectionString = GetConnectionString(context),
				["Database"]     = connectionDatabase,
			}.ConnectionString;

			using var db     = GetDataConnection(context, o => o.UseConnectionString(GetDataProvider(context), connectionString));
			using var root   = db.CreateLocalTable<BulkCopyTargetRow>(tableName);
			using var folder = db.CreateLocalTable<BulkCopyTargetRow>(tableName, "local");

			db.BulkCopy(
				new BulkCopyOptions { BulkCopyType = BulkCopyType.ProviderSpecific, TableName = tableName, SchemaName = schemaName, DatabaseName = databaseName },
				[new BulkCopyTargetRow { Id = 1 }]);

			root
				.Count()
				.ShouldBe(schemaName == null ? 1 : 0);

			folder
				.Count()
				.ShouldBe(schemaName == null ? 0 : 1);
		}

		// YDB: the only database of the server is "local"
		[Test]
		public void BulkCopyUnknownDatabase([IncludeDataSources(false, TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable<BulkCopyTargetRow>();

			var options = new BulkCopyOptions { BulkCopyType = BulkCopyType.ProviderSpecific, DatabaseName = "unknown" };

			Assert.That(
				() => db.BulkCopy(options, [new BulkCopyTargetRow { Id = 1 }]),
				Throws.InstanceOf<DbException>());

			table
				.Count()
				.ShouldBe(0);
		}

		// YDB: see BulkCopyTargetFromOptions
		[Test]
		public void BulkCopyTargetFromTable(
			[IncludeDataSources(false, TestProvName.AllYdb)] string  context,
			[Values(null, "local")]                          string? databaseName)
		{
			using var db     = GetDataConnection(context);
			using var mapped = db.CreateLocalTable<BulkCopyTargetRow>();
			using var other  = db.CreateLocalTable<BulkCopyTargetRow>("BulkCopyTargetOther", "BulkCopyTargetFolder");

			db.GetTable<BulkCopyTargetRow>()
				.TableName("BulkCopyTargetOther")
				.SchemaName("BulkCopyTargetFolder")
				.DatabaseName(databaseName)
				.BulkCopy(new BulkCopyOptions { BulkCopyType = BulkCopyType.ProviderSpecific }, [new BulkCopyTargetRow { Id = 1 }]);

			other
				.Count()
				.ShouldBe(1);

			mapped
				.Count()
				.ShouldBe(0);
		}

		[Test]
		public void InsertSimpleEntity([IncludeDataSources(TestProvName.AllYdb)] string context)
		{
			using var db = GetDataConnection(context);
			using var table = db.CreateLocalTable<SimpleEntity>();

			// Fixed instead of DateTime.UtcNow: the value is inlined into the INSERT (YDB renders date types as
			// literals), so a moving "now" drifts the baseline on every run.
			var now = TestData.DateTimeUtc;

			var entity = new SimpleEntity
			{
				IntVal = 42,
				DecVal = 3.14m,
				StrVal = "hello",
				BoolVal = true,
				DtVal = now
			};

			db.Insert(entity); // Insert should not throw any exceptions.

			var result = table.SingleOrDefault(e => e.IntVal == 42);
			Assert.That(result, Is.Not.Null, "A record with IntVal = 42 should exist in the table.");

			using (Assert.EnterMultipleScope())
			{
				Assert.That(result!.DecVal, Is.EqualTo(3.14m), "Decimal value should be 3.14.");
				Assert.That(result.StrVal, Is.EqualTo("hello"), "String value should be 'hello'.");
				Assert.That(result.BoolVal, Is.True, "Boolean value should be true.");
				Assert.That(result.DtVal, Is.EqualTo(now).Within(TimeSpan.FromSeconds(1)),
					"DateTime value should match the inserted time (with 1s tolerance).");
			}
		}
	}
}
