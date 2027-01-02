using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class ContainsTests : TestBase
	{
		private TempTable<Src> SetupSrcTable(IDataContext db)
		{
#pragma warning disable CA2263 // Prefer generic overload when type is known
#pragma warning disable CA1846 // Prefer 'AsSpan' over 'Substring'
			new FluentMappingBuilder(db.MappingSchema)
				.Entity<Src>()
					.Property(e => e.CEnum)
						.HasDataType(DataType.VarChar)
						.HasLength(20)
						.HasConversion(v => $"___{v}___", v => (ConvertedEnum)Enum.Parse(typeof(ConvertedEnum), v.Substring(3, v.Length - 6)))
				.Build();
#pragma warning restore CA1846 // Prefer 'AsSpan' over 'Substring'
#pragma warning restore CA2263 // Prefer generic overload when type is known

			var data = new[]
			{
				new Src { Id = 1 },
				new Src { Id = 2, Int = 2, Enum = ContainsEnum.Value2, CEnum = ConvertedEnum.Value2 },
			};

			var src  = db.CreateLocalTable(data);
			return src;
		}

		[Test]
		public void Functional(
			[DataSources] string context,
			[Values]      bool   withNullCompares)
		{
			using var db  = GetDataContext(context, o => o.UseMappingSchema(new MappingSchema()).UseCompareNulls(withNullCompares ? CompareNulls.LikeClr : CompareNulls.LikeSql));
			using var src = SetupSrcTable(db);

			int? result;

			result = FetchId(s => s.Int.In(-1, -2));
			result.ShouldBe(0);

			result = FetchId(s => s.Int.In(-1, null));
			result.ShouldBe(withNullCompares ? 1 : 0);

			result = FetchId(s => s.Int.In(-1, 2));
			result.ShouldBe(2);

			result = FetchId(s => s.Int.NotIn(null, 2));
			result.ShouldBe(0);

			result = FetchId(s => s.Int.NotIn(-1, 2));
			result.ShouldBe(withNullCompares ? 1 : 0);

			int FetchId(Expression<Func<Src, bool>> predicate)
				=> src.Where(predicate).Select(x => x.Id).FirstOrDefault();
		}

		[Test]
		public void FunctionalEnum(
			[DataSources] string context,
			[Values]      bool   withNullCompares)
		{
			using var db  = GetDataContext(context, o => o.UseMappingSchema(new MappingSchema()).UseCompareNulls(withNullCompares ? CompareNulls.LikeClr : CompareNulls.LikeSql));
			using var src = SetupSrcTable(db);

			int? result;

			result = FetchId(s => s.Enum.In(ContainsEnum.Value3, ContainsEnum.Value4));
			result.ShouldBe(0);

			result = FetchId(s => s.Enum.In(ContainsEnum.Value3, null));
			result.ShouldBe(withNullCompares ? 1 : 0);

			result = FetchId(s => s.Enum.In(ContainsEnum.Value3, ContainsEnum.Value2));
			result.ShouldBe(2);

			result = FetchId(s => s.Enum.NotIn(null, ContainsEnum.Value2));
			result.ShouldBe(0);

			result = FetchId(s => s.Enum.NotIn(ContainsEnum.Value3, ContainsEnum.Value2));
			result.ShouldBe(withNullCompares ? 1 : 0);

			int FetchId(Expression<Func<Src, bool>> predicate)
				=> src.Where(predicate).Select(x => x.Id).FirstOrDefault();
		}

		[Test]
		public void FunctionalCEnum(
			[DataSources] string context,
			[Values]      bool   withNullCompares)
		{
			using var db  = GetDataContext(context, o => o.UseMappingSchema(new MappingSchema()).UseCompareNulls(withNullCompares ? CompareNulls.LikeClr : CompareNulls.LikeSql));
			using var src = SetupSrcTable(db);

			int? result;

			result = FetchId(s => s.CEnum.In(ConvertedEnum.Value3, ConvertedEnum.Value4));
			result.ShouldBe(0);

			result = FetchId(s => s.CEnum.In(ConvertedEnum.Value3, null));
			result.ShouldBe(withNullCompares ? 1 : 0);

			result = FetchId(s => s.CEnum.In(ConvertedEnum.Value3, ConvertedEnum.Value2));
			result.ShouldBe(2);

			result = FetchId(s => s.CEnum.NotIn(null, ConvertedEnum.Value2));
			result.ShouldBe(0);

			result = FetchId(s => s.CEnum.NotIn(ConvertedEnum.Value3, ConvertedEnum.Value2));
			result.ShouldBe(withNullCompares ? 1 : 0);

			int FetchId(Expression<Func<Src, bool>> predicate)
				=> src.Where(predicate).Select(x => x.Id).FirstOrDefault();
		}

		[Test]
		public void Empty(
			[DataSources] string context,
			[Values]      bool   withNullCompares)
		{
			using var db  = GetDataContext(context, o => o.UseMappingSchema(new MappingSchema()).UseCompareNulls(withNullCompares ? CompareNulls.LikeClr : CompareNulls.LikeSql));
			using var src = SetupSrcTable(db);

			int count;

			count = src.Count(s => s.Int.In(Array.Empty<int?>()));
			count.ShouldBe(0);

			count = src.Count(s => s.Int.NotIn(Array.Empty<int?>()));
			count.ShouldBe(2);

			count = src.Count(s => !s.Int.In(Array.Empty<int?>()));
			count.ShouldBe(2);
		}

		[Test]
		public void EmptyEnum(
			[DataSources] string context,
			[Values]      bool   withNullCompares)
		{
			using var db  = GetDataContext(context, o => o.UseMappingSchema(new MappingSchema()).UseCompareNulls(withNullCompares ? CompareNulls.LikeClr : CompareNulls.LikeSql));
			using var src = SetupSrcTable(db);

			int count;

			count = src.Count(s => s.Enum.In(Array.Empty<ContainsEnum?>()));
			count.ShouldBe(0);

			count = src.Count(s => s.Enum.NotIn(Array.Empty<ContainsEnum?>()));
			count.ShouldBe(2);

			count = src.Count(s => !s.Enum.In(Array.Empty<ContainsEnum?>()));
			count.ShouldBe(2);
		}

		[Test]
		public void EmptyCEnum(
			[DataSources] string context,
			[Values]      bool   withNullCompares)
		{
			using var db  = GetDataContext(context, o => o.UseMappingSchema(new MappingSchema()).UseCompareNulls(withNullCompares ? CompareNulls.LikeClr : CompareNulls.LikeSql));
			using var src = SetupSrcTable(db);

			int count;

			count = src.Count(s => s.CEnum.In(Array.Empty<ConvertedEnum?>()));
			count.ShouldBe(0);

			count = src.Count(s => s.CEnum.NotIn(Array.Empty<ConvertedEnum?>()));
			count.ShouldBe(2);

			count = src.Count(s => !s.CEnum.In(Array.Empty<ConvertedEnum?>()));
			count.ShouldBe(2);
		}

		// Excluded Access from tests because it seems to have non compliant behavior.
		// It is the only DB that returns 1 for `WHERE Int NOT IN (null, null)`
		// Nope, Access is not alone anymore
		[Test]
		public void AllNullsLikeClr([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			AllNulls(context, withNullCompares: true);
		}

		// Split from the LikeClr case: only LikeSql fails on ClickHouse, and a gate targets a provider rather
		// than one value of a [Values] axis. Placeholders because Shouldly breaks the expectation over lines,
		// and the wording stops at "but was" because Shouldly writes "but was not" instead of the actual value
		// whenever it cannot resolve the asserted expression's source text - which it does non-deterministically.
		// The two sibling LikeSql gates below carry the same declaration for the same reason.
		[ActiveIssue("https://github.com/ClickHouse/ClickHouse/issues/38439", Configuration = TestProvName.AllClickHouse, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}0{1}but was")]
		[Test]
		public void AllNullsLikeSql([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			AllNulls(context, withNullCompares: false);
		}

		void AllNulls(string context, bool withNullCompares)
		{
			using var db  = GetDataContext(context, o => o.UseMappingSchema(new MappingSchema()).UseCompareNulls(withNullCompares ? CompareNulls.LikeClr : CompareNulls.LikeSql));
			using var src = SetupSrcTable(db);

			int count;

			count = src.Count(s => s.Int.In(null, null));
			count.ShouldBe(withNullCompares ? 1 : 0);

			count = src.Count(s => s.Int.NotIn(null, null));
			count.ShouldBe(withNullCompares ? 1 : 0);
		}

		// Excluded Access from tests because it seems to have non compliant behavior.
		// It is the only DB that returns 1 for `WHERE Enum NOT IN (null, null)`
		// Nope, Access is not alone anymore
		[Test]
		public void AllNullsEnumLikeClr([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			AllNullsEnum(context, withNullCompares: true);
		}

		[ActiveIssue("https://github.com/ClickHouse/ClickHouse/issues/38439", Configuration = TestProvName.AllClickHouse, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}0{1}but was")]
		[Test]
		public void AllNullsEnumLikeSql([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			AllNullsEnum(context, withNullCompares: false);
		}

		void AllNullsEnum(string context, bool withNullCompares)
		{
			using var db  = GetDataContext(context, o => o.UseMappingSchema(new MappingSchema()).UseCompareNulls(withNullCompares ? CompareNulls.LikeClr : CompareNulls.LikeSql));
			using var src = SetupSrcTable(db);

			int count;

			count = src.Count(s => s.Enum.In(null, null));
			count.ShouldBe(withNullCompares ? 1 : 0);

			count = src.Count(s => s.Enum.NotIn(null, null));
			count.ShouldBe(withNullCompares ? 1 : 0);
		}

		// Excluded Access from tests because it seems to have non compliant behavior.
		// It is the only DB that returns 1 for `WHERE CEnum NOT IN (null, null)`
		// Nope, Access is not alone anymore
		[Test]
		public void AllNullsCEnumLikeClr([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			AllNullsCEnum(context, withNullCompares: true);
		}

		[ActiveIssue("https://github.com/ClickHouse/ClickHouse/issues/38439", Configuration = TestProvName.AllClickHouse, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}0{1}but was")]
		[Test]
		public void AllNullsCEnumLikeSql([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			AllNullsCEnum(context, withNullCompares: false);
		}

		void AllNullsCEnum(string context, bool withNullCompares)
		{
			using var db  = GetDataContext(context, o => o.UseMappingSchema(new MappingSchema()).UseCompareNulls(withNullCompares ? CompareNulls.LikeClr : CompareNulls.LikeSql));
			using var src = SetupSrcTable(db);

			int count;

			count = src.Count(s => s.CEnum.In(null, null));
			count.ShouldBe(withNullCompares ? 1 : 0);

			count = src.Count(s => s.CEnum.NotIn(null, null));
			count.ShouldBe(withNullCompares ? 1 : 0);
		}

		sealed class Src
		{
			[PrimaryKey]
			public int            Id    { get; set; }
			public int?           Int   { get; set; }
			public ContainsEnum?  Enum  { get; set; }
			public ConvertedEnum? CEnum { get; set; }
		}

		enum ContainsEnum
		{
			[MapValue("ONE")  ] Value1,
			[MapValue("TWO")  ] Value2,
			[MapValue("THREE")] Value3,
			[MapValue("FOUR") ] Value4,
		}

		enum ConvertedEnum
		{
			Value1,
			Value2,
			Value3,
			Value4,
		}

		private static readonly string?[][] _arraysWithNullsAndMatch = new string?[][]
		{
			new string?[] { null, "Ko" },
			new string?[] { "Ko", null },
			new string?[] { null, "Ko", null },
			new string?[] { "Ko", null, null },
			new string?[] { null, null, "Ko" },
			new string?[] { "123", null, "Ko" },
			new string?[] { "123", "Ko", null },
			new string?[] { null, "123", "Ko" },
			new string?[] { null, null },
			Array.Empty<string?>()
		};

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3986")]
		public void ArrayWithNullsContainsNullableColumn([DataSources] string context, [ValueSource(nameof(_arraysWithNullsAndMatch))] string?[] values)
		{
			using var db = GetDataContext(context);

			var result = db.Person.Where(r => r.ID == 3 && values.Contains(r.MiddleName)).ToArray();

			if (values.Length == 0)
				Assert.That(result, Is.Empty);
			else
			{
				Assert.That(result, Has.Length.EqualTo(1));
				Assert.That(result[0].ID, Is.EqualTo(3));
			}
		}

		private static readonly string?[][] _arraysWithNullsAndNoMatch = new string?[][]
		{
			new string?[] { null, "222" },
			new string?[] { "222", null },
			new string?[] { null, "222", null },
			new string?[] { "222", null, null },
			new string?[] { null, null, "222" },
			new string?[] { "123", null, "222" },
			new string?[] { "123", "222", null },
			new string?[] { null, "123", "222" },
			new string?[] { null, null },
			Array.Empty<string?>()
		};

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3986")]
		public void ArrayWithNullsNotContainsNullableColumn([DataSources] string context, [ValueSource(nameof(_arraysWithNullsAndNoMatch))] string?[] values)
		{
			using var db = GetDataContext(context);

			var result = db.Person.Where(r => r.ID == 4 && !values.Contains(r.MiddleName)).ToArray();

			Assert.That(result, Has.Length.EqualTo(1));
			Assert.That(result[0].ID, Is.EqualTo(4));
		}

		[ActiveIssue(Configuration = TestProvName.AllAccessLibRed, ErrorTypeName = "System.InvalidCastException",
			ErrorMessage = "cannot be read as a number",
			Details = "no-issue: an alpha.2 -> alpha.3 regression, measured against both packages - comparing a text column against a numeric literal (=, IN, NOT IN) now coerces the text to a number and throws on any non-numeric value, where alpha.2 evaluated it and ACE accepts it. LibRed.Ado 11.0.0-alpha.3 to beta.1; re-check when a newer LibRed ships.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2608")]
		public void NotContainsOfCapturedListOverJoinedProjection([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));

			var faze = new List<int>() { 11, 18, 19, 20, 21, 22, 23, 24, 26, 29, 28 };

			var today = TestData.Date;
			var code = 1;
			var site = 2;
			var table = db.Types2;

			var query = (from ugovori in table.Where(x => x.BoolValue == false && ((x.IntValue == code && x.IntValue == site) || code == 0))
						 join o in table.Where(x => x.BoolValue == false) on new { ugovori.IntValue } equals new { o.IntValue } into oo
						 from o in oo
						 join u in table.Where(x => x.BoolValue == false) on new { o.IntValue } equals new { u.IntValue }
						 join r in table on new { c = u.IntValue!.Value, s = u.IntValue.Value, BoolValue = (bool?)false } equals new { c = r.IntValue!.Value, s = r.IntValue.Value, r.BoolValue }
						 join f in table on new { r.IntValue } equals new { f.IntValue }

						 select new
						 {
							 StatusPhase = short.Parse(f.StringValue!)
						 });

			query = query.Where(x => !faze.Contains(x.StatusPhase));

			query.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4317")]
		public void NullOrEmptyOrContainsOfNullableArray([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);

			var (ids, expected) = testCase switch
			{
				1 => (null, 4),
				2 => (Array.Empty<int?>(), 4),
				3 => (new int?[] { 1, 2 }, 2),
				_ => throw new InvalidOperationException()
			};

			var res = db.Person.Where(p => ids == null || !ids.Any() || ids.Contains(p.ID)).Count();

			Assert.That(res, Is.EqualTo(expected));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4317")]
		public void NullOrEmptyOfNullableArray([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);

			var (ids, expected) = testCase switch
			{
				1 => (null, 4),
				2 => (Array.Empty<int?>(), 4),
				3 => (new int?[] { 1, 2 }, 0),
				_ => throw new InvalidOperationException()
			};

			var res = db.Person.Where(p => ids == null || !ids.Any()).Count();

			Assert.That(res, Is.EqualTo(expected));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4317")]
		public void NullOrContainsOfNullableArray([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);

			var (ids, expected) = testCase switch
			{
				1 => (null, 4),
				2 => (Array.Empty<int?>(), 0),
				3 => (new int?[] { 1, 2 }, 2),
				_ => throw new InvalidOperationException()
			};

			var res = db.Person.Where(p => ids == null || ids.Contains(p.ID)).Count();

			Assert.That(res, Is.EqualTo(expected));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4317")]
		public void NullOrContainsOrEmptyOfNullableArray([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values(1, 2, 3)] int testCase)
		{
			using var db = GetDataContext(context);

			var (ids, expected) = testCase switch
			{
				1 => (null, 4),
				2 => (Array.Empty<int?>(), 4),
				3 => (new int?[] { 1, 2 }, 2),
				_ => throw new InvalidOperationException()
			};

			var res = db.Person.Where(p => ids == null || ids.Contains(p.ID) || !ids.Any()).Count();

			Assert.That(res, Is.EqualTo(expected));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6067")]
		public void ArrayContainsValueType([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var ids = new[] { 1, 2, 3 };

			var items = db.Person
				.Where(p => ids.Contains(p.ID))
				.Select(p => p.ID)
				.ToList();

			items
				.OrderBy(i => i)
				.ShouldBe([1, 2, 3]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6067")]
		public void ArrayContainsReferenceType([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var names = new[] { "John", "Jane" };

			var items = db.Person
				.Where(p => names.Contains(p.FirstName))
				.Select(p => p.FirstName)
				.ToList();

			items
				.OrderBy(i => i)
				.ShouldBe(["Jane", "John"]);
		}

		// Native Access is left out: the ACE driver crashes the process on this list, also with the parentheses in place
		[ActiveIssue(6897, Configuration = TestProvName.AllSQLite, ErrorMessage = "near \"11\": syntax error",
			Details = "The sub-query in the IN list has no parentheses of its own. Measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6897, Configurations = [TestProvName.AllDuckDB, TestProvName.AllPostgreSQL], ErrorMessage = "syntax error at or near \"11\"",
			Details = "The same IN list as on SQLite. Measured on DuckDB and PostgreSQL 9.2, 9.3, 9.5, 18 and 19; PostgreSQL 10 to 17 are not measured")]
		[ActiveIssue(6897, Configurations = [TestProvName.AllSqlServer, TestProvName.AllSybase], ErrorMessage = "Incorrect syntax near '11'",
			Details = "The same IN list as on SQLite. Measured on SQL Server 2017, 2022 and 2025 (Microsoft.Data.SqlClient) and Sybase (managed client); the other versions and clients are not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllMySql, ErrorMessage = "for the right syntax to use near '11)'",
			Details = "The same IN list as on SQLite. Measured on MySQL 5.7, MySQL 8 and MariaDB 11 (MySqlConnector); MySql.Data is not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00903: invalid table name",
			Details = "The same IN list as on SQLite. Measured on Oracle 11, 12, 18, 19, 21 and 23 (managed client); the other Oracle clients are not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllFirebird, ErrorMessage = "Token unknown - line 12, column 4{0}11",
			Details = "The same IN list as on SQLite. Measured on Firebird 2.5, 3 and 5; Firebird 4 is not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllDB2, ErrorMessage = "ERROR [42601]",
			Details = "The same IN list as on SQLite. Measured on DB2 LUW, where the client showed only the SQLSTATE and not the server text; DB2 for z/OS is not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllAccessLibRed, ErrorMessage = "no viable alternative at input '11'",
			Details = "The same IN list as on SQLite. Measured on LibRed ACCDB; LibRed MDB is not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllClickHouse, ErrorMessage = "Expected one of: LATERAL, table or subquery or table function",
			Details = "The same IN list as on SQLite. Measured on ClickHouse (three clients)")]
		[ActiveIssue(6897, Configuration = TestProvName.AllInformix, ErrorMessage = "ERROR [42000]",
			Details = "The same IN list as on SQLite. Measured on Informix (DB2 client), where the client showed only the SQLSTATE; the Informix client is not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllSapHana, ErrorMessage = "incorrect syntax near \"11\"",
			Details = "The same IN list as on SQLite. Measured on SAP HANA (native client); ODBC is not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6897")]
		public void InListWithScalarSubQuery([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.Where(c => c.ChildID.In(db.Child.Max(x => x.ChildID), 11));

			AssertQuery(query);
		}

		// Native Access is left out: the ACE driver crashes the process on this list, also with the parentheses in place
		[ActiveIssue(6897, Configuration = TestProvName.AllSQLite, ErrorMessage = "near \"11\": syntax error",
			Details = "The sub-query in the IN list has no parentheses of its own. Measured on SQLite.MS and SQLite.Classic")]
		[ActiveIssue(6897, Configurations = [TestProvName.AllDuckDB, TestProvName.AllPostgreSQL], ErrorMessage = "syntax error at or near \"11\"",
			Details = "The same IN list as on SQLite. Measured on DuckDB and PostgreSQL 9.2, 9.3, 9.5, 18 and 19; PostgreSQL 10 to 17 are not measured")]
		[ActiveIssue(6897, Configurations = [TestProvName.AllSqlServer, TestProvName.AllSybase], ErrorMessage = "Incorrect syntax near '11'",
			Details = "The same IN list as on SQLite. Measured on SQL Server 2017, 2022 and 2025 (Microsoft.Data.SqlClient) and Sybase (managed client); the other versions and clients are not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllMySql, ErrorMessage = "for the right syntax to use near '11)'",
			Details = "The same IN list as on SQLite. Measured on MySQL 5.7, MySQL 8 and MariaDB 11 (MySqlConnector); MySql.Data is not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00903: invalid table name",
			Details = "The same IN list as on SQLite. Measured on Oracle 11, 12, 18, 19, 21 and 23 (managed client); the other Oracle clients are not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllFirebird, ErrorMessage = "Token unknown - line 12, column 4{0}11",
			Details = "The same IN list as on SQLite. Measured on Firebird 2.5, 3 and 5; Firebird 4 is not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllDB2, ErrorMessage = "ERROR [42601]",
			Details = "The same IN list as on SQLite. Measured on DB2 LUW, where the client showed only the SQLSTATE and not the server text; DB2 for z/OS is not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllAccessLibRed, ErrorMessage = "no viable alternative at input '11'",
			Details = "The same IN list as on SQLite. Measured on LibRed ACCDB; LibRed MDB is not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllClickHouse, ErrorMessage = "Expected one of: LATERAL, table or subquery or table function",
			Details = "The same IN list as on SQLite. Measured on ClickHouse (three clients)")]
		[ActiveIssue(6897, Configuration = TestProvName.AllInformix, ErrorMessage = "ERROR [42000]",
			Details = "The same IN list as on SQLite. Measured on Informix (DB2 client), where the client showed only the SQLSTATE; the Informix client is not measured")]
		[ActiveIssue(6897, Configuration = TestProvName.AllSapHana, ErrorMessage = "incorrect syntax near \"11\"",
			Details = "The same IN list as on SQLite. Measured on SAP HANA (native client); ODBC is not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6897")]
		public void ArrayContainsWithScalarSubQuery([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.Where(c => new[] { db.Child.Max(x => x.ChildID), 11 }.Contains(c.ChildID));

			AssertQuery(query);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void ContainsSubqueryTest([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from a in db.Parent
				from t in
					from t in db.Child
					where db.GrandChild
						.Where(c => c.ChildID == t.ChildID)
						.Select(c => c.ParentID)
						.Contains(a.ParentID)
					select t
				select a.ParentID;

			AssertQuery(query);
		}

		sealed class ScaledDecimalRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 2)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Decimal64, Precision = 18, Scale = 2)]
			public decimal Value { get; set; }
		}

		/// <summary>
		/// A captured value finer than an aggregated column's scale is compared as written, not narrowed to the column's
		/// scale: MAX is a computed value with no stored scale to match.
		/// </summary>
		/// <remarks>
		/// SqlCe is left out because it compares a decimal literal at the other side's scale (#6062).
		/// </remarks>
		[Test]
		public void CapturedListBesideAggregateKeepsValueScale([DataSources(TestProvName.AllSqlCe)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new ScaledDecimalRow { Id = 1, Value = 1.00m } });

			var finer = new[] { 1.004m };

			var count = t
				.GroupBy(r => r.Id)
				.Count(g => finer.Contains(g.Max(r => r.Value)));

			count.ShouldBe(0);
		}

		sealed class ComputedDecimalRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 12)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Decimal64, Precision = 18, Scale = 12)]
			public decimal Fine { get; set; }

			[Column(DataType = DataType.Decimal, Precision = 18, Scale = 2)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Decimal64, Precision = 18, Scale = 2)]
			public decimal Wide { get; set; }
		}

		/// <summary>
		/// A list beside a computed decimal - captured or written inline - keeps the digits the computed value's own type
		/// holds, and agrees with <c>==</c>.
		/// </summary>
		/// <remarks>
		/// The rounded arm asserts agreement rather than a count, because the rounded value's type is the provider's.
		/// SqlCe is left out because it compares a decimal literal at the other side's scale (#6062).
		/// </remarks>
		[Test]
		public void ListBesideComputedDecimalKeepsDigits([DataSources(TestProvName.AllSqlCe)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new ComputedDecimalRow { Id = 1, Fine = 1.000000000005m, Wide = 12345678901234.50m } });

			var fine = new[] { 1.000000000005m };
			var wide = new[] { 12345678901234.50m };

			var fineCaptured = t.Count(r => fine.Contains(Math.Abs(r.Fine)));

			fineCaptured.ShouldBe(1);

			var fineInline = t
				.Count(r => Math.Abs(r.Fine).In(1.000000000005m));

			fineInline.ShouldBe(1);

			var wideCaptured = t.Count(r => wide.Contains(Math.Abs(r.Wide)));

			wideCaptured.ShouldBe(1);

			var wideInline = t
				.Count(r => Math.Abs(r.Wide).In(12345678901234.50m));

			wideInline.ShouldBe(1);

			var finer = new[] { 1.004m };

			var roundedEqual = t.Count(r => Math.Round(r.Fine, 2) == 1.004m);

			var roundedCaptured = t.Count(r => finer.Contains(Math.Round(r.Fine, 2)));

			var roundedInline = t
				.Count(r => Math.Round(r.Fine, 2).In(1.004m));

			roundedCaptured.ShouldBe(roundedEqual);
			roundedInline.ShouldBe(roundedEqual);
		}

#if SUPPORTS_DATEONLY
		sealed class DateOnlyRow
		{
			[PrimaryKey] public int      Id  { get; set; }
			[Column]     public DateOnly Day { get; set; }
		}

		/// <summary>
		/// A captured <see cref="DateOnly"/> list beside an aggregate over a <see cref="DateOnly"/> column matches the day.
		/// </summary>
		[Test]
		public void CapturedDateOnlyListBesideAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new DateOnlyRow { Id = 1, Day = new DateOnly(2026, 6, 1) } });

			var days = new[] { new DateOnly(2026, 6, 1) };

			var count = t
				.GroupBy(r => r.Id)
				.Count(g => days.Contains(g.Max(r => r.Day)));

			count.ShouldBe(1);
		}
#endif

		sealed class DayRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Date)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Date32)]
			public DateTime Day { get; set; }
		}

		/// <summary>
		/// A captured list beside an aggregate over a date column matches the day at midnight and not a time within it.
		/// </summary>
		[Test]
		public void CapturedListBesideAggregateOfADateColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new DayRow { Id = 1, Day = new DateTime(2026, 6, 1) } });

			var midnight = new[] { new DateTime(2026, 6, 1) };
			var withTime = new[] { new DateTime(2026, 6, 1, 10, 0, 0) };

			var atMidnight = t
				.GroupBy(r => r.Id)
				.Count(g => midnight.Contains(g.Max(r => r.Day)));

			atMidnight.ShouldBe(1);

			var atTime = t
				.GroupBy(r => r.Id)
				.Count(g => withTime.Contains(g.Max(r => r.Day)));

			atTime.ShouldBe(0);
		}

		sealed class OffsetRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.DateTime)]
			public DateTimeOffset Value { get; set; }
		}

		/// <summary>
		/// A captured <see cref="DateTimeOffset"/> list beside an aggregate over a whole-second column matches a whole-second
		/// value and not a sub-second one.
		/// </summary>
		/// <remarks>
		/// ClickHouse only: it is where the operand is widened to <c>DateTime64</c> for the list, which refused these shapes
		/// with <c>Type mismatch in IN or VALUES section</c> before.
		/// </remarks>
		[Test]
		public void CapturedDateTimeOffsetListBesideAggregate([IncludeDataSources(true, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[] { new OffsetRow { Id = 1, Value = new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero) } });

			var whole = new[] { new DateTimeOffset(2026, 6, 1, 10, 0, 0, TimeSpan.Zero) };
			var half  = new[] { new DateTimeOffset(2026, 6, 1, 10, 0, 0, 500, TimeSpan.Zero) };

			var atWhole = t
				.GroupBy(r => r.Id)
				.Count(g => whole.Contains(g.Max(r => r.Value)));

			atWhole.ShouldBe(1);

			var atHalf = t
				.GroupBy(r => r.Id)
				.Count(g => half.Contains(g.Max(r => r.Value)));

			atHalf.ShouldBe(0);
		}

		sealed class NarrowDecimalRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Decimal, Precision = 10, Scale = 4)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Decimal64, Precision = 10, Scale = 4)]
			public decimal Amount { get; set; }
		}

		[ActiveIssue(5789, Configuration = TestProvName.AllClickHouse, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be empty but had{0}2{1}items",
			Details = "a decimal probe finer than the column scale is narrowed to the column type, so both rows match; measured on ClickHouse.Driver and ClickHouse.Octonica")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5789")]
		// ClickHouse: a decimal probe finer than the column scale is narrowed to the column type inside IN; SQLite is the control
		public void ContainsDecimalProbeFinerThanColumnScale([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(
			[
				new NarrowDecimalRow { Id = 1, Amount = 0m      },
				new NarrowDecimalRow { Id = 2, Amount = 1.2345m },
			]);

			var query = t
				.Where(r => t
					.Select(x => x.Amount)
					.Contains(0.00005m))
				.Select(r => r.Id);

			query
				.ToArray()
				.ShouldBeEmpty();
		}

		sealed class NullableItemRow
		{
			[PrimaryKey] public int  Id   { get; set; }
			[Column]     public int? Item { get; set; }
		}

		[ActiveIssue(6066, Configurations = [TestProvName.AllSQLite, TestProvName.AllDB2, TestProvName.AllDuckDB], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be one of{0}1:false{1}but was",
			Details = "the concatenated IN over a list holding NULL is UNKNOWN, so the whole string reads NULL; measured on SQLite.MS, SQLite.Classic, DB2 and DuckDB; confirmed on CI: DB2, DuckDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6066")]
		// SQLite, DB2 and DuckDB: an IN over a list holding NULL is UNKNOWN, so the cast to string reads NULL; all three measured affected, no control
		public void NullableInlineArrayContainsConcatenatedToString([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllDB2, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable([new NullableItemRow { Id = 1, Item = null }]);

			var query = t
				.Select(e => e.Id + ":" + new int?[] { e.Item, 5 }.Contains(e.Id));

			// C# gives "1:False"; the server's boolean text differs (0 / FALSE), so only the NULL result is the defect
			var text = query
				.Single()
				?.ToLowerInvariant();

			text.ShouldBeOneOf("1:false", "1:0");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6079")]
		// ClickHouse, DuckDB, SQL Server 2022+: an inline IN value was typed through SUM and narrowed to the column scale; fixed, so none is gated; SQLite is the control
		public void InlineInListValueNotNarrowedThroughSum([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllSqlServer2022Plus, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable([new ScaledDecimalRow { Id = 1, Value = 1.00m }]);

			var count = t
				.GroupBy(r => r.Id)
				.Count(g => g.Sum(r => r.Value).In(1.004m));

			count.ShouldBe(0);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6079")]
		// ClickHouse, DuckDB, SQL Server 2022+: a type-changing cast narrowed an inline IN value to the source column type; fixed, so none is gated; SQLite is the control
		public void InlineInListValueNotNarrowedThroughConvert([IncludeDataSources(true, TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllSqlServer2022Plus, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable([new DayRow { Id = 1, Day = new DateTime(2026, 6, 1) }]);

			var midnight = new DateTime(2026, 6, 1);
			var withTime = new DateTime(2026, 6, 1, 10, 0, 0);

			var atMidnight = t
				.Count(r => Sql.Convert(Sql.Types.DateTime, r.Day).In(midnight));

			atMidnight.ShouldBe(1);

			var atTime = t
				.Count(r => Sql.Convert(Sql.Types.DateTime, r.Day).In(withTime));

			atTime.ShouldBe(0);
		}

		sealed class DateAndDateTimeRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Date)]
			[Column(Configuration = ProviderName.ClickHouse, DataType = DataType.Date32)]
			public DateTime OpenedOn { get; set; }

			[Column(DataType = DataType.DateTime)]
			public DateTime CreatedOn { get; set; }

			[Column(DataType = DataType.DateTime)]
			public DateTime UpdatedOn { get; set; }
		}

		[ActiveIssue(6081, Configuration = TestProvName.AllSQLite, SkipForLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1{1}but was{1}date IN datetime columns",
			Details = "a DATE column IN a list of DATETIME columns compares text and misses the match == finds; measured on SQLite.MS and SQLite.Classic, the remote contexts pass")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6081")]
		// SQLite compares a date and a datetime column as text, ClickHouse converts the list to the date type; DuckDB is the control
		public void StoredDateInListOfDateTimeColumns([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllDuckDB)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(
			[
				new DateAndDateTimeRow
				{
					Id        = 1,
					OpenedOn  = new DateTime(2026, 6, 1),
					CreatedOn = new DateTime(2026, 6, 1),
					UpdatedOn = new DateTime(2026, 6, 1, 10, 0, 0),
				},
			]);

			var equal = t
				.Count(r => r.OpenedOn == r.CreatedOn);

			equal.ShouldBe(1);

			var inList = t
				.Count(r => r.OpenedOn.In(r.CreatedOn, r.UpdatedOn));

			inList.ShouldBe(1, "date IN datetime columns");
		}

		sealed class FirstCharComparer : IEqualityComparer<string>
		{
			public bool Equals(string? x, string? y) => x?.Length > 0 && y?.Length > 0 && x[0] == y[0];

			public int GetHashCode(string obj) => obj.Length > 0 ? obj[0].GetHashCode() : 0;
		}

		// the comparer cannot be translated: the query either honours it or fails with LinqToDBException, never silently ignores it
		[ActiveIssue(6317, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 3, 4]{1}but was",
			Details = "the comparer is dropped and IN compares exactly, returning no rows; measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6317")]
		public void ContainsWithNonNullComparerIsNotSilentlyIgnored([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var names    = new[] { "Jxxx" };
			var comparer = new FirstCharComparer();

			var expected = Person
				.Where(p => names.Contains(p.FirstName, comparer))
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray();

			expected.ShouldNotBeEmpty();

			var query = db.Person
				.Where(p => names.Contains(p.FirstName, comparer))
				.Select(p => p.ID)
				.OrderBy(id => id);

			int[] result;

			try
			{
				result = query.ToArray();
			}
			catch (LinqToDBException)
			{
				return;
			}

			result.ShouldBe(expected);
		}

		// the comparer cannot be translated: the query either honours it or fails with LinqToDBException, never silently ignores it
		[ActiveIssue(6317, Configurations = [TestProvName.AllAccess, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}10{1}but was",
			Details = "the comparer is dropped and the groups match exactly; measured on Access, DB2, DuckDB, Firebird 5, MySQL 8, Oracle 11, PostgreSQL 18, SqlCe, SQLite, SQL Server 2022 and Sybase; CI also: Informix and SAP HANA")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6317")]
		// ClickHouse and YDB refuse the correlated count with or without a comparer, which the catch below would take for a refused comparer
		public void GroupJoinWithNonNullComparerIsNotSilentlyIgnored([DataSources(TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);

			var comparer = new FirstCharComparer();

			var expected = Person
				.GroupJoin(Person, a => a.FirstName, b => b.FirstName, (a, bs) => bs.Count(), comparer)
				.Sum();

			var query = db.Person
				.GroupJoin(db.Person, a => a.FirstName, b => b.FirstName, (a, bs) => bs.Count(), comparer);

			int[] result;

			try
			{
				result = query.ToArray();
			}
			catch (LinqToDBException)
			{
				return;
			}

			result
				.Sum()
				.ShouldBe(expected);
		}

		sealed class PrefixConverter() : ValueConverter<string?, string?>(v => v == null ? null : "x:" + v, v => v == null ? null : v.Substring(2), true);

		[Table]
		sealed class PrefixedCode
		{
			[PrimaryKey]                                                                                                 public int     Id   { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20), ValueConverter(ConverterType = typeof(PrefixConverter))] public string? Code { get; set; }
		}

		/// <summary>
		/// A value searched in a projected cast of a converted column goes through the column's converter, also when the
		/// cast changes the database type.
		/// </summary>
		[Test]
		public void SequenceContainsCastOfConvertedColumn([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new PrefixedCode { Id = 1, Code = "A" } });

			table
				.Select(t => Sql.Convert(Sql.Types.NVarChar(40), t.Code))
				.Contains("A")
				.ShouldBeTrue();
		}

		[Table]
		sealed class PrefixedCodeWithTitle
		{
			[PrimaryKey]                                                                                                public int     Id    { get; set; }
			[Column(DataType = DataType.VarChar, Length = 20), ValueConverter(ConverterType = typeof(PrefixConverter))] public string? Code  { get; set; }
			[Column(DataType = DataType.NVarChar, Length = 20)]                                                         public string? Title { get; set; }
		}

		/// <summary>
		/// A value searched in a projected concatenation of a converted non-Unicode column and a Unicode one goes
		/// through the converter the projection is read through.
		/// </summary>
		[Test]
		public void SequenceContainsConcatOfConvertedAndUnicodeColumn([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[] { new PrefixedCodeWithTitle { Id = 1, Code = "A", Title = "T" } });

			var concatenated = table
				.Select(t => t.Code + t.Title);

			concatenated
				.Single()
				.ShouldBe("AT");

			concatenated
				.Contains("AT")
				.ShouldBeTrue();
		}

		[Table("LinqDataTypes")]
		sealed class EnumContainsEntity
		{
			public enum TestFieldEnum
			{
				Value1,
				Value2
			}

			[PrimaryKey, Column("ID")]
			public int Id;
			[Column("BigIntValue")]
			public TestFieldEnum TestField;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/273")]
		public void ContainsAnonymousTypeWithEnumField([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var data = new[] { new { TestField = EnumContainsEntity.TestFieldEnum.Value1 }, new { TestField = EnumContainsEntity.TestFieldEnum.Value2 } };
			db.GetTable<EnumContainsEntity>().Where(x => data.Contains(new { TestField = x.TestField })).ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/273")]
		public void ContainsAnonymousTypeWithEnumFieldAndId([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var data = new[] { new {  TestField = EnumContainsEntity.TestFieldEnum.Value1, Field = 10 }, new { TestField = EnumContainsEntity.TestFieldEnum.Value2, Field = 10 } };
			db.GetTable<EnumContainsEntity>().Where(x => data.Contains(new { TestField = x.TestField, Field = x.Id })).ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/273")]
		public void ContainsEnumArray([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var data = new[] { EnumContainsEntity.TestFieldEnum.Value1 };
			db.GetTable<EnumContainsEntity>().Where(x => data.Contains(x.TestField)).ToList();
		}

		[Table]
		sealed class AnonymousKeyEntity
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column] public int? NullValue { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2769")]
		public void ContainsAnonymousKeyFromProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<AnonymousKeyEntity>();
			var criteria = Enumerable.Range(0, 3).Select(i => new {RECORDNAME = i, KEYNUMB = i})
					.ToArray();

			_ = table.Select(a => new
			{
				Alert = a,
				Key = new { RECORDNAME = a.Id, KEYNUMB = a.NullValue.GetValueOrDefault() }
			})
				.Where(a => criteria.Contains(a.Key))
				.Select(a => a.Alert)
				.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/708")]
		public void ContainsInSubqueryWithCapturedParameter([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var id = 1;

			var parents1 =    Parent.Where(_ => _.ParentID == id).Select(_ => _.ParentID);
			var parents2 = db.Parent.Where(_ => _.ParentID == id).Select(_ => _.ParentID);

			var query1 =    Child.Where(_ => parents1.Contains(_.ParentID) && _.ChildID >= 0 && _.ChildID <= 100);
			var query2 = db.Child.Where(_ => parents2.Contains(_.ParentID) && _.ChildID >= 0 && _.ChildID <= 100);

			AreEqual(query1, query2);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/909")]
		public void NotContainsNullableValuesInWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var values = new int?[] { 1, 2, 3 };

			var query = from p in db.GetTable<Parent>()
						where !values.Contains(p.Value1)
						select p;

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/909")]
		public void NotContainsNullableValuesInJoinFilter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var values = new int?[] { 1, 2, 3 };

			var query = from c in db.GetTable<Child>()
						from p in db.GetTable<Parent>()
						where p.ParentID == c.ParentID && !values.Contains(p.Value1)
						select c;

			AssertQuery(query);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/909")]
		public void NotContainsNullableValuesInCorrelatedSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var values = new int?[] { 1, 2, 3 };

			var expected = from c in Child
						   where (from p in Parent
								  where p.ParentID == c.ParentID && (p.Value1 == null || !values.Contains(p.Value1.Value))
								  select p).Any()
						   select c;

			var actual = from c in db.GetTable<Child>()
						 where (from p in db.GetTable<Parent>()
								where p.ParentID == c.ParentID && !values.Contains(p.Value1!.Value)
								select p).Any()
						 select c;

			AreEqual(expected, actual);
		}
	}
}
