#if !NETFRAMEWORK
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Diagnostics.NETCore.Client;

using NUnit.Framework;

namespace Tests.Remote
{
	/// <summary>
	/// Writes a dump of the test process when a request waits too long for its response headers, so that a remote call
	/// that hangs on CI can be examined afterwards. The request itself is left alone and ends the way it would without
	/// this handler.
	/// </summary>
	public sealed class HungRequestDumpHandler : DelegatingHandler
	{
		// Less than HttpClient's default timeout of 100 seconds: once the request is cancelled, there is nothing to see.
		static readonly TimeSpan _defaultThreshold = TimeSpan.FromSeconds(90);

		readonly TimeSpan _threshold;
		readonly Action   _writeDump;

		int _dumped;

		/// <summary>
		/// Creates a handler that calls <paramref name="writeDump"/> once, for the first request that gets no response
		/// headers within <paramref name="threshold"/>.
		/// </summary>
		public HungRequestDumpHandler(HttpMessageHandler innerHandler, TimeSpan threshold, Action writeDump)
			: base(innerHandler)
		{
			_threshold = threshold;
			_writeDump = writeDump;
		}

		/// <summary>
		/// Adds the handler on top of <paramref name="innerHandler"/> when the run has a results directory to keep a dump in.
		/// </summary>
		public static HttpMessageHandler Watch(HttpMessageHandler innerHandler)
		{
			return TestCommandLine.ResultsDirectory is { } directory
				? new HungRequestDumpHandler(innerHandler, _defaultThreshold, () => WriteDump(directory, DumpType.Full))
				: innerHandler;
		}

		/// <summary>
		/// Writes a dump of the current process to <paramref name="directory"/> and returns its path. The process is
		/// frozen meanwhile.
		/// </summary>
		public static string WriteDump(string directory, DumpType dumpType)
		{
			Directory.CreateDirectory(directory);

			var path  = Path.Combine(directory, $"hung-remote-call_{Environment.ProcessId}_{Guid.NewGuid():N}.dmp");
			var clock = Stopwatch.StartNew();

			// Before the dump: a test that times out meanwhile may be over by the time the second line is written.
			TestContext.Out.WriteLine($"Writing a process dump to {path}. Every running test is frozen meanwhile.");

			var client = new DiagnosticsClient(Environment.ProcessId);

			client.WriteDump(dumpType, path);

			TestContext.Out.WriteLine(FormattableString.Invariant(
				$"The process dump is ready: {new FileInfo(path).Length / 1024 / 1024} MB in {clock.Elapsed.TotalSeconds:F0} seconds."));

			return path;
		}

		/// <inheritdoc/>
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			// Not "await using": that would keep the request waiting for a dump still being written.
			using var timer = new Timer(_ => OnHung(), null, _threshold, Timeout.InfiniteTimeSpan);

			return await base
				.SendAsync(request, cancellationToken)
				.ConfigureAwait(false);
		}

		void OnHung()
		{
			// one dump holds every pending call of the process
			if (Interlocked.Exchange(ref _dumped, 1) != 0)
				return;

			try
			{
				TestContext.Out.WriteLine(FormattableString.Invariant($"A remote call got no response in {_threshold.TotalSeconds:F0} seconds."));

				_writeDump();
			}
			catch (Exception ex)
			{
				TestContext.Out.WriteLine($"The process dump failed: {ex}");
			}
		}
	}
}
#endif
