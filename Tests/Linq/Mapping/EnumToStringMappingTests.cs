using System;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Linq;
using LinqToDB.Mapping;

using NUnit.Framework;

namespace Tests.Mapping
{
	[TestFixture]
	public class EnumToStringMappingTests : TestBase
	{
		// Register the enum ToString mappings under a dedicated configuration (not the global ""
		// config) so they only apply to this test's MappingSchema and don't leak into the process-wide
		// registry - which, under parallel execution, would perturb other fixtures' conversions.
		const string CONFIG = "EnumToStringMapping";

		public enum StatusEnum
		{
			Unknown = 0,
			Open = 1,
			InProgress = 2,
			Done = 3,
		}

		public enum ColorEnum
		{
			Blue = 0,
			Red = 10,
			Green = 20,
		}

		public enum CMYKEnum
		{
			Cyan = 0,
			Magenta = 10,
			Yellow = 20,
			Black = 40,
		}

		[Table]
		public class EnumToStringTable
		{
			[Column]
			public Guid Id { get; set; }

			[Column]
			public StatusEnum Status { get; set; }

			[Column]
			public ColorEnum Color { get; set; }

			[Column]
			public CMYKEnum CMYKColor { get; set; }
		}

		private static class MyExtensions
		{
			[ExpressionMethod(nameof(StatusEnumToStringImpl))]
			public static string StatusEnumToString(StatusEnum v)
			{
				return v.ToString();
			}

			private static Expression<Func<StatusEnum, string>> StatusEnumToStringImpl()
			{
				return v => v == StatusEnum.Done ? "Done" :
					v == StatusEnum.Open ? "Open" :
					v == StatusEnum.InProgress ? "InProgress" : "Unknown";
			}
		}

		private static void MapEnumToString<T>() where T : struct
		{
			MapEnumToString(typeof(T));
		}

		private static void MapEnumToString(Type type)
		{
			var param  = Expression.Parameter(type, "enum");
			var values = Enum.GetValues(type);
			var list   = (System.Collections.IList)values;
			Expression retE = Expression.Constant(null, typeof(string));

			for (var i = values.Length - 1; i >= 0; i--)
			{
				var v  = list[i]!;
				var eq = Expression.Equal(Expression.Constant(v, type), param);
				retE   = Expression.Condition(eq, Expression.Constant(v.ToString()), retE);
			}

			var lambda = Expression.Lambda(retE, param);

			var toStringMethod = type.GetMethods().First(m => m.Name == "ToString" && m.GetParameters().Length == 0);

			Expressions.MapMember(CONFIG, type, toStringMethod, lambda);
		}

		static EnumToStringMappingTests()
		{
			MapEnumToString<ColorEnum>();
			MapEnumToString<CMYKEnum>();
			Expressions.MapMember(CONFIG, (StatusEnum v) => v.ToString(), v => MyExtensions.StatusEnumToString(v));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2468")]
		public void EnumToStringMemberMappingInPredicate(
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)]
			string context)
		{

			var ms = new MappingSchema(CONFIG);
			using var db = (DataConnection)GetDataContext(context, ms);
			using var itb = db.CreateLocalTable<EnumToStringTable>();
			var dto1 = new EnumToStringTable
			{
				Color = ColorEnum.Blue,
				Id = TestData.Guid1,
				CMYKColor = CMYKEnum.Cyan,
				Status = StatusEnum.Open
			};

			db.Insert(dto1);

			var list = itb
					.Where(x =>
						x.Color.ToString().Contains("Bl")
						&& x.CMYKColor.ToString().Contains("Cya")
						&& x.Status.ToString().Contains("en")
					)
					.ToList();

			Assert.That(list, Has.Count.EqualTo(1));
		}

		public enum NumericKind
		{
			Open   = 1,
			Secret = 2,
		}

		public enum NumericMapValueKind
		{
			[MapValue(1)] Open,
			[MapValue(2)] Secret,
		}

		[Table]
		public class NumericEnumRow
		{
			[PrimaryKey] public int         Id   { get; set; }
			[Column]     public NumericKind Kind { get; set; }
		}

		[Table]
		public class NumericMapValueRow
		{
			[PrimaryKey] public int                 Id   { get; set; }
			[Column]     public NumericMapValueKind Kind { get; set; }
		}

		static NumericEnumRow[] CreateNumericEnumRows()
		{
			return
			[
				new() { Id = 1, Kind = NumericKind.Open },
				new() { Id = 2, Kind = NumericKind.Secret },
			];
		}

		const string MeasuredOn = "Measured on SQLite (MS, Classic), DuckDB, PostgreSQL 9.2, 9.3, 9.5, 18 and 19, SQL Server 2017, 2022 and 2025 (MS client), SqlCe, MySqlConnector 5.7 and 8.0, MariaDB 11, Oracle 11-23 Managed, DB2, Informix (DB2 client), Sybase Managed, SAP HANA native client, ClickHouse (all clients), YDB and Access (ACE OLE DB and ODBC, LibRed accdb)";

		[ActiveIssue(6950, ErrorMessage = "Expected: property Count equal to 1{0}But was:  0",
			Details = "The filter by the member name returns no rows. " + MeasuredOn)]
		[ActiveIssue(6950, Configuration = TestProvName.AllFirebird, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException", ErrorMessage = "conversion error from string \"Open\"",
			Details = "The filter by the member name fails with a conversion error. Measured on Firebird 2.5, 3 and 5; Firebird 4 was not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6950")]
		public void NumericEnumToStringReturnsName([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(CreateNumericEnumRows());

			var query = table.Where(r => r.Kind.ToString() == "Open");

			AssertQuery(query);
		}

		[ActiveIssue(6950, ErrorMessage = "Expected: property Count equal to 1{0}But was:  2",
			Details = "The negated filter by the member name also returns the excluded row. " + MeasuredOn)]
		[ActiveIssue(6950, Configuration = TestProvName.AllFirebird, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException", ErrorMessage = "conversion error from string \"Secret\"",
			Details = "The negated filter by the member name fails with a conversion error. Measured on Firebird 2.5, 3 and 5; Firebird 4 was not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6950")]
		public void NumericEnumToStringNotEqualsName([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(CreateNumericEnumRows());

			var query = table.Where(r => r.Kind.ToString() != "Secret");

			AssertQuery(query);
		}

		[ActiveIssue(6950, ErrorMessage = "Expected: property Count equal to 1{0}But was:  0",
			Details = "The filter by a part of the member name returns no rows. " + MeasuredOn + ", and Firebird 2.5, 3 and 5")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6950")]
		public void NumericEnumToStringContainsPartOfName([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(CreateNumericEnumRows());

			var query = table.Where(r => r.Kind.ToString().Contains("Sec"));

			AssertQuery(query);
		}

		[ActiveIssue(6950, ErrorMessage = "Expected: property Count equal to 1{0}But was:  0",
			Details = "The filter by an interpolated string with the member name returns no rows. " + MeasuredOn + ", and Firebird 2.5, 3 and 5")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6950")]
		public void NumericEnumInInterpolatedStringUsesName([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(CreateNumericEnumRows());

			var query = table.Where(r => $"x{r.Kind}" == "xOpen");

			AssertQuery(query);
		}

		[ActiveIssue(6950, ErrorMessage = "Open <> {0}Secret <> {1}Expected: 0{2}But was:  2",
			Details = "The distinct values are 1 and 2, in any order, instead of the member names. " + MeasuredOn + ", and Firebird 2.5, 3 and 5")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6950")]
		public void NumericEnumToStringDistinctReturnsNames([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(CreateNumericEnumRows());

			var query = table
				.Select(r => r.Kind.ToString())
				.Distinct();

			AssertQuery(query);
		}

		[ActiveIssue(6950, ErrorMessage = "Open <> {0}Secret <> {1}Expected: 0{2}But was:  2",
			Details = "The group keys are 1 and 2, in any order, instead of the member names. " + MeasuredOn + ", and Firebird 2.5, 3 and 5")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6950")]
		public void NumericEnumToStringGroupByKeysAreNames([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(CreateNumericEnumRows());

			var query =
				from r in table
				group r by r.Kind.ToString() into g
				select g.Key;

			AssertQuery(query);
		}

		[ActiveIssue(6950, ErrorMessage = "Expected: property Count equal to 1{0}But was:  2",
			Details = "The negated filter by the member name with a suffix also returns the excluded row. The issue expects #6947 to affect Firebird after a fix. " + MeasuredOn + ", and Firebird 2.5, 3 and 5")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6950")]
		public void NumericMapValueEnumToStringConcatReturnsName([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new NumericMapValueRow { Id = 1, Kind = NumericMapValueKind.Open },
				new NumericMapValueRow { Id = 2, Kind = NumericMapValueKind.Secret },
			});

			var query = table.Where(r => r.Kind.ToString() + "!" != "Open!");

			AssertQuery(query);
		}
	}
}
