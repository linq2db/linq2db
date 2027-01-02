using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DocsSamples.Generator
{
	/// <summary>
	/// Makes two texts of one query comparable when they differ in alias names and whitespace only. F# names
	/// aliases after its own closures and tuples (<c>after_1</c>, <c>Item1</c>).
	/// <para>
	/// An alias is recognised by its position, never by its name: a table alias where it is declared, after a table
	/// or a sub-query, and a column alias where a sub-query's select list declares it. A use is renamed when it
	/// resolves to such a declaration. Everything else, a real column that shares its name with an alias included,
	/// stays as written, and so do the column aliases of a CTE without a column list, because its uses are not
	/// traced back to it. Aliases are numbered in the order they appear, so different aliases stay different.
	/// A column that a sub-query only passes on isn't traced either: two queries that swap such names can compare
	/// as equal, and then only the rows of the live run differ.
	/// </para>
	/// </summary>
	static partial class SqlNormalizer
	{
		enum Kind { Name, Word, Other }

		sealed record Token(Kind Kind, string Text, string Name)
		{
			public bool Is(string word) => Kind == Kind.Word && Text.Equals(word, StringComparison.OrdinalIgnoreCase);
		}

		// what a use of an alias resolves to; a reference type, compared by identity
		sealed class Alias
		{
			public Dictionary<string, Alias> Columns { get; } = new(StringComparer.Ordinal);
		}

		sealed class Scope(Scope? parent)
		{
			readonly Dictionary<string, Alias> _tables = new(StringComparer.Ordinal);

			public Scope Sibling() => new(parent);

			public void Declare(string name, Alias alias) => _tables[name] = alias;

			public Alias? Find(string name) => _tables.TryGetValue(name, out var alias) ? alias : parent?.Find(name);
		}

		enum Clause { None, Select, Tables }

		enum TableState { Expected, Named, Aliased }

		// one pair of parentheses, or the whole text
		sealed class Frame(Scope scope)
		{
			public Scope                     Scope      { get; set; } = scope;
			public Clause                    Clause     { get; set; }
			public TableState                TableState { get; set; }
			// the sub-query a table alias is about to name
			public Frame?                    Source     { get; set; }
			// the alias whose column list these parentheses hold
			public Alias?                    ColumnsOf  { get; set; }
			// aliased columns of the first SELECT
			public Dictionary<string, Alias> Outputs    { get; } = new(StringComparer.Ordinal);
			public bool                      IsUnion    { get; set; }
			// the body of a CTE that has no column list
			public bool                      NamesCte   { get; set; }
		}

		[GeneratedRegex(@"(?<name>\[[^\]]*\]|""[^""]*""|`[^`]*`)|(?<string>'(?:[^']|'')*')|(?<word>[\p{L}_][\p{L}\p{N}_$#]*)|(?<other>--[^\r\n]*|/\*(?!\+)[\s\S]*?\*/|\d+(?:\.\d+)?|\S)")]
		private static partial Regex TokenRegex();

		static readonly HashSet<string> _notAnAlias = new(StringComparer.OrdinalIgnoreCase)
		{
			"AS", "CROSS", "EXCEPT", "FETCH", "FINAL", "FOR", "FROM", "FULL", "GLOBAL", "GROUP", "HAVING", "INNER", "INTERSECT", "JOIN", "LATERAL",
			"LEFT", "LIMIT", "MINUS", "NATURAL", "OFFSET", "ON", "ORDER", "OUTER", "OUTPUT", "PASTE", "QUALIFY", "RETURNING", "RIGHT", "SELECT", "SET",
			"SETTINGS", "UNION", "USING", "VALUES", "WHEN", "WHERE", "WINDOW", "WITH",
		};

		static readonly HashSet<string> _tableClauses = new(StringComparer.OrdinalIgnoreCase) { "FROM", "JOIN", "USING", "INTO", "UPDATE", "APPLY" };

		static readonly HashSet<string> _otherClauses = new(StringComparer.OrdinalIgnoreCase)
		{
			"FETCH", "GROUP", "HAVING", "LIMIT", "OFFSET", "ON", "ORDER", "RETURNING", "SET", "VALUES", "WHEN", "WHERE", "WITH",
		};

		static readonly HashSet<string> _setOperators = new(StringComparer.OrdinalIgnoreCase) { "UNION", "EXCEPT", "INTERSECT", "MINUS" };

		public static string Normalize(string sql)
		{
			var tokens  = Tokenize(sql);
			var aliases = Resolve(tokens);
			var numbers = new Dictionary<Alias, int>(ReferenceEqualityComparer.Instance);
			var sb      = new StringBuilder();

			for (var i = 0; i < tokens.Count; i++)
			{
				if (i > 0)
					sb.Append(' ');

				if (aliases[i] is not { } alias)
				{
					sb.Append(tokens[i].Text);
					continue;
				}

				if (!numbers.TryGetValue(alias, out var number))
					numbers.Add(alias, number = numbers.Count + 1);

				// no SQL token reads like this
				sb.Append('‹').Append(number).Append('›');
			}

			return sb.ToString();
		}

		/// <summary>The text without its whitespace.</summary>
		public static List<string> GetTokens(string sql) => TokenRegex().Matches(sql).Select(m => m.Value).ToList();

		/// <summary>The numbers of the lines that start inside a string.</summary>
		public static HashSet<int> GetLinesInStrings(string sql)
		{
			var result = new HashSet<int>();

			foreach (var match in TokenRegex().Matches(sql).Where(m => m.Groups["string"].Success))
			{
				var line = sql.Take(match.Index).Count(c => c == '\n');

				for (var i = match.Value.Count(c => c == '\n'); i > 0; i--)
					result.Add(line + i);
			}

			return result;
		}

		static List<Token> Tokenize(string sql)
			=> TokenRegex()
				.Matches(sql)
				.Select(m =>
					m.Groups["name"].Success ? new Token(Kind.Name, m.Value, m.Value[1..^1]) :
					m.Groups["word"].Success ? new Token(Kind.Word, m.Value, m.Value) :
					new Token(Kind.Other, m.Value, m.Value))
				.ToList();

		static Alias?[] Resolve(List<Token> tokens)
		{
			var result = new Alias?[tokens.Count];
			var scopes = new Scope[tokens.Count];
			var frames = new Stack<Frame>();

			frames.Push(new(new(null)));

			// declarations first: a select list uses the aliases that the FROM after it declares
			for (var i = 0; i < tokens.Count; i++)
			{
				var token = tokens[i];
				var frame = frames.Peek();

				if (token.Kind == Kind.Other)
				{
					switch (token.Text)
					{
						case "(":
							frames.Push(new(OpensQuery(tokens, i) ? new(frame.Scope) : frame.Scope)
							{
								ColumnsOf = frame is { Clause: Clause.Tables, TableState: TableState.Aliased, Source: not null } ? result[i - 1] : null,
								NamesCte  = OpensCte(tokens, i),
							});
							break;

						case ")" when frames.Count > 1:
							var closed = frames.Pop();
							frame = frames.Peek();

							if (frame is { Clause: Clause.Tables, TableState: TableState.Expected })
							{
								frame.TableState = TableState.Named;
								frame.Source     = closed;
							}

							break;

						case ".":
							if (frame is { Clause: Clause.Tables, TableState: TableState.Named })
								frame.TableState = TableState.Expected;
							break;

						case ",":
							if (frame.Clause == Clause.Tables)
							{
								frame.TableState = TableState.Expected;
								frame.Source     = null;
							}

							break;

						default:
							// an expression: "ON DUPLICATE KEY UPDATE col = ..."
							if (frame.Clause == Clause.Tables)
								frame.Clause = Clause.None;
							break;
					}
				}
				else if (IsClause(token, frame))
				{
				}
				else if (frame.ColumnsOf != null)
				{
					result[i] = new();
					frame.ColumnsOf.Columns[token.Name] = result[i]!;
				}
				else if (frame.Clause == Clause.Tables && !(token.Kind == Kind.Word && _notAnAlias.Contains(token.Text)))
				{
					if (frame.TableState == TableState.Expected)
						frame.TableState = TableState.Named;
					else if (frame.TableState == TableState.Named)
					{
						var alias = new Alias();

						if (frame.Source != null)
							foreach (var (name, column) in frame.Source.Outputs)
								alias.Columns[name] = column;

						frame.Scope.Declare(token.Name, alias);
						frame.TableState = TableState.Aliased;
						result[i]        = alias;
					}
				}
				else if (frame is { Clause: Clause.Select, NamesCte: false } && i > 0 && tokens[i - 1].Is("AS") && EndsSelectItem(tokens, i + 1))
				{
					result[i] = new();

					if (!frame.IsUnion)
						frame.Outputs[token.Name] = result[i]!;
				}

				scopes[i] = frame.Scope;
			}

			for (var i = 0; i + 2 < tokens.Count; i++)
			{
				if (tokens[i].Kind == Kind.Other || tokens[i + 1].Text != "." || i > 0 && tokens[i - 1].Text == "." || tokens[i + 2].Kind == Kind.Other)
					continue;

				if (result[i] != null || scopes[i].Find(tokens[i].Name) is not { } table)
					continue;

				result[i]     = table;
				result[i + 2] = table.Columns.GetValueOrDefault(tokens[i + 2].Name);
			}

			return result;
		}

		static bool IsClause(Token token, Frame frame)
		{
			if (token.Kind != Kind.Word)
				return false;

			if (token.Is("SELECT"))
				frame.Clause = Clause.Select;
			else if (_tableClauses.Contains(token.Text))
			{
				frame.Clause     = Clause.Tables;
				frame.TableState = TableState.Expected;
				frame.Source     = null;
			}
			else if (_otherClauses.Contains(token.Text))
			{
				// CASE WHEN, WITHIN GROUP and DISTINCT ON are parts of a select list
				if (frame.Clause != Clause.Select || !(token.Is("WHEN") || token.Is("GROUP") || token.Is("ON")))
					frame.Clause = Clause.None;
			}
			else if (_setOperators.Contains(token.Text))
			{
				// the next SELECT has its own tables, and an ORDER BY after it sees none of them
				frame.Clause  = Clause.None;
				frame.IsUnion = true;
				frame.Scope   = frame.Scope.Sibling();
			}
			else
				return false;

			return true;
		}

		static bool OpensQuery(List<Token> tokens, int open)
			=> open + 1 < tokens.Count && (tokens[open + 1].Is("SELECT") || tokens[open + 1].Is("WITH"));

		// "T AS (SELECT", "T AS NOT MATERIALIZED (SELECT"; after a column list the names inside mean nothing
		static bool OpensCte(List<Token> tokens, int open)
		{
			if (!OpensQuery(tokens, open))
				return false;

			var i = open - 1;

			while (i > 0 && (tokens[i].Is("MATERIALIZED") || tokens[i].Is("NOT")))
				i--;

			return i > 0 && tokens[i].Is("AS") && tokens[i - 1].Text != ")";
		}

		static bool EndsSelectItem(List<Token> tokens, int next)
			=> next == tokens.Count || tokens[next].Text is "," or ")" || tokens[next].Is("FROM") || _setOperators.Contains(tokens[next].Text);
	}
}
