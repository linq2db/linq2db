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

		// SQL Server 2012+ is the report's provider. PostgreSQL before 11 has value offsets marked as missing by the
		// tests above; the reporter did not run it. Other providers run a RANGE value offset or have tests of their own.
		[ActiveIssue(6707, Configuration = TestProvName.AllSqlServer2012Plus, ErrorMessage = "RANGE is only supported with UNBOUNDED and CURRENT ROW window frame delimiters.",
			Details = "The server refuses the frame, not the translation. Measured on SQL Server 2017, 2022 and 2025 (Microsoft.Data.SqlClient), direct and remote; the supported frame after it was not reached.")]
		[ActiveIssue(6707, Configuration = TestProvName.AllPostgreSQL10Minus, ErrorMessage = "RANGE PRECEDING is only supported with UNBOUNDED",
			Details = "The server refuses the frame, not the translation. Measured on PostgreSQL 9.2, 9.3 and 9.5, direct and remote, not on 10; the supported frame after it was not reached.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6707")]
		public void FrameRangeValueOffsetRefusedAtTranslation([IncludeDataSources(true, TestProvName.AllSqlServer2012Plus, TestProvName.AllPostgreSQL10Minus)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var refused =
				from t in table
				select Sql.Window.Sum(t.IntValue, w => w
					.PartitionBy(t.CategoryId)
					.OrderBy(t.Id)
					.RangeBetween
					.ValuePreceding(1)
					.And
					.ValueFollowing(2));

			Assert.That(
				() => refused.ToList(),
				Throws.TypeOf<LinqToDBException>());

			var supported =
				from t in table
				select new
				{
					t.Id,
					Sum = Sql.Window.Sum(t.IntValue, w => w
						.PartitionBy(t.CategoryId)
						.OrderBy(t.Id)
						.RangeBetween
						.CurrentRow
						.And
						.Unbounded),
				};

			foreach (var row in supported.ToList())
				row.Sum.ShouldBe(ExpectedFrameSum(data, row.Id, range: true, "CR", 0, "UF", 0));
		}

		// SQL Server 2012+ is the report's provider. PostgreSQL before 11 has value offsets marked as missing by the
		// tests above; the reporter did not run it. Other providers run a RANGE value offset or have tests of their own.
		[ActiveIssue(6707, Configuration = TestProvName.AllSqlServer2012Plus, ErrorMessage = "RANGE is only supported with UNBOUNDED and CURRENT ROW window frame delimiters.",
			Details = "The server refuses the frame, not the translation. Measured on SQL Server 2017, 2022 and 2025 (Microsoft.Data.SqlClient), direct and remote; the supported frame after it was not reached.")]
		[ActiveIssue(6707, Configuration = TestProvName.AllPostgreSQL10Minus, ErrorMessage = "RANGE PRECEDING is only supported with UNBOUNDED",
			Details = "The server refuses the frame, not the translation. Measured on PostgreSQL 9.2, 9.3 and 9.5, direct and remote, not on 10; the supported frame after it was not reached.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6707")]
		public void FrameRangeValuesShortcutRefusedAtTranslation([IncludeDataSources(true, TestProvName.AllSqlServer2012Plus, TestProvName.AllPostgreSQL10Minus)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var refused =
				from t in table
				select Sql.Window.Sum(t.IntValue, w => w
					.PartitionBy(t.CategoryId)
					.OrderBy(t.Id)
					.RangeBetweenValues(1, 2));

			Assert.That(
				() => refused.ToList(),
				Throws.TypeOf<LinqToDBException>());

			var supported =
				from t in table
				select new
				{
					t.Id,
					Sum = Sql.Window.Sum(t.IntValue, w => w
						.PartitionBy(t.CategoryId)
						.OrderBy(t.Id)
						.RangeBetween
						.CurrentRow
						.And
						.Unbounded),
				};

			foreach (var row in supported.ToList())
				row.Sum.ShouldBe(ExpectedFrameSum(data, row.Id, range: true, "CR", 0, "UF", 0));
		}

		// ClickHouse answers 0, not NULL, for an empty frame (the issue's report).
		[ActiveIssue(6772, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was",
			Details = "The query returns no rows, its SQL has WHERE 1 = 0. Measured on SQLite, DuckDB, Access.LibRed.Accdb, PostgreSQL 9.2, 9.3, 9.5, 18 and 19, SQL Server 2017, 2022 and 2025, MySqlConnector 8.0, MariaDB 11, Oracle 11 to 23, Firebird 5, DB2, Informix.DB2, SapHana.Native and YDB.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6772")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		public void NullCheckOverFramedWindowAggregate([SupportsAnalyticFunctionsContext(TestProvName.AllClickHouse)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query =
				(
					from r in table
					select new
					{
						r.Id,
						A = Sql.Window.Max((int?)r.IntValue, w => w
							.OrderBy(r.Id)
							.RowsBetween
							.ValuePreceding(2)
							.And
							.ValuePreceding(1)),
					}
				)
				.AsSubQuery()
				.Where(r => r.A == null)
				.Select(r => r.Id);

			query
				.ToList()
				.ShouldBe(new[] { 1 });
		}

		[ActiveIssue(6772, Configurations = [TestProvName.AllPostgreSQL95Plus, TestProvName.AllDuckDB, TestProvName.AllAccessLibRed],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[1, 2, 3, 4, 5, 6, 7, 8, 9]{1}but",
			Details = "The query returns no rows, its SQL has WHERE 1 = 0. Measured on PostgreSQL 9.5, 18 and 19, DuckDB and Access.LibRed.Accdb; PostgreSQL 10 to 17 and Access.LibRed.Mdb were not measured.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6772")]
		public void NullCheckOverFilteredWindowAggregate([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				(
					from r in table
					select new
					{
						r.Id,
						A = Sql.Window.Max((int?)r.IntValue, w => w.Filter(r.IntValue < 0)),
					}
				)
				.AsSubQuery()
				.Where(r => r.A == null)
				.Select(r => r.Id);

			query
				.ToList()
				.ShouldBe(data.Select(d => d.Id), ignoreOrder: true);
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
				select Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.NullableDoubleValue, Sql.NullsPosition.Last).RangeBetween.ValuePreceding(1).And.ValueFollowing(2));

			Assert.That(
				() => emulated.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("NULLS ordering is emulated").IgnoreCase);

			// Control: identical frame, non-nullable single key => no NULLS emulation => translates and runs.
			var control =
				from t in table
				select Sql.Window.Sum(t.IntValue, w => w.OrderBy(t.Id).RangeBetween.ValuePreceding(1).And.ValueFollowing(2));

			control.ToList();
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

	}
}
