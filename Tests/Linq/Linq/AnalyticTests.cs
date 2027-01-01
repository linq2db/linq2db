using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class AnalyticTests : TestBase
	{
		[Test]
		public void ManyFunctions(
			[IncludeDataSources(
				true,
				// native oracle provider crashes with AV
				TestProvName.AllOracleManaged,
				TestProvName.AllOracleDevart,
				TestProvName.AllSqlServer2012Plus,
				TestProvName.AllClickHouse,
				TestProvName.AllPostgreSQL,
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Rank1       = Sql.Ext.Rank().Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ThenBy(c.ChildID).ThenBy(c.ParentID).ToValue(),
						RowNumber   = Sql.Ext.RowNumber().Over().PartitionBy(p.Value1, c.ChildID).OrderByDesc(p.Value1).ThenByDesc(c.ChildID).ThenByDesc(c.ParentID).ToValue(),
						DenseRank   = Sql.Ext.DenseRank().Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						Sum         = Sql.Ext.Sum(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						Avg         = Sql.Ext.Average<double>(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),

						Count1      = Sql.Ext.Count().Over().PartitionBy(p.Value1).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
						Count2      = Sql.Ext.Count(p.ParentID).Over().PartitionBy(p.Value1).OrderBy(p.Value1).ThenBy(c.ChildID).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
						Count4      = Sql.Ext.Count(p.ParentID, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1).OrderBy(p.Value1).ThenByDesc(c.ChildID).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
						Count6      = Sql.Ext.Count(p.ParentID, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1).OrderBy(p.Value1).Rows.Between.UnboundedPreceding.And.ValuePreceding(3).ToValue(),
						Count7      = Sql.Ext.Count(p.ParentID, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1).OrderBy(p.Value1).Range.Between.CurrentRow.And.UnboundedFollowing.ToValue(),
						Count8      = Sql.Ext.Count(p.ParentID, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1).OrderBy(p.Value1, Sql.NullsPosition.None).Rows.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
						Count9      = Sql.Ext.Count(p.ParentID, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1).OrderBy(p.Value1).Range.UnboundedPreceding.ToValue(),
						Count10     = Sql.Ext.Count(p.ParentID, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1).OrderBy(p.Value1).Range.CurrentRow.ToValue(),
						Count11     = Sql.Ext.Count(p.ParentID, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1).OrderBy(p.Value1).Rows.ValuePreceding(1).ToValue(),
						Count12     = Sql.Ext.Count(p.ParentID, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1).OrderByDesc(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
						Count14     = Sql.Ext.Count().Over().ToValue(),

						LongCount1  = Sql.Ext.LongCount().Over().PartitionBy(p.Value1).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
						LongCount2  = Sql.Ext.LongCount(p.ParentID).Over().PartitionBy(p.Value1).OrderBy(p.Value1).ThenBy(c.ChildID).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
						LongCount4  = Sql.Ext.LongCount(p.ParentID, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1).OrderBy(p.Value1).ThenByDesc(c.ChildID).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
						LongCount6  = Sql.Ext.LongCount(p.ParentID, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1).OrderBy(p.Value1).Rows.Between.UnboundedPreceding.And.ValuePreceding(3).ToValue(),
						LongCount7  = Sql.Ext.LongCount(p.ParentID, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1).OrderBy(p.Value1).Range.Between.CurrentRow.And.UnboundedFollowing.ToValue(),
						LongCount8  = Sql.Ext.LongCount(p.ParentID, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1).OrderBy(p.Value1, Sql.NullsPosition.None).Rows.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
						LongCount9  = Sql.Ext.LongCount(p.ParentID, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1).OrderBy(p.Value1).Range.UnboundedPreceding.ToValue(),
						LongCount10 = Sql.Ext.LongCount(p.ParentID, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1).OrderBy(p.Value1).Range.CurrentRow.ToValue(),
						LongCount11 = Sql.Ext.LongCount(p.ParentID, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1).OrderBy(p.Value1).Rows.ValuePreceding(1).ToValue(),
						LongCount12 = Sql.Ext.LongCount(p.ParentID, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1).OrderByDesc(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
						LongCount14 = Sql.Ext.LongCount().Over().ToValue(),

						Combination = Sql.Ext.Rank().Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ThenBy(c.ChildID).ToValue() +
									  Sql.Sqrt(Sql.Ext.DenseRank().Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue()) +
									  Sql.Ext.Count(p.ParentID, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue() +
									  Sql.Ext.Count().Over().ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);
		}

		[Test]
		public void TestSubqueryOptimization(
			[IncludeDataSources(
				true,
				TestProvName.AllOracle,
				TestProvName.AllSqlServer2012Plus,
				TestProvName.AllClickHouse,
				TestProvName.AllPostgreSQL,
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var subq =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Rank      = Sql.Ext.Rank().Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ThenBy(c.ChildID).ThenBy(c.ParentID).ToValue(),
						RowNumber = Sql.Ext.RowNumber().Over().PartitionBy(p.Value1, c.ChildID).OrderByDesc(p.Value1).ThenBy(c.ChildID).ThenByDesc(c.ParentID).ToValue(),
						DenseRank = Sql.Ext.DenseRank().Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
					};

			var q = from sq in subq
					where sq.Rank > 0
					select sq;

			var res = q.ToList();
			Assert.That(res, Is.Not.Empty);
		}

		[Test]
		public void TestFunctionsInSubquery(
			[IncludeDataSources(
				true,
				TestProvName.AllOracle,
				TestProvName.AllSqlServer2012Plus,
				TestProvName.AllClickHouse,
				TestProvName.AllPostgreSQL,
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var subq =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					let groupId = Sql.Ext.RowNumber().Over().PartitionBy(p.Value1, c.ChildID).OrderByDesc(p.Value1).ThenBy(c.ChildID).ThenByDesc(c.ParentID).ToValue()
					select new
					{
						Sum = Sql.Ext.Sum(groupId).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ThenBy(c.ChildID).ThenBy(c.ParentID).ToValue(),
					};

			var q = from sq in subq
					where sq.Sum > 0
					select sq;

			_ = q.ToList();
		}

		[Test]
		public void TestAvg([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						Average         = g.Average(a => a.ChildID),
						AverageNone     = g.Average(a => a.ChildID, Sql.AggregateModifier.None),
						AverageAll      = g.Average(a => a.ChildID, Sql.AggregateModifier.All),
						AverageDistinct = g.Average(a => a.ChildID, Sql.AggregateModifier.Distinct)
					};

			var res = qg.ToArray();
			Assert.That(res, Is.Not.Empty);

			db.Child.Average(c => c.ParentID);
			db.Child.Average(c => c.ParentID, Sql.AggregateModifier.All);
			db.Child.Average(c => c.ParentID, Sql.AggregateModifier.Distinct);
		}

		[Test]
		public void TestAvgOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						AvgNoOrder          = Sql.Ext.Average<double>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),
						AvgRange            = Sql.Ext.Average<double>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).Range.Between.ValuePreceding(0).And.ValueFollowing(1).ToValue(),
						AvgRangeNoModifier  = Sql.Ext.Average<double>(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).Range.Between.ValuePreceding(0).And.ValueFollowing(1).ToValue(),

						// Testing conversion. Average may fail with Overflow error

						AvgD1      = Sql.Ext.Average<decimal>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgD2      = Sql.Ext.Average<decimal>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgD3      = Sql.Ext.Average<decimal>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgD4      = Sql.Ext.Average<decimal>(p.Value1, Sql.AggregateModifier.All).Over().ToValue(),

						AvgDN1     = Sql.Ext.Average<decimal?>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgDN2     = Sql.Ext.Average<decimal?>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgDN3     = Sql.Ext.Average<decimal?>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgDN4     = Sql.Ext.Average<decimal?>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						AvgIN1     = Sql.Ext.Average<int?>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgIN2     = Sql.Ext.Average<int?>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgIN3     = Sql.Ext.Average<int?>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgIN4     = Sql.Ext.Average<int?>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						AvgI1      = Sql.Ext.Average<int>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgI2      = Sql.Ext.Average<int>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgI3      = Sql.Ext.Average<int>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgI4      = Sql.Ext.Average<int>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						AvgL1      = Sql.Ext.Average<long>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgL2      = Sql.Ext.Average<long>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgL3      = Sql.Ext.Average<long>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgL4      = Sql.Ext.Average<long>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						AvgLN1     = Sql.Ext.Average<long?>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgLN2     = Sql.Ext.Average<long?>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgLN3     = Sql.Ext.Average<long?>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgLN4     = Sql.Ext.Average<long?>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						AvgF1      = Sql.Ext.Average<float>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgF2      = Sql.Ext.Average<float>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgF3      = Sql.Ext.Average<float>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgF4      = Sql.Ext.Average<float>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						AvgFN1     = Sql.Ext.Average<float?>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgFN2     = Sql.Ext.Average<float?>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgFN3     = Sql.Ext.Average<float?>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgFN4     = Sql.Ext.Average<float?>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						AvgDO1     = Sql.Ext.Average<double>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgDO2     = Sql.Ext.Average<double>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgDO3     = Sql.Ext.Average<double>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgDO4     = Sql.Ext.Average<double>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						AvgDON1    = Sql.Ext.Average<double?>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgDON2    = Sql.Ext.Average<double?>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgDON3    = Sql.Ext.Average<double?>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgDON4    = Sql.Ext.Average<double?>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						// modifications

						AvgAll       = Sql.Ext.Average<long?>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
						AvgNone      = Sql.Ext.Average<long?>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.ValueFollowing(1).ToValue(),
						AvgDistinct1 = Sql.Ext.Average<long?>(p.Value1, Sql.AggregateModifier.Distinct).Over().ToValue(),
						AvgDistinct2 = Sql.Ext.Average<long?>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),

					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);
		}

		[Test]
		public void TestCorrOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllClickHouse)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						// type conversion tests
						Corr1    = Sql.Ext.Corr<decimal>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Corr2    = Sql.Ext.Corr<decimal?>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Corr3    = Sql.Ext.Corr<float>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Corr4    = Sql.Ext.Corr<int>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),

						// variations
						CorrSimple           = Sql.Ext.Corr<decimal>(p.Value1, c.ChildID).Over().ToValue(),
						CorrWithOrder        = Sql.Ext.Corr<decimal>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						CorrPartitionNoOrder = Sql.Ext.Corr<decimal>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						CorrWithoutPartition = Sql.Ext.Corr<decimal>(p.Value1, c.ChildID).Over().OrderBy(p.Value1).ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						Corr = g.Corr(c => c.ParentID, c => c.ChildID),
					};

			var resg = qg.ToArray();
			Assert.That(resg, Is.Not.Empty);

			db.Child.Corr(c => c.ParentID, c => c.ChildID);
		}

		[Test]
		public void TestCountOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Count1    = Sql.Ext.Count().Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Count2    = Sql.Ext.Count(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Count3    = Sql.Ext.Count(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Count4    = Sql.Ext.Count(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Count5    = Sql.Ext.Count(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),

						Count11   = Sql.Ext.Count().Over().ToValue(),
						Count12   = Sql.Ext.Count(p.Value1).Over().ToValue(),
						Count13   = Sql.Ext.Count(p.Value1, Sql.AggregateModifier.All).Over().ToValue(),
						Count14   = Sql.Ext.Count(p.Value1, Sql.AggregateModifier.Distinct).Over().ToValue(),
						Count15   = Sql.Ext.Count(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						Count21   = Sql.Ext.Count(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);
		}

		[Test]
		public void TestCount([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						Count         = g.Count(),
						CountMember   = g.CountExt(a => a.ChildID),
						CountNone     = g.CountExt(a => a.ChildID, Sql.AggregateModifier.None),
						CountAll      = g.CountExt(a => a.ChildID, Sql.AggregateModifier.All),
						CountDistinct = g.CountExt(a => a.ChildID, Sql.AggregateModifier.Distinct)
					};

			var res = qg.ToArray();
			Assert.That(res, Is.Not.Empty);

			db.Child.Count();
			db.Child.CountExt(c => c.ParentID);
			db.Child.CountExt(c => c.ParentID, Sql.AggregateModifier.All);
			db.Child.CountExt(c => c.ParentID, Sql.AggregateModifier.Distinct);
		}

		[Test]
		public void TestCovarPopOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						CovarPop1    = Sql.Ext.CovarPop(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						CovarPop2    = Sql.Ext.CovarPop(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						CovarPop3    = Sql.Ext.CovarPop(p.Value1, c.ChildID).Over().ToValue(),

						CovarPop4    = Sql.Ext.CovarPop(p.Value1, c.ChildID).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						CovarPop = g.CovarPop(c => c.ParentID, c => c.ChildID),
					};

			var resg = qg.ToArray();
			Assert.That(resg, Is.Not.Empty);

			db.Child.CovarPop(c => c.ParentID, c => c.ChildID);
		}

		[Test]
		public void TestCovarSampOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						CovarSamp1    = Sql.Ext.CovarSamp(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						CovarSamp2    = Sql.Ext.CovarSamp(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						CovarSamp3    = Sql.Ext.CovarSamp(p.Value1, c.ChildID).Over().ToValue(),

						CovarSamp4   = Sql.Ext.CovarSamp(p.Value1, c.ChildID).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						CovarSamp = g.CovarSamp(c => c.ParentID, c => c.ChildID),
					};

			var resg = qg.ToArray();
			Assert.That(resg, Is.Not.Empty);

			db.Child.CovarSamp(c => c.ParentID, c => c.ChildID);
		}

		[Test]
		public void TestCumeDistOracle([IncludeDataSources(true, TestProvName.AllOracle)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						CumeDist1     = Sql.Ext.CumeDist<decimal>().Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						CumeDist2     = Sql.Ext.CumeDist<decimal>().Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};
			Assert.That(q.ToArray(), Is.Not.Empty);

			var q2 =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						CumeDist1     = Sql.Ext.CumeDist<decimal>(1, 2).WithinGroup.OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
						CumeDist2     = Sql.Ext.CumeDist<decimal>(2, 3).WithinGroup.OrderByDesc(p.Value1).ThenBy(c.ChildID).ToValue(),
					};
			Assert.That(q2.ToArray(), Is.Not.Empty);
		}

		[Test]
		public void TestDenseRankOracle([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						DenseRank1     = Sql.Ext.DenseRank().Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						DenseRank2     = Sql.Ext.DenseRank().Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};
			Assert.That(q.ToArray(), Is.Not.Empty);

			var q2 =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						DenseRank1     = Sql.Ext.DenseRank(1, 2).WithinGroup.OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};
			Assert.That(q2.ToArray(), Is.Not.Empty);
		}

		[Test]
		public void TestDenseRankOracleSorting([IncludeDataSources(false, TestProvName.AllOracle)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						DenseRank1     = Sql.Ext.DenseRank(1, 2).WithinGroup.OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};
			using (Assert.EnterMultipleScope())
			{
				Assert.That(q.ToArray(), Is.Not.Empty);

				Assert.That(db.LastQuery, Does.Contain("(ORDER BY p.\"Value1\", c_1.\"ChildID\" DESC)"));
			}
		}

		[Test]
		public void TestRowNumberOracleSorting([IncludeDataSources(false, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)] string context)
		{
			using var db = (TestDataConnection)GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						DenseRank1     = Sql.Ext.RowNumber().Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ThenBy(p.ParentID).ToValue(),
					};
			Assert.That(q.ToArray(), Is.Not.Empty);

			if (context.IsAnyOf(TestProvName.AllOracle))
				Assert.That(db.LastQuery, Does.Contain("(ORDER BY p.\"Value1\", c_1.\"ChildID\" DESC, p.\"ParentID\")"));
			else if (context.IsAnyOf(TestProvName.AllClickHouse, TestProvName.AllDuckDB))
				Assert.That(db.LastQuery, Does.Contain("ROW_NUMBER() OVER (ORDER BY p.Value1, c_1.ChildID DESC, p.ParentID)"));
			else
				Assert.Fail("Missing assertion");
		}

		[Test, QueryCacheTest]
		public void TestFirstValueOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllDuckDB, TestProvName.AllPostgreSQL19Plus)] string context, [Values(Sql.Nulls.Ignore, Sql.Nulls.None)] Sql.Nulls nulls, [Values(1, 2)]int iteration)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						FirstValue1     = Sql.Ext.FirstValue(p.Value1, nulls).Over().ToValue(),
						FirstValue2     = Sql.Ext.FirstValue(p.Value1, Sql.Nulls.None).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						FirstValue3     = Sql.Ext.FirstValue(p.Value1, nulls).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						FirstValue4     = Sql.Ext.FirstValue(p.Value1, Sql.Nulls.Respect).Over().OrderBy(p.Value1).ToValue(),
						FirstValue5     = Sql.Ext.FirstValue(p.Value1, Sql.Nulls.Respect).Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};

			var save = q.GetCacheMissCount();
			Assert.That(q.ToArray(), Is.Not.Empty);

			if (iteration > 1)
				q.GetCacheMissCount().ShouldBe(save);
		}

		[Test]
		public void TestLastValueOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllDuckDB, TestProvName.AllPostgreSQL19Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						LastValue1     = Sql.Ext.LastValue(p.Value1, Sql.Nulls.Ignore).Over().ToValue(),
						LastValue2     = Sql.Ext.LastValue(p.Value1, Sql.Nulls.None).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						LastValue3     = Sql.Ext.LastValue(p.Value1, Sql.Nulls.Respect).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						LastValue4     = Sql.Ext.LastValue(p.Value1, Sql.Nulls.Respect).Over().OrderBy(p.Value1).ToValue(),
						LastValue5     = Sql.Ext.LastValue(p.Value1, Sql.Nulls.Respect).Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};
			Assert.That(q.ToArray(), Is.Not.Empty);
		}

		[Test]
		public void TestLagOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllDuckDB, TestProvName.AllPostgreSQL19Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Lag1     = Sql.Ext.Lag(p.Value1, Sql.Nulls.Respect, 1, 0).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						Lag2     = Sql.Ext.Lag(p.Value1, Sql.Nulls.Ignore, 1, 0).Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
						Lag3     = Sql.Ext.Lag(p.Value1, Sql.Nulls.None, 1, 0).Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
						Lag4     = Sql.Ext.Lag(p.Value1, Sql.Nulls.Ignore).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
					};
			Assert.That(q.ToArray(), Is.Not.Empty);
		}

		[Test]
		public void TestLeadOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllDuckDB, TestProvName.AllPostgreSQL19Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Lead1     = Sql.Ext.Lead(p.Value1, Sql.Nulls.Ignore).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						Lead2     = Sql.Ext.Lead(p.Value1, Sql.Nulls.Respect).Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
						Lead3     = Sql.Ext.Lead(p.Value1, Sql.Nulls.None).Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
						Lead4     = Sql.Ext.Lead(p.Value1, Sql.Nulls.Respect, 1, null).Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
						Lead5     = Sql.Ext.Lead(p.Value1, Sql.Nulls.Respect, 1, c.ChildID).Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};
			Assert.That(q.ToArray(), Is.Not.Empty);
		}

		[Test]
		public void TestListAggOracle([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						ListAgg1  = Sql.Ext.ListAgg(c.ChildID).WithinGroup.OrderBy(p.Value1).ThenBy(p.ParentTest!.Value1).ThenByDesc(c.ParentID).ToValue(),
						ListAgg2  = Sql.Ext.ListAgg(c.ChildID).WithinGroup.OrderBy(p.Value1, Sql.NullsPosition.Last).ThenByDesc(c.ParentID, Sql.NullsPosition.First).ToValue(),
						ListAgg3  = Sql.Ext.ListAgg(c.ChildID).WithinGroup.OrderBy(p.Value1, Sql.NullsPosition.First).ThenBy(c.ParentID).ThenBy(c.ParentID, Sql.NullsPosition.First).ToValue(),
						ListAgg4  = Sql.Ext.ListAgg(c.ChildID).WithinGroup.OrderByDesc(p.Value1).ThenBy(p.ParentTest.Value1).ThenByDesc(c.ParentID).ToValue(),
						ListAgg5  = Sql.Ext.ListAgg(c.ChildID).WithinGroup.OrderByDesc(p.Value1, Sql.NullsPosition.None).ThenBy(p.ParentTest.Value1).ThenByDesc(c.ParentID).ToValue(),

						ListAgg6  = Sql.Ext.ListAgg(c.ChildID, "..").WithinGroup.OrderByDesc(p.Value1, Sql.NullsPosition.None).ThenBy(p.ParentTest.Value1).ThenByDesc(c.ParentID).ToValue(),
					};

			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);
		}

		[Test]
		public void TestMaxOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Max1   = Sql.Ext.Max(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Max2   = Sql.Ext.Max(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Max3   = Sql.Ext.Max(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Max4   = Sql.Ext.Max(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),

						Max5   = Sql.Ext.Max(p.Value1).Over().ToValue(),
						Max6   = Sql.Ext.Max(p.Value1, Sql.AggregateModifier.All).Over().ToValue(),
						Max7   = Sql.Ext.Max(p.Value1, Sql.AggregateModifier.Distinct).Over().ToValue(),
						Max8   = Sql.Ext.Max(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),
						Max9   = Sql.Ext.Max(p.Value1, Sql.AggregateModifier.None).Over().OrderBy(p.Value1).ToValue(),

						Max10  = Sql.Ext.Max(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var q2 =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Max11  = Sql.Ext.Max(p.Value1, Sql.AggregateModifier.All).ToValue(),
					};
			var res2 = q2.ToArray();
			Assert.That(res2, Is.Not.Empty);
		}

		[Test]
		public void TestMax([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllSqlServer, TestProvName.AllClickHouse, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						Max         = g.Max(a => a.ChildID),
						MaxNone     = g.Max(a => a.ChildID, Sql.AggregateModifier.None),
						MaxAll      = g.Max(a => a.ChildID, Sql.AggregateModifier.All),
						MaxDistinct = g.Max(a => a.ChildID, Sql.AggregateModifier.Distinct)
					};

			var res = qg.ToArray();
			Assert.That(res, Is.Not.Empty);

			db.Child.Max(c => c.ParentID);
			db.Child.Max(c => c.ParentID, Sql.AggregateModifier.All);
			db.Child.Max(c => c.ParentID, Sql.AggregateModifier.Distinct);
		}

		[Test]
		public void TestMedianOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Median1 = Sql.Ext.Median(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Median2 = Sql.Ext.Median(p.Value1).Over().ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						Median = g.Median(c => c.ParentID),
					};

			var resg = qg.ToArray();
			Assert.That(resg, Is.Not.Empty);

			db.Child.Median(c => c.ParentID);
		}

		[Test]
		public void TestMinOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Min1   = Sql.Ext.Min(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Min2   = Sql.Ext.Min(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Min3   = Sql.Ext.Min(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Min4   = Sql.Ext.Min(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),

						Min5   = Sql.Ext.Min(p.Value1).Over().ToValue(),
						Min6   = Sql.Ext.Min(p.Value1, Sql.AggregateModifier.All).Over().ToValue(),
						Min7   = Sql.Ext.Min(p.Value1, Sql.AggregateModifier.Distinct).Over().ToValue(),
						Min8   = Sql.Ext.Min(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),
						Min9   = Sql.Ext.Min(p.Value1, Sql.AggregateModifier.None).Over().OrderBy(p.Value1).ToValue(),

						Min10  = Sql.Ext.Min(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);
		}

		[Test]
		public void TestMin([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllSqlServer, TestProvName.AllClickHouse, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						Min         = g.Min(a => a.ChildID),
						MinNone     = g.Min(a => a.ChildID, Sql.AggregateModifier.None),
						MinAll      = g.Min(a => a.ChildID, Sql.AggregateModifier.All),
						MinDistinct = g.Min(a => a.ChildID, Sql.AggregateModifier.Distinct)
					};

			var res = qg.ToArray();
			Assert.That(res, Is.Not.Empty);

			db.Child.Min(c => c.ParentID);
			db.Child.Min(c => c.ParentID, Sql.AggregateModifier.All);
			db.Child.Min(c => c.ParentID, Sql.AggregateModifier.Distinct);
		}

		[Test]
		public void TestNthValueOracle([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						NthValue1   = Sql.Ext.NthValue(c.ChildID, 1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						NthValue2   = Sql.Ext.NthValue(c.ChildID, p.ParentID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),

						NthValue21  = Sql.Ext.NthValue(c.ChildID, 1, Sql.From.First, Sql.Nulls.Respect).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						NthValue22  = Sql.Ext.NthValue(c.ChildID, p.ParentID, Sql.From.Last, Sql.Nulls.Ignore).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						NthValue23  = Sql.Ext.NthValue(c.ChildID, p.ParentID, Sql.From.None, Sql.Nulls.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),

						NthValue5   = Sql.Ext.NthValue(c.ChildID, 1).Over().ToValue(),
						NthValue9   = Sql.Ext.NthValue(c.ChildID, 1).Over().OrderBy(p.Value1).ToValue(),

						NthValue10  = Sql.Ext.NthValue(c.ChildID, 1).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);
		}

		// Regression: a legacy Sql.Ext NthValue FROM LAST modifier must survive conversion to the Sql.Window
		// pipeline. It was previously discarded (the converter skipped Sql.From), so NTH_VALUE(...) FROM LAST
		// silently emitted without FROM LAST and returned the value counted from the first row instead of the last.
		[Test]
		public void TestNthValueOracleFromLast([IncludeDataSources(TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select Sql.Ext.NthValue(c.ChildID, p.ParentID, Sql.From.Last, Sql.Nulls.Ignore).Over().PartitionBy(p.Value1, c.ChildID).ToValue();

			var sql = q.ToSqlQuery().Sql;
			sql.ShouldContain("FROM LAST");
			sql.ShouldContain("IGNORE NULLS");

			q.ToArray();
		}

		[Test]
		public void TestNTileOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						NTile1     = Sql.Ext.NTile(p.Value1!.Value).Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						NTile2     = Sql.Ext.NTile(1).Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),

					};
			Assert.That(q.ToArray(), Is.Not.Empty);
		}

		[Table]
		sealed class NTileArgumentRow
		{
			[PrimaryKey] public int   Id              { get; set; }
			[Column]     public long  LongBuckets     { get; set; }
			[Column]     public int?  NullableBuckets { get; set; }
			[Column]     public short ShortBuckets    { get; set; }
		}

		// Sql.Ext.NTile is generic over its argument, Sql.Window.NTile accepts only int.
		// SQLite and DuckDB take any integer or text; PostgreSQL has no ntile(bigint), ClickHouse refuses a signed argument.
		[Test]
		public void NTileArgumentOfAnyType([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			var data = Enumerable
				.Range(1, 3)
				.Select(id => new NTileArgumentRow { Id = id, LongBuckets = 2, NullableBuckets = 2, ShortBuckets = 2 })
				.ToArray();

			long longBuckets     = 2;
			int? nullableBuckets = 2;

			// Truncated to int it is 2 and gives different buckets.
			var beyondInt = 0x1_0000_0002L;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					LongConstant     = Sql.Ext
						.NTile(2L)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					LongCaptured     = Sql.Ext
						.NTile(longBuckets)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					NullableCaptured = Sql.Ext
						.NTile(nullableBuckets)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					BeyondInt        = Sql.Ext
						.NTile(beyondInt)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					LongColumn       = Sql.Ext
						.NTile(t.LongBuckets)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					NullableColumn   = Sql.Ext
						.NTile(t.NullableBuckets)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					ShortColumn      = Sql.Ext
						.NTile(t.ShortBuckets)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					StringConstant   = Sql.Ext
						.NTile("2")
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					BoxedConstant    = Sql.Ext
						.NTile((object)2)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					BoxedNullable    = Sql.Ext
						.NTile((object)t.NullableBuckets!)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					BoxedShort       = Sql.Ext
						.NTile((object)t.ShortBuckets)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
				};

			var rows = query.ToArray();

			rows
				.Select(r => r.LongConstant)
				.ShouldBe([1L, 1L, 2L]);

			rows
				.Select(r => r.LongCaptured)
				.ShouldBe([1L, 1L, 2L]);

			rows
				.Select(r => r.NullableCaptured)
				.ShouldBe([1, 1, 2]);

			rows
				.Select(r => r.BeyondInt)
				.ShouldBe([1L, 2L, 3L]);

			rows
				.Select(r => r.LongColumn)
				.ShouldBe([1L, 1L, 2L]);

			rows
				.Select(r => r.NullableColumn)
				.ShouldBe([1, 1, 2]);

			rows
				.Select(r => r.ShortColumn)
				.ShouldBe([(short)1, (short)1, (short)2]);

			rows
				.Select(r => r.StringConstant)
				.ShouldBe(["1", "1", "2"]);

			// Over object the result is long whatever the argument is.
			rows
				.Select(r => (long)r.BoxedConstant)
				.ShouldBe([1L, 1L, 2L]);

			rows
				.Select(r => (long)r.BoxedNullable)
				.ShouldBe([1L, 1L, 2L]);

			rows
				.Select(r => (long)r.BoxedShort)
				.ShouldBe([1L, 1L, 2L]);

			// The argument reaches the server as is.
			var sql = query.ToSqlQuery().Sql;

			sql.ShouldNotContain("CAST");
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_NTile)]
		[ThrowsForProvider("ClickHouse.Driver.ClickHouseServerException", ProviderName.ClickHouseDriver, ErrorMessage = "argument type must be an unsigned integer")]
		[ThrowsForProvider("MySqlConnector.MySqlException", ProviderName.ClickHouseMySql, ErrorMessage = "argument type must be an unsigned integer")]
		[ThrowsForProvider("Octonica.ClickHouseClient.Exceptions.ClickHouseServerException", ProviderName.ClickHouseOctonica, ErrorMessage = "argument type must be an unsigned integer")]
		public void LegacyAnalytic_NTileOverLongAndShort([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					Long  = Sql.Ext
						.NTile(3L)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					Short = Sql.Ext
						.NTile((short)3)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
				};

			var rows = query.ToArray();

			// The first buckets take the rows left over.
			var expected = data
				.Select((_, i) => i)
				.GroupBy(i => i % 3)
				.SelectMany(g => g.Select(_ => (long)g.Key + 1))
				.OrderBy(n => n)
				.ToArray();

			rows
				.Select(r => r.Long)
				.ShouldBe(expected);

			rows
				.Select(r => (long)r.Short)
				.ShouldBe(expected);
		}

		[Table]
		sealed class BoxedValueRow
		{
			[PrimaryKey] public int  Id            { get; set; }
			[Column]     public int  Value         { get; set; }
			[Column]     public int? NullableValue { get; set; }
			[Column]     public long LongValue     { get; set; }
			[Column]     public char Letter        { get; set; } = 'a';
		}

		// With T = object the result can be NULL even over a non-nullable column.
		// Other providers refuse a part of the query: a ROWS frame, NTH_VALUE or a default. ClickHouse gives 0 instead of NULL.
		[Test]
		public void ValueFunctionsOverObject([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			var data = Enumerable
				.Range(1, 3)
				.Select(id => new BoxedValueRow { Id = id, Value = id * 10, NullableValue = id * 10 })
				.ToArray();

			var    longDefault   = 7L;
			object objectDefault = 7L;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					Lag                = Sql.Ext
						.Lag((object)t.Value, 1)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					Lead               = Sql.Ext
						.Lead((object)t.Value, 1)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					LagNullDefault     = Sql.Ext
						.Lag((object?)t.Value, 1, null)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					LagNullableAndInt  = Sql.Ext
						.Lag((object?)t.NullableValue, 1, 0)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					LeadNullableAndInt = Sql.Ext
						.Lead((object?)t.NullableValue, 1, 0)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					LagIntAndLong      = Sql.Ext
						.Lag((object)t.Value, 1, longDefault)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					LagObjectVariable  = Sql.Ext
						.Lag((object)t.Value, 1, objectDefault)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					FirstValue         = Sql.Ext
						.FirstValue((object)t.Value, Sql.Nulls.None)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.Between
						.ValuePreceding(2)
						.And
						.ValuePreceding(1)
						.ToValue(),
					LastValue          = Sql.Ext
						.LastValue((object)t.Value, Sql.Nulls.None)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.Between
						.ValuePreceding(2)
						.And
						.ValuePreceding(1)
						.ToValue(),
					NthValue           = Sql.Ext
						.NthValue((object)t.Value, 2)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					Max                = Sql.Ext
						.Max((object)t.Value)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.Between
						.ValuePreceding(2)
						.And
						.ValuePreceding(1)
						.ToValue(),
					Sum                = Sql.Ext
						.Sum((object)t.Value)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.Between
						.ValuePreceding(2)
						.And
						.ValuePreceding(1)
						.ToValue(),
				};

			var rows = query.ToArray();

			rows
				.Select(r => r.Lag)
				.ShouldBe([null, 10, 20]);

			rows
				.Select(r => r.Lead)
				.ShouldBe([20, 30, null]);

			rows
				.Select(r => r.LagNullDefault)
				.ShouldBe([null, 10, 20]);

			rows
				.Select(r => r.LagNullableAndInt)
				.ShouldBe([0, 10, 20]);

			rows
				.Select(r => r.LeadNullableAndInt)
				.ShouldBe([20, 30, 0]);

			rows
				.Select(r => Convert.ToInt64(r.LagIntAndLong))
				.ShouldBe([7L, 10L, 20L]);

			rows
				.Select(r => Convert.ToInt64(r.LagObjectVariable))
				.ShouldBe([7L, 10L, 20L]);

			rows
				.Select(r => r.FirstValue)
				.ShouldBe([null, 10, 10]);

			rows
				.Select(r => r.LastValue)
				.ShouldBe([null, 10, 20]);

			rows
				.Select(r => r.NthValue)
				.ShouldBe([null, 20, 20]);

			rows
				.Select(r => r.Max)
				.ShouldBe([null, 10, 20]);

			rows
				.Select(r => r.Sum)
				.ShouldBe([null, 10, 30]);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void LegacyAnalytic_LagLeadOverObject([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					Lag  = Sql.Ext
						.Lag((object)t.IntValue, 1)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					Lead = Sql.Ext
						.Lead((object)t.IntValue, 1)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
				};

			var rows = query.ToArray();

			var ints = data
				.OrderBy(r => r.Id)
				.Select(r => (object?)r.IntValue)
				.ToArray();

			// ClickHouse returns the default of a column that is not Nullable.
			object? missing = context.IsAnyOf(TestProvName.AllClickHouse) ? 0 : null;

			rows
				.Select(r => r.Lag)
				.ShouldBe([missing, .. ints.Take(ints.Length - 1)]);

			rows
				.Select(r => r.Lead)
				.ShouldBe([.. ints.Skip(1), missing]);
		}

		// Passed as object, the default can have another type than the value.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Ydb, TestProvName.AllMariaDB, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLagDefault)]
		public void LegacyAnalytic_LagLeadDefaultOfAnotherNumberType([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			// Truncated to int it is 2.
			var beyondInt = 0x1_0000_0002L;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					LagLong     = Sql.Ext
						.Lag((object)t.IntValue, 1, (object)beyondInt)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					LeadLong    = Sql.Ext
						.Lead((object)t.IntValue, 1, (object)beyondInt)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					LagDecimal  = Sql.Ext
						.Lag((object)t.IntValue, 1, (object)1.5m)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					LeadDecimal = Sql.Ext
						.Lead((object)t.IntValue, 1, (object)1.5m)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
				};

			var rows = query.ToArray();

			var ints = data
				.OrderBy(r => r.Id)
				.Select(r => r.IntValue)
				.ToArray();

			rows
				.Select(r => Convert.ToInt64(r.LagLong))
				.ShouldBe([beyondInt, .. ints.Take(ints.Length - 1)]);

			rows
				.Select(r => Convert.ToInt64(r.LeadLong))
				.ShouldBe([.. ints.Skip(1), beyondInt]);

			rows
				.Select(r => Convert.ToDecimal(r.LagDecimal))
				.ShouldBe([1.5m, .. ints.Take(ints.Length - 1)]);

			rows
				.Select(r => Convert.ToDecimal(r.LeadDecimal))
				.ShouldBe([.. ints.Skip(1), 1.5m]);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Ydb, TestProvName.AllMariaDB, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLagDefault)]
		[ActiveIssue(Configurations = [TestProvName.AllPostgreSQL12Minus, ProviderName.PostgreSQL13], ErrorTypeName = "Npgsql.PostgresException", ErrorMessage = "function lag(numeric, integer, integer) does not exist",
			Details = "no-issue: PostgreSQL before 14 needs one type for the value and the default, and the literal 0 is an integer there. Sql.Window.Lag(t.DecimalValue, 1, 0m) fails the same way.")]
		public void LegacyAnalytic_LagLeadDefaultOfNarrowerType([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					Lag  = Sql.Ext
						.Lag((object)t.DecimalValue, 1, (object)0)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					Lead = Sql.Ext
						.Lead((object)t.DecimalValue, 1, (object)0)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
				};

			var rows = query.ToArray();

			var decimals = data
				.OrderBy(r => r.Id)
				.Select(r => r.DecimalValue)
				.ToArray();

			rows
				.Select(r => Convert.ToDecimal(r.Lag))
				.ShouldBe([0m, .. decimals.Take(decimals.Length - 1)]);

			rows
				.Select(r => Convert.ToDecimal(r.Lead))
				.ShouldBe([.. decimals.Skip(1), 0m]);
		}

		// The values do not fit the type of the other argument: 16777217 is not a float, the unsigned defaults are not an int.
		// The ulong default overflows DECIMAL(18, 10) on SQL Server, DB2 and Firebird, PostgreSQL refuses the letter with a number,
		// MariaDB and YDB refuse every default.
		[Test]
		public void LagLeadDefaultNeedsAWiderType([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			BoxedValueRow[] data =
			[
				new() { Id = 1, Value = 16777217, LongValue = 0x1_0000_0002L, Letter = 'a' },
				new() { Id = 2, Value = 20,       LongValue = 20,             Letter = 'b' },
			];

			var intDefault   = 7;
			var uintDefault  = 4000000000U;
			var ulongDefault = 5000000000UL;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					Float      = Sql.Ext
						.Lag((object)t.Value, 1, (object)1.5f)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					UInt       = Sql.Ext
						.Lag((object)t.Value, 1, (object)uintDefault)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					ULong      = Sql.Ext
						.Lag((object)t.Value, 1, (object)ulongDefault)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					LongAndInt = Sql.Ext
						.Lag((object)t.LongValue, 1, (object)intDefault)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
					Letter     = Sql.Ext
						.Lead((object)t.Letter, 1, (object)7)
						.Over()
						.OrderBy(t.Id)
						.ToValue(),
				};

			var rows = query.ToArray();

			rows
				.Select(r => Convert.ToDouble(r.Float))
				.ShouldBe([1.5, 16777217]);

			rows
				.Select(r => Convert.ToInt64(r.UInt))
				.ShouldBe([4000000000L, 16777217L]);

			rows
				.Select(r => Convert.ToDecimal(r.ULong))
				.ShouldBe([5000000000m, 16777217m]);

			rows
				.Select(r => Convert.ToInt64(r.LongAndInt))
				.ShouldBe([7L, 0x1_0000_0002L]);

			// char is not a number for the database, so the letter comes back as it is
			rows[0].Letter.ShouldBe('b');
		}

		[Test]
		public void TestPercentileContOracle([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						PercentileCont1  = Sql.Ext.PercentileCont<double>(0.5).WithinGroup.OrderBy(p.Value1).Over().PartitionBy(p.Value1, p.ParentID).ToValue(),
					};

			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var q2 =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						PercentileCont1  = Sql.Ext.PercentileCont<double>(0.5).WithinGroup.OrderByDesc(p.Value1).ToValue(),
						PercentileCont2  = Sql.Ext.PercentileCont<double>(1).WithinGroup.OrderByDesc(p.Value1).ToValue(),
					};

			var res2 = q2.ToArray();
			Assert.That(res2, Is.Not.Empty);
		}

		[Test]
		public void TestPercentileDiscOracle([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						PercentileDisc1  = Sql.Ext.PercentileDisc<double>(0.5).WithinGroup.OrderBy(p.Value1).Over().PartitionBy(p.Value1, p.ParentID).ToValue(),
					};

			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var q2 =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						PercentileDisc1  = Sql.Ext.PercentileDisc<double>(0.5).WithinGroup.OrderByDesc(p.Value1).ToValue(),
						PercentileDisc2  = Sql.Ext.PercentileDisc<double>(1).WithinGroup.OrderByDesc(p.Value1).ToValue(),
					};

			var res2 = q2.ToArray();
			Assert.That(res2, Is.Not.Empty);
		}

		[Test]
		public void TestPercentRankOracle([IncludeDataSources(true, TestProvName.AllOracle)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						PercentRank1     = Sql.Ext.PercentRank<double>().Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						PercentRank2     = Sql.Ext.PercentRank<double>().Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};
			Assert.That(q.ToArray(), Is.Not.Empty);

			var q2 =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						PercentRank3     = Sql.Ext.PercentRank<double>(2, 3).WithinGroup.OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};
			Assert.That(q2.ToArray(), Is.Not.Empty);
		}

		[Test]
		public void TestPercentRatioToReportOracle([IncludeDataSources(true, TestProvName.AllOracle)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						RatioToReport1     = Sql.Ext.RatioToReport<double>(1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						RatioToReport2     = Sql.Ext.RatioToReport<double>(c.ChildID).Over().ToValue(),
					};
			Assert.That(q.ToArray(), Is.Not.Empty);
		}

		[Test]
		public void TestRowNumberOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						RowNumber1     = Sql.Ext.RowNumber().Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						RowNumber2     = Sql.Ext.RowNumber().Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};
			Assert.That(q.ToArray(), Is.Not.Empty);
		}

		[Test]
		public void TestRankOracle([IncludeDataSources(true, TestProvName.AllOracle)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Rank1     = Sql.Ext.Rank().Over().PartitionBy(p.Value1, c.ChildID).OrderBy(p.Value1).ToValue(),
						Rank2     = Sql.Ext.Rank().Over().OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};
			Assert.That(q.ToArray(), Is.Not.Empty);

			var q2 =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Rank1     = Sql.Ext.Rank(1000).WithinGroup.OrderBy(p.Value1).ToValue(),
						Rank2     = Sql.Ext.Rank(0, 0.1).WithinGroup.OrderBy(p.Value1).ThenByDesc(c.ChildID).ToValue(),
					};
			Assert.That(q2.ToArray(), Is.Not.Empty);
		}

		[Test]
		public void TestRegrOracle([IncludeDataSources(true, TestProvName.AllOracle)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						// type conversion tests
						AvgX      = Sql.Ext.RegrAvgX<decimal>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						AvgY      = Sql.Ext.RegrAvgY<decimal>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Count     = Sql.Ext.RegrCount(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Intercept = Sql.Ext.RegrIntercept<decimal>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						R2        = Sql.Ext.RegrR2<decimal>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						SXX       = Sql.Ext.RegrSXX<decimal>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						SXY       = Sql.Ext.RegrSXY<decimal>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						XYY       = Sql.Ext.RegrSYY<decimal>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Slope     = Sql.Ext.RegrSlope<decimal>(p.Value1, c.ChildID).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);
		}

		[Test]
		public void TestStdDevOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						StdDev1    = Sql.Ext.StdDev<double>(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						StdDev2    = Sql.Ext.StdDev<double>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						StdDev3    = Sql.Ext.StdDev<double>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						StdDev4    = Sql.Ext.StdDev<double>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),

						StdDev11   = Sql.Ext.StdDev<double>(p.Value1).Over().ToValue(),
						StdDev12   = Sql.Ext.StdDev<double>(p.Value1, Sql.AggregateModifier.All).Over().ToValue(),
						StdDev13   = Sql.Ext.StdDev<double>(p.Value1, Sql.AggregateModifier.Distinct).Over().ToValue(),
						StdDev14   = Sql.Ext.StdDev<double>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						StdDev21   = Sql.Ext.StdDev<double>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};

			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);
		}

		[Test]
		public void TestStdDev([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllOracle, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						StdDev         = g.StdDev(a => a.ChildID),
						StdDevNone     = g.StdDev(a => a.ChildID, Sql.AggregateModifier.None),
						StdDevAll      = g.StdDev(a => a.ChildID, Sql.AggregateModifier.All),
						StdDevDistinct = g.StdDev(a => a.ChildID, Sql.AggregateModifier.Distinct)
					};

			var res = qg.ToArray();
			Assert.That(res, Is.Not.Empty);

			db.Child.StdDev(c => c.ParentID);
			db.Child.StdDev(c => c.ParentID, Sql.AggregateModifier.All);
			db.Child.StdDev(c => c.ParentID, Sql.AggregateModifier.Distinct);
		}

		[Test]
		public void TestStdDevPopOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						StdDevPop1   = Sql.Ext.StdDevPop<double>(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						StdDevPop2   = Sql.Ext.StdDevPop<double>(p.Value1).Over().OrderBy(p.Value1).ToValue(),
						StdDevPop3   = Sql.Ext.StdDevPop<double>(p.Value1).Over().ToValue(),
						StdDevPop4   = Sql.Ext.StdDevPop<double>(p.Value1).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						StdDevPop = g.StdDevPop(c => c.ParentID),
					};

			var resg = qg.ToArray();
			Assert.That(resg, Is.Not.Empty);

			db.Child.StdDevPop(c => c.ParentID);
		}

		[Test]
		public void TestStdDevSampOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						StdDevSamp1   = Sql.Ext.StdDevSamp<double>(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						StdDevSamp2   = Sql.Ext.StdDevSamp<double>(p.Value1).Over().OrderBy(p.Value1).ToValue(),
						StdDevSamp3   = Sql.Ext.StdDevSamp<double>(p.Value1).Over().ToValue(),
						StdDevSamp4   = Sql.Ext.StdDevSamp<double>(p.Value1).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						StdDevSamp = g.StdDevSamp(c => c.ParentID),
					};

			var resg = qg.ToArray();
			Assert.That(resg, Is.Not.Empty);

			db.Child.StdDevSamp(c => c.ParentID);
		}

		[Test]
		public void TestSumOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Sum1   = Sql.Ext.Sum(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Sum2   = Sql.Ext.Sum(p.Value1, Sql.AggregateModifier.All).Over().OrderBy(p.Value1).ToValue(),
						Sum3   = Sql.Ext.Sum(p.Value1, Sql.AggregateModifier.Distinct).Over().ToValue(),
						Sum4   = Sql.Ext.Sum(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var q2 =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Sum1   = Sql.Ext.Sum(p.Value1).ToValue(),
					};
			var res2 = q2.ToArray();
			Assert.That(res2, Is.Not.Empty);
		}

		[Test]
		public void TestVarPopOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						VarPop1   = Sql.Ext.VarPop<double>(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						VarPop2   = Sql.Ext.VarPop<double>(p.Value1).Over().OrderBy(p.Value1).ToValue(),
						VarPop3   = Sql.Ext.VarPop<double>(p.Value1).Over().ToValue(),
						VarPop4   = Sql.Ext.VarPop<double>(p.Value1).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						VarPop = g.VarPop(c => c.ParentID),
					};

			var resg = qg.ToArray();
			Assert.That(resg, Is.Not.Empty);

			db.Child.VarPop(c => c.ParentID);
		}

		[Test]
		public void TestVarSampOracle([IncludeDataSources(true, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						VarSamp1   = Sql.Ext.VarSamp<double>(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						VarSamp2   = Sql.Ext.VarSamp<double>(p.Value1).Over().OrderBy(p.Value1).ToValue(),
						VarSamp3   = Sql.Ext.VarSamp<double>(p.Value1).Over().ToValue(),
						VarSamp4   = Sql.Ext.VarSamp<double>(p.Value1).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						VarSamp = g.VarSamp(c => c.ParentID),
					};

			var resg = qg.ToArray();
			Assert.That(resg, Is.Not.Empty);

			db.Child.VarSamp(c => c.ParentID);
		}

		[Test]
		public void TestVarianceOracle([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Variance1    = Sql.Ext.Variance<double>(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Variance2    = Sql.Ext.Variance<double>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Variance3    = Sql.Ext.Variance<double>(p.Value1, Sql.AggregateModifier.Distinct).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Variance4    = Sql.Ext.Variance<double>(p.Value1, Sql.AggregateModifier.None).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),

						Variance11   = Sql.Ext.Variance<double>(p.Value1).Over().ToValue(),
						Variance12   = Sql.Ext.Variance<double>(p.Value1, Sql.AggregateModifier.All).Over().ToValue(),
						Variance13   = Sql.Ext.Variance<double>(p.Value1, Sql.AggregateModifier.Distinct).Over().ToValue(),
						Variance14   = Sql.Ext.Variance<double>(p.Value1, Sql.AggregateModifier.None).Over().ToValue(),

						Variance21   = Sql.Ext.Variance<double>(p.Value1, Sql.AggregateModifier.All).Over().PartitionBy(c.ChildID).OrderBy(p.Value1).Range.Between.UnboundedPreceding.And.CurrentRow.ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);

			var qg =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					group c by p.ParentID
					into g
					select new
					{
						Variance         = g.Variance(a => a.ChildID),
						VarianceNone     = g.Variance(a => a.ChildID, Sql.AggregateModifier.None),
						VarianceAll      = g.Variance(a => a.ChildID, Sql.AggregateModifier.All),
						VarianceDistinct = g.Variance(a => a.ChildID, Sql.AggregateModifier.Distinct)
					};

			var resg = qg.ToArray();
			Assert.That(resg, Is.Not.Empty);

			db.Child.Variance(c => c.ParentID);
			db.Child.Variance(c => c.ParentID, Sql.AggregateModifier.All);
			db.Child.Variance(c => c.ParentID, Sql.AggregateModifier.Distinct);
		}

		[Test]
		public void TestKeepFirstOracle([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Min         = Sql.Ext.Min(p.Value1).KeepFirst().OrderBy(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Max         = Sql.Ext.Max(p.Value1).KeepFirst().OrderBy(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Sum         = Sql.Ext.Sum(p.Value1).KeepFirst().OrderBy(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Variance    = Sql.Ext.Variance<double>(p.Value1).KeepFirst().OrderBy(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);
		}

		[Test]
		public void TestKeepLastOracle([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					select new
					{
						Min         = Sql.Ext.Min(p.Value1).KeepLast().OrderBy(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Max         = Sql.Ext.Max(p.Value1).KeepLast().OrderBy(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Sum         = Sql.Ext.Sum(p.Value1).KeepLast().OrderBy(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
						Variance    = Sql.Ext.Variance<double>(p.Value1).KeepLast().OrderBy(p.Value1).Over().PartitionBy(p.Value1, c.ChildID).ToValue(),
					};
			var res = q.ToArray();
			Assert.That(res, Is.Not.Empty);
		}

		[Test]
		public void NestedQueries([IncludeDataSources(true, TestProvName.AllSqlServer2008Plus, TestProvName.AllOracle, TestProvName.AllClickHouse, TestProvName.AllDuckDB)]string context)
		{
			using var db = GetDataContext(context);
			var q1 =
					from p in db.Parent.Where(p => p.ParentID > 0).AsSubQuery()
					select new
					{
						p.ParentID,
						MaxValue = Sql.Ext.Max(p.Value1).Over().PartitionBy(p.ParentID).ToValue(),
					};

			var q2 = from q in q1.AsSubQuery()
					 select new
					 {
						 q.ParentID,
						 MaxValue = Sql.Ext.Min(q.MaxValue).Over().PartitionBy(q.ParentID).ToValue(),
					 };
			using (Assert.EnterMultipleScope())
			{
				Assert.That(q1.EnumQueries().Count(), Is.EqualTo(2));
				Assert.That(q2.EnumQueries().Count(), Is.EqualTo(3));
			}
		}

		[Table]
		sealed class Position
		{
			[PrimaryKey, Identity] public int Pk { get; set; }
			[Column] public int  Group { get; set; }
			[Column] public int  Order { get; set; }
			[Column] public int? Id    { get; set; }

			public static Position[] TestData = new []
			{
				new Position() { Id = 5,    Group = 7, Order = 10 },
				new Position() { Id = 6,    Group = 7, Order = 20 },
				new Position() { Id = null, Group = 7, Order = 30 },
				new Position() { Id = null, Group = 7, Order = 40 }
			};
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1732")]
		public void LagWithDefaultValue([DataSources(
			TestProvName.AllSqlServer2008Minus,
			TestProvName.AllClickHouse,
			TestProvName.AllSybase,
			ProviderName.SqlCe,
			TestProvName.AllYdb,
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllMySql57,
			// doesn't support LAG with 3 parameters
			TestProvName.AllMariaDB)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(Position.TestData);
			var group = 7;

			var q =
					from p in db.GetTable<Position>()
					where p.Group == @group
					select new
					{
						Id         = p.Id,
						PreviousId = (int?)Sql.Ext.Lag(p.Id, Sql.Nulls.Respect, 1, -1).Over().OrderBy(p.Order).ToValue(),

					};

			var res = q.ToArray();

			Assert.That(res, Has.Length.EqualTo(4));
			using (Assert.EnterMultipleScope())
			{
				// BTW, order from original query behaves differently for
				// Oracle, PostgreSQL, DB2 vs Informix, SQL Server
				Assert.That(res[0].Id, Is.EqualTo(5));
				Assert.That(res[0].PreviousId, Is.EqualTo(-1));
				Assert.That(res[1].Id, Is.EqualTo(6));
				Assert.That(res[1].PreviousId, Is.EqualTo(5));
				Assert.That(res[2].Id, Is.Null);
				Assert.That(res[2].PreviousId, Is.EqualTo(6));
				Assert.That(res[3].Id, Is.Null);
				Assert.That(res[3].PreviousId, Is.Null);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1732")]
		public void LeadWithDefaultValue([DataSources(
			TestProvName.AllSqlServer2008Minus,
			TestProvName.AllClickHouse,
			TestProvName.AllSybase,
			ProviderName.SqlCe,
			TestProvName.AllYdb,
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllMySql57,
			// doesn't support 3-rd parameter for LEAD
			TestProvName.AllMariaDB)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(Position.TestData);
			var group = 7;

			var q =
					from p in db.GetTable<Position>()
					where p.Group == @group
					select new
					{
						Id         = p.Id,
						PreviousId = (int?)Sql.Ext.Lead(p.Id, Sql.Nulls.Respect, 1, -1).Over().OrderBy(p.Order).ToValue(),

					};

			var res = q.ToArray();

			Assert.That(res, Has.Length.EqualTo(4));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.EqualTo(5));
				Assert.That(res[0].PreviousId, Is.EqualTo(6));
				Assert.That(res[1].Id, Is.EqualTo(6));
				Assert.That(res[1].PreviousId, Is.Null);
				Assert.That(res[2].Id, Is.Null);
				Assert.That(res[2].PreviousId, Is.Null);
				Assert.That(res[3].Id, Is.Null);
				Assert.That(res[3].PreviousId, Is.EqualTo(-1));
			}
		}

		[Test]
		public void FirstLastValueIgnoreNulls([IncludeDataSources(
			TestProvName.AllSqlServer2022Plus,
			TestProvName.AllOracle, TestProvName.AllDuckDB,
			TestProvName.AllPostgreSQL19Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(Position.TestData);
			var group = 7;

			var q =
					from p in db.GetTable<Position>()
					where p.Group == @group
					select new
					{
						Id = p.Id,
						FirstRespect = (int?)Sql.Ext.FirstValue(p.Id, Sql.Nulls.Respect).Over().OrderByDesc(p.Order).ToValue(),
						FirstIgnore = (int?)Sql.Ext.FirstValue(p.Id, Sql.Nulls.Ignore).Over().OrderByDesc(p.Order).ToValue(),
						LastRespect = (int?)Sql.Ext.LastValue(p.Id, Sql.Nulls.Respect).Over().OrderBy(p.Order).ToValue(),
						LastIgnore = (int?)Sql.Ext.LastValue(p.Id, Sql.Nulls.Ignore).Over().OrderBy(p.Order).ToValue(),
					};

			var res = q.ToArray();

			Assert.That(res, Has.Length.EqualTo(4));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.EqualTo(5));
				Assert.That(res[0].FirstRespect, Is.Null);
				Assert.That(res[0].FirstIgnore, Is.EqualTo(6));
				Assert.That(res[0].LastRespect, Is.EqualTo(5));
				Assert.That(res[0].LastIgnore, Is.EqualTo(5));

				Assert.That(res[1].Id, Is.EqualTo(6));
				Assert.That(res[1].FirstRespect, Is.Null);
				Assert.That(res[1].FirstIgnore, Is.EqualTo(6));
				Assert.That(res[1].LastRespect, Is.EqualTo(6));
				Assert.That(res[1].LastIgnore, Is.EqualTo(6));

				Assert.That(res[2].Id, Is.Null);
				Assert.That(res[2].FirstRespect, Is.Null);
				Assert.That(res[2].FirstIgnore, Is.Null);
				Assert.That(res[2].LastRespect, Is.Null);
				Assert.That(res[2].LastIgnore, Is.EqualTo(6));

				Assert.That(res[3].Id, Is.Null);
				Assert.That(res[3].FirstRespect, Is.Null);
				Assert.That(res[3].FirstIgnore, Is.Null);
				Assert.That(res[3].LastRespect, Is.Null);
				Assert.That(res[3].LastIgnore, Is.EqualTo(6));
			}
		}

		[Test]
		public void LagLeadIgnoreNulls([IncludeDataSources(
			TestProvName.AllOracle, TestProvName.AllDuckDB,
			TestProvName.AllPostgreSQL19Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(Position.TestData);
			var group = 7;

			var q =
					from p in db.GetTable<Position>()
					where p.Group == @group
					orderby p.Order
					select new
					{
						Id          = p.Id,
						LagRespect  = (int?)Sql.Ext.Lag (p.Id, Sql.Nulls.Respect).Over().OrderBy(p.Order).ToValue(),
						LagIgnore   = (int?)Sql.Ext.Lag (p.Id, Sql.Nulls.Ignore ).Over().OrderBy(p.Order).ToValue(),
						LeadRespect = (int?)Sql.Ext.Lead(p.Id, Sql.Nulls.Respect).Over().OrderByDesc(p.Order).ToValue(),
						LeadIgnore  = (int?)Sql.Ext.Lead(p.Id, Sql.Nulls.Ignore ).Over().OrderByDesc(p.Order).ToValue(),
					};

			var res = q.ToArray();

			Assert.That(res, Has.Length.EqualTo(4));
			using (Assert.EnterMultipleScope())
			{
				// Order 10, Id 5
				Assert.That(res[0].Id,          Is.EqualTo(5));
				Assert.That(res[0].LagRespect,  Is.Null);
				Assert.That(res[0].LagIgnore,   Is.Null);
				Assert.That(res[0].LeadRespect, Is.Null);
				Assert.That(res[0].LeadIgnore,  Is.Null);

				// Order 20, Id 6
				Assert.That(res[1].Id,          Is.EqualTo(6));
				Assert.That(res[1].LagRespect,  Is.EqualTo(5));
				Assert.That(res[1].LagIgnore,   Is.EqualTo(5));
				Assert.That(res[1].LeadRespect, Is.EqualTo(5));
				Assert.That(res[1].LeadIgnore,  Is.EqualTo(5));

				// Order 30, Id null
				Assert.That(res[2].Id,          Is.Null);
				Assert.That(res[2].LagRespect,  Is.EqualTo(6));
				Assert.That(res[2].LagIgnore,   Is.EqualTo(6));
				Assert.That(res[2].LeadRespect, Is.EqualTo(6));
				Assert.That(res[2].LeadIgnore,  Is.EqualTo(6));

				// Order 40, Id null — RESPECT sees the trailing null, IGNORE skips back/forward to 6
				Assert.That(res[3].Id,          Is.Null);
				Assert.That(res[3].LagRespect,  Is.Null);
				Assert.That(res[3].LagIgnore,   Is.EqualTo(6));
				Assert.That(res[3].LeadRespect, Is.Null);
				Assert.That(res[3].LeadIgnore,  Is.EqualTo(6));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1732")]
		public void FirstValueRespectNulls([DataSources(
			TestProvName.AllSqlServer2008Minus,
			TestProvName.AllSybase,
			ProviderName.SqlCe,
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllMySql57)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(Position.TestData);
			var group = 7;

			var q =
					from p in db.GetTable<Position>()
					where p.Group == @group
					select new
					{
						Id         = p.Id,
						PreviousId = (int?)Sql.Ext.FirstValue(p.Id, Sql.Nulls.Respect).Over().OrderByDesc(p.Order).ToValue(),

					};

			var res = q.AsEnumerable().OrderBy(r => r.Id).ToArray();

			Assert.That(res, Has.Length.EqualTo(4));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.Null);
				Assert.That(res[0].PreviousId, Is.Null);
				Assert.That(res[1].Id, Is.Null);
				Assert.That(res[1].PreviousId, Is.Null);
				Assert.That(res[2].Id, Is.EqualTo(5));
				Assert.That(res[2].PreviousId, Is.Null);
				Assert.That(res[3].Id, Is.EqualTo(6));
				Assert.That(res[3].PreviousId, Is.Null);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1732")]
		public void LastValueRespectNulls([DataSources(
			TestProvName.AllSqlServer2008Minus,
			TestProvName.AllSybase,
			ProviderName.SqlCe,
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllMySql57)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(Position.TestData);
			var group = 7;

			var q =
					from p in db.GetTable<Position>()
					where p.Group == @group
					select new
					{
						Id         = p.Id,
						PreviousId = (int?)Sql.Ext.LastValue(p.Id, Sql.Nulls.Respect).Over().OrderBy(p.Order).ToValue(),

					};

			var res = q.ToArray().OrderBy(r => r.Id).ToArray();

			Assert.That(res, Has.Length.EqualTo(4));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.Null);
				Assert.That(res[0].PreviousId, Is.Null);
				Assert.That(res[1].Id, Is.Null);
				Assert.That(res[1].PreviousId, Is.Null);
				Assert.That(res[2].Id, Is.EqualTo(5));
				Assert.That(res[2].PreviousId, Is.EqualTo(5));
				Assert.That(res[3].Id, Is.EqualTo(6));
				Assert.That(res[3].PreviousId, Is.EqualTo(6));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1732")]
		public void NthValueFromFirstRespectNulls([DataSources(
			TestProvName.AllSqlServer,
			TestProvName.AllClickHouse,
			TestProvName.AllSybase,
			TestProvName.AllPostgreSQL,
			TestProvName.AllInformix,
			ProviderName.SqlCe,
			TestProvName.AllYdb,
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllSQLite,
			TestProvName.AllSapHana,
			TestProvName.AllMySql57,
			TestProvName.AllMariaDB,
			TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(Position.TestData);
			var group = 7;

			var q =
					from p in db.GetTable<Position>()
					where p.Group == @group
					orderby p.Order descending
					select new
					{
						Id         = p.Id,
						PreviousId = (int?)Sql.Ext.NthValue(p.Id, 2, Sql.From.First, Sql.Nulls.Respect).Over().OrderByDesc(p.Order).ToValue(),

					};

			var res = q.ToArray();

			Assert.That(res, Has.Length.EqualTo(4));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.Null);
				Assert.That(res[0].PreviousId, Is.Null);
				Assert.That(res[1].Id, Is.Null);
				Assert.That(res[1].PreviousId, Is.Null);
				Assert.That(res[2].Id, Is.EqualTo(6));
				Assert.That(res[2].PreviousId, Is.Null);
				Assert.That(res[3].Id, Is.EqualTo(5));
				Assert.That(res[3].PreviousId, Is.Null);
			}
		}

		[Table]
		sealed class ProcessEventRecord
		{
			[PrimaryKey] public int      EventUser { get; set; }
			[PrimaryKey] public int      ProcessID { get; set; }
			[Column] public DateTime EventTime { get; set; }
		}

		[Table]
		sealed class UserGroupsRecord
		{
			[PrimaryKey] public int     UserId     { get; set; }
			[Column] public string? UserGroups { get; set; }
		}

		[Table]
		sealed class ProcessNameRecord
		{
			[PrimaryKey] public int     ProcessID   { get; set; }
			[Column] public string? ProcessName { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1799")]
		public void LagDateDiffFilteredGroupedJoins([DataSources(
			TestProvName.AllSqlServer2008Minus,
			TestProvName.AllClickHouse,
			TestProvName.AllSybase,
			ProviderName.SqlCe,
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllInformix,
			TestProvName.AllOracle,
			TestProvName.AllMySql57)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ProcessEventRecord>())
			using (db.CreateLocalTable<UserGroupsRecord>())
			using (db.CreateLocalTable<ProcessNameRecord>())
			{
				var query =
					from x in db.GetTable<ProcessEventRecord>()
					select new
					{
						User = x.EventUser,
						Proc = x.ProcessID,
						Diff = Sql.DateDiff(
							Sql.DateParts.Minute,
							Sql.Ext
								.Lag(x.EventTime, Sql.Nulls.None)
								.Over()
								.PartitionBy(x.EventUser, x.ProcessID)
								.OrderBy(x.EventTime)
								.ToValue(),
							x.EventTime),
					};

				query = query.Where(q => q.Diff > 0 && q.Diff <= 5);

				var finalQuery = from q in query
								 from u in db.GetTable<UserGroupsRecord>().InnerJoin(u => u.UserId == q.User)
								 from p in db.GetTable<ProcessNameRecord>().InnerJoin(p => p.ProcessID == q.Proc)
								 group q by new { q.User, u.UserGroups, p.ProcessName }
								 into g
								 select new
								 {
									g.Key.User,
									g.Key.ProcessName,
									g.Key.UserGroups,
									Sum = g.Sum(e => e.Diff) / 60
								 };

				finalQuery
					.Take(10)
					.ToList();
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2842")]
		public void RankOverBooleanOrderKey([DataSources(
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllMySql57,
			ProviderName.SqlCe,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var query =
					from x in db.Person
					select new
					{
						x.FirstName,
						rank = Sql.Ext.Rank().Over().OrderBy(x.ID == 2).ToValue()
					};

			var result = query.ToList();

			// RANK() over the folded flag: false sorts first, so every non-matching row ties at rank 1 and only
			// the single ID == 2 row ranks above it. An inverted fold puts that row at 1 and every other row at 2,
			// and a constant fold flattens them all to 1 - so the count below is 1 only when the fold is correct.
			result.Count(r => r.rank > 1).ShouldBe(1);
		}

		[Table]
		sealed class RowNumberLeftRecord
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Group { get; set; }
		}

		[Table]
		sealed class RowNumberRightRecord
		{
			[PrimaryKey] public int     Id      { get; set; }
			[Column]     public string? Payload { get; set; }
		}

		// #5123: a null check on the right side of a LEFT JOIN, used as an OVER (ORDER BY) key through the legacy
		// Sql.Ext API. The predicate is a value position, so it has to be folded before it reaches ORDER BY.
		//
		// The issue's own repro null-checks a non-nullable int column, which relies on CS0472 being a warning in
		// the reporter's project - it is an error here - so the same join-driven nullability is expressed through
		// a nullable payload column: it is non-null in every seeded right row, so the check is false exactly for
		// the rows the LEFT JOIN did not match.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5123")]
		public void RowNumberOverLeftJoinNullCheckKey([DataSources(
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllMySql57,
			ProviderName.SqlCe,
			TestProvName.AllSybase)] string context)
		{
			var left = new[]
			{
				new RowNumberLeftRecord { Id = 1, Group = 1 },
				new RowNumberLeftRecord { Id = 2, Group = 1 },
				new RowNumberLeftRecord { Id = 3, Group = 1 },
			};

			// Only Id 1 has a match. The matched row therefore has the *lowest* Id, so the predicate ordering and
			// the Id ordering disagree - which is what makes the assertion below able to detect a constant fold.
			var right = new[] { new RowNumberRightRecord { Id = 1, Payload = "matched" } };

			using var db      = GetDataContext(context);
			using var tLeft   = db.CreateLocalTable(left);
			using var tRight  = db.CreateLocalTable(right);

			var result = tLeft
				.LeftJoin(tRight, (l, r) => l.Id == r.Id, (l, r) => new { Left = l, Right = r })
				.Select(q => new
				{
					q.Left.Id,
					RowNum = Sql.Ext.RowNumber().Over().PartitionBy(q.Left.Group).OrderBy(q.Right.Payload != null).ThenBy(q.Left.Id).ToValue()
				})
				.OrderBy(r => r.Id)
				.ToList();

			// false sorts before true, so the two unmatched rows (Ids 2 and 3) are numbered first and the matched
			// row (Id 1) last. Both failure modes collapse the ordering to the ThenBy key and yield 1/2/3 by Id
			// instead: an inverted fold puts Id 1 first, and a constant one drops the key entirely.
			result.Single(r => r.Id == 2).RowNum.ShouldBe(1);
			result.Single(r => r.Id == 3).RowNum.ShouldBe(2);
			result.Single(r => r.Id == 1).RowNum.ShouldBe(3);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2842")]
		public void RankOverConditionalOrderKey([DataSources(
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllMySql57,
			ProviderName.SqlCe,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var query =
					from x in db.Person
					select new
					{
						x.FirstName,
						rank = Sql.Ext.Rank().Over().OrderBy(x.ID == 2 ? 1 : 0).ToValue()
					};

			query
				.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1799")]
		public void LagDateDiffGroupedJoins([DataSources(
			TestProvName.AllSqlServer2008Minus,
			TestProvName.AllClickHouse,
			TestProvName.AllSybase,
			ProviderName.SqlCe,
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllInformix,
			TestProvName.AllOracle,
			TestProvName.AllMySql57)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ProcessEventRecord>())
			using (db.CreateLocalTable<UserGroupsRecord>())
			using (db.CreateLocalTable<ProcessNameRecord>())
			{
				var query =
					from x in db.GetTable<ProcessEventRecord>()
					select new
					{
						User = x.EventUser,
						Proc = x.ProcessID,
						Diff = Sql.DateDiff(
							Sql.DateParts.Minute,
							Sql.Ext
								.Lag(x.EventTime, Sql.Nulls.None)
								.Over()
								.PartitionBy(x.EventUser, x.ProcessID)
								.OrderBy(x.EventTime)
								.ToValue(),
							x.EventTime),
					};

				// this part removed
				//query = query.Where(q => q.Diff > 0 && q.Diff <= 5);

				var finalQuery = from q in query
								 from u in db.GetTable<UserGroupsRecord>().InnerJoin(u => u.UserId == q.User)
								 from p in db.GetTable<ProcessNameRecord>().InnerJoin(p => p.ProcessID == q.Proc)
								 group q by new { q.User, u.UserGroups, p.ProcessName }
								 into g
								 select new
								 {
									 g.Key.User,
									 g.Key.ProcessName,
									 g.Key.UserGroups,
									 Sum = g.Sum(e => e.Diff) / 60
								 };

				finalQuery
					.Take(10)
					.ToList();
			}
		}

		[Test]
		public void LeadLagWithStringDefault([DataSources(
			TestProvName.AllSqlServer2008Minus,
			TestProvName.AllClickHouse,
			TestProvName.AllSybase,
			ProviderName.SqlCe,
			TestProvName.AllYdb,
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllMySql57,
			// doesn't support 3-rd parameter for LEAD
			TestProvName.AllMariaDB)] string context)
		{
			// #3423: LEAD and LAG `default` parameter can be a type other than int.
			var data = new ProcessNameRecord[]
			{
				new() { ProcessID = 1, ProcessName = "One" },
				new() { ProcessID = 2, ProcessName = "Two" },
			};
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var leads = table.Select(p => Sql.Ext.Lead(p.ProcessName, 1, "None")
												 	 .Over().OrderBy(p.ProcessID).ToValue())
								 .ToArray();

			Assert.That(leads, Is.EqualTo(new[] { "Two", "None" }).AsCollection);

			var lags = table.Select(p => Sql.Ext.Lag(p.ProcessName, 1, "None")
												 	.Over().OrderBy(p.ProcessID).ToValue())
								.ToArray();

			Assert.That(lags, Is.EqualTo(new[] { "None", "One" }).AsCollection);
		}

		[Test]
		public void LeadLagOverloads([DataSources(
			TestProvName.AllSqlServer2008Minus,
			TestProvName.AllClickHouse,
			TestProvName.AllSybase,
			ProviderName.SqlCe,
			TestProvName.AllNativeAccess,
			ProviderName.Firebird25,
			TestProvName.AllMySql57)] string context)
		{
			var data = new ProcessNameRecord[]
			{
				new() { ProcessID = 1, ProcessName = "One" },
				new() { ProcessID = 2, ProcessName = "Two" },
				new() { ProcessID = 3, ProcessName = "Three" },
				new() { ProcessID = 4, ProcessName = "Four" },
			};
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable(data);
			var leads = table.Select(p => Sql.Ext.Lead(p.ProcessName, 2)
												 	 .Over().OrderBy(p.ProcessID).ToValue())
								 .ToArray();

			Assert.That(leads, Is.EqualTo(new string?[] { "Three", "Four", null, null }).AsCollection);

			leads = table.Select(p => Sql.Ext.Lead(p.ProcessName)
											  .Over().OrderBy(p.ProcessID).ToValue())
						 .ToArray();

			Assert.That(leads, Is.EqualTo(new string?[] { "Two", "Three", "Four", null }).AsCollection);

			var lags = table.Select(p => Sql.Ext.Lag(p.ProcessName, 2)
												 	.Over().OrderBy(p.ProcessID).ToValue())
								.ToArray();

			Assert.That(lags, Is.EqualTo(new string?[] { null, null, "One", "Two" }).AsCollection);

			lags = table.Select(p => Sql.Ext.Lag(p.ProcessName)
										 .Over().OrderBy(p.ProcessID).ToValue())
						.ToArray();

			Assert.That(lags, Is.EqualTo(new string?[] { null, "One", "Two", "Three" }).AsCollection);
		}

		[Sql.Expression("COUNT(*) OVER()", IsWindowFunction = true, IsAggregate = true)]
		private static int Count1(IGrouping<int, Child> group, int windowCount) => windowCount;
		[Sql.Expression("COUNT(*) OVER()", IsWindowFunction = true, IsAggregate = false)]
		private static int Count2(IGrouping<int, Child> group, int windowCount) => windowCount;

		[Test]
		public void WindowFunctionWithAggregate1([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllOracle, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.GroupBy(c => c.ParentID)
				.Select(g => new
				{
					key = g.Key,
					aggregates = new
					{
						aggregate = g.Count(),
						window = Count1(g, 6)
					}
				})
				.OrderByDescending(_ => _.key)
				.Take(100);

			AssertQuery(query);
		}

		[Test]
		public void WindowFunctionWithAggregate2([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllOracle, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.GroupBy(c => c.ParentID)
				.Select(g => new
				{
					key = g.Key,
					aggregates = new
					{
						aggregate = g.Count(),
						window = Count2(g, 6)
					}
				})
				.OrderByDescending(_ => _.key)
				.Take(100);

			AssertQuery(query);
		}

		[Test]
		public void WindowFunctionWithAggregate3([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllOracle, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.GroupBy(c => c.ParentID)
				.Select(g => new
				{
					key = g.Key,
					aggregates = new
					{
						aggregate = g.Count(),
						window = Sql.Ext.Count().Over().ToValue(),
					}
				})
				.OrderByDescending(_ => _.key)
				.Take(100)
				.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3373")]
		public void SumOverConditionalListContains([DataSources(TestProvName.AllMySql57, ProviderName.Firebird25, TestProvName.AllSqlServer2008Minus, TestProvName.AllSybase, TestProvName.AllNativeAccess, ProviderName.Firebird, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);

			var list = new List<int>() { 3 };

			var query =
						from t in db.Child
						select new
						{
							Sum = Sql.Ext.Sum(list.Contains(t.ParentID) ? t.ChildID : 0)
								.Over()
								.PartitionBy(t.Parent!.Value1)
								.OrderBy(t.ParentID)
								.ToValue()
						};

			query.ToList();
		}

		// also see StringAggregateInNestedGroupedSubquery test in efcore tests
		// as fix I would expect to have:
		// - skipped methods should be explicitly marked as optional
		// - all other unmapped methods should throw
		// - empty resulting sequence should return default(T)
		// This will require additional asserts for results and tests to ensure expected behavior
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4626")]
		public void EmptySequenceTest([DataSources] string context)
		{
			using var db = GetDataContext(context);

			(from c in db.Parent
				select new
				{
					Key = c.ParentID,
					Subquery = (
						from p in c.Children
						group p by p.ParentID into g
						select new
						{
							ParentID = g.Key,
							// Tested code:
							// StringAggregate mapped only for some providers leading to empty function sequence for others
							Children = g.StringAggregate(", ", p => p.ChildID.ToString()).ToValue()
						}).ToArray()
				 })
				 .ToArray();
		}

		sealed class AggregatedJsonDocument
		{
			public int      Id               { get; set; }
			public int      TemplateId       { get; set; }
			public int      EmployerNumber   { get; set; }
			[Column(DataType = DataType.NVarChar)]
			public JObject  FieldResultsJson { get; set; } = null!;
			public string   Path             { get; set; } = null!;
			public DateTime DateCreated      { get; set; }
		}

		[Sql.Expression("concat('{{',string_agg(concat('\"', {0}, '\"', ': {{', '\"DateCreated\":\"', cast({2} as datetime2), '\", \"Link\":\"', {3}, '\",\"fields\":',  {1}), '}},'), '}}}}') ", ServerSideOnly = true, IsAggregate = true, ArgIndices = new[] { 1, 2, 3, 4 })]
		static JObject AggregateDocumentFields(
			IEnumerable<AggregatedJsonDocument> objs,
			Expression<Func<AggregatedJsonDocument, int?>> templateId,
			Expression<Func<AggregatedJsonDocument, JObject>> fieldResultsJson,
			Expression<Func<AggregatedJsonDocument, DateTime?>> DateCreated,
			Expression<Func<AggregatedJsonDocument, string>> Link)
		{
			throw new ServerSideOnlyException(nameof(AggregateDocumentFields));
		}

		[Sql.Expression("concat('{{',string_agg(concat('\"', {1}, '\"', ': {{', '\"DateCreated\":\"', cast({3} as datetime2), '\", \"Link\":\"', {4}, '\",\"fields\":',  {2}), '}},'), '}}}}') ", ServerSideOnly = true, IsAggregate = true)]
		static JObject AggregateDocumentFieldsNoIndeces(
			IEnumerable<AggregatedJsonDocument> objs,
			Expression<Func<AggregatedJsonDocument, int?>> templateId,
			Expression<Func<AggregatedJsonDocument, JObject>> fieldResultsJson,
			Expression<Func<AggregatedJsonDocument, DateTime?>> DateCreated,
			Expression<Func<AggregatedJsonDocument, string>> Link)
		{
			throw new ServerSideOnlyException(nameof(AggregateDocumentFieldsNoIndeces));
		}

		[Sql.Extension("concat('{{',string_agg(concat('\"', {templateId}, '\"', ': {{', '\"DateCreated\":\"', cast({DateCreated} as datetime2), '\", \"Link\":\"', {Link}, '\",\"fields\":',  {fieldResultsJson}), '}},'), '}}}}') ", ServerSideOnly = true, IsAggregate = true)]
		static JObject AggregateDocumentFieldsExtension(
			IEnumerable<AggregatedJsonDocument> objs,
			[ExprParameter] Expression<Func<AggregatedJsonDocument, int?>> templateId,
			[ExprParameter] Expression<Func<AggregatedJsonDocument, JObject>> fieldResultsJson,
			[ExprParameter] Expression<Func<AggregatedJsonDocument, DateTime?>> DateCreated,
			[ExprParameter] Expression<Func<AggregatedJsonDocument, string>> Link)
		{
			throw new ServerSideOnlyException(nameof(AggregateDocumentFieldsExtension));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4870")]
		public void RankWithCustomAggregateArgIndices([IncludeDataSources(true, TestProvName.AllSqlServer2017Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<AggregatedJsonDocument>();

			var documentRank = tb
				.Select(dr => new
				{
					EmployerDocument = dr,
					Rank = Sql.Ext.Rank()
						.Over()
						.PartitionBy(dr.Id, dr.TemplateId)
						.OrderByDesc(dr.Id)
						.ToValue()
				});

			var documentCombinedJson = documentRank
				.Where(dr => dr.Rank == 1)
				.Select(r => r.EmployerDocument)
				.GroupBy(doc => new { doc.EmployerNumber, doc.Id})
				.Select(g => new
				{
					ID = g.Key.Id,
					EmployerNumber = g.Key.EmployerNumber,
					DocumentFields = AggregateDocumentFields(g, adf => adf.TemplateId, adf => adf.FieldResultsJson, adf => adf.DateCreated, adf => adf.Path)
				});

			documentCombinedJson.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4870")]
		public void RankWithCustomAggregateNoArgIndices([IncludeDataSources(true, TestProvName.AllSqlServer2017Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<AggregatedJsonDocument>();

			var documentRank = tb
				.Select(dr => new
				{
					EmployerDocument = dr,
					Rank = Sql.Ext.Rank()
						.Over()
						.PartitionBy(dr.Id, dr.TemplateId)
						.OrderByDesc(dr.Id)
						.ToValue()
				});

			var documentCombinedJson = documentRank
				.Where(dr => dr.Rank == 1)
				.Select(r => r.EmployerDocument)
				.GroupBy(doc => new { doc.EmployerNumber, doc.Id})
				.Select(g => new
				{
					ID = g.Key.Id,
					EmployerNumber = g.Key.EmployerNumber,
					DocumentFields = AggregateDocumentFieldsNoIndeces(g, adf => adf.TemplateId, adf => adf.FieldResultsJson, adf => adf.DateCreated, adf => adf.Path)
				});

			documentCombinedJson.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4870")]
		public void RankWithCustomAggregateExtension([IncludeDataSources(true, TestProvName.AllSqlServer2017Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<AggregatedJsonDocument>();

			var documentRank = tb
				.Select(dr => new
				{
					EmployerDocument = dr,
					Rank = Sql.Ext.Rank()
						.Over()
						.PartitionBy(dr.Id, dr.TemplateId)
						.OrderByDesc(dr.Id)
						.ToValue()
				});

			var documentCombinedJson = documentRank
				.Where(dr => dr.Rank == 1)
				.Select(r => r.EmployerDocument)
				.GroupBy(doc => new { doc.EmployerNumber, doc.Id})
				.Select(g => new
				{
					ID = g.Key.Id,
					EmployerNumber = g.Key.EmployerNumber,
					DocumentFields = AggregateDocumentFieldsExtension(g, adf => adf.TemplateId, adf => adf.FieldResultsJson, adf => adf.DateCreated, adf => adf.Path)
				});

			documentCombinedJson.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4870")]
		public void RankWithBuiltInStringAggregate([IncludeDataSources(true, TestProvName.AllSqlServer2017Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<AggregatedJsonDocument>();

			var documentRank = tb
				.Select(dr => new
				{
					EmployerDocument = dr,
					Rank = Sql.Ext.Rank()
						.Over()
						.PartitionBy(dr.Id, dr.TemplateId)
						.OrderByDesc(dr.Id)
						.ToValue()
				});

			var documentCombinedJson = documentRank
				.Where(dr => dr.Rank == 1)
				.Select(r => r.EmployerDocument)
				.GroupBy(doc => new { doc.EmployerNumber, doc.Id})
				.Select(g => new
				{
					ID = g.Key.Id,
					EmployerNumber = g.Key.EmployerNumber,
					DocumentFields = SqlFn.Concat("{", g.StringAggregate("},", r => SqlFn.Concat("\"", r.TemplateId.ToString(), "\"", ": { \"DateCreated\": \"", r.DateCreated.ToString(), "\", \"Link\":\"", r.Path, "\",\"fields\":", r.FieldResultsJson.ToString())).ToValue(), "}}")
				});

			documentCombinedJson.ToArray();
		}

		// These legacy-analytic NULLS tests run on the full analytic provider set (SupportsAnalyticFunctionsContext),
		// excluding SQL Server 2005/2008 which have no aggregate window functions (SUM() OVER (ORDER BY ...)). A
		// requested NULLS FIRST surfaces differently per provider, so the assertion is gated on the provider's
		// capability flags, mirroring the builder's own emission rule (BuildWindowOrderByItem): the position is emitted
		// only when it is NOT already the provider's natural NULL placement (QueryHelper.MatchesNaturalNullsPosition) —
		// then natively as a NULLS FIRST token, or as a CASE-WHEN sort key on providers without native support.
		static void AssertNullsFirstHonored(TestDataConnection db)
		{
			var flags = db.DataProvider.SqlProviderFlags;

			if (QueryHelper.MatchesNaturalNullsPosition(flags.DefaultNullsOrdering, Sql.NullsPosition.First, descending: false))
				// NULLS FIRST already matches the provider's natural ASC ordering — emitted implicitly, must not be inverted.
				Assert.That(db.LastQuery, Does.Not.Contain("NULLS LAST"));
			else if (flags.IsNullsOrderingSupported)
				Assert.That(db.LastQuery, Does.Contain("NULLS FIRST"));
			else
				Assert.That(db.LastQuery, Does.Contain("CASE").And.Contains("IS NULL"));
		}

		[Test]
		public void LegacyAnalytic_DefaultNullsPosition_AppliedToOrderBy(
			[SupportsAnalyticFunctionsContext(false, TestProvName.AllSqlServer2008Minus)] string context)
		{
			using var db = GetDataConnection(context, o => o.UseDefaultNullsPosition(Sql.NullsPosition.First));

			// A legacy Sql.Ext analytic chain (converted to the new Sql.Window pipeline) must pick up the
			// configured DefaultNullsPosition for its ORDER BY, just like a plain query OrderBy would.
			var q =
				from p in db.Parent
				select Sql.Ext.Sum(p.Value1!.Value).Over().OrderBy(p.Value1).ToValue();

			q.ToArray();

			AssertNullsFirstHonored(db);
		}

		[Test]
		public void LegacyAnalytic_ExplicitNullsPosition_AppliedToOrderBy(
			[SupportsAnalyticFunctionsContext(false, TestProvName.AllSqlServer2008Minus)] string context)
		{
			using var db = GetDataConnection(context);

			// A legacy Sql.Ext analytic chain with an explicit NULLS position on its ORDER BY (the OrderBy(expr, nulls)
			// overload) must carry that position through the conversion to the new Sql.Window pipeline rather than dropping it.
			var q =
				from p in db.Parent
				select Sql.Ext.Sum(p.Value1!.Value).Over().OrderBy(p.Value1, Sql.NullsPosition.First).ToValue();

			q.ToArray();

			AssertNullsFirstHonored(db);
		}

		[Test]
		public void LegacyAnalytic_ExplicitNullsPosition_OverridesConfiguredDefault(
			[SupportsAnalyticFunctionsContext(false, TestProvName.AllSqlServer2008Minus)] string context)
		{
			// An explicit NULLS position on a legacy analytic ORDER BY must win over the configured default: the configured
			// default is Last while the explicit position is First. Seeing the First position honored (per provider) proves
			// the explicit value survives the conversion; had the configured default wrongly overridden it, it would be Last.
			using var db = GetDataConnection(context, o => o.UseDefaultNullsPosition(Sql.NullsPosition.Last));

			var q =
				from p in db.Parent
				select Sql.Ext.Sum(p.Value1!.Value).Over().OrderBy(p.Value1, Sql.NullsPosition.First).ToValue();

			q.ToArray();

			AssertNullsFirstHonored(db);
		}

		// #5806: the legacy Sql.Ext analytic chain feeds the same window pipeline, so a constant ORDER BY key
		// misbehaved here identically - ROW_NUMBER() OVER (ORDER BY 1), which SQL Server and SAP HANA reject
		// outright and MySQL 8 reads as a legacy column position. The issue recorded this API as unchecked; it
		// was affected, and the same normalization fixes both spellings.
		[Test]
		public void LegacyAnalytic_ConstantWindowOrderBy([SupportsAnalyticFunctionsContext] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					ConstantOnly  = Sql.Ext.RowNumber().Over().OrderBy(1).ToValue(),
					TrailingConst = Sql.Ext.RowNumber().Over().OrderBy(p.ParentID).ThenBy(1).ToValue(),
					LeadingConst  = Sql.Ext.RowNumber().Over().OrderBy(1).ThenBy(p.ParentID).ToValue(),
				};

			var rows = query.ToList();

			// A constant never breaks a tie, so wherever it sits the real key alone decides the numbering.
			var expected = rows
				.OrderBy(r => r.ParentID)
				.Select((r, i) => (r.ParentID, Number: (long)(i + 1)))
				.ToDictionary(x => x.ParentID, x => x.Number);

			foreach (var row in rows)
			{
				row.TrailingConst.ShouldBe(expected[row.ParentID]);
				row.LeadingConst.ShouldBe(expected[row.ParentID]);
			}

			// Ordering by nothing but a constant leaves every row tied, so which row gets which number is the
			// server's business - but the numbering must still be a complete 1..N with no repeats.
			rows.Select(r => r.ConstantOnly)
				.OrderBy(n => n)
				.ShouldBe(Enumerable.Range(1, rows.Count).Select(n => (long)n));

			query.ToSqlQuery().Sql.ShouldNotContain("ORDER BY 1");
		}

		// #5806 companion, in its legacy spelling: Over().PartitionBy(...) completes with no ORDER BY at all,
		// which SQL Server, Oracle and SAP HANA refuse for a ranking function.
		[Test]
		public void LegacyAnalytic_RankingFunctionWithoutWindowOrderBy([SupportsAnalyticFunctionsContext] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				select new
				{
					p.ParentID,
					p.Value1,
					Number = Sql.Ext.RowNumber().Over().PartitionBy(p.Value1).ToValue(),
				};

			var rows = query.ToList();

			// Unordered, so the numbering within a partition is arbitrary - but it must still cover
			// 1..partition size exactly once.
			foreach (var partition in rows.GroupBy(r => r.Value1))
			{
				partition.Select(r => r.Number)
					.OrderBy(n => n)
					.ShouldBe(Enumerable.Range(1, partition.Count()).Select(n => (long)n));
			}
		}

		// A window function projected by one Select and then used inside another window's PARTITION BY. The inner
		// value is computed over the inner query's row set, so it has to reach the outer window as a column of a
		// subquery - inlined, it nests one window function inside another, which no provider accepts.
		[Test]
		public void LegacyAnalytic_WindowFunctionOverWindowFunctionColumn([SupportsAnalyticFunctionsContext] string context)
		{
			using var db = GetDataContext(context);

			var numbered =
				from p in db.Parent
				select new
				{
					p.ParentID,
					// The reported spelling: an empty OVER (). Providers that refuse a ranking function without a sort
					// key get ORDER BY (SELECT 1) from NormalizeWindowOrderBy, so this stays portable.
					Unordered   = Sql.Ext.RowNumber().Over().ToValue(),
					Ordered     = Sql.Ext.RowNumber().Over().OrderBy(p.ParentID).ToValue(),
					Partitioned = Sql.Ext.RowNumber().Over().PartitionBy(p.Value1).ToValue(),
				};

			var query =
				from p in numbered
				select new
				{
					p.Ordered,
					p.Partitioned,
					OverUnordered   = Sql.Ext.RowNumber().Over().PartitionBy(p.Unordered).OrderBy(p.ParentID).ToValue(),
					OverOrdered     = Sql.Ext.RowNumber().Over().PartitionBy(p.Ordered).OrderBy(p.ParentID).ToValue(),
					OverPartitioned = Sql.Ext.RowNumber().Over().PartitionBy(p.Partitioned).OrderBy(p.ParentID).ToValue(),
				};

			var rows = query.ToList();

			rows.ShouldNotBeEmpty();

			// Ordered numbers every row uniquely, so partitioning by it leaves single-row partitions.
			rows.Select(r => r.Ordered)
				.OrderBy(n => n)
				.ShouldBe(Enumerable.Range(1, rows.Count).Select(n => (long)n));

			// Unordered numbers the rows arbitrarily but still uniquely, so it too leaves single-row partitions.
			rows.ShouldAllBe(r => r.OverUnordered == 1);
			rows.ShouldAllBe(r => r.OverOrdered   == 1);

			// Partitioned repeats across Value1 groups, so each of its partitions must number 1..size exactly once.
			foreach (var partition in rows.GroupBy(r => r.Partitioned))
			{
				partition.Select(r => r.OverPartitioned)
					.OrderBy(n => n)
					.ShouldBe(Enumerable.Range(1, partition.Count()).Select(n => (long)n));
			}
		}

		// Sql.Window has no Min / Max overload declared for these value types.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		public void LegacyAnalytic_RowsFrameOverTypeWithoutOverload([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t.Id,
					MaxDateToCurrent   = Sql.Ext
						.Max(t.Timestamp)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.Between
						.UnboundedPreceding
						.And
						.CurrentRow
						.ToValue(),
					MaxDateFromCurrent = Sql.Ext
						.Max(t.Timestamp, Sql.AggregateModifier.All)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.Between
						.CurrentRow
						.And
						.UnboundedFollowing
						.ToValue(),
					MinDateShortForm   = Sql.Ext
						.Min(t.Timestamp)
						.Over()
						.OrderByDesc(t.Id)
						.Rows
						.UnboundedPreceding
						.ToValue(),
					MinNamePrevious    = Sql.Ext
						.Min(t.Name)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.Between
						.ValuePreceding(1)
						.And
						.CurrentRow
						.ToValue(),
					MaxNameNext        = Sql.Ext
						.Max(t.Name)
						.Over()
						.PartitionBy(t.CategoryId)
						.OrderBy(t.Id)
						.Rows
						.Between
						.CurrentRow
						.And
						.ValueFollowing(1)
						.ToValue(),
				};

			var rows = query.ToList();

			rows.Count.ShouldBe(data.Length);

			foreach (var row in rows)
			{
				var category = data.Single(d => d.Id == row.Id).CategoryId;

				var maxNameNext = data
					.Where(d => d.CategoryId == category && d.Id >= row.Id)
					.OrderBy(d => d.Id)
					.Take(2)
					.Max(d => d.Name);

				row.MaxDateToCurrent.ShouldBe(data.Max(d => d.Id <= row.Id ? d.Timestamp : null));
				row.MaxDateFromCurrent.ShouldBe(data.Max(d => d.Id >= row.Id ? d.Timestamp : null));
				row.MinDateShortForm.ShouldBe(data.Min(d => d.Id >= row.Id ? d.Timestamp : null));
				row.MinNamePrevious.ShouldBe(data.Min(d => d.Id == row.Id - 1 || d.Id == row.Id ? d.Name : null));
				row.MaxNameNext.ShouldBe(maxNameNext);
			}
		}

		sealed class NarrowNumber
		{
			[PrimaryKey]
			public int    Id       { get; set; }
			public int    Category { get; set; }
			public byte?  Tiny     { get; set; }
			public short  Short    { get; set; }
			[Column(Configuration = ProviderName.SapHana, DataType = DataType.Int32)]
			public ushort Medium   { get; set; }
			[Column(Configuration = ProviderName.Access, DataType = DataType.Double)]
			public uint   Normal   { get; set; }
			[Column(Configuration = ProviderName.Access, DataType = DataType.Double)]
			public ulong  Large    { get; set; }

			public static NarrowNumber[] Seed()
			{
				return Enumerable.Range(1, 5)
					.Select(i => new NarrowNumber
					{
						Id       = i,
						Category = i % 2,
						Tiny     = i == 2 ? null : (byte)(i * 10),
						Short    = (short)(i * 100),
						Medium   = (ushort)(i * 1000),
						Normal   = (uint)i * 100_000_000,
						Large    = (ulong)i * 3_000_000_000,
					})
					.ToArray();
			}

			public static NarrowNumber[] SeedLarge()
			{
				return Enumerable.Range(1, 3)
					.Select(i => new NarrowNumber
					{
						Id     = i,
						Tiny   = 200,
						Short  = 30_000,
						Medium = 60_000,
						Normal = 4_000_000_000,
					})
					.ToArray();
			}
		}

		// Sql.Window has no Sum overload for these numbers, and no Average for the unsigned ones.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		public void LegacyAnalytic_RowsFrameOverNarrowNumber([SupportsAnalyticFunctionsContext] string context)
		{
			var data = NarrowNumber.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t.Id,
					SumSigned     = Sql.Ext
						.Sum((sbyte)t.Id)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.UnboundedPreceding
						.ToValue(),
					SumTiny       = Sql.Ext
						.Sum(t.Tiny)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.Between
						.ValuePreceding(2)
						.And
						.ValuePreceding(1)
						.ToValue(),
					SumShort      = Sql.Ext
						.Sum(t.Short)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.ValuePreceding(1)
						.ToValue(),
					SumMedium     = Sql.Ext
						.Sum(t.Medium)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.Between
						.ValuePreceding(2)
						.And
						.ValuePreceding(1)
						.ToValue(),
					SumNormal     = Sql.Ext
						.Sum(t.Normal)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.UnboundedPreceding
						.ToValue(),
					SumLarge      = Sql.Ext
						.Sum(t.Large)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.UnboundedPreceding
						.ToValue(),
					AverageMedium = Sql.Ext
						.Average<double>(t.Medium)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.ValuePreceding(1)
						.ToValue(),
					AverageNormal = Sql.Ext
						.Average<double>(t.Normal)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.ValuePreceding(1)
						.ToValue(),
					AverageLarge  = Sql.Ext
						.Average<double>(t.Large)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.ValuePreceding(1)
						.ToValue(),
				};

			var rows = query.ToList();

			rows.Count.ShouldBe(data.Length);

			foreach (var row in rows)
			{
				var toCurrent = data
					.Where(d => d.Id <= row.Id)
					.ToList();

				var pair = data
					.Where(d => d.Id == row.Id - 1 || d.Id == row.Id)
					.ToList();

				var before = data
					.Where(d => d.Id >= row.Id - 2 && d.Id < row.Id)
					.ToList();

				byte? sumTiny = before.TrueForAll(d => d.Tiny == null)
					? null
					: (byte)before.Sum(d => d.Tiny ?? 0);

				row.SumSigned.ShouldBe((sbyte)toCurrent.Sum(d => d.Id));
				row.SumTiny.ShouldBe(sumTiny);
				row.SumShort.ShouldBe((short)pair.Sum(d => d.Short));
				row.SumMedium.ShouldBe((ushort)before.Sum(d => d.Medium));
				row.SumNormal.ShouldBe((uint)toCurrent.Sum(d => d.Normal));
				row.SumLarge.ShouldBe((ulong)toCurrent.Sum(d => (decimal)d.Large));
				row.AverageMedium.ShouldBe(pair.Average(d => d.Medium));
				row.AverageNormal.ShouldBe(pair.Average(d => d.Normal));
				row.AverageLarge.ShouldBe((double)pair.Average(d => (decimal)d.Large));
			}
		}

		// The sums do not fit the type of the argument.
		[Test]
		public void LegacyAnalytic_SumOverObject([SupportsAnalyticFunctionsContext] string context)
		{
			var data = NarrowNumber.SeedLarge();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					Tiny   = Sql.Ext
						.Sum((object?)t.Tiny)
						.Over()
						.PartitionBy(t.Category)
						.ToValue(),
					Short  = Sql.Ext
						.Sum((object)t.Short)
						.Over()
						.PartitionBy(t.Category)
						.ToValue(),
					Medium = Sql.Ext
						.Sum((object)t.Medium)
						.Over()
						.PartitionBy(t.Category)
						.ToValue(),
					Normal = Sql.Ext
						.Sum((object)t.Normal)
						.Over()
						.PartitionBy(t.Category)
						.ToValue(),
				};

			var rows = query.ToList();

			rows
				.Select(r => Convert.ToInt64(r.Tiny))
				.ShouldBe([600, 600, 600]);

			rows
				.Select(r => Convert.ToInt64(r.Short))
				.ShouldBe([90_000, 90_000, 90_000]);

			rows
				.Select(r => Convert.ToInt64(r.Medium))
				.ShouldBe([180_000, 180_000, 180_000]);

			rows
				.Select(r => Convert.ToInt64(r.Normal))
				.ShouldBe([12_000_000_000, 12_000_000_000, 12_000_000_000]);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		public void LegacyAnalytic_RowsFrameSumOverObject([SupportsAnalyticFunctionsContext] string context)
		{
			var data = NarrowNumber.SeedLarge();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					Tiny = Sql.Ext
						.Sum((object?)t.Tiny)
						.Over()
						.OrderBy(t.Id)
						.Rows
						.UnboundedPreceding
						.ToValue(),
				};

			var rows = query.ToList();

			rows
				.Select(r => Convert.ToInt64(r.Tiny))
				.ShouldBe([200, 400, 600]);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, TestProvName.AllSapHana, ProviderName.Ydb, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRange)]
		public void LegacyAnalytic_RangeFrameOverTypeWithoutOverload([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			// CategoryId repeats, so a RANGE frame ends with the last row of the category and not with the current row.
			var query =
				from t in table
				select new
				{
					t.Id,
					MaxDate = Sql.Ext
						.Max(t.Timestamp)
						.Over()
						.OrderByDesc(t.CategoryId)
						.Range
						.Between
						.UnboundedPreceding
						.And
						.CurrentRow
						.ToValue(),
					MinName = Sql.Ext
						.Min(t.Name)
						.Over()
						.OrderBy(t.CategoryId)
						.Range
						.Between
						.CurrentRow
						.And
						.UnboundedFollowing
						.ToValue(),
				};

			var rows = query.ToList();

			rows.Count.ShouldBe(data.Length);

			foreach (var row in rows)
			{
				var category = data.Single(d => d.Id == row.Id).CategoryId;

				row.MaxDate.ShouldBe(data.Max(d => d.CategoryId >= category ? d.Timestamp : null));
				row.MinName.ShouldBe(data.Min(d => d.CategoryId >= category ? d.Name : null));
			}
		}

		[Test]
		public void LegacyAnalytic_FrameOverCustomFunction([SupportsAnalyticFunctionsContext] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<WindowFunctionsTests.WindowFunctionTestEntity>();

			var function =
				from t in table
				select Sql.Ext
					.CustomMax(t.IntValue)
					.Over()
					.OrderBy(t.Id)
					.Rows
					.UnboundedPreceding
					.ToValue();

			var clause =
				from t in table
				select Sql.Ext
					.Max(t.IntValue)
					.Over()
					.CustomPartition(t.CategoryId)
					.OrderBy(t.Id)
					.Rows
					.UnboundedPreceding
					.ToValue();

			var property =
				from t in table
				select Sql.Ext
					.CustomStep(t.IntValue)
					.Max
					.Over()
					.OrderBy(t.Id)
					.Rows
					.UnboundedPreceding
					.ToValue();

			var afterFrame =
				from t in table
				select Sql.Ext
					.Max(t.IntValue)
					.Over()
					.OrderBy(t.Id)
					.Rows
					.UnboundedPreceding
					.CustomExclude()
					.ToValue();

			var boundary =
				from t in table
				select Sql.Ext
					.Max(t.IntValue)
					.Over()
					.OrderBy(t.Id)
					.Rows
					.CustomBoundary()
					.ToValue();

			foreach (var query in new[] { function, clause, property, afterFrame, boundary })
				Assert.That(() => query.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_WindowFunction_CustomFunction));
		}

		// The frame belongs to the argument, not to the user-defined function.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_AggregateWindowFunctions)]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_FrameRows)]
		public void LegacyAnalytic_CustomFunctionOverFramedArgument([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id
				select CustomAnalyticFunctions
					.CustomAbs(
						Sql.Ext
							.Max(t.Id)
							.Over()
							.OrderBy(t.Id)
							.Rows
							.UnboundedPreceding
							.ToValue())
					.ToValue();

			var expected = data
				.Select(d => d.Id)
				.OrderBy(id => id)
				.ToArray();

			query
				.ToArray()
				.ShouldBe(expected);
		}

		enum TinyCode : byte
		{
			None,
		}

		[Test]
		public void LegacyAnalytic_FrameOverTypeWithoutSum([SupportsAnalyticFunctionsContext] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<WindowFunctionsTests.WindowFunctionTestEntity>();

			var sumDate =
				from t in table
				select Sql.Ext
					.Sum(t.Timestamp)
					.Over()
					.OrderBy(t.Id)
					.Rows
					.UnboundedPreceding
					.ToValue();

			var sumEnum =
				from t in table
				select Sql.Ext
					.Sum((TinyCode)t.ByteValue)
					.Over()
					.OrderBy(t.Id)
					.Rows
					.UnboundedPreceding
					.ToValue();

			var averageBool =
				from t in table
				select Sql.Ext
					.Average<double>(t.IntValue > 10)
					.Over()
					.OrderBy(t.Id)
					.Rows
					.UnboundedPreceding
					.ToValue();

			Assert.That(() => sumDate.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_WindowFunction_FrameArgumentType));
			Assert.That(() => sumEnum.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_WindowFunction_FrameArgumentType));
			Assert.That(() => averageBool.ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_WindowFunction_FrameArgumentType));
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer, TestProvName.AllClickHouse, TestProvName.AllMySql80, TestProvName.AllMariaDB, TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllFirebird3Plus, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllInformix, TestProvName.AllPostgreSQL, ProviderName.Ydb, TestProvName.AllAccessLibRed, ErrorMessage = ErrorHelper.Error_WindowFunction_Keep)]
		public void LegacyAnalytic_KeepOverTypeWithoutOverload([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t.Id,
					LastDate = Sql.Ext
						.Max(t.Timestamp)
						.KeepLast()
						.OrderBy(t.Id)
						.Over()
						.PartitionBy(t.CategoryId)
						.ToValue(),
				};

			var rows = query.ToList();

			rows.Count.ShouldBe(data.Length);

			foreach (var row in rows)
			{
				var categoryId = data.Single(d => d.Id == row.Id).CategoryId;

				row.LastDate.ShouldBe(data.Last(d => d.CategoryId == categoryId).Timestamp);
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer, TestProvName.AllClickHouse, TestProvName.AllMySql80, TestProvName.AllMariaDB, TestProvName.AllSQLite, TestProvName.AllDuckDB, TestProvName.AllFirebird3Plus, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllInformix, TestProvName.AllPostgreSQL, ProviderName.Ydb, TestProvName.AllAccessLibRed, ErrorMessage = ErrorHelper.Error_WindowFunction_Keep)]
		public void LegacyAnalytic_KeepOverNarrowNumber([SupportsAnalyticFunctionsContext] string context)
		{
			var data = NarrowNumber.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t.Id,
					First = Sql.Ext
						.Sum(t.Normal)
						.KeepFirst()
						.OrderBy(t.Id)
						.Over()
						.PartitionBy(t.Category)
						.ToValue(),
				};

			var rows = query.ToList();

			rows.Count.ShouldBe(data.Length);

			foreach (var row in rows)
			{
				row.First.ShouldBe(data.First(d => d.Category == row.Id % 2).Normal);
			}
		}

		// Only Oracle has KEEP.
		[Test]
		public void KeepWithDistinctAndNullsPosition([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			BoxedValueRow[] data =
			[
				new() { Id = 1, NullableValue = null, Letter = 'a' },
				new() { Id = 2, NullableValue = 10,   Letter = 'b' },
				new() { Id = 3, NullableValue = 20,   Letter = 'c' },
			];

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			// Oracle does not allow DISTINCT in KEEP. Without it the sum would be silently wrong.
			var sumDistinct = table
				.Select(t => Sql.Ext
					.Sum(t.Value, Sql.AggregateModifier.Distinct)
					.KeepFirst()
					.OrderBy(t.Id)
					.Over()
					.ToValue());

			var sql = sumDistinct.ToSqlQuery().Sql;

			sql.ShouldContain("DISTINCT");

			var query =
				from t in table
				select new
				{
					NullsFirst = Sql.Ext
						.Max(t.Letter, Sql.AggregateModifier.Distinct)
						.KeepFirst()
						.OrderBy(t.NullableValue, Sql.NullsPosition.First)
						.Over()
						.ToValue(),
					NullsLast  = Sql.Ext
						.Max(t.Letter)
						.KeepFirst()
						.OrderByDesc(t.NullableValue, Sql.NullsPosition.Last)
						.Over()
						.ToValue(),
					ThenFirst  = Sql.Ext
						.Max(t.Letter)
						.KeepFirst()
						.OrderBy(t.Value)
						.ThenBy(t.NullableValue, Sql.NullsPosition.First)
						.Over()
						.ToValue(),
					ThenLast   = Sql.Ext
						.Max(t.Letter)
						.KeepFirst()
						.OrderBy(t.Value)
						.ThenByDesc(t.NullableValue, Sql.NullsPosition.Last)
						.Over()
						.ToValue(),
				};

			foreach (var row in query.ToList())
			{
				row.NullsFirst.ShouldBe('a');
				row.NullsLast.ShouldBe('c');
				row.ThenFirst.ShouldBe('a');
				row.ThenLast.ShouldBe('c');
			}
		}

		// Only Oracle has KEEP.
		[Test]
		public void LegacyAnalytic_KeepSumOverObject([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(NarrowNumber.SeedLarge());

			var query =
				from t in table
				select new
				{
					Tiny = Sql.Ext
						.Sum((object?)t.Tiny)
						.KeepFirst()
						.OrderBy(t.Category)
						.Over()
						.ToValue(),
				};

			var rows = query.ToList();

			rows
				.Select(r => Convert.ToInt64(r.Tiny))
				.ShouldBe([600, 600, 600]);
		}

		[Test]
		public void LegacyAnalytic_TypeWithoutOverloadKeepsQueryOrder([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				orderby t.Id descending
				select new
				{
					MaxDate = Sql.Ext
						.Max(t.Timestamp)
						.Over()
						.PartitionBy(t.CategoryId)
						.ToValue(),
					SumByte = Sql.Ext
						.Sum(t.ByteValue)
						.Over()
						.PartitionBy(t.CategoryId)
						.ToValue(),
				};

			var expected = data
				.OrderByDescending(r => r.Id)
				.Select(r => new
				{
					MaxDate = data.Max(d => d.CategoryId == r.CategoryId ? d.Timestamp : null),
					SumByte = (byte)data.Sum(d => d.CategoryId == r.CategoryId ? d.ByteValue : 0),
				});

			var sql  = query.ToSqlQuery().Sql;
			var rows = query.ToList();

			sql.ShouldContain("ORDER BY");
			rows.ShouldBe(expected);
		}

		[Test]
		public void LegacyAnalytic_TypeWithoutOverloadInSetOperation([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var windowed =
				from t in table
				select new
				{
					t.Id,
					Date  = Sql.Ext
						.Max(t.Timestamp)
						.Over()
						.PartitionBy(t.CategoryId)
						.ToValue(),
					Total = Sql.Ext
						.Sum(t.ByteValue)
						.Over()
						.PartitionBy(t.CategoryId)
						.ToValue(),
				};

			var plain =
				from t in table
				select new
				{
					Id    = -t.Id,
					Date  = t.Timestamp,
					Total = t.ByteValue,
				};

			var expected = data
				.Select(r => new
				{
					r.Id,
					Date  = data.Max(d => d.CategoryId == r.CategoryId ? d.Timestamp : null),
					Total = (byte)data.Sum(d => d.CategoryId == r.CategoryId ? d.ByteValue : 0),
				})
				.Concat(data.Select(r => new
				{
					Id    = -r.Id,
					Date  = r.Timestamp,
					Total = r.ByteValue,
				}));

			var rows = windowed
				.Concat(plain)
				.ToList();

			rows.ShouldBe(expected, ignoreOrder: true);
		}

		[Test]
		public void LegacyAnalytic_RankingAndCountInSetOperation([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var first =
				from t in table
				where t.CategoryId == 1
				select new
				{
					t.Id,
					Number = Sql.Ext
						.RowNumber()
						.Over()
						.OrderByDesc(t.Id)
						.ToValue(),
					Rank   = Sql.Ext
						.Rank()
						.Over()
						.PartitionBy(t.CategoryId)
						.OrderBy(t.Id)
						.ToValue(),
					Count  = Sql.Ext
						.Count()
						.Over()
						.PartitionBy(t.CategoryId)
						.ToValue(),
				};

			var second =
				from t in table
				where t.CategoryId != 1
				select new
				{
					t.Id,
					Number = Sql.Ext
						.RowNumber()
						.Over()
						.OrderByDesc(t.Id)
						.ToValue(),
					Rank   = Sql.Ext
						.Rank()
						.Over()
						.PartitionBy(t.CategoryId)
						.OrderBy(t.Id)
						.ToValue(),
					Count  = Sql.Ext
						.Count()
						.Over()
						.PartitionBy(t.CategoryId)
						.ToValue(),
				};

			var expected = data
				.Select(r => new
				{
					r.Id,
					Number = (long)data.Count(d => (d.CategoryId == 1) == (r.CategoryId == 1) && d.Id >= r.Id),
					Rank   = (long)data.Count(d => d.CategoryId == r.CategoryId && d.Id <= r.Id),
					Count  = data.Count(d => d.CategoryId == r.CategoryId),
				});

			var rows = first
				.Concat(second)
				.ToList();

			rows.ShouldBe(expected, ignoreOrder: true);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSqlServer2008Minus, ErrorMessage = ErrorHelper.Error_WindowFunction_LeadLag)]
		public void LegacyAnalytic_ValueFunctionsInSetOperation([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var first =
				from t in table
				where t.CategoryId == 1
				select new
				{
					t.Id,
					Lag   = Sql.Ext
						.Lag(t.NullableIntValue, 1)
						.Over()
						.PartitionBy(t.CategoryId)
						.OrderBy(t.Id)
						.ToValue(),
					First = Sql.Ext
						.FirstValue(t.IntValue, Sql.Nulls.None)
						.Over()
						.PartitionBy(t.CategoryId)
						.OrderBy(t.Id)
						.ToValue(),
				};

			var second =
				from t in table
				where t.CategoryId != 1
				select new
				{
					t.Id,
					Lag   = Sql.Ext
						.Lag(t.NullableIntValue, 1)
						.Over()
						.PartitionBy(t.CategoryId)
						.OrderBy(t.Id)
						.ToValue(),
					First = Sql.Ext
						.FirstValue(t.IntValue, Sql.Nulls.None)
						.Over()
						.PartitionBy(t.CategoryId)
						.OrderBy(t.Id)
						.ToValue(),
				};

			var expected = data
				.Select(r => new
				{
					r.Id,
					Lag   = data
						.Where(d => d.CategoryId == r.CategoryId && d.Id < r.Id)
						.OrderBy(d => d.Id)
						.LastOrDefault()
						?.NullableIntValue,
					First = data
						.Where(d => d.CategoryId == r.CategoryId)
						.OrderBy(d => d.Id)
						.First()
						.IntValue,
				});

			var rows = first
				.Union(second)
				.ToList();

			rows.ShouldBe(expected, ignoreOrder: true);
		}

		// SQLite and Oracle store a boolean as 0 / 1, so the function takes the column as it is.
		[Test]
		public void LegacyAnalytic_MinMaxOverBooleanColumnIsNotFolded([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllOracle)] string context)
		{
			var data = WindowFunctionsTests.WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t.Id,
					Max = Sql.Ext
						.Max(t.BoolValue)
						.Over()
						.PartitionBy(t.CategoryId)
						.ToValue(),
					Min = Sql.Ext
						.Min(t.NullableBoolValue)
						.Over()
						.PartitionBy(t.CategoryId)
						.ToValue(),
				};

			var expected = data
				.Select(r => new
				{
					r.Id,
					Max = data
						.Where(d => d.CategoryId == r.CategoryId)
						.Max(d => d.BoolValue),
					Min = data
						.Where(d => d.CategoryId == r.CategoryId)
						.Min(d => d.NullableBoolValue),
				});

			var sql  = query.ToSqlQuery().Sql;
			var rows = query.ToList();

			rows.ShouldBe(expected, ignoreOrder: true);
			sql.ShouldNotContain("CASE");
		}

		// The stored values sort the other way round: "J" (true) < "N" (false).
		sealed class JaNeinConverter() : ValueConverter<bool, string>(v => v ? "J" : "N", v => v == "J", false);

		sealed class BooleanRow
		{
			[PrimaryKey]
			public int  Id       { get; set; }
			public int  Category { get; set; }
			public int? Value    { get; set; }
			[Column(Length = 1), ValueConverter(ConverterType = typeof(JaNeinConverter))]
			public bool Reversed { get; set; }
		}

		// Min and Max over a condition or a converted column compare what C# compares, as Sql.Window does.
		[Test]
		public void LegacyAnalytic_MinMaxOverBooleanAsInCSharp([SupportsAnalyticFunctionsContext] string context)
		{
			BooleanRow[] data =
			[
				new() { Id = 1, Category = 1, Value = 5,    Reversed = false },
				new() { Id = 2, Category = 1, Value = null, Reversed = true  },
				new() { Id = 3, Category = 2, Value = null, Reversed = false },
				new() { Id = 4, Category = 3, Value = 5,    Reversed = true  },
			];

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				select new
				{
					t.Id,
					MinCondition = Sql.Ext
						.Min(t.Value > 2)
						.Over()
						.PartitionBy(t.Category)
						.ToValue(),
					MaxCondition = Sql.Ext
						.Max(t.Value > 2)
						.Over()
						.PartitionBy(t.Category)
						.ToValue(),
					MinReversed  = Sql.Ext
						.Min(t.Reversed)
						.Over()
						.PartitionBy(t.Category)
						.ToValue(),
					MaxReversed  = Sql.Ext
						.Max(t.Reversed)
						.Over()
						.PartitionBy(t.Category)
						.ToValue(),
				};

			var expected = data
				.Select(r => new
				{
					r.Id,
					MinCondition = data
						.Where(d => d.Category == r.Category)
						.Min(d => d.Value > 2),
					MaxCondition = data
						.Where(d => d.Category == r.Category)
						.Max(d => d.Value > 2),
					MinReversed  = data
						.Where(d => d.Category == r.Category)
						.Min(d => d.Reversed),
					MaxReversed  = data
						.Where(d => d.Category == r.Category)
						.Max(d => d.Reversed),
				});

			var rows = query.ToList();

			rows.ShouldBe(expected, ignoreOrder: true);
		}
	}

	static class CustomAnalyticFunctions
	{
		[Sql.Extension("MAX({expr})", TokenName = "function", ChainPrecedence = 1, IsAggregate = true)]
		public static AnalyticFunctions.IAggregateFunctionSelfContained<T> CustomMax<T>(this Sql.ISqlExtension? ext, [ExprParameter] T expr)
			=> throw new ServerSideOnlyException(nameof(CustomMax));

		[Sql.Extension("ABS({expr})", TokenName = "function", ChainPrecedence = 1)]
		public static AnalyticFunctions.IReadyToFunction<T> CustomAbs<T>([ExprParameter] T expr)
			=> throw new ServerSideOnlyException(nameof(CustomAbs));

		[Sql.Extension("PARTITION BY {partition}", TokenName = "query_partition_clause")]
		public static AnalyticFunctions.IReadyForSortingWithWindow<T> CustomPartition<T>(this AnalyticFunctions.IReadyForFullAnalyticClause<T> over, [ExprParameter] int partition)
			=> throw new ServerSideOnlyException(nameof(CustomPartition));

		public interface ICustomStep<out T>
		{
			[Sql.Extension("MAX({expr})", TokenName = "function", ChainPrecedence = 1)]
			AnalyticFunctions.IAggregateFunctionSelfContained<T> Max { get; }
		}

		[Sql.Extension("", ServerSideOnly = true)]
		public static ICustomStep<T> CustomStep<T>(this Sql.ISqlExtension? ext, [ExprParameter] T expr)
			=> throw new ServerSideOnlyException(nameof(CustomStep));

		[Sql.Extension("EXCLUDE CURRENT ROW", TokenName = "exclude_clause")]
		public static AnalyticFunctions.IReadyToFunction<T> CustomExclude<T>(this AnalyticFunctions.IReadyToFunction<T> frame)
			=> throw new ServerSideOnlyException(nameof(CustomExclude));

		[Sql.Extension("UNBOUNDED PRECEDING", TokenName = "boundary_clause")]
		public static AnalyticFunctions.IReadyToFunction<T> CustomBoundary<T>(this AnalyticFunctions.IBoundaryExpected<T> frame)
			=> throw new ServerSideOnlyException(nameof(CustomBoundary));
	}
}
