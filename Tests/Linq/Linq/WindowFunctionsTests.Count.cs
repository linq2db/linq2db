using System.Linq;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	partial class WindowFunctionsTests
	{
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void CountNoArgs([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					CountAll            = Sql.Window.Count(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					CountAllNoPartition = Sql.Window.Count(w => w.OrderBy(t.Id)),
				};

				_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void CountWithArg([SupportsAnalyticFunctionsContext(
			ProviderName.Firebird3,
			// ClickHouse has DB bug with COUNT(nullable_column) in window context
			TestProvName.AllClickHouse)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					CountArg = Sql.Window.Count(t.NullableIntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
				};

				_ = query.ToList();
		}

		// An argument is a value position: a boolean expression has to be folded into a value, since providers
		// without a native boolean type reject a bare predicate there.
		// No ORDER BY, so this is a partition-only aggregate window (COUNT(...) OVER (PARTITION BY ...)), valid
		// since SQL Server 2005 — unlike CountWithArg above, which is ordered and needs 2012+.
		[Test]
		public void CountWithBooleanArg([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var result =
				(from t in table
				select new
				{
					Id            = t.Id,
					CountBoolean  = Sql.Window.Count(t.IntValue == 20, w => w.PartitionBy(t.CategoryId)),
					CountNotNull  = Sql.Window.Count(t.IntValue,       w => w.PartitionBy(t.CategoryId)),
				})
				.OrderBy(t => t.Id)
				.ToList();

			// COUNT(<expr>) counts non-NULL values; neither expression can be NULL, so both count the whole partition.
			result.ShouldAllBe(r => r.CountBoolean == r.CountNotNull);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void CountWithFilter([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					CountFiltered = Sql.Window.Count(w => w.Filter(t.IntValue > 20).PartitionBy(t.CategoryId).OrderBy(t.Id)),
				};

				_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void CountWithDefineWindow([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				let wnd = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id))
				select new
				{
					CountAll = Sql.Window.Count(w => w.UseWindow(wnd)),
				};

				_ = query.ToList();
		}

		sealed class PartitionRow
		{
			[PrimaryKey] public int Id { get; set; }
		}

		sealed class PartitionDetail
		{
			[PrimaryKey] public int  Id    { get; set; }
			[Column]     public bool Flag  { get; set; }
			[Column]     public int? Value { get; set; }
			[Column]     public int  Num   { get; set; }
		}

		static readonly PartitionRow[] PartitionRows =
		[
			new() { Id = 1 },
			new() { Id = 2 },
			new() { Id = 3 },
			new() { Id = 4 },
		];

		static readonly PartitionDetail[] PartitionDetails =
		[
			new() { Id = 1, Flag = true,  Value = 3,    Num = 3 },
			new() { Id = 2, Flag = true,  Value = null, Num = 1 },
			new() { Id = 3, Flag = false, Value = null, Num = 3 },
		];

		[ActiveIssue(6826, Configurations = [TestProvName.AllSQLite, TestProvName.AllMySql8Plus, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllClickHouse, TestProvName.AllFirebird3Plus, TestProvName.AllDB2, TestProvName.AllYdb, TestProvName.AllAccessLibRed],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 3, 3, 3]{1}but was",
			Details = "The counts are 1, 2, 2, 1: false and NULL make two partitions. Measured on SQLite, MySqlConnector 8.0, MariaDB 11, PostgreSQL 9.2, 9.3, 9.5, 18 and 19, DuckDB, ClickHouse, Firebird 3 and 5, DB2, YDB and Access.LibRed.Accdb; the other versions and clients of these groups were not measured.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6826")]
		public void PartitionByCompoundConditionOverLeftJoin([SupportsAnalyticFunctionsContext] string context)
		{
			using var db      = GetDataContext(context);
			using var table   = db.CreateLocalTable(PartitionRows);
			using var details = db.CreateLocalTable(PartitionDetails);

			var rows =
				from t in table
				from d in details.LeftJoin(d => d.Id == t.Id)
				select new { t.Id, d.Flag, d.Value, d.Num };

			rows
				.OrderBy(r => r.Id)
				.Select(r => Sql.Window.Count(w => w.PartitionBy(r.Flag && r.Num > 2)))
				.ToList()
				.ShouldBe(new[] { 1, 3, 3, 3 });
		}

		[ActiveIssue(6826, Configurations = [TestProvName.AllSQLite, TestProvName.AllMySql8Plus, TestProvName.AllPostgreSQL, TestProvName.AllDuckDB, TestProvName.AllClickHouse, TestProvName.AllFirebird3Plus, TestProvName.AllDB2, TestProvName.AllYdb, TestProvName.AllAccessLibRed],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 3, 3, 3]{1}but was",
			Details = "The counts are 1, 2, 1, 2: false and NULL make two partitions. Measured on SQLite, MySqlConnector 8.0, MariaDB 11, PostgreSQL 9.2, 9.3, 9.5, 18 and 19, DuckDB, ClickHouse, Firebird 3 and 5, DB2, YDB and Access.LibRed.Accdb; the other versions and clients of these groups were not measured.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6826")]
		public void PartitionByCompoundConditionWithNullableOperandOverLeftJoin([SupportsAnalyticFunctionsContext] string context)
		{
			using var db      = GetDataContext(context);
			using var table   = db.CreateLocalTable(PartitionRows);
			using var details = db.CreateLocalTable(PartitionDetails);

			var rows =
				from t in table
				from d in details.LeftJoin(d => d.Id == t.Id)
				select new { t.Id, d.Flag, d.Value, d.Num };

			rows
				.OrderBy(r => r.Id)
				.Select(r => Sql.Window.Count(w => w.PartitionBy(r.Flag && r.Value > 2)))
				.ToList()
				.ShouldBe(new[] { 1, 3, 3, 3 });
		}

		[ActiveIssue(6826, Configurations = [TestProvName.AllSqlServer, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllInformix],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2, 2, 2, 2]{1}but was",
			Details = "The counts are 2, 2, 1, 1: false and NULL make two partitions. Measured on SQL Server 2017, 2022 and 2025 (Microsoft.Data.SqlClient), Oracle 11, 12, 18, 19, 21 and 23 (managed client), SapHana.Native and Informix.DB2; the other versions and clients of these groups were not measured.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6826")]
		public void PartitionByDisjunctionOverLeftJoin([SupportsAnalyticFunctionsContext] string context)
		{
			using var db      = GetDataContext(context);
			using var table   = db.CreateLocalTable(PartitionRows);
			using var details = db.CreateLocalTable(PartitionDetails);

			var rows =
				from t in table
				from d in details.LeftJoin(d => d.Id == t.Id)
				select new { t.Id, d.Flag, d.Value, d.Num };

			rows
				.OrderBy(r => r.Id)
				.Select(r => Sql.Window.Count(w => w.PartitionBy(r.Flag || r.Value > 2)))
				.ToList()
				.ShouldBe(new[] { 2, 2, 2, 2 });
		}

		// The argument modifier (DISTINCT) has to survive the boolean fold: the folded value replaces the
		// argument expression, not the SqlFunctionArgument that carries the modifier.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException),
			TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllMySql8Plus, TestProvName.AllSQLite,
			TestProvName.AllFirebird3Plus, TestProvName.AllSapHana, TestProvName.AllDB2, TestProvName.AllInformix, ProviderName.Ydb,
			ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateDistinct)]
		public void CountDistinctWithBooleanArg([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var result =
				(from t in table
				select new
				{
					Id    = t.Id,
					Count = Sql.Window.Count(t.IntValue == 20, w => w.Distinct().PartitionBy(t.CategoryId)),
				})
				.OrderBy(t => t.Id)
				.ToList();

			// COUNT(DISTINCT <flag>) per category: category 1 holds both flag values, the others only one.
			result.ShouldAllBe(r => r.Count == (r.Id == 1 || r.Id == 2 || r.Id == 5 || r.Id == 8 || r.Id == 9 ? 2 : 1));
		}

		// DISTINCT in a window aggregate is supported by Oracle, ClickHouse and DuckDB; on the providers below it is
		// rejected and gated with a descriptive error.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException),
			TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllMySql8Plus, TestProvName.AllSQLite,
			TestProvName.AllFirebird3Plus, TestProvName.AllSapHana, TestProvName.AllDB2, TestProvName.AllInformix, ProviderName.Ydb,
			ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateDistinct)]
		public void CountDistinct([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id    = t.Id,
					Count = Sql.Window.Count(t.IntValue, w => w.Distinct().PartitionBy(t.CategoryId)),
				};

				_ = query.ToList();
		}
	}
}
