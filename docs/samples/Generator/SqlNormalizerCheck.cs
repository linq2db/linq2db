using System.Collections.Generic;

namespace DocsSamples.Generator
{
	/// <summary>
	/// What the C# / F# comparison rests on: alias names do not count, everything else does. Runs with every
	/// generation, before the samples.
	/// </summary>
	static class SqlNormalizerCheck
	{
		static readonly (string Name, bool Equal, string Left, string Right)[] _cases =
		[
			("table alias, brackets", true,
				"SELECT [p].[Id] FROM [Products] [p]",
				"SELECT [Item1].[Id]\nFROM\n\t[Products] [Item1]"),
			("table alias, double quotes on one side", true,
				"SELECT p.\"Id\" FROM \"Products\" p",
				"SELECT \"Item1\".\"Id\" FROM \"Products\" \"Item1\""),
			("table alias, backticks", true,
				"SELECT `p`.`Id` FROM `Products` `p`",
				"SELECT `x`.`Id` FROM `Products` `x`"),
			("table alias, unquoted", true,
				"SELECT p.Id FROM Products p",
				"SELECT after_1.Id FROM Products after_1"),
			("join", true,
				"SELECT [p].[Id] FROM [Products] [p] INNER JOIN [Categories] [c_1] ON [p].[CategoryId] = [c_1].[Id]",
				"SELECT [a].[Id] FROM [Products] [a] INNER JOIN [Categories] [b] ON [a].[CategoryId] = [b].[Id]"),
			("column alias of a sub-query", true,
				"SELECT [t1].[total] FROM (SELECT [p].[Price] * 2 as [total] FROM [Products] [p]) [t1] WHERE [t1].[total] > 1",
				"SELECT [x].[Item2] FROM (SELECT [y].[Price] * 2 as [Item2] FROM [Products] [y]) [x] WHERE [x].[Item2] > 1"),
			("correlated sub-query", true,
				"SELECT (SELECT COUNT(*) FROM [T] [a] WHERE [a].[Id] = [p].[Id]) FROM [P] [p]",
				"SELECT (SELECT COUNT(*) FROM [T] [b] WHERE [b].[Id] = [q].[Id]) FROM [P] [q]"),
			("alias of a VALUES list", true,
				"SELECT [s].[Id] FROM (VALUES (1), (2)) [s]([Id])",
				"SELECT [z].[Key] FROM (VALUES (1), (2)) [z]([Key])"),
			("same alias in two branches of a union", true,
				"SELECT [a].[Id] FROM [T] [a] UNION SELECT [a].[Id] FROM [U] [a]",
				"SELECT [a].[Id] FROM [T] [a] UNION SELECT [b].[Id] FROM [U] [b]"),
			("alias after CASE WHEN", true,
				"SELECT [t].[Kind] FROM (SELECT CASE WHEN [p].[Price] > 100 THEN 1 ELSE 0 END as [Kind] FROM [P] [p]) [t]",
				"SELECT [t].[Item1] FROM (SELECT CASE WHEN [p].[Price] > 100 THEN 1 ELSE 0 END as [Item1] FROM [P] [p]) [t]"),
			("alias after WITHIN GROUP", true,
				"SELECT [t].[Names] FROM (SELECT STRING_AGG([p].[Name], N',') WITHIN GROUP (ORDER BY [p].[Id]) as [Names] FROM [P] [p]) [t]",
				"SELECT [t].[Item1] FROM (SELECT STRING_AGG([p].[Name], N',') WITHIN GROUP (ORDER BY [p].[Id]) as [Item1] FROM [P] [p]) [t]"),
			("alias after DISTINCT ON", true,
				"SELECT t.a FROM (SELECT DISTINCT ON (p.\"C\") p.\"X\" + 1 as a FROM \"P\" p) t",
				"SELECT t.b FROM (SELECT DISTINCT ON (p.\"C\") p.\"X\" + 1 as b FROM \"P\" p) t"),
			("alias in the body of a CTE with a column list", true,
				"WITH [T] ([Total]) AS (SELECT [p].[A] as [x] FROM [P] [p]) SELECT [t].[Total] FROM [T] [t]",
				"WITH [T] ([Total]) AS (SELECT [p].[A] as [y] FROM [P] [p]) SELECT [t].[Total] FROM [T] [t]"),

			("another column", false,
				"SELECT [p].[Id] FROM [Products] [p]",
				"SELECT [p].[Name] FROM [Products] [p]"),
			("another table", false,
				"SELECT [p].[Id] FROM [Products] [p]",
				"SELECT [p].[Id] FROM [Categories] [p]"),
			("swapped aliases", false,
				"SELECT [p].[Id] FROM [T] [p] INNER JOIN [T] [c] ON [p].[Id] = [c].[ParentId]",
				"SELECT [p].[Id] FROM [T] [p] INNER JOIN [T] [c] ON [c].[Id] = [p].[ParentId]"),
			("one table used twice", false,
				"SELECT [p].[Id], [c].[Id] FROM [T] [p] CROSS JOIN [T] [c]",
				"SELECT [p].[Id], [p].[Id] FROM [T] [p] CROSS JOIN [T] [c]"),
			("another join condition", false,
				"SELECT [p].[Id] FROM [P] [p] INNER JOIN [C] [c] ON [p].[A] = [c].[Id]",
				"SELECT [p].[Id] FROM [P] [p] INNER JOIN [C] [c] ON [p].[B] = [c].[Id]"),
			("a real column named like an alias", false,
				"SELECT [p].[total] FROM [Products] [p]",
				"SELECT [p].[Item2] FROM [Products] [p]"),
			("a real column of a sub-query", false,
				"SELECT [t].[Price] FROM (SELECT [p].[Price], [p].[Id] as [x] FROM [P] [p]) [t]",
				"SELECT [t].[Cost] FROM (SELECT [p].[Cost], [p].[Id] as [x] FROM [P] [p]) [t]"),
			("another aliased column", false,
				"SELECT [t].[a] FROM (SELECT [p].[X] + 1 as [a], [p].[Y] + 1 as [b] FROM [P] [p]) [t]",
				"SELECT [t].[b] FROM (SELECT [p].[X] + 1 as [a], [p].[Y] + 1 as [b] FROM [P] [p]) [t]"),
			("swapped columns of a CTE without a column list", false,
				"WITH T AS (SELECT p.A as Total, p.B as Net FROM P p) SELECT t.Total, t.Net FROM T t",
				"WITH T AS (SELECT p.A as Net, p.B as Total FROM P p) SELECT t.Total, t.Net FROM T t"),
			("a value", false,
				"SELECT [p].[Id] FROM [P] [p] WHERE [p].[Id] = 1",
				"SELECT [p].[Id] FROM [P] [p] WHERE [p].[Id] = 2"),
			("a string", false,
				"SELECT 'a b' FROM [P] [p]",
				"SELECT 'a  b' FROM [P] [p]"),
			("a column set by an upsert", false,
				"INSERT INTO `S` (`A`) VALUES (1) ON DUPLICATE KEY UPDATE `A` = `A` + 5",
				"INSERT INTO `S` (`A`) VALUES (1) ON DUPLICATE KEY UPDATE `A` = `B` + 5"),
			("a missing sub-query", false,
				"SELECT [p].[Id], (SELECT COUNT(*) FROM [T] [t]) FROM [P] [p]",
				"SELECT [p].[Id] FROM [P] [p]"),
		];

		public static IEnumerable<string> Run()
		{
			foreach (var (name, equal, left, right) in _cases)
			{
				var l = SqlNormalizer.Normalize(left);
				var r = SqlNormalizer.Normalize(right);

				if (l == r != equal)
					yield return $"SQL comparison, '{name}': the texts must be {(equal ? "equal" : "different")}\n  {l}\n  {r}";
			}
		}
	}
}
