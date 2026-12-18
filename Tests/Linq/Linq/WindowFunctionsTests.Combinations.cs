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
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		// YDB and SAP HANA: gate RANGE (the AvgFilteredRange member) — RANGE is the frame type, so it is reported before any other clause.
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Ydb, TestProvName.AllSapHana, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void AggregateWithFilter([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					SumFiltered             = Sql.Window.Sum(t.IntValue, w => w.Filter(t.CategoryId == 1).PartitionBy(t.CategoryId).OrderBy(t.Id)),
					SumFilteredWithFrame    = Sql.Window.Sum(t.IntValue, w => w.Filter(t.IntValue > 20).OrderBy(t.Id).RowsBetween.Unbounded.And.CurrentRow),
					SumFilterPartitionFrame = Sql.Window.Sum(t.IntValue, w => w.Filter(t.IntValue > 10).PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.ValuePreceding(1).And.ValueFollowing(1)),
					AvgFilteredRange        = Sql.Window.Average(t.DoubleValue, w => w.Filter(t.DoubleValue > 15.0).OrderBy(t.Id).RangeBetween.Unbounded.And.CurrentRow),
					MinFiltered             = Sql.Window.Min(t.IntValue, w => w.Filter(t.IntValue > 10).PartitionBy(t.CategoryId).OrderBy(t.Id)),
					MaxFilteredFrame        = Sql.Window.Max(t.IntValue, w => w.Filter(t.IntValue < 80).OrderBy(t.Id).RowsBetween.Unbounded.And.CurrentRow),
					CountFiltered           = Sql.Window.Count(w => w.Filter(t.IntValue > 20).PartitionBy(t.CategoryId).OrderBy(t.Id)),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		// YDB and SAP HANA: gate RANGE (the SumRange member).
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Ydb, TestProvName.AllSapHana, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void AggregateWithFrame([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					SumFrame    = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.Unbounded.And.CurrentRow),
					SumFrameVal = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.ValuePreceding(2).And.ValueFollowing(2)),
					SumRange    = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RangeBetween.Unbounded.And.CurrentRow),
					AvgFrame    = Sql.Window.Average(t.DoubleValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.ValuePreceding(1).And.CurrentRow),
					CountFrame  = Sql.Window.Count(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.Unbounded.And.CurrentRow),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		public void CountArgWithFrame([SupportsAnalyticFunctionsContext(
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
					CountArgFrame = Sql.Window.Count(t.NullableIntValue, w => w.OrderBy(t.Id).RowsBetween.ValuePreceding(2).And.ValueFollowing(2)),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllPostgreSQL10Minus, TestProvName.AllSqlServer2012Plus, TestProvName.AllClickHouse, TestProvName.AllMySql80, TestProvName.AllMariaDB, ProviderName.Firebird4, ProviderName.Firebird5, TestProvName.AllDB2, TestProvName.AllInformix, ProviderName.Ydb, TestProvName.AllSapHana, TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameExclude)]
		public void AggregateWithFrameExclude([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					SumFrameExclude      = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.Unbounded.And.Unbounded.ExcludeCurrentRow()),
					AvgGroupsExcludeTies = Sql.Window.Average(t.DoubleValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).GroupsBetween.Unbounded.And.Unbounded.ExcludeTies()),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		// MariaDB and YDB excluded (DataSources is an exclude list): neither supports the LEAD/LAG default-value (3rd) argument,
		// and YDB additionally hits a type-annotation limit on this mixed projection.
		public void MixedFunctionsInOneSelect([SupportsAnalyticFunctionsContext(TestProvName.AllMariaDB, ProviderName.Ydb)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					RowNum    = Sql.Window.RowNumber(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					Rank      = Sql.Window.Rank(w => w.PartitionBy(t.CategoryId).OrderBy(t.IntValue)),
					DenseRank = Sql.Window.DenseRank(w => w.PartitionBy(t.CategoryId).OrderBy(t.IntValue)),
					Sum       = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.Unbounded.And.CurrentRow),
					LeadVal   = Sql.Window.Lead(t.IntValue, 1, 0, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					LagVal    = Sql.Window.Lag(t.IntValue, 1, 0, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					First     = Sql.Window.FirstValue(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.Unbounded.And.CurrentRow),
					Last      = Sql.Window.LastValue(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.Unbounded.And.Unbounded),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_FirstLastValue)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		// YDB and SAP HANA: gate RANGE (the FirstRange member).
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Ydb, TestProvName.AllSapHana, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void ValueFunctionWithFrames([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					FirstRows       = Sql.Window.FirstValue(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.Unbounded.And.CurrentRow),
					FirstRange      = Sql.Window.FirstValue(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RangeBetween.Unbounded.And.CurrentRow),
					LastRowsAll     = Sql.Window.LastValue(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.Unbounded.And.Unbounded),
					LastRowsCurrent = Sql.Window.LastValue(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.CurrentRow.And.Unbounded),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, TestProvName.AllSqlServer2012Plus, TestProvName.AllInformix, ErrorMessage = ErrorHelper.Error_WindowFunction_NthValue)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllPostgreSQL10Minus, TestProvName.AllClickHouse, TestProvName.AllMySql80, TestProvName.AllMariaDB, ProviderName.Firebird4, ProviderName.Firebird5, TestProvName.AllDB2, ProviderName.Ydb, TestProvName.AllSapHana, TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameExclude)]
		public void ValueFunctionWithFrameExclude([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					NthRowsAll   = Sql.Window.NthValue(t.IntValue, 2L, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.Unbounded.And.Unbounded),
					FirstExclude = Sql.Window.FirstValue(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.Unbounded.And.Unbounded.ExcludeCurrentRow()),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		public void RowsFrameAllBoundaries([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					RowsUnbCurr  = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.Unbounded.And.CurrentRow),
					RowsUnbUnb   = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.Unbounded.And.Unbounded),
					RowsUnbVal   = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.Unbounded.And.ValueFollowing(3)),
					RowsCurrCurr = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.CurrentRow.And.CurrentRow),
					RowsCurrUnb  = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.CurrentRow.And.Unbounded),
					RowsCurrVal  = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.CurrentRow.And.ValueFollowing(3)),
					RowsValCurr  = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.ValuePreceding(2).And.CurrentRow),
					RowsValUnb   = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.ValuePreceding(2).And.Unbounded),
					RowsValVal   = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.ValuePreceding(2).And.ValueFollowing(3)),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void RangeFrameBoundaries([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					RangeUnbCurr = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RangeBetween.Unbounded.And.CurrentRow),
					RangeUnbUnb  = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RangeBetween.Unbounded.And.Unbounded),
					RangeCurrUnb = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RangeBetween.CurrentRow.And.Unbounded),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void DefineWindowReuseRanking([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				let wnd = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id))
				select new
				{
					RowNum = Sql.Window.RowNumber(w => w.UseWindow(wnd)),
					Rank   = Sql.Window.Rank(w => w.UseWindow(wnd)),
					Sum    = Sql.Window.Sum(t.IntValue, w => w.UseWindow(wnd)),
					Avg    = Sql.Window.Average(t.DoubleValue, w => w.UseWindow(wnd)),
					Min    = Sql.Window.Min(t.IntValue, w => w.UseWindow(wnd)),
					Max    = Sql.Window.Max(t.IntValue, w => w.UseWindow(wnd)),
					Count  = Sql.Window.Count(w => w.UseWindow(wnd)),
					Lead   = Sql.Window.Lead(t.IntValue, w => w.UseWindow(wnd)),
					Lag    = Sql.Window.Lag(t.IntValue, w => w.UseWindow(wnd)),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_FirstLastValue)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		public void DefineWindowReuseValueFunctions([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				let wnd = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.Unbounded.And.Unbounded)
				select new
				{
					First = Sql.Window.FirstValue(t.IntValue, w => w.UseWindow(wnd)),
					Last  = Sql.Window.LastValue(t.IntValue, w => w.UseWindow(wnd)),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllPostgreSQL10Minus, TestProvName.AllSqlServer2012Plus, TestProvName.AllClickHouse, TestProvName.AllMySql80, TestProvName.AllMariaDB, ProviderName.Firebird4, ProviderName.Firebird5, TestProvName.AllDB2, TestProvName.AllInformix, ProviderName.Ydb, TestProvName.AllSapHana, TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameExclude)]
		public void FrameExclusionRows([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					ExclCurrRow = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.Unbounded.And.Unbounded.ExcludeCurrentRow()),
					ExclGroup   = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.Unbounded.And.Unbounded.ExcludeGroup()),
					ExclTies    = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.Unbounded.And.Unbounded.ExcludeTies()),
					ValExcl     = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RowsBetween.ValuePreceding(2).And.ValueFollowing(2).ExcludeCurrentRow()),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllPostgreSQL10Minus, TestProvName.AllSqlServer2012Plus, TestProvName.AllClickHouse, TestProvName.AllMySql80, TestProvName.AllMariaDB, ProviderName.Firebird4, ProviderName.Firebird5, TestProvName.AllDB2, TestProvName.AllInformix, TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameExclude)]
		public void FrameExclusionRange([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					RangeExclCurrRow = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RangeBetween.Unbounded.And.Unbounded.ExcludeCurrentRow()),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllPostgreSQL10Minus, TestProvName.AllSqlServer2012Plus, TestProvName.AllClickHouse, TestProvName.AllMySql80, TestProvName.AllMariaDB, ProviderName.Firebird3, ProviderName.Firebird4, ProviderName.Firebird5, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllInformix, ProviderName.Ydb, TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameGroups)]
		public void FrameExclusionGroups([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					GroupsExclTies = Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).GroupsBetween.Unbounded.And.Unbounded.ExcludeTies()),
				};

			_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLagDefault)]
		// MariaDB excluded (DataSources is an exclude list): it does not support the LEAD/LAG default-value (3rd) argument.
		public void LeadLagAllOverloads([SupportsAnalyticFunctionsContext(TestProvName.AllMariaDB)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Lead1 = Sql.Window.Lead(t.IntValue,       w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					Lead2 = Sql.Window.Lead(t.IntValue, 2,    w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					Lead3 = Sql.Window.Lead(t.IntValue, 2, 0, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					Lag1  = Sql.Window.Lag(t.IntValue,        w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					Lag2  = Sql.Window.Lag(t.IntValue, 2,     w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					Lag3  = Sql.Window.Lag(t.IntValue, 2, 0,  w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
				};

			_ = query.ToList();
		}

		// A window function whose whole call — argument and window definition — references no table column is still
		// server-side: without the ServerSideOnly marker the enclosing comparison looked client-evaluable and was
		// folded into a query parameter, so the throwing stub was invoked at execution time (issue #5782).
		[Test]
		public void FunctionWithoutColumnReference([SupportsAnalyticFunctionsContext] string context)
		{
			var data     = WindowFunctionTestEntity.Seed();
			var rowCount = data.Length;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					CountAll   = Sql.Window.Count(w => w),
					CountConst = Sql.Window.Count(1, w => w),
					SumConst   = Sql.Window.Sum(1, w => w),
					// Left out when this test was written because it emitted ORDER BY 1, which SQL Server rejects
					// with error 5308. A constant sort key no longer reaches any dialect, so it needs no gate.
					RowNumConst = Sql.Window.RowNumber(w => w.OrderBy(1)),
					AllRows    = Sql.Window.Count(w => w) == rowCount     && Sql.Window.Sum(t.IntValue, w => w) > 0,
					WrongCount = Sql.Window.Count(w => w) == rowCount + 1 && Sql.Window.Sum(t.IntValue, w => w) > 0,
				};

			var result = query.ToList();

			result.Count.ShouldBe(data.Length);
			result.ShouldAllBe(r => r.CountAll   == data.Length);
			result.ShouldAllBe(r => r.CountConst == data.Length);
			result.ShouldAllBe(r => r.SumConst   == data.Length);
			result.ShouldAllBe(r => r.AllRows);
			result.ShouldAllBe(r => !r.WrongCount);

			// Every row ties on the constant key, so the numbering is arbitrary but still a complete 1..N.
			result.Select(r => r.RowNumConst)
				.OrderBy(n => n)
				.ShouldBe(Enumerable.Range(1, data.Length).Select(n => (long)n));
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void LeadLagDifferentTypes([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					LeadDouble   = Sql.Window.Lead(t.DoubleValue,      w => w.OrderBy(t.Id)),
					LagDecimal   = Sql.Window.Lag(t.DecimalValue,      w => w.OrderBy(t.Id)),
					LeadNullable = Sql.Window.Lead(t.NullableIntValue, w => w.OrderBy(t.Id)),
					LeadMultiOrd = Sql.Window.Lead(t.IntValue,         w => w.OrderBy(t.CategoryId).ThenBy(t.Id)),
				};

			_ = query.ToList();
		}

		// A window function projected by one Select and then used inside another window's PARTITION BY. The inner
		// value is computed over the inner query's row set, so it has to reach the outer window as a column of a
		// subquery - inlined, it nests one window function inside another, which no provider accepts.
		[Test]
		public void WindowFunctionOverWindowFunctionColumn([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var numbered =
				from t in table
				select new
				{
					t.Id,
					RowNum    = Sql.Window.RowNumber(w => w.OrderBy(t.Id)),
					CatRowNum = Sql.Window.RowNumber(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
				};

			var query =
				from t in numbered
				select new
				{
					t.RowNum,
					t.CatRowNum,
					OverRowNum = Sql.Window.RowNumber(w => w.PartitionBy(t.RowNum).OrderBy(t.Id)),
					OverCatNum = Sql.Window.RowNumber(w => w.PartitionBy(t.CatRowNum).OrderBy(t.Id)),
				};

			var result = query.ToList();

			result.Count.ShouldBe(data.Length);

			// RowNum is unique per row, so partitioning by it leaves single-row partitions.
			result.Select(r => r.RowNum)
				.OrderBy(n => n)
				.ShouldBe(Enumerable.Range(1, data.Length).Select(n => (long)n));

			result.ShouldAllBe(r => r.OverRowNum == 1);

			// CatRowNum repeats across categories, so each of its partitions must still number 1..size exactly once.
			foreach (var partition in result.GroupBy(r => r.CatRowNum))
			{
				partition.Select(r => r.OverCatNum)
					.OrderBy(n => n)
					.ShouldBe(Enumerable.Range(1, partition.Count()).Select(n => (long)n));
			}
		}

		// Same shape, with the outer window supplied by DefineWindow/UseWindow rather than the fluent chain.
		[Test]
		public void WindowFunctionOverWindowFunctionColumnWithDefinedWindow([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var numbered =
				from t in table
				select new
				{
					t.Id,
					RowNum = Sql.Window.RowNumber(w => w.OrderBy(t.Id)),
				};

			var query =
				from t in numbered
				let wnd = Sql.Window.DefineWindow(w => w.PartitionBy(t.RowNum).OrderBy(t.Id))
				select new
				{
					t.RowNum,
					OverRowNum = Sql.Window.RowNumber(w => w.UseWindow(wnd)),
				};

			var result = query.ToList();

			result.Select(r => r.RowNum)
				.OrderBy(n => n)
				.ShouldBe(Enumerable.Range(1, data.Length).Select(n => (long)n));

			result.ShouldAllBe(r => r.OverRowNum == 1);
		}

		// A window value read through `join … into` is computed over the sequence that defined it, so it can be
		// filtered after the join instead of landing in the outer WHERE.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6182")]
		public void RowNumberFilteredAfterGroupJoinDefaultIfEmpty([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			// Id is unique, so neither left join multiplies the rows.
			var query =
				from t in table
				join o in table on t.CategoryId equals o.Id into oj
				from o in oj.DefaultIfEmpty()
				select new
				{
					t.Id,
					t.CategoryId,
					o.Name,
					Rank = Sql.Window.RowNumber(w => w.PartitionBy(t.CategoryId).OrderByDesc(t.Id)),
				};

			var result =
				from q in query
				join o in table on q.CategoryId equals o.Id into oj
				from o in oj.DefaultIfEmpty()
				where q.Rank <= 1
				select new
				{
					q.Id,
					q.CategoryId,
					q.Name,
				};

			var expected =
				from t in data
				group t by t.CategoryId into g
				select new
				{
					Id         = g.Max(t => t.Id),
					CategoryId = g.Key,
					data.Single(o => o.Id == g.Key).Name,
				};

			AreEqual(expected, result);
		}

		// The left join multiplies the ranked rows; every row must still carry its own rank, not a number computed
		// over the joined rows.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6182")]
		public void RowNumberProjectedAfterMultiplyingGroupJoin([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t.Id,
					t.CategoryId,
					Rank = Sql.Window.RowNumber(w => w.OrderBy(t.Id)),
				};

			var result =
				(
					from q in query
					join o in table on q.CategoryId equals o.CategoryId into oj
					from o in oj.DefaultIfEmpty()
					select new
					{
						q.Id,
						q.Rank,
						OtherId = o.Id,
					}
				)
				.ToList();

			var ranks = data
				.OrderBy(t => t.Id)
				.Select((t, i) => new { t.Id, t.CategoryId, Rank = i + 1L })
				.ToList();

			// Every row matches at least itself, so the left join never produces a null side here.
			var expected =
				(
					from r in ranks
					join o in data on r.CategoryId equals o.CategoryId
					select new
					{
						r.Id,
						r.Rank,
						OtherId = o.Id,
					}
				)
				.OrderBy(r => r.Id)
				.ThenBy(r => r.OtherId)
				.ToList();

			result
				.OrderBy(r => r.Id)
				.ThenBy(r => r.OtherId)
				.ToList()
				.ShouldBe(expected);
		}

		// The same filter directly after `join … into`, with no SelectMany between the join and the WHERE.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6182")]
		[ThrowsRequiresCorrelatedSubquery]
		public void RowNumberFilteredAfterGroupJoin([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t.Id,
					t.CategoryId,
					Rank = Sql.Window.RowNumber(w => w.PartitionBy(t.CategoryId).OrderByDesc(t.Id)),
				};

			var result =
				from q in query
				join o in table on q.CategoryId equals o.CategoryId into oj
				where q.Rank <= 1
				select new
				{
					q.Id,
					Cnt = oj.Count(),
				};

			var expected =
				from t in data
				group t by t.CategoryId into g
				select new
				{
					Id  = g.Max(t => t.Id),
					Cnt = g.Count(),
				};

			AreEqual(expected, result);
		}

		// The seed has five rows in category 1 and two rows in each of categories 2 and 3, so an ordering by the group's
		// row count ties categories 2 and 3.

		static void ShouldReadTableOnce<T>(IQueryable<T> query)
		{
			query
				.CountTables()
				.ShouldBe(1);
		}

		// One function per query: here a second read of the source table gives the right rows, so only the statement
		// tells the difference.
		[Test]
		public void DefinedWindowReadsGroupAggregatesOnce([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var orderBy =
				from t in table
				group t by t.CategoryId into g
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderByDesc(g.Count())
					.ThenByDesc(g.Key))
				select new
				{
					CategoryId = g.Key,
					Number     = Sql.Window.Rank(f => f.UseWindow(wnd)),
				};

			var thenBy =
				from t in table
				group t by t.CategoryId into g
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderBy(g.Count())
					.ThenByDesc(g.Sum(t => t.IntValue)))
				select new
				{
					CategoryId = g.Key,
					Number     = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
				};

			var partitionBy =
				from t in table
				group t by t.CategoryId into g
				let wnd = Sql.Window.DefineWindow(w => w
					.PartitionBy(g.Count())
					.OrderBy(g.Key))
				select new
				{
					CategoryId = g.Key,
					Number     = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
				};

			// The filter of the aggregate reads the group's key.
			var filtered =
				from t in table
				group t by t.CategoryId into g
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderBy(g.Count(t => t.IntValue > g.Key * 30))
					.ThenBy(g.Key))
				select new
				{
					CategoryId = g.Key,
					Number     = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
				};

			orderBy
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => r.Number)
				.ShouldBe([1L, 3L, 2L]);

			thenBy
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => r.Number)
				.ShouldBe([3L, 2L, 1L]);

			partitionBy
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => r.Number)
				.ShouldBe([1L, 1L, 2L]);

			filtered
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => r.Number)
				.ShouldBe([3L, 1L, 2L]);

			ShouldReadTableOnce(orderBy);
			ShouldReadTableOnce(thenBy);
			ShouldReadTableOnce(partitionBy);
			ShouldReadTableOnce(filtered);
		}

		// Two functions share the window. The aggregates in it are the group's own: they are not computed again over the
		// source table.
		[Test]
		public void DefinedWindowOverGroupAggregatesShared([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				group t by t.CategoryId into g
				let wnd = Sql.Window.DefineWindow(w => w.OrderBy(g.Count()))
				select new
				{
					CategoryId = g.Key,
					Rank       = Sql.Window.Rank(f => f.UseWindow(wnd)),
					DenseRank  = Sql.Window.DenseRank(f => f.UseWindow(wnd)),
				};

			var result = query
				.ToList()
				.OrderBy(r => r.CategoryId);

			result.ShouldBe(
			[
				new { CategoryId = 1, Rank = 3L, DenseRank = 2L },
				new { CategoryId = 2, Rank = 1L, DenseRank = 1L },
				new { CategoryId = 3, Rank = 1L, DenseRank = 1L },
			]);

			ShouldReadTableOnce(query);
		}

		[Test]
		public void DefinedWindowOverFilteredGroupAggregates([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				group t by t.CategoryId into g
				where g.Sum(t => t.IntValue) > 100
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderBy(g.Count())
					.ThenBy(g.Key))
				select new
				{
					CategoryId = g.Key,
					Count      = g.Count(),
					RowNumber  = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
					Rank       = Sql.Window.Rank(f => f.UseWindow(wnd)),
				};

			var result = query
				.ToList()
				.OrderBy(r => r.CategoryId);

			result.ShouldBe(
			[
				new { CategoryId = 1, Count = 5, RowNumber = 2L, Rank = 2L },
				new { CategoryId = 3, Count = 2, RowNumber = 1L, Rank = 1L },
			]);

			ShouldReadTableOnce(query);
		}

		// The window is defined inside the subquery that groups, and used outside it.
		[Test]
		public void DefinedWindowOverGroupAggregatesThroughSubquery([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var grouped =
				from t in table
				group t by t.CategoryId into g
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderBy(g.Count())
					.ThenBy(g.Key))
				select new
				{
					CategoryId = g.Key,
					wnd,
				};

			var query =
				from g in grouped.AsSubQuery()
				select new
				{
					g.CategoryId,
					RowNumber = Sql.Window.RowNumber(f => f.UseWindow(g.wnd)),
					Rank      = Sql.Window.Rank(f => f.UseWindow(g.wnd)),
				};

			var result = query
				.ToList()
				.OrderBy(r => r.CategoryId);

			result.ShouldBe(
			[
				new { CategoryId = 1, RowNumber = 3L, Rank = 3L },
				new { CategoryId = 2, RowNumber = 1L, Rank = 1L },
				new { CategoryId = 3, RowNumber = 2L, Rank = 2L },
			]);

			ShouldReadTableOnce(query);
		}

		// An aggregate the grouping's query cannot compute row by row is read from the group's rows in a subquery of its own:
		// one whose input reads another aggregate of the group, a source joined to the grouping, or the key of a grouping
		// that is joined itself. The row whose Id is a category's id supplies that category's threshold.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		// Informix does not accept a subquery as a key of a window.
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", TestProvName.AllInformix, ErrorMessage = "not supported with window aggregates")]
		public void DefinedWindowOverGroupAggregatesReadingOutsideTheGroup([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var nested =
				from t in table
				group t by t.CategoryId into g
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderBy(g.Count(t => t.IntValue > g.Average(x => x.IntValue)))
					.ThenBy(g.Key))
				select new
				{
					CategoryId = g.Key,
					Number     = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
				};

			var joined =
				from g in table.GroupBy(t => t.CategoryId)
				join c in table on g.Key equals c.Id
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderBy(g.Count(t => t.IntValue > c.IntValue))
					.ThenBy(g.Key))
				select new
				{
					CategoryId = g.Key,
					Number     = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
				};

			var joinedKey =
				from g in table.GroupBy(t => t.CategoryId)
				join c in table on g.Key equals c.Id
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderBy(g.Count(t => t.IntValue > g.Key * 30))
					.ThenBy(g.Key))
				select new
				{
					CategoryId = g.Key,
					Number     = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
				};

			var inline =
				from t in table
				group t by t.CategoryId into g
				select new
				{
					CategoryId = g.Key,
					Number     = Sql.Window.RowNumber(f => f
						.OrderBy(g.Count(t => t.IntValue > g.Average(x => x.IntValue)))
						.ThenBy(g.Key)),
				};

			// The aggregate's sequence reaches the grouping through a let, and its filter stays on the group's rows.
			var filtered =
				from g in table.GroupBy(t => t.CategoryId)
				join c in table on g.Key equals c.Id
				let small = g.Where(t => t.IntValue < 50)
				let wnd   = Sql.Window.DefineWindow(w => w
					.OrderBy(small.Count(t => t.IntValue > c.IntValue))
					.ThenBy(g.Key))
				select new
				{
					CategoryId = g.Key,
					Number     = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
				};

			var filteredInline =
				from g in table.GroupBy(t => t.CategoryId)
				join c in table on g.Key equals c.Id
				let small = g.Where(t => t.IntValue < 50)
				select new
				{
					CategoryId = g.Key,
					Number     = Sql.Window.RowNumber(f => f
						.OrderBy(small.Count(t => t.IntValue > c.IntValue))
						.ThenBy(g.Key)),
				};

			long[] Numbers(Func<IGrouping<int, WindowFunctionTestEntity>, int> key)
			{
				return data
					.GroupBy(t => t.CategoryId)
					.OrderBy(key)
					.ThenBy(g => g.Key)
					.Select((g, i) => new { g.Key, Number = i + 1L })
					.OrderBy(r => r.Key)
					.Select(r => r.Number)
					.ToArray();
			}

			nested
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => r.Number)
				.ShouldBe(Numbers(g => g.Count(t => t.IntValue > g.Average(x => x.IntValue))));

			joined
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => r.Number)
				.ShouldBe(Numbers(g => g.Count(t => t.IntValue > data.Single(c => c.Id == g.Key).IntValue)));

			joinedKey
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => r.Number)
				.ShouldBe(Numbers(g => g.Count(t => t.IntValue > g.Key * 30)));

			inline
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => r.Number)
				.ShouldBe(Numbers(g => g.Count(t => t.IntValue > g.Average(x => x.IntValue))));

			var smallCount = Numbers(g => g.Count(t => t.IntValue < 50 && t.IntValue > data.Single(c => c.Id == g.Key).IntValue));

			filtered
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => r.Number)
				.ShouldBe(smallCount);

			filteredInline
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => r.Number)
				.ShouldBe(smallCount);
		}

		// With the grouping on the optional side of an outer join, a row without a group orders by the joined count, NULL,
		// whichever form the window is written in.
		[Test]
		public void DefinedWindowOverOuterJoinedGroupOrdersAsTheInlineWindow([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var groups = table.GroupBy(t => t.CategoryId);

			var defined =
				from c in table
				from g in groups
					.Where(g => g.Key == c.Id)
					.DefaultIfEmpty()
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderBy(g.Count())
					.ThenBy(c.Id))
				select new
				{
					c.Id,
					Number = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
				};

			var inline =
				from c in table
				from g in groups
					.Where(g => g.Key == c.Id)
					.DefaultIfEmpty()
				select new
				{
					c.Id,
					Number = Sql.Window.RowNumber(f => f
						.OrderBy(g.Count())
						.ThenBy(c.Id)),
				};

			defined
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(inline
					.ToList()
					.OrderBy(r => r.Id));
		}

		// The value of a defined window over a grouping, read by an outer query: filtered there, and ordered by.
		[Test]
		public void DefinedWindowValueReadByOuterQuery([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var top =
				from r in
					from t in table
					group t by t.CategoryId into g
					let wnd = Sql.Window.DefineWindow(w => w
						.OrderByDesc(g.Count())
						.ThenBy(g.Key))
					select new
					{
						CategoryId = g.Key,
						Number     = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
					}
				where r.Number == 1
				select r.CategoryId;

			var ordered =
				from t in table
				group t by t.CategoryId into g
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderBy(g.Count())
					.ThenBy(g.Key))
				orderby Sql.Window.RowNumber(f => f.UseWindow(wnd))
				select g.Key;

			top
				.ToList()
				.ShouldBe([1]);

			ordered
				.ToList()
				.ShouldBe([2, 3, 1]);
		}

		// A window function the query orders by is computed over the rows being ordered, as a column, and the ordering
		// reads the column: YDB refuses a window in ORDER BY. The DISTINCT and TAKE forms check that the window sees the
		// rows the ordering reads, not the rows of the query below a DISTINCT or a TAKE.
		[Test]
		public void WindowFunctionOrdersAsAColumn([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var inline =
				from t in table
				orderby Sql.Window.RowNumber(f => f.OrderByDesc(t.IntValue))
				select t.Id;

			var defined =
				from t in table
				let wnd = Sql.Window.DefineWindow(w => w.OrderByDesc(t.IntValue))
				orderby Sql.Window.RowNumber(f => f.UseWindow(wnd))
				select t.Id;

			var groupInline =
				from t in table
				group t by t.CategoryId into g
				orderby Sql.Window.RowNumber(f => f
					.OrderBy(g.Count())
					.ThenBy(g.Key))
				select g.Key;

			var groupDefined =
				from t in table
				group t by t.CategoryId into g
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderBy(g.Count())
					.ThenBy(g.Key))
				orderby Sql.Window.RowNumber(f => f.UseWindow(wnd))
				select g.Key;

			var projected =
				from r in
					from t in table
					group t by t.CategoryId into g
					select new
					{
						g.Key,
						Number = Sql.Window.RowNumber(f => f
							.OrderBy(g.Count())
							.ThenBy(g.Key)),
					}
				orderby r.Number
				select r.Key;

			var columnThenWindow =
				from t in table
				orderby t.CategoryId, Sql.Window.RowNumber(f => f.OrderBy(t.IntValue)) descending
				select t.Id;

			var overDistinct =
				from c in table
					.Select(t => t.CategoryId)
					.Distinct()
				orderby Sql.Window.RowNumber(f => f.OrderByDesc(c))
				select c;

			var afterTake =
				from t in table
					.OrderBy(t => t.Id)
					.Take(4)
				orderby Sql.Window.Count(f => f.PartitionBy(t.CategoryId)), t.Id
				select t.Id;

			var beforeTake = inline.Take(3);

			var skipTake = inline
				.Skip(2)
				.Take(3);

			var windowThenWindow =
				from t in table
				orderby Sql.Window.DenseRank(f => f.OrderBy(t.CategoryId)), Sql.Window.RowNumber(f => f.OrderBy(t.IntValue)) descending
				select t.Id;

			inline
				.ToList()
				.ShouldBe([9, 8, 7, 6, 5, 4, 3, 2, 1]);

			defined
				.ToList()
				.ShouldBe([9, 8, 7, 6, 5, 4, 3, 2, 1]);

			groupInline
				.ToList()
				.ShouldBe([2, 3, 1]);

			groupDefined
				.ToList()
				.ShouldBe([2, 3, 1]);

			projected
				.ToList()
				.ShouldBe([2, 3, 1]);

			columnThenWindow
				.ToList()
				.ShouldBe([9, 8, 5, 2, 1, 4, 3, 7, 6]);

			overDistinct
				.ToList()
				.ShouldBe([3, 2, 1]);

			// Two rows of each category among the first four; over all rows category 2 has fewer and comes first.
			afterTake
				.ToList()
				.ShouldBe([1, 2, 3, 4]);

			beforeTake
				.ToList()
				.ShouldBe([9, 8, 7]);

			skipTake
				.ToList()
				.ShouldBe([7, 6, 5]);

			windowThenWindow
				.ToList()
				.ShouldBe([9, 8, 5, 2, 1, 4, 3, 7, 6]);
		}

#if NET5_0_OR_GREATER
		// DistinctBy keeps the first row of each category by the ordering and orders the survivors by it again: both
		// orderings read the window as a column.
		[Test]
		public void WindowFunctionOrderingSurvivesDistinctBy([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			table
				.OrderBy(t => Sql.Window.RowNumber(f => f.OrderByDesc(t.IntValue)))
				.DistinctBy(t => t.CategoryId)
				.Select(t => t.Id)
				.ToList()
				.ShouldBe([9, 7, 4]);
		}
#endif

		// A detail ordered by a window is ordered by the window computed over that parent's rows, not over the rows of
		// every parent the detail query reads (#6676). Category 3 tells them apart: its ids tie per category (6, 7) but
		// not over all rows, where odd ids outnumber even ones (7, 6). Without an APPLY join the detail is read whole and
		// ordered on the client, where the window cannot run, as a window projected from such a detail already cannot.
		[Test]
		[ThrowsForProvider(typeof(ServerSideOnlyException), TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllMariaDB, TestProvName.AllOracle11, TestProvName.AllDB2, TestProvName.AllInformix, ProviderName.PostgreSQL92, ProviderName.Firebird3, ProviderName.Ydb + LinqServiceSuffix, ErrorMessage = "is server-side API")]
		[ActiveIssue(6289, Configuration = TestProvName.AllYdb, SkipForLinqService = true, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "YdbDataReader was closed during transaction execution")]
		public void WindowFunctionOrdersDetailPerParent([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ordered =
				from c in table
					.Select(t => t.CategoryId)
					.Distinct()
				orderby c
				select new
				{
					CategoryId = c,
					Ids = table
						.Where(t => t.CategoryId == c)
						.OrderByDescending(t => Sql.Window.Count(w => w.PartitionBy(t.Id % 2)))
						.ThenBy(t => t.Id)
						.Select(t => t.Id)
						.ToList(),
				};

			var projected =
				from c in table
					.Select(t => t.CategoryId)
					.Distinct()
				orderby c
				select new
				{
					CategoryId = c,
					Ids = table
						.Where(t => t.CategoryId == c)
						.Select(t => new { t.Id, Count = Sql.Window.Count(w => w.PartitionBy(t.Id % 2)) })
						.OrderByDescending(r => r.Count)
						.ThenBy(r => r.Id)
						.Select(r => r.Id)
						.ToList(),
				};

			ordered
				.ToList()
				.Select(r => string.Join(",", r.Ids))
				.ShouldBe(["1,5,9,2,8", "3,4", "6,7"]);

			projected
				.ToList()
				.Select(r => string.Join(",", r.Ids))
				.ShouldBe(["1,5,9,2,8", "3,4", "6,7"]);
		}

		// Eager loading runs the detail in a query of its own, where the parent's group does not exist: there the
		// aggregate has to be computed over the source table, in a subquery correlated to the detail's row.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSQLite, TestProvName.AllMariaDB, TestProvName.AllOracle11, TestProvName.AllDB2, TestProvName.AllInformix, ProviderName.PostgreSQL92, ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		// SAP HANA does not accept the parent's column projected in the LATERAL detail.
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "correlated projection in LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "correlated projection in LATERAL")]
		[ActiveIssue(6562, Configuration = TestProvName.AllAccessLibRed, ErrorType = typeof(ArgumentException), ErrorMessage = "is not defined for type")]
		public void DefinedWindowInDetailReadsParentGroupAggregate([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				group t by t.CategoryId into g
				orderby g.Key
				select new
				{
					CategoryId = g.Key,
					Details    =
						(
							from d in table
							where d.CategoryId == g.Key
							let wnd = Sql.Window.DefineWindow(w => w
								.OrderBy((d.Id + g.Count()) % 3)
								.ThenBy(d.Id))
							orderby d.Id
							select new
							{
								d.Id,
								RowNumber = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
							}
						)
						.ToList(),
				};

			var expected =
				from d in data
				group d by d.CategoryId into g
				from d in g
					.OrderBy(d => (d.Id + g.Count()) % 3)
					.ThenBy(d => d.Id)
					.Select((d, i) => new { d.Id, RowNumber = i + 1L })
				orderby d.Id
				select d;

			var separate = query
				.ToList()
				.SelectMany(r => r.Details)
				.OrderBy(d => d.Id);

			var union = query
				.WithUnionLoadStrategy()
				.ToList()
				.SelectMany(r => r.Details)
				.OrderBy(d => d.Id);

			separate.ShouldBe(expected);
			union.ShouldBe(expected);
		}
	}
}
