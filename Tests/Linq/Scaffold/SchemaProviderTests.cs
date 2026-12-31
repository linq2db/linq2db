using System.Linq;

using LinqToDB.CodeModel;
using LinqToDB.Data;
using LinqToDB.Naming;
using LinqToDB.Scaffold;
using LinqToDB.Schema;

using NUnit.Framework;

using Shouldly;

namespace Tests.Scaffold
{
	[TestFixture]
	public class SchemaProviderTests : TestBase
	{
		[ActiveIssue(4444, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "IsResultDynamic set for function public.dblink",
			Details = "Issue number taken from the test's own Description, which the bare attribute did not carry. The schema provider refuses dblink's record-returning overloads instead of describing them - #4444's subject.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4444")]
		public void LoadDblinkFunctionsSchema([IncludeDataSources(TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataConnection(context);

			db.Execute("CREATE EXTENSION dblink");

			try
			{
				var options = ScaffoldOptions.Default().Schema;
				options.LoadProceduresSchema = true;
				options.LoadedObjects = SchemaObjects.StoredProcedure | SchemaObjects.ScalarFunction | SchemaObjects.AggregateFunction | SchemaObjects.TableFunction;

				ISchemaProvider provider = new LegacySchemaProvider(db, options, LanguageProviders.CSharp);

				provider.GetProcedures(true, false).ToArray();
				provider.GetTableFunctions().ToArray();
				provider.GetScalarFunctions().ToArray();
				provider.GetAggregateFunctions().ToArray();
			}
			finally
			{
				db.Execute("DROP EXTENSION IF EXISTS dblink");
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1897")]
		public void SqlServerProcedureReturnValue([IncludeDataSources(false, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataConnection(context);

			var options = ScaffoldOptions.Default();
			options.Schema.LoadedObjects              = SchemaObjects.StoredProcedure;
			options.Schema.LoadStoredProcedure        = name => name.Name == "Issue1897";
			options.Schema.EnableSqlServerReturnValue = true;

			var provider  = new LegacySchemaProvider(db, options.Schema, LanguageProviders.CSharp);
			var procedure = ((ISchemaProvider)provider).GetProcedures(false, false).ShouldHaveSingleItem();

			procedure.Parameters.ShouldBeEmpty();
			procedure.Result.ShouldBeOfType<ScalarResult>().Name.ShouldBe("@return");

			var scaffolder = new Scaffolder(LanguageProviders.CSharp, HumanizerNameConverter.Instance, options, null);
			var model      = scaffolder.LoadDataModel(provider, provider).DataContext.StoredProcedures.ShouldHaveSingleItem();

			model.Parameters.ShouldBeEmpty();
			model.Return.ShouldNotBeNull().Direction.ShouldBe(System.Data.ParameterDirection.ReturnValue);
		}

		[ActiveIssue(4606, Configuration = TestProvName.AllSqlServer, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "database part of the table name",
			Details = "include-db-name alone emits no database: the schema provider drops it unless schema.database-in-name is also set; measured on SQL Server 2022 and on CI (all SQL Server versions)")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4606")]
		// SQL Server: the reporter's provider; the test reads DB_NAME() and expects include-db-name to put it in the table mapping; direct only
		public void IncludeDatabaseNameAddsDatabaseToTableMapping([IncludeDataSources(false, TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataConnection(context);

			var database = db.Execute<string>("SELECT DB_NAME()");

			// the reporter's option set: include-db-name and include-default-schema-name, schema.database-in-name left at its default
			var options = ScaffoldOptions.Default();
			options.Schema.LoadedObjects            = SchemaObjects.Table;
			options.Schema.LoadTableOrView          = (name, _) => name.Name == "Person";
			options.DataModel.IncludeDatabaseName   = true;
			options.DataModel.GenerateDefaultSchema = true;

			var provider   = new LegacySchemaProvider(db, options.Schema, LanguageProviders.CSharp);
			var scaffolder = new Scaffolder(LanguageProviders.CSharp, HumanizerNameConverter.Instance, options, null);
			var entity     = scaffolder
				.LoadDataModel(provider, provider)
				.DataContext.Entities
				.ShouldHaveSingleItem();

			var name = entity.Metadata.Name.ShouldNotBeNull();

			name.Name    .ShouldBe("Person");
			name.Database.ShouldBe(database, "database part of the table name");
		}
	}
}
