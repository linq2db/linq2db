using System;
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

		[Table]
		sealed class AggregateWriteSource
		{
			[PrimaryKey] public int Id  { get; set; }
			[Column]     public int Grp { get; set; }
			[Column]     public int Val { get; set; }

			public static readonly AggregateWriteSource[] Data =
			[
				new() { Id = 1, Grp = 1, Val = 10 },
				new() { Id = 2, Grp = 1, Val = 20 },
				new() { Id = 3, Grp = 2, Val = 5  },
				new() { Id = 4, Grp = 1, Val = 10 },
			];
		}

		[Table]
		sealed class AggregateWriteTarget
		{
			[PrimaryKey] public int Id { get; set; }
			[Column]     public int V  { get; set; }
		}

		[Table]
		sealed class AggregateWriteNullTarget
		{
			[PrimaryKey] public int  Id { get; set; }
			[Column]     public int? V  { get; set; }
		}

		public enum WrittenCount
		{
			All,
			Predicate,
			Distinct,
			Window,
		}

		// YDB: the reported provider. SQLite is the control.
		[ActiveIssue(6976, Configuration = TestProvName.AllYdb, ErrorMessage = "Failed to convert 'V': Uint64 to Int32",
			Details = "The server refuses the insert into the int column. Measured on YDB, direct and remote, with all four counts.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6976")]
		public void CountInsertedIntoIntColumn([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllSQLite)] string context, [Values] WrittenCount count)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable(AggregateWriteSource.Data);
			using var target = db.CreateLocalTable<AggregateWriteTarget>();

			(int Id, int V)[] expected;

			switch (count)
			{
				case WrittenCount.Predicate:
					source
						.GroupBy(r => r.Grp)
						.Insert(target, g => new AggregateWriteTarget { Id = g.Key, V = g.Count(x => x.Val > 10) });

					expected = [(1, 1), (2, 0)];
					break;
				case WrittenCount.Distinct:
					source
						.GroupBy(r => r.Grp)
						.Insert(target, g => new AggregateWriteTarget { Id = g.Key, V = g.Select(x => x.Val).Distinct().Count() });

					expected = [(1, 2), (2, 1)];
					break;
				case WrittenCount.Window:
					source
						.Insert(target, r => new AggregateWriteTarget { Id = r.Id, V = Sql.Ext.Count().Over().PartitionBy(r.Grp).ToValue() });

					expected = [(1, 3), (2, 3), (3, 1), (4, 3)];
					break;
				default:
					source
						.GroupBy(r => r.Grp)
						.Insert(target, g => new AggregateWriteTarget { Id = g.Key, V = g.Count() });

					expected = [(1, 3), (2, 1)];
					break;
			}

			var rows = target
				.ToList()
				.Select(r => (r.Id, r.V))
				.ToArray();

			rows.ShouldBe(expected, ignoreOrder: true);
		}

		// YDB: the reported provider. SQLite is the control.
		[ActiveIssue(6976, Configuration = TestProvName.AllYdb, ErrorMessage = "Failed to convert 'V': Uint64 to Optional<Int32>",
			Details = "The server refuses the insert into the int? column. Measured on YDB, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6976")]
		public void CountInsertedIntoNullableIntColumn([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable(AggregateWriteSource.Data);
			using var target = db.CreateLocalTable<AggregateWriteNullTarget>();

			source
				.GroupBy(r => r.Grp)
				.Insert(target, g => new AggregateWriteNullTarget { Id = g.Key, V = g.Count() });

			var rows = target
				.ToList()
				.Select(r => (r.Id, r.V))
				.ToArray();

			(int Id, int? V)[] expected = [(1, 3), (2, 1)];

			rows.ShouldBe(expected, ignoreOrder: true);
		}

		// YDB: the reported provider. SQLite is the control.
		[ActiveIssue(6976, Configuration = TestProvName.AllYdb, ErrorMessage = "Failed to convert 'V': Optional<Uint64> to Int32",
			Details = "The server refuses the insert of the sub-query value into the int column. Measured on YDB, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6976")]
		public void CountSubqueryInsertedIntoIntColumn([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable(AggregateWriteSource.Data);
			using var target = db.CreateLocalTable<AggregateWriteTarget>();

			target
				.Value(t => t.Id, 1)
				.Value(t => t.V, () => source.Count())
				.Insert();

			var row = target.Single();

			row.V.ShouldBe(4);
		}

		// YDB: the reported provider. SQLite is the control.
		[ActiveIssue(6976, Configuration = TestProvName.AllYdb, ErrorMessage = "Failed to convert 'V': Optional<Uint64> to Optional<Int32>",
			Details = "The server refuses the insert of the sub-query value into the int? column. Measured on YDB, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6976")]
		public void CountSubqueryInsertedIntoNullableIntColumn([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable(AggregateWriteSource.Data);
			using var target = db.CreateLocalTable<AggregateWriteNullTarget>();

			target
				.Value(t => t.Id, 1)
				.Value(t => t.V, () => source.Count())
				.Insert();

			var row = target.Single();

			row.V.ShouldBe(4);
		}

		// YDB: the reported provider. SQLite is the control.
		[ActiveIssue(6976, Configuration = TestProvName.AllYdb, ErrorMessage = "Failed to convert 'V': Optional<Uint64> to Optional<Int32>",
			Details = "The server refuses the update of the int? column. Measured on YDB, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6976")]
		public void CountSubquerySetToNullableIntColumn([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable(AggregateWriteSource.Data);
			using var target = db.CreateLocalTable([new AggregateWriteNullTarget { Id = 1, V = null }]);

			target
				.Set(t => t.V, () => source.Count())
				.Update();

			var row = target.Single();

			row.V.ShouldBe(4);
		}

		// YDB: the reported provider. SQLite is the control.
		[ActiveIssue(6976, Configuration = TestProvName.AllYdb, ErrorMessage = "Failed to convert 'V': Int64 to Int32",
			Details = "The server refuses the insert of the sum into the int column. Measured on YDB, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6976")]
		public void SumInsertedIntoIntColumn([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var source = db.CreateLocalTable(AggregateWriteSource.Data);
			using var target = db.CreateLocalTable<AggregateWriteTarget>();

			source
				.GroupBy(r => r.Grp)
				.Insert(target, g => new AggregateWriteTarget { Id = g.Key, V = g.Sum(x => x.Val) });

			var rows = target
				.ToList()
				.Select(r => (r.Id, r.V))
				.ToArray();

			(int Id, int V)[] expected = [(1, 40), (2, 5)];

			rows.ShouldBe(expected, ignoreOrder: true);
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
