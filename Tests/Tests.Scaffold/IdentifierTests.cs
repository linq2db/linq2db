using System;
using System.Collections.Generic;
using System.Linq;

using LinqToDB.Naming;
using LinqToDB.Scaffold;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

using Tests.Scaffold.Harness;

using static Tests.Scaffold.Harness.TestSchema;

namespace Tests.Scaffold
{
	[TestFixture]
	public sealed class IdentifierTests
	{
		public sealed record NameCase(string Name, string Table, params string[] Columns)
		{
			public override string ToString() => Name;
		}

		static IEnumerable<TestCaseData> NameCases()
		{
			NameCase[] cases =
			[
				new("CSharpKeywords"              , "class"   , "event", "namespace"),
				new("FSharpKeywords"              , "type"    , "mod", "val", "end", "base"),
				new("NameWithSpace"               , "my table", "my col"),
				new("LeadingDigit"                , "Data"    , "1st"),
				new("NonAscii"                    , "Data"    , "Größe"),
				new("ColumnNamedAsEntity"         , "Person"  , "Person"),
				new("ColumnNamedEmpty"            , "Data"    , "Empty"),
				new("ColumnNamedAsContext"        , "Data"    , "TestDataContext"),
			];

			foreach (var language in Enum.GetValues<ScaffoldLanguage>())
				foreach (var nameCase in cases)
					yield return new TestCaseData(language, nameCase)
						.SetArgDisplayNames(language.ToString(), nameCase.Name);
		}

		static void RawNames(ScaffoldOptions options)
		{
			options.DataModel.EntityClassNameOptions           = new() { Casing = NameCasing.None, Pluralization = Pluralization.None };
			options.DataModel.EntityColumnPropertyNameOptions  = new() { Casing = NameCasing.None };
			options.DataModel.EntityContextPropertyNameOptions = new() { Casing = NameCasing.None, Pluralization = Pluralization.None };
		}

		[TestCaseSource(nameof(NameCases))]
		public void RoundTrip(ScaffoldLanguage language, NameCase nameCase)
		{
			var schema = ProviderProfile.SQLite.CreateSchema();
			schema.AddTable(nameCase.Table, [Col("Id", "int"), .. nameCase.Columns.Select(static c => Col(c, "text"))], primaryKey: ["Id"]);

			var model = ScaffoldHarness.Build($"{nameof(IdentifierTests)}_{nameCase.Name}", language, ProviderProfile.SQLite, schema, RawNames);

			using var db = new SqliteTestDb();

			var report = ModelSmoke.Run(model, db.Options);

			report.Tables.ShouldBe(1);
			report.Rows.ShouldBe(ModelSmoke.RowCount);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6486")]
		public void LowerCaseClassNames()
		{
			var schema = ProviderProfile.SQLite.CreateSchema();

			foreach (var table in new[] { "mytable", "async", "my_table", "table1", "größe" })
				schema.AddTable(table, [Col("Id", "int")], primaryKey: ["Id"]);

			schema.Tables[0] = schema.Tables[0] with { Description = "Table description" };
			schema.AddTable(new SqlObjectName("nested", Database: "sch", Schema: "sch"), [Col("Id", "int")], primaryKey: ["Id"]);

			var model = ScaffoldHarness.Build(
				nameof(LowerCaseClassNames),
				ScaffoldLanguage.CSharp,
				ProviderProfile.SQLite,
				schema,
				options =>
				{
					RawNames(options);
					options.DataModel.SchemaClassNameOptions = new() { Casing = NameCasing.None, Pluralization = Pluralization.None };
					options.DataModel.IncludeDatabaseName    = true;
				});

			// suppression is emitted only for names that raise CS8981: mytable, sch, nested
			var disables = model.Source.Code.Split("#pragma warning disable CS8981").Length - 1;
			var restores = model.Source.Code.Split("#pragma warning restore CS8981").Length - 1;

			disables.ShouldBe(3);
			restores.ShouldBe(3);
		}

		// newer contextual keywords that are not valid as a C# type name, so they are written as verbatim identifiers
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6486")]
		public void LowerCaseContextualKeywordClassNames([Values("file", "scoped", "required", "extension", "closed", "union")] string name)
		{
			var schema = ProviderProfile.SQLite.CreateSchema();
			schema.AddTable(name, [Col("Id", "int")], primaryKey: ["Id"]);

			var model = ScaffoldHarness.Build(
				nameof(LowerCaseContextualKeywordClassNames) + "_" + name,
				ScaffoldLanguage.CSharp,
				ProviderProfile.SQLite,
				schema,
				RawNames);

			var code = model.Source.Code;

			code.ShouldContain("class @" + name);
			code.ShouldNotContain("CS8981");
		}

		// the same words are valid member names, so columns keep their names as they are
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6486")]
		public void ContextualKeywordColumnNames()
		{
			var schema = ProviderProfile.SQLite.CreateSchema();
			schema.AddTable(
				"Data",
				[Col("Id", "int"), Col("file", "int"), Col("scoped", "int"), Col("required", "int"), Col("extension", "int"), Col("closed", "int"), Col("union", "int")],
				primaryKey: ["Id"]);

			var model = ScaffoldHarness.Build(
				nameof(ContextualKeywordColumnNames),
				ScaffoldLanguage.CSharp,
				ProviderProfile.SQLite,
				schema,
				RawNames);

			var code = model.Source.Code;

			foreach (var name in new[] { "file", "scoped", "required", "extension", "closed", "union" })
			{
				code.ShouldContain(" " + name + " ");
				code.ShouldNotContain("@" + name);
			}
		}

		[Test]
		public void KeywordSchema([Values] ScaffoldLanguage language)
		{
			var schema = ProviderProfile.SQLite.CreateSchema();
			schema.AddTable(new SqlObjectName("Data", Database: "class", Schema: "class"), [Col("Id", "int"), Col("Value", "text")], primaryKey: ["Id"]);

			var model = ScaffoldHarness.Build(
				nameof(KeywordSchema),
				language,
				ProviderProfile.SQLite,
				schema,
				options =>
				{
					RawNames(options);
					options.DataModel.IncludeDatabaseName = true;
				});

			using var db = new SqliteTestDb("class");

			ModelSmoke
				.Run(model, db.Options)
				.Rows
				.ShouldBe(ModelSmoke.RowCount);
		}

		[Test]
		public void TablesNormalizingToSameName([Values] ScaffoldLanguage language)
		{
			var schema = ProviderProfile.SQLite.CreateSchema();
			schema.AddTable("user_info", [Col("Id", "int"), Col("Value", "text")], primaryKey: ["Id"]);
			schema.AddTable("UserInfo" , [Col("Id", "int"), Col("Code" , "int" )], primaryKey: ["Id"]);

			var model = ScaffoldHarness.Build(nameof(TablesNormalizingToSameName), language, ProviderProfile.SQLite, schema);

			using var db = new SqliteTestDb();

			var report = ModelSmoke.Run(model, db.Options);

			report.Tables.ShouldBe(2);
			model.Types
				.Count(static t => t.Name.StartsWith("UserInfo", StringComparison.Ordinal))
				.ShouldBe(2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4831")]
		[ActiveIssue(4831, Arguments = "CSharp", ErrorMessage = "Compilation failed (CS0246):")]
		public void ViewNamedTable([Values] ScaffoldLanguage language)
		{
			var schema = ProviderProfile.SQLite.CreateSchema();
			schema.AddView(new SqlObjectName("Table"), [Col("Id", "int"), Col("Value", "text", nullable: true)]);

			var model = ScaffoldHarness.Build(nameof(ViewNamedTable), language, ProviderProfile.SQLite, schema);

			using var db = new SqliteTestDb();

			ModelSmoke
				.Run(model, db.Options)
				.Rows
				.ShouldBe(ModelSmoke.RowCount);
		}
	}
}
