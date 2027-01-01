using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace DocsSamples.Generator
{
	static class Program
	{
		const string Usage = """
			Generates the samples of the documentation, see docs/README.md.

			  (no arguments)               check the samples and write docs/source/samples
			  --check                      check the samples, write nothing
			  --live <file> [--only a,b]   run the samples on real databases; <file> is JSON, database id to connection string
			""";

		static async Task<int> Main(string[] args)
		{
			var check = false;
			var live  = (string?)null;
			var only  = (string[]?)null;

			for (var i = 0; i < args.Length; i++)
			{
				switch (args[i])
				{
					case "--check"                            : check = true;                     break;
					case "--live" when i + 1 < args.Length    : live  = args[++i];                break;
					case "--only" when i + 1 < args.Length    : only  = args[++i].Split(',');     break;
					default:
						Console.Error.WriteLine(Usage);
						return 2;
				}
			}

			if (check && live != null || only != null && live == null)
			{
				Console.Error.WriteLine(Usage);
				return 2;
			}

			var root    = FindRoot();
			var source  = Path.Combine(root, "docs", "source");
			var errors  = SqlNormalizerCheck.Run().Concat(SqlLayoutCheck.Run()).ToList();
			var catalog = new SampleCatalog(source);

			errors.AddRange(catalog.Errors);

			if (live == null)
				errors = Generate(catalog.Samples, check ? null : Path.Combine(source, "samples"), errors);
			else if (errors.Count == 0)
				errors.AddRange(await LiveRun.Run(catalog.Samples, live, only, Path.Combine(root, ".build", "docs", "samples-live")));

			foreach (var error in errors)
				Console.Error.WriteLine("error: " + error);

			Console.WriteLine(errors.Count == 0 ? $"{catalog.Samples.Count} samples are good." : $"{errors.Count} errors.");

			return errors.Count == 0 ? 0 : 1;
		}

		// folder is null: check only
		static List<string> Generate(IReadOnlyList<Sample> samples, string? folder, List<string> errors)
		{
			var results = samples.Select(s => (Sample: s, Sql: SqlGenerator.Generate(s, errors))).ToList();

			if (folder != null && errors.Count == 0)
			{
				if (Directory.Exists(folder))
					Directory.Delete(folder, true);

				foreach (var (sample, sql) in results)
					IncludeWriter.Write(folder, sample, sql);
			}

			return errors;
		}

		static string FindRoot()
		{
			for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir != null; dir = dir.Parent)
				if (File.Exists(Path.Combine(dir.FullName, "docs", "source", "docfx.json")))
					return dir.FullName;

			throw new DirectoryNotFoundException("Run it inside the linq2db repository.");
		}
	}
}
