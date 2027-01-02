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
		[ActiveIssue(6486, Details = "all-lowercase class name raises CS8981", Arguments = "CSharp,FSharpKeywords", ErrorMessage = "Compilation failed (CS8981):")]
		[ActiveIssue(6486, Details = "all-lowercase class name raises CS8981", Arguments = "CSharp,NameWithSpace" , ErrorMessage = "Compilation failed (CS8981):")]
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

		static IEnumerable<TestCaseData> HidingNameCases()
		{
			// raw names keep the context property singular, so it is named exactly as the inherited member
			(NameCase Case, bool RawNames)[] cases =
			[
				(new("TableNamedOptions"          , "Options"          , "Value")      , false),
				(new("TableNamedMappingSchema"    , "MappingSchema"    , "Value")      , true),
				(new("TableNamedUseMappingSchema" , "UseMappingSchema" , "Value")      , true),
				(new("ColumnNamedEquals"          , "Parent"           , "Equals")     , false),
				(new("ColumnNamedGetHashCode"     , "Parent"           , "GetHashCode"), false),
			];

			foreach (var language in Enum.GetValues<ScaffoldLanguage>())
				foreach (var (nameCase, rawNames) in cases)
					yield return new TestCaseData(language, nameCase, rawNames)
						.SetArgDisplayNames(language.ToString(), nameCase.Name);
		}

		[ActiveIssue(6808, Details = "table named as an inherited member raises CS0108" , Arguments = "CSharp,TableNamedOptions"         , ErrorMessage = "hides inherited member 'DataConnection.Options'")]
		[ActiveIssue(6808, Details = "table named as an inherited member raises CS0108" , Arguments = "CSharp,TableNamedMappingSchema"   , ErrorMessage = "hides inherited member 'DataConnection.MappingSchema'")]
		[ActiveIssue(6808, Details = "table named as an inherited member raises CS0108" , Arguments = "CSharp,TableNamedUseMappingSchema", ErrorMessage = "hides inherited member 'DataConnection.UseMappingSchema(MappingSchema)'")]
		[ActiveIssue(6808, Details = "column named as an inherited member raises CS0108", Arguments = "CSharp,ColumnNamedEquals"         , ErrorMessage = "hides inherited member 'object.Equals(object?)'")]
		[ActiveIssue(6808, Details = "column named as an inherited member raises CS0108", Arguments = "CSharp,ColumnNamedGetHashCode"    , ErrorMessage = "hides inherited member 'object.GetHashCode()'")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6808")]
		[TestCaseSource(nameof(HidingNameCases))]
		public void MemberNamesThatHideInheritedMembers(ScaffoldLanguage language, NameCase nameCase, bool rawNames)
		{
			var schema = ProviderProfile.SQLite.CreateSchema();
			schema.AddTable(nameCase.Table, [Col("Id", "int"), .. nameCase.Columns.Select(static c => Col(c, "text"))], primaryKey: ["Id"]);

			var model = ScaffoldHarness.Build(
				$"{nameof(MemberNamesThatHideInheritedMembers)}_{nameCase.Name}",
				language,
				ProviderProfile.SQLite,
				schema,
				options =>
				{
					if (rawNames)
						RawNames(options);
				});

			using var db = new SqliteTestDb();

			var report = ModelSmoke.Run(model, db.Options);

			report.Tables.ShouldBe(1);
			report.Rows.ShouldBe(ModelSmoke.RowCount);
		}

		// C# only: the issue is about the C# scaffolder. Tables are generated by name, so Category comes before Parent.
		// With Parent as the only table the generator throws instead.
		[ActiveIssue(6808, Details = "columns named as the members of IEquatable raise CS0102", ErrorMessage = "The type 'Parent' already contains a definition for 'Equals'")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6808")]
		public void EquatableWithEqualityNamesAfterOrdinaryTable()
		{
			var schema = ProviderProfile.SQLite.CreateSchema();
			schema.AddTable("Category", [Col("Id", "int"), Col("Value", "text")], primaryKey: ["Id"]);
			schema.AddTable("Parent"  , [Col("Id", "int"), Col("Equals", "text"), Col("GetHashCode", "text")], primaryKey: ["Id"]);

			var model = ScaffoldHarness.Build(
				nameof(EquatableWithEqualityNamesAfterOrdinaryTable),
				ScaffoldLanguage.CSharp,
				ProviderProfile.SQLite,
				schema,
				static options => options.DataModel.GenerateIEquatable = true);

			using var db = new SqliteTestDb();

			var report = ModelSmoke.Run(model, db.Options);

			report.Tables.ShouldBe(2);
			report.Rows.ShouldBe(2 * ModelSmoke.RowCount);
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
