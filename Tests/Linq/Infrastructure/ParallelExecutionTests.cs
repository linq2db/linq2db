using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Execution;
using NUnit.ParallelByResource;

using Shouldly;

namespace Tests.Infrastructure
{
	[TestFixture]
	public class ParallelExecutionTests
	{
		// GetProviders() is protected on DataSourcesBaseAttribute, so the two selection rules can only
		// be compared through derived probes.
		sealed class CreateDatabaseProbeAttribute : CreateDatabaseSourcesAttribute
		{
			public IEnumerable<string> Resolve() => GetProviders();
		}

		sealed class NorthwindProbeAttribute : NorthwindDataContextAttribute
		{
			public IEnumerable<string> Resolve() => GetProviders();
		}

		sealed class IncludeProbeAttribute : IncludeDataSourcesAttribute
		{
			public IncludeProbeAttribute(params string[] providers) : base(providers)
			{
			}

			public IEnumerable<string> Resolve() => GetProviders();
		}

		/// <summary>
		/// Under the parallel dispatcher every provider that reaches a test as an argument becomes a
		/// resource-lane key, and that lane's first test blocks on the readiness latch until the
		/// provider's <c>CreateDatabase</c> case signals it. <see cref="CreateDatabaseSourcesAttribute"/>
		/// narrows <see cref="TestConfiguration.UserProviders"/> through <c>TestConfiguration.Providers</c>
		/// while the <see cref="IncludeDataSourcesAttribute"/> family does not, so a provider outside that
		/// master list - the Northwind contexts, TestNoopProvider - is selectable as a lane key with
		/// nothing to signal it. Such a provider must be pre-marked ready, or its lane pays the full
		/// latch timeout on every run while holding the dispatcher's read lock.
		/// </summary>
		[Test]
		public void ProvidersWithoutCreateDatabaseArePreMarkedReady()
		{
			var signalled = new CreateDatabaseProbeAttribute().Resolve().ToHashSet(StringComparer.OrdinalIgnoreCase);

			var laneKeys = new NorthwindProbeAttribute().Resolve()
				.Concat(new IncludeProbeAttribute(TestProvName.NoopProvider).Resolve());

			var unsignalled = laneKeys
				.Where(p => !signalled.Contains(p))
				.Distinct(StringComparer.OrdinalIgnoreCase)
				.ToList();

			// Nothing to prove on a run that enables none of them.
			Assume.That(unsignalled, Is.Not.Empty, "no lane key without a CreateDatabase case is enabled for this run");

			foreach (var provider in unsignalled)
				CustomTestContext.IsDatabaseReady(provider).ShouldBeTrue(
					$"'{provider}' can become a resource-lane key but has no CreateDatabase case, so nothing will ever signal its readiness latch");
		}

		static LaneAssignment ClassifyCurrentTest()
		{
			var assignment = new DatabaseLaneStrategy().Classify(TestExecutionContext.CurrentContext.CurrentTest);

			assignment.ShouldNotBeNull();

			return assignment.Value;
		}

		/// <summary>
		/// A provider test goes to its provider's serial lane, and - the load-bearing part - a provider's
		/// remote (LinqService) variant maps to the <b>same</b> lane key as its direct variant, so the two
		/// never overlap on one database. Only the remote variant additionally takes the process-wide
		/// secondary mutex, because all LinqService tests share one in-process server.
		/// </summary>
		[Test]
		public void ProviderTestIsClassifiedToItsProviderLane([DataSources] string context)
		{
			var assignment = ClassifyCurrentTest();

			assignment.Disposition.ShouldBe(LaneDisposition.SerialLane);
			assignment.ResourceKey.ShouldNotBeNull();

			// The remote variant's context is the direct one plus a suffix, so a shared key shows up as the
			// key being a prefix of the context.
			context.ShouldStartWith(assignment.ResourceKey!);
			assignment.RequiresSecondaryMutex.ShouldBe(context != assignment.ResourceKey);
		}

		/// <summary>
		/// A test bound to no provider has no resource to serialize on, so it runs inline under the read
		/// gate - which still excludes it from the globally-exclusive lane.
		/// </summary>
		[Test]
		public void TestWithoutAProviderIsClassifiedGatedInline()
		{
			var assignment = ClassifyCurrentTest();

			assignment.Disposition.ShouldBe(LaneDisposition.GatedInline);
			assignment.ResourceKey.ShouldBeNull();
			assignment.RequiresSecondaryMutex.ShouldBeFalse();
		}

		/// <summary>
		/// Schema creation must be classified <see cref="LaneDisposition.Ungated"/>, keyed by its provider.
		/// This is the invariant the dispatcher's Ungated branch depends on: were a CreateDatabase case to
		/// classify as anything gated, it would run under the read gate and the provider's other tests
		/// could wait on a readiness latch nothing can reach. The key is required, since it selects the
		/// ungated lane.
		/// </summary>
		[Test]
		public void CreateDatabaseTestIsClassifiedUngated([CreateDatabaseSources] string context)
		{
			var assignment = ClassifyCurrentTest();

			assignment.Disposition.ShouldBe(LaneDisposition.Ungated);
			assignment.ResourceKey.ShouldBe(context);

			// The other dispatcher tests build their own dispatcher. The one the run installed knows its ungated
			// tests only if the host handed it the run's tests; without them [NonParallelizable] tests would
			// overlap CreateDatabase again.
			if (TestBase.ParallelExecutionEnabled)
			{
				var dispatcher = TestExecutionContext.CurrentContext.Dispatcher.ShouldBeOfType<ResourceLaneDispatcher>();

				dispatcher
					.IsPendingUngated(TestExecutionContext.CurrentContext.CurrentTest.Id)
					.ShouldBeTrue();
			}
		}

		/// <summary>
		/// The latch is what a provider's tests wait on while its schema is created, so a waiter must block
		/// until the preparing item signals and never after. <see cref="ResourceReadinessLatch.MarkReady"/>
		/// being idempotent matters because it is called from both the preparing item's teardown and the
		/// waiter's own timeout backstop.
		/// </summary>
		[Test]
		public void ReadinessLatchGatesUntilSignalled()
		{
			var latch = new ResourceReadinessLatch();

			latch.WaitReady("db", TimeSpan.Zero).ShouldBeFalse("an unsignalled key must not report ready");

			latch.MarkReady("db");
			latch.WaitReady("db", TimeSpan.Zero).ShouldBeTrue("a signalled key must report ready without waiting");

			latch.MarkReady("db");
			latch.WaitReady("db", TimeSpan.Zero).ShouldBeTrue("MarkReady must be idempotent");

			latch.WaitReady("other", TimeSpan.Zero).ShouldBeFalse("keys must be independent");
		}

		/// <summary>
		/// Keys are provider context names, which reach the latch from both the test arguments and the
		/// remote-suffix-stripped form, so the default comparer has to be case-insensitive.
		/// </summary>
		[Test]
		public void ReadinessLatchKeysAreCaseInsensitiveByDefault()
		{
			var latch = new ResourceReadinessLatch();

			latch.MarkReady("SQLite.MS");
			latch.WaitReady("sqlite.ms", TimeSpan.Zero).ShouldBeTrue();

			var ordinal = new ResourceReadinessLatch(StringComparer.Ordinal);

			ordinal.MarkReady("SQLite.MS");
			ordinal.WaitReady("sqlite.ms", TimeSpan.Zero).ShouldBeFalse("an explicit comparer must be honoured");
		}

		const string UngatedTestName = "DispatcherProbeUngated";
		const string WaitMessage     = "exclusive-wait-ungated";

		static readonly TimeSpan _hangLimit = TimeSpan.FromSeconds(60);

		sealed class ProbeStrategy : IResourceLaneStrategy
		{
			public LaneAssignment? Classify(ITest test)
			{
				return test.Name == UngatedTestName
					? LaneAssignment.Ungated("db")
					: LaneAssignment.GatedInline();
			}
		}

		sealed class UnusedDispatcher : IWorkItemDispatcher
		{
			public int LevelOfParallelism => 1;

			public void Start(WorkItem topLevelWorkItem) => throw new InvalidOperationException();

			public void Dispatch(WorkItem work) => throw new InvalidOperationException();

			public void CancelRun()
			{
			}
		}

		sealed class ProbeWorkItem : WorkItem
		{
			readonly Action               _body;
			readonly ManualResetEventSlim _finished = new();

			public ProbeWorkItem(Test test, Action body)
				: base(test, TestFilter.Empty)
			{
				_body = body;

				// A context of its own has no listener, so the item is not reported as a test of this run.
				InitializeContext(new TestExecutionContext());
			}

			protected override void PerformWork()
			{
				_body();
				WorkItemComplete();
				_finished.Set();
			}

			public void AssertFinished()
			{
				_finished
					.Wait(_hangLimit)
					.ShouldBeTrue("the dispatcher did not run the item");
			}
		}

		sealed class DispatcherProbe : IParallelDiagnostics, IDisposable
		{
			readonly ResourceLaneDispatcher  _dispatcher;
			readonly ConcurrentQueue<string> _messages = new();

			public DispatcherProbe(TimeSpan ungatedTimeout, params ITest[]? activeTests)
			{
				// The lane thread would inherit the context of the running test and report the timeout in the
				// output of this run, where it reads as a lost CreateDatabase.
				using (ExecutionContext.SuppressFlow())
					_dispatcher = new ResourceLaneDispatcher(new UnusedDispatcher(), new ProbeStrategy(), 1, this, activeTests, ungatedTimeout);
			}

			public int CountMessages(string prefix) => _messages.Count(m => m.StartsWith(prefix, StringComparison.Ordinal));

			public ProbeWorkItem Dispatch(Test test, Action body)
			{
				var item = new ProbeWorkItem(test, body);

				// The thread of the running test holds the gate of the real dispatcher, and a dispatch from such
				// a thread runs the item inline instead of on a lane.
				var thread = new Thread(() => _dispatcher.Dispatch(item));
				thread.Start();
				thread.Join();

				return item;
			}

			public void Cancel() => _dispatcher.CancelRun();

			public void Dispose() => _dispatcher.Shutdown(_messages.Enqueue, _hangLimit);

			void IParallelDiagnostics.Log(string message) => _messages.Enqueue(message);
		}

		static TestSuite UngatedTest() => new TestSuite(UngatedTestName);

		static TestSuite NonParallelTest() => MarkNonParallel(new TestSuite("DispatcherProbeExclusive"));

		static TestSuite MarkNonParallel(TestSuite test)
		{
			test.Properties.Set(PropertyNames.ParallelScope, ParallelScope.None);

			return test;
		}

		/// <summary>
		/// A <c>[NonParallelizable]</c> test may change process-global state, and an ungated item takes no lock
		/// that would exclude it. <c>DefaultValueTests</c> used to overlap <c>CreateDatabase</c> this way: the
		/// enum converter built at that moment stayed broken, and every later test that used it failed.
		/// </summary>
		[Test]
		public void ExclusiveItemWaitsForUngatedItem()
		{
			var ungatedTest = UngatedTest();

			using var exclusiveStarted = new ManualResetEventSlim();
			using var probe            = new DispatcherProbe(_hangLimit, ungatedTest);

			var overlapped = false;
			var exclusive  = probe.Dispatch(NonParallelTest(), exclusiveStarted.Set);
			var ungated    = probe.Dispatch(ungatedTest, () => overlapped = exclusiveStarted.Wait(TimeSpan.FromMilliseconds(500)));

			ungated.AssertFinished();
			exclusive.AssertFinished();
			overlapped.ShouldBeFalse();
		}

		/// <summary>
		/// An exclusive provider test waits on the readiness latch while it holds the write lock, so the ungated
		/// item that signals the latch must run regardless of that lock.
		/// </summary>
		[Test]
		public void UngatedItemRunsWhileExclusiveItemHoldsTheLock()
		{
			using var exclusiveStarted = new ManualResetEventSlim();
			using var ungatedRan       = new ManualResetEventSlim();

			var ranUnderLock = false;
			var probe        = new DispatcherProbe(_hangLimit);

			using (probe)
			{
				var exclusive = probe.Dispatch(NonParallelTest(), () =>
				{
					exclusiveStarted.Set();
					ranUnderLock = ungatedRan.Wait(TimeSpan.FromSeconds(10));
				});

				exclusiveStarted
					.Wait(_hangLimit)
					.ShouldBeTrue();

				var ungated = probe.Dispatch(UngatedTest(), ungatedRan.Set);

				exclusive.AssertFinished();
				ungated.AssertFinished();
			}

			ranUnderLock.ShouldBeTrue();
			probe
				.CountMessages("lane-item-failed")
				.ShouldBe(0);
		}

		static IEnumerable<TestCaseData> ActiveTestsWithoutUngatedItems()
		{
			yield return new TestCaseData(null)
				.SetArgDisplayNames("no list");

			yield return new TestCaseData(new object[] { new ITest[] { new TestSuite("DispatcherProbeOther") } })
				.SetArgDisplayNames("no ungated test");

			yield return new TestCaseData(new object[] { new ITest[] { MarkNonParallel(UngatedTest()) } })
				.SetArgDisplayNames("marked test");

			var child  = UngatedTest();
			var parent = MarkNonParallel(new TestSuite("DispatcherProbeParent"));
			parent.Add(child);

			yield return new TestCaseData(new object[] { new ITest[] { child } })
				.SetArgDisplayNames("marked parent");

			var grandchild  = UngatedTest();
			var middle      = new TestSuite("DispatcherProbeParent");
			var grandparent = MarkNonParallel(new TestSuite("DispatcherProbeGrandparent"));
			middle.Add(grandchild);
			grandparent.Add(middle);

			yield return new TestCaseData(new object[] { new ITest[] { grandchild } })
				.SetArgDisplayNames("marked grandparent");
		}

		/// <summary>
		/// A filtered run without <c>CreateDatabase</c> must not wait. A test under a <c>[NonParallelizable]</c>
		/// mark runs on the exclusive lane itself, so waiting for it there would only run out the timeout.
		/// </summary>
		[TestCaseSource(nameof(ActiveTestsWithoutUngatedItems))]
		public void ExclusiveItemDoesNotWaitWithoutUngatedItems(ITest[]? activeTests)
		{
			using var probe = new DispatcherProbe(TimeSpan.FromMilliseconds(100), activeTests);

			var exclusive = probe.Dispatch(NonParallelTest(), () => { });

			exclusive.AssertFinished();
			probe
				.CountMessages(WaitMessage)
				.ShouldBe(0);
		}

		/// <summary>
		/// A listed ungated item may never run, for example when its fixture fails the one-time setup. The
		/// exclusive items then start after one timeout, not one timeout each.
		/// </summary>
		[Test]
		public void ExclusiveItemsStopWaitingAfterTimeout()
		{
			using var probe = new DispatcherProbe(TimeSpan.FromMilliseconds(100), UngatedTest());

			var first  = probe.Dispatch(NonParallelTest(), () => { });
			var second = probe.Dispatch(NonParallelTest(), () => { });

			first.AssertFinished();
			second.AssertFinished();
			probe
				.CountMessages(WaitMessage)
				.ShouldBe(1);
		}

		/// <summary>
		/// A cancelled run ends only when its queued items complete, so cancelling must end the wait.
		/// </summary>
		[Test]
		public void CancelRunReleasesWaitingExclusiveItem()
		{
			using var probe = new DispatcherProbe(Timeout.InfiniteTimeSpan, UngatedTest());

			var exclusive = probe.Dispatch(NonParallelTest(), () => { });

			SpinWait
				.SpinUntil(() => probe.CountMessages(WaitMessage) == 1, _hangLimit)
				.ShouldBeTrue();

			probe.Cancel();

			exclusive.AssertFinished();
		}
	}
}
