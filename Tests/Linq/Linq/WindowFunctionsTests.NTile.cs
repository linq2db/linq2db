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
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_NTile)]
		public void NTileWithMultiplePartitions([SupportsAnalyticFunctionsContext] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query = table
				.Select(x => new
				{
					Entity = x,
					nt1    = Sql.Window.NTile(4, f => f.PartitionBy(x.CategoryId, x.Name).OrderBy(x.Timestamp)),
					nt2    = Sql.Window.NTile(4, f => f.PartitionBy(x.CategoryId, x.Name).OrderBy(x.Value)),
					nt3    = Sql.Window.NTile(4, f => f.PartitionBy(x.CategoryId, x.Name).OrderByDesc(x.Timestamp)),
					nt4    = Sql.Window.NTile(4, f => f.PartitionBy(x.CategoryId, x.Name).OrderByDesc(x.Value)),
					nt5    = Sql.Window.NTile(4, f => f.PartitionBy(x.CategoryId, x.Name).OrderBy(x.Timestamp).ThenBy(x.Value)),
					nt6    = Sql.Window.NTile(4, f => f.PartitionBy(x.CategoryId, x.Name).OrderByDesc(x.Timestamp).ThenByDesc(x.Value))
				})
				.OrderBy(x => x.Entity.Id);

				_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_NTile)]
		public void NTileWithMultiplePartitionsWithDefineWindow([SupportsAnalyticFunctionsContext] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query =
				from x in table
				let wnd1 = Sql.Window.DefineWindow(f => f.PartitionBy(x.CategoryId).OrderBy(x.Timestamp))
				let wnd2 = Sql.Window.DefineWindow(f => f.PartitionBy(x.CategoryId, x.Name).OrderBy(x.Value))
				let wnd3 = Sql.Window.DefineWindow(f => f.PartitionBy(x.CategoryId, x.Name).OrderByDesc(x.Timestamp))
				let wnd4 = Sql.Window.DefineWindow(f => f.PartitionBy(x.CategoryId, x.Name).OrderByDesc(x.Value))
				let wnd5 = Sql.Window.DefineWindow(f => f.PartitionBy(x.CategoryId, x.Name).OrderBy(x.Timestamp).ThenBy(x.Value))
				let wnd6 = Sql.Window.DefineWindow(f => f.PartitionBy(x.CategoryId, x.Name).OrderByDesc(x.Timestamp).ThenByDesc(x.Value))
				select new
				{
					Entity = x,
					nt1   = Sql.Window.NTile(4, f => f.UseWindow(wnd1)),
					nt2   = Sql.Window.NTile(4, f => f.UseWindow(wnd2)),
					nt3   = Sql.Window.NTile(4, f => f.UseWindow(wnd3)),
					nt4   = Sql.Window.NTile(4, f => f.UseWindow(wnd4)),
					nt5   = Sql.Window.NTile(4, f => f.UseWindow(wnd5)),
					nt6   = Sql.Window.NTile(4, f => f.UseWindow(wnd6))
				}
				into s
				orderby s.Entity.Id
				select s;

				_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_NTile)]
		public void NTileWithNulls([SupportsAnalyticFunctionsContext] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query = table
				.Select(x => new
				{
					Entity = x,
					nt7    = Sql.Window.NTile(4, f => f.PartitionBy(x.CategoryId).OrderBy(x.Timestamp, Sql.NullsPosition.First)),
					nt8    = Sql.Window.NTile(4, f => f.PartitionBy(x.CategoryId).OrderByDesc(x.Timestamp, Sql.NullsPosition.Last))
				})
				.OrderBy(x => x.Entity.Id);

				_ = query.ToList();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_NTile)]
		public void NTileWithoutPartition([SupportsAnalyticFunctionsContext] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(WindowFunctionTestEntity.Seed());

			var query = table
				.Select(x => new
				{
					Entity = x,
					nt1    = Sql.Window.NTile(4, f => f.OrderBy(x.Timestamp)),
					nt2    = Sql.Window.NTile(4, f => f.OrderBy(x.Value)),
					nt3    = Sql.Window.NTile(4, f => f.OrderByDesc(x.Timestamp)),
					nt4    = Sql.Window.NTile(4, f => f.OrderByDesc(x.Value)),
					nt5    = Sql.Window.NTile(4, f => f.OrderBy(x.Timestamp).ThenBy(x.Value)),
					nt6    = Sql.Window.NTile(4, f => f.OrderByDesc(x.Timestamp).ThenByDesc(x.Value))
				})
				.OrderBy(x => x.Entity.Id);

				_ = query.ToList();
		}

		[Test, QueryCacheTest]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_NTile)]
		public void NTileWithVariable([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			// The second value runs on the cached query.
			foreach (var buckets in new[] { 2, 4 })
			{
				var query = table
					.Select(x => new
					{
						x.Id,
						Bucket = Sql.Window.NTile(buckets, f => f.OrderBy(x.Id)),
					});

				var cacheMissCount = query.GetCacheMissCount();

				var actual = query
					.ToList()
					.OrderBy(r => r.Id)
					.Select(r => r.Bucket);

				actual.ShouldBe(ExpectedBuckets(data.Length, buckets));

				if (buckets > 2)
				{
					query
						.GetCacheMissCount()
						.ShouldBe(cacheMissCount);
				}
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), ProviderName.Firebird3, ErrorMessage = ErrorHelper.Error_WindowFunction_NTile)]
		public void NTileWithConstantExpression([SupportsAnalyticFunctionsContext] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			// An expression when it is translated, a literal by the time the SQL is written.
			var query = table
				.Select(x => new
				{
					x.Id,
					Bucket = Sql.Window.NTile(Sql.AsSql(2) + 1, f => f.OrderBy(x.Id)),
				});

			var actual = query
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => r.Bucket);

			actual.ShouldBe(ExpectedBuckets(data.Length, 3));
		}

		// Firebird refuses a column, DuckDB is the control that accepts one. Other servers differ, this test does not cover them.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllFirebird4Plus, ErrorMessage = ErrorHelper.Error_WindowFunction_NTileArgument)]
		public void NTileWithColumn([IncludeDataSources(true, TestProvName.AllFirebird4Plus, TestProvName.AllDuckDB)] string context)
		{
			var data = WindowFunctionTestEntity.Seed();

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query = table
				.Select(x => new
				{
					x.Id,
					x.CategoryId,
					Bucket = Sql.Window.NTile(
						x.CategoryId,
						f => f
							.PartitionBy(x.CategoryId)
							.OrderBy(x.Id)),
				});

			var rows = query.ToList();

			rows.Count.ShouldBe(data.Length);

			foreach (var category in rows.GroupBy(r => r.CategoryId))
			{
				var actual = category
					.OrderBy(r => r.Id)
					.Select(r => r.Bucket);

				actual.ShouldBe(ExpectedBuckets(category.Count(), category.Key));
			}
		}

		// NTILE fills the buckets in order, the first (rows % buckets) of them get one row more.
		static IEnumerable<long> ExpectedBuckets(int rows, int buckets)
		{
			return Enumerable
				.Range(0, buckets)
				.SelectMany(i => Enumerable.Repeat(i + 1L, rows / buckets + (i < rows % buckets ? 1 : 0)));
		}
	}
}
