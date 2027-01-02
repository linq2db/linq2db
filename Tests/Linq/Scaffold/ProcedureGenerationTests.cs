using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.CodeModel;
using LinqToDB.DataModel;
using LinqToDB.DataProvider.Oracle;
using LinqToDB.Metadata;
using LinqToDB.Naming;
using LinqToDB.Scaffold;
using LinqToDB.Schema;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.Scaffold
{
	[TestFixture]
	public sealed class ProcedureGenerationTests : TestBase
	{
		// Oracle has no escape for a double quote in a name, so no call can be generated for the first procedure.
		[Test(Description = "https://github.com/linq2db/linq2db/pull/6518")]
		public void SkipsProcedureWithRefusedName()
		{
			var source = GenerateSource("REFUSED\"NAME", "OTHER_NAME");

			source.ShouldContain("OTHER_NAME");
			source.ShouldNotContain("REFUSED");
		}

		static string GenerateSource(params string[] procedures)
		{
			var options = ScaffoldOptions.Default();
			options.Schema.LoadedObjects |= SchemaObjects.StoredProcedure;

			var scaffolder = new Scaffolder(LanguageProviders.CSharp, HumanizerNameConverter.Instance, options, null);
			var dataModel  = scaffolder.LoadDataModel(new TestSchemaProvider(procedures), new TestTypeMappingProvider());

			var provider   = OracleTools.GetDataProvider(OracleVersion.v12, OracleProvider.Managed);
			var sqlBuilder = provider.CreateSqlBuilder(provider.MappingSchema, new DataOptions());

			var files = scaffolder.GenerateCodeModel(
				sqlBuilder,
				dataModel,
				MetadataBuilders.GetMetadataBuilder(scaffolder.Language, options.DataModel.Metadata),
				new ProviderSpecificStructsEqualityFixer(scaffolder.Language));

			var code = scaffolder
				.GenerateSourceCode(dataModel, files)
				.Select(f => f.Code);

			return string.Join("\n", code);
		}

		sealed class TestSchemaProvider(IReadOnlyCollection<string> procedures) : ISchemaProvider
		{
			IEnumerable<StoredProcedure> ISchemaProvider.GetProcedures(bool withSchema, bool safeSchemaOnly)
			{
				return procedures.Select(name => new StoredProcedure(new SqlObjectName(name), null, [], null, null, new VoidResult()));
			}

			IEnumerable<Table>             ISchemaProvider.GetTables()             => [];
			IEnumerable<View>              ISchemaProvider.GetViews()              => [];
			IEnumerable<ForeignKey>        ISchemaProvider.GetForeignKeys()        => [];
			IEnumerable<TableFunction>     ISchemaProvider.GetTableFunctions()     => [];
			IEnumerable<ScalarFunction>    ISchemaProvider.GetScalarFunctions()    => [];
			IEnumerable<AggregateFunction> ISchemaProvider.GetAggregateFunctions() => [];
			ISet<string>                   ISchemaProvider.GetDefaultSchemas()     => new HashSet<string>();
			string?                        ISchemaProvider.DatabaseName            => null;
			string?                        ISchemaProvider.ServerVersion           => null;
			string?                        ISchemaProvider.DataSource              => null;
			DatabaseOptions                ISchemaProvider.DatabaseOptions         => DatabaseOptions.Default;
		}

		sealed class TestTypeMappingProvider : ITypeMappingProvider
		{
			LinqToDB.Schema.TypeMapping? ITypeMappingProvider.GetTypeMapping(DatabaseType databaseType) => null;
		}
	}
}
