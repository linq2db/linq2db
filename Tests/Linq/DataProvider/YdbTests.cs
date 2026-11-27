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

		// a decimal parameter given as text: its scale pads the text and its digits are parsed, so both are bounded first;
		// any client, remote untrusted included, reaches it
		static object MakeDecimalValue(string value, int precision, int scale)
		{
			var make = typeof(YdbProviderAdapter).GetMethod("MakeDecimalValue", BindingFlags.NonPublic | BindingFlags.Static)!;

			try
			{
				return make.Invoke(null, [value, precision, scale])!;
			}
			catch (TargetInvocationException ex)
			{
				System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
				throw;
			}
		}

		static readonly (string Value, int Precision, int Scale)[] _decimalTexts =
		[
			("0",           1,  1),
			("0.9",         1,  1),
			("-0.99",       10, 10),
			("0.9",         35, 35),
			("123.45",      10, 2),
			("-1",          22, 9),
			// a precision given without a scale: the default scale 9 exceeds it
			("1.5",         5,  9),
			(new string('9', 35), 35, 0),
		];

		[Test]
		public void DecimalTextIsConvertedAsBefore([ValueSource(nameof(_decimalTexts))] (string Value, int Precision, int Scale) text)
		{
			var value = MakeDecimalValue(text.Value, text.Precision, text.Scale);

			// the text with its fraction padded to the scale, read as one integer
			var dot      = text.Value.IndexOf('.', StringComparison.Ordinal);
			var fraction = dot < 0 ? 0 : text.Value.Length - dot - 1;
			var digits   = text.Value.Replace(".", "", StringComparison.Ordinal) + new string('0', Math.Max(0, text.Scale - fraction));
			var bytes    = new byte[16];
			var raw      = System.Numerics.BigInteger.Parse(digits, CultureInfo.InvariantCulture).ToByteArray();

			if (raw[raw.Length - 1] >= 0x80)
				for (var i = 0; i < bytes.Length; i++)
					bytes[i] = 0xFF;

			Array.Copy(raw, bytes, Math.Min(16, raw.Length));

			var type = value.GetType();

			((ulong)type.GetProperty("Low")!.GetValue(value)!) .ShouldBe(BitConverter.ToUInt64(bytes, 0));
			((ulong)type.GetProperty("High")!.GetValue(value)!).ShouldBe(BitConverter.ToUInt64(bytes, 8));
		}

		static readonly (string Value, int Precision, int Scale)[] _refusedDecimalTexts =
		[
			("1",                     22, 50_000_000),
			("1",                     36, 0),
			("1",                     22, -1),
			("1",                     0,  0),
			(new string('1', 129),    35, 0),
			("0." + new string('0', 127), 35, 0),
		];

		[Test]
		public void DecimalTextBeyondTheTypeIsRefused([ValueSource(nameof(_refusedDecimalTexts))] (string Value, int Precision, int Scale) text)
		{
#if NET
			var allocated = GC.GetAllocatedBytesForCurrentThread();
#endif

			Shouldly.Should.Throw<LinqToDBException>(() => MakeDecimalValue(text.Value, text.Precision, text.Scale));

#if NET
			(GC.GetAllocatedBytesForCurrentThread() - allocated).ShouldBeLessThan(1024L * 1024);
#endif
		}
	}
}
