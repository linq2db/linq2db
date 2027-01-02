using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace DocsSamples.Generator
{
	/// <summary>
	/// Lays generated SQL out for a pane of the given width. Only whitespace changes: tabs become four spaces, a
	/// JOIN's ON moves to its own line, a short parenthesized list, UPDATE SET and a nested clause with a single
	/// item each share a line when they fit, and a wider line breaks after a comma or an opening parenthesis, or
	/// before an operator. The lines of a string stay as they are, except for their tabs. The one exception is a long
	/// VALUES list, which is cut to its first and last rows.
	/// </summary>
	sealed partial class SqlLayout(int maxWidth)
	{
		const int    MaxRows = 5;
		const string Tab     = "    ";

		static readonly string[] _clauses      = ["SELECT", "FROM", "WHERE", "ORDER BY", "GROUP BY"];
		static readonly string[] _breaksBefore = ["= ", "AND ", "OR ", "* ", "+ ", "AS ", "FROM ", "ORDER BY ", "PARTITION BY ", "ROWS ", "RANGE ", "UNION "];

		/// <summary>The commands one after another, a blank line between them.</summary>
		public string Render(IEnumerable<string> commands)
			=> string.Join("\n\n", commands.Select(c => string.Join("\n", Layout(c))));

		/// <summary>Why the page would show something else than the command, or null.</summary>
		public string? FindProblem(string sql)
		{
			// ClickHouse escapes a quote this way; neither the layout nor the tokenizer sees where such a string ends
			if (sql.Contains(@"\'", StringComparison.Ordinal))
				return "the layout does not support a backslash before a quote";

			// a line break and a tab look the same on the page, also in a string
			var sent  = SqlNormalizer.GetTokens(sql.ReplaceLineEndings("\n").Replace("\t", Tab, StringComparison.Ordinal));
			var shown = SqlNormalizer.GetTokens(string.Join("\n", Layout(sql)));
			var cut   = shown.IndexOf("…");

			// only the rows that "…" stands for may be missing
			var same = cut < 0
				? shown.SequenceEqual(sent)
				: shown.Take(cut).SequenceEqual(sent.Take(cut)) && shown.Skip(cut + 1).SequenceEqual(sent.TakeLast(shown.Count - cut - 1));

			return same ? null : "the layout changes more than whitespace";
		}

		List<string> Layout(string sql)
		{
			var lines    = new List<string>();
			var source   = sql.ReplaceLineEndings("\n").Trim('\n');
			var inString = SqlNormalizer.GetLinesInStrings(source);

			foreach (var (number, raw) in source.Split('\n').Index())
			{
				var trimmed = raw.TrimEnd();

				// the steps below join indented lines, and see no indent in tabs
				if (inString.Contains(number))
				{
					lines.Add(trimmed);
					continue;
				}

				var text    = trimmed.TrimStart('\t');
				var indent  = (trimmed.Length - text.Length) * 4;

				// "LEFT JOIN t ON cond": the join at its table's level, the condition under it
				var on = text.IndexOf(" ON ", StringComparison.Ordinal);
				if (text.Contains("JOIN ", StringComparison.Ordinal) && on > 0)
				{
					indent = Math.Max(0, indent - 4);
					lines.Add(new string(' ', indent) + text[..on]);
					lines.Add(new string(' ', indent + 4) + text[(on + 1)..]);
				}
				else
					lines.Add(new string(' ', indent) + text);
			}

			CutRows(lines);
			JoinLists(lines);
			JoinUpdateSet(lines);
			JoinClauses(lines);

			var result = new List<string>();

			foreach (var line in lines)
				Wrap(line, result);

			return result.ConvertAll(l => l.Replace("\t", Tab, StringComparison.Ordinal));
		}

		[GeneratedRegex(@"^\s*\(.*\),?$")]
		private static partial Regex RowLine();

		// VALUES and more rows than anyone reads: "(1)," "(2)," "…" "(500)"
		static void CutRows(List<string> lines)
		{
			for (var i = 0; i < lines.Count; i++)
			{
				if (!lines[i].TrimEnd().EndsWith("VALUES", StringComparison.Ordinal))
					continue;

				var first = i + 1;
				var end   = first;

				while (end < lines.Count && RowLine().IsMatch(lines[end]))
					end++;

				if (end - first <= MaxRows)
					continue;

				lines.RemoveRange(first + 2, end - first - 3);
				lines.Insert(first + 2, new string(' ', Indent(lines[first])) + "…");
			}
		}

		// "(" + one simple item per line + ")" on one line when it fits: "([Id], [Name], [Price])"
		void JoinLists(List<string> lines)
		{
			for (var i = 0; i < lines.Count; i++)
			{
				if (lines[i].Trim() != "(")
					continue;

				var indent = Indent(lines[i]);
				var items  = new List<string>();
				var j      = i + 1;

				for (; j < lines.Count && lines[j].Length > 0 && Indent(lines[j]) > indent && !lines[j].Contains('('); j++)
					items.Add(lines[j].Trim());

				if (items.Count == 0 || j == lines.Count || Indent(lines[j]) != indent || !lines[j].TrimStart().StartsWith(')'))
					continue;

				var joined = new string(' ', indent) + "(" + string.Join(" ", items) + lines[j].Trim();
				if (joined.Length > maxWidth)
					continue;

				lines[i] = joined;
				lines.RemoveRange(i + 1, j - i);
			}
		}

		static void JoinUpdateSet(List<string> lines)
		{
			for (var i = 0; i + 1 < lines.Count; i++)
			{
				if (lines[i].Trim() == "UPDATE" && lines[i + 1].Trim() == "SET" && Indent(lines[i]) == Indent(lines[i + 1]))
				{
					lines[i] += " SET";
					lines.RemoveAt(i + 1);
				}
			}
		}

		// a nested clause with one item: "SELECT COUNT(*)", "FROM [OrderItems] [o]"
		void JoinClauses(List<string> lines)
		{
			for (var i = 0; i + 1 < lines.Count; i++)
			{
				var indent = Indent(lines[i]);

				if (indent > 0
					&& _clauses.Contains(lines[i].Trim())
					&& Indent(lines[i + 1]) > indent
					&& (i + 2 == lines.Count || lines[i + 2].Length == 0 || Indent(lines[i + 2]) <= indent)
					&& lines[i].Length + 1 + lines[i + 1].Trim().Length <= maxWidth)
				{
					lines[i] += " " + lines[i + 1].Trim();
					lines.RemoveAt(i + 1);
				}
			}
		}

		static int Indent(string line) => line.Length - line.TrimStart(' ').Length;

		// Every continuation of one source line shares one indent.
		void Wrap(string line, List<string> result, int continuation = -1)
		{
			var indent = Indent(line);

			if (continuation < 0)
				continuation = indent + 4;

			if (line.Length <= maxWidth)
			{
				result.Add(line);
				return;
			}

			// Break points outside quoted names and strings: after a top-level ", ", after a "(" that opens
			// something, before an operator or a clause keyword. A comma that fits wins, then the rightmost
			// other point that fits, then the first point at all.
			var comma = -1;
			var other = -1;
			var first = -1;
			var quote = '\0';
			var depth = 0;

			for (var i = indent; i < line.Length; i++)
			{
				var c = line[i];

				if (quote != '\0')
				{
					if (c == quote)
						quote = '\0';
					continue;
				}

				var cut     = -1;
				var isComma = false;

				switch (c)
				{
					case '[' : quote = ']';  continue;
					case '"' : quote = '"';  continue;
					case '`' : quote = '`';  continue;
					case '\'': quote = '\''; continue;

					case '(':
						depth++;
						if (i + 1 < line.Length && line[i + 1] != ')' && !Starts(line, i + 1, "*)"))
							cut = i + 1;
						break;

					case ')':
						depth--;
						break;

					case ',' when depth == 0 && i + 1 < line.Length && line[i + 1] == ' ':
						cut     = i + 1;
						isComma = true;
						break;

					case ' ' when _breaksBefore.Any(b => Starts(line, i + 1, b)):
						cut = i;
						break;
				}

				// the first part has to say something, and the rest has to get shorter
				if (cut <= indent + 4 || cut <= continuation)
					continue;

				if (cut <= maxWidth)
				{
					if (isComma)
						comma = cut;
					else
						other = cut;
				}
				else if (first < 0)
					first = cut;
			}

			var at = comma >= 0 ? comma : other >= 0 ? other : first;

			if (at < 0)
			{
				result.Add(line);
				return;
			}

			result.Add(line[..at].TrimEnd());
			Wrap(new string(' ', continuation) + line[at..].TrimStart(), result, continuation);
		}

		static bool Starts(string line, int index, string value)
			=> index + value.Length <= line.Length && string.CompareOrdinal(line, index, value, 0, value.Length) == 0;
	}
}
