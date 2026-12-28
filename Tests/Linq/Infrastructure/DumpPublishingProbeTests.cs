#if !NETFRAMEWORK
using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Linq;

using Microsoft.Diagnostics.NETCore.Client;

using NUnit.Framework;

using Tests.Remote;

namespace Tests.Infrastructure
{
	/// <summary>
	/// TEMPORARY, to be reverted: proves on CI that a full dump can be written and that a dump file is published.
	/// </summary>
	[TestFixture]
	public class DumpPublishingProbeTests : TestBase
	{
		static readonly string[] _failingLegs = ["SQLite.MS", "SqlServer.2008.MS", "Access.Ace.Odbc", "Access.Ace.OleDb", "Access.LibRed.Mdb"];

		[Test, NonParallelizable]
		public void WritesAndPublishesADump()
		{
			if (TestCommandLine.ResultsDirectory is not { } results || !TestConfiguration.UserProviders.Overlaps(_failingLegs))
				Assert.Ignore("Not a leg of the probe.");
			else
			{
				var temp = Path.Combine(Path.GetTempPath(), $"linq2db-probe-{Guid.NewGuid():N}");

				string dump;

				// the full dump holds the memory of the process, so it never reaches the results directory
				try
				{
					var clock = Stopwatch.StartNew();
					var path  = HungRequestDumpHandler.WriteDump(temp, DumpType.Full);

					dump = $"{new FileInfo(path).Length / 1024 / 1024} MB in {clock.Elapsed.TotalSeconds:F1} s";
				}
				catch (Exception ex)
				{
					dump = $"FAILED {ex}";
				}
				finally
				{
					if (Directory.Exists(temp))
						Directory.Delete(temp, recursive: true);
				}

				Directory.CreateDirectory(results);
				File.WriteAllText(Path.Combine(results, $"probe_{Environment.ProcessId}.dmp"), "not a dump");

				using var process = Process.GetCurrentProcess();

				var names = Environment
					.GetEnvironmentVariables()
					.Keys
					.Cast<string>()
					.Order(StringComparer.Ordinal);

				var report = $"PROBE full dump: {dump}; 64-bit: {Environment.Is64BitProcess}; working set: {process.WorkingSet64 / 1024 / 1024} MB; results: {results}; variables: {string.Join(", ", names)}";

				// A retry of a failed test passes the second time, so the leg does not repeat its whole suite.
				var parent  = Path.GetDirectoryName(results)!;
				var isRetry = Path.GetFileName(Path.GetDirectoryName(parent)) == "Retries" && Directory.GetFiles(parent, "probe_*.dmp", SearchOption.AllDirectories).Length > 1;

				if (isRetry)
					TestContext.Out.WriteLine(report);
				else
					Assert.Fail(report);
			}
		}
	}
}
#endif
