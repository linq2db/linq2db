using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.Translation;
using LinqToDB.Linq.Translation;
using LinqToDB.SqlQuery;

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

		// Window functions computed in a subquery that is joined on a correlated condition. The condition filters the
		// rows *after* the window is computed; moving it into the subquery that computes the window would narrow the
		// window to the single matching row (ROW_NUMBER/RANK always 1, LAG/LEAD always NULL, SUM over one row).

		sealed record JoinedWindowRow
		{
			public int  Id        { get; set; }
			public long RowNumber { get; set; }
			public long Rank      { get; set; }
			public long DenseRank { get; set; }
			public int  Sum       { get; set; }
			public int? Lag       { get; set; }
			public int? Lead      { get; set; }
		}

		static IQueryable<JoinedWindowRow> JoinedWindowQuery(IQueryable<WindowFunctionTestEntity> table)
		{
			return table.Select(t => new JoinedWindowRow
			{
				Id        = t.Id,
				RowNumber = Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)),
				Rank      = Sql.Window.Rank(w => w.OrderBy(t.CategoryId)),
				DenseRank = Sql.Window.DenseRank(w => w.OrderBy(t.CategoryId)),
				Sum       = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId)),
				Lag       = Sql.Window.Lag(t.NullableIntValue, w => w.OrderBy(t.Id)),
				Lead      = Sql.Window.Lead(t.NullableIntValue, w => w.OrderBy(t.Id)),
			});
		}

		static List<JoinedWindowRow> JoinedWindowExpected(WindowFunctionTestEntity[] data)
		{
			var byId = data
				.OrderBy(t => t.Id)
				.ToArray();

			return byId
				.Select((t, i) => new JoinedWindowRow
				{
					Id        = t.Id,
					RowNumber = data.Count(o => o.Id >= t.Id),
					Rank      = data.Count(o => o.CategoryId < t.CategoryId) + 1,
					DenseRank = data
						.Where(o => o.CategoryId < t.CategoryId)
						.Select(o => o.CategoryId)
						.Distinct()
						.Count() + 1,
					Sum       = data
						.Where(o => o.CategoryId == t.CategoryId)
						.Sum(o => o.IntValue),
					Lag       = i > 0               ? byId[i - 1].NullableIntValue : null,
					Lead      = i < byId.Length - 1 ? byId[i + 1].NullableIntValue : null,
				})
				.ToList();
		}

		static void ShouldMatchJoinedWindow(List<JoinedWindowRow> result, List<JoinedWindowRow> expected)
		{
			result
				.OrderBy(r => r.Id)
				.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void WindowSubqueryLeftJoinMethod([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = JoinedWindowQuery(table);

			var result =
				(
					from t in table
					from r in ranked.LeftJoin(r => r.Id == t.Id)
					select r
				)
				.ToList();

			ShouldMatchJoinedWindow(result, JoinedWindowExpected(data));
		}

		// The same subquery through an inner join.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void WindowSubqueryInnerJoinMethod([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = JoinedWindowQuery(table);

			var result =
				(
					from t in table
					from r in ranked.InnerJoin(r => r.Id == t.Id)
					select r
				)
				.ToList();

			ShouldMatchJoinedWindow(result, JoinedWindowExpected(data));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void WindowSubqueryGroupJoinDefaultIfEmpty([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = JoinedWindowQuery(table);

			var result =
				(
					from t in table
					join r in ranked on t.Id equals r.Id into g
					from r in g.DefaultIfEmpty()
					select r
				)
				.ToList();

			ShouldMatchJoinedWindow(result, JoinedWindowExpected(data));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void WindowSubqueryWhereDefaultIfEmpty([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = JoinedWindowQuery(table);

			var result =
				(
					from t in table
					from r in ranked
						.Where(r => r.Id == t.Id)
						.DefaultIfEmpty()
					select r
				)
				.ToList();

			ShouldMatchJoinedWindow(result, JoinedWindowExpected(data));
		}

		// The same subquery read through a correlated subquery in the projection.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void WindowSubqueryCorrelatedInSelect([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = JoinedWindowQuery(table);

			var result =
				(
					from t in table
					select ranked
						.Where(r => r.Id == t.Id)
						.First()
				)
				.ToList();

			ShouldMatchJoinedWindow(result, JoinedWindowExpected(data));
		}

		// The same left join over the Sql.Ext analytic functions.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		public void LegacyWindowSubqueryLeftJoinMethod([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = table.Select(t => new
			{
				t.Id,
				RowNumber = Sql.Ext
					.RowNumber()
					.Over()
					.OrderByDesc(t.Id)
					.ToValue(),
				Sum       = Sql.Ext
					.Sum(t.IntValue)
					.Over()
					.PartitionBy(t.CategoryId)
					.ToValue(),
			});

			var result =
				(
					from t in table
					from r in ranked.LeftJoin(r => r.Id == t.Id)
					select r
				)
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			var expected = JoinedWindowExpected(data)
				.Select(r => new { r.Id, r.RowNumber, r.Sum })
				.ToList();

			result.ShouldBe(expected);
		}

		// A window defined once and reused through UseWindow, read through a left join.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		public void DefinedWindowSubqueryLeftJoinMethod([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked =
				from t in table
				let wnd = Sql.Window.DefineWindow(w => w
					.PartitionBy(t.CategoryId)
					.OrderBy(t.Id))
				select new
				{
					t.Id,
					RowNumber = Sql.Window.RowNumber(w => w.UseWindow(wnd)),
					Rank      = Sql.Window.Rank(w => w.UseWindow(wnd)),
				};

			var result =
				(
					from t in table
					from r in ranked.LeftJoin(r => r.Id == t.Id)
					select new { t.Id, r.RowNumber, r.Rank }
				)
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			var expected = data
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					t.Id,
					Number = (long)data.Count(o => o.CategoryId == t.CategoryId && o.Id <= t.Id),
				})
				.Select(r => new
				{
					r.Id,
					RowNumber = r.Number,
					Rank      = r.Number,
				})
				.ToList();

			result.ShouldBe(expected);
		}

		// Outer rows without a match read NULL for every window column.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "each equality predicate argument must depend on exactly one JOIN input")]
		public void WindowSubqueryLeftJoinMethodNonMatching([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = JoinedWindowQuery(table);

			var result =
				(
					from t in table
					from r in ranked.LeftJoin(r => r.Id == t.Id && t.Id % 2 == 0)
					select new
					{
						t.Id,
						RowNumber = (long?)r.RowNumber,
						Sum       = (int?)r.Sum,
						r.Lag,
					}
				)
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			var expected = JoinedWindowExpected(data)
				.Select(r => new
				{
					r.Id,
					RowNumber = r.Id % 2 == 0 ? r.RowNumber : (long?)null,
					Sum       = r.Id % 2 == 0 ? r.Sum       : (int?)null,
					Lag       = r.Id % 2 == 0 ? r.Lag       : null,
				})
				.ToList();

			result.ShouldBe(expected);
		}

		// UPDATE … FROM a left-joined window projection writes the values computed over the whole table.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllClickHouse, ErrorMessage = ErrorHelper.ClickHouse.Error_CorrelatedUpdate)]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[ActiveIssue(Configuration = TestProvName.AllAccessLibRed, ErrorTypeName = "System.InvalidOperationException",
			ErrorMessage = "Column 'r.RowNumber' was not found",
			Details = "no-issue: LibRed does not resolve a column of the derived table joined to UPDATE in its SET clause - UPDATE [t_1] LEFT JOIN (SELECT ...) [r] ON ... SET ... = [r].[RowNumber] fails with \"Column 'r.RowNumber' was not found\". LibRed.Ado 11.0.0-beta.1; re-check when a newer LibRed ships.")]
		public void WindowSubqueryLeftJoinMethodUpdate([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = JoinedWindowQuery(table);

			(
				from t in table
				from r in ranked.LeftJoin(r => r.Id == t.Id)
				select new { t, r }
			)
			.Update(x => x.t, x => new WindowFunctionTestEntity { NullableLongValue = x.r.RowNumber, NullableIntValue = x.r.Sum });

			var result = table
				.Select(t => new { t.Id, t.NullableLongValue, t.NullableIntValue })
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			var expected = JoinedWindowExpected(data)
				.Select(r => new
				{
					r.Id,
					NullableLongValue = (long?)r.RowNumber,
					NullableIntValue  = (int?)r.Sum,
				})
				.ToList();

			result.ShouldBe(expected);
		}

		// SelectMany without a result selector returns the collection's own projection. The outer filter keeps the test
		// discriminating: a window computed over the join result would number the matched rows only.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void WindowSubquerySelectManyWithoutResultSelector([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = JoinedWindowQuery(table);

			// Method syntax on purpose: query syntax always passes a result selector.
			var result = table
				.Where(t => t.Id % 2 == 0)
				.SelectMany(t => ranked.Where(r => r.Id == t.Id))
				.ToList();

			var expected = JoinedWindowExpected(data)
				.Where(r => r.Id % 2 == 0)
				.ToList();

			ShouldMatchJoinedWindow(result, expected);
		}

		// Window values nested in inner objects, read member by member and as a whole object, through a left join and
		// through SelectMany without a result selector.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void WindowSubqueryNestedProjection([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = table.Select(t => new
			{
				t.Id,
				Ranking = new
				{
					RowNumber  = Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)),
					Neighbours = new
					{
						Lag  = Sql.Window.Lag(t.NullableIntValue, w => w.OrderBy(t.Id)),
						Lead = Sql.Window.Lead(t.NullableIntValue, w => w.OrderBy(t.Id)),
					},
				},
			});

			var leftJoined =
				from t in table.Where(t => t.Id % 2 == 0)
				from r in ranked.LeftJoin(r => r.Id == t.Id)
				select new
				{
					t.Id,
					r.Ranking.RowNumber,
					r.Ranking.Neighbours,
				};

			var leftJoinedResult = leftJoined
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			// Method syntax on purpose: query syntax always passes a result selector.
			var selectManyResult = table
				.Where(t => t.Id % 2 == 0)
				.SelectMany(t => ranked.Where(r => r.Id == t.Id))
				.ToList()
				.Select(r => new { r.Id, r.Ranking.RowNumber, r.Ranking.Neighbours })
				.OrderBy(r => r.Id)
				.ToList();

			var expected = JoinedWindowExpected(data)
				.Where(r => r.Id % 2 == 0)
				.Select(r => new
				{
					r.Id,
					r.RowNumber,
					Neighbours = new { r.Lag, r.Lead },
				})
				.ToList();

			leftJoinedResult.ShouldBe(expected);
			selectManyResult.ShouldBe(expected);
		}

		sealed record JoinedWindowRecord(int Id, long RowNumber, int Sum, int? Lag);

		// Window values passed to a positional record constructor, through a left join and through SelectMany without a
		// result selector.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void WindowSubqueryPositionalRecord([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = table.Select(t => new JoinedWindowRecord(
				t.Id,
				Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)),
				Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId)),
				Sql.Window.Lag(t.NullableIntValue, w => w.OrderBy(t.Id))));

			var leftJoined =
				from t in table.Where(t => t.Id % 2 == 0)
				from r in ranked.LeftJoin(r => r.Id == t.Id)
				select r;

			// Method syntax on purpose: query syntax always passes a result selector.
			var selectMany = table
				.Where(t => t.Id % 2 == 0)
				.SelectMany(t => ranked.Where(r => r.Id == t.Id));

			var expected = JoinedWindowExpected(data)
				.Where(r => r.Id % 2 == 0)
				.Select(r => new JoinedWindowRecord(r.Id, r.RowNumber, r.Sum, r.Lag))
				.ToList();

			leftJoined
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expected);

			selectMany
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expected);
		}

		// The window member re-projected by a Select placed after the correlated filter.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void WindowSubqueryReprojectedAfterFilter([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = JoinedWindowQuery(table);

			var query =
				from t in table.Where(t => t.Id % 2 == 0)
				from r in ranked
					.Where(r => r.Id == t.Id)
					.Select(r => new { r.Id, r.RowNumber, r.Lag })
					.DefaultIfEmpty()
				select new
				{
					t.Id,
					RowNumber = (long?)r.RowNumber,
					r.Lag,
				};

			var result = query
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			var expected = JoinedWindowExpected(data)
				.Where(r => r.Id % 2 == 0)
				.Select(r => new
				{
					r.Id,
					RowNumber = (long?)r.RowNumber,
					r.Lag,
				})
				.ToList();

			result.ShouldBe(expected);
		}

		// A filter applied before the window stays below it, while the join condition applied after the window does
		// not narrow it: the window numbers the filtered rows only.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		public void WindowSubqueryFilteredBeforeWindowLeftJoin([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = table
				.Where(t => t.CategoryId == 1)
				.Select(t => new
				{
					t.Id,
					RowNumber = Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)),
				});

			var query =
				from t in table
				from r in ranked.LeftJoin(r => r.Id == t.Id)
				select new
				{
					t.Id,
					RowNumber = (long?)r.RowNumber,
				};

			var result = query
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			var filtered = data
				.Where(t => t.CategoryId == 1)
				.ToList();

			var expected = data
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					t.Id,
					RowNumber = t.CategoryId == 1 ? filtered.Count(o => o.Id >= t.Id) : (long?)null,
				})
				.ToList();

			result.ShouldBe(expected);
		}

		sealed record WrappedWindowRow
		{
			public int   Id                { get; set; }
			public int   RowNumber         { get; set; }
			public long? NullableRowNumber { get; set; }
			public long  Shifted           { get; set; }
			public bool  IsHighestId       { get; set; }
			public int   LegacyRowNumber   { get; set; }
		}

		// Window calls wrapped in a conversion, arithmetic or a comparison, through a left join and through SelectMany
		// without a result selector. The member types add the conversions: an explicit one to int and an implicit one
		// to long?.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		public void WindowSubqueryWrappedWindowCall([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = table.Select(t => new WrappedWindowRow
			{
				Id                = t.Id,
				RowNumber         = (int)Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)),
				NullableRowNumber = Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)),
				Shifted           = Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)) + 100,
				IsHighestId       = Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)) == 1,
				LegacyRowNumber   = (int)Sql.Ext
					.RowNumber()
					.Over()
					.OrderByDesc(t.Id)
					.ToValue(),
			});

			var leftJoined =
				from t in table.Where(t => t.Id % 2 == 0)
				from r in ranked.LeftJoin(r => r.Id == t.Id)
				select r;

			// Method syntax on purpose: query syntax always passes a result selector.
			var selectMany = table
				.Where(t => t.Id % 2 == 0)
				.SelectMany(t => ranked.Where(r => r.Id == t.Id));

			var expected = data
				.Where(t => t.Id % 2 == 0)
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					t.Id,
					RowNumber = data.Count(o => o.Id >= t.Id),
				})
				.Select(r => new WrappedWindowRow
				{
					Id                = r.Id,
					RowNumber         = r.RowNumber,
					NullableRowNumber = r.RowNumber,
					Shifted           = r.RowNumber + 100,
					IsHighestId       = r.RowNumber == 1,
					LegacyRowNumber   = r.RowNumber,
				})
				.ToList();

			leftJoined
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expected);

			selectMany
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expected);
		}

		static string FormatRowNumber(long rowNumber)
		{
			return "#" + rowNumber.ToString(CultureInfo.InvariantCulture);
		}

		// Window calls inside a client method, inside a ToString() and inside a condition, through a left join, through
		// SelectMany without a result selector and through a filter with no join. Only the window call runs in SQL; the
		// client method and the ToString() around it run on the client.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		public void WindowSubqueryClientWrappedWindowCall([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = table.Select(t => new
			{
				t.Id,
				Text        = FormatRowNumber(Sql.Window.RowNumber(w => w.OrderByDesc(t.Id))),
				IsHighestId = (Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)) == 1)
					.ToString(),
				Position    = Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)) == 1 ? "top" : "other",
			});

			var leftJoined =
				from t in table.Where(t => t.Id % 2 == 0)
				from r in ranked.LeftJoin(r => r.Id == t.Id)
				select r;

			// Method syntax on purpose: query syntax always passes a result selector.
			var selectMany = table
				.Where(t => t.Id % 2 == 0)
				.SelectMany(t => ranked.Where(r => r.Id == t.Id));

			var filtered = ranked
				.Where(r => r.Id % 2 == 0)
				.Select(r => new
				{
					r.Id,
					r.Text,
					r.IsHighestId,
					r.Position,
				});

			var expected = data
				.Where(t => t.Id % 2 == 0)
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					t.Id,
					RowNumber = data.Count(o => o.Id >= t.Id),
				})
				.Select(r => new
				{
					r.Id,
					Text        = FormatRowNumber(r.RowNumber),
					IsHighestId = (r.RowNumber == 1)
						.ToString(),
					Position    = r.RowNumber == 1 ? "top" : "other",
				})
				.ToList();

			leftJoined
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expected);

			selectMany
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expected);

			filtered
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expected);
		}

		// Window calls inside values that are not scalars - a conditional object, a tuple and an array - through a left
		// join and through SelectMany without a result selector.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		public void WindowSubqueryWindowCallInObjectValue([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = table.Select(t => new
			{
				t.Id,
				Ranking = t.Id > 0
					? new { RowNumber = Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)) }
					: null,
				Pair    = Tuple.Create(t.Id, Sql.Window.RowNumber(w => w.OrderByDesc(t.Id))),
				Numbers = new[] { Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)) },
			});

			var leftJoined =
				from t in table.Where(t => t.Id % 2 == 0)
				from r in ranked.LeftJoin(r => r.Id == t.Id)
				select r;

			// Method syntax on purpose: query syntax always passes a result selector.
			var selectMany = table
				.Where(t => t.Id % 2 == 0)
				.SelectMany(t => ranked.Where(r => r.Id == t.Id));

			var expected = data
				.Where(t => t.Id % 2 == 0)
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					t.Id,
					Ranking = (long)data.Count(o => o.Id >= t.Id),
					Pair    = (long)data.Count(o => o.Id >= t.Id),
					Numbers = (long)data.Count(o => o.Id >= t.Id),
				})
				.ToList();

			leftJoined
				.ToList()
				.Select(r => new
				{
					r.Id,
					Ranking = r.Ranking!.RowNumber,
					Pair    = r.Pair.Item2,
					Numbers = r.Numbers.Single(),
				})
				.OrderBy(r => r.Id)
				.ShouldBe(expected);

			selectMany
				.ToList()
				.Select(r => new
				{
					r.Id,
					Ranking = r.Ranking!.RowNumber,
					Pair    = r.Pair.Item2,
					Numbers = r.Numbers.Single(),
				})
				.OrderBy(r => r.Id)
				.ShouldBe(expected);
		}

		// A collection of single window values: the correlated filter does not narrow the window.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		public void WindowSubquerySingleValueDefaultIfEmpty([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = table.Select(t => new
			{
				t.Id,
				RowNumber = Sql.Window.RowNumber(w => w.OrderByDesc(t.Id)),
			});

			var query =
				from t in table.Where(t => t.Id % 2 == 0)
				from n in ranked
					.Where(r => r.Id == t.Id)
					.Select(r => r.RowNumber)
					.DefaultIfEmpty()
				select new
				{
					t.Id,
					RowNumber = n,
				};

			var expected = data
				.Where(t => t.Id % 2 == 0)
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					t.Id,
					RowNumber = (long)data.Count(o => o.Id >= t.Id),
				})
				.ToList();

			query
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expected);
		}

		static long RowNumberByIdDesc(int id) => throw new InvalidOperationException("The call is translated by " + nameof(RowNumberByIdDescTranslator));

		sealed class RowNumberByIdDescTranslator : MemberTranslatorBase
		{
			public static readonly RowNumberByIdDescTranslator Instance = new();

			RowNumberByIdDescTranslator()
			{
				Registration.RegisterMethod(() => RowNumberByIdDesc(0), TranslateRowNumberByIdDesc);
			}

			static Expression? TranslateRowNumberByIdDesc(ITranslationContext translationContext, MethodCallExpression methodCall, TranslationFlags translationFlags)
			{
				if (!translationContext.TranslateToSqlExpression(methodCall.Arguments[0], out var id, out var error))
					return error;

				var factory   = translationContext.ExpressionFactory;
				var rowNumber = factory.Function(
					factory.GetDbDataType(typeof(long)),
					"ROW_NUMBER",
					[],
					[],
					canBeNull: false,
					orderBy: [new SqlWindowOrderItem(id, isDescending: true, Sql.NullsPosition.None)]);

				return translationContext.CreatePlaceholder(translationContext.CurrentSelectQuery, rowNumber, methodCall);
			}
		}

		// A window function only a member translator knows: no mapping attribute and no Sql.Window builder marks the call,
		// so nothing but its translated SQL tells that it is computed over the rows of the subquery.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		public void WindowSubqueryMemberTranslatorWindowCall([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context, o => o.UseMemberTranslator(RowNumberByIdDescTranslator.Instance));
			using var table = db.CreateLocalTable(data);

			var ranked = table.Select(t => new
			{
				t.Id,
				RowNumber = RowNumberByIdDesc(t.Id),
			});

			var leftJoined =
				from t in table.Where(t => t.Id % 2 == 0)
				from r in ranked.LeftJoin(r => r.Id == t.Id)
				select r;

			// Method syntax on purpose: query syntax always passes a result selector.
			var selectMany = table
				.Where(t => t.Id % 2 == 0)
				.SelectMany(t => ranked.Where(r => r.Id == t.Id));

			var expected = data
				.Where(t => t.Id % 2 == 0)
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					t.Id,
					RowNumber = (long)data.Count(o => o.Id >= t.Id),
				})
				.ToList();

			leftJoined
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expected);

			selectMany
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expected);
		}

		sealed record CategoryCount(int CategoryId, int Count);

		static CategoryCount[] CountByCategory(WindowFunctionTestEntity[] data)
		{
			return data
				.GroupBy(t => t.CategoryId)
				.Select(g => new CategoryCount(g.Key, g.Count()))
				.OrderBy(c => c.CategoryId)
				.ToArray();
		}

		// A ranking window over an aggregate of a grouped collection: the join condition does not narrow the window.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		public void WindowSubqueryRankOverAggregate([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var ranked = table
				.GroupBy(t => t.CategoryId)
				.Select(g => new
				{
					CategoryId = g.Key,
					Count      = g.Count(),
					Rank       = Sql.Window.Rank(w => w
						.OrderByDesc(g.Count())
						.ThenBy(g.Key)),
				});

			var leftJoined =
				from t in table.Where(t => t.Id % 2 == 0)
				from r in ranked.LeftJoin(r => r.CategoryId == t.CategoryId)
				select new
				{
					t.Id,
					r.CategoryId,
					r.Count,
					r.Rank,
				};

			// Method syntax on purpose: query syntax always passes a result selector.
			var selectMany = table
				.Where(t => t.Id % 2 == 0)
				.SelectMany(t => ranked.Where(r => r.CategoryId == t.CategoryId));

			var counts = CountByCategory(data);

			var stats = counts
				.Select(c => new
				{
					c.CategoryId,
					c.Count,
					Rank = 1L + counts.Count(o => o.Count > c.Count || (o.Count == c.Count && o.CategoryId < c.CategoryId)),
				})
				.ToList();

			var expectedJoined = data
				.Where(t => t.Id % 2 == 0)
				.OrderBy(t => t.Id)
				.Select(t => stats.Single(s => s.CategoryId == t.CategoryId))
				.ToList();

			var expectedJoinedWithId = data
				.Where(t => t.Id % 2 == 0)
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					t.Id,
					t.CategoryId,
					stats.Single(s => s.CategoryId == t.CategoryId).Count,
					stats.Single(s => s.CategoryId == t.CategoryId).Rank,
				})
				.ToList();

			leftJoined
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expectedJoinedWithId);

			selectMany
				.ToList()
				.OrderBy(r => r.CategoryId)
				.ShouldBe(expectedJoined.OrderBy(r => r.CategoryId));
		}

		// A running aggregate window over an aggregate of a grouped collection: the join condition does not narrow the window.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6507")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void WindowSubqueryRunningSumOverAggregate([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var running = table
				.GroupBy(t => t.CategoryId)
				.Select(g => new
				{
					CategoryId = g.Key,
					Count      = g.Count(),
					Running    = Sql.Window.Sum(g.Count(), w => w.OrderBy(g.Key)),
				});

			var leftJoined =
				from t in table.Where(t => t.Id % 2 == 0)
				from r in running.LeftJoin(r => r.CategoryId == t.CategoryId)
				select new
				{
					t.Id,
					r.CategoryId,
					r.Count,
					r.Running,
				};

			// Method syntax on purpose: query syntax always passes a result selector.
			var selectMany = table
				.Where(t => t.Id % 2 == 0)
				.SelectMany(t => running.Where(r => r.CategoryId == t.CategoryId));

			var counts = CountByCategory(data);

			var stats = counts
				.Select(c => new
				{
					c.CategoryId,
					c.Count,
					Running = counts
						.Where(o => o.CategoryId <= c.CategoryId)
						.Sum(o => o.Count),
				})
				.ToList();

			var expectedJoined = data
				.Where(t => t.Id % 2 == 0)
				.OrderBy(t => t.Id)
				.Select(t => stats.Single(s => s.CategoryId == t.CategoryId))
				.ToList();

			var expectedJoinedWithId = data
				.Where(t => t.Id % 2 == 0)
				.OrderBy(t => t.Id)
				.Select(t => new
				{
					t.Id,
					t.CategoryId,
					stats.Single(s => s.CategoryId == t.CategoryId).Count,
					stats.Single(s => s.CategoryId == t.CategoryId).Running,
				})
				.ToList();

			leftJoined
				.ToList()
				.OrderBy(r => r.Id)
				.ShouldBe(expectedJoinedWithId);

			selectMany
				.ToList()
				.OrderBy(r => r.CategoryId)
				.ShouldBe(expectedJoined.OrderBy(r => r.CategoryId));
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
					Count      = g.Count(t => t.IntValue > g.Average(x => x.IntValue)),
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
					Count      = g.Count(t => t.IntValue > c.IntValue),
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
					Count      = g.Count(t => t.IntValue > g.Key * 30),
					Number     = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
				};

			var inline =
				from t in table
				group t by t.CategoryId into g
				select new
				{
					CategoryId = g.Key,
					Count      = g.Count(t => t.IntValue > g.Average(x => x.IntValue)),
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
					Count      = small.Count(t => t.IntValue > c.IntValue),
					Number     = Sql.Window.RowNumber(f => f.UseWindow(wnd)),
				};

			var filteredInline =
				from g in table.GroupBy(t => t.CategoryId)
				join c in table on g.Key equals c.Id
				let small = g.Where(t => t.IntValue < 50)
				select new
				{
					CategoryId = g.Key,
					Count      = small.Count(t => t.IntValue > c.IntValue),
					Number     = Sql.Window.RowNumber(f => f
						.OrderBy(small.Count(t => t.IntValue > c.IntValue))
						.ThenBy(g.Key)),
				};

			// `g` is the parameter of one selector, so the key and the nested aggregate read the same node.
			var ownKey = table
				.GroupBy(t => t.CategoryId)
				.Select(g => new
				{
					CategoryId = g.Key,
					Count      = g.Count(t => t.IntValue > g.Average(x => x.IntValue) && t.IntValue > g.Key * 35),
					Number     = Sql.Window.RowNumber(f => f
						.OrderBy(g.Count(t => t.IntValue > g.Average(x => x.IntValue) && t.IntValue > g.Key * 35))
						.ThenBy(g.Key)),
				});

			// The count is compared too: the number alone does not tell it from a count of all rows, which orders the same.
			(int CategoryId, int Count, long Number)[] Expected(Func<IGrouping<int, WindowFunctionTestEntity>, int> count)
			{
				return data
					.GroupBy(t => t.CategoryId)
					.OrderBy(count)
					.ThenBy(g => g.Key)
					.Select((g, i) => (CategoryId: g.Key, Count: count(g), Number: i + 1L))
					.OrderBy(r => r.CategoryId)
					.ToArray();
			}

			nested
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => (r.CategoryId, r.Count, r.Number))
				.ShouldBe(Expected(g => g.Count(t => t.IntValue > g.Average(x => x.IntValue))));

			joined
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => (r.CategoryId, r.Count, r.Number))
				.ShouldBe(Expected(g => g.Count(t => t.IntValue > data.Single(c => c.Id == g.Key).IntValue)));

			joinedKey
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => (r.CategoryId, r.Count, r.Number))
				.ShouldBe(Expected(g => g.Count(t => t.IntValue > g.Key * 30)));

			inline
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => (r.CategoryId, r.Count, r.Number))
				.ShouldBe(Expected(g => g.Count(t => t.IntValue > g.Average(x => x.IntValue))));

			ownKey
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => (r.CategoryId, r.Count, r.Number))
				.ShouldBe(Expected(g => g.Count(t => t.IntValue > g.Average(x => x.IntValue) && t.IntValue > g.Key * 35)));

			var expectedSmall = Expected(g => g.Count(t => t.IntValue < 50 && t.IntValue > data.Single(c => c.Id == g.Key).IntValue));

			filtered
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => (r.CategoryId, r.Count, r.Number))
				.ShouldBe(expectedSmall);

			filteredInline
				.ToList()
				.OrderBy(r => r.CategoryId)
				.Select(r => (r.CategoryId, r.Count, r.Number))
				.ShouldBe(expectedSmall);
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

		// DISTINCT ON picks the row of each category by the ordering before it, which ThenOrBy must leave there.
		[Test]
		public void WindowFunctionThenOrdersTheRowsDistinctByPicked([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			table
				.OrderBy(t => t.CategoryId)
				.ThenByDescending(t => t.Id)
				.DistinctBy(t => t.CategoryId)
				.ThenOrBy(t => Sql.Window.RowNumber(f => f.OrderBy(t.Id)))
				.Select(t => t.Id)
				.ToList()
				.ShouldBe([9, 4, 7]);
		}
#endif

		// ThenOrBy adds its key to a query whose ordering has already picked the rows. The rows stay the picked ones, and a
		// window in the key is computed over them, as it is after OrderBy.
		[Test]
		public void WindowFunctionThenOrdersThePickedRows([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var afterTake = table
				.OrderByDescending(t => t.Id)
				.Take(3)
				.ThenOrBy(t => Sql.Window.RowNumber(f => f.OrderBy(t.Id)))
				.Select(t => t.Id);

			var afterSkipTake = table
				.OrderByDescending(t => t.Id)
				.Skip(1)
				.Take(3)
				.ThenOrByDescending(t => Sql.Window.RowNumber(f => f.OrderBy(t.Id)))
				.Select(t => t.Id);

			// The rows are 3, 4 of category 2 and 6, 7 of category 3. Only 3 and 7 share a remainder there, while over all
			// rows 4 shares one with 8 and 6 with 2.
			var overThePickedRows = table
				.OrderBy(t => t.CategoryId)
				.Skip(5)
				.Take(4)
				.ThenOrBy(t => Sql.Window.Count(f => f.PartitionBy(t.Id % 4)))
				.ThenBy(t => t.Id)
				.Select(t => t.Id);

			afterTake
				.ToList()
				.ShouldBe([9, 8, 7]);

			afterSkipTake
				.ToList()
				.ShouldBe([8, 7, 6]);

			overThePickedRows
				.ToList()
				.ShouldBe([4, 3, 6, 7]);
		}

		// With EnableConstantExpressionInOrderBy a constant names a selected column by its position. It keeps doing so next to
		// a window, whose ordering moves to the query that selects the columns. YDB does not order by a position.
		[Test]
		public void WindowFunctionOrdersNextToAnOrdinal([SupportsAnalyticFunctionsContext(TestProvName.AllYdb)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context, o => o.UseEnableConstantExpressionInOrderBy(true));
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby 1, Sql.Window.RowNumber(f => f.OrderBy(t.Id)) descending
				select new
				{
					t.CategoryId,
					t.Id,
				};

			query
				.ToList()
				.Select(r => r.Id)
				.ShouldBe([9, 8, 5, 2, 1, 4, 3, 7, 6]);
		}

		// The position orders the rows Take picks, so the ordering stays in the query that picks them, with the window in it.
		// Informix refuses a window there.
		[Test]
		[ThrowsForProvider("IBM.Data.Db2.DB2Exception", ProviderName.InformixDB2, ErrorMessage = "ORDER BY column or expression must be in SELECT list in this context")]
		public void WindowFunctionThenOrdersTheRowsAnOrdinalPicked([SupportsAnalyticFunctionsContext(TestProvName.AllYdb)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context, o => o.UseEnableConstantExpressionInOrderBy(true));
			using var table = db.CreateLocalTable(data);

			var limited = table
				.OrderBy(t => 1)
				.ThenByDescending(t => t.Id)
				.Take(3)
				.ThenOrBy(t => Sql.Window.RowNumber(f => f.OrderBy(t.Id)))
				.Select(t => new
				{
					t.CategoryId,
					t.Id,
				});

			limited
				.ToList()
				.Select(r => r.Id)
				.ShouldBe([9, 8, 5]);
		}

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
