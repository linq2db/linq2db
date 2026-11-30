using System;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.Firebird;
using LinqToDB.Internal.DataProvider;

using NUnit.Framework;

using Shouldly;

using ThreadState = System.Threading.ThreadState;

namespace Tests.Infrastructure
{
	// The provider detectors' shared database-facts cache, exercised through test detectors closed over test-defined
	// enums: each closed ProviderDetectorBase<,> has its own store, so these never touch a real provider's entries.
	[TestFixture, NonParallelizable]
	public class DatabaseInfoCacheTests : TestBase
	{
		public enum ProviderA { Default }
		public enum VersionA  { AutoDetect, V1 }
		public enum ProviderB { Default }
		public enum VersionB  { AutoDetect, V1 }

		public sealed class DetectorA : ProviderDetectorBase<ProviderA, VersionA>
		{
			public DetectorA() : base(VersionA.AutoDetect, VersionA.V1)
			{
			}

			public int                  VersionCalls;
			public ManualResetEventSlim Gate           { get; } = new(true);
			public bool                 ThrowCharsets  { get; set; }
			public Action?              OnVersionProbe { get; set; }

			public VersionA? Detect(string key) => DetectServerVersion(new ConnectionOptions(ConnectionString: key), ProviderA.Default);

			public VersionA? DetectSupplied(DbConnection connection) => DetectServerVersion(new ConnectionOptions(DbConnection: connection), ProviderA.Default);

			public override IDataProvider? DetectProvider(ConnectionOptions options) => null;
			public override IDataProvider  GetDataProvider(ConnectionOptions options, ProviderA provider, VersionA version) => throw new NotSupportedException();

			protected override VersionA? DetectServerVersion(DbConnection connection, DbTransaction? transaction)
			{
				Interlocked.Increment(ref VersionCalls);

				OnVersionProbe?.Invoke();

				Gate.Wait(TimeSpan.FromSeconds(30));

				return VersionA.V1;
			}

			public int CharsetCalls;

			protected override IdentifierCharsets? DetectIdentifierCharsets(DbConnection connection, DbTransaction? transaction, VersionA? serverVersion)
			{
				Interlocked.Increment(ref CharsetCalls);

				if (ThrowCharsets)
					throw new InvalidOperationException("charset read failed");

				return IdentifierCharsets.Unicode;
			}

			protected override DbConnection CreateConnection(ProviderA provider, string connectionString) => new TestNoopConnection(connectionString);
		}

		public sealed class DetectorB : ProviderDetectorBase<ProviderB, VersionB>
		{
			public DetectorB() : base(VersionB.AutoDetect, VersionB.V1)
			{
			}

			public VersionB? Detect(string key) => DetectServerVersion(new ConnectionOptions(ConnectionString: key), ProviderB.Default);

			public override IDataProvider? DetectProvider(ConnectionOptions options) => null;
			public override IDataProvider  GetDataProvider(ConnectionOptions options, ProviderB provider, VersionB version) => throw new NotSupportedException();

			protected override VersionB?    DetectServerVersion(DbConnection connection, DbTransaction? transaction) => VersionB.V1;
			protected override DbConnection CreateConnection(ProviderB provider, string connectionString)              => new TestNoopConnection(connectionString);
		}

		static string NewKey()
		{
			var suffix = Guid
				.NewGuid()
				.ToString("N");

			return "key-" + suffix;
		}

		[Test]
		public void ConcurrentResolvesProbeOnce()
		{
			var detector = new DetectorA();
			var key      = NewKey();

			detector.Gate.Reset();

			var threads = Enumerable
				.Range(0, 8)
				.Select(_ => new Thread(() => detector.Detect(key)))
				.ToArray();

			foreach (var thread in threads)
				thread.Start();

			// every thread is parked - the first on the gate inside the probe, the rest on the published Lazy
			SpinWait
				.SpinUntil(() => threads.All(t => t.ThreadState.HasFlag(ThreadState.WaitSleepJoin)), TimeSpan.FromSeconds(5))
				.ShouldBeTrue();

			detector.Gate.Set();

			foreach (var thread in threads)
				thread.Join();

			detector.VersionCalls.ShouldBe(1);
		}

		[Test]
		public void CharsetFailureInsideVersionProbeIsKept()
		{
			var detector = new DetectorA { ThrowCharsets = true };
			var key      = NewKey();

			for (var i = 0; i < 2; i++)
				detector
					.Detect(key)
					.ShouldBe(VersionA.V1);

			// the failed charset read is an answer (Unknown): the version is not probed again
			detector.VersionCalls.ShouldBe(1);
		}

		// TO-26(m), A-6: a charset read failing on a caller's already-open connection inside a version probe is not the
		// database's answer: the version stays covered, and the charset route reads again.
		[Test]
		public void CharsetFailureOnOpenSuppliedConnectionIsReadAgain()
		{
			var detector   = new DetectorA { ThrowCharsets = true };
			var connection = new TestNoopConnection(NewKey());

			connection.Open();

			detector
				.DetectSupplied(connection)
				.ShouldBe(VersionA.V1);

			detector.ThrowCharsets = false;

			var options = new DataOptions()
				.UseConnection(new TestNoopProvider(), connection);

			using var db = new DataConnection(options);

			detector
				.GetIdentifierCharsets(db, probe: true)
				.ShouldBe(IdentifierCharsets.Unicode);

			detector.CharsetCalls.ShouldBe(2);
			detector.VersionCalls.ShouldBe(1);
		}

		[Test]
		public void ClearCacheAddressesOneDetector()
		{
			var a   = new DetectorA();
			var b   = new DetectorB();
			var key = NewKey();

			a.Detect(key);
			b.Detect(key);

			DetectorA.ClearCache();

			a
				.TryGetCachedServerVersion(key, out _)
				.ShouldBeFalse();

			b
				.TryGetCachedServerVersion(key, out _)
				.ShouldBeTrue();
		}

		[Test]
		public void ReentrantProbeDoesNotCorruptTheEntry()
		{
			var detector = new DetectorA();
			var key      = NewKey();

			Exception? inner = null;

			detector.OnVersionProbe = () =>
			{
				detector.OnVersionProbe = null;

				try
				{
					detector.Detect(key);
				}
				catch (Exception ex)
				{
					inner = ex;
				}
			};

			detector
				.Detect(key)
				.ShouldBe(VersionA.V1);

			inner.ShouldBeOfType<InvalidOperationException>();

			detector
				.TryGetCachedServerVersion(key, out var cached)
				.ShouldBeTrue();

			cached.ShouldBe(VersionA.V1);
			detector.VersionCalls.ShouldBe(1);
		}

		[Test]
		public void ClearCacheDuringProbeIsNotUndone()
		{
			var detector = new DetectorA();
			var key      = NewKey();

			detector.Gate.Reset();

			var thread = new Thread(() => detector.Detect(key));

			thread.Start();

			SpinWait
				.SpinUntil(() => Volatile.Read(ref detector.VersionCalls) == 1, TimeSpan.FromSeconds(5))
				.ShouldBeTrue();

			DetectorA.ClearCache();

			detector.Gate.Set();
			thread.Join();

			detector.Detect(key);

			detector.VersionCalls.ShouldBe(2);
		}

		// A supplied connection whose driver rewrites ConnectionString while the probe runs (Npgsql on first open).
		static (TestNoopConnection raw, string canonical) RewritingConnection(DetectorA detector)
		{
			var suffix    = NewKey();
			var raw       = new TestNoopConnection("raw-" + suffix);
			var canonical = "canonical-" + suffix;

			detector.OnVersionProbe = () => raw.ConnectionString = canonical;

			return (raw, canonical);
		}

		[Test]
		public void SuppliedKeyRewrittenByProbeIsFiledUnderBoth()
		{
			var detector                = new DetectorA();
			var (connection, rewritten) = RewritingConnection(detector);

			detector
				.DetectSupplied(connection)
				.ShouldBe(VersionA.V1);

			detector.OnVersionProbe = null;

			detector.DetectSupplied(connection);
			detector.DetectSupplied(new TestNoopConnection(rewritten));

			detector.VersionCalls.ShouldBe(1);
		}

		[Test]
		public void SuppliedKeyAliasNotFiledAfterClearDuringProbe()
		{
			var detector                = new DetectorA();
			var (connection, rewritten) = RewritingConnection(detector);

			detector.OnVersionProbe = () =>
			{
				connection.ConnectionString = rewritten;
				DetectorA.ClearCache();
			};

			detector.DetectSupplied(connection);
			detector.OnVersionProbe = null;

			detector.DetectSupplied(new TestNoopConnection(rewritten));

			detector.VersionCalls.ShouldBe(2);
		}

		// a driver whose ConnectionString or Database getter throws on a closed connection
		sealed class ThrowingGetterConnection(bool connectionStringThrows) : TestNoopConnection("throwing")
		{
			[AllowNull]
			public override string ConnectionString
			{
				get => connectionStringThrows ? throw new InvalidOperationException("closed") : "throwing";
				set { }
			}

			public override string Database => connectionStringThrows ? "db" : throw new InvalidOperationException("closed");
		}

		[Test]
		public void SuppliedKeyThrowingGetterProbesUncached([Values] bool connectionStringThrows)
		{
			var detector = new DetectorA();

			for (var i = 0; i < 2; i++)
				detector
					.DetectSupplied(new ThrowingGetterConnection(connectionStringThrows))
					.ShouldBe(VersionA.V1);

			detector.VersionCalls.ShouldBe(2);
		}

		[Test]
		public void FirebirdMalformedConnectionStringConstructs()
		{
			const string connectionString = "DataSource=localhost;charset";

			Assert.That(() => new DbConnectionStringBuilder { ConnectionString = connectionString }, Throws.ArgumentException);

			var provider = FirebirdTools.GetDataProvider(FirebirdVersion.v3);
			var options  = new DataOptions()
				.UseConnectionString(provider, connectionString);

			using var db = new DataConnection(options);

			db.ConnectionString.ShouldBe(connectionString);
		}
	}
}
