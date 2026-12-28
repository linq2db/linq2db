using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;

using NUnit.Framework;

using Shouldly;

namespace Tests.Infrastructure
{
	[TestFixture]
	public class RunConcurrentlyTests : TestBase
	{
		[Test]
		public void RunsEveryIndexOnceOffThePool()
		{
			const int count      = 25;
			const int maxThreads = 10;

			var runs = new ConcurrentQueue<(int Index, int ThreadId, bool OnPoolThread)>();

			RunConcurrently(
				count,
				n => runs.Enqueue((n, Environment.CurrentManagedThreadId, Thread.CurrentThread.IsThreadPoolThread)),
				maxThreads);

			var indexes = runs
				.Select(r => r.Index)
				.OrderBy(n => n);

			var threads = runs
				.Select(r => r.ThreadId)
				.Distinct()
				.Count();

			indexes.ShouldBe(Enumerable.Range(0, count));
			threads.ShouldBeLessThanOrEqualTo(maxThreads);
			runs.ShouldAllBe(r => !r.OnPoolThread);
		}

		// 30: above the default thread limit
		[Test]
		public void RunsBodiesAtTheSameTime([Values(2, 10, 30)] int count)
		{
			using var inside  = new CountdownEvent(count);
			// only bounds a failing run: the last body to arrive releases the others
			using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

			RunConcurrently(
				count,
				_ =>
				{
					inside.Signal();
					inside.Wait(timeout.Token);
				},
				maxThreads: count);

			inside.IsSet.ShouldBeTrue();
		}

		// more failures than threads: a thread has to go on after a body failed
		[Test]
		public void ReportsEveryFailureAndRunsTheRest()
		{
			const int count   = 6;
			const int failing = 3;

			var runs = new ConcurrentQueue<int>();

			var exception = Shouldly.Should.Throw<AggregateException>(() => RunConcurrently(
				count,
				n =>
				{
					runs.Enqueue(n);
					if (n < failing)
						throw new InvalidOperationException($"body {n}");
				},
				maxThreads: 2));

			var messages = exception.InnerExceptions
				.Select(e => e.Message)
				.OrderBy(m => m);

			messages.ShouldBe(new[] { "body 0", "body 1", "body 2" });
			runs.Count.ShouldBe(count);
		}

		[Test]
		public void RejectsCountsBelowOne()
		{
			Assert.That(() => RunConcurrently(0, _ => { }), Throws.TypeOf<ArgumentOutOfRangeException>());
			Assert.That(() => RunConcurrently(1, _ => { }, maxThreads: 0), Throws.TypeOf<ArgumentOutOfRangeException>());
		}
	}
}
