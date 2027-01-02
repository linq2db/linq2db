#if !NETFRAMEWORK
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Diagnostics.NETCore.Client;

using NUnit.Framework;
using NUnit.Framework.Internal;

using Shouldly;

using Tests.Remote;

namespace Tests.Infrastructure
{
	/// <summary>
	/// The process dump written for a remote call that gets no answer (<see cref="HungRequestDumpHandler"/>).
	/// </summary>
	[TestFixture]
	public class HungRequestDumpHandlerTests : TestBase
	{
		static readonly TimeSpan _threshold     = TimeSpan.FromMilliseconds(200);
		static readonly TimeSpan _clientTimeout = TimeSpan.FromSeconds(5);
		static readonly TimeSpan _failLimit     = TimeSpan.FromSeconds(60);

		[Test]
		public async Task SilentRequestIsDumpedWhilePending()
		{
			using var server = new TestServer();

			var pendingAtDump = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

			using var client = CreateClient(server, _threshold, () => pendingAtDump.TrySetResult(server.Pending));

			client.Timeout = _failLimit;

			var request = client.GetAsync(TestServer.Address);
			var pending = await pendingAtDump.Task.WaitAsync(_failLimit);

			pending.ShouldBe(1);

			// an answer that comes after the dump still reaches the caller
			server.Answer();

			using var response = await request;

			response.StatusCode.ShouldBe(HttpStatusCode.OK);
		}

		[Test]
		public async Task SilentRequestEndsAtTheClientTimeout([Values] bool dumpFails)
		{
			using var server = new TestServer();

			var dumps = 0;

			using var client = CreateClient(server, _threshold, () =>
			{
				Interlocked.Increment(ref dumps);

				if (dumpFails)
					throw new InvalidOperationException("no space left");
			});

			await Assert.ThatAsync(
				() => client.GetAsync(TestServer.Address),
				Throws.TypeOf<TaskCanceledException>().With.InnerException.TypeOf<TimeoutException>());

			dumps.ShouldBe(1);

			var output = TestExecutionContext.CurrentContext.CurrentResult.Output;

			output
				.Contains("no space left", StringComparison.Ordinal)
				.ShouldBe(dumpFails);
		}

		[Test]
		public async Task StuckDumpDoesNotDelayTheClientTimeout()
		{
			using var server  = new TestServer();
			using var release = new ManualResetEventSlim();

			var dumpStarted = false;

			using var client = CreateClient(server, _threshold, () =>
			{
				dumpStarted = true;
				release.Wait();
			});

			try
			{
				await Assert.ThatAsync(
					() => client
						.GetAsync(TestServer.Address)
						.WaitAsync(_failLimit),
					Throws.TypeOf<TaskCanceledException>().With.InnerException.TypeOf<TimeoutException>());

				dumpStarted.ShouldBeTrue();
			}
			finally
			{
				release.Set();
			}
		}

		[Test]
		public async Task SilentRequestsShareOneDump()
		{
			using var server = new TestServer();

			var dumps = 0;

			using var client = CreateClient(server, _threshold, () => Interlocked.Increment(ref dumps));

			var first  = client.GetAsync(TestServer.Address);
			var second = client.GetAsync(TestServer.Address);

			await Assert.ThatAsync(() => first,  Throws.TypeOf<TaskCanceledException>());
			await Assert.ThatAsync(() => second, Throws.TypeOf<TaskCanceledException>());

			dumps.ShouldBe(1);
		}

		[Test]
		public async Task AnsweredRequestIsNotDumped()
		{
			using var server = new TestServer();

			var dumps     = 0;
			var threshold = TimeSpan.FromSeconds(2);

			using var client = CreateClient(server, threshold, () => Interlocked.Increment(ref dumps));

			server.Answer();

			using var response = await client.GetAsync(TestServer.Address);

			await Task.Delay(threshold + TimeSpan.FromSeconds(1));

			dumps.ShouldBe(0);
		}

		// A real dump, of the small kind. It freezes the process for a second or two, so nothing may run beside it.
		[Test, NonParallelizable]
		public void DumpIsWrittenToTheDirectory()
		{
			var directory = Path.Combine(Path.GetTempPath(), $"linq2db-dump-{Guid.NewGuid():N}");

			try
			{
				var path = HungRequestDumpHandler.WriteDump(directory, DumpType.Normal);

				Path
					.GetDirectoryName(path)
					.ShouldBe(directory);

				var length = new FileInfo(path).Length;

				length.ShouldBeGreaterThan(0);

				TestExecutionContext.CurrentContext.CurrentResult.Output.ShouldContain(path);
			}
			finally
			{
				if (Directory.Exists(directory))
					Directory.Delete(directory, recursive: true);
			}
		}

		[Test]
		public void HandlerIsUsedWhenTheRunHasAResultsDirectory()
		{
			using var server  = new TestServer();
			using var handler = HungRequestDumpHandler.Watch(server);

			if (TestCommandLine.ResultsDirectory == null)
				handler.ShouldBeSameAs(server);
			else
				handler.ShouldBeOfType<HungRequestDumpHandler>();
		}

		// CI deletes the binaries folder after the suite, and a relative path would lead there once the tests have
		// changed the current directory.
		[Test]
		public void ResultsDirectoryIsOutsideTheBinaries()
		{
			var isGiven = Environment
				.GetCommandLineArgs()
				.Any(a => a.StartsWith("--results-directory", StringComparison.Ordinal));

			if (!isGiven)
				Assert.Ignore("The run has no --results-directory.");

			var directory = TestCommandLine.ResultsDirectory.ShouldNotBeNull();

			Path
				.IsPathFullyQualified(directory)
				.ShouldBeTrue();

			directory
				.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase)
				.ShouldBeFalse(directory);
		}

		static HttpClient CreateClient(TestServer server, TimeSpan threshold, Action writeDump)
		{
			return new HttpClient(new HungRequestDumpHandler(server, threshold, writeDump), disposeHandler: false) { Timeout = _clientTimeout };
		}

		// Stays silent until Answer is called.
		sealed class TestServer : HttpMessageHandler
		{
			public static readonly Uri Address = new("http://localhost/");

			readonly TaskCompletionSource _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

			int _pending;

			public int Pending => Volatile.Read(ref _pending);

			public void Answer() => _answer.TrySetResult();

			protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
			{
				Interlocked.Increment(ref _pending);

				try
				{
					await _answer.Task.WaitAsync(cancellationToken);

					return new HttpResponseMessage(HttpStatusCode.OK);
				}
				finally
				{
					Interlocked.Decrement(ref _pending);
				}
			}
		}
	}
}
#endif
