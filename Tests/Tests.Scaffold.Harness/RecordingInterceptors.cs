using System.Collections.Generic;
using System.Linq;

using LinqToDB.CodeModel;
using LinqToDB.DataModel;
using LinqToDB.Scaffold;
using LinqToDB.Schema;

namespace Tests.Scaffold.Harness
{
	/// <summary>
	/// Delegates to test interceptors and records tables, views and foreign keys the scaffolder received from them, so smoke
	/// creates the database the model was generated from.
	/// </summary>
	sealed class RecordingInterceptors(ScaffoldInterceptors? inner) : ScaffoldInterceptors
	{
		public List<Table>      Tables      { get; } = [];
		public List<View>       Views       { get; } = [];
		public List<ForeignKey> ForeignKeys { get; } = [];

		public override IEnumerable<Table> GetTables(IEnumerable<Table> tables)
		{
			var result = (inner?.GetTables(tables) ?? tables).ToList();
			Tables.AddRange(result);
			return result;
		}

		public override IEnumerable<View> GetViews(IEnumerable<View> views)
		{
			var result = (inner?.GetViews(views) ?? views).ToList();
			Views.AddRange(result);
			return result;
		}

		public override IEnumerable<ForeignKey> GetForeignKeys(IEnumerable<ForeignKey> keys)
		{
			var result = (inner?.GetForeignKeys(keys) ?? keys).ToList();
			ForeignKeys.AddRange(result);
			return result;
		}

		public override IEnumerable<StoredProcedure>   GetProcedures        (IEnumerable<StoredProcedure>   procedures) => inner?.GetProcedures        (procedures) ?? procedures;
		public override IEnumerable<TableFunction>     GetTableFunctions    (IEnumerable<TableFunction>     functions ) => inner?.GetTableFunctions    (functions ) ?? functions;
		public override IEnumerable<ScalarFunction>    GetScalarFunctions   (IEnumerable<ScalarFunction>    functions ) => inner?.GetScalarFunctions   (functions ) ?? functions;
		public override IEnumerable<AggregateFunction> GetAggregateFunctions(IEnumerable<AggregateFunction> functions ) => inner?.GetAggregateFunctions(functions ) ?? functions;

		public override TypeMapping? GetTypeMapping(DatabaseType databaseType, ITypeParser typeParser, TypeMapping? defaultMapping)
			=> inner != null ? inner.GetTypeMapping(databaseType, typeParser, defaultMapping) : defaultMapping;

		public override void PreprocessEntity           (ITypeParser typeParser, EntityModel            entityModel     ) => inner?.PreprocessEntity           (typeParser, entityModel     );
		public override void PreprocessStoredProcedure  (ITypeParser typeParser, StoredProcedureModel   procedureModel  ) => inner?.PreprocessStoredProcedure  (typeParser, procedureModel  );
		public override void PreprocessTableFunction    (ITypeParser typeParser, TableFunctionModel     functionModel   ) => inner?.PreprocessTableFunction    (typeParser, functionModel   );
		public override void PreprocessScalarFunction   (ITypeParser typeParser, ScalarFunctionModel    functionModel   ) => inner?.PreprocessScalarFunction   (typeParser, functionModel   );
		public override void PreprocessAggregateFunction(ITypeParser typeParser, AggregateFunctionModel functionModel   ) => inner?.PreprocessAggregateFunction(typeParser, functionModel   );
		public override void PreprocessAssociation      (ITypeParser typeParser, AssociationModel       associationModel) => inner?.PreprocessAssociation      (typeParser, associationModel);

		public override void AfterSourceCodeGenerated(FinalDataModel model) => inner?.AfterSourceCodeGenerated(model);

		public TestSchema ToSchema(TestSchema source)
		{
			var schema = new TestSchema(source.DatabaseOptions, [.. source.DefaultSchemas]);

			schema.Tables.AddRange(Tables);
			schema.Views.AddRange(Views);
			schema.ForeignKeys.AddRange(ForeignKeys);

			return schema;
		}
	}
}
