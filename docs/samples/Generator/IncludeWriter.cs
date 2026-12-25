using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;

namespace DocsSamples.Generator
{
	/// <summary>
	/// Writes a sample as the markdown file that a page includes: one pane per language and per database. The
	/// panes are plain blocks with labels; <c>main.js</c> puts the toolbar on top of them.
	/// </summary>
	static class IncludeWriter
	{
		public static void Write(string folder, Sample sample, IReadOnlyList<SampleSql> sql)
		{
			var path = Path.Combine(folder, sample.Id + ".md");

			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.WriteAllText(path, Render(sample, sql));
		}

		static string Render(Sample sample, IReadOnlyList<SampleSql> sql)
		{
			var sb = new StringBuilder();

			sb.Append(CultureInfo.InvariantCulture, $"<div class=\"sql-sample\" data-sample=\"{sample.Id}\">\n");

			AppendPane(sb, "data-lang=\"cs\"", "C#", Fence("cs", sample.CSharp.Text));

			AppendPane(sb, "data-lang=\"fsharp\"", "F#", sample.FSharp != null ? Fence("fsharp", sample.FSharp.Text) : Note(WebUtility.HtmlEncode(sample.Settings.NoFSharp!)));

			var layout = new SqlLayout(sample.SqlWidth);
			var first  = sql.Count > 0 ? sql[0].Database : null;

			foreach (var (database, language, commands) in sql)
			{
				var attributes = $"data-lang=\"sql\" data-db=\"{database.Id}\" data-db-name=\"{database.Name}\"";
				var label      = $"SQL · {database.Name}";

				if (language != null)
				{
					attributes += $" data-for=\"{language}\"";
					label      += language == "cs" ? " · C#" : " · F#";
				}

				// the same query for each database would match every search several times
				if (database != first)
					attributes += " data-search-ignore";

				AppendPane(sb, attributes, label, commands != null ? Fence("sql", layout.Render(commands)) : Note(sample, database));
			}

			sb.Append("</div>\n");

			return sb.ToString();
		}

		// markdown inside an HTML block needs a blank line on both sides
		static void AppendPane(StringBuilder sb, string attributes, string label, string content)
			=> sb.Append(CultureInfo.InvariantCulture, $"<div class=\"sql-sample-pane\" {attributes}>\n<div class=\"sql-sample-label\">{label}</div>\n\n{content}\n\n</div>\n");

		static string Fence(string language, string text) => $"```{language}\n{text}\n```";

		static string Note(Sample sample, Database database)
		{
			var text = sample.KnownIssue(database) is { } issue
				? $"{database.Name} refuses the SQL generated for this query, see <a href=\"{WebUtility.HtmlEncode(issue.Issue)}\">the issue</a>."
				: WebUtility.HtmlEncode(string.Format(CultureInfo.InvariantCulture, sample.Settings.UnsupportedText, database.Name));

			return Note(text);
		}

		static string Note(string html) => $"<p class=\"sql-sample-note\">{html}</p>";
	}
}
