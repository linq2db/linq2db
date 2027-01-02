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

using Tests.Model;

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

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void NestedSubqueryReadsEqualWindowCountsOfTwoSources([SupportsAnalyticFunctionsContext] string context)
		{
			using var db = GetDataContext(context);

			// COUNT(*) OVER () names no column of its source, so both counts are the same expression with different values.
			var children = db.Child
				.Select(c => new { c.ParentID, c.ChildID, Total = Sql.Window.Count(w => w) });

			var grandChildren = db.GrandChild
				.Select(gc => new { gc.ChildID, Total = Sql.Window.Count(w => w) });

			var query =
				from c in children
				join gc in grandChildren on c.ChildID equals gc.ChildID
				where c.ChildID == 11
				select db.Parent.Count(p => p.ParentID + c.Total <= gc.Total);

			var expected = Parent.Count(p => p.ParentID + Child.Count() <= GrandChild.Count());

			query
				.ToList()
				.ShouldBe([expected]);
		}

		// DuckDB runs this only after its rewrite (#6687), the other providers run it as built.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsRequiredOuterJoins(TestProvName.AllMariaDB, TestProvName.AllInformix, TestProvName.AllDB2, TestProvName.AllOracle11)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "non-field expression with LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "non-field expression with LATERAL")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void WindowInSubqueryReadsParentGroupCount([SupportsAnalyticFunctionsContext] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				group c by c.ParentID into g
				select new
				{
					g.Key,
					Number = (
						from d in db.Child
						where d.ParentID == g.Key
						orderby d.ChildID
						select Sql.Window.RowNumber(f => f
							.OrderBy(d.ChildID + g.Count())
							.ThenBy(d.ChildID))
					)
					.First(),
					Total = (
						from d in db.Child
						where d.ParentID == g.Key
						orderby d.ChildID
						select Sql.Window.Sum(d.ChildID * g.Count(), f => f.OrderBy(d.ChildID))
					)
					.First(),
				};

			var expected = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new
				{
					g.Key,
					Number = FirstChildRowNumber(g, c => c.ChildID + g.Count()),
					Total  = g.Min(c => c.ChildID) * g.Count(),
				})
				.OrderBy(r => r.Key);

			query
				.ToList()
				.OrderBy(r => r.Key)
				.ShouldBe(expected);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6687")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsRequiredOuterJoins(TestProvName.AllMariaDB, TestProvName.AllInformix, TestProvName.AllDB2, TestProvName.AllOracle11)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "correlated projection in LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "correlated projection in LATERAL")]
		public void WindowDefinitionInSubqueryReadsParentGroupCount([SupportsAnalyticFunctionsContext] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				group c by c.ParentID into g
				select new
				{
					g.Key,
					Number = (
						from d in db.Child
						where d.ParentID == g.Key
						let wnd = Sql.Window.DefineWindow(w => w
							.OrderBy(d.ChildID + g.Count())
							.ThenBy(d.ChildID))
						orderby d.ChildID
						select Sql.Window.RowNumber(w => w.UseWindow(wnd))
					)
					.First(),
					Shifted = (
						from d in db.Child
						where d.ParentID == g.Key
						let wnd = Sql.Window.DefineWindow(w => w
							.OrderBy(d.ChildID % g.Count())
							.ThenBy(d.ChildID))
						orderby d.ChildID
						select Sql.Window.RowNumber(w => w.UseWindow(wnd))
					)
					.First(),
				};

			var expected = Child
				.GroupBy(c => c.ParentID)
				.Select(g => new
				{
					g.Key,
					Number  = FirstChildRowNumber(g, c => c.ChildID + g.Count()),
					Shifted = FirstChildRowNumber(g, c => c.ChildID % g.Count()),
				})
				.OrderBy(r => r.Key);

			query
				.ToList()
				.OrderBy(r => r.Key)
				.ShouldBe(expected);
		}

		// The row number of the group's first child in the order of the key, then ChildID.
		static long FirstChildRowNumber(IEnumerable<Child> children, Func<Child, int> key)
		{
			var ordered = children
				.OrderBy(key)
				.ThenBy(c => c.ChildID)
				.ToList();

			return ordered.FindIndex(c => c.ChildID == ordered.Min(m => m.ChildID)) + 1;
		}
	}
}
