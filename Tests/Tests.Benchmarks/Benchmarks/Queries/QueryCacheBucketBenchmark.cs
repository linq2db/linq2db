using System;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Diagnosers;
using BenchmarkDotNet.Exporters;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Toolchains.InProcess.Emit;

using LinqToDB.Benchmarks.TestProvider;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.Linq;
using LinqToDB.Linq;
using LinqToDB.Mapping;

namespace LinqToDB.Benchmarks.Queries
{
	/// <summary>
	/// Cost of a query-cache lookup when many shapes of one query share a bucket: the same
	/// <c>Table.Select</c> chain projected into different member-init column sets. Every shape gets
	/// the same bucket key, so a hit scans the bucket linearly and a rotation of more shapes than the
	/// bucket holds recompiles on every lookup.
	/// </summary>
	/// <remarks>
	/// One invocation runs <see cref="LookupsPerInvoke"/> lookups, cycling through
	/// <see cref="ShapeCount"/> shapes; the reported time is per lookup. <see cref="Ordinary"/> is the
	/// hot path of a typical cached query with one shape.
	/// </remarks>
	[Config(typeof(BenchmarkConfig))]
	public class QueryCacheBucketBenchmark
	{
		sealed class BenchmarkConfig : ManualConfig
		{
			public BenchmarkConfig()
			{
				AddJob(Job.Default
					.WithToolchain     (InProcessEmitToolchain.Instance)
					.WithWarmupCount   (3)
					.WithIterationCount(10));
				AddDiagnoser(MemoryDiagnoser.Default);
				AddExporter (MarkdownExporter.GitHub);
			}
		}

		const int LookupsPerInvoke = 320;

		[Table]
		public sealed class Row
		{
			[Column] public int C0 { get; set; }
			[Column] public int C1 { get; set; }
			[Column] public int C2 { get; set; }
			[Column] public int C3 { get; set; }
			[Column] public int C4 { get; set; }
			[Column] public int C5 { get; set; }
			[Column] public int C6 { get; set; }
			[Column] public int C7 { get; set; }
		}

		static readonly PropertyInfo[] _columns = typeof(Row).GetProperties();

		[Params(1, 4, 16, 32, 50, 64)]
		public int ShapeCount { get; set; }

		[Params(16, 64)]
		public int BucketCapacity { get; set; }

		DbConnection   _cn = null!;
		DataConnection _db = null!;
		int            _id = 1;

		[MethodImpl(MethodImplOptions.NoInlining)]
		static int Translate<T>(IQueryable<T> query)
		{
			return query.ToSqlQuery().Sql.Length;
		}

		// Built anew on every call, as user code does: a cache hit must not rely on reference equality.
		static Expression<Func<Row, Row>> Projection(int mask)
		{
			var source   = Expression.Parameter(typeof(Row), "x");
			var bindings = new MemberBinding[BitOperations.PopCount((uint)mask)];
			var index    = 0;

			for (var column = 0; column < _columns.Length; column++)
			{
				if ((mask & (1 << column)) != 0)
					bindings[index++] = Expression.Bind(_columns[column], Expression.Property(source, _columns[column]));
			}

			return Expression.Lambda<Func<Row, Row>>(
				Expression.MemberInit(Expression.New(typeof(Row)), bindings),
				source);
		}

		[GlobalSetup]
		public void Setup()
		{
			_cn = new MockDbConnection(new QueryResult { Return = 1 }, ConnectionState.Open);
			_db = new DataConnection(new DataOptions().UseConnection(SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft), _cn));

			Query.ClearCaches();

			QueryCache.Default.BucketCapacityOverride = BucketCapacity;

			// Warm every shape once, so a rotation that fits the bucket measures hits only.
			for (var shape = 1; shape <= ShapeCount; shape++)
				Translate(_db.GetTable<Row>().Select(Projection(shape)));
		}

		[GlobalCleanup]
		public void Cleanup()
		{
			_db.Dispose();
			_cn.Dispose();

			QueryCache.Default.BucketCapacityOverride = null;
		}

		[Benchmark(OperationsPerInvoke = LookupsPerInvoke)]
		public int Rotation()
		{
			var total = 0;

			for (var i = 0; i < LookupsPerInvoke; i++)
				total += Translate(_db.GetTable<Row>().Select(Projection(i % ShapeCount + 1)));

			return total;
		}

		[Benchmark(OperationsPerInvoke = LookupsPerInvoke)]
		public int Ordinary()
		{
			var total = 0;

			for (var i = 0; i < LookupsPerInvoke; i++)
				total += Translate(_db.GetTable<Row>().Where(x => x.C0 == _id).Select(x => new { x.C1, x.C2 }));

			return total;
		}
	}
}
