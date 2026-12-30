using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using System.Threading;

namespace LinqToDB.Internal.Linq
{
	/// <summary>
	/// Global LINQ query cache.
	/// Buckets queries by a shallow composite key, then verifies candidates inside each bucket
	/// via <see cref="Query.Compare(IDataContext, IQueryExpressions, out IQueryExpressions)"/>.
	/// </summary>
	/// <remarks>
	/// Lookup is O(1) at the bucket-map level. Inside each bucket, candidates are still verified
	/// with the original <see cref="Query.Compare(IDataContext, IQueryExpressions, out IQueryExpressions)"/> equality check.
	///
	/// Expiration:
	/// - Each entry stores its own base timeout, captured from the context that created it.
	/// - Each entry stores an explicit expiration deadline.
	/// - Cache hits extend the deadline using the current hotness tier.
	/// - Sweeps update hit-rate estimates, extend deadlines when an entry has earned a hotter tier,
	///   remove expired entries, and optionally trim the cache to a global capacity.
	/// - Sweeps never shorten an already-earned deadline.
	///
	/// Capacity:
	/// - A lookup compares in full at most <see cref="BucketCap"/> entries of a bucket. Each entry
	///   carries a <see cref="QueryFingerprint"/> of the tree it was built for (its shape, the constants
	///   its cached tree keeps, the captured values inlined into its SQL), and a lookup passes over the
	///   entries whose fingerprint differs from that of the tree it looks up without comparing them. The
	///   cap counts the entries with one fingerprint; a bucket holds up to <see cref="BucketEntryCap"/>.
	/// - Full buckets evict the entry with the earliest expiration deadline, then oldest access time,
	///   then lowest hit rate.
	/// - The whole cache is also approximately capped by <see cref="DefaultMaxEntries"/>, overridable
	///   through <see cref="MaxEntriesOverride"/>.
	///
	/// Threading:
	/// - <see cref="ConcurrentDictionary{TKey,TValue}"/> owns the bucket map.
	/// - Each bucket has its own lock for copy-on-write updates.
	/// - <see cref="Bucket.Entries"/> is published with volatile semantics.
	/// - The global sweep is single-flighted and runs on the thread pool.
	/// </remarks>
	public sealed class QueryCache
	{
		/// <summary>Process-wide default cache used by <see cref="Query{T}"/>.</summary>
		public static readonly QueryCache Default = CreateDefault();

		// Single global registration with Query.CacheCleaners. Registering once here keeps
		// Query.ClearCaches() O(non-Query cleaners) — without this, every closed generic
		// Query<T> would enqueue its own per-type cleaner and the queue would grow unboundedly.
		static QueryCache CreateDefault()
		{
			var cache = new QueryCache();
			Query.CacheCleaners.Enqueue(cache.ClearAll);
			return cache;
		}

		const int  BucketCap              = 16;
		const int  BucketEntryCap         = 1024;
		const int  DefaultMaxEntries      = 10_000;
		const long DefaultSweepIntervalMs = 5L * 60 * 1000; // 5 minutes

		// A lookup in a bucket with more entries than this computes the fingerprint of the tree it looks up first.
		const int FingerprintLookupMinEntries = 4;

		// Avoid promoting entries based on a tiny, noisy sample like "1 hit in 1 ms".
		const int PendingHitPromotionMinHits = 5;

		static readonly long MinimumHitRateWindowTicks = ToStopwatchTicks(TimeSpan.FromMinutes(1));

		readonly ConcurrentDictionary<CacheKey, Bucket>     _cache  = new();
		readonly ConcurrentDictionary<Type,     CounterBox> _misses = new();

		long _lastSweepTicks = Stopwatch.GetTimestamp();
		long _entryCount;

		// Incremented by ClearAll. Buckets created under older versions are ignored/removed.
		long _version;

		int _sweepRunning; // 0 = idle, 1 = queued/running

		/// <summary>
		/// Per-instance override for the base idle timeout.
		/// When <see langword="null"/>, each new entry captures
		/// <see cref="LinqOptions.CacheSlidingExpirationOrDefault"/> from the invoking
		/// <see cref="IDataContext"/>.
		/// </summary>
		public TimeSpan? IdleTimeoutOverride { get; set; }

		/// <summary>
		/// Per-instance override for the global-sweep interval.
		/// When <see langword="null"/>, the cache uses <see cref="DefaultSweepIntervalMs"/>.
		/// </summary>
		public TimeSpan? SweepIntervalOverride { get; set; }

		/// <summary>
		/// Per-instance override for the approximate global cache entry cap.
		/// When <see langword="null"/>, the cache uses <see cref="DefaultMaxEntries"/>.
		/// Set to <c>0</c> to prevent new entries from being cached.
		/// </summary>
		public int? MaxEntriesOverride { get; set; }

		// Note: dataContext.InlineParameters and the IEntityServiceInterceptor presence are both
		// encoded in QueryFlags by QueryFlagsHelper.GetQueryFlags, so we don't carry them as
		// separate fields.
		[DebuggerDisplay("{ResultType.Name}/{ContextType.Name} cfg={ConfigurationID} flags={Flags} chain={ChainHash}")]
		readonly struct CacheKey : IEquatable<CacheKey>
		{
			public readonly Type       ResultType;
			public readonly Type       ContextType;
			public readonly int        ConfigurationID;
			public readonly QueryFlags Flags;
			public readonly int        ChainHash;

			readonly int _hash;

			public CacheKey(
				Type       resultType,
				Type       contextType,
				int        configurationID,
				QueryFlags flags,
				int        chainHash)
			{
				ResultType      = resultType;
				ContextType     = contextType;
				ConfigurationID = configurationID;
				Flags           = flags;
				ChainHash       = chainHash;

				_hash = HashCode.Combine(
					resultType,
					contextType,
					configurationID,
					(int)flags,
					chainHash);
			}

			public bool Equals(CacheKey other)
			{
				return ConfigurationID == other.ConfigurationID
					&& Flags           == other.Flags
					&& ChainHash       == other.ChainHash
					&& ResultType      == other.ResultType
					&& ContextType     == other.ContextType;
			}

			public override bool Equals([NotNullWhen(true)] object? obj) => obj is CacheKey other && Equals(other);
			public override int  GetHashCode()       => _hash;
		}

		[DebuggerDisplay("Count = {Entries.Length}")]
		sealed class Bucket
		{
			public readonly Lock SyncRoot = new();
			public readonly long Version;

			// Replaced wholesale under SyncRoot. Readers use Volatile.Read.
			public Entry[] Entries = Array.Empty<Entry>();

			// Set after the bucket has been removed from the dictionary.
			public int Removed;

			public Bucket(long version)
			{
				Version = version;
			}
		}

		// One cached query inside a Bucket. Carries the cached Query plus the
		// per-entry state the hit / sweep / trim paths consume.
		[DebuggerDisplay("HitsPerHour={HitsPerHour} HitsSinceSweep={HitsSinceSweep}")]
		sealed class Entry
		{
			// The cached query.
			public Query      Query      = null!;

			// The fingerprint of the tree the query was built for; null when it could not be used.
			public QueryFingerprint? Fingerprint;

			// Stopwatch.GetTimestamp() of the last RecordAccess that ran the
			// heavyweight deadline-extension path. Sampling-aware — not every hit
			// updates this field.
			public long LastAccessTicks;

			// Stopwatch.GetTimestamp() of the last sweep that visited this entry.
			// Bounds the window UpdateHitRate uses to smooth HitsPerHour.
			public long LastSweepTicks;

			// Idle timeout captured at entry creation, in Stopwatch ticks. Static
			// for the entry's lifetime; the effective timeout combines this with
			// the current hit-rate tier (see EffectiveTimeoutTicks).
			public long BaseTimeoutTicks;

			// Current deadline as an absolute Stopwatch.GetTimestamp() reading.
			// Monotonically extended by ExtendExpiresAt — never shortened.
			public long ExpiresAtTicks;

			// Atomically incremented on every TryFind hit. Consumed and reset by
			// UpdateHitRate at sweep time.
			public long HitsSinceSweep;

			// EMA-smoothed hit rate carried across sweeps. Drives the tier
			// selection in EffectiveTimeoutTicks.
			public int  HitsPerHour;
		}

		sealed class CounterBox
		{
			public long Value;
		}

		readonly struct TrimCandidate
		{
			public readonly CacheKey Key;
			public readonly Bucket   Bucket;
			public readonly Entry    Entry;
			public readonly long     ExpiresAtTicks;
			public readonly long     LastAccessTicks;
			public readonly int      HitsPerHour;

			public TrimCandidate(CacheKey key, Bucket bucket, Entry entry)
			{
				Key             = key;
				Bucket          = bucket;
				Entry           = entry;
				ExpiresAtTicks  = Interlocked.Read(ref entry.ExpiresAtTicks);
				LastAccessTicks = Interlocked.Read(ref entry.LastAccessTicks);
				HitsPerHour     = Volatile.Read (ref entry.HitsPerHour);
			}
		}

		/// <summary>
		/// Counts queries that missed the cache, per result type, to mirror the legacy
		/// <c>Query&lt;T&gt;.CacheMissCount</c> surface.
		/// </summary>
		public long GetMissCount(Type resultType)
			=> _misses.TryGetValue(resultType, out var box) ? Interlocked.Read(ref box.Value) : 0;

		public void IncrementMissCount(Type resultType)
		{
			var box = _misses.GetOrAdd(resultType, static _ => new CounterBox());
			Interlocked.Increment(ref box.Value);
		}

		/// <summary>Empties the cache for entries of the given result type.</summary>
		public void ClearForType(Type resultType)
		{
			foreach (var pair in _cache)
			{
				if (pair.Key.ResultType != resultType)
					continue;

				var bucket = pair.Value;

				lock (bucket.SyncRoot)
				{
					var current = Volatile.Read(ref bucket.Entries);
					RemoveBucketFromCache(pair.Key, bucket, current.Length);
				}
			}

			_misses.TryRemove(resultType, out _);
		}

		/// <summary>Empties the entire cache.</summary>
		public void ClearAll()
		{
			// Invalidate existing buckets.
			Interlocked.Increment(ref _version);

			foreach (var pair in _cache)
			{
				var bucket = pair.Value;

				lock (bucket.SyncRoot)
				{
					Volatile.Write(ref bucket.Removed, 1);
					Volatile.Write(ref bucket.Entries, Array.Empty<Entry>());
				}
			}

			_cache.Clear();
			_misses.Clear();

			// A TryAdd that read the post-first-bump version can commit a bucket after _cache.Clear()
			// but before this second bump. This bump stamps the cache version past that bucket's, so it
			// fails the version guard in TryFind/TryAdd (treated as a miss and reaped) — invisible, i.e.
			// the clear is honored. Such a bucket is still counted by ReconcileEntryCount below until it
			// is reaped, so the entry count may be transiently high; RemoveBucketFromCache corrects it.
			Interlocked.Increment(ref _version);

			// Reconcile the counter against the live state. A racing TryAdd may have created
			// a bucket under the new version *and* a `Removed` bucket may still be visible
			// to readers; either way, summing surviving bucket sizes is the only race-safe
			// way to recover an accurate count without losing in-flight adds.
			ReconcileEntryCount();
		}

		void ReconcileEntryCount()
		{
			long total = 0;

			foreach (var pair in _cache)
			{
				var bucket = pair.Value;

				if (Volatile.Read(ref bucket.Removed) != 0)
					continue;

				total += Volatile.Read(ref bucket.Entries).Length;
			}

			Interlocked.Exchange(ref _entryCount, total);
		}

		/// <summary>
		/// Looks up a cached query that matches the supplied <paramref name="expressions"/>
		/// under <paramref name="dataContext"/>.
		/// </summary>
		/// <returns>
		/// <see langword="true"/> if a match was found; <paramref name="query"/> and
		/// <paramref name="matchedExpressions"/> are populated with the cached query and
		/// the matched expression container. <see langword="false"/> on miss.
		/// </returns>
		public bool TryFind(
			Type                                          resultType,
			IDataContext                                  dataContext,
			IQueryExpressions                             expressions,
			QueryFlags                                    queryFlags,
			[NotNullWhen(true)] out Query?                query,
			[NotNullWhen(true)] out IQueryExpressions?    matchedExpressions)
		{
			query              = null;
			matchedExpressions = null;

			var now = Stopwatch.GetTimestamp();

			MaybeSweepGlobal(now);

			if (ResolveMaxEntries() <= 0)
			{
				MaybeTrimGlobal();
				return false;
			}

			var key = BuildKey(resultType, dataContext, expressions, queryFlags);

			if (!_cache.TryGetValue(key, out var bucket))
				return false;

			if (bucket.Version != Volatile.Read(ref _version) || Volatile.Read(ref bucket.Removed) != 0)
				return false;

			var entries = Volatile.Read(ref bucket.Entries);

			// A fingerprint costs about one comparison of the tree, while comparisons with other trees mostly stop
			// early: a small bucket is compared entry by entry, on a loop of its own that stays as lean as it was.
			if (entries.Length > FingerprintLookupMinEntries)
				return TryFindByFingerprint(entries, now, dataContext, expressions, out query, out matchedExpressions);

			var dynamicAccessorResults = new QueryCacheCompareInfo.DynamicAccessorResults(memoize: entries.Length > 1);

			for (var i = 0; i < entries.Length; i++)
			{
				var entry = entries[i];

				// No QueryFlags filter here: QueryFlags is part of the bucket key (CacheKey.Flags),
				// so every entry in this bucket was added with the same flags by construction.

				// Reuse the timestamp captured at the top of TryFind for the pre-Compare expiry
				// check — it's tens of ns stale at most, far below the idle-timeout granularity,
				// and avoids a Stopwatch.GetTimestamp() per candidate in the hot loop.
				if (IsExpired(entry, now))
					continue;

				if (entry.Query.Compare(dataContext, expressions, ref dynamicAccessorResults, out var matched))
				{
					// Refresh on a real match: Compare may have taken non-trivial time, and
					// RecordAccess wants a fresh `now` for LastAccessTicks / deadline extension.
					var hitNow = Stopwatch.GetTimestamp();

					if (IsExpired(entry, hitNow))
						continue;

					RecordAccess(entry, hitNow, countHit: true);

					query              = entry.Query;
					matchedExpressions = matched;
					return true;
				}
			}

			return false;
		}

		// The lookup in a bucket of more than FingerprintLookupMinEntries entries: the entries whose fingerprint differs
		// from the tree's are passed over without a comparison. Not inlined, so that it adds nothing to the lookup in
		// a small bucket.
		[MethodImpl(MethodImplOptions.NoInlining)]
		bool TryFindByFingerprint(Entry[] entries, long now, IDataContext dataContext, IQueryExpressions expressions,
			[NotNullWhen(true)] out Query? query, [NotNullWhen(true)] out IQueryExpressions? matchedExpressions)
		{
			query              = null;
			matchedExpressions = null;

			var dynamicAccessorResults = new QueryCacheCompareInfo.DynamicAccessorResults(memoize: true);
			var lookupHashes           = new QueryFingerprint.LookupHashes(expressions.MainExpression);

			for (var i = 0; i < entries.Length; i++)
			{
				var entry = entries[i];

				if (IsExpired(entry, now))
					continue;

				if (entry.Fingerprint is { } fingerprint && !lookupHashes.MayMatch(fingerprint))
				{
					AssertNoMatch(entry, dataContext, expressions);
					continue;
				}

				if (entry.Query.Compare(dataContext, expressions, ref dynamicAccessorResults, out var matched))
				{
					var hitNow = Stopwatch.GetTimestamp();

					if (IsExpired(entry, hitNow))
						continue;

					RecordAccess(entry, hitNow, countHit: true);

					query              = entry.Query;
					matchedExpressions = matched;
					return true;
				}
			}

			return false;
		}

		// The fingerprint walk mirrors the cache comparison: an entry passed over by fingerprint must not match. A
		// comparison that accepts a tree its fingerprint walk tells apart would make that query miss on every lookup.
		[Conditional("BUGCHECK")]
		static void AssertNoMatch(Entry entry, IDataContext dataContext, IQueryExpressions expressions)
		{
			if (entry.Query.Compare(dataContext, expressions, out _))
				throw new InvalidOperationException("A query cache entry passed over by its fingerprint matches the looked-up tree: QueryFingerprint and the cache comparison disagree.");
		}

		/// <summary>
		/// Adds <paramref name="query"/> to the cache if no equivalent non-expired entry exists.
		/// Expired entries in the destination bucket are removed before adding.
		/// </summary>
		public void TryAdd(
			Type              resultType,
			IDataContext      dataContext,
			Query             query,
			IQueryExpressions expressions,
			QueryFlags        queryFlags)
		{
			var now = Stopwatch.GetTimestamp();

			MaybeSweepGlobal(now);

			var maxEntries = ResolveMaxEntries();

			if (maxEntries <= 0)
			{
				MaybeTrimGlobal();
				return;
			}

			var baseTimeoutTicks = ToStopwatchTicks(ResolveBaseTimeout(dataContext));

			if (baseTimeoutTicks <= 0)
				return;

			var key = BuildKey(resultType, dataContext, expressions, queryFlags);

			// The fingerprint is built from the cached tree. If the tree the query was built from had another one,
			// every lookup of that tree would pass over the entry, so the entry is kept without a fingerprint.
			var fingerprint = query.CompareInfo?.Fingerprint;

			if (fingerprint != null && !fingerprint.IsOf(expressions.MainExpression))
				fingerprint = null;

			while (true)
			{
				var version = Volatile.Read(ref _version);
				// static lambda + factory-argument overload: passing `version` as state avoids the
				// per-call closure + delegate allocation a capturing lambda would incur on every add.
				var bucket  = _cache.GetOrAdd(key, static (_, v) => new Bucket(v), version);

				var added = false;

				lock (bucket.SyncRoot)
				{
					if (bucket.Version != Volatile.Read(ref _version) || Volatile.Read(ref bucket.Removed) != 0)
					{
						var stale = Volatile.Read(ref bucket.Entries);
						RemoveBucketFromCache(key, bucket, stale.Length);
						continue;
					}

					now = Stopwatch.GetTimestamp();

					var current   = Volatile.Read(ref bucket.Entries);
					var survivors = new List<Entry>(current.Length + 1);
					Entry? duplicate = null;

					var dynamicAccessorResults = new QueryCacheCompareInfo.DynamicAccessorResults(memoize: current.Length > 1);
					var lookupHashes           = new QueryFingerprint.LookupHashes(expressions.MainExpression);

					for (var i = 0; i < current.Length; i++)
					{
						var existing = current[i];

						ExtendDeadlineFromLastAccess(existing, now, includePendingHits: true);

						if (IsExpired(existing, now))
							continue;

						// The queries of one shape share one instance of their value positions.
						if (fingerprint != null && existing.Fingerprint is { } shared
							&& !ReferenceEquals(fingerprint.Positions, shared.Positions) && fingerprint.Positions.SameAs(shared.Positions))
							fingerprint = fingerprint.WithPositions(shared.Positions);

						// An entry built for another tree is no duplicate.
						if (existing.Fingerprint is { } existingFingerprint && !lookupHashes.MayMatch(existingFingerprint))
						{
							AssertNoMatch(existing, dataContext, expressions);

							survivors.Add(existing);
							continue;
						}

						// No QueryFlags check: flags are pinned by the bucket key, so every
						// surviving entry already shares this add's QueryFlags.
						if (existing.Query.Compare(dataContext, expressions, ref dynamicAccessorResults, out _))
						{
							duplicate = existing;
						}

						survivors.Add(existing);
					}

					if (duplicate != null)
					{
						if (survivors.Count != current.Length)
						{
							Volatile.Write(ref bucket.Entries, survivors.ToArray());
							AdjustEntryCount(survivors.Count - current.Length);
						}

						// Another thread already added an equivalent query. Refresh its idle deadline,
						// but do not count this as a cache hit.
						RecordAccess(duplicate, now, countHit: false);

						return;
					}

					var removedEntries = current.Length - survivors.Count;

					while (CountIndistinguishable(survivors, fingerprint) >= BucketCap)
					{
						var victimIndex = FindBucketVictimIndex(survivors, fingerprint);
						survivors.RemoveAt(victimIndex);
						removedEntries++;
					}

					while (survivors.Count >= BucketEntryCap)
					{
						var victimIndex = FindBucketVictimIndex(survivors);
						survivors.RemoveAt(victimIndex);
						removedEntries++;
					}

					survivors.Add(new Entry
					{
						Query            = query,
						Fingerprint      = fingerprint,
						LastAccessTicks  = now,
						LastSweepTicks   = now,
						BaseTimeoutTicks = baseTimeoutTicks,
						ExpiresAtTicks   = SaturatingAdd(now, baseTimeoutTicks),
						HitsSinceSweep   = 0,
						HitsPerHour      = 0,
					});

					Volatile.Write(ref bucket.Entries, survivors.ToArray());
					AdjustEntryCount(1 - removedEntries);

					added = true;
				}

				if (added)
					MaybeTrimGlobal();

				return;
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static CacheKey BuildKey(
			Type              resultType,
			IDataContext      dataContext,
			IQueryExpressions expressions,
			QueryFlags        queryFlags)
		{
			// InlineParameters and HasEntityServiceInterceptor are already encoded in queryFlags
			// by QueryFlagsHelper.GetQueryFlags — they don't need separate CacheKey fields.
			var chainHash = ComputeChainHash(expressions.MainExpression);

			return new CacheKey(
				resultType,
				dataContext.GetType(),
				dataContext.ConfigurationID,
				queryFlags,
				chainHash);
		}

		/// <summary>
		/// Walks the LINQ source chain from <paramref name="main"/> for up to 8 levels and
		/// hashes each method/member identity.
		/// </summary>
		static int ComputeChainHash(Expression main)
		{
			var hash    = new HashCode();
			var current = (Expression?)main;

			for (var depth = 0; current != null && depth < 8; depth++)
			{
				switch (current)
				{
					case MethodCallExpression mc:
						hash.Add(mc.Method);
						current = mc.Arguments.Count > 0 ? mc.Arguments[0] : null;
						break;

					case MemberExpression me:
						hash.Add(me.Member);
						current = me.Expression;
						break;

					default:
						hash.Add(current.NodeType);
						hash.Add(current.Type);
						current = null;
						break;
				}
			}

			return hash.ToHashCode();
		}

		TimeSpan ResolveBaseTimeout(IDataContext dataContext)
			=> IdleTimeoutOverride ?? dataContext.Options.LinqOptions.CacheSlidingExpirationOrDefault;

		long ResolveSweepIntervalStopwatchTicks()
		{
			var interval = SweepIntervalOverride ?? TimeSpan.FromMilliseconds(DefaultSweepIntervalMs);
			return ToStopwatchTicks(interval);
		}

		int ResolveMaxEntries()
		{
			var value = MaxEntriesOverride ?? DefaultMaxEntries;
			return value < 0 ? 0 : value;
		}

		void MaybeSweepGlobal(long now)
		{
			var interval = ResolveSweepIntervalStopwatchTicks();
			var last     = Interlocked.Read(ref _lastSweepTicks);

			if (interval > 0 && now - last < interval)
				return;

			QueueGlobalMaintenance(now);
		}

		void MaybeTrimGlobal()
		{
			var maxEntries = ResolveMaxEntries();

			if (Interlocked.Read(ref _entryCount) <= maxEntries)
				return;

			QueueGlobalMaintenance(Stopwatch.GetTimestamp());
		}

		void QueueGlobalMaintenance(long now)
		{
			if (Interlocked.CompareExchange(ref _sweepRunning, 1, 0) != 0)
				return;

			// Advance _lastSweepTicks *before* enqueuing, not after. The queued worker resets
			// _sweepRunning when it finishes, and on a hot thread pool it can run to completion
			// before this method returns. If the timestamp were advanced after the enqueue, that
			// window would let a concurrent MaybeSweepGlobal observe a stale _lastSweepTicks plus
			// an already-freed _sweepRunning and schedule a redundant sweep. Setting it here keeps
			// the debounce timestamp current before the worker can free the flag. The only cost is
			// that a failed/throwing enqueue (OOM, shutdown) leaves the timestamp advanced, skipping
			// at most one sweep interval — benign, and far cheaper than the redundant-sweep race.
			Interlocked.Exchange(ref _lastSweepTicks, now);

			var queued = false;
			try
			{
				queued = ThreadPool.UnsafeQueueUserWorkItem(static state =>
				{
					var cache = (QueryCache)state!;

					try
					{
						cache.SweepGlobal();
					}
					finally
					{
						Interlocked.Exchange(ref cache._sweepRunning, 0);
					}
				}, this);
			}
			finally
			{
				if (!queued)
					Interlocked.Exchange(ref _sweepRunning, 0);
			}
		}

		void SweepGlobal()
		{
			var version = Volatile.Read(ref _version);

			foreach (var pair in _cache)
			{
				var bucket = pair.Value;

				lock (bucket.SyncRoot)
				{
					var current = Volatile.Read(ref bucket.Entries);

					if (bucket.Version != version || Volatile.Read(ref bucket.Removed) != 0)
					{
						RemoveBucketFromCache(pair.Key, bucket, current.Length);
						continue;
					}

					if (current.Length == 0)
					{
						RemoveBucketFromCache(pair.Key, bucket, 0);
						continue;
					}

					var now = Stopwatch.GetTimestamp();

					// Lazily allocated only once the first expired entry is found. The hit-rate /
					// deadline updates below run on every entry regardless, but in the steady-state
					// case (nothing expired) the bucket is left untouched with zero allocation —
					// avoiding a discarded List per surviving bucket on every sweep.
					List<Entry>? survivors = null;

					for (var i = 0; i < current.Length; i++)
					{
						var entry = current[i];

						UpdateHitRate(entry, now);
						ExtendDeadlineFromLastAccess(entry, now, includePendingHits: false);

						if (IsExpired(entry, now))
						{
							// Back-fill the entries kept so far, then drop this one.
							if (survivors == null)
							{
								survivors = new List<Entry>(current.Length);
								for (var j = 0; j < i; j++)
									survivors.Add(current[j]);
							}

							continue;
						}

						survivors?.Add(entry);
					}

					if (survivors == null)
						continue;

					if (survivors.Count == 0)
					{
						RemoveBucketFromCache(pair.Key, bucket, current.Length);
					}
					else
					{
						Volatile.Write(ref bucket.Entries, survivors.ToArray());
						AdjustEntryCount(survivors.Count - current.Length);
					}
				}
			}

			TrimGlobalToCapacity(ResolveMaxEntries());
		}

		void TrimGlobalToCapacity(int maxEntries)
		{
			if (maxEntries < 0)
				maxEntries = 0;

			var overage = Interlocked.Read(ref _entryCount) - maxEntries;

			if (overage <= 0)
				return;

			var version = Volatile.Read(ref _version);

			// overage > 0 only means the approximate _entryCount exceeds the cap; it does not
			// guarantee any live candidate exists, because _entryCount can count entries in
			// stale/removed buckets that the loop below skips. Allocate the list lazily so the
			// "counter drift, no live candidates" case costs nothing.
			List<TrimCandidate>? candidates = null;

			foreach (var pair in _cache)
			{
				var bucket = pair.Value;

				if (bucket.Version != version || Volatile.Read(ref bucket.Removed) != 0)
					continue;

				var entries = Volatile.Read(ref bucket.Entries);

				for (var i = 0; i < entries.Length; i++)
					(candidates ??= new List<TrimCandidate>()).Add(new TrimCandidate(pair.Key, bucket, entries[i]));
			}

			if (candidates == null)
				return;

			candidates.Sort(static (left, right) =>
			{
				var byExpiry = left.ExpiresAtTicks.CompareTo(right.ExpiresAtTicks);
				if (byExpiry != 0)
					return byExpiry;

				var byAccess = left.LastAccessTicks.CompareTo(right.LastAccessTicks);
				if (byAccess != 0)
					return byAccess;

				return left.HitsPerHour.CompareTo(right.HitsPerHour);
			});

			var target = overage > candidates.Count ? candidates.Count : (int)overage;
			var removed = 0;

			for (var i = 0; i < candidates.Count && removed < target; i++)
			{
				if (RemoveEntryFromBucket(candidates[i]))
					removed++;
			}
		}

		bool RemoveEntryFromBucket(TrimCandidate candidate)
		{
			var bucket = candidate.Bucket;

			lock (bucket.SyncRoot)
			{
				if (bucket.Version != Volatile.Read(ref _version) || Volatile.Read(ref bucket.Removed) != 0)
					return false;

				var current = Volatile.Read(ref bucket.Entries);
				var index   = Array.IndexOf(current, candidate.Entry);

				if (index < 0)
					return false;

				if (current.Length == 1)
					return RemoveBucketFromCache(candidate.Key, bucket, 1);

				var next = new Entry[current.Length - 1];

				if (index > 0)
					Array.Copy(current, 0, next, 0, index);

				if (index < current.Length - 1)
					Array.Copy(current, index + 1, next, index, current.Length - index - 1);

				Volatile.Write(ref bucket.Entries, next);
				AdjustEntryCount(-1);

				return true;
			}
		}

		bool RemoveBucketFromCache(CacheKey key, Bucket bucket, int removedEntryCount)
		{
			if (!TryRemovePair(key, bucket))
				return false;

			Volatile.Write(ref bucket.Removed, 1);
			Volatile.Write(ref bucket.Entries, Array.Empty<Entry>());
			AdjustEntryCount(-removedEntryCount);

			return true;
		}

		bool TryRemovePair(CacheKey key, Bucket bucket)
		{
			return ((ICollection<KeyValuePair<CacheKey, Bucket>>)_cache)
				.Remove(new KeyValuePair<CacheKey, Bucket>(key, bucket));
		}

		void AdjustEntryCount(long delta)
		{
			if (delta == 0)
				return;

			if (delta > 0)
			{
				Interlocked.Add(ref _entryCount, delta);
				return;
			}

			while (true)
			{
				var current = Interlocked.Read(ref _entryCount);
				var next    = current + delta;

				if (next < 0)
					next = 0;

				if (Interlocked.CompareExchange(ref _entryCount, next, current) == current)
					return;
			}
		}

		// Hot-path hits sample the heavyweight deadline-extension work to avoid hammering
		// LastAccessTicks / ExpiresAtTicks (and their cache lines) on every single hit.
		// Sampling is gated on elapsed time, hit count, and the entry's base timeout:
		// - Within MinUpdateIntervalTicks of the last update, only 1 / 16 hits triggers
		//   the full update — protects hot-cache cache-line contention.
		// - Beyond MinUpdateIntervalTicks since the last update, every hit triggers a
		//   full update — guarantees an infrequently-hit query (e.g. once every few
		//   minutes) reliably refreshes its deadline before the base timeout expires.
		// - When BaseTimeoutTicks <= MinUpdateIntervalTicks, sampling is disabled
		//   entirely. The worst-case wait until the next sampled extension is one
		//   MinUpdateIntervalTicks; below that, a sequence of skipped hits could let
		//   a hot entry expire between sampled extensions.
		const long HitSampleMask = 0xF;
		static readonly long MinUpdateIntervalTicks = ToStopwatchTicks(TimeSpan.FromMilliseconds(100));

		static void RecordAccess(Entry entry, long now, bool countHit)
		{
			var baseTimeoutTicks = Interlocked.Read(ref entry.BaseTimeoutTicks);

			if (countHit)
			{
				// Always increment — the rate metric needs every hit counted.
				var hits       = Interlocked.Increment(ref entry.HitsSinceSweep);
				var lastAccess = Interlocked.Read     (ref entry.LastAccessTicks);
				var elapsed    = now - lastAccess;

				// Skip the heavyweight write path only on hot-frequency hits within the
				// sampling window AND when the base timeout is comfortably larger than
				// the window. Outside the window (slow path), on the sampled hit
				// (hits & mask == 1), or with a sub-window base timeout, fall through to
				// the full update.
				if (elapsed < MinUpdateIntervalTicks
					&& baseTimeoutTicks > MinUpdateIntervalTicks
					&& (hits & HitSampleMask) != 1)
					return;
			}

			Interlocked.Exchange(ref entry.LastAccessTicks, now);

			var hitsPerHour  = EffectiveHitsPerHourForDeadline(entry, now, includePendingHits: true);
			var timeoutTicks = EffectiveTimeoutTicks(hitsPerHour, baseTimeoutTicks);

			ExtendExpiresAt(entry, SaturatingAdd(now, timeoutTicks));
		}

		static void ExtendDeadlineFromLastAccess(Entry entry, long now, bool includePendingHits)
		{
			var lastAccessTicks  = Interlocked.Read(ref entry.LastAccessTicks);
			var baseTimeoutTicks = Interlocked.Read(ref entry.BaseTimeoutTicks);
			var hitsPerHour      = EffectiveHitsPerHourForDeadline(entry, now, includePendingHits);
			var timeoutTicks     = EffectiveTimeoutTicks(hitsPerHour, baseTimeoutTicks);

			ExtendExpiresAt(entry, SaturatingAdd(lastAccessTicks, timeoutTicks));
		}

		static int EffectiveHitsPerHourForDeadline(Entry entry, long now, bool includePendingHits)
		{
			var hitsPerHour = Volatile.Read(ref entry.HitsPerHour);

			if (!includePendingHits)
				return hitsPerHour;

			var pendingHits = Interlocked.Read(ref entry.HitsSinceSweep);

			if (pendingHits < PendingHitPromotionMinHits)
				return hitsPerHour;

			var lastSweepTicks = Interlocked.Read(ref entry.LastSweepTicks);
			var elapsedTicks   = now - lastSweepTicks;

			if (elapsedTicks < MinimumHitRateWindowTicks)
				return hitsPerHour;

			var pendingRate = CalculateHitsPerHour(pendingHits, elapsedTicks);

			return pendingRate > hitsPerHour ? pendingRate : hitsPerHour;
		}

		static void ExtendExpiresAt(Entry entry, long candidateExpiresAtTicks)
		{
			while (true)
			{
				var current = Interlocked.Read(ref entry.ExpiresAtTicks);

				if (candidateExpiresAtTicks <= current)
					return;

				if (Interlocked.CompareExchange(ref entry.ExpiresAtTicks, candidateExpiresAtTicks, current) == current)
					return;
			}
		}

		static bool IsExpired(Entry entry, long now)
			=> now > Interlocked.Read(ref entry.ExpiresAtTicks);

		static void UpdateHitRate(Entry entry, long now)
		{
			var lastSweepTicks = Interlocked.Read(ref entry.LastSweepTicks);
			var elapsedTicks   = now - lastSweepTicks;

			if (elapsedTicks <= 0)
				return;

			var observedHits = Interlocked.Read(ref entry.HitsSinceSweep);

			// Do not let frequent capacity trims cause artificial decay/promotions on tiny windows.
			if (elapsedTicks < MinimumHitRateWindowTicks && observedHits < PendingHitPromotionMinHits)
				return;

			var hits = Interlocked.Exchange(ref entry.HitsSinceSweep, 0);

			var rateWindowTicks = elapsedTicks < MinimumHitRateWindowTicks
				? MinimumHitRateWindowTicks
				: elapsedTicks;

			var instantRate = CalculateHitsPerHour(hits, rateWindowTicks);
			var previous    = Volatile.Read(ref entry.HitsPerHour);

			var blended = previous == 0
				? instantRate
				: (int)(((long)previous + instantRate) / 2);

			Volatile.Write(ref entry.HitsPerHour, blended);
			Interlocked.Exchange(ref entry.LastSweepTicks, now);
		}

		static int CalculateHitsPerHour(long hits, long elapsedTicks)
		{
			if (hits <= 0)
				return 0;

			if (elapsedTicks <= 0)
				return hits >= int.MaxValue ? int.MaxValue : (int)hits;

			var rate = hits * 3600d * Stopwatch.Frequency / elapsedTicks;

			if (rate >= int.MaxValue)
				return int.MaxValue;

			if (rate <= 0)
				return 0;

			return (int)rate;
		}

		/// <summary>
		/// Effective idle timeout in stopwatch ticks.
		/// Tiers:
		/// &lt; 5/hr   => 1x base
		/// &lt; 50/hr  => 4x base
		/// &lt; 500/hr => 12x base
		/// >= 500/hr => 24x base
		/// </summary>
		static long EffectiveTimeoutTicks(int hitsPerHour, long baseTimeoutTicks)
		{
			if (baseTimeoutTicks <= 0)
				return 0;

			var multiplier = hitsPerHour switch
			{
				<   5 =>  1,
				<  50 =>  4,
				< 500 => 12,
				_     => 24,
			};

			if (baseTimeoutTicks > long.MaxValue / multiplier)
				return long.MaxValue;

			return baseTimeoutTicks * multiplier;
		}

		// Integer-only: hosts that unmask FPU exceptions (C++Builder, Delphi) crash the x86 JIT
		// on a double compared against long.MaxValue (#6042).
		static long ToStopwatchTicks(TimeSpan value)
		{
			if (value <= TimeSpan.Zero)
				return 0;

			var frequency = Stopwatch.Frequency;
			var seconds   = value.Ticks / TimeSpan.TicksPerSecond;
			var remainder = value.Ticks % TimeSpan.TicksPerSecond;

			if (seconds > long.MaxValue / frequency)
				return long.MaxValue;

			var fraction = (remainder * frequency + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond;

			return SaturatingAdd(seconds * frequency, fraction);
		}

		static long SaturatingAdd(long left, long right)
		{
			if (right <= 0)
				return left;

			if (left > long.MaxValue - right)
				return long.MaxValue;

			return left + right;
		}

		static int FindBucketVictimIndex(List<Entry> entries)
		{
			var victimIndex = 0;

			for (var i = 1; i < entries.Count; i++)
			{
				if (CompareForEviction(entries[i], entries[victimIndex]) < 0)
					victimIndex = i;
			}

			return victimIndex;
		}

		// The entry to evict among those with the fingerprint of the entry being added.
		static int FindBucketVictimIndex(List<Entry> entries, QueryFingerprint? fingerprint)
		{
			var victimIndex = -1;

			for (var i = 0; i < entries.Count; i++)
			{
				if (!QueryFingerprint.AreIndistinguishable(entries[i].Fingerprint, fingerprint))
					continue;

				if (victimIndex < 0 || CompareForEviction(entries[i], entries[victimIndex]) < 0)
					victimIndex = i;
			}

			return victimIndex;
		}

		static int CountIndistinguishable(List<Entry> entries, QueryFingerprint? fingerprint)
		{
			var count = 0;

			foreach (var entry in entries)
			{
				if (QueryFingerprint.AreIndistinguishable(entry.Fingerprint, fingerprint))
					count++;
			}

			return count;
		}

		static int CompareForEviction(Entry left, Entry right)
		{
			var leftExpires  = Interlocked.Read(ref left.ExpiresAtTicks);
			var rightExpires = Interlocked.Read(ref right.ExpiresAtTicks);

			var byExpiry = leftExpires.CompareTo(rightExpires);

			if (byExpiry != 0)
				return byExpiry;

			var leftAccess  = Interlocked.Read(ref left.LastAccessTicks);
			var rightAccess = Interlocked.Read(ref right.LastAccessTicks);

			var byAccess = leftAccess.CompareTo(rightAccess);

			if (byAccess != 0)
				return byAccess;

			var leftRate  = Volatile.Read(ref left.HitsPerHour);
			var rightRate = Volatile.Read(ref right.HitsPerHour);

			return leftRate.CompareTo(rightRate);
		}

#if BUGCHECK
		// ---- Test diagnostics — Release builds don't see these. ----

		/// <summary>Number of buckets currently in the dictionary.</summary>
		public int BucketCount => _cache.Count;

		/// <summary>Total entries across all buckets (live walk; not the approximate counter).</summary>
		public int CountEntries()
		{
			var total = 0;

			foreach (var pair in _cache)
				total += Volatile.Read(ref pair.Value.Entries).Length;

			return total;
		}

		/// <summary>The same approximate counter the cap-trim path uses.</summary>
		public long ApproximateEntryCount => Interlocked.Read(ref _entryCount);

		/// <summary>
		/// Synchronously sweep all buckets. Bypasses the thread-pool offload + the
		/// sweep-interval CAS so tests are deterministic. Eviction uses each entry's
		/// captured <c>BaseTimeoutTicks</c>.
		/// </summary>
		public void RunSweepNow()
		{
			Interlocked.Exchange(ref _lastSweepTicks, Stopwatch.GetTimestamp());
			SweepGlobal();
		}

		/// <summary>Per-bucket entry count for the supplied lookup key shape.</summary>
		public int CountEntriesInBucket(Type resultType, IDataContext dataContext, IQueryExpressions expressions, QueryFlags queryFlags)
		{
			var key = BuildKey(resultType, dataContext, expressions, queryFlags);
			return _cache.TryGetValue(key, out var bucket) ? Volatile.Read(ref bucket.Entries).Length : 0;
		}

		/// <summary>
		/// Bump an entry's hit-count fields without going through TryFind (which needs a real
		/// <see cref="Query.CompareInfo"/> populated by <c>ExpressionBuilder</c>).
		/// Used by tests that exercise the hit-rate / pending-hit-promotion logic.
		/// Hits land on the most recently added entry in the matching bucket — TryAdd
		/// appends to the survivors list, so the newest entry sits at the end of the array.
		/// </summary>
		public bool TrySimulateHits(Type resultType, IDataContext dataContext, IQueryExpressions expressions, QueryFlags queryFlags, int hits)
		{
			var key = BuildKey(resultType, dataContext, expressions, queryFlags);

			if (!_cache.TryGetValue(key, out var bucket))
				return false;

			var entries = Volatile.Read(ref bucket.Entries);

			if (entries.Length == 0)
				return false;

			var entry = entries[entries.Length - 1];
			var now   = Stopwatch.GetTimestamp();

			Interlocked.Add     (ref entry.HitsSinceSweep,  hits);
			Interlocked.Exchange(ref entry.LastAccessTicks, now);

			return true;
		}
#endif
	}
}
