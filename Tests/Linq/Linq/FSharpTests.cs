using System;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.FSharp;
using LinqToDB.Internal.Interceptors;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class FSharpTests : TestBase
	{
		[Test]
		public void LoadSingle([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.LoadSingle(db);
		}

		[Test]
		public void LoadSingleWithStaticLet([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.LoadSingleWithStaticLet(db);
		}

		[Test]
		public void RecordParametersMapping([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.RecordParametersMapping(db);
		}

		// informix still struggle with non-ascii data in 2026
		[Test]
		public void RecordProjectionColumnsOnly([DataSources(TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.RecordProjectionColumnsOnly(db);

			if (db is DataConnection dc)
			{
				Assert.That(dc.LastQuery, Contains.Substring("WHERE"));
			}
		}

		[Test]
		public void RecordComplexProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.RecordComplexProjection(db);

			if (db is DataConnection dc)
			{
				Assert.That(dc.LastQuery, Contains.Substring("WHERE"));
			}
		}

		[Test]
		public void RecordProjectionAll([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.RecordProjectionAll(db);

			if (db is DataConnection dc)
			{
				Assert.That(dc.LastQuery, Contains.Substring("WHERE"));
			}
		}

		[Test]
		public void RecordProjectionWithStaticLet([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.RecordProjectionWithStaticLet(db);

			if (db is DataConnection dc)
			{
				Assert.That(dc.LastQuery, Contains.Substring("WHERE"));
			}
		}

		[Test]
		public void ComplexRecordParametersMapping([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.ComplexRecordParametersMapping(db);
		}

		[Test]
		public void ComplexRecordParametersMappingUsingRecordReaderBuilder([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.WhereTest.ComplexRecordParametersMappingUsingRecordReaderBuilder(db);
		}

		[Test]
		public void UnionRecord1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.UnionRecord1(db);
		}

		[Test]
		public void UnionRecord2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.UnionRecord2(db);
		}

		[Test]
		public void LoadSinglesWithPatient([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.LoadSinglesWithPatient(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/195")]
		public void LoadSingleWithOptions([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.LoadSingleWithOptions(db);
		}

		[Test(Description = "Explicit MappingSchema option-type registration still works alongside UseFSharp auto-mapping")]
		public void LoadSingleWithExplicitOptionsMapping([DataSources] string context)
		{
			var ms = FSharp.MappingSchema.Initialize();

			using var db = GetDataContext(context, ms);
			FSharp.WhereTest.LoadSingleWithOptions(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4646")]
		public void Option_RoundtripWithDefaultMapping([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionRoundtrip.TestOptionRoundtrip(db);
		}

		[Test(Description = "linq2db round-trips the CLI scaffolder's generated F# record shape (#1553)")]
		public void GeneratedShape_EntityRoundtrip([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.GeneratedModel.TestGeneratedEntityRoundtrip(db);
		}

		[ActiveIssue(6443, ErrorMessage = "Microsoft.FSharp.Core.FSharpOption`1",
			Details = "an option argument with no column descriptor is bound as the FSharpOption object: Microsoft.Data.Sqlite rejects it (no mapping to a provider type), System.Data.SQLite passes a non-number to abs and the 0.0 result cannot be read back as an option.")]
		// SQLite: the built-in abs and json_each functions stand in for database functions
		[Test(Description = "option arguments of hand-written F# scalar and table function wrappers reach the database as values")]
		public void HandWrittenOptionFunctionArguments([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.GeneratedModel.TestFunctionOptionArguments(db);
		}

		// SQLite: the built-in abs and length functions stand in for database functions
		[Test(Description = "an F# option column passed through .Value to a Nullable<T> / string | null function parameter translates to the column")]
		public void OptionColumnValueAsFunctionArgument([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			FSharp.GeneratedModel.TestOptionColumnValueAsFunctionArgument(db);
		}

		[ActiveIssue(6452, ErrorMessage = "OptionModule.ToNullable",
			Details = "Option.toNullable over an option column has no translation in LinqToDB.FSharp.")]
		// SQLite: the built-in abs function stands in for a database function
		[Test(Description = "Option.toNullable over an F# option column passed to a function parameter translates to the column")]
		public void OptionToNullableAsFunctionArgument([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			FSharp.GeneratedModel.TestOptionToNullableAsFunctionArgument(db);
		}

		[ActiveIssue(6452, ErrorMessage = "OptionModule.ToObj",
			Details = "Option.toObj over an option column has no translation in LinqToDB.FSharp.")]
		// SQLite: the built-in length function stands in for a database function
		[Test(Description = "Option.toObj over an F# option column passed to a function parameter translates to the column")]
		public void OptionToObjAsFunctionArgument([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			FSharp.GeneratedModel.TestOptionToObjAsFunctionArgument(db);
		}

		// SQLite: the linked model is the golden scaffolded from the SQLite TestData schema
		[Test(Description = "queries, associations and Find methods of the scaffolder's generated F# model (#1553)")]
		public void GeneratedCode_Queries([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.GeneratedCode.TestGeneratedQueries(db);
		}

		// SQLite: the linked model is the fluent golden scaffolded from the SQLite TestData schema
		[Test(Description = "the scaffolder's generated F# fluent mapping (static initializer) is applied (#1553)")]
		public void GeneratedCode_FluentMapping([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.GeneratedCode.TestGeneratedFluentMapping(db);
		}

		// SQL Server: calls the ExecuteProcIntParameters procedure through the SQL Server golden's wrapper
		[Test(Description = "a generated F# stored-procedure wrapper accepts Some/None arguments and reads the output back (#1553)")]
		public void GeneratedCode_ProcedureOptionParameters([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.GeneratedCode.TestGeneratedProcedureOptionParameters(db);
		}

		// SQL Server: calls the GetParentByID and ScalarFunction functions through the SQL Server golden's wrappers
		[Test(Description = "generated F# scalar and table function wrappers pass their arguments to the database as values (#1553)")]
		public void GeneratedCode_FunctionArguments([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.GeneratedCode.TestGeneratedFunctionArguments(db);
		}

		[ActiveIssue(6445, ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException", ErrorMessage = "Cannot convert value{0}to type 'Microsoft.FSharp.Core.FSharpOption`1[[System.Data.SqlTypes.SqlInt32",
			Details = "A SqlInt32 option column is not recognised as a scalar option, so materialization fails; measured on SQL Server 2022 and on CI: SQL Server 2017-2025, Contained.")]
		[ActiveIssue(6445, Configuration = TestProvName.AllSqlServerCaseSensitiveCatalog, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "Invalid attempt to read from column ordinal",
			Details = "A SqlInt32 option column is not recognised as a scalar option; on the case-sensitive catalog it surfaces as an InvalidOperationException from SequentialAccess; measured on CI: SqlServer.CS, SqlServer.CS.MS.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6445")]
		// SQL Server: SqlInt32 is a SQL Server provider type, and an F# option over it is not auto-mapped; no control
		public void SelectEntityWithSqlInt32Option([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.GeneratedCode.TestSelectEntityWithSqlInt32Option(db);
		}

		// SQL Server: calls the same functions through the fluent-mapped SQL Server golden
		[Test(Description = "generated F# function wrappers of a fluent-mapped model pass their arguments to the database as values (#1553)")]
		public void GeneratedCode_FluentFunctionArguments([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.GeneratedCode.TestGeneratedFluentFunctionArguments(db);
		}

		[Test(Description = "Auto 'T option mapping must not override an explicit fluent DataType on an option column (#195 follow-up)")]
		public void OptionMapping_ExplicitDataTypePreserved([DataSources] string context)
		{
			var ms = FSharp.OptionMappingPrecedence.BuildExplicitSchema();

			using var db = GetDataContext(context, ms);
			FSharp.OptionMappingPrecedence.VerifyExplicitDataTypePreserved(db);
		}

		[Test(Description = "Auto 'T option mapping must not shadow an explicit [<Column>] (name, DataType, Length) on an option column")]
		public void OptionMapping_ExplicitColumnPreserved([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionMappingPrecedence.VerifyExplicitColumnPreserved(db);
		}

		// SQLite: the test reads the entity descriptor only, so one provider suffices
		[Test(Description = "an option member without [<Column>] is still a column when the table requires column attributes")]
		public void OptionMapping_UnattributedOptionIsColumn([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionMappingPrecedence.VerifyUnattributedOptionIsColumn(db);
		}

		// SQLite: the test reads the entity descriptor only, so one provider suffices
		[Test(Description = "user [<NotNull>] / [<Nullable(false)>] / [<Column>] attributes on an option member override the option reader's defaults")]
		public void OptionMapping_NullabilityAttributesHonoured([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionMappingPrecedence.VerifyNullabilityAttributesOnOptions(db);
		}

		[Test(Description = "Nullable<_> element option must not produce Nullable<Nullable<_>> (#195)")]
		public void Option_NullableElementRoundtrip([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionTypes.TestNullableElementOptionRoundtrip(db);
		}

		[Test(Description = "F# struct value-options ('T voption) are auto-mapped like reference options (#195)")]
		public void Option_ValueOptionRoundtrip([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionTypes.TestValueOptionRoundtrip(db);
		}

		[Test(Description = "Auto 'decimal option' mapping resolves provider-faithful precision/scale - no scale truncation (#195)")]
		public void Option_DecimalRoundtrip([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionTypes.TestDecimalOptionRoundtrip(db);
		}

		[Test(Description = "An option over a complex/entity element is not auto-scalarized; only scalar-element options are (#195)")]
		public void Option_ComplexElementNotScalarized([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionTypes.VerifyComplexElementOptionNotScalarized(db);
		}

		[ActiveIssue(ErrorMessage = "MyId option column was not mapped - auto-option-mapping did not recognise the user-registered scalar type",
			Details = "no-issue: F# option auto-mapping gate (IsScalarOption) consults MappingSchema.Default, so an option over a type that is scalar only in the user/provider schema is not auto-mapped. #195, which the Description cites, is the closed umbrella issue for F# option support and does not cover this gap.")]
		[Test(Description = "An option over a type that is scalar only in the user/provider schema (not MappingSchema.Default) must still auto-map (#195)")]
		public void Option_CustomScalarElementMapped([DataSources] string context)
		{
			var ms = FSharp.OptionTypes.BuildCustomScalarSchema();

			using var db = GetDataContext(context, ms);
			FSharp.OptionTypes.VerifyCustomScalarOptionMapped(db);
		}

		[Test]
		public void LoadSingleCLIMutable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.LoadSingleCLIMutable(db);
		}

		[Test]
		public void LoadSingleComplexPerson([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.LoadSingleComplexPerson(db);
		}

		[Test]
		public void LoadSingleDeeplyComplexPerson([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.LoadSingleDeeplyComplexPerson(db);
		}

		[Test]
		public void LoadColumnOfDeeplyComplexPerson([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.WhereTest.LoadColumnOfDeeplyComplexPerson(db);
		}

		[Test]
		public void SelectField([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.SelectTest.SelectField(db);
		}

		[Test]
		public void SelectFieldDeeplyComplexPerson([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.SelectTest.SelectFieldDeeplyComplexPerson(db);
		}

		[Test]
		public void Insert1([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			FSharp.InsertTest.Insert1(db);
		}

		[Test]
		public void Insert2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.InsertTest.Insert2(db, context.IsAnyOf(TestProvName.AllClickHouse) ? 100 : 0);
		}

		[Test]
		public void SelectLeftJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.SelectTest.SelectLeftJoin(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2678")]
		public void SelectClassWithMappedProperties([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			FSharp.MappedPropertiesTest.InsertAndSelectObject(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2678")]
		public void SelectRecordWithMappedProperties([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			FSharp.MappedPropertiesTest.InsertAndSelectRecord(db);
		}

		[ActiveIssue(6846, ErrorTypeName = "System.InvalidCastException", ErrorMessage = "to type 'System.Linq.Expressions.LambdaExpression'",
			Details = "Selecting an entity whose calculated column holds a nested lambda fails with an InvalidCastException. Measured on every provider family the test runs on, direct and remote.")]
		// YDB and ClickHouse: both refuse a correlated count in the projection, as CountTests.SubQuery4 declares.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6846")]
		public void NestedLambdaInCalculatedColumnOfEntity([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			FSharp.MappedPropertiesTest
				.CalculatedColumnWithNestedLambda(db)
				.ShouldBe(["1:2", "2:0"]);
		}

		[ActiveIssue(6846, ErrorTypeName = "System.InvalidCastException", ErrorMessage = "to type 'System.Linq.Expressions.LambdaExpression'",
			Details = "An association query that calls an expression method holding a nested lambda fails with an InvalidCastException. Measured on every provider family the test runs on, direct and remote.")]
		// YDB and ClickHouse: both refuse a correlated count in the projection, as CountTests.Count3 declares.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6846")]
		public void NestedLambdaInExpressionMethodOfAssociationQuery([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var expected = Parent
				.Select(p => Tuple.Create(p.ParentID, Child.Count(c => c.ParentID == p.ParentID)));

			AreEqual(
				expected,
				FSharp.MappedPropertiesTest.AssociationQueryUsingExpressionMethod(db));
		}

		[ActiveIssue(6846, ErrorTypeName = "System.InvalidCastException", ErrorMessage = "to type 'System.Linq.Expressions.LambdaExpression'",
			Details = "An association query over a captured query that holds a nested lambda fails with an InvalidCastException. Measured on every provider family the test runs on, direct and remote.")]
		// YDB and ClickHouse: both refuse a correlated count in the projection, as CountTests.Count3 declares.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6846")]
		public void NestedLambdaInCapturedQueryOfAssociationQuery([DataSources(TestProvName.AllYdb, TestProvName.AllClickHouse)] string context)
		{
			var captured = new FSharp.MappedPropertiesTest.CapturedChildren();

			using var db = GetDataContext(context, FSharp.MappedPropertiesTest.CapturedQueryAssociationSchema(captured));

			captured.Capture(db);

			var expected = Parent
				.Select(p => Tuple.Create(
					p.ParentID,
					Child.Count(c => c.ParentID == p.ParentID && Child.Any(x => x.ParentID == c.ParentID && x.ChildID > 20))));

			AreEqual(
				expected,
				FSharp.MappedPropertiesTest.AssociationQueryUsingCapturedQuery(db));
		}

		[ActiveIssue(6846, ErrorTypeName = "System.InvalidCastException", ErrorMessage = "to type 'System.Linq.Expressions.LambdaExpression'",
			Details = "A query filter that calls an expression method holding a nested lambda fails with an InvalidCastException. Measured on every provider family the test runs on, direct and remote.")]
		// YDB: refuses a correlated EXISTS, as AllAnyTests.Any12 declares.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6846")]
		public void NestedLambdaInExpressionMethodOfQueryFilter([DataSources(TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context, FSharp.MappedPropertiesTest.ExpressionMethodQueryFilterSchema());

			var expected = Parent
				.Where(p => Child.Any(c => c.ParentID == p.ParentID))
				.Select(p => p.ParentID);

			AreEqual(
				expected,
				FSharp.MappedPropertiesTest.LoadFilteredParentIds(db));
		}

		[ActiveIssue(6846, ErrorTypeName = "System.InvalidCastException", ErrorMessage = "to type 'System.Linq.Expressions.LambdaExpression'",
			Details = "A query filter over a captured query that holds a nested lambda fails with an InvalidCastException. Measured on every provider family the test runs on, direct and remote.")]
		// YDB: refuses a correlated EXISTS, as AllAnyTests.Any12 declares.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6846")]
		public void NestedLambdaInCapturedQueryOfQueryFilter([DataSources(TestProvName.AllYdb)] string context)
		{
			var captured = new FSharp.MappedPropertiesTest.CapturedChildren();

			using var db = GetDataContext(context, FSharp.MappedPropertiesTest.CapturedQueryFilterSchema(captured));

			captured.Capture(db);

			var expected = Parent
				.Where(p => Child.Any(c => c.ParentID == p.ParentID && c.ChildID > 20))
				.Select(p => p.ParentID);

			AreEqual(
				expected,
				FSharp.MappedPropertiesTest.LoadFilteredParentIds(db));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3357")]
		public void ConcatTupleProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.ConcatTest.ConcatTupleProjection(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3357")]
		public void ConcatRecordProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.ConcatTest.ConcatRecordProjection(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3357")]
		public void ConcatAnonymousRecordProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.ConcatTest.ConcatAnonymousRecordProjection(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3699")]
		public void GroupJoinSelectManyOverJoinedAnonymousTypes([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.SelectTest.GroupJoinSelectManyOverJoinedAnonymousTypes(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3743")]
		public void LeftJoinAfterJoinTupleResult([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.JoinTest.LeftJoinAfterJoinTupleResult(db, 1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3743")]
		public void LeftJoinAfterJoinAnonymousResult([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.JoinTest.LeftJoinAfterJoinAnonymousResult(db, 1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4132")]
		public void InsertRecordFromSetterLambda([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.RecordSetterTest.InsertRecordFromSetterLambda(db);
		}

		// Declared on the values: NUnit renders the assertion's own text as an empty "Assert.That(, )".
		[ActiveIssue(6845, ErrorMessage = "Expected: \"i1\"{0}But was:  \"i2\"",
			Details = "Column A is stored with the value meant for column B. Measured on every provider family, direct and remote. The later assertions on B and C were not reached.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6845")]
		public void InsertSetterWithFieldsDifferingOnlyInCase([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.RecordSetterTest.InsertSetterWithFieldsDifferingOnlyInCase(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4132")]
		public void UpdateRecordCopyWithPredicate([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			FSharp.RecordSetterTest.UpdateRecordCopyWithPredicate(db);
		}

		[ActiveIssue(6838, ErrorTypeName = "System.NotSupportedException", ErrorMessage = "Specified method is not supported.",
			Details = "A setter that copies a record held in a member of its parameter fails with a NotSupportedException. Measured on every provider family the test runs on, direct and remote.")]
		// ClickHouse, SqlCe and YDB: UpdateFromTests.UpdateFromJoinWithMaxSubquery, the same Update(target, setter) over a
		// joined query, excludes the first two and declares a correlated subquery refusal for YDB.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6838")]
		public void UpdateCopiesRecordHeldInMemberOfParameter([DataSources(TestProvName.AllClickHouse, ProviderName.SqlCe, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			FSharp.RecordSetterTest
				.UpdateCopiesRecordHeldInMember(db)
				.ShouldBe(["1:10:ten", "2:20:twenty", "3:99:third"]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5598")]
		public void UpdateRecordCopySetsOnlyChangedColumn([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.UpdateTest.UpdateSetsOnlyChangedColumn(db, true);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5598")]
		public void UpdateRecordCopySetsOnlyChangedColumnYdb([IncludeDataSources(false, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.UpdateTest.UpdateSetsOnlyChangedColumn(db, false);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5598")]
		public async Task UpdateRecordCopySetsOnlyChangedColumnAsync([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			await FSharp.UpdateTest.UpdateSetsOnlyChangedColumnAsync(db, true);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5598")]
		public async Task UpdateRecordCopySetsOnlyChangedColumnAsyncYdb([IncludeDataSources(false, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataConnection(context);
			await FSharp.UpdateTest.UpdateSetsOnlyChangedColumnAsync(db, false);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5598")]
		public void UpdateRecordCopySetsOnlyChangedColumnNoPredicate([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.UpdateTest.UpdateSetsOnlyChangedColumnNoPredicate(db, true);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5598")]
		public void UpdateRecordCopySetsOnlyChangedColumnNoPredicateYdb([IncludeDataSources(false, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.UpdateTest.UpdateSetsOnlyChangedColumnNoPredicate(db, false);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5598")]
		public void UpdateNoOpRecordCopyExcludesPrimaryKey([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.UpdateTest.UpdateNoOpExcludesPrimaryKey(db, true);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5598")]
		public void UpdateNoOpRecordCopyExcludesPrimaryKeyYdb([IncludeDataSources(false, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.UpdateTest.UpdateNoOpExcludesPrimaryKey(db, false);
		}

		[Test]
		public void UpdateWithStaticLet([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataConnection(context);
			FSharp.UpdateTest.UpdateWithStaticLet(db, true);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1813")]
		public void SelectManyWhereDefaultIfEmptyLeftJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.SelectManyWhereDefaultIfEmptyLeftJoin(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1813")]
		public void LeftOuterJoinIntoGroup([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.LeftOuterJoinIntoGroup(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1813")]
		public void LeftOuterJoinIntoGroupFlattened([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.LeftOuterJoinIntoGroupFlattened(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1813")]
		public void ChainedGroupJoinDeliveryThenReceipt([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.ChainedGroupJoinDeliveryThenReceipt(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1813")]
		public void ChainedGroupJoinReceiptThenDelivery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.ChainedGroupJoinReceiptThenDelivery(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1813")]
		public void LeftJoinExtensionThenGroupJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.LeftJoinExtensionThenGroupJoin(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1813")]
		public void ChainedLeftJoinExtensions([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.ChainedLeftJoinExtensions(db);
		}

		// YDB rejects the constant carried into the join ON clause ("each equality predicate argument must depend on exactly one JOIN input").
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/1813")]
		public void JoinPredicateCapturesInterfaceTypedLocal([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.JoinPredicateCapturesInterfaceTypedLocal(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1813")]
		public void JoinPredicateOverNullableProjectedRangeVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.JoinPredicateOverNullableProjectedRangeVariable(db);
		}

		// The nullable-string join key makes linq2db emit the null-aware equality
		// (ON a.Text = b.Name OR a.Text IS NULL AND b.Name IS NULL), which YDB rejects ("JOIN ON expression must be
		// a conjunction of equality predicates"). IsComplexJoinConditionSupported=false cannot relocate it either:
		// the predicate references both join inputs, so it has to stay in ON.
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/1813")]
		public void JoinPredicateOverStringProjectedRangeVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.JoinPredicateOverStringProjectedRangeVariable(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1813")]
		public void ThreeChainedGroupJoinsKeepUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.ThreeChainedGroupJoinsKeepUnmatchedRows(db);
		}

		// Declared on the expected row set: NUnit renders this assertion's own text as an empty "Assert.That(, )",
		// so the first line of the message carries nothing to match on.
		[ActiveIssue(5794, ErrorMessage = "Expected: \"1-1-0-2,1-4-0-2,2-0-2-3,2-0-3-3\"",
			Details = "the trailing join after chained groupJoins silently drops the unmatched rows, leaving two of the four.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5794")]
		public void ChainedGroupJoinsFollowedByInnerJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.ChainedGroupJoinsFollowedByInnerJoin(db);
		}

		[ActiveIssue(5790, ErrorTypeName = "LinqToDB.FSharp.FlattenInvariantException", ErrorMessage = "F# chained group join could not be flattened",
			Details = "the chained groupJoin's correlated inner sequence defeats the flattener - #5790's subject.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5790")]
		public void ChainedGroupJoinWithCorrelatedInnerSequence([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.ChainedGroupJoinWithCorrelatedInnerSequence(db);
		}

		// The refusal is a client-side translation decision, so one provider covers it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5790")]
		public void ChainedGroupJoinWithCorrelatedInnerSequenceIsRefused([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			FSharp.LeftJoinTests.ChainedGroupJoinWithCorrelatedInnerSequenceIsRefused(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5428")]
		public void ExpressionFunctionInCteTranslationTest1([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			FSharp.ExpressionFunctionInCteTest.TestSimple(GetConnectionString(context));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5428")]
		public void ExpressionFunctionInCteTranslationTest2([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			FSharp.ExpressionFunctionInCteTest.TestWindow(GetConnectionString(context));
		}

		[Test(Description = "F# option member access over a parameter (not a column) is refused rather than translated against the parameter's own nullness")]
		public void OptionQuery_ParameterOperandIsRefused([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			var act = () => { FSharp.OptionQueryTests.ParameterOperandIsRefused(db); };
			act.ShouldThrow<LinqToDBException>();
		}

		[Test(Description = "F# option .IsSome in a query predicate translates to IS NOT NULL")]
		public void OptionQuery_IsSome([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.IsSome(db).ShouldBe(2);
		}

		[Test(Description = "F# option .IsNone in a query predicate translates to IS NULL")]
		public void OptionQuery_IsNone([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.IsNone(db).ShouldBe(1);
		}

		[Test(Description = "F# option .Value in a query predicate translates to the underlying value")]
		public void OptionQuery_Value([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.Value(db).ShouldBe(1);
		}

		[Test(Description = "F# option .Value compared to a plain column is not refused as divergent storage")]
		public void OptionQuery_ValueComparedToColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);

			FSharp.OptionQueryTests
				.ValueComparedToColumn(db)
				.ShouldBe([4]);
		}

		[ActiveIssue(6837, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "could not be converted to SQL.{0}CustomerId->Equal->Some(",
			Details = "An option column compared with Some of another column in a join key is not translated. Measured on every provider family, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6837")]
		public void OptionColumnEqualsSomeOfColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);

			FSharp.OptionQueryTests
				.SomeColumnInJoinKey(db)
				.ShouldBe(["1-10", "3-20"]);
		}

		[ActiveIssue(6837, ErrorTypeName = "LinqToDB.LinqToDBException", ErrorMessage = "The LINQ expression 'FSharpOption<int>.Some({0})' could not be converted to SQL.",
			Details = "An option column compared with Some of another column in a where predicate is not translated. Measured on every provider family, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6837")]
		public void OptionColumnEqualsSomeOfColumnInWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);

			FSharp.OptionQueryTests
				.SomeColumnInWhere(db)
				.ShouldBe(["1-10", "3-20"]);
		}

		[Test(Description = "F# option .Value in a projection translates to the underlying column")]
		public void OptionQuery_ValueProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.ValueProjection(db).ShouldBe(new[] { "a", "b" });
		}

		[Test(Description = "F# Option.isSome module function translates to IS NOT NULL")]
		public void OptionQuery_ModuleIsSome([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.ModuleIsSome(db).ShouldBe(2);
		}

		[Test(Description = "F# Option.isNone module function translates to IS NULL")]
		public void OptionQuery_ModuleIsNone([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.ModuleIsNone(db).ShouldBe(1);
		}

		[Test(Description = "F# Option.get module function translates to the underlying value")]
		public void OptionQuery_ModuleGet([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.ModuleGet(db).ShouldBe(1);
		}

		[Test(Description = "F# ValueOption.isSome module function translates to IS NOT NULL")]
		public void OptionQuery_VOptionModuleIsSome([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.VOptionModuleIsSome(db).ShouldBe(1);
		}

		[Test(Description = "F# ValueOption.isNone module function translates to IS NULL")]
		public void OptionQuery_VOptionModuleIsNone([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.VOptionModuleIsNone(db).ShouldBe(1);
		}

		[Test(Description = "F# ValueOption.get module function translates to the underlying value")]
		public void OptionQuery_VOptionModuleGet([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.VOptionModuleGet(db).ShouldBe(1);
		}

		[Test(Description = "F# option .IsSome in a projection materializes as a boolean value")]
		public void OptionQuery_IsSomeProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var (values, sql) = FSharp.OptionQueryTests.IsSomeProjection(db);

			values.ShouldBe(new[] { true, false, true });

			// The values alone cannot fail: a declined translation selects the bare column and evaluates
			// .IsSome client-side, returning the same array. Only the null test in the SELECT list shows
			// the projection was translated.
			if (sql is not null)
				sql.ShouldContain("IS NOT NULL");
		}

		[Test(Description = "F# option .Value over a row whose column is NULL materializes the element's default, as Nullable<T>.Value does - it does not raise the way Option.get does")]
		public void OptionQuery_ValueOverNoneRow([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.ValueOverNoneRow(db).ShouldBe(new[] { 5, 0, 7 });
		}

		[Test(Description = "F# int option .Value translates through the Nullable<int> provider type")]
		public void OptionQuery_IntValue([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.IntValue(db).ShouldBe(new[] { 5, 7 });
		}

		[Test(Description = "F# voption .IsSome in a query predicate translates to IS NOT NULL")]
		public void OptionQuery_VOptionIsSome([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.VOptionIsSome(db).ShouldBe(1);
		}

		[Test(Description = "F# voption .IsNone in a query predicate translates to IS NULL")]
		public void OptionQuery_VOptionIsNone([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.VOptionIsNone(db).ShouldBe(1);
		}

		[Test(Description = "F# voption .IsValueSome (generated case-tester spelling) translates to IS NOT NULL")]
		public void OptionQuery_VOptionIsValueSome([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.VOptionIsValueSome(db).ShouldBe(1);
		}

		[Test(Description = "F# voption .IsValueNone (generated case-tester spelling) translates to IS NULL")]
		public void OptionQuery_VOptionIsValueNone([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.VOptionIsValueNone(db).ShouldBe(1);
		}

		[Test(Description = "F# voption .Value in a query predicate translates to the underlying value")]
		public void OptionQuery_VOptionValue([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.OptionQueryTests.VOptionValue(db).ShouldBe(1);
		}

		[Test(Description = "F# struct single-case DU cannot hold null, so a NULL read materializes the union wrapping the default (declared behaviour - use 'option' for a nullable column)")]
		public void DuQuery_StructNullRead([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.StructNullRead(db).ShouldBe(new[] { 10, 0 });
		}

		[Test(Description = "F# struct single-case DU wrapped in option round-trips, including None")]
		public void DuQuery_StructOptionRoundTrip([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.StructOptionRoundTrip(db).ShouldBe(new[] { 10, -1 });
		}

		[Test(Description = "F# auto-mapping claims single-case scalar unions (and options over them) and leaves multi-case DUs, lists and non-scalar wrappers alone")]
		public void DuQuery_MappingBoundary([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.MappingBoundary(db).ShouldBe("Id,Key:conv,OptKey:conv");
		}

		[Test(Description = "F# 'UserId option' column maps to the union's wrapped scalar and round-trips, including None")]
		public void DuQuery_OptionRoundTrip([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.OptionRoundTrip(db).ShouldBe(new[] { 10, -1 });
		}

		[Test(Description = "F# option .IsSome over a single-case-union column translates to IS NOT NULL")]
		public void DuQuery_OptionIsSome([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.OptionIsSome(db).ShouldBe(1);
		}

		[Test(Description = "F# option .IsNone over a single-case-union column translates to IS NULL")]
		public void DuQuery_OptionIsNone([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.OptionIsNone(db).ShouldBe(1);
		}

		// The option converter's source type is FSharpOption<UserId> while the constant beside the column is
		// a bare UserId, and ColumnDescriptor.ApplyConversions only bridges that gap for Nullable<>.
		[ActiveIssue(5886, Details = "no-declaration: the bare UserId reaches the driver unconverted and every provider rejects it in its own words - 'not supported for parameters having DataTypeName integer' on Npgsql, 'Failed to convert parameter value from a UserId to a Int32' on SqlClient, an IConvertible cast on System.Data.SQLite and SqlCe, and so on for eight measured providers.")]
		[ActiveIssue(5886, Configuration = TestProvName.AllClickHouse, SkipForLinqService = true, ErrorTypeName = "LinqToDB.LinqToDBException",
			ErrorMessage = "Parameters not supported for ClickHouse provider",
			Details = "ClickHouse never gets as far as the conversion - it refuses parameters outright - so it is a different failure from the one this issue is about.")]
		[ActiveIssue(5886, SkipForNonLinqService = true, ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException",
			ErrorMessage = "Cannot convert value 'UserId 10: System.String' to type",
			Details = "Remote breaks earlier and identically on all eight, serializing the union for the wire before any provider sees it.")]
		[Test(Description = "F# option .Value over a single-case-union column compares on the union's wrapped scalar")]
		public void DuQuery_OptionValueEquals([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.OptionValueEquals(db).ShouldBe(1);
		}

		[Test(Description = "F# equality against 'Some (UserId 10)' over a single-case-union column")]
		public void DuQuery_OptionEqualsSome([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.OptionEqualsSome(db).ShouldBe(1);
		}

		[Test(Description = "F# option .Value over a single-case-union column projects the reconstructed union")]
		public void DuQuery_OptionValueProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.OptionValueProjection(db).ShouldBe(new[] { 10 });
		}

		[Test(Description = "F# option-of-union .Value compared to a union column is not refused as divergent storage")]
		public void DuQuery_OptionValueComparedToUnionColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);

			FSharp.DuQueryTests
				.OptionValueComparedToUnionColumn(db)
				.ShouldBe([1]);
		}

		[Test(Description = "F# single-case DU column round-trips and equality translates to SQL")]
		public void DuQuery_EqualsLiteral([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.EqualsLiteral(db).ShouldBe(1);
		}

		[Test(Description = "F# single-case union with a private representation (the smart-constructor idiom) round-trips, so the converter's lambdas can reach the non-public case constructor and field")]
		public void DuQuery_PrivateRepresentationRoundTrip([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.PrivateRepresentationRoundTrip(db).ShouldBe(new[] { 7 });
		}

		[Test(Description = "F# single-case DU column reads back as the reconstructed union (from-provider converter)")]
		public void DuQuery_ReadBack([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.ReadBack(db).ShouldBe(new[] { 10, 20 });
		}

		[Test(Description = "F# single-case DU column read as NULL (LEFT JOIN unmatched row) must materialize as null, not a fabricated default")]
		public void DuQuery_NullReadKey([DataSources] string context)
		{
			using var db = GetDataContext(context);
			FSharp.DuQueryTests.NullReadKey(db).ShouldBe(1);
		}

		[Test(Description = "UseFSharp must yield a stable ConfigurationID - the harness applies it to every context, so an unstable id defeats the query cache for all providers (#5704)")]
		public void UseFSharp_StableConfigurationID()
		{
			// Member translators are keyed by instance identity in DataContextOptions' ConfigurationID
			// (the query-cache key). UseFSharp must reuse one translator instance; a fresh instance per
			// call gives every context a distinct id, so the query cache never hits.
			var a = new DataOptions().UseFSharp();
			var b = new DataOptions().UseFSharp();

			a.ShouldBe(b);
		}

		// The harness applies UseFSharp to every context: its query interceptor declares a cache key, so the queries it
		// translates are shared as they are without it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6303")]
		public void UseFSharp_QueryInterceptorHasCacheKey()
		{
			FSharpQueryExpressionInterceptor.Instance
				.ShouldBeAssignableTo<IInterceptorCacheKey>();
		}
	}
}
