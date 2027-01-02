using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.DataProvider.SqlServer;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlProvider;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class StringConcatTests : TestBase
	{
		[Table("ConcatTestEntity")]
		sealed class ConcatTestEntity
		{
			[PrimaryKey]          public int     Id     { get; set; }
			[Column,    Nullable] public string? Str1   { get; set; }
			[Column,    Nullable] public string? Str2   { get; set; }
			[Column]              public string  StrReq { get; set; } = string.Empty;
			[Column]              public int     Num    { get; set; }
		}

		static readonly ConcatTestEntity[] TestData =
		{
			new() { Id = 1, Str1 = "John",  Str2 = "Smith", StrReq = "Programmer", Num = 100 },
			new() { Id = 2, Str1 = "Jane",  Str2 = null,    StrReq = "Tester",     Num = 200 },
			new() { Id = 3, Str1 = "Bob",   Str2 = "Doe",   StrReq = "Engineer",   Num = 300 },
			new() { Id = 4, Str1 = "Alice", Str2 = null,    StrReq = "Anon",       Num = 400 },
		};

		[Test]
		public void Concat_TwoStrings_LiteralEquality([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			var query =
				from   e in table
				where  string.Concat(e.StrReq, " I") == "Programmer I"
				select e.StrReq;

			AssertQuery(query);
		}

		// C# compiler emits `a + b` on strings as BinaryExpression(Add, a, b, Method = string.Concat).
		// Regression test for the registration-handler fix that synthesizes a MethodCallExpression
		// from such a BinaryExpression.
		[Test]
		public void Concat_BinaryAddOperator_StringConcat([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			var query =
				from   e in table
				where  e.StrReq + " I" == "Programmer I"
				select e.StrReq;

			AssertQuery(query);
		}

		[Test]
		public void Concat_StringStringInt_MixedTypes([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			var query =
				from   e in table
				where  string.Concat(e.StrReq, " ", 1) == "Programmer 1"
				select e.StrReq;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1916")]
		public void Concat_NullableArgs_StringConcat_TreatsNullAsEmpty([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			// string.Concat is registered with PreserveNull=false: each null operand is wrapped
			// in COALESCE(x, '') by ConvertConcat, so the result is never null even when all
			// inputs are null. Every row should match `!= null` regardless of Str2 nullability.
			var query =
				from   e in table
				where  string.Concat(e.Str1, e.Str2) != null
				select e.Id;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1916")]
		public void Concat_BothArgsNonNull_SqlConcat_ReturnsNonNull([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			var query =
				from   e in table
				where  Sql.Concat(e.StrReq, e.StrReq) != null
				select e.Id;

			AssertQuery(query);
		}

		[Table("ConcatOperands")]
		sealed class ConcatOperandsEntity
		{
			[PrimaryKey]                public int     Id   { get; set; }
			[Column(CanBeNull = false)] public string  Req  { get; set; } = "";
			[Column(CanBeNull = true)]  public string? Opt1 { get; set; }
			[Column(CanBeNull = true)]  public string? Opt2 { get; set; }
		}

		// Sybase ASE has no null-safe concat operator, so Sql.Concat (PreserveNull) is emitted
		// as `CASE WHEN <op> IS NULL OR ... THEN NULL ELSE a + b + ... END`. The guard must fire
		// only for operands that can actually be NULL — a string literal or a non-nullable column
		// can never be NULL, so wrapping it in `IS NULL` is dead weight that previously bloated
		// the SQL (#5530). Nullability is taken from the explicit Column(CanBeNull = ...) mapping.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5530")]
		public void Concat_Sybase_NullGuardOnlyForNullableOperands([IncludeDataSources(TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataConnection(context);
			using var table = db.CreateLocalTable(new[] { new ConcatOperandsEntity { Id = 1, Req = "x", Opt1 = "a", Opt2 = "b" } });

			// Both operands provably non-null (non-nullable column + literal): no CASE, no IS NULL guard at all.
			_ = table.Select(e => Sql.Concat(e.Req, "-x")).ToList();
			db.LastQuery!.ShouldNotContain("CASE WHEN");
			db.LastQuery!.ShouldNotContain("IS NULL");

			// Mixed: only the nullable column is guarded; the literal and the non-nullable column are not.
			_ = table.Select(e => Sql.Concat(e.Req, "-", e.Opt1)).ToList();
			db.LastQuery!.ShouldContain("CASE WHEN");
			db.LastQuery!.ShouldContain("[Opt1] IS NULL");
			db.LastQuery!.ShouldNotContain("[Req] IS NULL");
			db.LastQuery!.ShouldNotContain("'-' IS NULL");

			// All operands nullable: every column guarded.
			_ = table.Select(e => Sql.Concat(e.Opt1, e.Opt2)).ToList();
			db.LastQuery!.ShouldContain("CASE WHEN");
			db.LastQuery!.ShouldContain("[Opt1] IS NULL");
			db.LastQuery!.ShouldContain("[Opt2] IS NULL");
		}

		[Test]
		public void Concat_FourArgs_Chain([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			var query =
				from   e in table
				where  string.Concat(e.Str1, " ", e.StrReq, "!") == "John Programmer!"
				select e.Id;

			AssertQuery(query);
		}

		[Test]
		public void Concat_MixedNumericAndString([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			var query =
				from   e in table
				where  string.Concat((object)e.Num, "-", e.StrReq) == "100-Programmer"
				select e.Id;

			AssertQuery(query);
		}

		// SQL Server and SQL CE are the reported providers. Oracle, SAP HANA, Sybase and Firebird 2.5 are named by the report
		// as having no boolean type either, and fail too. SQLite is the control.
		[ActiveIssue(6875, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Incorrect syntax near the keyword 'AS'",
			Details = "A comparison concatenated with a string in a projection is a syntax error; the assertions were not reached. Measured on SQL Server 2017, 2022 and 2025 (MS client); other versions and the System client were not measured")]
		[ActiveIssue(6875, Configuration = ProviderName.SqlCe, ErrorTypeName = "System.Data.SqlServerCe.SqlCeException", ErrorMessage = "There was an error parsing the query.{0}Token in error = =",
			Details = "A comparison concatenated with a string in a projection is a syntax error; the assertions were not reached. Measured on SqlCe")]
		[ActiveIssue(6875, Configuration = TestProvName.AllOracle21Minus, ErrorMessage = "ORA-00905: missing keyword",
			Details = "A comparison concatenated with a string in a projection is a syntax error; the assertions were not reached. Measured on Oracle 11, 12, 18, 19 and 21 Managed; the other clients were not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllOracle23, ErrorMessage = "ORA-02000: missing AS keyword",
			Details = "A comparison concatenated with a string in a projection is a syntax error; the assertions were not reached. Measured on Oracle 23 Managed; the other clients were not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllSapHana, ErrorMessage = "incorrect syntax near \"=\"",
			Details = "A comparison concatenated with a string in a projection is a syntax error; the assertions were not reached. Measured on the SAP HANA native client; ODBC was not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllSybase, ErrorMessage = "Incorrect syntax near '='",
			Details = "A comparison concatenated with a string in a projection is a syntax error; the assertions were not reached. Measured on Sybase Managed; the native client was not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllFirebirdLess3, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException", ErrorMessage = "SQL error code = -104{0}Token unknown",
			Details = "A comparison concatenated with a string in a projection is a syntax error; the assertions were not reached. Measured on Firebird 2.5")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6875")]
		public void ConcatComparisonResultWithString(
			[IncludeDataSources(true, TestProvName.AllSqlServer, ProviderName.SqlCe, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllSybase, TestProvName.AllFirebirdLess3, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				select new
				{
					p.ID,
					Text = p.FirstName + ":" + (p.ID == 2),
				};

			var result = query.ToList();

			result.Count.ShouldBe(Person.Count());

			// the text of a boolean value differs between providers, so only its consistency is checked
			var values = result
				.Select(r => new { r.ID, Value = r.Text.Split(':')[1] })
				.ToList();
			var matched = values
				.Single(r => r.ID == 2)
				.Value;
			var others = values
				.Where(r => r.ID != 2)
				.Select(r => r.Value)
				.Distinct()
				.ToList();

			others.Count.ShouldBe(1);
			matched.ShouldNotBeEmpty();
			matched.ShouldNotBe(others[0]);
		}

		// SQL Server and SQL CE are the reported providers. Oracle, SAP HANA, Sybase and Firebird 2.5 are named by the report
		// as having no boolean type either, and fail too. SQLite is the control.
		[ActiveIssue(6875, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Incorrect syntax near the keyword 'AS'",
			Details = "A comparison in a projected interpolated string is a syntax error; the assertions were not reached. Measured on SQL Server 2017, 2022 and 2025 (MS client); other versions and the System client were not measured")]
		[ActiveIssue(6875, Configuration = ProviderName.SqlCe, ErrorTypeName = "System.Data.SqlServerCe.SqlCeException", ErrorMessage = "There was an error parsing the query.{0}Token in error = =",
			Details = "A comparison in a projected interpolated string is a syntax error; the assertions were not reached. Measured on SqlCe")]
		[ActiveIssue(6875, Configuration = TestProvName.AllOracle21Minus, ErrorMessage = "ORA-00905: missing keyword",
			Details = "A comparison in a projected interpolated string is a syntax error; the assertions were not reached. Measured on Oracle 11, 12, 18, 19 and 21 Managed; the other clients were not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllOracle23, ErrorMessage = "ORA-02000: missing AS keyword",
			Details = "A comparison in a projected interpolated string is a syntax error; the assertions were not reached. Measured on Oracle 23 Managed; the other clients were not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllSapHana, ErrorMessage = "incorrect syntax near \"=\"",
			Details = "A comparison in a projected interpolated string is a syntax error; the assertions were not reached. Measured on the SAP HANA native client; ODBC was not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllSybase, ErrorMessage = "Incorrect syntax near '='",
			Details = "A comparison in a projected interpolated string is a syntax error; the assertions were not reached. Measured on Sybase Managed; the native client was not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllFirebirdLess3, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException", ErrorMessage = "SQL error code = -104{0}Token unknown",
			Details = "A comparison in a projected interpolated string is a syntax error; the assertions were not reached. Measured on Firebird 2.5")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6875")]
		public void InterpolatedComparisonResult(
			[IncludeDataSources(true, TestProvName.AllSqlServer, ProviderName.SqlCe, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllSybase, TestProvName.AllFirebirdLess3, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Person
				select new
				{
					p.ID,
					Text = $"{p.ID == 2}",
				};

			var result = query.ToList();

			result.Count.ShouldBe(Person.Count());

			// the text of a boolean value differs between providers, so only its consistency is checked
			var matched = result
				.Single(r => r.ID == 2)
				.Text;
			var others = result
				.Where(r => r.ID != 2)
				.Select(r => r.Text)
				.Distinct()
				.ToList();

			others.Count.ShouldBe(1);
			matched.ShouldNotBeEmpty();
			matched.ShouldNotBe(others[0]);
		}

		// SQL Server and SQL CE are the reported providers. Oracle, SAP HANA, Sybase and Firebird 2.5 are named by the report
		// as having no boolean type either, and fail too. SQLite is the control.
		[ActiveIssue(6875, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Incorrect syntax near the keyword 'AS'",
			Details = "A comparison concatenated with a string in a filter is a syntax error. Measured on SQL Server 2017, 2022 and 2025 (MS client); other versions and the System client were not measured")]
		[ActiveIssue(6875, Configuration = ProviderName.SqlCe, ErrorTypeName = "System.Data.SqlServerCe.SqlCeException", ErrorMessage = "There was an error parsing the query.{0}Token in error = =",
			Details = "A comparison concatenated with a string in a filter is a syntax error. Measured on SqlCe")]
		[ActiveIssue(6875, Configuration = TestProvName.AllOracle21Minus, ErrorMessage = "ORA-00905: missing keyword",
			Details = "A comparison concatenated with a string in a filter is a syntax error. Measured on Oracle 11, 12, 18, 19 and 21 Managed; the other clients were not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllOracle23, ErrorMessage = "ORA-02000: missing AS keyword",
			Details = "A comparison concatenated with a string in a filter is a syntax error. Measured on Oracle 23 Managed; the other clients were not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllSapHana, ErrorMessage = "incorrect syntax near \"=\"",
			Details = "A comparison concatenated with a string in a filter is a syntax error. Measured on the SAP HANA native client; ODBC was not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllSybase, ErrorMessage = "Incorrect syntax near '='",
			Details = "A comparison concatenated with a string in a filter is a syntax error. Measured on Sybase Managed; the native client was not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllFirebirdLess3, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException", ErrorMessage = "SQL error code = -104{0}Token unknown",
			Details = "A comparison concatenated with a string in a filter is a syntax error. Measured on Firebird 2.5")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6875")]
		public void ConcatComparisonResultInWhere(
			[IncludeDataSources(true, TestProvName.AllSqlServer, ProviderName.SqlCe, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllSybase, TestProvName.AllFirebirdLess3, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			// no person has ID 1000, so only the row with ID 2 differs, whatever text the provider gives a boolean
			var query =
				from p in db.Person
				where p.FirstName + ":" + (p.ID == 2) != p.FirstName + ":" + (p.ID == 1000)
				select p;

			AssertQuery(query);
		}

		// SQL Server and SQL CE are the reported providers. Oracle, SAP HANA, Sybase and Firebird 2.5 are named by the report
		// as having no boolean type either; the first three fail too, Firebird 2.5 runs this query. SQLite is the control.
		[ActiveIssue(6875, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Incorrect syntax near the keyword 'AS'",
			Details = "ToString() of a comparison in a filter is a syntax error. Measured on SQL Server 2017, 2022 and 2025 (MS client); other versions and the System client were not measured")]
		[ActiveIssue(6875, Configuration = ProviderName.SqlCe, ErrorTypeName = "System.Data.SqlServerCe.SqlCeException", ErrorMessage = "There was an error parsing the query.{0}Token in error = =",
			Details = "ToString() of a comparison in a filter is a syntax error. Measured on SqlCe")]
		[ActiveIssue(6875, Configuration = TestProvName.AllOracle21Minus, ErrorMessage = "ORA-00905: missing keyword",
			Details = "ToString() of a comparison in a filter is a syntax error. Measured on Oracle 11, 12, 18, 19 and 21 Managed; the other clients were not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllOracle23, ErrorMessage = "ORA-02000: missing AS keyword",
			Details = "ToString() of a comparison in a filter is a syntax error. Measured on Oracle 23 Managed; the other clients were not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllSapHana, ErrorMessage = "incorrect syntax near \"=\"",
			Details = "ToString() of a comparison in a filter is a syntax error. Measured on the SAP HANA native client; ODBC was not measured")]
		[ActiveIssue(6875, Configuration = TestProvName.AllSybase, ErrorMessage = "Incorrect syntax near '='",
			Details = "ToString() of a comparison in a filter is a syntax error. Measured on Sybase Managed; the native client was not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6875")]
		public void ComparisonResultToStringInWhere(
			[IncludeDataSources(true, TestProvName.AllSqlServer, ProviderName.SqlCe, TestProvName.AllOracle, TestProvName.AllSapHana, TestProvName.AllSybase, TestProvName.AllFirebirdLess3, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			// no person has ID 1000, so only the row with ID 2 differs, whatever text the provider gives a boolean
			var query =
				from p in db.Person
				where (p.ID == 2).ToString() != (p.ID == 1000).ToString()
				select p;

			AssertQuery(query);
		}

		[Test]
		public void Concat_InSelectProjection_ReturnsValue([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			var query =
				from    e in table
				orderby e.Id
				select  string.Concat(e.Str1, "/", e.StrReq);

			AssertQuery(query);
		}

		[Test]
		public void Concat_InOrderBy_GeneratesValidSql([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			var query =
				from    e in table
				orderby string.Concat(e.StrReq, "X")
				select  e.Id;

			AssertQuery(query);
		}

		[Test]
		public void Concat_StringArray_FromArrayLiteral([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			var query =
				from   e in table
				where  string.Concat(new[] { e.StrReq, " ", "I" }) == "Programmer I"
				select e.Id;

			AssertQuery(query);
		}

		[Table("ConcatGroupedEntity")]
		sealed class ConcatGroupedEntity
		{
			[PrimaryKey]          public int     PK    { get; set; }
			[Column]              public int     GrpId { get; set; }
			[Column,    Nullable] public string? Value { get; set; }
		}

		static readonly ConcatGroupedEntity[] GroupedData =
		{
			new() { PK = 1, GrpId = 1, Value = "A" },
			new() { PK = 2, GrpId = 1, Value = "B" },
			new() { PK = 3, GrpId = 2, Value = "C" },
			new() { PK = 4, GrpId = 2, Value = null },
			new() { PK = 5, GrpId = 3, Value = "E" },
		};

		[Test]
		public void Concat_OverGrouping_EmitsAggregate([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(GroupedData);

			var query =
				from g in table.GroupBy(e => e.GrpId)
				orderby g.Key
				select new
				{
					Id    = g.Key,
					Value = string.Concat(g.OrderBy(x => x.PK).Select(x => x.Value)),
				};

			AssertQuery(query);
		}

		[Table("ConcatGroupedTypedEntity")]
		sealed class ConcatGroupedTypedEntity
		{
			[PrimaryKey] public int  PK    { get; set; }
			[Column]     public int  GrpId { get; set; }
			[Column]     public Guid GuidV { get; set; }
			[Column]     public int  IntV  { get; set; }
		}

		static readonly ConcatGroupedTypedEntity[] GroupedTypedData =
		{
			new() { PK = 1, GrpId = 1, GuidV = Tests.TestData.Guid1, IntV = 10 },
			new() { PK = 2, GrpId = 1, GuidV = Tests.TestData.Guid2, IntV = 20 },
			new() { PK = 3, GrpId = 2, GuidV = Tests.TestData.Guid3, IntV = 30 },
			new() { PK = 4, GrpId = 2, GuidV = Tests.TestData.Guid4, IntV = 40 },
			new() { PK = 5, GrpId = 3, GuidV = Tests.TestData.Guid5, IntV = 50 },
		};

		// `string.Concat(g.Select(x => x.GuidCol))` — aggregate-over-grouping where the
		// projection is a non-string column. The base CONCAT_WS / LISTAGG / STRING_AGG path
		// translates raw column references; without per-element ToString rewriting a Guid
		// column produces binary representation on SQLite, hex on Oracle, etc. The fix
		// (ConfigureAggregate.TransformValue(ConvertOperandToString) on each provider) routes
		// each Guid through GuidMemberTranslator → Lower(UUID_TO_CHAR(...)) / hex-and-substr.
		[Test]
		public void Concat_OverGrouping_GuidColumn_EmitsToString([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(GroupedTypedData);

			var query =
				from g in table.GroupBy(e => e.GrpId)
				orderby g.Key
				select new
				{
					Id    = g.Key,
					Value = string.Concat(g.OrderBy(x => x.PK).Select(x => x.GuidV)),
				};

			AssertQuery(query);
		}

		[Test]
		public void Concat_OverGrouping_IntColumn_EmitsToString([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(GroupedTypedData);

			var query =
				from g in table.GroupBy(e => e.GrpId)
				orderby g.Key
				select new
				{
					Id    = g.Key,
					Value = string.Concat(g.OrderBy(x => x.PK).Select(x => x.IntV)),
				};

			AssertQuery(query);
		}

		[Test]
		public void Concat_OverGrouping_FiltersNullValues([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(GroupedData);

			var query =
				from g in table.GroupBy(e => e.GrpId)
				orderby g.Key
				select new
				{
					Id    = g.Key,
					Value = string.Concat(g.OrderBy(x => x.PK).Select(x => x.Value).Where(x => x != null)),
				};

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2, TestProvName.AllOracle11], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test]
		public void Concat_OverGrouping_DistinctNullableValues([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(GroupedData);

			var query =
				from g in table.GroupBy(e => e.GrpId)
				orderby g.Key
				select new
				{
					Id    = g.Key,
					Value = string.Concat(g.Select(x => x.Value).Where(x => x != null).Distinct().OrderBy(x => x)),
				};

			AssertQuery(query);
		}

		[Test]
		public void Concat_AggregateExecute_OverWholeTable([DataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(GroupedData);

			var actual   = table.AggregateExecute(e => string.Concat(e.OrderBy(x => x.PK).Select(x => x.Value)));
			var expected = string.Concat(GroupedData.OrderBy(x => x.PK).Select(x => x.Value));

			actual.ShouldBe(expected);
		}

		[Test]
		public void Concat_AggregateExecute_NullableFiltered([DataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(GroupedData);

			var actual   = table.AggregateExecute(e => string.Concat(e.OrderBy(x => x.PK).Select(x => x.Value).Where(x => x != null)));
			var expected = string.Concat(GroupedData.OrderBy(x => x.PK).Select(x => x.Value).Where(x => x != null));

			actual.ShouldBe(expected);
		}

		[Test]
		public async Task Concat_AggregateExecute_NullableFilteredAsync([DataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(GroupedData);

			var actual   = await table.AggregateExecuteAsync(e => string.Concat(e.OrderBy(x => x.PK).Select(x => x.Value).Where(x => x != null)));
			var expected = string.Concat(GroupedData.OrderBy(x => x.PK).Select(x => x.Value).Where(x => x != null));

			actual.ShouldBe(expected);
		}

		[Test]
		public void Concat_AggregateExecute_OuterFilter([DataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(GroupedData);

			var actual   = table.AggregateExecute(e => string.Concat(e.OrderBy(x => x.PK).Where(x => x.Value != null).Select(x => x.Value)));
			var expected = string.Concat(GroupedData.OrderBy(x => x.PK).Where(x => x.Value != null).Select(x => x.Value));

			actual.ShouldBe(expected);
		}

		// MySQL 8+ (incl. MySQL 9) supports the `.Take(2)`-over-grouping shape via a derived
		// table; only MySQL 5.7 and MariaDB still hit Error_OUTER_Joins, so scope the throws
		// list to AllMySql57 (not AllMySql) — CI on MySQL 9 was tripping "expected exception
		// not thrown" otherwise.
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllDB2, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllClickHouse],                                                                      ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void Concat_OverGroupingWithTake([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(GroupedData);

			var query = from t in table
				group t by t.GrpId
				into g
				select new
				{
					Id    = g.Key,
					Value = string.Concat(g.OrderBy(x => x.PK).Select(x => x.Value).Take(2)),
				}
				into s
				orderby s.Id
				select s;

			AssertQuery(query);
		}

		[Test]
		public void Concat_AggregateArrayPerRow([DataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					t.Id,
					Aggregated = Sql.AsSql(string.Concat(new[] { t.Str1, t.Str2, t.StrReq })),
				};

			AssertQuery(query);
		}

		[Test]
		public void Concat_AggregateArrayPerRow_NotNull([DataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(TestData);

			var query =
				from t in table
				orderby t.Id
				select new
				{
					t.Id,
					NotNull = Sql.AsSql(string.Concat(new[] { t.Str1, t.Str2, t.StrReq }.Where(x => x != null))),
				};

			AssertQuery(query);
		}

		[Table("ConcatParent")]
		sealed class ConcatParent
		{
			[PrimaryKey]          public int     Id   { get; set; }
			[Column]              public string  Name { get; set; } = string.Empty;

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ConcatChild.ParentId), CanBeNull = true)]
			public List<ConcatChild> Children { get; set; } = null!;
		}

		[Table("ConcatChild")]
		sealed class ConcatChild
		{
			[PrimaryKey]          public int     Id       { get; set; }
			[Column]              public int     ParentId { get; set; }
			[Column,    Nullable] public string? Value    { get; set; }
		}

		static readonly ConcatParent[] ParentData =
		{
			new() { Id = 1, Name = "P1" },
			new() { Id = 2, Name = "P2" },
		};

		static readonly ConcatChild[] ChildData =
		{
			new() { Id = 1, ParentId = 1, Value = "A" },
			new() { Id = 2, ParentId = 1, Value = "B" },
			new() { Id = 3, ParentId = 2, Value = null },
			new() { Id = 4, ParentId = 2, Value = "C" },
		};

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void Concat_AssociationSubquery([DataSources(TestProvName.AllNativeAccess, TestProvName.AllSqlServer2016Minus, ProviderName.SqlCe, TestProvName.AllInformix, TestProvName.AllSybase)] string context)
		{
			using var db          = GetDataContext(context);
			using var parentTable = db.CreateLocalTable(ParentData);
			using var childTable  = db.CreateLocalTable(ChildData);

			var query =
				from p in parentTable.LoadWith(x => x.Children)
				orderby p.Id
				select new
				{
					p.Id,
					Children = string.Concat(p.Children.OrderBy(c => c.Id).Select(c => c.Value)),
				};

			AssertQuery(query);
		}

		sealed class StringConcatNullEntity
		{
			[PrimaryKey] public int     ID     { get; set; }
			public string? Value1 { get; set; }
			public string? Value2 { get; set; }
		}

		sealed class StringConcatIntGuidNullEntity
		{
			public int     ID     { get; set; }
			public string? Value1 { get; set; }
			public int?    Value2 { get; set; }
			public Guid?   Value3 { get; set; }
		}

		[Test]
		public void Concat_BinaryAddOperator_StringString_NullableArgs([DataSources] string context, [Values] bool value1Nullable, [Values] bool value2Nullable)
		{
			// Sybase ASE treats the `''` literal as a single-space CHAR(1), so `Coalesce(NULL, '')`
			// evaluates to `' '` rather than an empty string — every null operand contributes a
			// stray leading/trailing space, diverging from C# `string.Concat` semantics. Skip
			// whenever any column is nullable; only the no-null cell is testable on Sybase.
			// Documented in SAP / Sybase ASE Transact-SQL Users Guide 16.0 → "Empty Strings"
			// (https://infocenter.sybase.com/help/topic/com.sybase.infocenter.dc32300.1600/doc/html/san1390612112590.html).
			if ((value1Nullable || value2Nullable) && context.IsAnyOf(TestProvName.AllSybase))
				Assert.Ignore("Sybase ASE pads `Coalesce(NULL, '')` to a single space — diverges from C# string.Concat for any nullable operand.");

			var data = new[]
				{
					new StringConcatNullEntity { ID = 1, Value1 = "A1", Value2 = "A2" },
					new StringConcatNullEntity { ID = 2, Value1 = null, Value2 = "B2" },
					new StringConcatNullEntity { ID = 3, Value1 = "C1", Value2 = null },
					new StringConcatNullEntity { ID = 4, Value1 = null, Value2 = null }
				}
				.Where(t => (value1Nullable || t.Value1 != null) && (value2Nullable || t.Value2 != null))
				.ToArray();

			var fb = new FluentMappingBuilder();
			fb.Entity<StringConcatNullEntity>()
				.Property(t => t.ID)    .IsPrimaryKey()
				.Property(t => t.Value1).HasDataType(DataType.NVarChar).HasLength(50).IsNullable(value1Nullable)
				.Property(t => t.Value2).HasDataType(DataType.NVarChar).HasLength(50).IsNullable(value2Nullable);
			var ms = fb.Build().MappingSchema;

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(data);

			var query = table.OrderBy(t => t.ID).Select(t => t.Value1 + t.Value2);

			AssertQuery(query);
		}

		[Test]
		public void Concat_BinaryAddOperator_StringIntGuid_NullableArgs([DataSources] string context, [Values] bool value1Nullable, [Values] bool value2Nullable)
		{
			if ((value1Nullable || value2Nullable) && context.IsAnyOf(TestProvName.AllSybase))
				Assert.Ignore("Sybase ASE pads `Coalesce(NULL, '')` to a single space — diverges from C# string.Concat for any nullable operand.");

			var data = new[]
				{
					new StringConcatIntGuidNullEntity { ID = 1, Value1 = "A",  Value2 = 1,    Value3 = Tests.TestData.Guid1 },
					new StringConcatIntGuidNullEntity { ID = 2, Value1 = null, Value2 = 2,    Value3 = Tests.TestData.Guid2 },
					new StringConcatIntGuidNullEntity { ID = 3, Value1 = "C",  Value2 = null, Value3 = null         },
					new StringConcatIntGuidNullEntity { ID = 4, Value1 = null, Value2 = null, Value3 = null         }
				}
				.Where(t => (value1Nullable || t.Value1 != null) && (value2Nullable || (t.Value2 != null && t.Value3 != null)))
				.ToArray();

			var fb = new FluentMappingBuilder();
			fb.Entity<StringConcatIntGuidNullEntity>()
				.Property(t => t.ID)    .IsPrimaryKey()
				.Property(t => t.Value1).HasDataType(DataType.NVarChar).HasLength(50).IsNullable(value1Nullable)
				.Property(t => t.Value2).IsNullable(value2Nullable)
				.Property(t => t.Value3).IsNullable(value2Nullable);
			var ms = fb.Build().MappingSchema;

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(data);

			// chained binary `+` mixes string, int? and Guid?; left-fold builds (string + int?) + Guid?.
			var query = table.OrderBy(t => t.ID).Select(t => t.Value1 + t.Value2 + t.Value3);

			AssertQuery(query);
		}

		[Test]
		public void Concat_StringConcat_TwoArgs_NullableArgs([DataSources] string context, [Values] bool value1Nullable, [Values] bool value2Nullable)
		{
			if ((value1Nullable || value2Nullable) && context.IsAnyOf(TestProvName.AllSybase))
				Assert.Ignore("Sybase ASE pads `Coalesce(NULL, '')` to a single space — diverges from C# string.Concat for any nullable operand.");

			var data = new[]
				{
					new StringConcatNullEntity { ID = 1, Value1 = "A1", Value2 = "A2" },
					new StringConcatNullEntity { ID = 2, Value1 = null, Value2 = "B2" },
					new StringConcatNullEntity { ID = 3, Value1 = "C1", Value2 = null },
					new StringConcatNullEntity { ID = 4, Value1 = null, Value2 = null }
				}
				.Where(t => (value1Nullable || t.Value1 != null) && (value2Nullable || t.Value2 != null))
				.ToArray();

			var fb = new FluentMappingBuilder();
			fb.Entity<StringConcatNullEntity>()
				.Property(t => t.ID)    .IsPrimaryKey()
				.Property(t => t.Value1).HasDataType(DataType.NVarChar).HasLength(50).IsNullable(value1Nullable)
				.Property(t => t.Value2).HasDataType(DataType.NVarChar).HasLength(50).IsNullable(value2Nullable);
			var ms = fb.Build().MappingSchema;

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(data);

			var query = table.OrderBy(t => t.ID).Select(t => string.Concat(t.Value1, t.Value2));

			AssertQuery(query);
		}

		sealed class StringConcatThreeNullEntity
		{
			public int     ID     { get; set; }
			public string? Value1 { get; set; }
			public string? Value2 { get; set; }
			public string? Value3 { get; set; }
		}

		[Test]
		public void Concat_StringConcat_ThreeArgs_NullableArgs([DataSources] string context, [Values] bool value1Nullable, [Values] bool value2Nullable, [Values] bool value3Nullable)
		{
			if ((value1Nullable || value2Nullable || value3Nullable) && context.IsAnyOf(TestProvName.AllSybase))
				Assert.Ignore("Sybase ASE pads `Coalesce(NULL, '')` to a single space — diverges from C# string.Concat for any nullable operand.");

			var data = new[]
				{
					new StringConcatThreeNullEntity { ID = 1, Value1 = "A1", Value2 = "A2", Value3 = "A3" },
					new StringConcatThreeNullEntity { ID = 2, Value1 = null, Value2 = "B2", Value3 = "B3" },
					new StringConcatThreeNullEntity { ID = 3, Value1 = "C1", Value2 = null, Value3 = "C3" },
					new StringConcatThreeNullEntity { ID = 4, Value1 = "D1", Value2 = "D2", Value3 = null },
					new StringConcatThreeNullEntity { ID = 5, Value1 = null, Value2 = null, Value3 = null }
				}
				.Where(t => (value1Nullable || t.Value1 != null)
				         && (value2Nullable || t.Value2 != null)
				         && (value3Nullable || t.Value3 != null))
				.ToArray();

			var fb = new FluentMappingBuilder();
			fb.Entity<StringConcatThreeNullEntity>()
				.Property(t => t.ID)    .IsPrimaryKey()
				.Property(t => t.Value1).HasDataType(DataType.NVarChar).HasLength(50).IsNullable(value1Nullable)
				.Property(t => t.Value2).HasDataType(DataType.NVarChar).HasLength(50).IsNullable(value2Nullable)
				.Property(t => t.Value3).HasDataType(DataType.NVarChar).HasLength(50).IsNullable(value3Nullable);
			var ms = fb.Build().MappingSchema;

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(data);

			var query = table.OrderBy(t => t.ID).Select(t => string.Concat(t.Value1, t.Value2, t.Value3));

			AssertQuery(query);
		}

		[Test]
		public void Concat_StringConcat_StringIntGuidObjectArgs_NullableArgs([DataSources] string context, [Values] bool value1Nullable, [Values] bool value2Nullable)
		{
			if ((value1Nullable || value2Nullable) && context.IsAnyOf(TestProvName.AllSybase))
				Assert.Ignore("Sybase ASE pads `Coalesce(NULL, '')` to a single space — diverges from C# string.Concat for any nullable operand.");

			var data = new[]
				{
					new StringConcatIntGuidNullEntity { ID = 1, Value1 = "A",  Value2 = 1,    Value3 = Tests.TestData.Guid1 },
					new StringConcatIntGuidNullEntity { ID = 2, Value1 = null, Value2 = 2,    Value3 = Tests.TestData.Guid2 },
					new StringConcatIntGuidNullEntity { ID = 3, Value1 = "C",  Value2 = null, Value3 = null         },
					new StringConcatIntGuidNullEntity { ID = 4, Value1 = null, Value2 = null, Value3 = null         }
				}
				.Where(t => (value1Nullable || t.Value1 != null) && (value2Nullable || (t.Value2 != null && t.Value3 != null)))
				.ToArray();

			var fb = new FluentMappingBuilder();
			fb.Entity<StringConcatIntGuidNullEntity>()
				.Property(t => t.ID)    .IsPrimaryKey()
				.Property(t => t.Value1).HasDataType(DataType.NVarChar).HasLength(50).IsNullable(value1Nullable)
				.Property(t => t.Value2).IsNullable(value2Nullable)
				.Property(t => t.Value3).IsNullable(value2Nullable);
			var ms = fb.Build().MappingSchema;

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(data);

			// string.Concat(object, object, object) — boxes int? and Guid? into object; uses the (object, object, object) overload.
			var query = table.OrderBy(t => t.ID).Select(t => string.Concat((object?)t.Value1, (object?)t.Value2, (object?)t.Value3));

			AssertQuery(query);
		}

		// Non-translatable client-only helper. Used in the partial-translation tests to force the
		// translator to bail out so the framework can partition the projection into a server-side
		// fragment + client-side post-processing step.
		static string? PartialTranslation_LocalHelper(string? value)
		{
			return value?.ToUpperInvariant();
		}

		// Regression: `string + nonTranslatableLetBound` (LengthFromNonTranslatable shape, co-located).
		// Exercises the binary `+` path: TranslateBinaryStringConcat → string.Concat method-call
		// dispatch → `TranslateConcat` arg loop → on the non-translatable operand, the
		// `TranslationFlags.Expression` bail-out returns null → `HandleBinaryMath` partitions.
		[Test]
		public void Concat_BinaryAdd_PartialTranslation_LetBoundNonTranslatable([DataSources] string context)
		{
			var data = new[]
				{
					new StringConcatNullEntity { ID = 1, Value1 = "alpha", Value2 = "x"  },
					new StringConcatNullEntity { ID = 2, Value1 = "beta",  Value2 = null },
				};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				let local = PartialTranslation_LocalHelper(t.Value1)
				orderby t.ID
				select "[" + local + "]";

			AssertQuery(query);
		}

		// Regression: `string.Join(separator, nonTranslatable, …)` — exercises the array-overload
		// path through ConfigureConcatWs / ConfigureConcatWsEmulation (also opted in to
		// `IsServerSideOnly(false)`). Same flow as Sql.Concat: builder bails out on the
		// non-translatable operand in Expression mode → framework partitions → BCL string.Join
		// runs client-side via EagerLoading.
		[Test]
		public void StringJoin_PartialTranslation_LetBoundNonTranslatable([DataSources] string context)
		{
			var data = new[]
				{
					new StringConcatNullEntity { ID = 1, Value1 = "alpha", Value2 = "x"  },
					new StringConcatNullEntity { ID = 2, Value1 = "beta",  Value2 = null },
					new StringConcatNullEntity { ID = 3, Value1 = null,    Value2 = "y"  },
				};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			var query =
				from t in table
				let local = PartialTranslation_LocalHelper(t.Value1)
				orderby t.ID
				select string.Join(", ", new[] { t.Value1, local, t.Value2 });

			AssertQuery(query);
		}

		sealed class StringConcatTypedEntity
		{
			[PrimaryKey] public int Id { get; set; }
			[Column(DataType = DataType.VarChar,  Length = 10, CanBeNull = true)]  public string? VarCharTextNullable  { get; set; }
			[Column(DataType = DataType.VarChar,  Length = 10, CanBeNull = false)] public string  VarCharText          { get; set; } = default!;
			[Column(DataType = DataType.NVarChar, Length = 10, CanBeNull = true)]  public string? NVarCharTextNullable { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 10, CanBeNull = false)] public string  NVarCharText         { get; set; } = default!;
		}

		// Ported from #5442 commit 7b44e8a9. Exercises C# binary `+` and string-interpolation
		// (`$"…"`) over VarChar / NVarChar columns with Unicode literals across all providers.
		// Catches per-provider literal-encoding traps and confirms `$"…"` and `+` produce
		// identical results after the PR's string-concat refactor.
		[Test]
		public void TestStringConcatenation([DataSources(TestProvName.AllInformix)] string context)
		{
			// Sybase ASE pads Coalesce(NULL, '') to a single space — for any nullable source
			// the SQL output has one extra space vs C# string.Concat semantics. Sybase also
			// pads empty (non-NULL) VARCHAR to a single space on retrieval.
			var emptyOnNull = context.IsAnyOf(TestProvName.AllSybase) ? " " : "";

			// Oracle treats '' as NULL; inserting "" into a NOT NULL VARCHAR2 column raises
			// ORA-01400. Use a single space on Oracle and adjust the row[0] expectations
			// accordingly. Sybase also returns a single space for empty (non-NULL) VARCHAR.
			var insertEmpty = context.IsAnyOf(TestProvName.AllOracle) ? " " : "";
			var emptyValue  = context.IsAnyOf(TestProvName.AllOracle, TestProvName.AllSybase) ? " " : "";

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<StringConcatTypedEntity>(
			[
				new() { Id = 1, VarCharText = insertEmpty, NVarCharText = insertEmpty },
				new() { Id = 2, VarCharTextNullable = "test1", VarCharText = "test2", NVarCharTextNullable = "тест3", NVarCharText = "тест4" },
			]);

			// Sql.AsSql wrap enforces server-side translation — if linq2db falls back
			// to client-side concat the call throws, instead of silently re-computing
			// the projection in .NET and passing this test on a hand-coded result.
			var res = tb.OrderBy(r => r.Id)
				.Select(r => new
				{
					r.Id,
					Text1  = Sql.AsSql("Element " + r.VarCharTextNullable  + " Text1"),
					Text2  = Sql.AsSql("Element " + r.VarCharText          + " Text2"),
					Text3  = Sql.AsSql("Element " + r.NVarCharTextNullable + " Text3"),
					Text4  = Sql.AsSql("Element " + r.NVarCharText         + " Text4"),
					Text11 = Sql.AsSql($"Element {r.VarCharTextNullable} Text11"),
					Text12 = Sql.AsSql($"Element {r.VarCharText} Text12"),
					Text13 = Sql.AsSql($"Element {r.NVarCharTextNullable} Text13"),
					Text14 = Sql.AsSql($"Element {r.NVarCharText} Text14"),
				})
				.ToArray();

			res[0].Text1 .ShouldBe("Element " + emptyOnNull + " Text1");
			res[0].Text2 .ShouldBe("Element " + emptyValue + " Text2");
			res[0].Text3 .ShouldBe("Element " + emptyOnNull + " Text3");
			res[0].Text4 .ShouldBe("Element " + emptyValue + " Text4");
			res[0].Text11.ShouldBe("Element " + emptyOnNull + " Text11");
			res[0].Text12.ShouldBe("Element " + emptyValue + " Text12");
			res[0].Text13.ShouldBe("Element " + emptyOnNull + " Text13");
			res[0].Text14.ShouldBe("Element " + emptyValue + " Text14");

			res[1].Text1 .ShouldBe("Element test1 Text1");
			res[1].Text2 .ShouldBe("Element test2 Text2");
			res[1].Text3 .ShouldBe("Element тест3 Text3");
			res[1].Text4 .ShouldBe("Element тест4 Text4");
			res[1].Text11.ShouldBe("Element test1 Text11");
			res[1].Text12.ShouldBe("Element test2 Text12");
			res[1].Text13.ShouldBe("Element тест3 Text13");
			res[1].Text14.ShouldBe("Element тест4 Text14");
		}

		#region Concat fragments beside a VarChar column

		[Table]
		sealed class ConcatProduct
		{
			[PrimaryKey]                                                           public int    Id    { get; set; }
			[Column(DataType = DataType.VarChar,  Length = 20, CanBeNull = false)] public string Sku   { get; set; } = default!;
			[Column(DataType = DataType.NVarChar, Length = 40, CanBeNull = false)] public string Title { get; set; } = default!;
		}

		static readonly ConcatProduct[] ConcatProductData =
		[
			new() { Id = 1, Sku = "A-100",   Title = "A-100Жук" },
			new() { Id = 2, Sku = "B-200",   Title = "B-200"    },
			new() { Id = 3, Sku = "A-100-X", Title = "A-100-X"  },
		];

		// Informix.DB2: the CI container's code page rejects the Cyrillic seed values at insert time.
		// Access: the concatenation loops (#6193) and grows the expression past a gigabyte, enough to run the 32-bit test
		// host out of memory, so it is not run there rather than gated.
		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ConcatParameterBesideVarCharKeepsUnicode([DataSources(TestProvName.AllInformix, TestProvName.AllAccess)] string context)
		{
			var suffix = "Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var query = table
				.Select(p => new
				{
					p.Id,
					Tail   = Sql.AsSql(p.Sku + suffix),
					Framed = Sql.AsSql(suffix + p.Sku + suffix),
					Call   = Sql.AsSql(string.Concat(p.Sku, suffix)),
				});

			AssertQuery(query);
		}

		[Test]
		public void ConcatLiteralBesideVarCharKeepsUnicode([DataSources(TestProvName.AllInformix, TestProvName.AllNativeAccess)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var query = table
				.Select(p => new
				{
					p.Id,
					Caption = Sql.AsSql("Артикул " + p.Sku),
				});

			AssertQuery(query);
		}

		[Test]
		public void ConcatParameterBesideNVarCharKeepsColumnType([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			var suffix = "Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var query = table
				.Select(p => new
				{
					p.Id,
					Tail = Sql.AsSql(p.Title + suffix),
				});

			AssertQuery(query);

			GetCurrentBaselines()
				.ShouldContain("DECLARE @suffix NVarChar(40)");
		}

		[Test]
		public void ConcatParameterBesideLaterNVarCharKeepsColumnType([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			var suffix = "Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var query = table
				.Select(p => new
				{
					p.Id,
					Label = Sql.AsSql(string.Concat(p.Sku, suffix, p.Title)),
				});

			AssertQuery(query);

			GetCurrentBaselines()
				.ShouldContain("DECLARE @suffix NVarChar(40)");
		}

		[Test]
		public void ConcatWithNVarCharTypesComparedParameter([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			var key = "A-100A-100Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var query = table
				.Where(p => p.Sku + p.Title == key)
				.Select(p => p.Id);

			AssertQuery(query);

			GetCurrentBaselines()
				.ShouldContain("DECLARE @key NVarChar(40)");
		}

		[Test]
		public void ConcatWithNVarCharMatchesComparedParameter([DataSources(TestProvName.AllInformix)] string context)
		{
			var key = "A-100A-100Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var query = table
				.Where(p => p.Sku + p.Title == key)
				.Select(p => p.Id);

			AssertQuery(query);
		}

		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ConcatParameterTakesComparedColumnType([DataSources(TestProvName.AllInformix, TestProvName.AllAccess)] string context)
		{
			var suffix = "Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var query = table
				.Where(p => p.Title == p.Sku + suffix)
				.Select(p => p.Id);

			AssertQuery(query);
		}

		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ConcatOnLeftParameterTakesComparedColumnType([DataSources(TestProvName.AllInformix, TestProvName.AllAccess)] string context)
		{
			var suffix = "Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var query = table
				.Where(p => p.Sku + suffix == p.Title)
				.Select(p => p.Id);

			AssertQuery(query);
		}

		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ConcatInListKeepsUnicode([DataSources(TestProvName.AllInformix, TestProvName.AllAccess)] string context)
		{
			var suffix = "Жук";
			var titles = new[] { "A-100Щит", "B-200Жук" };

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var query = table
				.Where(p => titles.Contains(p.Sku + suffix))
				.Select(p => p.Id);

			AssertQuery(query);
		}

		[Test]
		public void ConcatParameterInJoinKeepsComparedColumnType([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			var keySuffix = "-X";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var query =
				from a in table
				from b in table
				where b.Sku == a.Sku + keySuffix
				select new { A = a.Id, B = b.Id };

			AssertQuery(query);

			// An nvarchar parameter would turn the key comparison into nvarchar and convert the indexed column.
			GetCurrentBaselines()
				.ShouldContain("DECLARE @keySuffix VarChar");
		}

		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ConcatProjectionContainsKeepsUnicode([DataSources(TestProvName.AllInformix, TestProvName.AllAccess)] string context)
		{
			var suffix = "Жук";
			var hit    = "A-100Жук";
			var miss   = "A-100Щит";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var concatenated = table
				.Select(p => p.Sku + suffix);

			concatenated
				.Contains(hit)
				.ShouldBeTrue();

			concatenated
				.Contains(miss)
				.ShouldBeFalse();
		}

		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ConcatInlineInListKeepsUnicode([DataSources(TestProvName.AllInformix, TestProvName.AllAccess)] string context)
		{
			var suffix = "Жук";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);

			var literals = table
				.Where(p => new[] { "A-100Жук", "B-200Щит" }.Contains(p.Sku + suffix))
				.Select(p => p.Id);

			AssertQuery(literals);

			var withColumn = table
				.Where(p => new[] { p.Title, "B-200Жук" }.Contains(p.Sku + suffix))
				.Select(p => p.Id);

			AssertQuery(withColumn);
		}

		[Table]
		sealed class LongVarCharRow
		{
			[PrimaryKey]                                                            public int    Id    { get; set; }
			[Column(DataType = DataType.VarChar, Length = 8000, CanBeNull = false)] public string Notes { get; set; } = default!;
		}

		[Table]
		sealed class LongVarCharKeyRow
		{
			[PrimaryKey]                                                            public int    Id    { get; set; }
			[Column(DataType = DataType.VarChar, Length = 8000, CanBeNull = false)] public string Notes { get; set; } = default!;
			[Column(DataType = DataType.VarChar, Length = 20,   CanBeNull = false)] public string Sku   { get; set; } = default!;
		}

		// A nested concatenation of VarChar operands is not Unicode, so the long VarChar beside it is not widened to
		// nvarchar(max), which would turn the comparison with the VarChar key into nvarchar.
		[Test]
		public void NestedVarCharConcatIsNotWidened([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new LongVarCharKeyRow { Id = 1, Notes = "A", Sku = "B" } });

			var count = table
				.Count(r => string.Concat(r.Notes, string.Concat(r.Sku, r.Sku)) == r.Sku);

			count.ShouldBe(0);

			GetCurrentBaselines()
				.ShouldNotContain("NVarChar(Max)");
		}

		// The same holds for a VarChar concatenation reached through a subquery column.
		[Test]
		public void SubqueryVarCharConcatIsNotWidened([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new LongVarCharKeyRow { Id = 1, Notes = "A", Sku = "B" } });

			var count = table
				.Select(r => new { r.Notes, r.Sku, Twice = r.Sku + r.Sku })
				.Distinct()
				.Take(10)
				.Count(r => r.Notes + r.Twice == r.Sku);

			count.ShouldBe(0);

			GetCurrentBaselines()
				.ShouldNotContain("NVarChar(Max)");
		}

		// A long VarChar inside a nested concatenation beside an NVarChar column keeps its length.
		[Test]
		public void NestedLongVarCharBesideNVarCharKeepsLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatProductData);
			using var notes = db.CreateLocalTable(new[] { new LongVarCharKeyRow { Id = 1, Notes = new string('a', 6000), Sku = "S" } });

			var query =
				from p in table
				from n in notes
				where p.Id == 1
				select Sql.AsSql(string.Concat(p.Title, string.Concat(n.Notes, n.Sku)));

			query
				.Single()
				.Length
				.ShouldBe(8 + 6000 + 1);
		}

		// varchar(8000) + nvarchar(4000) is nvarchar(4000) on SQL Server, so a default-typed parameter would cut the value.
		[Test]
		public void ConcatParameterBesideLongVarCharKeepsLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var suffix = "x";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new LongVarCharRow { Id = 1, Notes = new string('a', 6000) } });

			var value = table
				.Select(t => Sql.AsSql(t.Notes + suffix))
				.Single();

			value.Length.ShouldBe(6001);
		}

		[Table]
		sealed class SplitVarCharRow
		{
			[PrimaryKey]                                                             public int    Id    { get; set; }
			[Column(DataType = DataType.VarChar,  Length = 4000, CanBeNull = false)] public string Full  { get; set; } = default!;
			[Column(DataType = DataType.VarChar,  Length = 3000, CanBeNull = false)] public string Left  { get; set; } = default!;
			[Column(DataType = DataType.VarChar,  Length = 3000, CanBeNull = false)] public string Right { get; set; } = default!;
			[Column(DataType = DataType.VarChar,  Length = 8000, CanBeNull = false)] public string Notes { get; set; } = default!;
			[Column(DataType = DataType.VarChar,  Length = 20,   CanBeNull = false)] public string Sku   { get; set; } = default!;
			[Column(DataType = DataType.NVarChar, Length = 40,   CanBeNull = false)] public string Title { get; set; } = default!;
			[Column]                                                                 public bool   Flag  { get; set; }
		}

		static readonly SplitVarCharRow[] SplitVarCharData =
		[
			new()
			{
				Id    = 1,
				Full  = new string('a', 4000),
				Left  = new string('b', 3000),
				Right = new string('c', 3000),
				Notes = new string('d', 6000),
				Sku   = "S",
				Title = "T",
			},
		];

		// SQL Server cuts the whole nvarchar concatenation at 4000 characters, so the non-Unicode operands are judged by
		// their total length, not one by one.
		[Test]
		public void ConcatParameterBesideVarCharOperandsKeepsTotalLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var suffix = "x";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(SplitVarCharData);

			table
				.Select(t => Sql.AsSql(t.Full + suffix))
				.Single()
				.Length
				.ShouldBe(4001);

			table
				.Select(t => Sql.AsSql(t.Left + t.Right + suffix))
				.Single()
				.Length
				.ShouldBe(6001);

			table
				.Select(t => Sql.AsSql(Sql.Concat(t.Notes, t.Sku) + suffix))
				.Single()!
				.Length
				.ShouldBe(6002);
		}

		// A CASE with a Unicode branch is nvarchar on SQL Server, so the long VarChar beside it keeps its length.
		[Test]
		public void ConcatLongVarCharBesideMixedConditionKeepsLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(SplitVarCharData);

			table
				.Select(t => Sql.AsSql(t.Notes + (t.Flag ? t.Sku : t.Title)))
				.Single()
				.Length
				.ShouldBe(6001);
		}

		// A VarChar operand inside a string function keeps its length beside a Unicode parameter.
		[Test]
		public void ConcatParameterBesideVarCharFunctionsKeepsTotalLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var suffix = "x";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(SplitVarCharData);

			table
				.Select(t => Sql.AsSql(t.Left.ToUpper() + t.Right.ToUpper() + suffix))
				.Single()
				.Length
				.ShouldBe(6001);

			table
				.Select(t => Sql.AsSql(t.Left.Trim() + t.Right.Trim() + suffix))
				.Single()
				.Length
				.ShouldBe(6001);
		}

		// A short VarChar operand inside a string function is measured by its column, so nothing is cast to MAX.
		[Test]
		public void ConcatParameterBesideShortVarCharFunctionIsNotWidened([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			var suffix = "x";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(SplitVarCharData);

			table
				.Select(t => Sql.AsSql(t.Sku.ToUpper() + suffix))
				.Single()
				.ShouldBe("Sx");

			table
				.Select(t => Sql.AsSql(t.Sku.ToLower() + suffix))
				.Single()
				.ShouldBe("sx");

			table
				.Select(t => Sql.AsSql(t.Sku.Trim() + suffix))
				.Single()
				.ShouldBe("Sx");

			table
				.Select(t => Sql.AsSql(t.Sku.Remove(0, 1) + suffix))
				.Single()
				.ShouldBe("x");

			GetCurrentBaselines()
				.ShouldNotContain("Max");
		}

		[Test]
		public void ConcatOfVarCharFunctionsComparedWithParameter([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var suffix   = "x";
			var expected = new string('B', 3000) + new string('C', 3000) + suffix;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(SplitVarCharData);

			table
				.Count(t => t.Left.ToUpper() + t.Right.ToUpper() + suffix == expected)
				.ShouldBe(1);
		}

		// SQL Server's ISNULL returns its first argument's type; the query only knows the string default.
		[Sql.Function("IsNull", ServerSideOnly = true)]
		static string IsNull(string value, string replacement) => throw new InvalidOperationException();

		[Sql.Expression("IsNull({0}, {1})", ServerSideOnly = true)]
		static string IsNullExpression(string value, string replacement) => throw new InvalidOperationException();

		// A function or expression with no type of its own over a long VarChar operand keeps its length beside a Unicode parameter.
		[Test]
		public void ConcatParameterBesideUntypedFunctionKeepsTotalLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var suffix = "x";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(SplitVarCharData);

			table
				.Select(t => Sql.AsSql(IsNull(t.Left, "") + IsNull(t.Right, "") + suffix))
				.Single()
				.Length
				.ShouldBe(6001);

			table
				.Select(t => Sql.AsSql(IsNullExpression(t.Left, "") + IsNullExpression(t.Right, "") + suffix))
				.Single()
				.Length
				.ShouldBe(6001);

			table
				.Select(t => Sql.AsSql(suffix + IsNull(t.Notes, "")))
				.Single()
				.Length
				.ShouldBe(6001);

			table
				.Select(t => Sql.AsSql(suffix + IsNull(t.Notes, suffix + t.Notes)))
				.Single()
				.Length
				.ShouldBe(6001);

			table
				.Select(t => Sql.AsSql(suffix + IsNullExpression(t.Notes, suffix + t.Notes)))
				.Single()
				.Length
				.ShouldBe(6001);

			table
				.Select(t => Sql.AsSql(t.Title + Sql.Stuff(t.Left, 1, 0, t.Right)))
				.Single()!
				.Length
				.ShouldBe(6001);

			table
				.Select(t => Sql.AsSql(Sql.Space(t.Id * 5000) + suffix))
				.Single()!
				.Length
				.ShouldBe(5001);
		}

		// Remove() and PadRight() translate to STUFF and REPLICATE with a Unicode argument, so they are nvarchar over a VarChar value.
		[Test]
		public void ConcatParameterBesideUnicodeFunctionsOfVarCharKeepsTotalLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var suffix = "x";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(SplitVarCharData);

			table
				.Select(t => Sql.AsSql(t.Left.Remove(0, 1) + t.Right.Remove(0, 1) + suffix))
				.Single()
				.Length
				.ShouldBe(5999);

			table
				.Select(t => Sql.AsSql(t.Left.PadRight(3001) + t.Right.PadRight(3001) + suffix))
				.Single()
				.Length
				.ShouldBe(6003);

			table
				.Select(t => Sql.AsSql(t.Notes + t.Left.Remove(0, 1)))
				.Single()
				.Length
				.ShouldBe(8999);

			table
				.Select(t => Sql.AsSql(t.Notes.Replace("a", t.Left.Remove(0, 1))))
				.Single()
				.Length
				.ShouldBe(6000);
		}

		[Table]
		sealed class ShortNVarCharConcatRow
		{
			[PrimaryKey]                                                             public int    Id      { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 3000, CanBeNull = false)] public string Unicode { get; set; } = default!;
		}

		// The parameter is sent as nvarchar(4000); a non-MAX nvarchar concatenation is capped at 4000 characters.
		[ActiveIssue(6212, Configuration = TestProvName.AllSqlServer2022, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}5000{1}but was",
			Details = "NVarChar(3000) column + 2000-char parameter is truncated to 4000 characters; measured on SqlServer.2022")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6212")]
		// SQL Server 2022: a non-MAX nvarchar concatenation is capped at 4000 characters; SQLite is the control
		public void ConcatNVarCharColumnWithLongParameterIsNotTruncated([IncludeDataSources(true, TestProvName.AllSqlServer2022, TestProvName.AllSQLiteBase)] string context)
		{
			var suffix = new string('x', 2000);

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ShortNVarCharConcatRow { Id = 1, Unicode = new string('a', 3000) } });

			table
				.Select(t => Sql.AsSql(t.Unicode + suffix))
				.Single()
				.Length
				.ShouldBe(5000);
		}

		[Table]
		sealed class UnicodeBesideVarCharRow
		{
			[PrimaryKey]                                                             public int    Id      { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 3000, CanBeNull = false)] public string Unicode { get; set; } = default!;
			[Column(DataType = DataType.VarChar,  Length = 3000, CanBeNull = false)] public string Ansi    { get; set; } = default!;
		}

		// A function with only Unicode string arguments is as long as its longest argument: ISNULL over an NVarChar(3000)
		// column beside a VarChar(3000) column adds up to 6000 characters, past what a non-MAX nvarchar holds.
		[Test]
		public void ConcatOfUnicodeOnlyFunctionBesideVarCharKeepsTotalLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var data = new[]
			{
				new UnicodeBesideVarCharRow { Id = 1, Unicode = new string('ж', 3000), Ansi = new string('b', 3000) },
			};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			table
				.Select(t => Sql.AsSql(IsNull(t.Unicode, "") + t.Ansi))
				.Single()
				.Length
				.ShouldBe(6000);

			table
				.Select(t => Sql.AsSql(IsNullExpression(t.Unicode, "") + t.Ansi))
				.Single()
				.Length
				.ShouldBe(6000);
		}

		[Table]
		sealed class MaxArgumentFunctionRow
		{
			[PrimaryKey]                                                             public int    Id      { get; set; }
			[Column(DataType = DataType.NVarChar, Length = -1,   CanBeNull = false)] public string Doc     { get; set; } = default!;
			[Column(DataType = DataType.NVarChar, Length = 3000, CanBeNull = false)] public string Unicode { get; set; } = default!;
			[Column(DataType = DataType.VarChar,  Length = 3000, CanBeNull = false)] public string Left    { get; set; } = default!;
			[Column(DataType = DataType.VarChar,  Length = 3000, CanBeNull = false)] public string Right   { get; set; } = default!;
		}

		static readonly MaxArgumentFunctionRow[] MaxArgumentFunctionData =
		[
			new()
			{
				Id      = 1,
				Doc     = "{\"a\":\"" + new string('j', 3000) + "\"}",
				Unicode = "u",
				Left    = new string('b', 3000),
				Right   = new string('c', 3000),
			},
		];

		// JSON_VALUE (SQL Server 2016+) returns nvarchar(4000) though it takes a MAX argument, so it counts as 4000 characters,
		// and a concatenation with one VarChar(3000) column, or between two, is cast to MAX.
		[Test]
		public void ConcatOfNonMaxFunctionWithMaxArgumentBesideVarCharKeepsTotalLength([IncludeDataSources(true, TestProvName.AllSqlServer2016Plus)] string context)
		{
			var suffix = "x";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(MaxArgumentFunctionData);

			var result = table
				.Select(t => new
				{
					Beside  = Sql.AsSql(SqlFn.JsonValue(t.Doc, "$.a") + t.Left),
					Between = Sql.AsSql(t.Left + SqlFn.JsonValue(t.Doc, "$.a") + t.Right),
					First   = Sql.AsSql(SqlFn.JsonValue(t.Doc, "$.a") + t.Left + t.Right + suffix),
				})
				.Single();

			new[] { result.Beside.Length, result.Between.Length, result.First.Length }
				.ShouldBe([6000, 9000, 9001]);
		}

		// ISNULL returns its first argument's nvarchar(3000) though its second is MAX; the 4000 cut of a non-MAX nvarchar is
		// SQL Server's.
		[Test]
		public void ConcatOfIsNullWithMaxReplacementBesideVarCharKeepsTotalLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var suffix = "x";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(MaxArgumentFunctionData);

			table
				.Select(t => Sql.AsSql(IsNull(t.Unicode, t.Doc) + t.Left + t.Right + suffix))
				.Single()
				.Length
				.ShouldBe(6002);
		}

		[Table]
		sealed class ShortUnicodeBesideVarCharRow
		{
			[PrimaryKey]                                                           public int    Id      { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 10, CanBeNull = false)] public string Unicode { get; set; } = default!;
			[Column(DataType = DataType.VarChar,  Length = 10, CanBeNull = false)] public string Ansi    { get; set; } = default!;
		}

		// A short Unicode-only function beside a short VarChar column adds up to far less than 4000, so nothing is cast to MAX;
		// the SQL text assertion is SQL Server's widening.
		[Test]
		public void ConcatOfShortUnicodeOnlyFunctionBesideShortVarCharIsNotWidened([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ShortUnicodeBesideVarCharRow { Id = 1, Unicode = "s", Ansi = "v" } });

			table
				.Select(t => Sql.AsSql(IsNull(t.Unicode, "") + t.Ansi))
				.Single()
				.ShouldBe("sv");

			GetCurrentBaselines()
				.ShouldNotContain("Max");
		}

		// A non-Latin REPLACE argument over a VarChar value, compared with a Unicode parameter, keeps its characters.
		[Test]
		public void ConcatOfReplaceWithNonLatinArgumentComparedWithParameter([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var replacement = "ж";
			var expected    = new string('ж', 3000) + new string('c', 3000);

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(SplitVarCharData);

			table
				.Count(t => t.Left.Replace("b", replacement) + t.Right == expected)
				.ShouldBe(1);
		}

		[Table]
		sealed class DbTypeVarCharRow
		{
			[PrimaryKey]                                                                        public int    Id    { get; set; }
			[Column(DbType = "varchar(3000)", DataType = DataType.VarChar, CanBeNull = false)] public string Left  { get; set; } = default!;
			[Column(DbType = "varchar(3000)", DataType = DataType.VarChar, CanBeNull = false)] public string Right { get; set; } = default!;
		}

		// The lengths of VarChar columns mapped with a DbType and no Length still add up beside a Unicode parameter.
		[Test]
		public void ConcatParameterBesideVarCharWithoutLengthKeepsTotalLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var suffix = "x";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new DbTypeVarCharRow { Id = 1, Left = new string('b', 3000), Right = new string('c', 3000) } });

			table
				.Select(t => Sql.AsSql(t.Left + t.Right + suffix))
				.Single()
				.Length
				.ShouldBe(6001);
		}

		[Table]
		sealed class CoalesceVarCharRow
		{
			[PrimaryKey]                                                            public int     Id    { get; set; }
			[Column(DataType = DataType.VarChar,  Length = 20)]                     public string? Sku   { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 40)]                     public string? Title { get; set; }
			[Column(DataType = DataType.VarChar, Length = 8000, CanBeNull = false)] public string  Notes { get; set; } = default!;
		}

		// SQL Server: as ConcatLongVarCharBesideMixedConditionKeepsLength; a COALESCE with a Unicode operand is nvarchar
		// whichever position that operand takes.
		[Test]
		public void ConcatLongVarCharBesideMixedCoalesceKeepsLength([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new CoalesceVarCharRow { Id = 1, Sku = null, Title = "T", Notes = new string('d', 6000) } });

			var result = table
				.Select(t => new
				{
					Before = Sql.AsSql((t.Sku ?? t.Title) + t.Notes),
					After  = Sql.AsSql(t.Notes + (t.Sku ?? t.Title)),
				})
				.Single();

			new[] { result.Before.Length, result.After.Length }
				.ShouldBe([6001, 6001]);
		}

		sealed class PrefixConverter() : ValueConverter<string, string>(v => "x:" + v, v => v.Substring(2), false);

		[Table]
		sealed class ConvertedConcatRow
		{
			[PrimaryKey]                                                                public int    Id   { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20, CanBeNull = false)]
			[ValueConverter(ConverterType = typeof(PrefixConverter))]                   public string Conv { get; set; } = default!;
		}

		// A fragment beside a non-Unicode converted column is not sent through the column's converter.
		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ConcatFragmentBesideConvertedVarCharIsNotConverted([DataSources(TestProvName.AllAccess)] string context)
		{
			var dash = "-";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ConvertedConcatRow { Id = 1, Conv = "c1" } });

			var value = table
				.Select(p => Sql.AsSql(p.Conv + "|" + dash))
				.Single();

			value.ShouldBe("c1|-");
		}

		[Table]
		sealed class ConvertedUnicodeConcatRow
		{
			[PrimaryKey]                                                                public int    Id   { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 20, CanBeNull = false)]
			[ValueConverter(ConverterType = typeof(PrefixConverter))]                   public string Conv { get; set; } = default!;
		}

		// A fragment beside a Unicode converted column is not sent through the column's converter either.
		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ConcatFragmentBesideConvertedNVarCharIsNotConverted([DataSources(TestProvName.AllAccess)] string context)
		{
			var dash = "-";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ConvertedUnicodeConcatRow { Id = 1, Conv = "c1" } });

			var value = table
				.Select(p => Sql.AsSql(p.Conv + "|" + dash))
				.Single();

			value.ShouldBe("c1|-");
		}

		// Conv is read raw beside Plain (#6219), but the fragment after it is not converted through Conv's converter.
		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ConcatFragmentAfterPlainAndConvertedUnicodeColumnIsNotConverted([DataSources(TestProvName.AllAccess)] string context)
		{
			var suffix = "-";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new PlainAndConvertedUnicodeRow { Id = 1, Plain = "A-", Conv = "n1" } });

			var value = table
				.Select(r => Sql.AsSql(string.Concat(r.Plain, r.Conv, suffix)))
				.Single();

			value.ShouldBe("A-x:n1-");
		}

		[Table]
		sealed class ConvertedUntypedConcatRow
		{
			[PrimaryKey]                                                                public int    Id   { get; set; }
			[Column(CanBeNull = false)]
			[ValueConverter(ConverterType = typeof(PrefixConverter))]                   public string Conv { get; set; } = default!;
		}

		// Same as above for a converted column with no DataType: the fragments are not lent the column's converter.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6219")]
		public void ConcatFragmentBesideConvertedColumnWithoutDataTypeIsNotConverted([IncludeDataSources(true, TestProvName.AllSqlServer2022, TestProvName.AllPostgreSQL, TestProvName.AllSQLiteBase)] string context)
		{
			var dash = "-";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ConvertedUntypedConcatRow { Id = 1, Conv = "c1" } });

			var value = table
				.Select(p => Sql.AsSql(p.Conv + "|" + dash))
				.Single();

			value.ShouldBe("c1|-");
		}

		[Table("ConvertedTargetRow")]
		sealed class ConvertedTargetRow
		{
			[PrimaryKey]                                                                public int    Id   { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20, CanBeNull = false)]       public string Sku  { get; set; } = default!;
			[Column(DataType = DataType.VarChar, Length = 40, CanBeNull = false)]
			[ValueConverter(ConverterType = typeof(PrefixConverter))]                   public string Conv { get; set; } = default!;
		}

		[Table("ConvertedTargetRow")]
		sealed class ConvertedTargetRawRow
		{
			[PrimaryKey]                                                                public int    Id   { get; set; }
			[Column(DataType = DataType.VarChar, Length = 40, CanBeNull = false)]       public string Conv { get; set; } = default!;
		}

		// The target's converter applies to the assigned concatenation as a whole, not again to each fragment of it.
		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ConcatAssignedToConvertedColumnIsConvertedOnce([DataSources(TestProvName.AllAccess)] string context)
		{
			var suffix = "-s";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ConvertedTargetRow { Id = 1, Sku = "A", Conv = "z" } });

			table
				.Set(r => r.Conv, r => r.Sku + suffix)
				.Update();

			db.GetTable<ConvertedTargetRawRow>()
				.Single()
				.Conv
				.ShouldBe("x:A-s");
		}

		// The converter's prefix is inlined as a literal, so it is never NULL and needs no empty-string guard.
		[Test]
		[ActiveIssue(6195, Configuration = TestProvName.AllDB2, ErrorTypeName = "IBM.Data.Db2.DB2Exception", ErrorMessage = "CLI0109E")]
		public void ConcatAssignedToConvertedColumnKeepsPrefixUnguarded([DataSources(TestProvName.AllAccess)] string context)
		{
			var suffix = "-s";

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ConvertedTargetRow { Id = 1, Sku = "A", Conv = "z" } });

			table
				.Set(r => r.Conv, r => r.Sku + suffix)
				.Update();

			var updateSql = LastQuery!;

			updateSql.ShouldNotMatch(@"N?'x:', N?''\)");
		}

		[Table]
		sealed class ConvertedConcatTitleRow
		{
			[PrimaryKey]                                                                public int    Id    { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20, CanBeNull = false)]
			[ValueConverter(ConverterType = typeof(PrefixConverter))]                   public string Conv  { get; set; } = default!;
			[Column(DataType = DataType.NVarChar, Length = 20, CanBeNull = false)]      public string Title { get; set; } = default!;
		}

		// The typing lookup names the Unicode Title, but the concatenation is read through Conv's converter, so a value
		// compared with it must go through that converter too.
		[Test]
		public void ComparedConcatOfConvertedAndUnicodeColumnKeepsConverter([DataSources] string context)
		{
			var bound = "c1T";
			var array = new[] { bound };

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new ConvertedConcatTitleRow { Id = 1, Conv = "c1", Title = "T" } });

			table
				.Count(p => p.Conv + p.Title == bound)
				.ShouldBe(1);

			table
				.Count(p => bound == p.Conv + p.Title)
				.ShouldBe(1);

			table
				.Count(p => array.Contains(p.Conv + p.Title))
				.ShouldBe(1);
		}

		[Table]
		sealed class PlainAndConvertedUnicodeRow
		{
			[PrimaryKey]                                                                public int    Id    { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20, CanBeNull = false)]       public string Plain { get; set; } = default!;
			[Column(DataType = DataType.NVarChar, Length = 20, CanBeNull = false)]
			[ValueConverter(ConverterType = typeof(PrefixConverter))]                   public string Conv  { get; set; } = default!;
		}

		// The typing lookup names the converted Conv, but the concatenation is read through the plain Plain, so a value
		// compared with it must not go through Conv's converter.
		[Test]
		public void ComparedConcatOfPlainAndConvertedUnicodeColumnKeepsReadPath([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new PlainAndConvertedUnicodeRow { Id = 1, Plain = "A-", Conv = "n1" },
				new PlainAndConvertedUnicodeRow { Id = 2, Plain = "zz", Conv = "yy" },
			});

			var read = table
				.OrderBy(r => r.Id)
				.Select(r => r.Plain + r.Conv)
				.First();

			var array = new[] { read };

			table
				.Count(r => r.Plain + r.Conv == read)
				.ShouldBe(1);

			table
				.Count(r => r.Plain + r.Conv != read)
				.ShouldBe(1);

			table
				.Select(r => r.Plain + r.Conv)
				.Contains(read)
				.ShouldBeTrue();

			table
				.Count(r => array.Contains(r.Plain + r.Conv))
				.ShouldBe(1);
		}

		#endregion

		#region Concat inside a set-operation operand's projection

		[Table]
		sealed class ConcatSetOpEntity
		{
			[PrimaryKey]       public Guid    Id       { get; set; }
			[Column, Nullable] public Guid?   ParentId { get; set; }
			[Column, Nullable] public string? Name     { get; set; }
		}

		static readonly Guid ConcatSetOpRootId  = new Guid("11111111-1111-1111-1111-111111111111");
		static readonly Guid ConcatSetOpChildId = new Guid("22222222-2222-2222-2222-222222222222");

		static readonly ConcatSetOpEntity[] ConcatSetOpData =
		{
			new() { Id = ConcatSetOpRootId,  ParentId = null,               Name = "root"  },
			new() { Id = ConcatSetOpChildId, ParentId = ConcatSetOpRootId,  Name = "child" },
		};

		// `Guid.ToString("N")` has no SQL translation, so the concat around it can only be computed
		// client-side over the Guid column. A terminal Select has always allowed that; inside a
		// set-operation operand it started throwing "The LINQ expression '…ToString("N")' could not be
		// converted to SQL" once binary `+` got routed through the concat translator, because a set
		// projection asks translators for strict SQL and the translator reports an error rather than
		// declining. Each operand must instead select the columns the projection reads and let the
		// materializer build the string.
		// The flag's other users are deliberately not pinned here: the four ExpressionBuilder.EagerLoadUnion
		// sites that set it build a ContextRefExpression rather than a user lambda body, so an untranslatable
		// member never reaches the fall-through from there - forcing EagerLoadingStrategy.CteUnion over this
		// shape still throws.
		[Test]
		public void Concat_SetOperationOperand_UntranslatableConcatOperand([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatSetOpData);

			var query = table.Where(e => e.ParentId == null).Select(e => new { id = "p_" + e.Id.ToString("N"), name = e.Name })
				.Concat(table.Where(e => e.ParentId != null).Select(e => new { id = "c_" + e.Id.ToString("N"), name = e.Name }));

			AssertQuery(query);
		}

		// The operands overlap and carry the same prefix, so the Union has something to deduplicate. Disjoint
		// operands would answer exactly what Concat answers and pin nothing the Concat test does not.
		[Test]
		public void Union_SetOperationOperand_UntranslatableConcatOperand([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatSetOpData);

			var query = table.Where(e => e.Name != null).Select(e => new { id = "p_" + e.Id.ToString("N"), name = e.Name })
				.Union(table.Where(e => e.ParentId == null).Select(e => new { id = "p_" + e.Id.ToString("N"), name = e.Name }));

			AssertQuery(query);
		}

		// Reached as a method call rather than as binary `+`, which is the other call site the fall-through is
		// applied to - the three tests around it all enter through VisitBinary.
		[Test]
		public void Concat_SetOperationOperand_UntranslatableStringConcatCall([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatSetOpData);

			var query = table.Where(e => e.ParentId == null).Select(e => new { id = string.Concat("p_", e.Id.ToString("N")), name = e.Name })
				.Concat(table.Where(e => e.ParentId != null).Select(e => new { id = string.Concat("c_", e.Id.ToString("N")), name = e.Name }));

			AssertQuery(query);
		}

		// Same defect where the untranslatable concat sits in a different member on each side: the first operand
		// concatenates into `id` and passes a null literal for `parent`, the second leaves `id` a bare ToString
		// and concatenates into `parent`. Both operands still project the same anonymous type - Concat requires
		// it - so what differs is the placeholder layout, each operand selecting NULLs in the other's slots.
		[Test]
		public void Concat_SetOperationOperand_UntranslatableConcatInDifferentMembers([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(ConcatSetOpData);

			var query = table.Where(e => e.ParentId == null)
					.Select(e => new { id = "p_" + e.Id.ToString("N"), name = e.Name, parent = (string?)null })
				.Concat(table.Where(e => e.ParentId != null)
					.Select(e => new { id = e.Id.ToString("N"), name = e.Name, parent = (string?)("p_" + e.ParentId!.Value.ToString("N")) }));

			AssertQuery(query);
		}

		#endregion

		#region Unicode literal with a non-Unicode column

		[Table("ConcatCatalogItem")]
		sealed class ConcatCatalogItem
		{
			[PrimaryKey]                                        public int    Id    { get; set; }
			[Column(DataType = DataType.VarChar,  Length = 20)] public string Sku   { get; set; } = string.Empty;
			[Column(DataType = DataType.NVarChar, Length = 50)] public string Label { get; set; } = string.Empty;
		}

		static readonly ConcatCatalogItem[] CatalogItems =
		{
			new() { Id = 1, Sku = "A-100", Label = "" },
		};

		// SQL Server marks a Unicode literal with the N prefix, which follows the literal's own type. A literal joined to a
		// VarChar column must keep it, or the server converts the literal to the code page and non-Latin text becomes '?'.
		[Test]
		public void Concat_UnicodeLiteralWithVarCharColumn_Select([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(CatalogItems);

			table
				.Select(x => Sql.AsSql("Артикул " + x.Sku))
				.Single()
				.ShouldBe("Артикул A-100");
		}

		[Test]
		public void Concat_UnicodeLiteralWithVarCharColumn_Update([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(CatalogItems);

			table
				.Set(x => x.Label, x => "Артикул " + x.Sku)
				.Update();

			table
				.Single()
				.Label
				.ShouldBe("Артикул A-100");
		}

		#endregion

		#region Optimizer literal folding over a hand-built concat

		static readonly DbDataType ConcatStringType = new(typeof(string));

		static (SqlField str1, SqlField str2) GetConcatFields(MappingSchema ms)
		{
			var table = new SqlTable(ms.GetEntityDescriptor(typeof(ConcatTestEntity)));

			return (
				table.FindFieldByMemberName(nameof(ConcatTestEntity.Str1))!,
				table.FindFieldByMemberName(nameof(ConcatTestEntity.Str2))!);
		}

		static IQueryElement OptimizeConcat(MappingSchema ms, IQueryElement element, EvaluationContext? evaluationContext = null)
		{
			var optimizer = new SqlExpressionOptimizerVisitor(true);

			return optimizer.Optimize(
				evaluationContext ?? new EvaluationContext(),
				NullabilityContext.NonQuery,
				new DataOptions(),
				ms,
				element,
				visitQueries     : false,
				reducePredicates : false);
		}

		[Test]
		public void Optimizer_LoneLiteral_KeepsConcat()
		{
			var ms           = new MappingSchema();
			var (str1, str2) = GetConcatFields(ms);
			var literal      = new SqlValue("-");
			var concat       = new SqlConcatExpression(false, str1, literal, str2);

			var result = OptimizeConcat(ms, concat);

			result.ShouldBeSameAs(concat);
			concat.Expressions[1].ShouldBeSameAs(literal);
		}

		[Test]
		public void Optimizer_LiteralsSeparatedByNonStringConstant_KeepsConcat()
		{
			var ms        = new MappingSchema();
			var (str1, _) = GetConcatFields(ms);
			var concat    = new SqlConcatExpression(false, str1, new SqlValue("a"), new SqlValue(5), new SqlValue("b"));

			var result = OptimizeConcat(ms, concat);

			result.ShouldBeSameAs(concat);
		}

		[Test]
		public void Optimizer_AdjacentLiterals_Merge()
		{
			var ms           = new MappingSchema();
			var (str1, str2) = GetConcatFields(ms);
			var concat       = new SqlConcatExpression(false, str1, new SqlValue("a"), new SqlValue("b"), str2);

			var result = OptimizeConcat(ms, concat);

			var folded = result.ShouldBeOfType<SqlConcatExpression>();
			folded.Expressions.Length.ShouldBe(3);
			folded.Expressions[0].ShouldBeSameAs(str1);
			folded.Expressions[2].ShouldBeSameAs(str2);

			var merged = folded.Expressions[1].ShouldBeOfType<SqlValue>();
			merged.Value.ShouldBe("ab");
		}

		[Test]
		public void Optimizer_EmptyLiteral_Drops()
		{
			var ms           = new MappingSchema();
			var (str1, str2) = GetConcatFields(ms);
			var concat       = new SqlConcatExpression(false, str1, new SqlValue(""), str2);

			var result = OptimizeConcat(ms, concat);

			var folded = result.ShouldBeOfType<SqlConcatExpression>();
			folded.Expressions.Length.ShouldBe(2);
			folded.Expressions[0].ShouldBeSameAs(str1);
			folded.Expressions[1].ShouldBeSameAs(str2);
		}

		[Test]
		public void Optimizer_NullLiteral_PreserveNull_ReturnsNull()
		{
			var ms           = new MappingSchema();
			var (str1, str2) = GetConcatFields(ms);
			var concat       = new SqlConcatExpression(true, str1, new SqlValue(typeof(string), null), str2);

			var result = OptimizeConcat(ms, concat);

			var value = result.ShouldBeOfType<SqlValue>();
			value.Value.ShouldBeNull();
		}

		[Test]
		public void Optimizer_NullLiteral_NoPreserveNull_Drops()
		{
			var ms           = new MappingSchema();
			var (str1, str2) = GetConcatFields(ms);
			var concat       = new SqlConcatExpression(false, str1, new SqlValue(typeof(string), null), str2);

			var result = OptimizeConcat(ms, concat);

			var folded = result.ShouldBeOfType<SqlConcatExpression>();
			folded.Expressions.Length.ShouldBe(2);
			folded.Expressions[0].ShouldBeSameAs(str1);
			folded.Expressions[1].ShouldBeSameAs(str2);
		}

		[Test]
		public void Optimizer_SingleLiteral_CollapsesToLiteral()
		{
			var ms     = new MappingSchema();
			var concat = new SqlConcatExpression(false, new SqlValue("x"));

			var result = OptimizeConcat(ms, concat);

			var value = result.ShouldBeOfType<SqlValue>();
			value.Value.ShouldBe("x");
		}

		[Test]
		public void Optimizer_TypedLiteral_RebuiltWithStringType()
		{
			var ms           = new MappingSchema();
			var (str1, str2) = GetConcatFields(ms);
			var concat       = new SqlConcatExpression(false, str1, new SqlValue(new DbDataType(typeof(string), DataType.NVarChar), "-"), str2);

			var result = OptimizeConcat(ms, concat);

			result.ShouldNotBeSameAs(concat);

			var folded  = result.ShouldBeOfType<SqlConcatExpression>();
			var literal = folded.Expressions[1].ShouldBeOfType<SqlValue>();
			literal.Value.ShouldBe("-");
			literal.ValueType.ShouldBe(ConcatStringType);
		}

		[Test]
		public void Optimizer_FoldedConcat_IsFixpoint([Values] bool typedLiteral)
		{
			var ms           = new MappingSchema();
			var (str1, str2) = GetConcatFields(ms);
			var concat       = typedLiteral
				? new SqlConcatExpression(false, str1, new SqlValue(new DbDataType(typeof(string), DataType.NVarChar), "-"), str2)
				: new SqlConcatExpression(false, str1, new SqlValue("a"), new SqlValue("b"), str2);

			var once  = OptimizeConcat(ms, concat);
			var twice = OptimizeConcat(ms, once);

			once.ShouldNotBeSameAs(concat);
			twice.ShouldBeSameAs(once);
		}

		[Test]
		public void Optimizer_InlinedParameter_ReplacedByValue()
		{
			var ms           = new MappingSchema();
			var (str1, str2) = GetConcatFields(ms);
			var parameter    = new SqlParameter(ConcatStringType, "p", "-") { IsQueryParameter = false };
			var concat       = new SqlConcatExpression(false, str1, parameter, str2);

			var values = new SqlParameterValues();
			values.SetValue(parameter, "-", "-");

			var result = OptimizeConcat(ms, concat, new EvaluationContext(values));

			var folded  = result.ShouldBeOfType<SqlConcatExpression>();
			var literal = folded.Expressions[1].ShouldBeOfType<SqlValue>();
			literal.Value.ShouldBe("-");
			literal.ValueType.ShouldBe(ConcatStringType);
		}

		#endregion
	}
}
