using System;
using System.Linq;
using System.Text;

using LinqToDB;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.ClickHouse;
using LinqToDB.DataProvider.Firebird;
using LinqToDB.DataProvider.Oracle;
using LinqToDB.Mapping;

#if !NETFRAMEWORK
using LinqToDB.DataProvider.DuckDB;
using LinqToDB.DataProvider.Ydb;
#endif

using NUnit.Framework;

using Shouldly;

namespace Tests.Mapping
{
	// NaN / ±Infinity through the provider literal builders and the ClickHouse MySql string conversions, which test and
	// build them from bit patterns (https://github.com/linq2db/linq2db/issues/6051). The JIT fault itself is guarded by
	// Tests/Tests.FpuJit; these pin the produced values.
	[TestFixture]
	public class SpecialFloatingPointValueTests : TestBase
	{
		// version-pinned factories: the unversioned ones auto-detect by opening a connection
		static IDataProvider GetProvider(string provider) => provider switch
		{
			"Oracle"   => OracleTools.GetDataProvider(OracleVersion.v12, OracleProvider.Managed),
			"Firebird" => FirebirdTools.GetDataProvider(FirebirdVersion.v5),
#if !NETFRAMEWORK
			"DuckDB"   => DuckDBTools.GetDataProvider(),
			"Ydb"      => YdbTools.GetDataProvider(),
#endif
			_          => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
		};

		static string Literal(IDataProvider provider, object value)
		{
			var sb = new StringBuilder();

			provider.MappingSchema.ValueToSqlConverter.Convert(sb, provider.MappingSchema, new DataOptions(), value);

			return sb.ToString();
		}

		[TestCase("Oracle",   "BINARY_DOUBLE_NAN", "BINARY_DOUBLE_INFINITY", "-BINARY_DOUBLE_INFINITY", "1.5D")]
		[TestCase("Firebird", "LOG(1, 1)",         "LOG(1, 2)",              "LOG(1, 0.5)",             "1.5")]
#if !NETFRAMEWORK
		[TestCase("DuckDB",   "'NaN'::DOUBLE",     "'Infinity'::DOUBLE",     "'-Infinity'::DOUBLE",     "1.5")]
		[TestCase("Ydb",      "Double('NaN')",     "Double('inf')",          "Double('-inf')",          "Double('1.5')")]
#endif
		public void DoubleLiterals(string provider, string nan, string positiveInfinity, string negativeInfinity, string finite)
		{
			var dataProvider = GetProvider(provider);

			Literal(dataProvider, double.NaN).ShouldBe(nan);
			Literal(dataProvider, double.PositiveInfinity).ShouldBe(positiveInfinity);
			Literal(dataProvider, double.NegativeInfinity).ShouldBe(negativeInfinity);
			Literal(dataProvider, 1.5d).ShouldBe(finite);
		}

		[TestCase("Oracle",   "BINARY_FLOAT_NAN",         "BINARY_FLOAT_INFINITY",    "-BINARY_FLOAT_INFINITY",     "1.5")]
		[TestCase("Firebird", "CAST(LOG(1, 1) AS FLOAT)", "CAST(LOG(1, 2) AS FLOAT)", "CAST(LOG(1, 0.5) AS FLOAT)", "1.5")]
#if !NETFRAMEWORK
		[TestCase("DuckDB",   "'NaN'::FLOAT",             "'Infinity'::FLOAT",        "'-Infinity'::FLOAT",         "'1.5'::FLOAT")]
		[TestCase("Ydb",      "Float('NaN')",             "Float('inf')",             "Float('-inf')",              "Float('1.5')")]
#endif
		public void FloatLiterals(string provider, string nan, string positiveInfinity, string negativeInfinity, string finite)
		{
			var dataProvider = GetProvider(provider);

			Literal(dataProvider, float.NaN).ShouldBe(nan);
			Literal(dataProvider, float.PositiveInfinity).ShouldBe(positiveInfinity);
			Literal(dataProvider, float.NegativeInfinity).ShouldBe(negativeInfinity);
			Literal(dataProvider, 1.5f).ShouldBe(finite);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6051")]
		public void ClickHouseMySqlStringToDouble()
		{
			var mappingSchema = ClickHouseTools.GetDataProvider(ClickHouseProvider.MySqlConnector).MappingSchema;
			var convert       = mappingSchema.GetConvertExpression<string, double>(checkNull: false, createDefault: false)!.Compile();

			BitConverter.DoubleToInt64Bits(convert("nan")).ShouldBe(BitConverter.DoubleToInt64Bits(double.NaN));
			convert("inf").ShouldBe(double.PositiveInfinity);
			convert("-inf").ShouldBe(double.NegativeInfinity);
			convert("1.5").ShouldBe(1.5d);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6051")]
		public void ClickHouseMySqlStringToFloat()
		{
			var mappingSchema = ClickHouseTools.GetDataProvider(ClickHouseProvider.MySqlConnector).MappingSchema;
			var convert       = mappingSchema.GetConvertExpression<string, float>(checkNull: false, createDefault: false)!.Compile();

			BitConverter.GetBytes(convert("nan")).ShouldBe(BitConverter.GetBytes(float.NaN));
			convert("inf").ShouldBe(float.PositiveInfinity);
			convert("-inf").ShouldBe(float.NegativeInfinity);
			convert("1.5").ShouldBe(1.5f);
		}

		sealed class DoubleRateRow
		{
			[PrimaryKey] public int    Id   { get; set; }
			             public double Rate { get; set; }
		}

		[ActiveIssue(6389, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Expected: property Count equal to 0{0}But was:{0}1",
			Details = "The bare G17 literal 0.19999999999999998 is typed DECIMAL(17,16) and rounds to 0.2, so IN matches the 0.2 row; measured on DuckDB.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6389")]
		// DuckDB: a bare G17 double literal is typed DECIMAL(17,16) and rounds, so IN matches a neighbouring double; SQLite is the control
		public void DoubleLiteralsInListKeepExactValue([IncludeDataSources(true, TestProvName.AllDuckDB, TestProvName.AllSQLiteBase)] string context)
		{
			DoubleRateRow[] data =
			[
				new DoubleRateRow { Id = 1, Rate = 0.2  },
				new DoubleRateRow { Id = 2, Rate = 1.91 },
			];

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			// the nearest double below 0.2, a different value from the stored 0.2
			var rates  = new[] { 0.19999999999999998 };
			var hidden = new[] { 0.2, 1.91 };

			var included =
				from r in table
				where rates.Contains(r.Rate)
				select r;

			var excluded =
				from r in table
				where !hidden.Contains(r.Rate)
				select r;

			AssertQuery(included);
			AssertQuery(excluded);

			included
				.ToArray()
				.ShouldBeEmpty();

			excluded
				.ToArray()
				.ShouldBeEmpty();
		}
	}
}
