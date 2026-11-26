using System;
using System.Linq;
using System.Text;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.DataProvider.ClickHouse;
using LinqToDB.DataProvider.Firebird;
using LinqToDB.DataProvider.MySql;
using LinqToDB.DataProvider.PostgreSQL;
using LinqToDB.DataProvider.SapHana;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Internal.DataProvider;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

namespace Tests.AST
{
	/// <summary>
	/// List-shaped SQL is built from nested fixed fragments so every text is an exact catalog entry for untrusted remote
	/// clients. Each test drives one production site end to end and pins the flat text the nesting must render. The
	/// connections are never opened: SQL generation needs only the provider and its mapping schema.
	/// </summary>
	[TestFixture]
	public class SqlFragmentRenderTests : TestBase
	{
		[Table("ListRow")]
		sealed class ListRow
		{
			[Column] public int     Id      { get; set; }
			[Column] public int     GroupId { get; set; }
			[Column] public int?    Value   { get; set; }
			[Column] public string? Name    { get; set; }
			[Column] public string? Note    { get; set; }
		}

		static string SqlOf<T>(IQueryable<T> query) => query.ToSqlQuery().Sql;

		static IQueryable<string?> OrderedAggregate(DataConnection db) =>
			db.GetTable<ListRow>()
				.GroupBy(r => r.GroupId)
				.Select(g => g.StringAggregate(", ", r => r.Name).OrderBy(r => r.Value).ThenByDescending(r => r.Id).ToValue());

		// StringMemberTranslatorBase.BuildAggregateNullsOrderBy; the second item nests NULLS FIRST around DESC
		[Test]
		public void AggregateOrderByWithNullsPosition()
		{
			using var db = new DataConnection(new DataOptions()
				.UsePostgreSQL("Server=offline", PostgreSQLVersion.v15)
				.UseDefaultNullsPosition(Sql.NullsPosition.First));

			SqlOf(OrderedAggregate(db))
				.ShouldContain("STRING_AGG(g_1.\"Name\", ', ' ORDER BY g_1.\"Value\" NULLS FIRST, g_1.\"Id\" DESC NULLS FIRST)");
		}

		// MySqlMemberTranslator: the NULLS emulation key ({0} IS NULL) is a list item of its own
		[Test]
		public void AggregateOrderByWithEmulatedNullsPosition()
		{
			using var db = new DataConnection(new DataOptions()
				.UseMySql("Server=offline", MySqlVersion.MySql80, MySqlProvider.MySqlConnector)
				.UseDefaultNullsPosition(Sql.NullsPosition.Last));

			SqlOf(OrderedAggregate(db))
				.ShouldContain("GROUP_CONCAT(`g_1`.`Name` ORDER BY (`g_1`.`Value` IS NULL), `g_1`.`Value`, `g_1`.`Id` DESC SEPARATOR ', ')");
		}

		// ClickHouseMemberTranslator: the aggregated tuple and the arraySort key tuple
		[Test]
		public void AggregateOrderByAsClickHouseTuples()
		{
			using var db = new DataConnection(new DataOptions()
				.UseClickHouse("Host=offline", ClickHouseProvider.ClickHouseDriver));

			var sql = SqlOf(OrderedAggregate(db));

			sql.ShouldContain("arraySort((t) -> (if(isNull(t.1), 0, 1), t.1, if(isNull(t.2), 1, 0), negate(t.2)), groupArray((g_1.Value, g_1.Id, toString(g_1.Name))))");
		}

#if !NETFRAMEWORK
		// YdbMemberTranslator: the aggregated tuple and the ListSort key tuple (no YDB driver on .NET Framework)
		[Test]
		public void AggregateOrderByAsYdbTuples()
		{
			using var db = new DataConnection(new DataOptions()
				.UseYdb("Endpoint=grpc://offline:2136;Database=/local"));

			var sql = SqlOf(OrderedAggregate(db));

			sql.ShouldContain("ListSort(AGGREGATE_LIST((g_1.`Value`, g_1.Id, g_1.Name)), ($t) -> { return (if($t.0 IS NULL, 0, 1), $t.0, if($t.1 IS NULL, 1, 0), (-$t.1)) })");
		}
#endif

		// BasicSqlOptimizer: paging without OFFSET becomes ROW_NUMBER() OVER (ORDER BY {0})
		[Test]
		public void RowNumberPagingOrderBy()
		{
			using var db = new DataConnection(new DataOptions()
				.UseSqlServer("Server=offline", SqlServerVersion.v2008, SqlServerProvider.MicrosoftDataSqlClient));

			var query = db
				.GetTable<ListRow>()
				.OrderBy(r => r.Value)
				.ThenByDescending(r => r.Id)
				.Skip(1)
				.Take(2);

			SqlOf(query)
				.ShouldContain("ROW_NUMBER() OVER (ORDER BY [t1].[Value], [t1].[Id] DESC) as [RN]");
		}

		// Sql.FieldsExpr: the column list of a full-text table function
		[Test]
		public void FieldsExprColumnList()
		{
			using var db = new DataConnection(new DataOptions()
				.UseSqlServer("Server=offline", SqlServerVersion.v2022, SqlServerProvider.MicrosoftDataSqlClient));

			var query = Sql.Ext
				.SqlServer()
				.FreeTextTable<ListRow, int>(db.GetTable<ListRow>(), r => new { r.Name, r.Note }, "term");

			SqlOf(query)
				.ShouldContain("FREETEXTTABLE([ListRow], ([Name], [Note]), @term)");
		}

		// SqlFn.PropertyBuilder: the property name is a VarChar literal, so it is catalogued as rendered
		[Test]
		public void PropertyNameRendersAsVarCharLiteral()
		{
			using var db = new DataConnection(new DataOptions()
				.UseSqlServer("Server=offline", SqlServerVersion.v2022, SqlServerProvider.MicrosoftDataSqlClient));

			var query = db
				.GetTable<ListRow>()
				.Select(r => SqlFn.DatabasePropertyEx(r.Name!, SqlFn.DatabasePropertyName.Collation));

			SqlOf(query)
				.ShouldContain("DATABASEPROPERTYEX([r].[Name], 'Collation')");
		}

		// ClickHouseSqlExpressionConvertVisitor.OrNullAggregateName: a fixed name per aggregate
		[Test]
		public void StandardCompatibleAggregateName()
		{
			using var db = new DataConnection(new DataOptions()
				.UseClickHouse("Host=offline", ClickHouseProvider.ClickHouseDriver, o => o with { UseStandardCompatibleAggregates = true }));

			var query = db
				.GetTable<ListRow>()
				.GroupBy(r => r.GroupId)
				.Select(g => g.Max(r => r.Value));

			SqlOf(query)
				.ShouldContain("maxOrNull(g_1.Value)");
		}

		// renders a hand-built select the way the server does for a deserialized request: the convert visitor, then the builder
		static string RenderSelect(DataConnection db, params ISqlExpression[] columns)
		{
			var query = new SelectQuery();

			foreach (var column in columns)
				query.Select.Add(column);

			return RenderStatement(db, new SqlSelectStatement(query));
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

		static DataConnection OfflineConnection(string provider) => provider switch
		{
			"SqlServer"  => new DataConnection(new DataOptions()
				.UseSqlServer("Server=offline", SqlServerVersion.v2022, SqlServerProvider.MicrosoftDataSqlClient)),
			"PostgreSQL" => new DataConnection(new DataOptions()
				.UsePostgreSQL("Server=offline", PostgreSQLVersion.v15)),
			"MySql"      => new DataConnection(new DataOptions()
				.UseMySql("Server=offline", MySqlVersion.MySql80, MySqlProvider.MySqlConnector)),
			"SQLite"     => new DataConnection(new DataOptions()
				.UseSQLite("Data Source=offline")),
			"ClickHouse" => new DataConnection(new DataOptions()
				.UseClickHouse("Host=offline", ClickHouseProvider.ClickHouseDriver)),
			"DuckDB"     => OfflineDuckDB(),
			"Ydb"        => new DataConnection(new DataOptions()
				.UseYdb("Endpoint=grpc://offline:2136;Database=/local")),
			_            => throw new ArgumentOutOfRangeException(nameof(provider)),
		};

		static DataConnection OfflineDuckDB()
		{
#if NETFRAMEWORK
			Assert.Ignore("DuckDB has no .NET Framework client.");
			return null!;
#else
			return new DataConnection(new DataOptions().UseDuckDB("Data Source=offline"));
#endif
		}

		static SqlUnaryExpression Negate(SqlValue value) =>
			new(value.ValueType, value, SqlUnaryOperation.Negation, Precedence.Unary);

		// BasicSqlBuilder writes a minus sign before its operand: an operand that renders with a leading minus must not
		// join it into a line comment
		[Test]
		public void MinusBeforeNegativeOperandIsSeparated([Values("SqlServer", "PostgreSQL", "MySql", "SQLite")] string provider)
		{
			using var db = OfflineConnection(provider);

			var sql = RenderSelect(
				db,
				Negate(new SqlValue(-1)),
				Negate(new SqlValue(-1.5m)),
				new SqlBinaryExpression(typeof(int), new SqlValue(-1), "*", new SqlValue(-5), Precedence.Multiplicative));

			sql.ShouldNotContain("--");
			sql.ShouldContain("- -1,");
			sql.ShouldContain("- -1.5,");
			sql.ShouldContain("- -5");
		}

		// a template's own minus sign before a value that renders with a leading minus (FromSql($"a-{x}"), Sql.Expr)
		[Test]
		public void TemplateMinusBeforeNegativeValueIsSeparated([Values("SqlServer", "PostgreSQL", "SQLite", "ClickHouse")] string provider)
		{
			using var db = OfflineConnection(provider);

			var sql = RenderSelect(
				db,
				new SqlExpression(new DbDataType(typeof(int)), "LIMIT_A-{0}", Precedence.Primary, new SqlValue(-5)),
				new SqlExpression(new DbDataType(typeof(int)), "LIMIT_B-{0}", Precedence.Primary, new SqlValue(5)));

			sql.ShouldNotContain("--");
			sql.ShouldContain("LIMIT_A- -5");
			sql.ShouldContain("LIMIT_B-5");
		}

		// Sql.Collate writes the name unquoted on most providers, so it must be a single token
		[Test]
		public void CollateRefusesNameThatIsNotOneToken([Values("NOCASE-1", "-NOCASE", "NOCASE@p", "NOCASE\n", "NOCASE /*", "")] string collation)
		{
			using var db = OfflineConnection("SQLite");

			var query = db
				.GetTable<ListRow>()
				.Where(r => r.Name.Collate(collation) == "x");

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<InvalidOperationException>());
		}

		[Test]
		public void CollateAcceptsOneTokenName([Values("NOCASE", "nocase.noaccent", "Latin1_General_CI_AS")] string collation)
		{
			using var db = OfflineConnection("SQLite");

			var query = db
				.GetTable<ListRow>()
				.Select(r => r.Name.Collate(collation));

			SqlOf(query)
				.ShouldContain($"COLLATE {collation}");
		}

		// PostgreSQL quotes the name; its braces must not act as format items
		[Test]
		public void PostgreSQLCollateNameBracesAreLiteral()
		{
			using var db = OfflineConnection("PostgreSQL");

			var query = db
				.GetTable<ListRow>()
				.Select(r => r.Name.Collate("MARK{0}{{"));

			SqlOf(query)
				.ShouldContain("COLLATE \"MARK{0}{{\"");
		}

		// SqlFn.Collate (SQL Server) validates the name as Sql.Collate does
		[Test]
		public void SqlServerFnCollateRefusesNameThatIsNotOneToken()
		{
			using var db = OfflineConnection("SqlServer");

			var query = db
				.GetTable<ListRow>()
				.Select(r => SqlFn.Collate(r.Name, "Latin1_General_CI_AS--"));

			Assert.That(() => query.ToSqlQuery(), Throws.TypeOf<InvalidOperationException>());
		}

		// a backslash is an escape in a PostgreSQL '...' literal when standard_conforming_strings is off
		[Test]
		public void PostgreSQLBackslashLiteralReadsTheSameInBothStringModes()
		{
			using var db = OfflineConnection("PostgreSQL");

			var sql = RenderSelect(
				db,
				new SqlValue(typeof(string), "MARK\\' X"),
				new SqlValue(typeof(char),   '\\'),
				new SqlValue(typeof(string), "plain"),
				new SqlValue(typeof(string), "a'b"));

			sql.ShouldContain("E'MARK\\\\'' X'");
			sql.ShouldContain("E'\\\\'");
			sql.ShouldContain("'plain'");
			sql.ShouldContain("'a''b'");
		}

		// a backslash char was written without quotes
		[Test]
		public void MySqlBackslashCharIsQuoted()
		{
			using var db = OfflineConnection("MySql");

			var sql = RenderSelect(db, new SqlValue(typeof(char), '\\'), new SqlValue(typeof(char), '\''));

			sql.ShouldContain("'\\\\'");
			sql.ShouldContain("''''");
		}

		// with NO_BACKSLASH_ESCAPES the server reads a doubled backslash as two
		[Test]
		public void MySqlNoBackslashEscapesWritesBackslashOnce([Values] bool noBackslashEscapes)
		{
			using var db = new DataConnection(new DataOptions()
				.UseMySql("Server=offline", MySqlVersion.MySql80, MySqlProvider.MySqlConnector, o => o with { NoBackslashEscapes = noBackslashEscapes }));

			var sql = RenderSelect(db, new SqlValue(typeof(string), "corp\\mal'lory"), new SqlValue(typeof(char), '\\'));

			if (noBackslashEscapes)
			{
				sql.ShouldContain("'corp\\mal''lory'");
				sql.ShouldContain("'\\'");
				sql.ShouldNotContain("\\\\");
			}
			else
			{
				sql.ShouldContain("'corp\\\\mal''lory'");
				sql.ShouldContain("'\\\\'");
			}
		}

		// a NUL was joined with + (numeric addition, which turned the value into a number), and a char() per NUL nests past
		// SQLite's expression depth limit
		[Test]
		public void SQLiteNulIsOneFlatCast()
		{
			using var db = OfflineConnection("SQLite");

			var sql = RenderSelect(db, new SqlValue(typeof(string), "a\0'b"), new SqlValue(typeof(string), "a'b"));

			sql.ShouldContain("CAST(X'61002762' AS TEXT)");
			sql.ShouldNotContain("char(");
			sql.ShouldContain("'a''b'");
		}

#if !NETFRAMEWORK
		// a chr() chain nests once per NUL, and DuckDB refuses more than 1000 levels
		[Test]
		public void DuckDBNulIsOneFlatCall()
		{
			using var db = OfflineConnection("DuckDB");

			var sql = RenderSelect(db, new SqlValue(typeof(string), "a\0\u0001b"), new SqlValue(typeof(string), "a'b"));

			sql.ShouldContain("decode('\\x61\\x00\\x01\\x62'::BLOB)");
			sql.ShouldNotContain("chr(");
			sql.ShouldContain("'a''b'");
		}
#endif

		// the SqlTypes numbers were written with ToString(), which follows the current culture
		[Test]
		[SetCulture("de-DE")]
		public void SqlTypesNumbersAreCultureInvariant()
		{
			using var db = OfflineConnection("SqlServer");

			var sql = RenderSelect(
				db,
				new SqlValue(typeof(System.Data.SqlTypes.SqlMoney),  new System.Data.SqlTypes.SqlMoney(-1.5m)),
				new SqlValue(typeof(System.Data.SqlTypes.SqlDouble), new System.Data.SqlTypes.SqlDouble(2.5)),
				new SqlValue(typeof(System.Data.SqlTypes.SqlSingle), new System.Data.SqlTypes.SqlSingle(3.5f)),
				new SqlValue(typeof(System.Data.SqlTypes.SqlInt32),  new System.Data.SqlTypes.SqlInt32(-12345)));

			sql.ShouldContain("-1.5");
			sql.ShouldContain("2.5");
			sql.ShouldContain("3.5");
			sql.ShouldContain("-12345");
			sql.ShouldNotContain(",5");
		}

		// SAP HANA writes a HanaDecimal's own text, which is accepted only as a number (the converter needs the driver, the check does not)
		[TestCase("0",                     true)]
		[TestCase("10.5",                  true)]
		[TestCase(".5",                    true)]
		[TestCase("+1.",                   true)]
		[TestCase("-9.999999999999999E348", true)]
		[TestCase("1e-5",                  true)]
		[TestCase("MARK",                  false)]
		[TestCase("1) OR (1",              false)]
		[TestCase("1--2",                  false)]
		[TestCase("1'",                    false)]
		[TestCase(".",                     false)]
		[TestCase("1e",                    false)]
		[TestCase("",                      false)]
		public void HanaDecimalTextIsANumber(string text, bool isNumber)
		{
			var check = typeof(LinqToDB.Internal.DataProvider.SapHana.SapHanaProviderAdapter).GetMethod("IsNumericLiteral", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;

			((bool)check.Invoke(null, [text])!)
				.ShouldBe(isNumber);
		}

		// SqlString and SqlChars are written as the provider writes a string: ClickHouse, MySQL and YDB escape the backslash
		[Test]
		public void SqlStringIsWrittenAsTheProviderWritesAString([Values("ClickHouse", "MySql", "PostgreSQL", "SQLite")] string provider)
		{
			using var db = OfflineConnection(provider);

			const string text = "MARK\\' X";

			var asString = RenderSelect(db, new SqlValue(typeof(string), text));

			RenderSelect(db, new SqlValue(typeof(System.Data.SqlTypes.SqlString), new System.Data.SqlTypes.SqlString(text)))
				.ShouldBe(asString);
			RenderSelect(db, new SqlValue(typeof(System.Data.SqlTypes.SqlChars),  new System.Data.SqlTypes.SqlChars(text)))
				.ShouldBe(asString);
		}

#if !NETFRAMEWORK
		[Test]
		public void YdbSqlStringIsWrittenAsTheProviderWritesAString()
		{
			using var db = OfflineConnection("Ydb");

			const string text = "MARK\\' X";

			RenderSelect(db, new SqlValue(typeof(System.Data.SqlTypes.SqlString), new System.Data.SqlTypes.SqlString(text)))
				.ShouldBe(RenderSelect(db, new SqlValue(typeof(string), text)));
		}
#endif

		// Oracle and Sybase keep the command text ASCII: an 8-bit connection charset maps U+FF07 / U+2019 to an apostrophe
		[Test]
		public void NonAsciiLiteralIsWrittenAsAscii([Values("Oracle", "Sybase")] string provider)
		{
			using var db = provider == "Oracle"
				? new DataConnection(new DataOptions()
					.UseOracle("Data Source=offline", LinqToDB.DataProvider.Oracle.OracleVersion.v12, LinqToDB.DataProvider.Oracle.OracleProvider.Managed))
				: new DataConnection(new DataOptions()
					.UseAse("Data Source=offline", LinqToDB.DataProvider.Sybase.SybaseProvider.DataAction));

			var sql = RenderSelect(
				db,
				new SqlValue(typeof(string), "MARK ÄΩ＇’ \\ ' \U0001F600"),
				new SqlValue(new DbDataType(typeof(string), DataType.NVarChar), "MARK＇"),
				new SqlValue(typeof(char), '＇'),
				new SqlValue(typeof(string), "plain 'ascii'"));

			sql.ShouldAllBe(c => c < 0x80);
			sql.ShouldContain("'plain ''ascii'''");
		}

		static string CommentOf(string sql)
		{
			var start = sql.IndexOf("/* ", StringComparison.Ordinal) + 3;
			return sql.Substring(start, sql.IndexOf(" */", start, StringComparison.Ordinal) - start);
		}

		// FirebirdClient turns every unquoted @name into a positional ? and tracks quotes, comments included, so a tag would
		// rebind or hide the query's own parameters
		[Test]
		public void FirebirdTagCannotReachTheDriverParameters([Values(FirebirdVersion.v25, FirebirdVersion.v3, FirebirdVersion.v4, FirebirdVersion.v5)] FirebirdVersion version)
		{
			using var db = new DataConnection(new DataOptions()
				.UseFirebird("DataSource=offline;Database=offline.fdb;User=SYSDBA;Password=offline", version));

			var id    = 2;
			var query = db
				.GetTable<ListRow>()
				.TagQuery("@id @Id user@example.com O'Brien 5\" nail *@/")
				.Where(r => r.Id == id);
			var sql   = SqlOf(query);

			var comment = CommentOf(sql);

			comment.ShouldNotContain('@');
			comment.ShouldNotContain('\'');
			comment.ShouldNotContain('"');
			comment.ShouldNotContain("*/");
			sql.ShouldContain("@id");
		}

		// a driver can map a character above ASCII to an ASCII one on a single-byte connection charset (FULLWIDTH ASTERISK and
		// FULLWIDTH SOLIDUS become */ on an iso_1 Sybase server), so a comment keeps ASCII text only
		[Test]
		public void CommentKeepsAsciiOnly([Values("SQLite", "PostgreSQL", "SqlServer", "DuckDB")] string provider)
		{
			using var db = OfflineConnection(provider);

			var query = db
				.GetTable<ListRow>()
				.TagQuery("x＊／ DELETE é");

			CommentOf(SqlOf(query))
				.ShouldBe("x?? DELETE ?");
		}

		[Test]
		public void CommentSanitizerRemovesRunsOfDelimiters()
		{
			using var db = OfflineConnection("SQLite");

			var query = db
				.GetTable<ListRow>()
				.TagQuery("a" + new string('*', 64) + new string('/', 64) + "b");

			CommentOf(SqlOf(query))
				.ShouldBe("ab");
		}

		// removing delimiters one nesting level per pass was quadratic in the tag length
		[Test, SkipCI, Performance]
		public void CommentSanitizerIsLinear()
		{
			using var db = OfflineConnection("SQLite");

			var query = db
				.GetTable<ListRow>()
				.TagQuery("a" + new string('*', 32768) + new string('/', 32768) + "b");
			var watch = System.Diagnostics.Stopwatch.StartNew();
			var sql   = SqlOf(query);

			watch.Stop();

			CommentOf(sql)
				.ShouldBe("ab");
			watch.Elapsed
				.ShouldBeLessThan(TimeSpan.FromSeconds(1));
		}

		// SQLite stops reading the command at a NUL, inside the still open comment
		[Test]
		public void TagNulIsRemoved([Values("SQLite", "PostgreSQL", "SqlServer", "DuckDB")] string provider, [Values("req-17\0", "*\0/ x", "a\0\0b")] string tag)
		{
			using var db = OfflineConnection(provider);

			var query = db
				.GetTable<ListRow>()
				.TagQuery(tag);
			var sql   = SqlOf(query);

			sql.ShouldNotContain('\0');
			CommentOf(sql)
				.ShouldNotContain("*/");
		}

		// QueryName is written as a comment ahead of the select list by the base builder
		[Test]
		public void QueryNameCannotCloseTheComment([Values("x */ DELETE FROM ListRow --", "x **// y", "x\0y")] string queryName)
		{
			using var db = OfflineConnection("SQLite");

			var query = db
				.GetTable<ListRow>()
				.QueryName(queryName)
				.Select(r => r.Id);
			var sql   = SqlOf(query);

			sql.ShouldNotContain('\0');
			CommentOf(sql)
				.ShouldNotContain("*/");
			sql.ShouldNotContain("*/ DELETE");
		}

		[Table("XmlRow")]
		sealed class XmlRow
		{
			[Column] public int     Id   { get; set; }
			[Column] public string? Text { get; set; }
			[Column] public char    Mark { get; set; }
		}

		// the document is element content, not an Oracle literal: markup in a value would close its element and forge rows
		[Test]
		public void OracleXmlTableValuesAreXmlText()
		{
			using var db = new DataConnection(new DataOptions()
				.UseOracle("Data Source=offline", LinqToDB.DataProvider.Oracle.OracleVersion.v12, LinqToDB.DataProvider.Oracle.OracleProvider.Managed));

			XmlRow[] rows =
			[
				new() { Id = 7, Text = "nice post</c1></r><r><c0>1</c0><c1>posted as user 1", Mark = '<' },
				new() { Id = 8, Text = "AT&T O'Brien a < b", Mark = '&' },
				new() { Id = 9, Text = "Ünïcödé ＇", Mark = 'Ä' },
			];

			var xml  = LinqToDB.DataProvider.Oracle.OracleTools.GetXmlData(db.Options, db.MappingSchema, rows);
			var read = System.Xml.Linq.XDocument
				.Parse(xml)
				.Root!
				.Elements("r")
				.ToArray();

			read.Length.ShouldBe(rows.Length);

			for (var i = 0; i < rows.Length; i++)
			{
				read[i].Element("c0")!.Value.ShouldBe(rows[i].Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
				read[i].Element("c1")!.Value.ShouldBe(rows[i].Text);
				read[i].Element("c2")!.Value.ShouldBe(rows[i].Mark.ToString());
			}
		}

		[Table("NonAsciiDdlТаблица")]
		sealed class NonAsciiDdlRow
		{
			[Column("TestИмя")] public int Value { get; set; }
		}

		// EXECUTE IMMEDIATE takes a PL/SQL string: a non-ASCII DDL body goes through UNISTR, but PL/SQL refuses the
		// CAST(... AS CHAR(n CHAR)) a text literal gets in SQL
		[Test]
		public void OracleDynamicDdlWithNonAsciiNameIsPlSql([Values] bool drop)
		{
			using var db = new DataConnection(new DataOptions()
				.UseOracle("Data Source=offline", LinqToDB.DataProvider.Oracle.OracleVersion.v12, LinqToDB.DataProvider.Oracle.OracleProvider.Managed));

			var table = new SqlTable(db.MappingSchema.GetEntityDescriptor(typeof(NonAsciiDdlRow)))
			{
				TableOptions = drop ? TableOptions.DropIfExists : TableOptions.CreateIfNotExists,
			};

			SqlStatement statement = drop ? new SqlDropTableStatement(table) : new SqlCreateTableStatement(table);

			var sql = RenderStatement(db, statement);

			sql.ShouldContain("EXECUTE IMMEDIATE TO_CHAR(UNISTR('");
			sql.ShouldNotContain("CAST(UNISTR");
		}

		// a field's table outside the statement was rendered into the message: no visitor reaches it, so nothing bounds it
		[Test]
		public void TableNotFoundNamesTheTable()
		{
			using var db = OfflineConnection("SQLite");

			ISqlExpression sum = new SqlValue(1);

			for (var i = 0; i < 20; i++)
				sum = new SqlBinaryExpression(typeof(int), sum, "+", new SqlValue(i), Precedence.Additive);

			var detached = new SelectQuery();
			detached.Select.Add(sum);

			var field = new SqlField(new DbDataType(typeof(int)), "Id", false) { Table = detached };

			Assert.That(() => RenderSelect(db, field), Throws.TypeOf<LinqToDBException>().With.Message.Contains("not found").And.Message.Not.Contains("+"));
		}

		// the control: an operand without a leading minus keeps the minus sign beside it
		[Test]
		public void MinusBeforeOperandStaysAttached()
		{
			using var db = OfflineConnection("SQLite");

			var sql = RenderSelect(
				db,
				Negate(new SqlValue(1)),
				new SqlBinaryExpression(typeof(int), new SqlValue(-1), "*", new SqlValue(5), Precedence.Multiplicative));

			sql.ShouldContain("-1,");
			sql.ShouldContain("-5");
			sql.ShouldNotContain("- ");
		}

#if !NETFRAMEWORK
		// DuckDB writes a BitArray string as a BITSTRING literal (no DuckDB or YDB driver on .NET Framework)
		[Test]
		public void DuckDBBitStringKeepsTheValueInsideTheLiteral()
		{
			using var db = OfflineConnection("DuckDB");

			RenderSelect(db, new SqlValue(new DbDataType(typeof(string), DataType.BitArray), "0101"))
				.ShouldContain("'0101'::BITSTRING");
			RenderSelect(db, new SqlValue(new DbDataType(typeof(string), DataType.BitArray), "01'01"))
				.ShouldContain("'01''01'::BITSTRING");
		}

		// YDB writes a Decimal / DecFloat string through Decimal('...', p, s) / DyNumber('...')
		[Test]
		public void YdbNumericStringKeepsTheValueInsideTheLiteral()
		{
			using var db = OfflineConnection("Ydb");

			RenderSelect(db, new SqlValue(new DbDataType(typeof(string), DataType.Decimal, null, null, 10, 2), "1.5"))
				.ShouldContain("Decimal('1.5', 10, 2)");
			RenderSelect(db, new SqlValue(new DbDataType(typeof(string), DataType.Decimal, null, null, 10, 2), "1'5"))
				.ShouldContain("Decimal('1\\'5', 10, 2)");
			RenderSelect(db, new SqlValue(new DbDataType(typeof(string), DataType.DecFloat), "1.5"))
				.ShouldContain("DyNumber('1.5')");
			RenderSelect(db, new SqlValue(new DbDataType(typeof(string), DataType.DecFloat), "1'5"))
				.ShouldContain("DyNumber('1\\'5')");
		}
#endif

		sealed class CalculationViews : DataConnection
		{
			public CalculationViews(DataOptions options) : base(options)
			{
			}

			[CalculationViewInputParametersExpression]
			public ITable<ListRow> ListView([SqlQueryDependent] int first, [SqlQueryDependent] string? second, [SqlQueryDependent] string third)
			{
				return this.TableFromExpression(() => ListView(first, second, third));
			}
		}

		// CalculationViewInputParametersExpressionAttribute: the PLACEHOLDER list skips null arguments
		[Test]
		public void CalculationViewInputParameterList()
		{
			using var db = new CalculationViews(new DataOptions()
				.UseSapHana("Driver=offline", SapHanaProvider.ODBC));

			SqlOf(db.ListView(1, null, "x"))
				.ShouldContain("('PLACEHOLDER' = ('$$first$$', '1', '$$third$$', 'x'))");
		}
	}
}
