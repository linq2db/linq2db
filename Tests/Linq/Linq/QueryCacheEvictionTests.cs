#if BUGCHECK
using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.Linq;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	/// <summary>
	/// Direct unit tests for <see cref="QueryCache"/> eviction strategies. Each test
	/// constructs an isolated <c>new QueryCache()</c> and drives it via the
	/// <c>#if BUGCHECK</c>-gated test hooks (<c>RunSweepNow</c>, <c>BucketCount</c>, etc.).
	///
	/// These tests verify eviction *mechanics* (sweep drops expired, cap trims oldest,
	/// ClearAll wipes). Find-correctness is covered by integration suites
	/// (<c>TestQueryCache</c>, <c>CachingTests</c>, <c>ParameterTests</c>).
	///
	/// Stub <see cref="Query{T}"/> instances created here have no <c>CompareInfo</c>,
	/// so <c>Query.Compare</c> always returns false. That's fine for tests of cap /
	/// sweep / trim — those code paths don't depend on Compare succeeding.
	/// </summary>
	[TestFixture]
	[Parallelizable(ParallelScope.All)]
	public class QueryCacheEvictionTests
	{
		// ---- Test scaffolding ---------------------------------------------------------

		sealed class T1 { public int Id; }
		sealed class T2 { public int Id; }

		[Table] sealed class TableA { [Column] public int Id; }
		[Table] sealed class TableB { [Column] public int Id; }

		static DataConnection NewContext()
		{
			// In-memory SQLite via the Microsoft provider — never actually executes anything,
			// only used for ConfigurationID / ContextType / InlineParameters metadata.
			var provider = SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft);
			var options  = new DataOptions().UseConnectionString(provider, "Data Source=:memory:");
			return new DataConnection(options);
		}

		static IQueryExpressions Expr(int seed) =>
			new RuntimeExpressionsContainer(Expression.Constant(seed));

		static Query AddStub(QueryCache cache, DataConnection db, int seed,
			QueryFlags flags = QueryFlags.None)
		{
			var query = new Query<int>(db);
			cache.TryAdd(typeof(int), db, query, Expr(seed), flags);
			return query;
		}

		// ---- Eviction tests -----------------------------------------------------------

		[Test]
		public void IdleEviction_ColdEntryDroppedAfterTimeout()
		{
			using var db = NewContext();

			var cache = new QueryCache
			{
				IdleTimeoutOverride = TimeSpan.FromMilliseconds(20),
			};

			AddStub(cache, db, seed: 1);
			cache.CountEntries().ShouldBe(1, "entry should land");

			// Sleep at least the idle timeout, then poll RunSweepNow until eviction
			// completes. Tolerates timer-resolution jitter and scheduler delay on
			// contended runners — actual elapsed time can drift past 20ms, but the
			// 2s deadline keeps the test bounded on the happy path.
			Thread.Sleep(20);

			var sw = System.Diagnostics.Stopwatch.StartNew();
			while (sw.ElapsedMilliseconds < 2000)
			{
				cache.RunSweepNow();
				if (cache.CountEntries() == 0 && cache.BucketCount == 0)
					break;
				Thread.Sleep(5);
			}

			cache.CountEntries().ShouldBe(0, "cold entry should evict after timeout");
			cache.BucketCount   .ShouldBe(0, "empty bucket should be reaped");
		}

		[Test]
		public void IdleEviction_HotEntrySurvivesViaTier()
		{
			using var db = NewContext();

			var cache = new QueryCache
			{
				IdleTimeoutOverride = TimeSpan.FromMilliseconds(50),
			};

			AddStub(cache, db, seed: 1);

			// Hammer the entry with simulated hits so the next sweep promotes it.
			cache.TrySimulateHits(typeof(int), db, Expr(1), QueryFlags.None, hits: 1000);

			// First sweep: HitsPerHour gets computed and stored. >= 500/hr → 24× tier.
			cache.RunSweepNow();

			// Sleep ~3× the base timeout — a 1× tier entry would have evicted.
			// 24× tier of 50ms = 1200ms; 150ms idle is fine.
			Thread.Sleep(150);
			cache.RunSweepNow();

			cache.CountEntries().ShouldBe(1,
				"hot entry should survive idle past the 1× base timeout");
		}

		[Test]
		public void BucketCap_OverflowEvictsOldest()
		{
			using var db = NewContext();

			var cache = new QueryCache
			{
				IdleTimeoutOverride = TimeSpan.FromHours(1), // don't let idle eviction interfere
			};

			// 20 distinct entries, all in the same bucket (same chain hash for Constant<int>).
			for (var i = 0; i < 20; i++)
				AddStub(cache, db, seed: i);

			var bucketCount = cache.CountEntriesInBucket(typeof(int), db, Expr(0), QueryFlags.None);

			bucketCount.ShouldBeLessThanOrEqualTo(16,
				"bucket cap should bound entries at BucketCap (16)");
		}

		[Test]
		public void GlobalCap_TrimsOldestFirst()
		{
			using var db = NewContext();

			// The cap is lowered only after the fill. An add that takes the count over the cap
			// queues a trim on the thread pool, which would race with the assertions below; the
			// long sweep interval keeps the periodic sweep from being queued as well. The trim
			// under test is the synchronous RunSweepNow one.
			var cache = new QueryCache
			{
				IdleTimeoutOverride   = TimeSpan.FromHours(1),
				SweepIntervalOverride = TimeSpan.FromHours(1),
			};

			// Each ResultType gets its own bucket (chain hash for Constant<int> is identical, but
			// ResultType is part of the key). The buckets are filled one after another, 12 entries
			// each (under BucketCap=16), so the first four buckets hold the oldest 48 of 96 entries.
			Type[] resultTypes =
			{
				typeof(int), typeof(long), typeof(double), typeof(string),
				typeof(float), typeof(decimal), typeof(byte), typeof(short),
			};

			const int entriesPerType = 12;

			var seed = 0;

			foreach (var resultType in resultTypes)
			{
				// Trim order follows the add timestamp: wait for it to advance, so no entry of this
				// bucket ties with an entry of the previous one.
				var previous = System.Diagnostics.Stopwatch.GetTimestamp();

				while (System.Diagnostics.Stopwatch.GetTimestamp() == previous)
				{
					Thread.SpinWait(1);
				}

				var queryType = typeof(Query<>).MakeGenericType(resultType);

				for (var i = 0; i < entriesPerType; i++)
				{
					var query = (Query)Activator.CreateInstance(queryType, db)!;
					cache.TryAdd(resultType, db, query, Expr(seed++), QueryFlags.None);
				}
			}

			cache.ApproximateEntryCount.ShouldBe(96L,
				"every add should land while the cap is not lowered yet");

			cache.MaxEntriesOverride = 48;

			cache.RunSweepNow();

			var survivors = new int[resultTypes.Length];

			for (var i = 0; i < resultTypes.Length; i++)
			{
				survivors[i] = cache.CountEntriesInBucket(resultTypes[i], db, Expr(0), QueryFlags.None);
			}

			cache.ApproximateEntryCount.ShouldBe(48L,
				"global cap should trim back to MaxEntriesOverride");

			survivors.ShouldBe(new[] { 0, 0, 0, 0, 12, 12, 12, 12 },
				"global cap should trim the oldest entries first");
		}

		[Test]
		public void ClearAll_RemovesAll()
		{
			using var db = NewContext();

			var cache = new QueryCache
			{
				IdleTimeoutOverride = TimeSpan.FromHours(1),
			};

			for (var i = 0; i < 5; i++)
				AddStub(cache, db, seed: i);

			cache.CountEntries().ShouldBeGreaterThan(0);

			cache.ClearAll();

			cache.ShouldSatisfyAllConditions(
				c => c.BucketCount          .ShouldBe(0),
				c => c.CountEntries()       .ShouldBe(0),
				c => c.ApproximateEntryCount.ShouldBe(0L));
		}

		[Test]
		public void ClearAll_VersionInvalidatesInFlightAdds()
		{
			using var db = NewContext();

			var cache = new QueryCache
			{
				IdleTimeoutOverride = TimeSpan.FromHours(1),
			};

			var stop = false;
			Exception? caught = null;

			var producer = Task.Run(() =>
			{
				try
				{
					for (var i = 0; !Volatile.Read(ref stop); i++)
						AddStub(cache, db, seed: i & 0xFFFF);
				}
				catch (Exception ex)
				{
					caught = ex;
				}
			});

			// Hammer ClearAll concurrently for a short window.
			var sw = System.Diagnostics.Stopwatch.StartNew();
			while (sw.ElapsedMilliseconds < 200)
				cache.ClearAll();

			Volatile.Write(ref stop, true);
			producer.Wait();

			caught.ShouldBeNull("concurrent TryAdd + ClearAll must not throw");

			// After both sides stop, the cache should be in a coherent state.
			cache.ClearAll();
			cache.CountEntries().ShouldBe(0);
		}

		[Test]
		public void DifferentResultTypes_GoToDifferentBuckets()
		{
			using var db = NewContext();

			var cache = new QueryCache
			{
				IdleTimeoutOverride = TimeSpan.FromHours(1),
			};

			IQueryExpressions exprA = new RuntimeExpressionsContainer(
				((IQueryable<TableA>)db.GetTable<TableA>().Where(x => x.Id == 1)).Expression);
			IQueryExpressions exprB = new RuntimeExpressionsContainer(
				((IQueryable<TableB>)db.GetTable<TableB>().Where(x => x.Id == 1)).Expression);

			cache.TryAdd(typeof(TableA), db, new Query<TableA>(db), exprA, QueryFlags.None);
			cache.TryAdd(typeof(TableB), db, new Query<TableB>(db), exprB, QueryFlags.None);

			cache.BucketCount.ShouldBe(2,
				"different ResultType (TableA vs TableB) should produce different bucket keys");
		}

		[Test]
		public void ChainHash_DifferentSourcesGoToDifferentBuckets()
		{
			using var db = NewContext();

			var cache = new QueryCache
			{
				IdleTimeoutOverride = TimeSpan.FromHours(1),
			};

			// Same ResultType (int), same ContextType / ConfigurationID / QueryFlags — the
			// only thing varying between the two adds is the source chain (TableA vs TableB).
			// The chain-hash walk visits the distinct MethodInfo / MemberInfo of each chain,
			// so this isolates chain-hash partitioning: if ComputeChainHash collapsed both
			// chains to the same value the two entries would share a bucket and this would
			// fail with BucketCount == 1.
			IQueryExpressions exprA = new RuntimeExpressionsContainer(
				((IQueryable<int>)db.GetTable<TableA>().Where(x => x.Id == 1).Select(x => x.Id)).Expression);
			IQueryExpressions exprB = new RuntimeExpressionsContainer(
				((IQueryable<int>)db.GetTable<TableB>().Where(x => x.Id == 1).Select(x => x.Id)).Expression);

			cache.TryAdd(typeof(int), db, new Query<int>(db), exprA, QueryFlags.None);
			cache.TryAdd(typeof(int), db, new Query<int>(db), exprB, QueryFlags.None);

			cache.BucketCount.ShouldBe(2,
				"identical ResultType but different source chains should hash to different buckets");
		}

		[Test]
		public void MaxEntriesOverride_ZeroDisablesCaching()
		{
			using var db = NewContext();

			var cache = new QueryCache { MaxEntriesOverride = 0 };

			AddStub(cache, db, seed: 1);

			cache.CountEntries().ShouldBe(0,
				"MaxEntriesOverride = 0 should reject all adds");
		}
	}
}
#endif
