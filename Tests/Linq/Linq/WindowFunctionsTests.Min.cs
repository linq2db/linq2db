using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	partial class WindowFunctionsTests
	{
		// Here a boolean reaches the function only through the window clause.
		// ORDER BY / PARTITION BY are value positions: providers without a native boolean type reject a bare
		// predicate there, so it has to be folded into a value.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void MinWithBooleanWindow([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id           = t.Id,
					ByOrder      = Sql.Window.Min(t.IntValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.IntValue == 20).ThenBy(t.Id)),
					ByPartition  = Sql.Window.Min(t.IntValue, w => w.PartitionBy(t.IntValue == 20).OrderBy(t.Id)),
					ByNullCheck  = Sql.Window.Min(t.IntValue, w => w.PartitionBy(t.NullableIntValue != null).OrderBy(t.Id)),
				};

				_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void MinOverloads([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				let w = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id))
				select new
				{
					IntSum             = Sql.Window.Min(t.IntValue,             w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableIntSum     = Sql.Window.Min(t.NullableIntValue,     w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					LongSum            = Sql.Window.Min(t.LongValue,            w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableLongSum    = Sql.Window.Min(t.NullableLongValue,    w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					DoubleSum          = Sql.Window.Min(t.DoubleValue,          w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableDoubleSum  = Sql.Window.Min(t.NullableDoubleValue,  w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					DecimalSum         = Sql.Window.Min(t.DecimalValue,         w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableDecimalSum = Sql.Window.Min(t.NullableDecimalValue, w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					FloatSum           = Sql.Window.Min(t.FloatValue,           w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableFloatSum   = Sql.Window.Min(t.NullableFloatValue,   w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					ShortSum           = Sql.Window.Min(t.ShortValue,           w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableShortSum   = Sql.Window.Min(t.NullableShortValue,   w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					ByteSum            = Sql.Window.Min(t.ByteValue,            w => w.PartitionBy(t.CategoryId).OrderBy(t.Id)),
					NullableByteSum    = Sql.Window.Min(t.NullableByteValue,    w => w.PartitionBy(t.CategoryId).OrderBy(t.Id))
				};

				query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		public void MinOverloadsViaWindow([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				let wnd = Sql.Window.DefineWindow(w => w.PartitionBy(t.CategoryId).OrderBy(t.Id))
				select new
				{
					IntSum             = Sql.Window.Min(t.IntValue,             w => w.UseWindow(wnd)),
					NullableIntSum     = Sql.Window.Min(t.NullableIntValue,     w => w.UseWindow(wnd)),
					LongSum            = Sql.Window.Min(t.LongValue,            w => w.UseWindow(wnd)),
					NullableLongSum    = Sql.Window.Min(t.NullableLongValue,    w => w.UseWindow(wnd)),
					DoubleSum          = Sql.Window.Min(t.DoubleValue,          w => w.UseWindow(wnd)),
					NullableDoubleSum  = Sql.Window.Min(t.NullableDoubleValue,  w => w.UseWindow(wnd)),
					DecimalSum         = Sql.Window.Min(t.DecimalValue,         w => w.UseWindow(wnd)),
					NullableDecimalSum = Sql.Window.Min(t.NullableDecimalValue, w => w.UseWindow(wnd)),
					FloatSum           = Sql.Window.Min(t.FloatValue,           w => w.UseWindow(wnd)),
					NullableFloatSum   = Sql.Window.Min(t.NullableFloatValue,   w => w.UseWindow(wnd)),
					ShortSum           = Sql.Window.Min(t.ShortValue,           w => w.UseWindow(wnd)),
					NullableShortSum   = Sql.Window.Min(t.NullableShortValue,   w => w.UseWindow(wnd)),
					ByteSum            = Sql.Window.Min(t.ByteValue,            w => w.UseWindow(wnd)),
					NullableByteSum    = Sql.Window.Min(t.NullableByteValue,    w => w.UseWindow(wnd))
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
		public void MinDistinct([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var query =
				from t in table
				select new
				{
					Id  = t.Id,
					Min = Sql.Window.Min(t.IntValue, w => w.Distinct().PartitionBy(t.CategoryId)),
				};

				query.ToList();
		}

		[Test]
		public void MinNonNumericTypes([SupportsAnalyticFunctionsContext] string context)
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
					Name      = Sql.Window.Min(t.Name,      w => w.PartitionBy(t.CategoryId)),
					Timestamp = Sql.Window.Min(t.Timestamp, w => w.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			result.Count.ShouldBe(data.Length);

			foreach (var row in result)
			{
				var categoryId = data.Single(d => d.Id == row.Id).CategoryId;
				var group      = data
					.Where(d => d.CategoryId == categoryId)
					.ToList();

				var expectedName = group
					.Where(g => g.Name != null)
					.Select(g => g.Name)
					.OrderBy(n => n, StringComparer.Ordinal)
					.First();
				var expectedTimestamp = group
					.Where(g => g.Timestamp != null)
					.Select(g => g.Timestamp)
					.Min();

				row.Name     .ShouldBe(expectedName);
				row.Timestamp.ShouldBe(expectedTimestamp);
			}
		}

		[Test]
		public void MinMaxBooleanArgument([SupportsAnalyticFunctionsContext] string context)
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
					Min         = Sql.Window.Min(t.BoolValue,         w => w.PartitionBy(t.CategoryId)),
					Max         = Sql.Window.Max(t.BoolValue,         w => w.PartitionBy(t.CategoryId)),
					NullableMin = Sql.Window.Min(t.NullableBoolValue, w => w.PartitionBy(t.CategoryId)),
					NullableMax = Sql.Window.Max(t.NullableBoolValue, w => w.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			result.Count.ShouldBe(data.Length);

			foreach (var row in result)
			{
				var categoryId = data.Single(d => d.Id == row.Id).CategoryId;
				var group      = data
					.Where(d => d.CategoryId == categoryId)
					.ToList();

				row.Min        .ShouldBe(group.Min(g => g.BoolValue));
				row.Max        .ShouldBe(group.Max(g => g.BoolValue));
				row.NullableMin.ShouldBe(group.Min(g => g.NullableBoolValue));
				row.NullableMax.ShouldBe(group.Max(g => g.NullableBoolValue));
			}
		}

		// An all-NULL partition answers NULL, not false: the folded value keeps NULL.
		// An Access Yes/No column cannot hold NULL.
		[Test]
		public void MinMaxNullableBooleanAllNull([SupportsAnalyticFunctionsContext(TestProvName.AllAccessLibRed)] string context)
		{
			MinMaxBoolEntity[] data =
			[
				new() { Id = 1, CategoryId = 1, Flag = null  },
				new() { Id = 2, CategoryId = 1, Flag = null  },
				new() { Id = 3, CategoryId = 2, Flag = true  },
				new() { Id = 4, CategoryId = 2, Flag = null  },
				new() { Id = 5, CategoryId = 2, Flag = false },
			];

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var result =
			(
				from t in table
				orderby t.Id
				select new
				{
					t.Id,
					Min = Sql.Window.Min(t.Flag, w => w.PartitionBy(t.CategoryId)),
					Max = Sql.Window.Max(t.Flag, w => w.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			result
				.Select(r => r.Min)
				.ShouldBe(new bool?[] { null, null, false, false, false });
			result
				.Select(r => r.Max)
				.ShouldBe(new bool?[] { null, null, true,  true,  true  });
		}

		// No rows left by the filter: NULL from the database reads as false for bool, the default value, and as null for bool?.
		[Test]
		public void MinMaxBooleanNoRows([SupportsAnalyticFunctionsContext] string context)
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
					Min         = Sql.Window.Min(t.BoolValue,         w => w
						.Filter(t.Id < 0)
						.PartitionBy(t.CategoryId)),
					Max         = Sql.Window.Max(t.BoolValue,         w => w
						.Filter(t.Id < 0)
						.PartitionBy(t.CategoryId)),
					NullableMin = Sql.Window.Min(t.NullableBoolValue, w => w
						.Filter(t.Id < 0)
						.PartitionBy(t.CategoryId)),
					NullableMax = Sql.Window.Max(t.NullableBoolValue, w => w
						.Filter(t.Id < 0)
						.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			result.Count.ShouldBe(data.Length);

			foreach (var row in result)
			{
				row.Min        .ShouldBeFalse();
				row.Max        .ShouldBeFalse();
				row.NullableMin.ShouldBeNull();
				row.NullableMax.ShouldBeNull();
			}
		}

		// A bool? argument over a NOT NULL column: the column is never NULL, the function is when no rows reach it.
		[Test]
		public void MinMaxNullableBooleanOverNotNullColumnNoRows([SupportsAnalyticFunctionsContext] string context)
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
					Min = Sql.Window.Min((bool?)t.BoolValue, w => w
						.Filter(t.Id < 0)
						.PartitionBy(t.CategoryId)),
					Max = Sql.Window.Max((bool?)t.BoolValue, w => w
						.Filter(t.Id < 0)
						.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			result.Count.ShouldBe(data.Length);

			foreach (var row in result)
			{
				row.Min.ShouldBeNull();
				row.Max.ShouldBeNull();
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		public void MinMaxNullableBooleanOverNotNullColumnEmptyFrame([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var result =
			(
				from t in table
				orderby t.Id
				select new
				{
					t.Id,
					Min = Sql.Window.Min((bool?)t.BoolValue, w => w
						.OrderBy(t.Id)
						.RowsBetween.ValuePreceding(2).And.ValuePreceding(1)),
					Max = Sql.Window.Max((bool?)t.BoolValue, w => w
						.OrderBy(t.Id)
						.RowsBetween.ValuePreceding(2).And.ValuePreceding(1)),
				}
			)
			.ToList();

			// ClickHouse answers the default value, not NULL, for an empty frame over a column that is not Nullable
			var emptyFrame = context.IsAnyOf(TestProvName.AllClickHouse) ? false : (bool?)null;
			var ordered    = data
				.OrderBy(d => d.Id)
				.ToList();

			for (var i = 0; i < result.Count; i++)
			{
				var frame = ordered
					.Skip(Math.Max(i - 2, 0))
					.Take(Math.Min(i, 2))
					.Select(d => (bool?)d.BoolValue)
					.ToList();

				result[i].Min.ShouldBe(frame.Count == 0 ? emptyFrame : frame.Min());
				result[i].Max.ShouldBe(frame.Count == 0 ? emptyFrame : frame.Max());
			}
		}

		// A source of a single row, found by its primary key.
		// An Access Yes/No column cannot hold NULL.
		[Test]
		public void MinMaxNullableBooleanOneRow([SupportsAnalyticFunctionsContext(TestProvName.AllAccessLibRed)] string context, [Values(1, 2, 3)] int id)
		{
			MinMaxBoolOneRowEntity[] data =
			[
				new() { Id = 1, CategoryId = 1, Flag = true,  NullableFlag = true  },
				new() { Id = 2, CategoryId = 1, Flag = false, NullableFlag = false },
				new() { Id = 3, CategoryId = 2, Flag = true,  NullableFlag = null  },
			];

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var result =
			(
				from t in table
				where t.Id == id
				select new
				{
					Min         = Sql.Window.Min((bool?)t.Flag,  w => w.PartitionBy(t.CategoryId)),
					Max         = Sql.Window.Max((bool?)t.Flag,  w => w.PartitionBy(t.CategoryId)),
					NullableMin = Sql.Window.Min(t.NullableFlag, w => w.PartitionBy(t.CategoryId)),
					NullableMax = Sql.Window.Max(t.NullableFlag, w => w.PartitionBy(t.CategoryId)),
				}
			)
			.Single();

			var expected = data[id - 1];

			result.Min        .ShouldBe(expected.Flag);
			result.Max        .ShouldBe(expected.Flag);
			result.NullableMin.ShouldBe(expected.NullableFlag);
			result.NullableMax.ShouldBe(expected.NullableFlag);
		}

		// The bool column of an unmatched row is NULL, which the function skips; it is not false.
		[Test]
		public void MinMaxBooleanLeftJoin([SupportsAnalyticFunctionsContext] string context)
		{
			MinMaxBoolEntity[]     data    = [new() { Id = 1, CategoryId = 1 }, new() { Id = 2, CategoryId = 1 }, new() { Id = 3, CategoryId = 1 }];
			MinMaxBoolJoinEntity[] details = [new() { Id = 1, Flag = true, YesNo = true }, new() { Id = 2, Flag = true, YesNo = true }];

			using var db     = GetDataContext(context);
			using var table  = db.CreateLocalTable(data);
			using var joined = db.CreateLocalTable(details);

			var result =
			(
				from t in table
				from d in joined.LeftJoin(d => d.Id == t.Id)
				orderby t.Id
				select new
				{
					t.Id,
					Min      = Sql.Window.Min(d.Flag,  w => w.PartitionBy(t.CategoryId)),
					Max      = Sql.Window.Max(d.Flag,  w => w.PartitionBy(t.CategoryId)),
					YesNoMin = Sql.Window.Min(d.YesNo, w => w.PartitionBy(t.CategoryId)),
					YesNoMax = Sql.Window.Max(d.YesNo, w => w.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			result
				.Select(r => r.Min)
				.ShouldBe([true, true, true]);
			result
				.Select(r => r.Max)
				.ShouldBe([true, true, true]);
			result
				.Select(r => r.YesNoMin)
				.ShouldBe([true, true, true]);
			result
				.Select(r => r.YesNoMax)
				.ShouldBe([true, true, true]);
		}

		// The same join inside a CTE. Access has no CTE support.
		[Test]
		public void MinMaxBooleanLeftJoinInCte([SupportsAnalyticFunctionsContext(TestProvName.AllAccessLibRed)] string context)
		{
			MinMaxBoolEntity[]     data    = [new() { Id = 1, CategoryId = 1 }, new() { Id = 2, CategoryId = 1 }, new() { Id = 3, CategoryId = 1 }];
			MinMaxBoolJoinEntity[] details = [new() { Id = 1, Flag = true, YesNo = true }, new() { Id = 2, Flag = true, YesNo = true }];

			using var db     = GetDataContext(context);
			using var table  = db.CreateLocalTable(data);
			using var joined = db.CreateLocalTable(details);

			var cte =
			(
				from t in table
				from d in joined.LeftJoin(d => d.Id == t.Id)
				select new { t.Id, t.CategoryId, d.Flag, d.YesNo }
			)
			.AsCte();

			var result =
			(
				from c in cte
				orderby c.Id
				select new
				{
					c.Id,
					Min      = Sql.Window.Min(c.Flag,  w => w.PartitionBy(c.CategoryId)),
					YesNoMin = Sql.Window.Min(c.YesNo, w => w.PartitionBy(c.CategoryId)),
				}
			)
			.ToList();

			result
				.Select(r => r.Min)
				.ShouldBe([true, true, true]);
			result
				.Select(r => r.YesNoMin)
				.ShouldBe([true, true, true]);
		}

		// The CTE with the join is the second operand of a set operation. Access has no CTE support.
		[Test]
		public void MinMaxBooleanLeftJoinInSetOperation([SupportsAnalyticFunctionsContext(TestProvName.AllAccessLibRed)] string context)
		{
			MinMaxBoolEntity[]     data    = [new() { Id = 1, CategoryId = 1 }, new() { Id = 2, CategoryId = 1 }, new() { Id = 3, CategoryId = 1 }];
			MinMaxBoolJoinEntity[] details = [new() { Id = 1, Flag = true, YesNo = true }, new() { Id = 2, Flag = true, YesNo = true }];

			using var db     = GetDataContext(context);
			using var table  = db.CreateLocalTable(data);
			using var joined = db.CreateLocalTable(details);

			var matched =
				from t in table
				join d in joined on t.Id equals d.Id
				select new { t.Id, t.CategoryId, d.Flag, d.YesNo };

			var cte =
			(
				from t in table
				from d in joined.LeftJoin(d => d.Id == t.Id)
				select new { t.Id, t.CategoryId, d.Flag, d.YesNo }
			)
			.AsCte();

			var result =
			(
				from r in matched.Concat(cte)
				select new
				{
					Min      = Sql.Window.Min(r.Flag,  w => w.PartitionBy(r.CategoryId)),
					YesNoMin = Sql.Window.Min(r.YesNo, w => w.PartitionBy(r.CategoryId)),
				}
			)
			.ToList();

			result
				.Select(r => r.Min)
				.ShouldBe([true, true, true, true, true]);
			result
				.Select(r => r.YesNoMin)
				.ShouldBe([true, true, true, true, true]);
		}

		public enum SetOperand { ConcatSecond, ConcatMiddle, ConcatThird, ConcatNested, UnionSecond, UnionThird }

		// The CTE with the join is a later operand of a set operation, whatever the operation and the position.
		// Access has no CTE support.
		[Test]
		public void MinMaxBooleanLeftJoinInAnySetOperand([SupportsAnalyticFunctionsContext(TestProvName.AllAccessLibRed)] string context, [Values] SetOperand operand)
		{
			// Category 1 has two matched rows and one without a match, category 2 has only a row without a match.
			MinMaxBoolEntity[]     data    = [new() { Id = 1, CategoryId = 1 }, new() { Id = 2, CategoryId = 1 }, new() { Id = 3, CategoryId = 1 }, new() { Id = 4, CategoryId = 2 }];
			MinMaxBoolJoinEntity[] details = [new() { Id = 1, Flag = true, YesNo = true }, new() { Id = 2, Flag = true, YesNo = true }];

			using var db     = GetDataContext(context);
			using var table  = db.CreateLocalTable(data);
			using var joined = db.CreateLocalTable(details);

			var matched =
				from t in table
				join d in joined on t.Id equals d.Id
				select new { t.Id, t.CategoryId, d.Flag, d.YesNo };

			var first =
				from t in table
				join d in joined on t.Id equals d.Id
				where t.Id == 1
				select new { t.Id, t.CategoryId, d.Flag, d.YesNo };

			var cte =
			(
				from t in table
				from d in joined.LeftJoin(d => d.Id == t.Id)
				select new { t.Id, t.CategoryId, d.Flag, d.YesNo }
			)
			.AsCte();

			var query = operand switch
			{
				SetOperand.ConcatSecond => matched.Concat(cte),
				SetOperand.ConcatMiddle => matched
					.Concat(cte)
					.Concat(first),
				SetOperand.ConcatThird  => matched
					.Concat(first)
					.Concat(cte),
				SetOperand.ConcatNested => matched.Concat(first.Concat(cte)),
				SetOperand.UnionSecond  => matched.Union(cte),
				SetOperand.UnionThird   => matched
					.Union(first)
					.Union(cte),
				_                       => throw new InvalidOperationException($"Unexpected operand: {operand}"),
			};

			var result =
			(
				from r in query
				select new
				{
					r.CategoryId,
					Min              = Sql.Window.Min(r.Flag,         w => w.PartitionBy(r.CategoryId)),
					YesNoMin         = Sql.Window.Min(r.YesNo,        w => w.PartitionBy(r.CategoryId)),
					NullableMin      = Sql.Window.Min((bool?)r.Flag,  w => w.PartitionBy(r.CategoryId)),
					NullableMax      = Sql.Window.Max((bool?)r.Flag,  w => w.PartitionBy(r.CategoryId)),
					NullableYesNoMin = Sql.Window.Min((bool?)r.YesNo, w => w.PartitionBy(r.CategoryId)),
				}
			)
			.ToList();

			// the row without a match is skipped, so the matched rows decide
			result
				.Where(r => r.CategoryId == 1)
				.Select(r => (r.Min, r.YesNoMin, r.NullableMin, r.NullableMax, r.NullableYesNoMin))
				.Distinct()
				.ShouldBe([(true, true, true, true, true)]);

			// no value is left: false for bool, null for bool?
			result
				.Where(r => r.CategoryId == 2)
				.Select(r => (r.Min, r.YesNoMin, r.NullableMin, r.NullableMax, r.NullableYesNoMin))
				.Distinct()
				.ShouldBe([(false, false, null, null, null)]);
		}

		// The argument is a condition rather than a value: NULL when its operand is NULL.
		// An Access Yes/No column cannot hold NULL.
		[Test]
		public void MinMaxNullableBooleanCondition([SupportsAnalyticFunctionsContext(TestProvName.AllAccessLibRed)] string context)
		{
			MinMaxBoolEntity[] data =
			[
				new() { Id = 1, CategoryId = 1, Flag = null  },
				new() { Id = 2, CategoryId = 1, Flag = null  },
				new() { Id = 3, CategoryId = 2, Flag = true  },
				new() { Id = 4, CategoryId = 2, Flag = null  },
				new() { Id = 5, CategoryId = 3, Flag = false },
				new() { Id = 6, CategoryId = 3, Flag = true  },
			];

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var result =
			(
				from t in table
				orderby t.Id
				select new
				{
					t.Id,
					Min = Sql.Window.Min(!t.Flag, w => w.PartitionBy(t.CategoryId)),
					Max = Sql.Window.Max(!t.Flag, w => w.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			result
				.Select(r => r.Min)
				.ShouldBe(new bool?[] { null, null, false, false, false, false });
			result
				.Select(r => r.Max)
				.ShouldBe(new bool?[] { null, null, false, false, true,  true  });
		}

		[Test]
		public void MinMaxNullableBooleanComparison([SupportsAnalyticFunctionsContext] string context, [Values] CompareNulls compareNulls)
		{
			MinMaxComparisonEntity[] data =
			[
				new() { Id = 1, CategoryId = 1, Value = null },
				new() { Id = 2, CategoryId = 1, Value = null },
				new() { Id = 3, CategoryId = 2, Value = 5    },
				new() { Id = 4, CategoryId = 2, Value = null },
				new() { Id = 5, CategoryId = 3, Value = 1    },
				new() { Id = 6, CategoryId = 3, Value = 5    },
			];

			using var db    = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var table = db.CreateLocalTable(data);

			var result =
			(
				from t in table
				orderby t.Id
				select new
				{
					t.Id,
					Min         = Sql.Window.Min((bool?)(t.Value > 2),             w => w.PartitionBy(t.CategoryId)),
					Max         = Sql.Window.Max((bool?)(t.Value > 2),             w => w.PartitionBy(t.CategoryId)),
					CompoundMin = Sql.Window.Min((bool?)(t.Value > 2 && t.Id > 0), w => w.PartitionBy(t.CategoryId)),
					CompoundMax = Sql.Window.Max((bool?)(t.Value > 2 && t.Id > 0), w => w.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			// As in C#, a comparison with NULL is false under LikeClr; the other modes keep the NULL of SQL.
			bool? unknown = compareNulls == CompareNulls.LikeClr ? false : null;

			bool?[] expectedMin = [unknown, unknown, unknown ?? true, unknown ?? true, false, false];
			bool?[] expectedMax = [unknown, unknown, true,            true,            true,  true ];

			result
				.Select(r => r.Min)
				.ShouldBe(expectedMin);
			result
				.Select(r => r.Max)
				.ShouldBe(expectedMax);
			result
				.Select(r => r.CompoundMin)
				.ShouldBe(expectedMin);
			result
				.Select(r => r.CompoundMax)
				.ShouldBe(expectedMax);
		}

		// Both items of the CASE come from one condition, and each one has to keep its own NULL checks.
		[Test]
		public void MinMaxNullableBooleanCompoundCondition([SupportsAnalyticFunctionsContext] string context)
		{
			MinMaxBoolEntity[]     data    = [new() { Id = 1, CategoryId = 1 }, new() { Id = 2, CategoryId = 1 }, new() { Id = 3, CategoryId = 1 }];
			MinMaxCompoundEntity[] details = [new() { Id = 1, Flag = true, Value = 3 }, new() { Id = 2, Flag = true, Value = null }, new() { Id = 3, Flag = false, Value = null }];

			using var db     = GetDataContext(context);
			using var table  = db.CreateLocalTable(data);
			using var joined = db.CreateLocalTable(details);

			var rows =
				from t in table
				from d in joined.LeftJoin(d => d.Id == t.Id)
				select new { t.Id, d.Flag, d.Value };

			var result =
			(
				from r in rows
				orderby r.Id
				select new
				{
					r.Id,
					And = Sql.Window.Min((bool?)(r.Flag && r.Value > 2), w => w.PartitionBy(r.Id)),
					Or  = Sql.Window.Min((bool?)(r.Flag || r.Value > 2), w => w.PartitionBy(r.Id)),

					BoolAnd = Sql.Window.Min(r.Flag && r.Value > 2, w => w.PartitionBy(r.Flag)),
				}
			)
			.ToList();

			result
				.Select(r => r.And)
				.ShouldBe(new bool?[] { true, false, false });
			result
				.Select(r => r.Or)
				.ShouldBe(new bool?[] { true, true, false });

			// the row with the NULL comparison counts as false next to the row that meets the condition
			result
				.Select(r => r.BoolAnd)
				.ShouldBe([false, false, false]);
		}

		// The result is a boolean value for the outer query too, where it is used as a predicate.
		[Test]
		public void MinMaxBooleanInOuterPredicate([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t.Id,
					Max         = Sql.Window.Max(t.BoolValue,         w => w.PartitionBy(t.CategoryId)),
					NullableMin = Sql.Window.Min(t.NullableBoolValue, w => w.PartitionBy(t.CategoryId)),
				};

			var result = query
				.AsSubQuery()
				.Where(r => r.Max && r.NullableMin == false)
				.Select(r => r.Id)
				.ToList();

			var expected =
			(
				from d in data
				let grp = data
					.Where(g => g.CategoryId == d.CategoryId)
					.ToList()
				where grp.Max(g => g.BoolValue) && grp.Min(g => g.NullableBoolValue) == false
				select d.Id
			)
			.ToList();

			expected.ShouldNotBeEmpty();
			result
				.OrderBy(id => id)
				.ShouldBe(expected.OrderBy(id => id));
		}

		sealed class MinMaxBoolEntity
		{
			[PrimaryKey] public int   Id         { get; set; }
			[Column    ] public int   CategoryId { get; set; }
			[Column    ] public bool? Flag       { get; set; }
		}

		sealed class MinMaxBoolJoinEntity
		{
			[PrimaryKey                                                                ] public int  Id    { get; set; }
			[Column                                                                    ] public bool Flag  { get; set; }
			[Column(Length = 1), ValueConverter(ConverterType = typeof(YesNoConverter))] public bool YesNo { get; set; }
		}

		sealed class MinMaxBoolOneRowEntity
		{
			[PrimaryKey] public int   Id           { get; set; }
			[Column    ] public int   CategoryId   { get; set; }
			[Column    ] public bool  Flag         { get; set; }
			[Column    ] public bool? NullableFlag { get; set; }
		}

		sealed class MinMaxComparisonEntity
		{
			[PrimaryKey] public int  Id         { get; set; }
			[Column    ] public int  CategoryId { get; set; }
			[Column    ] public int? Value      { get; set; }
		}

		sealed class MinMaxCompoundEntity
		{
			[PrimaryKey] public int  Id    { get; set; }
			[Column    ] public bool Flag  { get; set; }
			[Column    ] public int? Value { get; set; }
		}

		// uint and char have no overload of their own, and keep their type.
		// The MDB format has no type for the uint column.
		sealed class MinMaxUIntCharEntity
		{
			[PrimaryKey        ] public int  Id         { get; set; }
			[Column            ] public int  CategoryId { get; set; }
			[Column            ] public uint UIntValue  { get; set; }
			[Column(Length = 1)] public char CharValue  { get; set; }
		}

		[Test]
		public void MinMaxUIntAndChar([SupportsAnalyticFunctionsContext(TestProvName.AccessLibRedMdb)] string context)
		{
			MinMaxUIntCharEntity[] data =
			[
				new() { Id = 1, CategoryId = 1, UIntValue = 5, CharValue = 'b' },
				new() { Id = 2, CategoryId = 1, UIntValue = 3, CharValue = 'c' },
				new() { Id = 3, CategoryId = 2, UIntValue = 7, CharValue = 'a' },
			];

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var result =
			(
				from t in table
				orderby t.Id
				select new
				{
					t.Id,
					UIntMin = Sql.Window.Min(t.UIntValue, w => w.PartitionBy(t.CategoryId)),
					UIntMax = Sql.Window.Max(t.UIntValue, w => w.PartitionBy(t.CategoryId)),
					CharMin = Sql.Window.Min(t.CharValue, w => w.PartitionBy(t.CategoryId)),
					CharMax = Sql.Window.Max(t.CharValue, w => w.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			List<uint> uintMin = result
				.Select(r => r.UIntMin)
				.ToList();
			List<uint> uintMax = result
				.Select(r => r.UIntMax)
				.ToList();
			List<char> charMin = result
				.Select(r => r.CharMin)
				.ToList();
			List<char> charMax = result
				.Select(r => r.CharMax)
				.ToList();

			uintMin.ShouldBe([3u, 3u, 7u]);
			uintMax.ShouldBe([5u, 5u, 7u]);
			charMin.ShouldBe(['b', 'b', 'a']);
			charMax.ShouldBe(['c', 'c', 'a']);
		}

		// The comparison runs on the stored values, and the result is read back through the mapping.
		enum MinMaxMappedKind
		{
			[MapValue("B")] First,
			[MapValue("A")] Second,
			[MapValue("C")] Third,
		}

		sealed class MinMaxEnumEntity
		{
			[PrimaryKey                  ] public int               Id           { get; set; }
			[Column                      ] public int               CategoryId   { get; set; }
			[Column(Length = 1), NotNull ] public MinMaxMappedKind  Kind         { get; set; }
			[Column(Length = 1), Nullable] public MinMaxMappedKind? NullableKind { get; set; }
		}

		[Test]
		public void MinMaxMappedEnum([SupportsAnalyticFunctionsContext] string context)
		{
			MinMaxEnumEntity[] data =
			[
				new() { Id = 1, CategoryId = 1, Kind = MinMaxMappedKind.First,  NullableKind = null                    },
				new() { Id = 2, CategoryId = 1, Kind = MinMaxMappedKind.Second, NullableKind = MinMaxMappedKind.Third  },
				new() { Id = 3, CategoryId = 1, Kind = MinMaxMappedKind.Third,  NullableKind = MinMaxMappedKind.First  },
				new() { Id = 4, CategoryId = 2, Kind = MinMaxMappedKind.Third,  NullableKind = null                    },
			];

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var result =
			(
				from t in table
				orderby t.Id
				select new
				{
					t.Id,
					Min         = Sql.Window.Min(t.Kind,         w => w.PartitionBy(t.CategoryId)),
					Max         = Sql.Window.Max(t.Kind,         w => w.PartitionBy(t.CategoryId)),
					NullableMin = Sql.Window.Min(t.NullableKind, w => w.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			// stored order: "A" (Second) < "B" (First) < "C" (Third)
			result
				.Select(r => r.Min)
				.ShouldBe([MinMaxMappedKind.Second, MinMaxMappedKind.Second, MinMaxMappedKind.Second, MinMaxMappedKind.Third]);
			result
				.Select(r => r.Max)
				.ShouldBe([MinMaxMappedKind.Third,  MinMaxMappedKind.Third,  MinMaxMappedKind.Third,  MinMaxMappedKind.Third]);
			result
				.Select(r => r.NullableMin)
				.ShouldBe(new MinMaxMappedKind?[] { MinMaxMappedKind.First, MinMaxMappedKind.First, MinMaxMappedKind.First, null });
		}

		// A bool stored as 'Y'/'N' through a value converter folds on the converted values, not on the raw column.
		sealed class YesNoConverter() : ValueConverter<bool, string>(v => v ? "Y" : "N", v => v == "Y", false);

		// The stored values sort the other way round: "J" (true) < "N" (false).
		sealed class JaNeinConverter() : ValueConverter<bool, string>(v => v ? "J" : "N", v => v == "J", false);

		sealed class MinMaxConvertedBoolEntity
		{
			[PrimaryKey                                                                 ] public int   Id               { get; set; }
			[Column                                                                     ] public int   CategoryId       { get; set; }
			[Column(Length = 1), ValueConverter(ConverterType = typeof(YesNoConverter)) ] public bool  Flag             { get; set; }
			[Column(Length = 1), ValueConverter(ConverterType = typeof(JaNeinConverter))] public bool  Reversed         { get; set; }
			[Column(Length = 1), ValueConverter(ConverterType = typeof(JaNeinConverter))] public bool? NullableReversed { get; set; }
		}

		[Test]
		public void MinMaxConvertedBoolean([SupportsAnalyticFunctionsContext] string context)
		{
			MinMaxConvertedBoolEntity[] data =
			[
				new() { Id = 1, CategoryId = 1, Flag = false, Reversed = false, NullableReversed = false },
				new() { Id = 2, CategoryId = 1, Flag = true,  Reversed = true,  NullableReversed = true  },
				new() { Id = 3, CategoryId = 2, Flag = false, Reversed = false, NullableReversed = null  },
			];

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var result =
			(
				from t in table
				orderby t.Id
				select new
				{
					t.Id,
					Min                 = Sql.Window.Min(t.Flag,             w => w.PartitionBy(t.CategoryId)),
					Max                 = Sql.Window.Max(t.Flag,             w => w.PartitionBy(t.CategoryId)),
					ReversedMin         = Sql.Window.Min(t.Reversed,         w => w.PartitionBy(t.CategoryId)),
					ReversedMax         = Sql.Window.Max(t.Reversed,         w => w.PartitionBy(t.CategoryId)),
					NullableReversedMin = Sql.Window.Min(t.NullableReversed, w => w.PartitionBy(t.CategoryId)),
					NullableReversedMax = Sql.Window.Max(t.NullableReversed, w => w.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			result
				.Select(r => r.Max)
				.ShouldBe([true,  true,  false]);
			result
				.Select(r => r.Min)
				.ShouldBe([false, false, false]);
			result
				.Select(r => r.ReversedMax)
				.ShouldBe([true,  true,  false]);
			result
				.Select(r => r.ReversedMin)
				.ShouldBe([false, false, false]);
			result
				.Select(r => r.NullableReversedMax)
				.ShouldBe(new bool?[] { true,  true,  null });
			result
				.Select(r => r.NullableReversedMin)
				.ShouldBe(new bool?[] { false, false, null });
		}

		// A bool stored in a Char column, written and read through mapping-schema conversions (no value converter).
		sealed class MinMaxCharBoolEntity
		{
			[PrimaryKey                      ] public int  Id         { get; set; }
			[Column                          ] public int  CategoryId { get; set; }
			[Column(DataType = DataType.Char)] public bool Flag       { get; set; }
		}

		[Test]
		public void MinMaxCharBoolean([SupportsAnalyticFunctionsContext] string context)
		{
			var ms = new MappingSchema();

			ms.SetConvertExpression<bool,   DataParameter>(v => DataParameter.Char(null, v ? 'Y' : 'N'));
			ms.SetConvertExpression<char,   bool>(v => v == 'Y');
			ms.SetConvertExpression<string, bool>(v => v.TrimEnd(' ', '\0') == "Y");

			MinMaxCharBoolEntity[] data =
			[
				new() { Id = 1, CategoryId = 1, Flag = false },
				new() { Id = 2, CategoryId = 1, Flag = true  },
				new() { Id = 3, CategoryId = 2, Flag = false },
			];

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(data);

			var result =
			(
				from t in table
				orderby t.Id
				select new
				{
					t.Id,
					Min = Sql.Window.Min(t.Flag, w => w.PartitionBy(t.CategoryId)),
					Max = Sql.Window.Max(t.Flag, w => w.PartitionBy(t.CategoryId)),
				}
			)
			.ToList();

			result
				.Select(r => r.Max)
				.ShouldBe([true,  true,  false]);
			result
				.Select(r => r.Min)
				.ShouldBe([false, false, false]);
		}
	}

}
