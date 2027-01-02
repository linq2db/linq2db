using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DocsSamples.Generator
{
	/// <summary>One sample: a method in C#, usually its F# twin, and the databases it is shown for.</summary>
	sealed record Sample(
		string                             Id,
		SampleAttribute                    Settings,
		int                                SqlWidth,
		IReadOnlyList<Database>            Databases,
		IReadOnlyList<KnownIssueAttribute> KnownIssues,
		SampleCode                         CSharp,
		SampleCode?                        FSharp,
		string?                            SqlDiffers)
	{
		public bool IsUnsupported(Database database) => Settings.Unsupported.Contains(database.Id);

		public KnownIssueAttribute? KnownIssue(Database database) => KnownIssues.FirstOrDefault(k => k.Database == database.Id);
	}

	sealed record SampleCode(MethodInfo Method, string Text);

	/// <summary>Finds the samples and checks how they are declared.</summary>
	sealed partial class SampleCatalog
	{
		readonly List<string> _errors = [];

		public IReadOnlyList<Sample> Samples { get; }
		public IReadOnlyList<string> Errors => _errors;

		public SampleCatalog(string docsSource)
		{
			var defaults = ReadDefaultDatabases(Path.Combine(docsSource, "docfx.json"));
			var csharp   = Find<SampleAttribute>(typeof(ShopDb).Assembly, ".cs", a => a.Id).ToList();
			var fsharp   = Find<FSharpSampleAttribute>(typeof(FSharp.ShopDb).Assembly, ".fs", a => a.Id).ToList();

			foreach (var twice in csharp.CountBy(s => s.Id).Concat(fsharp.CountBy(s => s.Id)).Where(g => g.Value > 1).Select(g => g.Key).Distinct())
				_errors.Add($"{twice}: more than one sample has this id");

			var twins = fsharp.DistinctBy(s => s.Id).ToDictionary(s => s.Id);

			foreach (var orphan in twins.Keys.Except(csharp.Select(s => s.Id)))
				_errors.Add($"{orphan}: the F# sample has no C# version");

			Samples = csharp
				.DistinctBy(s => s.Id)
				.Select(s => Create(s, twins.GetValueOrDefault(s.Id), defaults))
				.ToList();

			CheckUsage(docsSource);
		}

		sealed record Found<TAttribute>(string Id, ArticleAttribute Article, TAttribute Attribute, SampleCode Code);

		Sample Create(Found<SampleAttribute> found, Found<FSharpSampleAttribute>? twin, IReadOnlyList<string> defaults)
		{
			var id       = found.Id;
			var settings = found.Attribute;
			var issues   = found.Code.Method.GetCustomAttributes<KnownIssueAttribute>().ToList();
			var ids      = settings.Databases.Length > 0 ? settings.Databases : found.Article.Databases.Length > 0 ? found.Article.Databases : defaults;

			foreach (var unknown in ids.Concat(settings.Unsupported).Concat(issues.Select(k => k.Database)).Where(d => Database.Find(d) == null).Distinct())
				_errors.Add($"{id}: unknown database '{unknown}'");

			foreach (var twice in ids.CountBy(d => d).Where(g => g.Value > 1))
				_errors.Add($"{id}: database '{twice.Key}' is listed twice");

			foreach (var stray in settings.Unsupported.Concat(issues.Select(k => k.Database)).Except(ids))
				_errors.Add($"{id}: '{stray}' is marked but is not one of the sample's databases");

			foreach (var both in settings.Unsupported.Intersect(issues.Select(k => k.Database)))
				_errors.Add($"{id}: '{both}' cannot be both unsupported and a known issue");

			// a blank text would accept any failure as the refusal
			if (settings.Unsupported.Length > 0 == string.IsNullOrWhiteSpace(settings.Refusal))
				_errors.Add($"{id}: Unsupported and Refusal go together");

			foreach (var issue in issues)
			{
				if (!Uri.TryCreate(issue.Issue, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
					_errors.Add($"{id}: the known issue on '{issue.Database}' needs a link to the issue");
				if (string.IsNullOrWhiteSpace(issue.Error))
					_errors.Add($"{id}: the known issue on '{issue.Database}' needs a part of the server's error");
			}

			if (twin == null && string.IsNullOrWhiteSpace(settings.NoFSharp))
				_errors.Add($"{id}: no F# version, and NoFSharp does not say why");
			if (twin != null && settings.NoFSharp != null)
				_errors.Add($"{id}: NoFSharp is set, but there is an F# version");

			return new(
				id,
				settings,
				found.Article.SqlWidth,
				ids.Distinct().Select(Database.Find).OfType<Database>().ToList(),
				issues,
				found.Code,
				twin?.Code,
				twin?.Attribute.SqlDiffers);
		}

		IEnumerable<Found<TAttribute>> Find<TAttribute>(Assembly assembly, string extension, Func<TAttribute, string> getId)
			where TAttribute : Attribute
		{
			foreach (var type in assembly.GetTypes().OrderBy(t => t.FullName, StringComparer.Ordinal))
			{
				if (type.GetCustomAttribute<ArticleAttribute>() is not { } article)
					continue;

				var file      = type.Name + extension;
				var fragments = ReadFragments(assembly, file);

				foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
				{
					if (method.GetCustomAttribute<TAttribute>() is not { } attribute)
						continue;

					var name = getId(attribute);

					if (!fragments.Remove(name, out var text))
						_errors.Add($"{article.Name}/{name}: {file} has no '// <sample {name}>'");
					else if (string.IsNullOrWhiteSpace(text))
						_errors.Add($"{article.Name}/{name}: {file} has no code between the markers");

					yield return new($"{article.Name}/{name}", article, attribute, new(method, text ?? ""));
				}

				foreach (var stray in fragments.Keys)
					_errors.Add($"{article.Name}/{stray}: {file} has the code but no method with this id");
			}
		}

		[GeneratedRegex(@"^\s*// <(?:sample (?<id>[a-z0-9-]+)|(?<close>/)sample)>\s*$")]
		private static partial Regex MarkerRegex();

		// a sample's code: everything between its markers, several parts of one sample a blank line apart
		Dictionary<string, string> ReadFragments(Assembly assembly, string file)
		{
			var result = new Dictionary<string, string>(StringComparer.Ordinal);

			using var stream = assembly.GetManifestResourceStream(file)
				?? throw new InvalidOperationException($"{assembly.GetName().Name} does not embed {file}: a file has the name of its class or module");
			using var reader = new StreamReader(stream);

			var     lines = new List<string>();
			string? id    = null;

			foreach (var line in reader.ReadToEnd().ReplaceLineEndings("\n").Split('\n'))
			{
				if (MarkerRegex().Match(line) is not { Success: true } marker)
				{
					if (line.Contains("// <sample", StringComparison.Ordinal) || line.Contains("// </sample", StringComparison.Ordinal))
						_errors.Add($"{file}: cannot read the marker '{line.Trim()}'");
					else if (id != null)
						lines.Add(line);
					continue;
				}

				var closes = marker.Groups["close"].Success;

				if (closes == (id == null))
					_errors.Add($"{file}: '{line.Trim()}' has no matching marker");

				if (closes && id != null)
				{
					var text = Dedent(lines);
					result[id] = result.TryGetValue(id, out var before) ? $"{before}\n\n{text}" : text;
				}

				id = closes ? null : marker.Groups["id"].Value;
				lines.Clear();
			}

			if (id != null)
				_errors.Add($"{file}: '// <sample {id}>' is not closed");

			return result;
		}

		static string Dedent(List<string> lines)
		{
			var spaced = lines.Select(l => l.Replace("\t", "    ").TrimEnd()).ToList();
			var indent = spaced.Where(l => l.Length > 0).Select(l => l.Length - l.TrimStart(' ').Length).DefaultIfEmpty().Min();

			return string.Join("\n", spaced.Select(l => l.Length == 0 ? l : l[indent..])).Trim('\n');
		}

		static IReadOnlyList<string> ReadDefaultDatabases(string docfxJson)
		{
			using var config = JsonDocument.Parse(File.ReadAllText(docfxJson), new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

			return config.RootElement
				.GetProperty("build")
				.GetProperty("globalMetadata")
				.GetProperty("_sampleDatabases")
				.EnumerateArray()
				.Select(d => d.GetString()!)
				.ToList();
		}

		[GeneratedRegex(@"\(~/samples/(?<id>[^)]+)\.md\)")]
		private static partial Regex IncludeRegex();

		[GeneratedRegex(@"\[!code[^\]]*\]\(~/(?<file>[^)#]+)(?:#(?<id>[^)]+))?\)")]
		private static partial Regex CodeIncludeRegex();

		[GeneratedRegex(@"^\s*// <(?<close>/)?(?<id>[a-z0-9-]+)>\s*$")]
		private static partial Regex SnippetMarkerRegex();

		// docfx shows an empty block, without a warning, when the file has no such snippet
		void CheckSnippets(string docsSource, IReadOnlyList<string> pages)
		{
			var files = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

			foreach (var language in new[] { "CSharp", "FSharp" })
				foreach (var file in Directory.EnumerateFiles(Path.Combine(docsSource, "..", "samples", language, "Snippets")))
					files[Path.GetFullPath(file)] = ReadSnippets(file);

			// an F# project names its files, so one it doesn't name would be shown without being compiled
			var project  = Path.Combine(docsSource, "..", "samples", "FSharp", "DocsSamples.FSharp.fsproj");
			var compiled = XDocument.Load(project)
				.Descendants("Compile")
				.Select(c => c.Attribute("Include")?.Value.Replace('\\', '/'))
				.OfType<string>()
				.Select(f => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!, f)))
				.ToHashSet(StringComparer.OrdinalIgnoreCase);

			foreach (var file in files.Keys.Where(f => f.EndsWith(".fs", StringComparison.OrdinalIgnoreCase) && !compiled.Contains(f)))
				_errors.Add($"{Path.GetFileName(file)}: DocsSamples.FSharp.fsproj does not compile this file");

			var shown = new HashSet<(string File, string Id)>();

			foreach (var page in pages)
			{
				foreach (Match include in CodeIncludeRegex().Matches(File.ReadAllText(page)))
				{
					var file = Path.GetFullPath(Path.Combine(docsSource, include.Groups["file"].Value));
					var name = $"{Path.GetRelativePath(docsSource, page)} includes {include.Groups["file"].Value}";

					if (!File.Exists(file))
					{
						_errors.Add($"{name}, which does not exist");
						continue;
					}

					if (include.Groups["id"] is not { Success: true, Value: var id })
						continue;

					if (!files.TryGetValue(file, out var snippets) || !snippets.TryGetValue(id, out var text))
						_errors.Add($"{name}, which has no '// <{id}>' in a Snippets folder");
					else if (string.IsNullOrWhiteSpace(text))
						_errors.Add($"{name}, where '{id}' is empty");

					shown.Add((file, id));
				}
			}

			foreach (var (file, snippets) in files)
				foreach (var id in snippets.Keys.Where(id => !shown.Contains((file, id))))
					_errors.Add($"{Path.GetFileName(file)}: no page includes the snippet '{id}'");
		}

		Dictionary<string, string> ReadSnippets(string path)
		{
			var result = new Dictionary<string, string>(StringComparer.Ordinal);
			var open   = new Dictionary<string, int>(StringComparer.Ordinal);
			var file   = Path.GetFileName(path);
			var lines  = File.ReadAllLines(path);

			for (var i = 0; i < lines.Length; i++)
			{
				if (SnippetMarkerRegex().Match(lines[i]) is not { Success: true } marker)
					continue;

				var id = marker.Groups["id"].Value;

				if (!marker.Groups["close"].Success)
				{
					if (result.ContainsKey(id) || !open.TryAdd(id, i))
						_errors.Add($"{file}: more than one '// <{id}>'");
				}
				else if (open.Remove(id, out var start))
					result[id] = string.Join('\n', lines[(start + 1)..i]);
				else
					_errors.Add($"{file}: '// </{id}>' has no matching marker");
			}

			foreach (var id in open.Keys)
				_errors.Add($"{file}: '// <{id}>' is not closed");

			return result;
		}

		void CheckUsage(string docsSource)
		{
			var used  = new Dictionary<string, string>(StringComparer.Ordinal);
			var pages = new[] { docsSource, Path.Combine(docsSource, "documentation") }
				.SelectMany((d, i) => Directory.EnumerateFiles(d, "*.md", i == 0 ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories))
				.ToList();

			CheckSnippets(docsSource, pages);

			foreach (var page in pages)
				foreach (Match include in IncludeRegex().Matches(File.ReadAllText(page)))
					used[include.Groups["id"].Value] = Path.GetRelativePath(docsSource, page);

			foreach (var (id, page) in used.Where(u => Samples.All(s => s.Id != u.Key)))
				_errors.Add($"{id}: {page} includes a sample that does not exist");

			foreach (var sample in Samples.Where(s => !used.ContainsKey(s.Id)))
				_errors.Add($"{sample.Id}: no page includes the sample");
		}
	}
}
