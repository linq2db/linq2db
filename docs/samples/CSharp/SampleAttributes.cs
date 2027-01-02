using System;

namespace DocsSamples
{
	/// <summary>Database ids, as in <c>_sampleDatabases</c> of <c>docs/source/docfx.json</c>.</summary>
	public static class Db
	{
		public const string SqlServer  = "sqlserver";
		public const string PostgreSQL = "postgresql";
		public const string MySql      = "mysql";
		public const string Oracle     = "oracle";
		public const string SQLite     = "sqlite";
		public const string ClickHouse = "clickhouse";
		public const string DuckDB     = "duckdb";
		public const string Firebird   = "firebird";
	}

	/// <summary>Marks a class or an F# module whose methods are the samples of one page.</summary>
	/// <param name="name">First part of the sample ids and the folder of the generated includes.</param>
	[AttributeUsage(AttributeTargets.Class)]
	public sealed class ArticleAttribute(string name) : Attribute
	{
		public string Name { get; } = name;

		/// <summary>Databases of the samples that name none. Empty: <c>_sampleDatabases</c>.</summary>
		public string[] Databases { get; set; } = [];

		/// <summary>Longest SQL line, in characters.</summary>
		public int SqlWidth { get; set; } = 100;
	}

	/// <summary>
	/// Marks a C# sample: a static method that takes a <c>ShopDb</c> and returns a query, or runs its commands and
	/// returns the rows it read, or nothing. The page shows the code between <c>// &lt;sample id&gt;</c> and
	/// <c>// &lt;/sample&gt;</c>.
	/// </summary>
	[AttributeUsage(AttributeTargets.Method)]
	public sealed class SampleAttribute(string id) : Attribute
	{
		public string Id { get; } = id;

		/// <summary>Databases of the picker, in its order. Empty: the article's.</summary>
		public string[] Databases { get; set; } = [];

		/// <summary>Those of the databases that Linq To DB refuses to generate this sample for.</summary>
		public string[] Unsupported { get; set; } = [];

		/// <summary>Part of the refusal's message. Required with <see cref="Unsupported"/>.</summary>
		public string? Refusal { get; set; }

		/// <summary>What the page shows instead of the SQL; <c>{0}</c> is the database.</summary>
		public string UnsupportedText { get; set; } = "{0} does not support this query.";

		/// <summary>Why the sample has no F# version. The page shows it instead of the code.</summary>
		public string? NoFSharp { get; set; }

		/// <summary>
		/// The generator reads no rows instead of one row of <c>NULL</c>, for a query that can't read such a row.
		/// A query that needs a row to send its next command then loses that command.
		/// </summary>
		public bool NoRows { get; set; }
	}

	/// <summary>Marks the F# version of the C# sample with the same id.</summary>
	[AttributeUsage(AttributeTargets.Method)]
	public sealed class FSharpSampleAttribute(string id) : Attribute
	{
		public string Id { get; } = id;

		/// <summary>Why the SQL is not the one of the C# version, for maintainers. The SQL on the page then follows the chosen language.</summary>
		public string? SqlDiffers { get; set; }
	}

	/// <summary>Marks a database whose server refuses the SQL that Linq To DB generates for the sample.</summary>
	/// <param name="database">The database.</param>
	/// <param name="issue">Link to the issue.</param>
	/// <param name="error">Part of the server's error message.</param>
	[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
	public sealed class KnownIssueAttribute(string database, string issue, string error) : Attribute
	{
		public string Database { get; } = database;
		public string Issue    { get; } = issue;
		public string Error    { get; } = error;
	}
}
