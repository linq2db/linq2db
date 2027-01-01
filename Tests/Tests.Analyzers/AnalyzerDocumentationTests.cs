using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

using LinqToDB.Analyzers;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

using NUnit.Framework;

using Shouldly;

namespace Tests.Analyzers
{
	/// <summary>
	/// Every shipped rule is documented on the docs site, and every place that links its documentation points at
	/// that page. Reads the repository checkout, so it runs wherever the analyzer tests run (CI included).
	/// </summary>
	[TestFixture]
	public sealed partial class AnalyzerDocumentationTests
	{
		// Mirrors LinqToDB.Analyzers.AnalyzerDocumentation.HelpLinkBase, which is internal to the shipped analyzer.
		const string SiteBase = "https://linq2db.github.io/documentation/analyzers/";

		static string SiteUrl(string id) => SiteBase + id + ".html";

		static readonly Lazy<string> _repoRoot = new(FindRepoRoot);

		static string RepoRoot => _repoRoot.Value;

		static string PagesDirectory => Path.Combine(RepoRoot, "docs", "source", "documentation", "analyzers");

		static string FindRepoRoot()
		{
			for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
			{
				if (File.Exists(Path.Combine(dir.FullName, "linq2db.slnx")))
					return dir.FullName;
			}

			throw new InvalidOperationException($"linq2db.slnx not found above {AppContext.BaseDirectory}");
		}

		static IReadOnlyList<DiagnosticDescriptor> ShippedDescriptors()
		{
			var descriptors = typeof(WindowFunctionApiAnalyzer).Assembly
				.GetTypes()
				.Where(t => !t.IsAbstract)
				.Where(t => typeof(DiagnosticAnalyzer).IsAssignableFrom(t))
				.Where(t => t.IsDefined(typeof(DiagnosticAnalyzerAttribute), inherit: false))
				.Select(t => (DiagnosticAnalyzer)Activator.CreateInstance(t)!)
				.SelectMany(a => a.SupportedDiagnostics)
				.OrderBy(d => d.Id, StringComparer.Ordinal)
				.ToList();

			descriptors.ShouldNotBeEmpty();

			foreach (var d in descriptors)
				d.Id.ShouldMatch(@"^L2DB\d{4}$");

			return descriptors;
		}

		static IReadOnlyList<string> ShippedIds()
		{
			return ShippedDescriptors()
				.Select(d => d.Id)
				.Distinct(StringComparer.Ordinal)
				.ToList();
		}

		[GeneratedRegex(@"\[(?<id>L2DB\d{4})\]\((?<url>[^)]*)\)")]
		private static partial Regex ReadmeLinkRegex();

		[GeneratedRegex(@"^\s*(?<id>L2DB\d{4})\s*\|.*\[documentation\]\((?<url>[^)]*)\)")]
		private static partial Regex ReleaseTrackingRowRegex();

		[Test]
		public void HelpLinksPointAtTheSite()
		{
			var wrong = ShippedDescriptors()
				.Where(d => !string.Equals(d.HelpLinkUri, SiteUrl(d.Id), StringComparison.Ordinal))
				.Select(d => $"{d.Id}: {d.HelpLinkUri}")
				.ToList();

			wrong.ShouldBeEmpty();
		}

		[Test]
		public void EveryRuleHasAPage()
		{
			var problems = new List<string>();

			// Enumerated rather than File.Exists: Windows file systems answer case-insensitively, the published
			// site does not, and the help link is built from the id's exact spelling.
			var files = Directory.Exists(PagesDirectory)
				? Directory
					.GetFiles(PagesDirectory, "*.md")
					.Select(Path.GetFileName)
					.ToHashSet(StringComparer.Ordinal)
				: new HashSet<string?>(StringComparer.Ordinal);

			foreach (var id in ShippedIds())
			{
				var name = id + ".md";

				if (!files.Contains(name))
				{
					problems.Add($"{id}: no {name} in {PagesDirectory}");
					continue;
				}

				var heading = File
					.ReadLines(Path.Combine(PagesDirectory, name))
					.FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal));

				if (heading == null || !heading.StartsWith($"# {id}:", StringComparison.Ordinal))
					problems.Add($"{id}: first heading is '{heading}', expected '# {id}: …'");
			}

			problems.ShouldBeEmpty();
		}

		[Test]
		public void IndexListsEveryRule()
		{
			var index = File.ReadAllText(Path.Combine(PagesDirectory, "index.md"));
			var toc   = File.ReadAllText(Path.Combine(PagesDirectory, "toc.yml"));

			var problems = new List<string>();

			foreach (var id in ShippedIds())
			{
				if (!index.Contains($"({id}.md)", StringComparison.Ordinal))
					problems.Add($"{id}: no ({id}.md) link in index.md");

				if (!toc.Contains($"href: {id}.md", StringComparison.Ordinal))
					problems.Add($"{id}: no 'href: {id}.md' in toc.yml");
			}

			problems.ShouldBeEmpty();
		}

		[TestCase("Source/LinqToDB/readme.md")]
		[TestCase("Source/LinqToDB.Analyzers.CodeFixes/readme.md")]
		public void ReadmeTablesLinkTheSite(string readme)
		{
			var text  = File.ReadAllText(Path.Combine(RepoRoot, readme));
			var links = ReadmeLinkRegex()
				.Matches(text)
				.Select(m => (id: m.Groups["id"].Value, url: m.Groups["url"].Value))
				.ToList();

			var problems = links
				.Where(l => !string.Equals(l.url, SiteUrl(l.id), StringComparison.Ordinal))
				.Select(l => $"{l.id}: links {l.url}")
				.ToList();

			foreach (var id in ShippedIds())
			{
				if (!links.Any(l => string.Equals(l.id, id, StringComparison.Ordinal)))
					problems.Add($"{id}: no [{id}](…) link");
			}

			problems.ShouldBeEmpty();
		}

		[Test]
		public void ReleaseTrackingLinksTheSite()
		{
			// Both files together: a rule's row starts in Unshipped.md and moves to Shipped.md with the release.
			var links = new[] { "AnalyzerReleases.Shipped.md", "AnalyzerReleases.Unshipped.md" }
				.SelectMany(f => File.ReadLines(Path.Combine(RepoRoot, "Source", "LinqToDB.Analyzers", f)))
				.Select(l => ReleaseTrackingRowRegex().Match(l))
				.Where(m => m.Success)
				.Select(m => (id: m.Groups["id"].Value, url: m.Groups["url"].Value))
				.ToList();

			var problems = links
				.Where(l => !string.Equals(l.url, SiteUrl(l.id), StringComparison.Ordinal))
				.Select(l => $"{l.id}: links {l.url}")
				.ToList();

			foreach (var id in ShippedIds())
			{
				if (!links.Any(l => string.Equals(l.id, id, StringComparison.Ordinal)))
					problems.Add($"{id}: no [documentation](…) link");
			}

			problems.ShouldBeEmpty();
		}
	}
}
