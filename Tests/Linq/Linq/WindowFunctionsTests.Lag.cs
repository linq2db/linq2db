using System.Linq;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	partial class WindowFunctionsTests
	{
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void LagSimple([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id  = t.Id,
					Lag = Sql.Window.Lag(t.IntValue, w => w.OrderBy(t.Id)),
				};

				_ = query.ToList();
		}

		// An argument is a value position: a boolean expression has to be folded into a value, since providers
		// without a native boolean type reject a bare predicate there.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void LagBoolean([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var result =
				(from t in table
				select new
				{
					Id      = t.Id,
					Boolean = Sql.Window.Lag(t.IntValue == 20, w => w.OrderBy(t.Id)),
					Value   = Sql.Window.Lag(t.IntValue,       w => w.OrderBy(t.Id)),
				})
				.OrderBy(t => t.Id)
				.ToList();

			// The folded flag must round-trip as a bool matching the same window's lagged value.
			result.ShouldAllBe(r => r.Boolean == (r.Value == 20));
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void LagWithOffset([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id  = t.Id,
					Lag = Sql.Window.Lag(t.IntValue, 2, w => w.OrderBy(t.Id)),
				};

				_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Ydb, TestProvName.AllMariaDB, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLagDefault)]
		public void LagWithOffsetAndDefault([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id  = t.Id,
					Lag = Sql.Window.Lag(t.IntValue, 2, 0, w => w.OrderBy(t.Id)),
				};

				_ = query.ToList();
		}

		// PostgreSQL before 14 needs one type for the value and the default, and a bare 0 is an integer there.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Ydb, TestProvName.AllMariaDB, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLagDefault)]
		public void LagWithLiteralDefault([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					Decimal = Sql.Window.Lag(t.DecimalValue, 1, 0m, w => w.OrderBy(t.Id)),
					Long    = Sql.Window.Lag(t.LongValue, 1, 0L, w => w.OrderBy(t.Id)),
					Short   = Sql.Window.Lag(t.ShortValue, 1, (short)0, w => w.OrderBy(t.Id)),
					Byte    = Sql.Window.Lag(t.ByteValue, 1, (byte)0, w => w.OrderBy(t.Id)),
					Float   = Sql.Window.Lag(t.FloatValue, 1, 0f, w => w.OrderBy(t.Id)),
					Double  = Sql.Window.Lag(t.DoubleValue, 1, 1.5d, w => w.OrderBy(t.Id)),
				};

			var expected = data
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					Decimal = t.DecimalValue,
					Long    = t.LongValue,
					Short   = t.ShortValue,
					Byte    = t.ByteValue,
					Float   = t.FloatValue,
					Double  = t.DoubleValue,
				})
				.ToList();

			var missing = new { Decimal = 0m, Long = 0L, Short = (short)0, Byte = (byte)0, Float = 0f, Double = 1.5d };

			query
				.ToArray()
				.ShouldBe([missing, .. expected.Take(expected.Count - 1)]);
		}

		// The server counts and sums integers in bigint and averages them in numeric, whatever type the query declares.
		[Test]
		public void LagWithLiteralDefaultOverComputedValue([IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllSQLite)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var groups =
				from t in table
				group t by t.CategoryId into g
				select new
				{
					Id      = g.Key,
					Count   = g.Count(),
					Sum     = g.Sum(t => t.IntValue),
					Average = g.Average(t => t.IntValue),
				};

			var query =
				from g in groups
				orderby g.Id
				select new
				{
					Count    = Sql.Window.Lag(g.Count, 1, 0, w => w.OrderBy(g.Id)),
					Sum      = Sql.Window.Lag(g.Sum, 1, 0, w => w.OrderBy(g.Id)),
					Average  = Sql.Window.Lag(g.Average, 1, 1.5d, w => w.OrderBy(g.Id)),
					Constant = Sql.Window.Lag(g.Id == 1 ? 2m : 3m, 1, 0m, w => w.OrderBy(g.Id)),
				};

			var expected = data
				.GroupBy(t => t.CategoryId)
				.OrderBy(g => g.Key)
				.Select(g => new
				{
					Count    = g.Count(),
					Sum      = g.Sum(t => t.IntValue),
					Average  = g.Average(t => t.IntValue),
					Constant = g.Key == 1 ? 2m : 3m,
				})
				.ToList();

			var missing = new { Count = 0, Sum = 0, Average = 1.5d, Constant = 0m };

			query
				.ToArray()
				.ShouldBe([missing, .. expected.Take(expected.Count - 1)]);
		}

		// With InlineParameters a variable is written as a bare literal too, which only PostgreSQL before 14 refuses.
		[Test]
		public void LagWithInlinedDefault([IncludeDataSources(true, TestProvName.AllPostgreSQL, TestProvName.AllSQLite)] string context)
		{
			var data    = WindowFunctionTestEntity.Seed();
			var missing = new { Decimal = 0m, NullDecimal = (decimal?)null, Long = 0L, Short = (short)0, Double = 0d };

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			db.InlineParameters = true;

			var query =
				from t in table
				orderby t.Id
				select new
				{
					Decimal     = Sql.Window.Lag(t.DecimalValue, 1, missing.Decimal, w => w.OrderBy(t.Id)),
					NullDecimal = Sql.Window.Lag(t.NullableDecimalValue, 1, missing.NullDecimal, w => w.OrderBy(t.Id)),
					Long        = Sql.Window.Lag(t.LongValue, 1, missing.Long, w => w.OrderBy(t.Id)),
					Short       = Sql.Window.Lag(t.ShortValue, 1, missing.Short, w => w.OrderBy(t.Id)),
					Double      = Sql.Window.Lag(t.DoubleValue, 1, missing.Double, w => w.OrderBy(t.Id)),
				};

			var expected = data
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					Decimal     = t.DecimalValue,
					NullDecimal = t.NullableDecimalValue,
					Long        = t.LongValue,
					Short       = t.ShortValue,
					Double      = t.DoubleValue,
				})
				.ToList();

			query
				.ToArray()
				.ShouldBe([missing, .. expected.Take(expected.Count - 1)]);
		}

		[Table]
		sealed class LagStoredTypeEntity
		{
			[PrimaryKey]                                                     public int     Id           { get; set; }
			[Column]                                                         public short   Short        { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 10, Scale = 2)] public int     IntAsDecimal { get; set; }
			[Column(DbType = "bigint")]                                      public int     IntAsBigInt  { get; set; }
			[Column(DataType = DataType.Int32)]                              public decimal DecimalAsInt { get; set; }
			[Column(DataType = DataType.Decimal, Precision = 10, Scale = 2)] public decimal Decimal      { get; set; }

			[Column(DataType = DataType.Int64)]
			[ValueConverter(ConverterType = typeof(CentsConverter))]
			public decimal Cents { get; set; }

			sealed class CentsConverter() : ValueConverter<decimal, long>(v => (long)(v * 100), v => v / 100m, false);
		}

		// A default has to come back as it is, whatever type its column is stored in.
		[Test]
		public void LagWithLiteralDefaultOverOtherStoredType([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			LagStoredTypeEntity[] data =
			[
				new() { Id = 1, Short = 1, IntAsDecimal = 2, IntAsBigInt = 3, DecimalAsInt = 4, Decimal = 5.25m },
				new() { Id = 2, Short = 6, IntAsDecimal = 7, IntAsBigInt = 8, DecimalAsInt = 9, Decimal = 10.25m },
			];

			var ms = new MappingSchema();
			ms.SetDataType(typeof(decimal), new SqlDataType(DataType.Decimal, typeof(decimal), 10, 2));

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					Short        = Sql.Window.Lag((int)t.Short, 1, 100000, w => w.OrderBy(t.Id)),
					IntAsDecimal = Sql.Window.Lag(t.IntAsDecimal, 1, 0, w => w.OrderBy(t.Id)),
					IntAsBigInt  = Sql.Window.Lag(t.IntAsBigInt, 1, 0, w => w.OrderBy(t.Id)),
					DecimalAsInt = Sql.Window.Lag(t.DecimalAsInt, 1, 0m, w => w.OrderBy(t.Id)),
					Decimal      = Sql.Window.Lag(t.Decimal, 1, 0.123m, w => w.OrderBy(t.Id)),
				};

			query
				.ToArray()
				.ShouldBe(
				[
					new { Short = 100000, IntAsDecimal = 0, IntAsBigInt = 0, DecimalAsInt = 0m, Decimal = 0.123m },
					new { Short = 1,      IntAsDecimal = 2, IntAsBigInt = 3, DecimalAsInt = 4m, Decimal = 5.25m  },
				]);
		}

		// The default of a converted column is a stored value already, so its type is not the one the query declares.
		[Test]
		public void LagWithInlinedDefaultOverConvertedColumn([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<LagStoredTypeEntity>();

			db.InlineParameters = true;

			var query =
				from t in table
				select Sql.Window.Lag(t.Cents, 1, 1.5m, w => w.OrderBy(t.Id));

			query
				.ToSqlQuery()
				.Sql
				.ShouldContain("\"Cents\", 1, 150)");
		}

		// From 14 on the server finds the common type itself. Server 14 is detected as the dialect of 13.
		[Test]
		public void LagWithLiteralDefaultIsTypedOnlyWhereNeeded([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					Int     = Sql.Window.Lag(t.IntValue, 1, 0, w => w.OrderBy(t.Id)),
					Decimal = Sql.Window.Lag(t.DecimalValue, 1, 0m, w => w.OrderBy(t.Id)),
				};

			var sql = query.ToSqlQuery().Sql;

			sql.ShouldContain("\"IntValue\", 1, 0)");
			sql.ShouldContain(context.IsAnyOf(TestProvName.AllPostgreSQL14Minus)
				? "\"DecimalValue\", 1, 0::decimal)"
				: "\"DecimalValue\", 1, 0)");
		}

		[ActiveIssue(6080, Configuration = TestProvName.AllYdb, ErrorMessage = "Default value argument for LEAD/LAG{0}could not be converted to SQL",
			Details = "The LEAD/LAG default refusal reason is replaced by a generic 'could not be converted to SQL' through AsSubQuery; measured on YDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6080")]
		// YDB: it refuses the LEAD/LAG default argument, and AsSubQuery replaces the refusal reason with a generic message; SQLite is the control
		public void LagDefaultRefusalReasonKeptThroughAsSubQueryFilter([IncludeDataSources(true, TestProvName.AllYdb, TestProvName.AllSQLiteBase)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var windowed = table
				.Select(r => new { Lag = Sql.Window.Lag(r.IntValue, 1, r.IntValue, w => w.OrderBy(r.Id)) })
				.AsSubQuery();

			// asserted in the body rather than with ThrowsForProvider, which would take precedence over the ActiveIssue gate
			if (context.IsAnyOf(TestProvName.AllYdb))
			{
				Assert.That(
					() => windowed.Count(r => r.Lag < 15),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_WindowFunction_LeadLagDefault));
				return;
			}

			var count = windowed
				.Count(r => r.Lag < 15);

			// lagged values by Id: 10 (default), 10, 20, 30, ...
			count.ShouldBe(2);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void LagWithPartition([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id  = t.Id,
					Lag = Sql.Window.Lag(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
				};

				_ = query.ToList();
		}

		// IGNORE NULLS for LEAD/LAG is supported by Oracle, DB2, Informix and SQL Server 2022+.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		[ThrowsForProvider(typeof(LinqToDBException),
			TestProvName.AllPostgreSQL18Minus, TestProvName.AllMySql8Plus, TestProvName.AllSQLite, TestProvName.AllClickHouse,
			TestProvName.AllFirebird3Plus, TestProvName.AllSapHana,
			TestProvName.AllSqlServer2012, TestProvName.AllSqlServer2014, TestProvName.AllSqlServer2016, TestProvName.AllSqlServer2017, TestProvName.AllSqlServer2019,
			ProviderName.Ydb,
			ErrorMessage = ErrorHelper.Error_WindowFunction_NullTreatment)]
		public void LagIgnoreNulls([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id  = t.Id,
					Lag = Sql.Window.Lag(t.IntValue, w => w.IgnoreNulls().PartitionBy(t.CategoryId).OrderBy(t.Id)),
				};

				_ = query.ToList();
		}
	}
}
