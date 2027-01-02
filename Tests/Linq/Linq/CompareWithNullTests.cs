using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Expressions;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class CompareWithNullTests : TestBase
	{
		private static readonly Src[] Data = new[]
		{
			new Src { Id = 100, A = null, B = null, EnumA = null,   EnumB = null,   CEnumA = null,   CEnumB = null   },
			new Src { Id = 101, A = null, B = 1,    EnumA = null,   EnumB = ME.One, CEnumA = null,   CEnumB = CE.One },
			new Src { Id = 110, A = 1,    B = null, EnumA = ME.One, EnumB = null,   CEnumA = CE.One, CEnumB = null   },
			new Src { Id = 111, A = 1,    B = 1,    EnumA = ME.One, EnumB = ME.One, CEnumA = CE.One, CEnumB = CE.One },
			new Src { Id = 112, A = 1,    B = 2,    EnumA = ME.One, EnumB = ME.Two, CEnumA = CE.One, CEnumB = CE.Two },
			new Src { Id = 121, A = 2,    B = 1,    EnumA = ME.Two, EnumB = ME.One, CEnumA = CE.Two, CEnumB = CE.One },
		};

		private readonly MappingSchema mappingSchema = BuildMappingSchema();

		private static MappingSchema BuildMappingSchema()
		{
			var ms = new MappingSchema();
			var entity = new FluentMappingBuilder(ms).Entity<Src>();
			entity.Property(e => e.CEnumA)
				.HasDataType(DataType.VarChar)
				.HasLength(20)
				.HasConversion(v => $"___{v}___", v => Enum.Parse<CE>(v.Substring(3, v.Length - 6)));
			entity.Property(e => e.CEnumB)
				.HasDataType(DataType.VarChar)
				.HasLength(20)
				.HasConversion(v => $"___{v}___", v => Enum.Parse<CE>(v.Substring(3, v.Length - 6)));
			entity.Build();
			return ms;
		}

		private static readonly (Expression<Func<Src, bool>> where, int[] withoutNulls, int[] withNulls)[] _conditions
			= new (Expression<Func<Src, bool>> where, int[] withoutNulls, int[] withNulls)[]
			{
				(x => x.A == x.B, new[] { 111 },      new[] { 100, 111 }),
				(x => x.A != x.B, new[] { 112, 121 }, new[] { 101, 110, 112, 121 }),
				(x => x.A >= x.B, new[] { 111, 121 }, new[] { 111, 121 }),
				(x => x.A >  x.B, new[] { 121 },      new[] { 121 }),
				(x => x.A <= x.B, new[] { 111, 112 }, new[] { 111, 112 }),
				(x => x.A <  x.B, new[] { 112 },      new[] { 112 }),

				(x => !(x.A == x.B), new[] { 112, 121 }, new[] { 101, 110, 112, 121 }),
				(x => !(x.A != x.B), new[] { 111 },      new[] { 100, 111 }),
				(x => !(x.A >= x.B), new[] { 112 },      new[] { 100, 101, 110, 112 }),
				(x => !(x.A >  x.B), new[] { 111, 112 }, new[] { 100, 101, 110, 111, 112 }),
				(x => !(x.A <= x.B), new[] { 121 },      new[] { 100, 101, 110, 121 }),
				(x => !(x.A <  x.B), new[] { 111, 121 }, new[] { 100, 101, 110, 111, 121 }),

				(x => x.EnumA == x.EnumB, new[] { 111 },      new[] { 100, 111 }),
				(x => x.EnumA != x.EnumB, new[] { 112, 121 }, new[] { 101, 110, 112, 121 }),
				(x => x.EnumA >= x.EnumB, new[] { 111, 121 }, new[] { 111, 121 }),
				(x => x.EnumA >  x.EnumB, new[] { 121 },      new[] { 121 }),
				(x => x.EnumA <= x.EnumB, new[] { 111, 112 }, new[] { 111, 112 }),
				(x => x.EnumA <  x.EnumB, new[] { 112 },      new[] { 112 }),

				(x => !(x.EnumA == x.EnumB), new[] { 112, 121 }, new[] { 101, 110, 112, 121 }),
				(x => !(x.EnumA != x.EnumB), new[] { 111 },      new[] { 100, 111 }),
				(x => !(x.EnumA >= x.EnumB), new[] { 112 },      new[] { 100, 101, 110, 112 }),
				(x => !(x.EnumA >  x.EnumB), new[] { 111, 112 }, new[] { 100, 101, 110, 111, 112 }),
				(x => !(x.EnumA <= x.EnumB), new[] { 121 },      new[] { 100, 101, 110, 121 }),
				(x => !(x.EnumA <  x.EnumB), new[] { 111, 121 }, new[] { 100, 101, 110, 111, 121 }),

				(x => x.CEnumA == x.CEnumB, new[] { 111 },      new[] { 100, 111 }),
				(x => x.CEnumA != x.CEnumB, new[] { 112, 121 }, new[] { 101, 110, 112, 121 }),
				(x => x.CEnumA >= x.CEnumB, new[] { 111, 121 }, new[] { 111, 121 }),
				(x => x.CEnumA >  x.CEnumB, new[] { 121 },      new[] { 121 }),
				(x => x.CEnumA <= x.CEnumB, new[] { 111, 112 }, new[] { 111, 112 }),
				(x => x.CEnumA <  x.CEnumB, new[] { 112 },      new[] { 112 }),

				(x => !(x.CEnumA == x.CEnumB), new[] { 112, 121 }, new[] { 101, 110, 112, 121 }),
				(x => !(x.CEnumA != x.CEnumB), new[] { 111 },      new[] { 100, 111 }),
				(x => !(x.CEnumA >= x.CEnumB), new[] { 112 },      new[] { 100, 101, 110, 112 }),
				(x => !(x.CEnumA >  x.CEnumB), new[] { 111, 112 }, new[] { 100, 101, 110, 111, 112 }),
				(x => !(x.CEnumA <= x.CEnumB), new[] { 121 },      new[] { 100, 101, 110, 121 }),
				(x => !(x.CEnumA <  x.CEnumB), new[] { 111, 121 }, new[] { 100, 101, 110, 111, 121 }),
			};

		[Test]
		public void Functional(
			// This test can run in all providers, but it adds 108 tests per provider.
			// As the behaviour is the same everywhere, we can speed things up by
			// only running in a single provider.
			[IncludeDataSources(ProviderName.SQLiteMS)] string context,
			[Values]                                    CompareNulls compareNulls,
			// Use an indirect index into the test case data instead of [ValuesSource].
			// The parameter (tuple including expression) is serialized into the test name
			// when creating baseline file and this would result in path names too long for Windows to handle.
			[Range(0, 35)]                              int index)
		{
			using var db  = GetDataContext(context, o => o.UseMappingSchema(mappingSchema).UseCompareNulls(compareNulls));
			using var src = db.CreateLocalTable(Data);

			var (where, withoutNulls, withNulls) = _conditions[index];

			var conditionStr = new ExpressionPrinter().PrintExpression(where);

			var result = src
				.Where(where)
				.OrderBy(x => x.Id)
				.Select(x => x.Id)
				.TagQuery(conditionStr)
				.ToArray();

			if (compareNulls == CompareNulls.LikeClr)
			{
				var linqResult = Data
					.Where(where.Compile())
					.Select(x => x.Id)
					.ToArray();

				// LikeClr should behave like C#
				result.ShouldBeEquivalentTo(linqResult);
				// Which should be the same as expectations
				result.ShouldBeEquivalentTo(withNulls);
			}
			else
			{
				// As this test uses DB columns only, no parameters, LikeSql and LikeSqlExceptParameters should behave the same way.
				// See `Options` test below for a test case that differentiates them.
				result.ShouldBeEquivalentTo(withoutNulls);
			}
		}

		[Test]
		public void Options(
			// This test can run in all providers, but the same everywhere
			// as we're just testing the compiler options
			[IncludeDataSources(ProviderName.SQLiteMS)] string       context,
			[Values]                                    CompareNulls option)
		{
			using var db  = GetDataContext(context, o => o.UseMappingSchema(mappingSchema).UseCompareNulls(option));
			using var src = db.CreateLocalTable(Data);

			// == null always translates to IS NULL
			var result = src.Where(x => x.A == null).Count();
			result.ShouldBe(2);

			// == default is the same as == null
			result = src.Where(x => x.A == default).Count();
			result.ShouldBe(2);

			// LikeClr should obviously match.
			// LikeSqlExceptParameters sniffs parameters and should translate to IS NULL.
			// LikeSql should translate straight to x.A = p, which should have no result.
			int? p = null;
			result = src.Where(x => x.A == p).Count();
			result.ShouldBe(option == CompareNulls.LikeSql ? 0 : 2);
		}

		[Test]
		public void OracleEmptyStrings(
			[IncludeDataSources(TestProvName.AllOracle)] string      context,
			[Values]                                    CompareNulls option)
		{
			using var db  = GetDataContext(context, o => o.UseCompareNulls(option));
			using var src = db.CreateLocalTable(new[]
			{
				new Src { Id = 1, Text = "abc" },
				new Src { Id = 2, Text = null  },
			});

			// "" is the same as null in Oracle and == ""  should always translates to IS NULL
			int result = src.Where(x => x.Text == "").Select(x => x.Id).FirstOrDefault();
			result.ShouldBe(2);

			// LikeSql should translate straight to x.A = p, which should have no result.
			var p = "";
			result = src.Where(x => x.Text == p).Select(x => x.Id).FirstOrDefault();
			result.ShouldBe(option == CompareNulls.LikeSql ? 0 : 2);
		}

		const int HeadOfficeRegion = 7;

		[Table]
		sealed class RegionalCustomer
		{
			[PrimaryKey] public int  Id       { get; set; }
			[Column    ] public int? RegionId { get; set; }
		}

		[Table]
		sealed class RegionalOrder
		{
			[PrimaryKey] public int Id         { get; set; }
			[Column    ] public int CustomerId { get; set; }
		}

		private static readonly RegionalCustomer[] RegionalCustomers = new[]
		{
			new RegionalCustomer { Id = 1, RegionId = null             },
			new RegionalCustomer { Id = 2, RegionId = 5                },
			new RegionalCustomer { Id = 3, RegionId = HeadOfficeRegion },
		};

		private static readonly RegionalOrder[] RegionalOrders = new[]
		{
			new RegionalOrder { Id = 10, CustomerId = 1 },
			new RegionalOrder { Id = 20, CustomerId = 2 },
			new RegionalOrder { Id = 30, CustomerId = 3 },
		};

		// An optional filter left unset is a parameter that evaluates to NULL, not the NULL literal. Under the default
		// CompareNulls.LikeClr comparing it keeps the CLR meaning: null == 7 is false and null != 7 is true.
		[Test]
		public void UnsetFilterComparedWithConstant([DataSources] string context)
		{
			using var db        = GetDataContext(context);
			using var customers = db.CreateLocalTable(RegionalCustomers);

			int? selectedRegion = null;

			var headOfficeSelected = customers
				.Where(c => Sql.AsSql(selectedRegion) == HeadOfficeRegion);

			var otherRegionSelected = customers
				.Where(c => Sql.AsSql(selectedRegion) != HeadOfficeRegion);

			AssertQuery(headOfficeSelected);
			AssertQuery(otherRegionSelected);
		}

		[ActiveIssue(Configuration = TestProvName.AllNativeAccess, ErrorMessage = "expression not supported.",
			Details = "no-issue: the key folds to ON (1 = 0) only once the parameter is read, after AccessSqlOptimizer.CorrectInnerJoins has run; fails on master too.")]
		[Test]
		public void UnsetFilterInCompositeJoinKey([DataSources] string context)
		{
			using var db        = GetDataContext(context);
			using var customers = db.CreateLocalTable(RegionalCustomers);
			using var orders    = db.CreateLocalTable(RegionalOrders);

			int? selectedRegion = null;

			var query =
				from c in customers
				join o in orders
					on new { c.Id, Region = selectedRegion } equals new { Id = o.CustomerId, Region = (int?)HeadOfficeRegion }
				select o;

			AssertQuery(query);
		}

		[Test]
		public void UnsetFilterNotInRegionList([DataSources] string context)
		{
			using var db        = GetDataContext(context);
			using var customers = db.CreateLocalTable(RegionalCustomers);

			int? selectedRegion = null;

			// an unset filter is found only in the list of a customer without a region, so every other customer is kept
			var query = customers
				.Where(c => !new int?[] { c.RegionId, HeadOfficeRegion }.Contains(selectedRegion));

			AssertQuery(query);
		}

		[ActiveIssue(6356, Configurations = [TestProvName.AllAccess, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird3Plus, TestProvName.AllMySql, TestProvName.AllPostgreSQL, TestProvName.AllSQLite, TestProvName.AllYdb], ErrorMessage = "Count equal to 2{0}But was:{1}4",
			Details = "A nullable comparison used as an IN-list operand stays UNKNOWN, so NULL rows match the IS NULL branch; measured on Access OleDb, ClickHouse, DB2, DuckDB, Firebird 5, MySqlConnector 8.0, PostgreSQL 18, SQLite and YDB")]
		[ActiveIssue(6356, Configurations = [TestProvName.AllSqlServer, TestProvName.AllSybase], ErrorMessage = "Incorrect syntax near the keyword 'IN'",
			Details = "Without a boolean value type the comparison is emitted raw as an IN operand; measured on SQL Server 2022 and Sybase.Managed")]
		[ActiveIssue(6356, Configuration = TestProvName.AllSqlCe, ErrorMessage = "Token in error = IN",
			Details = "Without a boolean value type the comparison is emitted raw as an IN operand; measured on SqlCe")]
		[ActiveIssue(6356, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00907",
			Details = "Without a boolean value type the comparison is emitted raw as an IN operand; measured on Oracle 11 Managed")]
		[ActiveIssue(6356, Configuration = TestProvName.AllFirebirdLess3, ErrorMessage = "Token unknown{0}IN",
			Details = "Without a boolean value type the comparison is emitted raw as an IN operand; measured on CI: Firebird 2.5")]
		[ActiveIssue(6356, Configuration = TestProvName.AllInformix, ErrorMessage = "A syntax error has occurred",
			Details = "Without a boolean value type the comparison is emitted raw as an IN operand; measured on CI: Informix.DB2")]
		[ActiveIssue(6356, Configuration = TestProvName.AllSapHana, ErrorMessage = "incorrect syntax near \"IN\"",
			Details = "Without a boolean value type the comparison is emitted raw as an IN operand; measured on CI: SAP HANA Native/ODBC")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6356")]
		public void NullableComparisonAsPredicateOperandIsFalse([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var value = 1;
			var mine  = new List<bool?> { true, null };

			// a comparison of a nullable column is false, never UNKNOWN, when the column is NULL

			var inListWithNull =
				from p in db.Parent
				where mine.Contains(p.Value1 == value)
				select p.ParentID;

			var inListOfFalse =
				from p in db.Parent
				where new[] { false }.Contains(p.Value1 == value)
				select p.ParentID;

			var notInListOfTrue =
				from p in db.Parent
				where !new[] { true }.Contains(p.Value1 == value)
				select p.ParentID;

			var between =
				from p in db.Parent
				where (p.Value1 > value)
					.Between(false, false)
				select p.ParentID;

			var distinctFromFalse =
				from p in db.Parent
				where (p.Value1 >= value)
					.IsDistinctFrom(false)
				select p.ParentID;

			var notDistinctFromNull =
				from p in db.Parent
				where ((bool?)(p.Value1 >= value))
					.IsNotDistinctFrom(null)
				select p.ParentID;

			AssertQuery(inListWithNull);
			AssertQuery(inListOfFalse);
			AssertQuery(notInListOfTrue);
			AssertQuery(between);
			AssertQuery(distinctFromFalse);
			AssertQuery(notDistinctFromNull);
		}

		[Table]
		sealed class GuardedDocument
		{
			[PrimaryKey] public int  Id         { get; set; }
			[Column    ] public int? OwnerId    { get; set; }
			[Column    ] public int? ReviewerId { get; set; }
		}

		private static readonly GuardedDocument[] GuardedDocuments = new[]
		{
			new GuardedDocument { Id = 1, OwnerId = null, ReviewerId = null },
			new GuardedDocument { Id = 2, OwnerId = null, ReviewerId = 3    },
			new GuardedDocument { Id = 3, OwnerId = 1,    ReviewerId = null },
			new GuardedDocument { Id = 4, OwnerId = 1,    ReviewerId = 1    },
			new GuardedDocument { Id = 5, OwnerId = 1,    ReviewerId = 2    },
			new GuardedDocument { Id = 6, OwnerId = 7,    ReviewerId = null },
			new GuardedDocument { Id = 7, OwnerId = 7,    ReviewerId = 9    },
			new GuardedDocument { Id = 8, OwnerId = 9,    ReviewerId = 9    },
			new GuardedDocument { Id = 9, OwnerId = 2,    ReviewerId = 7    },
		};

		[ActiveIssue(6399, ErrorMessage = "Count equal to 6{0}But was:{1}7",
			Details = "The != expansion drops the OwnerId IS NULL guard from the shared operand, so the NULL/NULL row is returned; measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6399")]
		public void NotEqualOperandSharedAcrossConditionalBranches([DataSources] string context)
		{
			using var db        = GetDataContext(context);
			using var documents = db.CreateLocalTable(GuardedDocuments);

			int? absent     = 7;
			int? substitute = 9;

			var conditionalNotEqualOwner =
				from d in documents
				where (d.OwnerId != absent ? d.ReviewerId : substitute) != d.OwnerId
				select d.Id;

			var ownerNotEqualConditional =
				from d in documents
				where d.OwnerId != (d.OwnerId != absent ? d.ReviewerId : substitute)
				select d.Id;

			var negatedConditionalEqualOwner =
				from d in documents
				where !((d.OwnerId != absent ? d.ReviewerId : substitute) == d.OwnerId)
				select d.Id;

			var nullTestConditionalNotEqualOwner =
				from d in documents
				where (d.OwnerId == null ? substitute : d.ReviewerId) != d.OwnerId
				select d.Id;

			var hasValueConditionalNotEqualOwner =
				from d in documents
				where (d.OwnerId.HasValue ? d.ReviewerId : substitute) != d.OwnerId
				select d.Id;

			AssertQuery(conditionalNotEqualOwner);
			AssertQuery(ownerNotEqualConditional);
			AssertQuery(negatedConditionalEqualOwner);
			AssertQuery(nullTestConditionalNotEqualOwner);
			AssertQuery(hasValueConditionalNotEqualOwner);
		}

		const string UntestedVersions = "Not measured: Access Jet and LibRed.Mdb, DB2 z/OS, Firebird 4, native Informix, MySql.Data, Oracle native and Devart, PostgreSQL 10 to 17, SAP HANA ODBC, SQLite MiniProfiler, SQL Server other than 2017, 2022 and 2025 and System.Data.SqlClient, native Sybase";

		[ActiveIssue(6884, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[3]{1}but was",
			Details = $"The row with a NULL A is not returned, the query finds no rows. Measured on every local provider. {UntestedVersions}")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6884")]
		public void ComparisonAsNullableBoolComparedWithNull(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db  = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var src = db.CreateLocalTable(TernaryNulls);

			// for a NULL A both sides of the AND are UNKNOWN, so the nullable value is NULL
			var ids = src
				.Where(r => Sql.ToNullable(r.A == 3 && r.A != 3) == null)
				.OrderBy(r => r.Id)
				.Select(r => r.Id)
				.ToArray();

			ids.ShouldBe([3]);
		}

		[ActiveIssue(6884, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[3]{1}but was",
			Details = $"The row with a NULL A is not returned, the query finds no rows. Measured on every local provider. {UntestedVersions}")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6884")]
		public void ComparisonCastToNullableBoolComparedWithNull(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db  = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var src = db.CreateLocalTable(TernaryNulls);

			// for a NULL A both sides of the AND are UNKNOWN, so the nullable value is NULL
			var ids = src
#pragma warning disable CS0472 // comparison of bool with null
				.Where(r => (bool?)(r.A == 3 && r.A != 3) == null)
#pragma warning restore CS0472
				.OrderBy(r => r.Id)
				.Select(r => r.Id)
				.ToArray();

			ids.ShouldBe([3]);
		}

		[Table]
		sealed class TernaryNull
		{
			[PrimaryKey] public int  Id { get; set; }
			[Column    ] public int? A  { get; set; }
		}

		private static readonly TernaryNull[] TernaryNulls = new[]
		{
			new TernaryNull { Id = 1, A = 3    },
			new TernaryNull { Id = 2, A = 4    },
			new TernaryNull { Id = 3, A = null },
		};

		[ActiveIssue(6930, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[2, 3]{1}is missing{2}[3]",
			Details = "The == null comparison does not return the row with a NULL A. Measured on every local provider; the != null assertion after it was not reached")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6930")]
		public void LikeSqlNullComparisonOfConditionalKeepsUnknownRows(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db    = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var table = db.CreateLocalTable(TernaryNulls);

			var isNull = table
				.Where(r => (r.A == 3 ? 1 : (int?)null) == null)
				.Select(r => r.Id)
				.ToArray();

			var isNotNull = table
				.Where(r => (r.A == 3 ? 1 : (int?)null) != null)
				.Select(r => r.Id)
				.ToArray();

			isNull.ShouldBe([2, 3], ignoreOrder: true);
			isNotNull.ShouldBe([1]);
		}

		[ActiveIssue(6930, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[1, 3]{1}is missing{2}[3]",
			Details = "The comparison with the else value does not return the row with a NULL A. Measured on every local provider")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6930")]
		public void LikeSqlElseValueComparisonOfConditionalKeepsUnknownRows(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db    = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var table = db.CreateLocalTable(TernaryNulls);

			var ids = table
				.Where(r => (!(r.A < 4) ? 1 : 0) == 0)
				.Select(r => r.Id)
				.ToArray();

			ids.ShouldBe([1, 3], ignoreOrder: true);
		}

		[Table]
		sealed class ZeroAsNullItem
		{
			[PrimaryKey] public int  Id     { get; set; }
			[Column    ] public int  Code   { get; set; }
			[Column    ] public int? Amount { get; set; }
		}

		[ActiveIssue(6948, Configurations = [TestProvName.AllAccess, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllYdb], SkipForLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1]{1}but was",
			Details = $"== with a literal that the mapping writes as NULL finds no rows; the != assertion after it was not reached. Measured on the direct contexts of every local provider except ClickHouse. {UntestedVersions}")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6948")]
		public void LiteralMappedToNullComparesAsIsNull([DataSources] string context)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<ZeroAsNullItem>()
				.Property(e => e.Code)
				.HasDataType(DataType.Int32)
				.IsNullable()
				.HasConversion(v => v == 0 ? (int?)null : v, p => p ?? 0, handlesNulls: true)
				.Build();

			using var db    = GetDataContext(context, ms);
			using var items = db.CreateLocalTable(new[]
			{
				new ZeroAsNullItem { Id = 1, Code = 0, Amount = 5    },
				new ZeroAsNullItem { Id = 2, Code = 5, Amount = null },
			});

			int? absent = null;

			var control = items
				.Where(i => i.Amount == absent)
				.Select(i => i.Id)
				.ToArray();

			control.ShouldBe([2]);

			var equal = items
				.Where(i => i.Code == 0)
				.Select(i => i.Id)
				.ToArray();

			var notEqual = items
				.Where(i => i.Code != 0)
				.Select(i => i.Id)
				.ToArray();

			equal.ShouldBe([1]);
			notEqual.ShouldBe([2]);
		}

		[Table]
		sealed class CompareNullsNameRow
		{
			[PrimaryKey         ] public int     Id        { get; set; }
			[Column(Length = 20)] public string? FirstName { get; set; }
		}

		private static readonly CompareNullsNameRow[] CompareNullsNameRows = new[]
		{
			new CompareNullsNameRow { Id = 1, FirstName = "A"  },
			new CompareNullsNameRow { Id = 2, FirstName = "B"  },
			new CompareNullsNameRow { Id = 3, FirstName = null },
		};

		[ActiveIssue(6683, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be empty but had{0}2{1}items",
			Details = "!= with a column of the empty LEFT JOIN returns the rows with a non-NULL FirstName. Measured on every local provider except YDB, which refuses the join")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6683")]
		public void RemovedEmptyLeftJoinColumnsCompareAsSqlNull(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var t  = db.CreateLocalTable(CompareNullsNameRows);

			var joinedIsNull =
				from x in t
				from a in t.LeftJoin(a => false)
				where a.FirstName == null
				select x.Id;

			var ownIsNull =
				from x in t
				where x.FirstName == null
				select x.Id;

			joinedIsNull
				.ToArray()
				.ShouldBe([1, 2, 3], ignoreOrder: true);
			ownIsNull
				.ToArray()
				.ShouldBe([3]);

			var notEqual =
				from x in t
				from a in t.LeftJoin(a => false)
				where a.FirstName != x.FirstName
				select x.Id;

			notEqual
				.ToArray()
				.ShouldBeEmpty();
		}

		[ActiveIssue(6683, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be empty but had{0}2{1}items",
			Details = "!= with a function over a column of the empty LEFT JOIN returns the rows with a non-NULL FirstName. Measured on every local provider except YDB, which refuses the join")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllYdb, ErrorMessage = ErrorHelper.Error_Join_Without_Condition)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6683")]
		public void FunctionOverRemovedEmptyLeftJoinColumnsComparesAsSqlNull(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var t  = db.CreateLocalTable(CompareNullsNameRows);

			var query =
				from x in t
				from a in t.LeftJoin(a => false)
				where a.FirstName!.ToUpper() != x.FirstName
				select x.Id;

			query
				.ToArray()
				.ShouldBeEmpty();
		}

		[Table]
		sealed class SubQueryKeyRow
		{
			[PrimaryKey] public int  Id { get; set; }
			[Column    ] public int? V  { get; set; }
		}

		// the sub-query on Id == V finds no row for 1 and 3, so it is NULL there
		private static readonly SubQueryKeyRow[] SubQueryKeyRows = new[]
		{
			new SubQueryKeyRow { Id = 1, V = null },
			new SubQueryKeyRow { Id = 2, V = 3    },
			new SubQueryKeyRow { Id = 3, V = null },
			new SubQueryKeyRow { Id = 4, V = 5    },
			new SubQueryKeyRow { Id = 5, V = 5    },
			new SubQueryKeyRow { Id = 6, V = 1    },
		};

		[ActiveIssue(6781, Configurations = [TestProvName.AllAccess, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[2, 6]{1}is missing{2}[1, 3]",
			Details = $"The rows whose sub-query is NULL are returned too. Measured on every local provider; SqlCe returns the right rows, ClickHouse and YDB refuse the query. {UntestedVersions}")]
		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6781")]
		public void NegatedOrderingComparisonWithSubQueryKeepsSqlNullSemantics(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var t  = db.CreateLocalTable(SubQueryKeyRows);

			var control = t
				.Where(p => t.Where(x => x.Id == p.V).Max(x => (int?)x.Id) <= 3)
				.Select(p => p.Id)
				.ToArray();

			control.ShouldBe([2, 6], ignoreOrder: true);

			var ids = t
				.Where(p => !(t.Where(x => x.Id == p.V).Max(x => (int?)x.Id) > 3))
				.Select(p => p.Id)
				.ToArray();

			ids.ShouldBe([2, 6], ignoreOrder: true);
		}

		[ActiveIssue(6781, Configurations = [TestProvName.AllAccess, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[2, 4, 5]{1}is missing{2}[1, 3]",
			Details = $"The rows whose sub-query is NULL are returned too. Measured on every local provider; SqlCe returns the right rows, ClickHouse and YDB refuse the query. {UntestedVersions}")]
		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6781")]
		public void NegatedLessThanComparisonWithSubQueryKeepsSqlNullSemantics(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var t  = db.CreateLocalTable(SubQueryKeyRows);

			var ids = t
				.Where(p => !(t.Where(x => x.Id == p.V).Max(x => (int?)x.Id) < 3))
				.Select(p => p.Id)
				.ToArray();

			ids.ShouldBe([2, 4, 5], ignoreOrder: true);
		}

		[ActiveIssue(6781, Configurations = [TestProvName.AllAccess, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[2, 6]{1}is missing{2}[1, 3]",
			Details = $"The rows whose sub-query is NULL are returned too. Measured on every local provider; SqlCe returns the right rows, ClickHouse and YDB refuse the query. {UntestedVersions}")]
		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6781")]
		public void NegatedComparisonWithNonNullableAggregateSubQueryKeepsSqlNullSemantics(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var t  = db.CreateLocalTable(SubQueryKeyRows);

			var ids = t
				.Where(p => !(t.Where(x => x.Id == p.V).Max(x => x.Id) > 3))
				.Select(p => p.Id)
				.ToArray();

			ids.ShouldBe([2, 6], ignoreOrder: true);
		}

		[ActiveIssue(6781, Configurations = [TestProvName.AllAccess, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[2, 6]{1}is missing{2}[1, 3]",
			Details = $"The rows whose sub-query is NULL are returned too. Measured on every local provider; SqlCe returns the right rows, ClickHouse and YDB refuse the query. {UntestedVersions}")]
		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6781")]
		public void NegatedComparisonWithProjectedSubQueryKeepsSqlNullSemantics(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var t  = db.CreateLocalTable(SubQueryKeyRows);

			var ids = t
				.Select(p => new
				{
					p.Id,
					Max = t
						.Where(x => x.Id == p.V)
						.Max(x => (int?)x.Id),
				})
				.Where(r => !(r.Max > 3))
				.Select(r => r.Id)
				.ToArray();

			ids.ShouldBe([2, 6], ignoreOrder: true);
		}

		[ActiveIssue(6781, Configurations = [TestProvName.AllAccess, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllMySql, TestProvName.AllOracle12Plus, TestProvName.AllPostgreSQL, TestProvName.AllSQLite, TestProvName.AllSqlServer], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be (ignoring order){0}[2, 6]{1}is missing{2}[1, 3]",
			Details = $"The rows whose sub-query is NULL are returned too. Measured on every local provider; ClickHouse, Informix, Oracle 11, SAP HANA, SqlCe and YDB return the right rows, Sybase refuses the query. {UntestedVersions}")]
		[ThrowsRequiredOuterJoins(TestProvName.AllSybase)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6781")]
		public void NegatedComparisonWithFirstOrDefaultSubQueryKeepsSqlNullSemantics(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var t  = db.CreateLocalTable(SubQueryKeyRows);

			var ids = t
				.Where(p => !(t.Where(x => x.Id == p.V).Select(x => (int?)x.Id).FirstOrDefault() > 3))
				.Select(p => p.Id)
				.ToArray();

			ids.ShouldBe([2, 6], ignoreOrder: true);
		}

		public class Src
		{
			public int     Id     { get; set; }
			public int?    A      { get; set; }
			public int?    B      { get; set; }
			public ME?     EnumA  { get; set; }
			public ME?     EnumB  { get; set; }
			public CE?     CEnumA { get; set; }
			public CE?     CEnumB { get; set; }
			public string? Text   { get; set; }
		}

		public enum ME { [MapValue("A")] One, [MapValue("B")] Two }

		public enum CE { One, Two }

		enum EnumFilterValue
		{
			Value1,
			Value2
		}

		sealed class EnumFilterEntity
		{
			[PrimaryKey] public int Id { get; set; }

			public EnumFilterValue? MyEnum;
			public EnumFilterValue  MyEnum2;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void NullableEnumNotEqualAddsIsNull([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<EnumFilterEntity>();

			var qry =
					from p in db.GetTable<EnumFilterEntity>()
					where p.MyEnum != EnumFilterValue.Value1
					select p;

			Assert.That(qry.ToSqlQuery().Sql, Does.Contain("NULL"));

			qry.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void NullableEnumValueDoubleNegatedContainsAddsNoIsNull([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<EnumFilterEntity>();

			var filter = new[] {EnumFilterValue.Value2};

			var qry =
					from p in db.GetTable<EnumFilterEntity>()
					where !!filter.Contains(p.MyEnum!.Value)
					select p;

			Assert.That(qry.ToSqlQuery().Sql, Does.Not.Contain("NULL"));

			qry.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void NonNullableEnumNotEqualHasNoIsNull([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<EnumFilterEntity>();

			var qry =
					from p in db.GetTable<EnumFilterEntity>()
					where p.MyEnum2 != EnumFilterValue.Value1
					select p;

			Assert.That(qry.ToSqlQuery().Sql, Does.Not.Contain("NULL"));

			qry.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void NonNullableEnumNotContainsHasNoIsNull([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<EnumFilterEntity>();

			var filter = new[] {EnumFilterValue.Value2};

			var qry =
					from p in db.GetTable<EnumFilterEntity>()
					where !filter.Contains(p.MyEnum2)
					select p;

			Assert.That(qry.ToSqlQuery().Sql, Does.Not.Contain("NULL"));

			qry.ToArray();
		}

		static LinqDataTypes2 ClearStringValue(LinqDataTypes2 data)
		{
			data = data.Clone();
			data.StringValue = null;
			return data;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void NullableBigIntNotEqualConstant([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(ClearStringValue,
				   Types2.Where(_ => _.BigIntValue != 2),
				db.Types2.Where(_ => _.BigIntValue != 2));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void NullableBoolNegatedValue([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(ClearStringValue,
				   Types2.Where(_ => !_.BoolValue!.Value),
				db.Types2.Where(_ => !_.BoolValue!.Value));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void NullableBoolNotEqualTrue([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(ClearStringValue,
				   Types2.Where(_ => (_.BoolValue ?? false) != true),
				db.Types2.Where(_ => _.BoolValue != true));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void NotContainsNullableBigInt([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var bigintFilter = new long?[] {2};

			AreEqual(ClearStringValue,
				   Types2.Where(_ => !bigintFilter.Contains(_.BigIntValue)),
				db.Types2.Where(_ => !bigintFilter.Contains(_.BigIntValue)));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void NotContainsNullableBigIntWithLikeSqlNulls([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(CompareNulls.LikeSql));
			var bigintFilter = new long?[] {2};

			AreEqual(ClearStringValue,
				   Types2.Where(_ => !bigintFilter.Contains(_.BigIntValue) && _.BigIntValue != null),
				db.Types2.Where(_ => !bigintFilter.Contains(_.BigIntValue)));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void NotContainsNullableBool([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var boolFilter = new bool?[] {true};

			AreEqual(ClearStringValue,
				   Types2.Where(_ => !boolFilter.Contains(_.BoolValue)),
				db.Types2.Where(_ => !boolFilter.Contains(_.BoolValue)));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void ContainsEqualsFalseNullableBigInt([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var bigintFilter = new long?[] {2};

			AreEqual(ClearStringValue,
				   Types2.Where(_ => bigintFilter.Contains(_.BigIntValue) == false),
				db.Types2.Where(_ => bigintFilter.Contains(_.BigIntValue) == false));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void ContainsEqualsFalseNullableBool([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var boolFilter = new bool?[] {true};

			AreEqual(ClearStringValue,
				   Types2.Where(_ => boolFilter.Contains(_.BoolValue) == false),
				db.Types2.Where(_ => boolFilter.Contains(_.BoolValue) == false));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void ContainsNotEqualTrueNullableBigInt([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var bigintFilter = new long?[] {2};

			AreEqual(ClearStringValue,
				   Types2.Where(_ => bigintFilter.Contains(_.BigIntValue) != true),
				db.Types2.Where(_ => bigintFilter.Contains(_.BigIntValue) != true));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void ContainsNotEqualTrueNullableBool([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var boolFilter   = new bool? [] {true};

			AreEqual(ClearStringValue,
				   Types2.Where(_ => boolFilter.Contains(_.BoolValue) != true),
				db.Types2.Where(_ => boolFilter.Contains(_.BoolValue) != true));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void ContainsNullableBigInt([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var bigintFilter = new long?[] {2};

			AreEqual(ClearStringValue,
				   Types2.Where(_ => bigintFilter.Contains(_.BigIntValue)),
				db.Types2.Where(_ => bigintFilter.Contains(_.BigIntValue)));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void ContainsNullableBool([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var boolFilter   = new bool? [] {true};

			AreEqual(ClearStringValue,
				   Types2.Where(_ => boolFilter.Contains(_.BoolValue)),
				db.Types2.Where(_ => boolFilter.Contains(_.BoolValue)));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void ContainsEqualsTrueNullableBigInt([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var bigintFilter = new long?[] {2};

			AreEqual(ClearStringValue,
				   Types2.Where(_ => bigintFilter.Contains(_.BigIntValue) == true),
				db.Types2.Where(_ => bigintFilter.Contains(_.BigIntValue) == true));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/358")]
		public void ContainsEqualsTrueNullableBool([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var boolFilter   = new bool? [] {true};

			AreEqual(ClearStringValue,
				   Types2.Where(_ => boolFilter.Contains(_.BoolValue) == true),
				db.Types2.Where(_ => boolFilter.Contains(_.BoolValue) == true));
		}
	}
}
