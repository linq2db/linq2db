using System;
using System.Linq;

using LinqToDB;
using LinqToDB.Internal.Common;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	partial class WindowFunctionsTests
	{
		// MAX takes only numeric arguments, so a boolean can reach this function only through the window clause.
		// ORDER BY / PARTITION BY are value positions: providers without a native boolean type reject a bare
		// predicate there, so it has to be folded into a value.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void MaxWithBooleanWindow([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id           = t.Id,
					ByOrder      = Sql.Window.Max(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.IntValue == 20).ThenBy(t.Id)),
					ByPartition  = Sql.Window.Max(t.IntValue, w => w.PartitionBy(t.IntValue == 20).OrderBy(t.Id)),
					ByNullCheck  = Sql.Window.Max(t.IntValue, w => w.PartitionBy(t.NullableIntValue != null).OrderBy(t.Id)),
				};

				_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void MaxOverloads([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				let w = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id))
				select new
				{
					IntSum             = Sql.Window.Max(t.IntValue,             w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableIntSum     = Sql.Window.Max(t.NullableIntValue,     w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					LongSum            = Sql.Window.Max(t.LongValue,            w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableLongSum    = Sql.Window.Max(t.NullableLongValue,    w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					DoubleSum          = Sql.Window.Max(t.DoubleValue,          w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableDoubleSum  = Sql.Window.Max(t.NullableDoubleValue,  w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					DecimalSum         = Sql.Window.Max(t.DecimalValue,         w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableDecimalSum = Sql.Window.Max(t.NullableDecimalValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					FloatSum           = Sql.Window.Max(t.FloatValue,           w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableFloatSum   = Sql.Window.Max(t.NullableFloatValue,   w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					ShortSum           = Sql.Window.Max(t.ShortValue,           w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableShortSum   = Sql.Window.Max(t.NullableShortValue,   w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					ByteSum            = Sql.Window.Max(t.ByteValue,            w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableByteSum    = Sql.Window.Max(t.NullableByteValue,    w => w.PartitionBy(t.CategoryId).OrderBy(t.Id))
				};

				query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void MaxOverloadsViaWindow([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				let wnd = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id))
				select new
				{
					IntSum             = Sql.Window.Max(t.IntValue,             w => w.UseWindow(wnd)),
					NullableIntSum     = Sql.Window.Max(t.NullableIntValue,     w => w.UseWindow(wnd)),
					LongSum            = Sql.Window.Max(t.LongValue,            w => w.UseWindow(wnd)),
					NullableLongSum    = Sql.Window.Max(t.NullableLongValue,    w => w.UseWindow(wnd)),
					DoubleSum          = Sql.Window.Max(t.DoubleValue,          w => w.UseWindow(wnd)),
					NullableDoubleSum  = Sql.Window.Max(t.NullableDoubleValue,  w => w.UseWindow(wnd)),
					DecimalSum         = Sql.Window.Max(t.DecimalValue,         w => w.UseWindow(wnd)),
					NullableDecimalSum = Sql.Window.Max(t.NullableDecimalValue, w => w.UseWindow(wnd)),
					FloatSum           = Sql.Window.Max(t.FloatValue,           w => w.UseWindow(wnd)),
					NullableFloatSum   = Sql.Window.Max(t.NullableFloatValue,   w => w.UseWindow(wnd)),
					ShortSum           = Sql.Window.Max(t.ShortValue,           w => w.UseWindow(wnd)),
					NullableShortSum   = Sql.Window.Max(t.NullableShortValue,   w => w.UseWindow(wnd)),
					ByteSum            = Sql.Window.Max(t.ByteValue,            w => w.UseWindow(wnd)),
					NullableByteSum    = Sql.Window.Max(t.NullableByteValue,    w => w.UseWindow(wnd))
				};

				query.ToList();
		}

		// DISTINCT in a window aggregate is supported by Oracle, ClickHouse and DuckDB; on the providers below it is
		// rejected and gated with a descriptive error.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException),
			TestProvName.AllSqlServer, TestProvName.AllPostgreSQL, TestProvName.AllMySql8Plus, TestProvName.AllSQLite,
			TestProvName.AllFirebird3Plus, TestProvName.AllSapHana, TestProvName.AllDB2, TestProvName.AllInformix, ProviderName.Ydb,
			ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateDistinct)]
		public void MaxDistinct([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id  = t.Id,
					Max = Sql.Window.Max(t.IntValue, w => w.Distinct().PartitionBy(t.CategoryId)),
				};

				query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void MaxNonNumericTypes([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var result =
			(
				from t in table
				select new
				{
					t.Id,
					Name      = Sql.Window.Max(t.Name,      w => w.PartitionBy(t.CategoryId)),
					Timestamp = Sql.Window.Max(t.Timestamp, w => w.PartitionBy(t.CategoryId)),
				}
			).ToList();

			result.Count.ShouldBe(data.Length);

			foreach (var row in result)
			{
				var categoryId = data.Single(d => d.Id == row.Id).CategoryId;
				var group      = data.Where(d => d.CategoryId == categoryId).ToList();

				row.Name     .ShouldBe(group.Where(g => g.Name != null).Select(g => g.Name).OrderBy(n => n, StringComparer.Ordinal).Last());
				row.Timestamp.ShouldBe(group.Where(g => g.Timestamp != null).Select(g => g.Timestamp).Max());
			}
		}
	}
}
