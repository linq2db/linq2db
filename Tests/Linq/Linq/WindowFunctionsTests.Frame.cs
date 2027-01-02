using System;
using System.Collections.Generic;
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
		public void FrameRows([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				let wndRowsCurrentAndUnbounded = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.CurrentRow.And.Unbounded)
				let wndRowsCurrentAndCurrent = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.CurrentRow.And.CurrentRow)
				let wndRowsValueAndValue = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.ValuePreceding(1).And.ValueFollowing(2))
				select new
				{
					Id = t.Id,

					RowsCurrentAndUnbounded = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.CurrentRow.And.Unbounded),
					RowsCurrentAndCurrent   = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.CurrentRow.And.CurrentRow),
					RowsValueAndValue       = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.ValuePreceding(1).And.ValueFollowing(2)),

					RowsCurrentAndUnboundedDefine = Sql.Window.Sum(t.IntValue, w => w.UseWindow(wndRowsCurrentAndUnbounded)),
					RowsCurrentAndCurrentDefine   = Sql.Window.Sum(t.IntValue, w => w.UseWindow(wndRowsCurrentAndCurrent)),
					RowsValueAndValueDefine       = Sql.Window.Sum(t.IntValue, w => w.UseWindow(wndRowsValueAndValue)),
				};

			var sql = query.ToSqlQuery().Sql;
			sql.ShouldContain("OVER");
			sql.ShouldContain("ROWS");

			foreach (var row in query.ToList())
			{
				var currentAndUnbounded = ExpectedFrameSum(data, row.Id, range: false, "CR", 0, "UF", 0);
				var currentAndCurrent   = ExpectedFrameSum(data, row.Id, range: false, "CR", 0, "CR", 0);
				var valueAndValue       = ExpectedFrameSum(data, row.Id, range: false, "P",  1, "F",  2);

				row.RowsCurrentAndUnbounded.ShouldBe(currentAndUnbounded);
				row.RowsCurrentAndCurrent.ShouldBe(currentAndCurrent);
				row.RowsValueAndValue.ShouldBe(valueAndValue);

				row.RowsCurrentAndUnboundedDefine.ShouldBe(currentAndUnbounded);
				row.RowsCurrentAndCurrentDefine.ShouldBe(currentAndCurrent);
				row.RowsValueAndValueDefine.ShouldBe(valueAndValue);
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllPostgreSQL10Minus, TestProvName.AllClickHouse, TestProvName.AllSqlServer2012Plus, TestProvName.AllMySql80, TestProvName.AllMariaDB, ProviderName.Firebird3, ProviderName.Firebird4, ProviderName.Firebird5, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllInformix, ProviderName.Ydb, TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameGroups)]
		public void FrameGroups([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				let wndGroupsCurrentAndUnbounded = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).GroupsBetween.CurrentRow.And.Unbounded)
				let wndGroupsCurrentAndCurrent = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).GroupsBetween.CurrentRow.And.CurrentRow)
				let wndGroupsValueAndValue = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).GroupsBetween.ValuePreceding(1).And.ValueFollowing(2))
				select new
				{
					Id = t.Id,

					GroupsCurrentAndUnbounded = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).GroupsBetween.CurrentRow.And.Unbounded),
					GroupsCurrentAndCurrent   = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).GroupsBetween.CurrentRow.And.CurrentRow),
					GroupsValueAndValue       = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).GroupsBetween.ValuePreceding(1).And.ValueFollowing(2)),

					GroupsCurrentAndUnboundedDefine = Sql.Window.Sum(t.IntValue, w => w.UseWindow(wndGroupsCurrentAndUnbounded)),
					GroupsCurrentAndCurrentDefine   = Sql.Window.Sum(t.IntValue, w => w.UseWindow(wndGroupsCurrentAndCurrent)),
					GroupsValueAndValueDefine       = Sql.Window.Sum(t.IntValue, w => w.UseWindow(wndGroupsValueAndValue))
				};

			var sql = query.ToSqlQuery().Sql;
			sql.ShouldContain("OVER");
			sql.ShouldContain("GROUPS");

			// Unique Id ⇒ each ORDER BY peer group is a single row ⇒ GROUPS frames are equivalent to ROWS.
			foreach (var row in query.ToList())
			{
				var currentAndUnbounded = ExpectedFrameSum(data, row.Id, range: false, "CR", 0, "UF", 0);
				var currentAndCurrent   = ExpectedFrameSum(data, row.Id, range: false, "CR", 0, "CR", 0);
				var valueAndValue       = ExpectedFrameSum(data, row.Id, range: false, "P",  1, "F",  2);

				row.GroupsCurrentAndUnbounded.ShouldBe(currentAndUnbounded);
				row.GroupsCurrentAndCurrent.ShouldBe(currentAndCurrent);
				row.GroupsValueAndValue.ShouldBe(valueAndValue);

				row.GroupsCurrentAndUnboundedDefine.ShouldBe(currentAndUnbounded);
				row.GroupsCurrentAndCurrentDefine.ShouldBe(currentAndCurrent);
				row.GroupsValueAndValueDefine.ShouldBe(valueAndValue);
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void FrameRangeValue([SupportsAnalyticFunctionsContext(
			// SQL Server does not support RANGE with value offsets
			TestProvName.AllSqlServer,
			// PostgreSQL < 11 supports RANGE frames only with UNBOUNDED (value offsets need PG 11+)
			TestProvName.AllPostgreSQL10Minus)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				let wndRangeValueAndValue = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RangeBetween.ValuePreceding(1).And.ValueFollowing(2))
				select new
				{
					Id = t.Id,

					RangeValueAndValue = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RangeBetween.ValuePreceding(1).And.ValueFollowing(2)),

					RangeValueAndValueDefine = Sql.Window.Sum(t.IntValue, w => w.UseWindow(wndRangeValueAndValue))
				};

			var sql = query.ToSqlQuery().Sql;
			sql.ShouldContain("OVER");
			sql.ShouldContain("RANGE");

			foreach (var row in query.ToList())
			{
				var valueAndValue = ExpectedFrameSum(data, row.Id, range: true, "P", 1, "F", 2);

				row.RangeValueAndValue.ShouldBe(valueAndValue);
				row.RangeValueAndValueDefine.ShouldBe(valueAndValue);
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void FrameRangeNoValue([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				let wndRangeCurrentAndUnbounded = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RangeBetween.CurrentRow.And.Unbounded)
				let wndRangeCurrentAndCurrent = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RangeBetween.CurrentRow.And.CurrentRow)
				select new
				{
					Id = t.Id,

					RangeCurrentAndUnbounded = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RangeBetween.CurrentRow.And.Unbounded),
					RangeCurrentAndCurrent   = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RangeBetween.CurrentRow.And.CurrentRow),

					RangeCurrentAndUnboundedDefine = Sql.Window.Sum(t.IntValue, w => w.UseWindow(wndRangeCurrentAndUnbounded)),
					RangeCurrentAndCurrentDefine   = Sql.Window.Sum(t.IntValue, w => w.UseWindow(wndRangeCurrentAndCurrent)),
				};

			var sql = query.ToSqlQuery().Sql;
			sql.ShouldContain("OVER");
			sql.ShouldContain("RANGE");

			foreach (var row in query.ToList())
			{
				var currentAndUnbounded = ExpectedFrameSum(data, row.Id, range: true, "CR", 0, "UF", 0);
				var currentAndCurrent   = ExpectedFrameSum(data, row.Id, range: true, "CR", 0, "CR", 0);

				row.RangeCurrentAndUnbounded.ShouldBe(currentAndUnbounded);
				row.RangeCurrentAndCurrent.ShouldBe(currentAndCurrent);

				row.RangeCurrentAndUnboundedDefine.ShouldBe(currentAndUnbounded);
				row.RangeCurrentAndCurrentDefine.ShouldBe(currentAndCurrent);
			}
		}

		// Explicit boundary direction — same-direction frames the old positional .Value(...) API could not express.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		public void FrameRowsExplicitDirection([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id = t.Id,

					// ROWS BETWEEN 5 PRECEDING AND 2 PRECEDING
					RowsPrecedingPreceding = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.ValuePreceding(5).And.ValuePreceding(2)),
					// ROWS BETWEEN 1 FOLLOWING AND 3 FOLLOWING
					RowsFollowingFollowing = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetween.ValueFollowing(1).And.ValueFollowing(3)),
					// ROWS BETWEEN 1 PRECEDING AND 2 FOLLOWING (shortcut)
					RowsShortcut           = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RowsBetweenValues(1, 2)),
				};

			var sql = query.ToSqlQuery().Sql;
			sql.ShouldContain("OVER");
			sql.ShouldContain("ROWS");

			foreach (var row in query.ToList())
			{
				// Same-direction frames can be empty for the leading/trailing rows of a partition; an empty frame
				// aggregates to SQL NULL, materialized as 0 in the non-nullable projection.
				row.RowsPrecedingPreceding.ShouldBe(ExpectedFrameSum(data, row.Id, range: false, "P", 5, "P", 2));
				row.RowsFollowingFollowing.ShouldBe(ExpectedFrameSum(data, row.Id, range: false, "F", 1, "F", 3));
				row.RowsShortcut.ShouldBe(ExpectedFrameSum(data, row.Id, range: false, "P", 1, "F", 2));
			}
		}

		// GROUPS BETWEEN n PRECEDING AND m FOLLOWING shortcut.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllPostgreSQL10Minus, TestProvName.AllClickHouse, TestProvName.AllSqlServer2012Plus, TestProvName.AllMySql80, TestProvName.AllMariaDB, ProviderName.Firebird3, ProviderName.Firebird4, ProviderName.Firebird5, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllInformix, ProviderName.Ydb, TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameGroups)]
		public void FrameGroupsValuesShortcut([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id = t.Id,

					// GROUPS BETWEEN 1 PRECEDING AND 2 FOLLOWING (shortcut)
					GroupsShortcut = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).GroupsBetweenValues(1, 2)),
				};

			var sql = query.ToSqlQuery().Sql;
			sql.ShouldContain("OVER");
			sql.ShouldContain("GROUPS");

			foreach (var row in query.ToList())
				row.GroupsShortcut.ShouldBe(ExpectedFrameSum(data, row.Id, range: false, "P", 1, "F", 2));
		}

		// RANGE BETWEEN n PRECEDING AND m FOLLOWING shortcut (RANGE-with-offset unsupported on SQL Server).
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void FrameRangeValuesShortcut([SupportsAnalyticFunctionsContext(
			// SQL Server does not support RANGE with value offsets
			TestProvName.AllSqlServer,
			// PostgreSQL < 11 supports RANGE frames only with UNBOUNDED (value offsets need PG 11+)
			TestProvName.AllPostgreSQL10Minus)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id = t.Id,

					// RANGE BETWEEN 1 PRECEDING AND 2 FOLLOWING (shortcut)
					RangeShortcut = Sql.Window.Sum(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id).RangeBetweenValues(1, 2)),
				};

			var sql = query.ToSqlQuery().Sql;
			sql.ShouldContain("OVER");
			sql.ShouldContain("RANGE");

			foreach (var row in query.ToList())
				row.RangeShortcut.ShouldBe(ExpectedFrameSum(data, row.Id, range: true, "P", 1, "F", 2));
		}

		// A single logical ORDER BY key on a nullable column with an explicit NULLS position is CASE-emulated
		// into two physical sort keys on providers without native NULLS ordering (e.g. MySQL), which a RANGE
		// value offset cannot carry. The translate-time error should name the NULLS-emulation conflict rather
		// than the generic "requires exactly one ORDER BY expression" — the user did supply exactly one key.
		[Test]
		public void FrameRangeOffsetNullsEmulatedKey([IncludeDataSources(true, TestProvName.AllMySql80, TestProvName.AllAccessLibRed)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var emulated =
				from t in table
				select Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.NullableDoubleValue, Sql.NullsPosition.Last).RangeBetween.Unbounded.And.ValueFollowing(2));

			Assert.That(
				() => emulated.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("NULLS ordering is emulated").IgnoreCase);

			// Control: identical frame, non-nullable single key => no NULLS emulation => translates and runs.
			var control =
				from t in table
				select Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RangeBetween.ValuePreceding(1).And.ValueFollowing(2));

			control.ToList();
		}

		// The frame of FrameRangeOffsetBoundedOverOuterJoinedKey over a key that is nullable by mapping: the NULLS position
		// cannot change it either, so no emulation key is added and the frame is not refused.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6733#discussion_r5121475612")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void FrameRangeOffsetBoundedOverNullableKey([SupportsAnalyticFunctionsContext(
			// SQL Server does not support RANGE with value offsets
			TestProvName.AllSqlServer,
			// PostgreSQL < 11 supports RANGE frames only with UNBOUNDED (value offsets need PG 11+)
			TestProvName.AllPostgreSQL10Minus)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			data[0].NullableIntValue = null;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t.Id,
					Around = Sql.Window.Sum(t.Id, w => w
						.OrderBy(t.NullableIntValue, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(10)
						.And
						.ValueFollowing(10)),
					Behind = Sql.Window.Sum(t.Id, w => w
						.OrderByDesc(t.NullableIntValue, Sql.NullsPosition.First)
						.RangeBetween
						.ValuePreceding(20)
						.And
						.CurrentRow),
				};

			var result = query
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			// The key is NULL for t.Id 1 and 9, and t.Id * 10 for the rest. Informix gives a row whose RANGE key is NULL an
			// empty frame, read back as 0.
			var nullPeers = context.IsAnyOf(TestProvName.AllInformix) ? 0 : 10;

			result
				.Select(r => r.Around)
				.ShouldBe([nullPeers, 5, 9, 12, 15, 18, 21, 15, nullPeers]);

			result
				.Select(r => r.Behind)
				.ShouldBe([nullPeers, 9, 12, 15, 18, 21, 15, 8, nullPeers]);
		}

		// Only RANGE limits a value offset to one sort key: a GROUPS offset counts peer groups, which every sort key
		// takes part in.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6488#pullrequestreview-6104933883")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllPostgreSQL10Minus, TestProvName.AllClickHouse, TestProvName.AllSqlServer2012Plus, TestProvName.AllMySql80, TestProvName.AllMariaDB, ProviderName.Firebird3, ProviderName.Firebird4, ProviderName.Firebird5, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllInformix, ProviderName.Ydb, TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameGroups)]
		public void FrameGroupsOffsetSeveralSortKeys([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var tie  = 1;
			var tieA = 1;
			var tieB = 2;

			var query =
				from t in table
				select new
				{
					t.Id,
					Preceding = Sql.Window.Sum(t.IntValue, w => w
						.OrderBy(t.CategoryId)
						.ThenBy(t.BoolValue)
						.GroupsBetween
						.ValuePreceding(1)
						.And
						.CurrentRow),
					Around = Sql.Window.Sum(t.IntValue, w => w
						.OrderBy(t.CategoryId)
						.ThenBy(t.BoolValue)
						.GroupsBetweenValues(1, 1)),
					// A constant key ties every row, so it leaves the peer groups as they are.
					WithConstantKey = Sql.Window.Sum(t.IntValue, w => w
						.OrderBy(t.CategoryId)
						.ThenBy(t.BoolValue)
						.ThenBy(tie)
						.GroupsBetween
						.ValuePreceding(1)
						.And
						.CurrentRow),
					// Constant keys only: every row is one peer group.
					ConstantKeysOnly = Sql.Window.Sum(t.IntValue, w => w
						.OrderBy(tieA)
						.ThenBy(tieB)
						.GroupsBetween
						.ValuePreceding(1)
						.And
						.CurrentRow),
				};

			foreach (var row in query.ToList())
			{
				var entity = data.Single(d => d.Id == row.Id);

				var preceding = ExpectedGroupsFrameSum(data, entity, d => (d.CategoryId, d.BoolValue), 1, 0);
				var around    = ExpectedGroupsFrameSum(data, entity, d => (d.CategoryId, d.BoolValue), 1, 1);
				var all       = ExpectedGroupsFrameSum(data, entity, d => 0, 1, 0);

				row.Preceding.ShouldBe(preceding);
				row.Around.ShouldBe(around);
				row.WithConstantKey.ShouldBe(preceding);
				row.ConstantKeysOnly.ShouldBe(all);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/6488#pullrequestreview-6104933883")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllPostgreSQL10Minus, TestProvName.AllClickHouse, TestProvName.AllSqlServer2012Plus, TestProvName.AllMySql80, TestProvName.AllMariaDB, ProviderName.Firebird3, ProviderName.Firebird4, ProviderName.Firebird5, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllInformix, ProviderName.Ydb, TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameGroups)]
		public void FrameGroupsOffsetSeveralSortKeysDefinedWindow([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				let wnd = Sql.Window.DefineWindow(w => w
					.OrderBy(t.CategoryId)
					.ThenBy(t.BoolValue)
					.GroupsBetween
					.ValuePreceding(1)
					.And
					.CurrentRow)
				select new
				{
					t.Id,
					Preceding = Sql.Window.Sum(t.IntValue, w => w.UseWindow(wnd)),
				};

			foreach (var row in query.ToList())
			{
				var entity = data.Single(d => d.Id == row.Id);

				row.Preceding.ShouldBe(ExpectedGroupsFrameSum(data, entity, d => (d.CategoryId, d.BoolValue), 1, 0));
			}
		}

		// On a provider without native NULLS ordering (Access LibRed) the explicit position adds a leading sort key.
		// That key is computed from the one after it, so it leaves the GROUPS peer groups as they are.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6488#pullrequestreview-6104933883")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllPostgreSQL10Minus, TestProvName.AllClickHouse, TestProvName.AllSqlServer2012Plus, TestProvName.AllMySql80, TestProvName.AllMariaDB, ProviderName.Firebird3, ProviderName.Firebird4, ProviderName.Firebird5, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllInformix, ProviderName.Ydb, TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameGroups)]
		public void FrameGroupsOffsetNullsPositionKey([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			// Ties among the values and among the NULLs: an extra sort key that split a peer group would show.
			foreach (var item in data)
			{
				item.NullableIntValue = item.CategoryId == 2 ? null : item.CategoryId;
			}

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t.Id,
					Preceding = Sql.Window.Sum(t.IntValue, w => w
						.OrderBy(t.NullableIntValue, Sql.NullsPosition.Last)
						.GroupsBetween
						.ValuePreceding(1)
						.And
						.CurrentRow),
				};

			foreach (var row in query.ToList())
			{
				var entity = data.Single(d => d.Id == row.Id);

				row.Preceding.ShouldBe(ExpectedGroupsFrameSum(data, entity, d => (d.NullableIntValue == null, d.NullableIntValue ?? 0), 1, 0));
			}
		}

		// SQL Server 2005 / 2008 refuse an ordered or framed window aggregate, and Firebird 3, SAP HANA and YDB
		// refuse RANGE frames, each before the offset rule is checked.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6488#pullrequestreview-6104933883")]
		public void FrameRangeOffsetKeyCountRefused([SupportsAnalyticFunctionsContext(TestProvName.AllSqlServer2008Minus, ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var severalKeys =
				from t in table
				select Sql.Window.Sum(t.IntValue, w => w
					.OrderBy(t.CategoryId)
					.ThenBy(t.Id)
					.RangeBetween
					.ValuePreceding(1)
					.And
					.CurrentRow);

			Assert.That(
				() => severalKeys.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_WindowFunction_FrameRangeGroupsOrderBy));

			var noKey =
				from t in table
				select Sql.Window.Sum(t.IntValue, w => w
					.PartitionBy(t.CategoryId)
					.RangeBetweenValues(1, 1));

			Assert.That(
				() => noKey.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_WindowFunction_FrameRangeGroupsOrderBy));
		}

		// The other providers have no GROUPS frames and refuse the frame before the offset rule is checked.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6488#pullrequestreview-6104933883")]
		public void FrameGroupsOffsetWithoutSortKeyRefused([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.PostgreSQL11, TestProvName.AllPostgreSQL12Plus, TestProvName.AllDuckDB, TestProvName.AllAccessLibRed)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var noKey =
				from t in table
				select Sql.Window.Sum(t.IntValue, w => w
					.PartitionBy(t.CategoryId)
					.GroupsBetweenValues(1, 1));

			Assert.That(
				() => noKey.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_WindowFunction_FrameRangeGroupsOrderBy));
		}

		// Expected SUM(IntValue) over GROUPS BETWEEN <preceding> PRECEDING AND <following> FOLLOWING, with no
		// PARTITION BY and the peer groups ordered by the key; CURRENT ROW is an offset of 0.
		static int ExpectedGroupsFrameSum<TKey>(
			WindowFunctionTestEntity[]           data,
			WindowFunctionTestEntity             row,
			Func<WindowFunctionTestEntity, TKey> key,
			int                                  preceding,
			int                                  following)
		{
			var groups = data
				.GroupBy(key)
				.OrderBy(g => g.Key)
				.ToList();

			var index = groups.FindIndex(g => EqualityComparer<TKey>.Default.Equals(g.Key, key(row)));

			return groups
				.Where((_, i) => i >= index - preceding && i <= index + following)
				.SelectMany(g => g)
				.Sum(d => d.IntValue);
		}

		// The frames below order by j.Id, which is non-nullable by mapping but NULL for t.Id 1 and 2 (no row has Id 11 or 10);
		// for t.Id 3..9 the key is 12 - t.Id, so the keys 3..9 come in the reverse order of t.Id. Expected sums are indexed by t.Id.

		// With an UNBOUNDED bound the NULLS position decides which rows a RANGE frame reaches, and a value offset allows one
		// sort key only: a provider without NULLS FIRST/LAST would need a second one, so the SQL builder refuses the frame.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6701")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllAccessLibRed, TestProvName.AllMySql80, TestProvName.AllMariaDB, TestProvName.AllSqlServer2012Plus, TestProvName.AllInformix, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRangeNullableKey)]
		public void FrameRangeOffsetWithUnboundedOverOuterJoinedKey([SupportsAnalyticFunctionsContext(
			// PostgreSQL < 11 supports RANGE frames only with UNBOUNDED (value offsets need PG 11+)
			TestProvName.AllPostgreSQL10Minus)] string context, [Values] bool offsetAtStart)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query = offsetAtStart
				?
					from t in table
					from j in table.LeftJoin(j => j.Id == 12 - t.Id)
					select new
					{
						t.Id,
						Sum = Sql.Window.Sum(t.Id, w => w
							.OrderBy(j.Id, Sql.NullsPosition.Last)
							.RangeBetween
							.ValuePreceding(0)
							.And
							.Unbounded),
					}
				:
					from t in table
					from j in table.LeftJoin(j => j.Id == 12 - t.Id)
					select new
					{
						t.Id,
						Sum = Sql.Window.Sum(t.Id, w => w
							.OrderBy(j.Id, Sql.NullsPosition.Last)
							.RangeBetween
							.Unbounded
							.And
							.ValueFollowing(0)),
					};

			// NULLs last: the NULL rows (t.Id 1, 2) follow every key, so their frame reaches back to all rows with an
			// UNBOUNDED start and holds only themselves with an UNBOUNDED end.
			int[] expected = offsetAtStart
				? [3, 3, 6, 10, 15, 21, 28, 36, 45]
				: [45, 45, 42, 39, 35, 30, 24, 17, 9];

			query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => r.Sum)
				.ShouldBe(expected);
		}

		// A filter the optimizer turns into an INNER JOIN leaves the key non-nullable, so the same frame needs no NULLS
		// emulation key and runs on every provider that supports it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6701")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void FrameRangeOffsetWithUnboundedOverInnerJoinedKey([SupportsAnalyticFunctionsContext(
			// SQL Server does not support RANGE with value offsets
			TestProvName.AllSqlServer,
			// PostgreSQL < 11 supports RANGE frames only with UNBOUNDED (value offsets need PG 11+)
			TestProvName.AllPostgreSQL10Minus)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query =
				from t in table
				from j in table.LeftJoin(j => j.Id == 12 - t.Id)
				where j.Id > 0
				select new
				{
					t.Id,
					Sum = Sql.Window.Sum(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.Unbounded
						.And
						.ValueFollowing(0)),
				};

			query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => r.Sum)
				.ShouldBe([42, 39, 35, 30, 24, 17, 9]);
		}

		// This filter also leaves only non-NULL keys, but the optimizer keeps the LEFT JOIN for it, so the key stays nullable
		// for the SQL builder and the frame is refused like the unfiltered one.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6701")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllAccessLibRed, TestProvName.AllMySql80, TestProvName.AllMariaDB, TestProvName.AllSqlServer2012Plus, TestProvName.AllInformix, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRangeNullableKey)]
		public void FrameRangeOffsetWithUnboundedOverFilteredOuterJoinedKey([SupportsAnalyticFunctionsContext(
			// PostgreSQL < 11 supports RANGE frames only with UNBOUNDED (value offsets need PG 11+)
			TestProvName.AllPostgreSQL10Minus)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query =
				from t in table
				from j in table.LeftJoin(j => j.Id == 12 - t.Id)
				where j != null
				select new
				{
					t.Id,
					Sum = Sql.Window.Sum(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.Unbounded
						.And
						.ValueFollowing(0)),
				};

			query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => r.Sum)
				.ShouldBe([42, 39, 35, 30, 24, 17, 9]);
		}

		// The key checks the joined row itself and is never NULL either, but the SQL builder recognizes such a check only when
		// the key returns the checked column, so the frame is refused too.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6733#discussion_r5111815608")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllAccessLibRed, TestProvName.AllMySql80, TestProvName.AllMariaDB, TestProvName.AllSqlServer2012Plus, TestProvName.AllInformix, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRangeNullableKey)]
		public void FrameRangeOffsetWithUnboundedOverNullCheckedOuterJoinedKey([SupportsAnalyticFunctionsContext(
			// PostgreSQL < 11 supports RANGE frames only with UNBOUNDED (value offsets need PG 11+)
			TestProvName.AllPostgreSQL10Minus)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query =
				from t in table
				from j in table.LeftJoin(j => j.Id == 12 - t.Id)
				select new
				{
					t.Id,
					Sum = Sql.Window.Sum(t.Id, w => w
						.OrderBy(j == null ? 0 : j.IntValue, Sql.NullsPosition.Last)
						.RangeBetween
						.Unbounded
						.And
						.ValueFollowing(0)),
				};

			// The key is 0 for t.Id 1 and 2 and (12 - t.Id) * 10 for the rest, so those two rows start every frame.
			query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => r.Sum)
				.ShouldBe([3, 3, 45, 42, 38, 33, 27, 20, 12]);
		}

		// Without an UNBOUNDED bound the NULLS position cannot change a RANGE frame: a non-NULL row's value range never
		// reaches a NULL key, and a NULL row's offset or CURRENT ROW bound stops at its NULL peers. No emulation key is
		// needed, so the frame runs everywhere and matches the native result.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6701")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void FrameRangeOffsetBoundedOverOuterJoinedKey([SupportsAnalyticFunctionsContext(
			// SQL Server does not support RANGE with value offsets
			TestProvName.AllSqlServer,
			// PostgreSQL < 11 supports RANGE frames only with UNBOUNDED (value offsets need PG 11+)
			TestProvName.AllPostgreSQL10Minus)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query =
				from t in table
				from j in table.LeftJoin(j => j.Id == 12 - t.Id)
				select new
				{
					t.Id,
					Around = Sql.Window.Sum(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1)),
					Ahead  = Sql.Window.Sum(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.CurrentRow
						.And
						.ValueFollowing(2)),
					Behind = Sql.Window.Sum(t.Id, w => w
						.OrderByDesc(j.Id, Sql.NullsPosition.First)
						.RangeBetween
						.ValuePreceding(2)
						.And
						.CurrentRow),
					Before = Sql.Window.Sum(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(2)
						.And
						.ValuePreceding(1)),
					Peers  = Sql.Window.Sum(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(0)
						.And
						.ValueFollowing(0)),
					First  = Sql.Window.FirstValue(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1)),
					Last   = Sql.Window.LastValue(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1)),
				};

			var result = query
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			// Informix gives a row whose RANGE key is NULL an empty frame, so the NULL rows' values are NULL, read back as 0.
			var emptyNullFrame = context.IsAnyOf(TestProvName.AllInformix);
			var nullPeers      = emptyNullFrame ? 0 : 3;

			result
				.Select(r => r.Around)
				.ShouldBe([nullPeers, nullPeers, 7, 12, 15, 18, 21, 24, 17]);

			result
				.Select(r => r.Ahead)
				.ShouldBe([nullPeers, nullPeers, 3, 7, 12, 15, 18, 21, 24]);

			result
				.Select(r => r.Behind)
				.ShouldBe([nullPeers, nullPeers, 3, 7, 12, 15, 18, 21, 24]);

			// An empty frame (key 3 has nothing 1..2 below it) sums to NULL, read back as 0.
			result
				.Select(r => r.Before)
				.ShouldBe([nullPeers, nullPeers, 9, 11, 13, 15, 17, 9, 0]);

			result
				.Select(r => r.Peers)
				.ShouldBe([nullPeers, nullPeers, 3, 4, 5, 6, 7, 8, 9]);

			// The NULL rows' frame is their two peers in an undefined order, so only the other rows' ends are fixed.
			result
				.Skip(2)
				.Select(r => r.First)
				.ShouldBe([4, 5, 6, 7, 8, 9, 9]);

			result
				.Skip(2)
				.Select(r => r.Last)
				.ShouldBe([3, 3, 4, 5, 6, 7, 8]);

			result
				.Take(2)
				.SelectMany(r => new[] { r.First, r.Last })
				.ShouldAllBe(v => emptyNullFrame ? v == 0 : v == 1 || v == 2);
		}

		// A window definition can put a RANGE value-offset frame under the ranking and offset functions. They answer from the
		// row's position in the ORDER BY rather than from the frame, so the NULLS position matters and needs the emulation key a
		// value offset cannot take. MySQL would run the query with the frame ignored and the NULL rows on the wrong side.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6701")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllAccessLibRed, TestProvName.AllMySql80, TestProvName.AllMariaDB, TestProvName.AllSqlServer2012Plus, TestProvName.AllInformix, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRangeNullableKey)]
		public void FrameRangeOffsetOrderDependentFunctionOverOuterJoinedKey([IncludeDataSources(true,
			TestProvName.AllAccessLibRed, TestProvName.AllMySql80, TestProvName.AllMariaDB, TestProvName.AllSqlServer2012Plus, TestProvName.AllInformix)] string context,
			[Values("ROW_NUMBER", "RANK", "DENSE_RANK", "PERCENT_RANK", "CUME_DIST", "NTILE", "LAG", "LEAD")] string function)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			// One query per function, so each one has to be refused on its own.
			var query = function switch
			{
				"ROW_NUMBER" =>
					from t in table
					from j in table.LeftJoin(j => j.Id == 12 - t.Id)
					let wnd = Sql.Window.DefineWindow(w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1))
					select (double)Sql.Window.RowNumber(w => w.UseWindow(wnd)),
				"RANK" =>
					from t in table
					from j in table.LeftJoin(j => j.Id == 12 - t.Id)
					let wnd = Sql.Window.DefineWindow(w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1))
					select (double)Sql.Window.Rank(w => w.UseWindow(wnd)),
				"DENSE_RANK" =>
					from t in table
					from j in table.LeftJoin(j => j.Id == 12 - t.Id)
					let wnd = Sql.Window.DefineWindow(w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1))
					select (double)Sql.Window.DenseRank(w => w.UseWindow(wnd)),
				"PERCENT_RANK" =>
					from t in table
					from j in table.LeftJoin(j => j.Id == 12 - t.Id)
					let wnd = Sql.Window.DefineWindow(w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1))
					select Sql.Window.PercentRank(w => w.UseWindow(wnd)),
				"CUME_DIST" =>
					from t in table
					from j in table.LeftJoin(j => j.Id == 12 - t.Id)
					let wnd = Sql.Window.DefineWindow(w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1))
					select Sql.Window.CumeDist(w => w.UseWindow(wnd)),
				"NTILE" =>
					from t in table
					from j in table.LeftJoin(j => j.Id == 12 - t.Id)
					let wnd = Sql.Window.DefineWindow(w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1))
					select (double)Sql.Window.NTile(3, w => w.UseWindow(wnd)),
				"LAG" =>
					from t in table
					from j in table.LeftJoin(j => j.Id == 12 - t.Id)
					let wnd = Sql.Window.DefineWindow(w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1))
					select (double)Sql.Window.Lag(t.Id, w => w.UseWindow(wnd)),
				_ =>
					from t in table
					from j in table.LeftJoin(j => j.Id == 12 - t.Id)
					let wnd = Sql.Window.DefineWindow(w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1))
					select (double)Sql.Window.Lead(t.Id, w => w.UseWindow(wnd)),
			};

			_ = query.ToList();
		}

		// RANGE without a value offset takes any number of sort keys, so the NULLS emulation key is allowed. NULLs last: the NULL
		// rows' running total is every row. The second column has no frame, which defaults to the same RANGE frame.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6701")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void FrameRangeNoOffsetOverOuterJoinedKey([SupportsAnalyticFunctionsContext] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query =
				from t in table
				from j in table.LeftJoin(j => j.Id == 12 - t.Id)
				select new
				{
					t.Id,
					Explicit = Sql.Window.Sum(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.RangeBetween
						.Unbounded
						.And
						.CurrentRow),
					Default  = Sql.Window.Sum(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)),
				};

			var result = query
				.ToList()
				.OrderBy(r => r.Id)
				.ToList();

			// Under an explicit RANGE frame Informix gives a row whose key is NULL an empty frame, which sums to NULL, read back as 0.
			// Its default frame keeps the NULL rows as peers.
			var nullTotal = context.IsAnyOf(TestProvName.AllInformix) ? 0 : 45;

			result
				.Select(r => r.Explicit)
				.ShouldBe([nullTotal, nullTotal, 42, 39, 35, 30, 24, 17, 9]);

			result
				.Select(r => r.Default)
				.ShouldBe([45, 45, 42, 39, 35, 30, 24, 17, 9]);
		}

		// A GROUPS value offset accepts several sort keys, so the NULLS emulation key is allowed: the NULL rows form the last
		// peer group (keys 3..9, then NULL).
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6701")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllPostgreSQL10Minus, TestProvName.AllClickHouse, TestProvName.AllSqlServer2012Plus, TestProvName.AllMySql80, TestProvName.AllMariaDB, ProviderName.Firebird3, ProviderName.Firebird4, ProviderName.Firebird5, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllInformix, ProviderName.Ydb, TestProvName.AllOracle, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameGroups)]
		public void FrameGroupsOffsetOverOuterJoinedKey([SupportsAnalyticFunctionsContext] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query =
				from t in table
				from j in table.LeftJoin(j => j.Id == 12 - t.Id)
				select new
				{
					t.Id,
					Sum = Sql.Window.Sum(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.GroupsBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1)),
				};

			query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => r.Sum)
				.ShouldBe([6, 6, 10, 12, 15, 18, 21, 24, 17]);
		}

		// ROWS frames take any number of sort keys, so the NULLS emulation key is allowed: in the order 9, 8, ..., 3, 1, 2
		// each row sums itself and its two neighbours.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6701")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		public void FrameRowsOffsetOverOuterJoinedKey([SupportsAnalyticFunctionsContext] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query =
				from t in table
				from j in table.LeftJoin(j => j.Id == 12 - t.Id)
				select new
				{
					t.Id,
					Sum = Sql.Window.Sum(t.Id, w => w
						.OrderBy(j.Id, Sql.NullsPosition.Last)
						.ThenBy(t.Id)
						.RowsBetween
						.ValuePreceding(1)
						.And
						.ValueFollowing(1)),
				};

			query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => r.Sum)
				.ShouldBe([6, 3, 8, 12, 15, 18, 21, 24, 17]);
		}

	}
}
