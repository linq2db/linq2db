using System.Collections.Generic;

namespace DocsSamples.Generator
{
	/// <summary>
	/// The page has to show the command that is sent, so a text that <see cref="SqlLayout"/> would change is an
	/// error. Runs with every generation, before the samples.
	/// </summary>
	static class SqlLayoutCheck
	{
		static readonly (string Name, bool Supported, string Sql)[] _cases =
		[
			("a wide line", true,
				"SELECT\n\t[p].[Id]\nFROM\n\t[Products] [p]\nWHERE\n\t[p].[Price] > 100 AND [p].[CategoryId] = 1 AND [p].[Name] = 'Tools, parts'"),
			("a join", true,
				"SELECT\n\t[p].[Id]\nFROM\n\t[Products] [p]\n\t\tINNER JOIN [Categories] [c] ON [p].[CategoryId] = [c].[Id]"),
			("a long VALUES list", true,
				"INSERT INTO [T]\n(\n\t[Id]\n)\nVALUES\n(1),\n(2),\n(3),\n(4),\n(5),\n(6),\n(7)"),
			("a doubled quote and a backslash", true,
				@"SELECT 'it''s', 'a\b' FROM T"),
			("a line break in a string that stays as it is", true,
				"SELECT 'a\nb' FROM T"),
			("a statement in a string", true,
				"BEGIN\n\tEXECUTE IMMEDIATE '\n\t\tCREATE TABLE \"T\"\n\t\t(\n\t\t\t\"Id\"   Int NOT NULL,\n\t\t\t\"Sold\" Int NOT NULL\n\t\t)\n\t';\nEND;"),
			("a line comment that stays as it is", true,
				"SELECT -- the price\n\tp.Price\nFROM\n\tProducts p"),
			("a block comment with an apostrophe", true,
				"/* today's prices */\nSELECT\n\tp.Price\nFROM\n\tProducts p\nWHERE\n\tp.Name = 'Tools'"),

			("a quote escaped with a backslash", false,
				@"SELECT p.Id FROM Products p WHERE p.Name = 'Bob\'s tools, parts and other useful things, all in one box'"),
			("a string that ends with an escaped quote, and another one", false,
				@"SELECT p.Id FROM Products p WHERE p.Name = 'it\'' OR p.Name = 'a long name, and then some more of it'"),
			("a blank before a line break in a string", false,
				"SELECT STRING_AGG(p.\"Name\", ', \n') FROM \"Products\" p"),
			("a block comment with an apostrophe, and a wide string", false,
				"SELECT /* it's */ p.Id FROM Products p WHERE p.Name = 'a long name, and then some more of it, and more'"),
			("a string that reads like a join", false,
				"SELECT p.Id FROM Products p WHERE p.Name = 'JOIN us ON monday'"),
			("a string that reads like a long VALUES list", false,
				"SELECT 'VALUES\n(1),\n(2),\n(3),\n(4),\n(5),\n(6),\n(7)' FROM T"),
			("a line comment that is too long for one line", false,
				"SELECT 1 -- a comment that is wider than the pane and has an operator + 2"),
		];

		public static IEnumerable<string> Run()
		{
			var layout = new SqlLayout(60);

			foreach (var (name, supported, sql) in _cases)
				if (layout.FindProblem(sql) == null != supported)
					yield return $"SQL layout, '{name}': the text must {(supported ? "" : "not ")}be supported\n  {sql}";
		}
	}
}
