using System;
using System.Linq;

using LinqToDB.CodeModel;
using LinqToDB.DataModel;
using LinqToDB.Scaffold;
using LinqToDB.SqlQuery;

using NUnit.Framework;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;

using Shouldly;

using Tests.Scaffold.Harness;

using static Tests.Scaffold.Harness.TestSchema;

namespace Tests.Scaffold
{
	[TestFixture]
	public sealed class HarnessSelfTests
	{
		[Test]
		public void CSharpCompileErrorFails()
		{
			var result = CSharpCompiler.Compile(
				"SelfTest_CSharpError_" + Guid
					.NewGuid()
					.ToString("N"),
				[new SourceFile("Broken.cs", "namespace Broken { public class C { public int M() { return 1 } } }")]);

			result.Success.ShouldBeFalse();
			result.Failures.ShouldContain(d => d.Id == "CS1002");
			result
				.Report()
				.ShouldContain("    1: namespace Broken");
		}

		[Test]
		public void FSharpCompileErrorFails()
		{
			var result = FSharpCompiler.Compile(
				"SelfTest_FSharpError_" + Guid
					.NewGuid()
					.ToString("N"),
				[new SourceFile("Broken.fs", "namespace Broken\n\nmodule M =\n    let f (x : int) : string = x\n")],
				nullable: true);

			result.Success.ShouldBeFalse();
			result.Failures.ShouldContain(d => d.Id == "FS0001");
			result
				.Report()
				.ShouldContain("    4:     let f (x : int) : string = x");
		}

		[Test]
		public void CSharpWarningFailsUnlessAllowed()
		{
			var source = new SourceFile("Warning.cs", "namespace W { public class C { public void M() { int unused; } } }");

			var failed  = CSharpCompiler.Compile($"SelfTest_CSharpWarning_{Guid.NewGuid():N}", [source]);
			var allowed = CSharpCompiler.Compile($"SelfTest_CSharpWarning_{Guid.NewGuid():N}", [source], ["CS0168"]);

			failed.Success.ShouldBeFalse();
			failed.Failures.ShouldContain(d => d.Id == "CS0168" && d.Severity == CompileDiagnosticSeverity.Warning);
			allowed.Success.ShouldBeTrue();
		}

		[Test]
		public void FSharpWarningFailsUnlessAllowed()
		{
			// FS0025: incomplete pattern match
			var source = new SourceFile("Warning.fs", "namespace W\n\nmodule M =\n    let f (x : int option) = match x with Some v -> v\n");

			var failed  = FSharpCompiler.Compile($"SelfTest_FSharpWarning_{Guid.NewGuid():N}", [source], nullable: true);
			var allowed = FSharpCompiler.Compile($"SelfTest_FSharpWarning_{Guid.NewGuid():N}", [source], nullable: true, ["FS0025"]);

			failed.Success.ShouldBeFalse();
			failed.Failures.ShouldContain(d => d.Id == "FS0025" && d.Severity == CompileDiagnosticSeverity.Warning);
			allowed.Success.ShouldBeTrue();
		}

		[Test]
		public void FSharpFloorLanguageVersionChecked()
		{
			// accessor-level access modifiers on an auto-property need F# 10
			var result = FSharpCompiler.Compile(
				"SelfTest_FSharpFloor_" + Guid
					.NewGuid()
					.ToString("N"),
				[new SourceFile("Floor.fs", "namespace Floor\n\ntype C() =\n    member val X = 0 with public get, private set\n")],
				nullable: true);

			result.Success.ShouldBeFalse();
			result.Failures.ShouldContain(d => d.Severity == CompileDiagnosticSeverity.Error && d.Message.StartsWith("[langversion:9.0]"));
			result.Failures.ShouldNotContain(d => d.Message.StartsWith("[langversion:latest]"));
		}

		[Test]
		public void FSharpLatestLanguageVersionChecked()
		{
			// F# 11 reads [NotNullIfNotNull] on ExpressionVisitor.Visit, so nonNull over its result is FS3262
			var result = FSharpCompiler.Compile(
				"SelfTest_FSharpLatest_" + Guid
					.NewGuid()
					.ToString("N"),
				[new SourceFile("Latest.fs", "namespace Latest\n\nopen System.Linq.Expressions\n\nmodule M =\n    let f (v : ExpressionVisitor) (x : Expression) = v.Visit(x) |> nonNull\n")],
				nullable: true);

			result.Success.ShouldBeFalse();
			result.Failures.ShouldContain(d => d.Id == "FS3262" && d.Message.StartsWith("[langversion:latest]"));
			result.Failures.ShouldNotContain(d => d.Message.StartsWith("[langversion:9.0]"));
		}

		[Test]
		[ActiveIssue(1, ErrorMessage = "expected failure")]
		public void ActiveIssueHoldsOnDeclaredFailure()
		{
			throw new InvalidOperationException("expected failure");
		}

		[TestCase(ScaffoldLanguage.CSharp)]
		[TestCase(ScaffoldLanguage.FSharp)]
		[ActiveIssue(1, Arguments = "FSharp", ErrorMessage = "expected failure")]
		public void ActiveIssueTargetsArguments(ScaffoldLanguage language)
		{
			if (language == ScaffoldLanguage.FSharp)
				throw new InvalidOperationException("expected failure");
		}

		// pinned test body: passes, or fails with specified message
		sealed class PinnedBody(Test test, string? failure) : TestCommand(test)
		{
			public override TestResult Execute(TestExecutionContext context)
			{
				if (failure != null)
					throw new InvalidOperationException(failure);

				context.CurrentResult.SetResult(ResultState.Success);
				return context.CurrentResult;
			}
		}

		static class PinnedFixture
		{
			public static void Method()
			{
			}
		}

		// outcomes that fail the run can't be asserted by a pinned test itself: the attribute command runs over a stub body
		static TestResult ExecutePinned(string? failure, string errorMessage = "expected failure")
		{
			var test    = new TestMethod(new MethodWrapper(typeof(PinnedFixture), nameof(PinnedFixture.Method)));
			var context = new TestExecutionContext { CurrentTest = test, CurrentResult = test.MakeTestResult() };

			return new ActiveIssueAttribute(1) { ErrorMessage = errorMessage }
				.Wrap(new PinnedBody(test, failure))
				.Execute(context);
		}

		static string CompileReport(string code)
		{
			var result = CSharpCompiler.Compile($"SelfTest_Pin_{Guid.NewGuid():N}", [new SourceFile("Pin.cs", code)]);

			result.Success.ShouldBeFalse();

			return result.Report();
		}

		[Test]
		public void CompilePinHoldsOnPinnedIdOnly()
		{
			var report = CompileReport("namespace P { public class C { public Missing M() => null; } }");

			var result = ExecutePinned(report, CompileResult.FailedWith("CS0246"));

			result.ResultState.ShouldBe(ResultState.Inconclusive);
		}

		[Test]
		public void CompilePinFailsOnPinnedIdPlusAnother()
		{
			var report = CompileReport("namespace P { public class C { public Missing M() => null; public int N() => undefinedName; } }");

			var result = ExecutePinned(report, CompileResult.FailedWith("CS0246"));

			result.ResultState.ShouldBe(ResultState.Failure);
		}

		[Test]
		public void ActiveIssueFailsWhenTestPasses()
		{
			var result = ExecutePinned(null);

			result.ResultState.ShouldBe(ResultState.Failure);
			result.Message.ShouldStartWith("[ActiveIssue] Test passed");
		}

		[Test]
		public void ActiveIssueFailsOnUndeclaredFailure()
		{
			var result = ExecutePinned("unrelated failure");

			result.ResultState.ShouldBe(ResultState.Failure);
			result.Message.ShouldStartWith("[ActiveIssue] Expected failure");
		}

		[Test]
		public void GeneratedModelLoads([Values] ScaffoldLanguage language)
		{
			var schema = ProviderProfile.SQLite.CreateSchema();
			schema.AddTable("Person", [Col("Id", "int"), Col("Name", "text", nullable: true)], primaryKey: ["Id"]);

			var model = ScaffoldHarness.Build(nameof(GeneratedModelLoads), language, ProviderProfile.SQLite, schema);

			model.ContextType.Name.ShouldBe("TestDataContext");
			model
				.GetType("Person")
				.ShouldNotBeNull();

			using var db = new SqliteTestDb();

			var report = ModelSmoke.Run(model, db.Options);

			report.Tables.ShouldBe(1);
			report.Rows.ShouldBe(ModelSmoke.RowCount);
			report.FindMethods.ShouldNotBeEmpty();
		}

		sealed class SmokeMutation : ScaffoldInterceptors
		{
			public Action<AssociationModel>? Association { get; init; }
			public Action<EntityModel>?      Entity      { get; init; }

			public override void PreprocessAssociation(ITypeParser typeParser, AssociationModel associationModel) => Association?.Invoke(associationModel);
			public override void PreprocessEntity     (ITypeParser typeParser, EntityModel      entityModel     ) => Entity     ?.Invoke(entityModel);
		}

		static TestSchema ParentChild()
		{
			var schema = ProviderProfile.SQLite.CreateSchema();

			schema.AddTable("Parent", [Col("Id", "int"), Col("Name", "text")], primaryKey: ["Id"]);
			schema.AddTable("Child" , [Col("Id", "int"), Col("ParentId", "int")], primaryKey: ["Id"]);
			schema.AddForeignKey("FK_Child_Parent", new SqlObjectName("Child"), new SqlObjectName("Parent"), ("ParentId", "Id"));

			return schema;
		}

		// the model compiles and maps, but contradicts the schema: smoke must fail
		static string SmokeFailure(ScaffoldedModel model)
		{
			using var db = new SqliteTestDb();

			return ModelSmoke.Failure(model, db.Options);
		}

		[Test]
		public void SmokeRejectsAssociationOnWrongColumn([Values] ScaffoldLanguage language)
		{
			var interceptors = new SmokeMutation
			{
				Association = static association => association.FromColumns = [association.Source.Columns.Single(static c => c.Metadata.Name == "Id")],
			};

			var model = ScaffoldHarness.Build(nameof(SmokeRejectsAssociationOnWrongColumn), language, ProviderProfile.SQLite, ParentChild(), interceptors: interceptors);

			SmokeFailure(model)
				.ShouldContain("no schema foreign key");
		}

		[Test]
		public void SmokeRejectsRequiredAssociationOverNullableForeignKey([Values] ScaffoldLanguage language)
		{
			var schema = ProviderProfile.SQLite.CreateSchema();

			schema.AddTable("Parent", [Col("Id", "int"), Col("Name", "text")], primaryKey: ["Id"]);
			schema.AddTable("Child" , [Col("Id", "int"), Col("ParentId", "int", nullable: true)], primaryKey: ["Id"]);
			schema.AddForeignKey("FK_Child_Parent", new SqlObjectName("Child"), new SqlObjectName("Parent"), ("ParentId", "Id"));

			// required association renders INNER JOIN in LoadWith: child with NULL ParentId is lost
			var interceptors = new SmokeMutation
			{
				Association = static association => association.SourceMetadata.CanBeNull = false,
			};

			var model = ScaffoldHarness.Build(nameof(SmokeRejectsRequiredAssociationOverNullableForeignKey), language, ProviderProfile.SQLite, schema, interceptors: interceptors);

			SmokeFailure(model)
				.ShouldContain("rows loaded with association Child.");
		}

		[Test]
		public void SmokeRejectsAssociationOnOtherForeignKey([Values] ScaffoldLanguage language)
		{
			var schema = ProviderProfile.SQLite.CreateSchema();

			schema.AddTable("User"   , [Col("Id", "int"), Col("Name", "text")], primaryKey: ["Id"]);
			schema.AddTable("Message", [Col("Id", "int"), Col("FromId", "int"), Col("ToId", "int")], primaryKey: ["Id"]);
			schema.AddForeignKey("FK_Message_From", new SqlObjectName("Message"), new SqlObjectName("User"), ("FromId", "Id"));
			schema.AddForeignKey("FK_Message_To"  , new SqlObjectName("Message"), new SqlObjectName("User"), ("ToId"  , "Id"));

			// both associations follow FK_Message_From, none follows FK_Message_To
			var interceptors = new SmokeMutation
			{
				Association = static association =>
				{
					if (association.ForeignKeyName == "FK_Message_To")
						association.FromColumns = [association.Source.Columns.Single(static c => c.Metadata.Name == "FromId")];
				},
			};

			var model = ScaffoldHarness.Build(nameof(SmokeRejectsAssociationOnOtherForeignKey), language, ProviderProfile.SQLite, schema, interceptors: interceptors);

			SmokeFailure(model)
				.ShouldContain("foreign key FK_Message_From: 2 associations from Message, 2 backreferences on User");
		}

		[Test]
		public void SmokeRejectsMissingForeignKeyAssociation([Values] ScaffoldLanguage language)
		{
			// backreference only
			var interceptors = new SmokeMutation
			{
				Association = static association => association.Property = null,
			};

			var model = ScaffoldHarness.Build(nameof(SmokeRejectsMissingForeignKeyAssociation), language, ProviderProfile.SQLite, ParentChild(), interceptors: interceptors);

			SmokeFailure(model)
				.ShouldContain("foreign key FK_Child_Parent: 0 associations from Child, 1 backreferences on Parent");
		}

		[Test]
		public void SmokeAcceptsAssociationToEntityWithoutContextProperty([Values] ScaffoldLanguage language)
		{
			// Parent has a table, but no rows: Child.Parent is checked for structure, not data
			var interceptors = new SmokeMutation
			{
				Entity = static entity =>
				{
					if (entity.Metadata.Name?.Name == "Parent")
					{
						entity.ContextProperty = null;
						entity.FindExtensions  = FindTypes.None;
					}
				},
			};

			var model = ScaffoldHarness.Build(nameof(SmokeAcceptsAssociationToEntityWithoutContextProperty), language, ProviderProfile.SQLite, ParentChild(), interceptors: interceptors);

			using var db = new SqliteTestDb();

			var report = ModelSmoke.Run(model, db.Options);

			report.Tables.ShouldBe(1);
			report.Associations.ShouldBe(1);
		}

		[Test]
		public void SmokeRejectsOneToOneOverNullableSecondForeignKey([Values] ScaffoldLanguage language)
		{
			var schema = ProviderProfile.SQLite.CreateSchema();

			schema.AddTable("User"   , [Col("Id", "int"), Col("Name", "text")], primaryKey: ["Id"]);
			schema.AddTable("Message", [Col("Id", "int"), Col("FromId", "int"), Col("ToId", "int", nullable: true)], primaryKey: ["Id"]);
			schema.AddForeignKey("FK_Message_From", new SqlObjectName("Message"), new SqlObjectName("User"), ("FromId", "Id"));
			schema.AddForeignKey("FK_Message_To"  , new SqlObjectName("Message"), new SqlObjectName("User"), ("ToId"  , "Id"));

			// one-to-one backreference over non-unique, nullable ToId
			var interceptors = new SmokeMutation
			{
				Association = static association =>
				{
					if (association.ForeignKeyName == "FK_Message_To")
						association.ManyToOne = false;
				},
			};

			var model = ScaffoldHarness.Build(nameof(SmokeRejectsOneToOneOverNullableSecondForeignKey), language, ProviderProfile.SQLite, schema, interceptors: interceptors);

			SmokeFailure(model)
				.ShouldContain(" of row [");
		}

		[Test]
		public void SmokeRejectsFindWithoutPredicateOnIdentityTable()
		{
			const string predicate = "e.Id == id";

			// besides identity, Child has only a foreign key column: rows 0 and 2 reference the same parent
			var schema = ProviderProfile.SQLite.CreateSchema();
			schema.AddTable("Parent", [Col("Code", "text"), Col("Name", "text")], primaryKey: ["Code"]);
			schema.AddTable("Child" , [Col("Id", "int"), Col("ParentCode", "text")], primaryKey: ["Id"], identity: "Id");
			schema.AddForeignKey("FK_Child_Parent", new SqlObjectName("Child"), new SqlObjectName("Parent"), ("ParentCode", "Code"));

			var source = Generator.Generate(nameof(SmokeRejectsFindWithoutPredicateOnIdentityTable), ScaffoldLanguage.CSharp, ProviderProfile.SQLite, schema);

			source.Code.ShouldContain(predicate);

			var files = source
				.Files
				.Select(static f => new SourceCodeFile(f.FileName, f.Code.Replace(predicate, "true", StringComparison.Ordinal)))
				.ToArray();
			var model = ScaffoldHarness.Compile(source with { Files = files });

			SmokeFailure(model)
				.ShouldContain("found another row");
		}

		[Test]
		public void SmokeRejectsReversedSelfReference([Values] ScaffoldLanguage language)
		{
			var schema = ProviderProfile.SQLite.CreateSchema();

			schema.AddTable("Node", [Col("Id", "int"), Col("ParentId", "int")], primaryKey: ["Id"]);
			schema.AddForeignKey("FK_Node_Node", new SqlObjectName("Node"), new SqlObjectName("Node"), ("ParentId", "Id"));

			// parent property joins on Id = ParentId, children collection on ParentId = Id
			var interceptors = new SmokeMutation
			{
				Association = static association => (association.FromColumns, association.ToColumns) = (association.ToColumns, association.FromColumns),
			};

			var model = ScaffoldHarness.Build(nameof(SmokeRejectsReversedSelfReference), language, ProviderProfile.SQLite, schema, interceptors: interceptors);

			SmokeFailure(model)
				.ShouldContain("is collection on source side of FK_Node_Node");
		}

		[Test]
		public void SmokeRejectsColumnNotInSchema([Values] ScaffoldLanguage language)
		{
			var interceptors = new SmokeMutation
			{
				Entity = static entity =>
				{
					if (entity.Metadata.Name?.Name == "Parent")
						entity.Columns.Single(static c => c.Metadata.Name == "Name").Metadata.Name = "NotInSchema";
				},
			};

			var model = ScaffoldHarness.Build(nameof(SmokeRejectsColumnNotInSchema), language, ProviderProfile.SQLite, ParentChild(), interceptors: interceptors);

			SmokeFailure(model)
				.ShouldContain("no column named NotInSchema");
		}

		[Test]
		public void SmokeRejectsFindWithSwappedKeys()
		{
			const string predicate = "e.K1 == k1 && e.K2 == k2";

			var schema = ProviderProfile.SQLite.CreateSchema();
			schema.AddTable("Item", [Col("K1", "int"), Col("K2", "int"), Col("Name", "text")], primaryKey: ["K1", "K2"]);

			var source = Generator.Generate(nameof(SmokeRejectsFindWithSwappedKeys), ScaffoldLanguage.CSharp, ProviderProfile.SQLite, schema);

			source.Code.ShouldContain(predicate);

			var files = source
				.Files
				.Select(static f => new SourceCodeFile(f.FileName, f.Code.Replace(predicate, "e.K1 == k2 && e.K2 == k1", StringComparison.Ordinal)))
				.ToArray();
			var model = ScaffoldHarness.Compile(source with { Files = files });

			SmokeFailure(model)
				.ShouldContain("didn't find row");
		}
	}
}
