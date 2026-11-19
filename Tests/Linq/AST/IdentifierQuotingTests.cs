using System;
using System.Linq;
using System.Text;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.Access;
using LinqToDB.DataProvider.ClickHouse;
using LinqToDB.DataProvider.DB2;
using LinqToDB.DataProvider.Firebird;
using LinqToDB.DataProvider.Informix;
using LinqToDB.DataProvider.MySql;
using LinqToDB.DataProvider.Oracle;
using LinqToDB.DataProvider.PostgreSQL;
using LinqToDB.DataProvider.SapHana;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.DataProvider.SqlCe;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.DataProvider.Sybase;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.DataProvider.DB2;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.AST
{
	/// <summary>
	/// A table, schema or database name reaches the SQL builder from the caller (<c>TableName</c>, <c>DropTable(tableName:)</c>),
	/// so a quoted name must escape its closing delimiter, and a name written without quotes must not hold text that ends the
	/// statement. The connections are never opened.
	/// </summary>
	[TestFixture]
	public class IdentifierQuotingTests : TestBase
	{
		[Table("QuotingRow")]
		sealed class QuotingRow
		{
			[Column] public int Id { get; set; }
		}

		// a provider loads its driver assembly when it is created; a runner without the driver (SQL CE, IBM DB2 on most
		// CI legs) skips the case
		static DataConnection Offline(Func<IDataProvider> provider, Func<DataOptions, DataOptions>? options = null)
		{
			IDataProvider dataProvider;

			try
			{
				dataProvider = provider();
			}
			catch (Exception ex) when (ex.GetBaseException() is InvalidOperationException { Message: var message } && message.StartsWith("Cannot load assembly", StringComparison.Ordinal))
			{
				Assert.Ignore(message);
				return null!;
			}

			var dataOptions = new DataOptions().UseConnectionString(dataProvider, "Server=offline");

			return new DataConnection(options == null ? dataOptions : options(dataOptions));
		}

		static DataConnection OfflineConnection(string provider) => provider switch
		{
			"Access"     => Offline(() => AccessTools.GetDataProvider(AccessVersion.Ace, AccessProvider.OleDb)),
			"SQLite"     => Offline(() => SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft)),
			"SqlCe"      => Offline(SqlCeTools.GetDataProvider),
			"SqlServer"  => Offline(() => SqlServerTools.GetDataProvider(SqlServerVersion.v2022, SqlServerProvider.MicrosoftDataSqlClient)),
			"Sybase"     => Offline(() => SybaseTools.GetDataProvider(SybaseProvider.DataAction)),
			"DB2"        => Offline(() => DB2Tools.GetDataProvider(DB2Version.LUW)),
			"Firebird"   => Offline(() => FirebirdTools.GetDataProvider(FirebirdVersion.v5)),
			"Informix"   => Offline(() => InformixTools.GetDataProvider(InformixProvider.DB2)),
			"Oracle"     => Offline(() => OracleTools.GetDataProvider(OracleVersion.v12, OracleProvider.Managed)),
			"SapHana"    => Offline(() => SapHanaTools.GetDataProvider(SapHanaProvider.ODBC)),
			"MySql"      => Offline(() => MySqlTools.GetDataProvider(MySqlVersion.MySql80, MySqlProvider.MySqlConnector)),
			"ClickHouse" => Offline(() => ClickHouseTools.GetDataProvider(ClickHouseProvider.ClickHouseDriver)),
			"PostgreSQL" => Offline(() => PostgreSQLTools.GetDataProvider(PostgreSQLVersion.v15)),
			"DuckDB"     => OfflineDuckDB(),
			_            => throw new ArgumentOutOfRangeException(nameof(provider)),
		};

		static DataConnection OfflineDuckDB()
		{
#if NETFRAMEWORK
			Assert.Ignore("DuckDB has no .NET Framework client.");
			return null!;
#else
			return Offline(() => LinqToDB.DataProvider.DuckDB.DuckDBTools.GetDataProvider());
#endif
		}
		static string SqlWithTableName(DataConnection db, string tableName) =>
			db.GetTable<QuotingRow>()
				.TableName(tableName)
				.Select(r => r.Id)
				.ToSqlQuery()
				.Sql;

		static (char Open, char Close) Delimiters(string provider) => provider switch
		{
			"Access" or "SQLite" or "SqlCe" or "SqlServer" or "Sybase" => ('[', ']'),
			"MySql" or "ClickHouse"                                     => ('`', '`'),
			_                                                           => ('"', '"'),
		};

		static string Quoted(string name, char open, char close) =>
			open + name.Replace(close.ToString(), new string(close, 2), StringComparison.Ordinal) + close;

		// the closing delimiter inside the name is doubled; the providers that did so already are controls
		[Test]
		public void ClosingDelimiterInNameIsDoubled(
			[Values("Access", "SQLite", "SqlCe", "SqlServer", "Sybase", "DB2", "Firebird", "Informix", "Oracle", "SapHana", "MySql", "ClickHouse", "PostgreSQL", "DuckDB")] string provider)
		{
			using var db = OfflineConnection(provider);

			var (open, close) = Delimiters(provider);
			var name          = $"Q{close}; DROP TABLE X; --";

			SqlWithTableName(db, name)
				.ShouldContain(Quoted(name, open, close));
		}

		// a name the caller quoted already, the provider's way, is written as is
		[Test]
		public void WellFormedQuotedNameIsKept([Values("Access", "SQLite", "SqlCe", "SqlServer", "DB2", "SapHana")] string provider)
		{
			using var db = OfflineConnection(provider);

			var (open, close) = Delimiters(provider);
			var name          = $"{open}Q{close}{close}R{close}";

			var sql = SqlWithTableName(db, name);

			sql.ShouldContain(name);
			sql.ShouldNotContain(open + name);
		}

		// only the first character was checked: anything that starts like a quoted name was written as is
		[Test]
		public void MalformedQuotedNameIsQuoted([Values("Access", "SQLite", "SqlCe", "SqlServer", "Sybase", "DB2", "SapHana")] string provider)
		{
			using var db = OfflineConnection(provider);

			var (open, close) = Delimiters(provider);
			var name          = $"{open}Q{close}; DROP TABLE X; --";

			SqlWithTableName(db, name)
				.ShouldContain(Quoted(name, open, close));
		}

		// SQLite writes a dotted name as separately quoted parts; each part is escaped
		[Test]
		public void DottedNamePartsAreEscaped()
		{
			using var db = OfflineConnection("SQLite");

			SqlWithTableName(db, "main.Q]; DROP TABLE X; --")
				.ShouldContain("[main].[Q]]; DROP TABLE X; --]");
		}

		// a provider configured to write names without quotes writes only names that cannot end the statement
		[Test]
		public void UnquotedModeRefusesUnsafeName([Values("DB2", "Firebird", "PostgreSQL")] string provider)
		{
			using var db = provider switch
			{
				"DB2"      => Offline(() => DB2Tools.GetDataProvider(DB2Version.LUW),         o => o.WithOptions<DB2Options>       (x => x with { IdentifierQuoteMode = DB2IdentifierQuoteMode.None })),
				"Firebird" => Offline(() => FirebirdTools.GetDataProvider(FirebirdVersion.v5), o => o.WithOptions<FirebirdOptions>  (x => x with { IdentifierQuoteMode = FirebirdIdentifierQuoteMode.None })),
				_          => Offline(() => PostgreSQLTools.GetDataProvider(PostgreSQLVersion.v15), o => o.WithOptions<PostgreSQLOptions>(x => x with { IdentifierQuoteMode = PostgreSQLIdentifierQuoteMode.None })),
			};

			// control: a plain name is written bare
			var sql = SqlWithTableName(db, "Plain_Name");

			sql.ShouldContain("Plain_Name");
			sql.ShouldNotContain("\"Plain_Name\"");

			Assert.That(() => SqlWithTableName(db, "Q; DROP TABLE X; --"), Throws.InstanceOf<LinqToDBException>());
		}

		// a name kind the builder does not quote is written only when it cannot end the statement
		[Test]
		public void UnquotedNameKindRefusesUnsafeName([Values("Oracle|NameToQueryTableAlias", "Informix|NameToQueryTableAlias", "DuckDB|NameToProcedure")] string providerAndKind)
		{
			var parts = providerAndKind.Split('|');
			var kind  = Enum.Parse<ConvertType>(parts[1]);

			using var db = OfflineConnection(parts[0]);

			var builder = db.DataProvider.CreateSqlBuilder(db.MappingSchema, db.Options);

			// control
			builder.ConvertInline("t_1", kind)
				.ShouldBe("t_1");

			Assert.That(() => builder.ConvertInline("t; DROP TABLE X; --", kind), Throws.InstanceOf<LinqToDBException>());
		}

		// Sybase writes a name over 28 characters without brackets
		[Test]
		public void SybaseLongNameRefusesUnsafeName()
		{
			using var db = OfflineConnection("Sybase");

			// control
			SqlWithTableName(db, new string('Q', 30))
				.ShouldContain(new string('Q', 30));

			Assert.That(() => SqlWithTableName(db, new string('Q', 30) + "; DROP TABLE X; --"), Throws.InstanceOf<LinqToDBException>());
		}

		static string RenderStatement(DataConnection db, SqlStatement statement)
		{
			var provider     = db.DataProvider;
			var sqlOptimizer = provider.GetSqlOptimizer(db.Options);
			var factory      = sqlOptimizer.CreateSqlExpressionFactory(provider.MappingSchema, db.Options);

			var optimizationContext = new OptimizationContext(
				new EvaluationContext(),
				db.Options,
				provider.SqlProviderFlags,
				provider.MappingSchema,
				new SqlExpressionOptimizerVisitor(false),
				sqlOptimizer.CreateConvertVisitor(false),
				factory,
				false,
				static () => NoopQueryParametersNormalizer.Instance);

			var sb = new StringBuilder();

			provider
				.CreateSqlBuilder(provider.MappingSchema, db.Options)
				.BuildSql(statement, sb, optimizationContext, new AliasesContext(), null, 0);

			return sb.ToString();
		}

		// the drop-if-exists check passes the name to OBJECT_ID as a string literal
		[Test]
		public void SybaseObjectIdArgumentIsAStringLiteral()
		{
			using var db = OfflineConnection("Sybase");

			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(QuotingRow)))
			{
				TableName    = new SqlObjectName("Q'); DROP TABLE X; --"),
				TableOptions = TableOptions.DropIfExists,
			};

			RenderStatement(db, new SqlDropTableStatement(table))
				.ShouldContain("OBJECT_ID(N'Q''); DROP TABLE X; --')");
		}

		// create-if-not-exists runs the CREATE TABLE text through EXECUTE('...'), a string literal of its own
		[Test]
		public void SybaseCreateIfNotExistsTextIsAStringLiteral()
		{
			using var db = OfflineConnection("Sybase");

			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(QuotingRow)))
			{
				TableName    = new SqlObjectName("Q'); DROP TABLE X; --"),
				TableOptions = TableOptions.CreateIfNotExists,
			};

			var sql = RenderStatement(db, new SqlCreateTableStatement(table));

			sql.ShouldContain("OBJECT_ID(N'Q''); DROP TABLE X; --')");
			sql.ShouldContain("CREATE TABLE [Q''); DROP TABLE X; --]");
		}

		[Test]
		public void SqlServerObjectIdArgumentIsAStringLiteral([Values] bool drop)
		{
			// 2016+ drops with DROP TABLE IF EXISTS
			using var db = Offline(() => SqlServerTools.GetDataProvider(SqlServerVersion.v2014, SqlServerProvider.MicrosoftDataSqlClient));

			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(QuotingRow)))
			{
				TableName    = new SqlObjectName("Q'); DROP TABLE X; --"),
				TableOptions = drop ? TableOptions.DropIfExists : TableOptions.CreateIfNotExists,
			};

			SqlStatement statement = drop ? new SqlDropTableStatement(table) : new SqlCreateTableStatement(table);

			RenderStatement(db, statement)
				.ShouldContain("OBJECT_ID(N'[Q''); DROP TABLE X; --]', N'U')");
		}

		[Table("QuotingIdentityRow")]
		sealed class QuotingIdentityRow
		{
			[Column, Identity] public int Id { get; set; }
		}

		// the identity sequence is named after the table, and nextval takes the name as a string literal
		[Test]
		public void DuckDBSequenceNameInNextvalIsAStringLiteral([Values] bool truncate)
		{
			using var db = OfflineConnection("DuckDB");

			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(QuotingIdentityRow)))
			{
				TableName = new SqlObjectName("Q'); DROP TABLE X; --"),
			};

			SqlStatement statement = truncate
				? new SqlTruncateTableStatement { Table = table, ResetIdentity = true }
				: new SqlCreateTableStatement(table);

			RenderStatement(db, statement)
				.ShouldContain(truncate
					? "nextval('\"Q''); DROP TABLE X; --_Id_seq_reset\"')"
					: "NEXTVAL('\"Q''); DROP TABLE X; --_Id_seq\"')");
		}

		[Test]
		public void PostgreSQLSequenceNameInNextvalIsAStringLiteral()
		{
			using var db = OfflineConnection("PostgreSQL");

			db.DataProvider.CreateSqlBuilder(db.MappingSchema, db.Options)
				.GetReserveSequenceValuesSql(1, "Q'); DROP TABLE X; --")
				.ShouldContain("nextval('\"Q''); DROP TABLE X; --\"')");
		}

		sealed class DB2SchemaFilter(DB2DataProvider provider) : DB2LUWSchemaProvider(provider)
		{
			public string Render(string[] included, string[] excluded)
			{
				IncludedSchemas = new(included, StringComparer.Ordinal);
				ExcludedSchemas = new(excluded, StringComparer.Ordinal);

				return GetSchemaFilter("S");
			}
		}

		// the schema names of GetSchemaOptions are compared as string literals in the DB2 catalog queries
		[Test]
		public void DB2SchemaFilterNamesAreStringLiterals()
		{
			using var db = OfflineConnection("DB2");

			new DB2SchemaFilter((DB2DataProvider)db.DataProvider)
				.Render(["A'); DROP TABLE X; --"], ["B'C"])
				.ShouldBe("S IN ('A''); DROP TABLE X; --') AND S NOT IN ('B''C')");
		}
	}
}
