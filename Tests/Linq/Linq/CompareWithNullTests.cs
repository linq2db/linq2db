using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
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

		enum OppositeKind
		{
			[MapValue(1)] First  = 10,
			[MapValue(2)] Second = 20,
		}

		sealed class OppositeRow
		{
			[PrimaryKey]          public int           Id   { get; set; }
			[Column]              public int?          A    { get; set; }
			[Column]              public int?          B    { get; set; }
			[Column(Length = 10)] public string?       Text { get; set; }
			[Column]              public OppositeKind? Kind { get; set; }
		}

		static readonly OppositeRow[] OppositeRows =
		[
			new() { Id = 1 },
			new() { Id = 2, A = 3 },
			new() { Id = 3,        B = 1, Text = "a" },
			new() { Id = 4, A = 3, B = 1, Text = "a",  Kind = OppositeKind.First },
			new() { Id = 5, A = 5, B = 5, Text = "b",  Kind = OppositeKind.Second },
			new() { Id = 6, A = 1, B = 7, Text = "ab" },
		];

		// A condition ORed with its opposite, and the ids of the rows for which it isn't UNKNOWN in SQL.
		static readonly (Expression<Func<OppositeRow, bool>> Condition, int[] Known)[] OppositeConditions =
		[
			(r => r.A == 3 || r.A != 3,                                 [2, 4, 5, 6]),
			(r => r.A > 3 || !(r.A > 3),                                [2, 4, 5, 6]),
			(r => r.A == r.B || r.A != r.B,                             [4, 5, 6]),
			(r => !(r.A == 3 && r.A != 3),                              [2, 4, 5, 6]),
			(r => (r.A == 3 && r.B == 1) || !(r.A == 3 && r.B == 1),    [4, 5, 6]),
			(r => (r.A != 3 && r.Id > 0) || !(r.A != 3 && r.Id > 0),    [2, 4, 5, 6]),
			(r => string.Compare(r.Text, "a") > 0
				|| string.Compare(r.Text, "a") <= 0,                    [3, 4, 5, 6]),
			(r => r.Kind == OppositeKind.First
				|| !(r.Kind == OppositeKind.First),                     [4, 5]),
		];

		static int[] SelectIds(IQueryable<OppositeRow> query)
		{
			return query
				.OrderBy(r => r.Id)
				.Select(r => r.Id)
				.ToArray();
		}

		[Test]
		public void OppositeComparisonsKeepUnknown(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			// compared as a whole, so that a failure names every wrong condition
			var expected = OppositeConditions
				.Select(c => $"{string.Join(",", c.Known)} <- {c.Condition}")
				.ToArray();
			var actual = OppositeConditions
				.Select(c => $"{string.Join(",", SelectIds(tb.Where(c.Condition)))} <- {c.Condition}")
				.ToArray();

			actual.ShouldBe(expected);
		}

		[Test]
		public void OppositeComparisonsAreTrueLikeClr([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(CompareNulls.LikeClr));
			using var tb = db.CreateLocalTable(OppositeRows);

			foreach (var (condition, _) in OppositeConditions)
			{
				var ids = SelectIds(tb.Where(condition));

				ids.ShouldBe([1, 2, 3, 4, 5, 6], condition.ToString());
			}
		}

		[Test]
		public void OppositeComparisonsOverOuterJoin(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			// B finds rows 1 (twice) and 5, and no row for 7 or NULL
			var query =
				from l in tb
				from r in tb.LeftJoin(r => r.Id == l.B)
				where r.Id == 5 || r.Id != 5
				orderby l.Id
				select l.Id;

			query
				.ToArray()
				.ShouldBe([3, 4, 5]);
		}

		[Test]
		public void OppositeComparisonsWithParameter(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls,
			[Values]                                                             bool         nullFirst)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			// LikeSqlExceptParameters turns a comparison with a NULL parameter into a null check
			int[] forNull = compareNulls == CompareNulls.LikeSql ? [] : [1, 2, 3, 4, 5, 6];

			int?[] values = nullFirst ? [null, 3, null] : [3, null, 3];

			foreach (var value in values)
			{
				var ids = SelectIds(tb.Where(r => r.A == value || r.A != value));

				ids.ShouldBe(value == null ? forNull : [2, 4, 5, 6]);
			}
		}

		[Test]
		public void OppositeComparisonsInDelete(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			tb.Delete(r => r.A == 3 || r.A != 3);

			SelectIds(tb)
				.ShouldBe([1, 3]);
		}

		[Test]
		public void OppositeComparisonsNegatedAfterSelect(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			var query = tb
				.Select(r => new { r.Id, Never = r.A == 3 && r.A != 3 })
				.Where(r => !r.Never)
				.OrderBy(r => r.Id)
				.Select(r => r.Id);

			query
				.ToArray()
				.ShouldBe([2, 4, 5, 6]);
		}

		// The pair is dropped from a filter only where no NOT can turn its UNKNOWN into TRUE.
		[Test]
		public void OppositeComparisonsNegatedInFilter(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			var where = tb
				.Where(r => r.Id < 5 && !(r.Id > 0 && r.A == 3 && r.A != 3));
#pragma warning disable MA0213 // Simplify negated boolean expression: the negation is under test
			// two NOTs, so the pair isn't TRUE for a row with a NULL
			var twice = tb
				.Where(r => !(r.Id > 4 || !(r.A == 3 || r.A != 3)));
#pragma warning restore MA0213
			var join =
				from l in tb
				from r in tb.LeftJoin(r => r.Id == l.Id && !(r.A == 3 && r.A != 3))
				where r != null
				select l;
			var having =
				from r in tb
				group r by r.Id into g
				where !(g.Max(r => r.A) == 3 && g.Max(r => r.A) != 3)
				select g.Key;

			SelectIds(where)
				.ShouldBe([2, 4]);
			SelectIds(twice)
				.ShouldBe([2, 4]);
			SelectIds(join)
				.ShouldBe([2, 4, 5, 6]);
			having
				.ToArray()
				.ShouldBe([2, 4, 5, 6], ignoreOrder: true);
		}

		// Both reads of Never, and of Always, become the same condition object in the join condition.
		// The optimizer decides this for every provider alike, so SQLite and PostgreSQL are checked only.
		[Test]
		public void OppositeComparisonsReadTwice(
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL)] string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)]           CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			var selected = tb
				.Select(r => new { r.Id, Never = r.A == 3 && r.A != 3, Always = r.A == 3 || r.A != 3 });

			IQueryable<int>[] queries =
			[
				tb.InnerJoin(selected, (l, r) => r.Id == l.Id && (r.Never || l.Id > 0) && !r.Never, (l, r) => l.Id),
				tb.InnerJoin(selected, (l, r) => r.Id == l.Id && !r.Never && (r.Never || l.Id > 0), (l, r) => l.Id),
				tb.InnerJoin(selected, (l, r) => r.Id == l.Id && (!r.Always || l.Id > 0) && r.Always, (l, r) => l.Id),
				tb.InnerJoin(selected, (l, r) => r.Id == l.Id && r.Always && (!r.Always || l.Id > 0), (l, r) => l.Id),
				tb.InnerJoin(selected, (l, r) => r.Id == l.Id && (r.Never ? l.Id > 9 : l.Id > 0) && !r.Never, (l, r) => l.Id),
				tb.InnerJoin(selected, (l, r) => r.Id == l.Id && !r.Never && (r.Never ? l.Id > 9 : l.Id > 0), (l, r) => l.Id),
				tb
					.LeftJoin(selected, (l, r) => r.Id == l.Id && (r.Never || l.Id > 0) && !r.Never, (l, r) => new { l.Id, Joined = (int?)r.Id })
					.Where(r => r.Joined != null)
					.Select(r => r.Id),
			];

			foreach (var query in queries)
			{
				query
					.ToArray()
					.ShouldBe([2, 4, 5, 6], ignoreOrder: true, customMessage: query.Expression.ToString());
			}
		}

		// A conditional takes its second branch for UNKNOWN.
		[Test]
		public void OppositeComparisonsInConditional(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			var always = tb
				.Where(r => (r.A == 3 || r.A != 3) ? r.Id > 1 : r.Id == 1);
#pragma warning disable MA0213 // Simplify negated boolean expression: the negation is under test
			var notNever = tb
				.Where(r => !(r.A == 3 && r.A != 3) ? r.Id > 1 : r.Id == 1);
#pragma warning restore MA0213
			var never = tb
				.Where(r => (r.A == 3 && r.A != 3) ? r.Id == 1 : r.Id > 1);
			var nullBranch = tb
				.Where(r => ((r.A == 3 && r.A != 3) ? 1 : (int?)null) == null);

			SelectIds(always)
				.ShouldBe([1, 2, 4, 5, 6]);
			SelectIds(notNever)
				.ShouldBe([1, 2, 4, 5, 6]);
			SelectIds(never)
				.ShouldBe([2, 3, 4, 5, 6]);
			SelectIds(nullBranch)
				.ShouldBe([1, 2, 3, 4, 5, 6]);
		}

		[Test]
		public void OppositeComparisonsSelected(
			[DataSources] string       context,
			[Values]      CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			var query =
				from r in tb
				orderby r.Id
				select new
				{
					r.Id,
					Always = r.A == 3 || r.A != 3,
					Never  = r.A == 3 && r.A != 3,
				};

			var rows = query.ToArray();

			// a selected condition is false for UNKNOWN, as a selected r.A == 3 is
			int[] always = compareNulls == CompareNulls.LikeClr ? [1, 2, 3, 4, 5, 6] : [2, 4, 5, 6];

			rows
				.Where(r => r.Always)
				.Select(r => r.Id)
				.ShouldBe(always);
			rows.ShouldAllBe(r => !r.Never);
		}

		// SQLite and PostgreSQL compare conditions and rows as they are, without a CASE or a rewrite by column.
		[Test]
		public void OppositeComparisonsOfConditionsAndRows(
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL)] string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)]           CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			(Expression<Func<OppositeRow, bool>> Condition, int[] Known)[] conditions =
			[
				(r => (r.A != 3) == (r.Id == 1) || (r.A != 3) != (r.Id == 1),              [2, 4, 5, 6]),
				(r => (r.Id == 1 ? r.A == 3 : r.A == 5)
					|| !(r.Id == 1 ? r.A == 3 : r.A == 5),                                 [2, 4, 5, 6]),
				(r => (r.Id == 1 ? r.A == 3 : r.Id == 2)
					|| !(r.Id == 1 ? r.A == 3 : r.Id == 2),                                [2, 3, 4, 5, 6]),
				(r => Convert.ToInt32(r.A == 3) == 1 || Convert.ToInt32(r.A == 3) != 1,    [2, 4, 5, 6]),
				(r => r.B == null
					|| Convert.ToInt32(r.A == 3) == 1 || Convert.ToInt32(r.A == 3) != 1,   [1, 2, 4, 5, 6]),
				(r => r.B != null
					&& (Convert.ToInt32(r.A == 3) == 1 || Convert.ToInt32(r.A == 3) != 1), [4, 5, 6]),

				// row 1 is the only one with an equal Id, so the NULL of row 3 doesn't matter
				(r => Sql.Row(r.A, r.Id) == Sql.Row((int?)3, 1)
					|| Sql.Row(r.A, r.Id) != Sql.Row((int?)3, 1),                          [2, 3, 4, 5, 6]),
				(r => Sql.Row(1, (int?)3).Between(Sql.Row(r.Id, r.A), Sql.Row(9, (int?)9))
					|| !(Sql.Row(1, (int?)3).Between(Sql.Row(r.Id, r.A), Sql.Row(9, (int?)9))), [2, 3, 4, 5, 6]),
				(r => Sql.Row(1, (int?)3).Between(Sql.Row(0, (int?)0), Sql.Row(r.Id, r.A))
					|| !(Sql.Row(1, (int?)3).Between(Sql.Row(0, (int?)0), Sql.Row(r.Id, r.A))), [2, 3, 4, 5, 6]),
				(r => Sql.Row(r.Id, r.A).Between(Sql.Row(1, (int?)0), Sql.Row(1, (int?)9))
					|| !(Sql.Row(r.Id, r.A).Between(Sql.Row(1, (int?)0), Sql.Row(1, (int?)9))), [2, 3, 4, 5, 6]),
				(r => (Sql.Row(r.Id, r.A).In(Sql.Row(1, (int?)3)) && r.Id > 0)
					|| !(Sql.Row(r.Id, r.A).In(Sql.Row(1, (int?)3)) && r.Id > 0),          [2, 3, 4, 5, 6]),
				(r => (Sql.Row(1, (int?)3).In(Sql.Row(r.Id, r.A)) && r.Id > 0)
					|| !(Sql.Row(1, (int?)3).In(Sql.Row(r.Id, r.A)) && r.Id > 0),          [2, 3, 4, 5, 6]),
			];

			var expected = conditions
				.Select(c => $"{string.Join(",", c.Known)} <- {c.Condition}")
				.ToArray();
			var actual = conditions
				.Select(c => $"{string.Join(",", SelectIds(tb.Where(c.Condition)))} <- {c.Condition}")
				.ToArray();

			actual.ShouldBe(expected);
		}

		[Test]
		public void OppositeComparisonsOfSelectedCondition(
			[DataSources]                                                        string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			var queries = new[]
			{
				tb.Select(r => new { r.Id, Selected = r.A == 3 }),
				tb.Select(r => new { r.Id, Selected = r.A != 3 }),
				tb
					.Select(r => new { r.Id, Selected = r.A == 3 })
					.Select(r => new { r.Id, Selected = !r.Selected }),
				tb.Select(r => new { r.Id, Selected = r.A > 3 }),
				tb.Select(r => new { r.Id, Selected = r.A != r.B }),
				tb.Select(r => new { r.Id, Selected = r.A == 3 && r.B != 1 }),
				tb.Select(r => new { r.Id, Selected = r.Id == 1 ? r.A == 3 : r.A == 5 }),
				tb.Select(r => new { r.Id, Selected = (r.Id == 1 ? r.A == 3 : r.A == 5) == (r.Id > 2) }),
			};

			foreach (var query in queries)
			{
				// A provider can select UNKNOWN as NULL or as false. The second filter means the same, but is not an opposite pair.
				var pair   = query.Where(r => r.Selected || !r.Selected);
				var noPair = query.Where(r => r.Selected || (!r.Selected && r.Id > 0));

				var ids = pair
					.OrderBy(r => r.Id)
					.Select(r => r.Id)
					.ToArray();
				var expected = noPair
					.OrderBy(r => r.Id)
					.Select(r => r.Id)
					.ToArray();

				ids.ShouldBe(expected, query.Expression.ToString());
			}
		}

		// SQLite and PostgreSQL select an UNKNOWN conditional as NULL, other providers can select a known value for it.
		[Test]
		public void OppositeComparisonsOfConditionInSubquery(
			[IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllPostgreSQL)] string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)]           CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			var selected = tb.Select(r => new { r.Id, Selected = r.Id == 1 ? r.A == 3 : r.A == 5 });
			var known    = tb.Select(r => new { Id = r.Id + 10, Selected = r.Id == 3 });

			// a selected comparison is a CASE that returns false for UNKNOWN
			var comparison = tb
				.Select(r => new { r.Id, Selected = r.A == 3 })
				.Where(r => r.Selected || !r.Selected)
				.Select(r => r.Id);
			var distinct = selected
				.Distinct()
				.Where(r => r.Selected || !r.Selected)
				.Select(r => r.Id);
			var cte = selected
				.AsCte()
				.Where(r => r.Selected || !r.Selected)
				.Select(r => r.Id);
			var union = known
				.Concat(selected)
				.Where(r => r.Selected || !r.Selected)
				.Select(r => r.Id);

			comparison
				.ToArray()
				.ShouldBe([1, 2, 3, 4, 5, 6], ignoreOrder: true);
			distinct
				.ToArray()
				.ShouldBe([2, 4, 5, 6], ignoreOrder: true);
			cte
				.ToArray()
				.ShouldBe([2, 4, 5, 6], ignoreOrder: true);
			union
				.ToArray()
				.ShouldBe([2, 4, 5, 6, 11, 12, 13, 14, 15, 16], ignoreOrder: true);
		}

		// The optimizer decides this for every provider alike, so the SQL text is checked on SQLite only.
		[Test]
		public void OppositeComparisonsFoldWithoutNull(
			[IncludeDataSources(true, TestProvName.AllSQLite)]                   string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			var notNullColumn = tb
				.Where(r => r.Id == 3 || r.Id != 3);
			var nullAccepted = tb
				.Where(r => r.A == null || r.A == 3 || r.A != 3);
			var nullRejected = tb
				.Where(r => r.A != null && (r.A == 3 || r.A != 3));
			// below a NOT only a pair that can't be UNKNOWN is folded
			var nullCheckInGroup = tb
				.Select(r => new { r.Id, Never = (r.A == null || r.A > 3) && !(r.A == null || r.A > 3) })
				.Where(r => !r.Never)
				.Select(r => r.Id);

			// conditions used as a value that can't be UNKNOWN, and a column declared as not NULL by the query
			var notNullCondition = tb
				.Select(r => new { r.Id, IsThree = r.Id == 3 })
				.Where(r => r.IsThree || !r.IsThree)
				.Select(r => r.Id);
			var notNullBranches = tb
				.Where(r => (r.A == 3 ? r.Id == 2 : r.Id == 1) || !(r.A == 3 ? r.Id == 2 : r.Id == 1));
			var declaredNotNull = tb
				.Where(r => Sql.AsNotNull(r.A) == 3 || Sql.AsNotNull(r.A) != 3);

			notNullCondition
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("WHERE");
			notNullBranches
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("WHERE");
			declaredNotNull
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("WHERE");

			notNullColumn
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("WHERE");
			nullAccepted
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("WHERE");

			var nullRejectedSql = nullRejected
				.ToSqlQuery()
				.Sql;

			nullRejectedSql.ShouldContain("IS NOT NULL");
			nullRejectedSql.ShouldNotContain(" OR");

			nullCheckInGroup
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("WHERE");

			SelectIds(notNullBranches)
				.ShouldBe([1, 2, 3, 4, 5, 6]);
			SelectIds(notNullColumn)
				.ShouldBe([1, 2, 3, 4, 5, 6]);
			SelectIds(nullAccepted)
				.ShouldBe([1, 2, 3, 4, 5, 6]);
			SelectIds(nullRejected)
				.ShouldBe([2, 4, 5, 6]);
			nullCheckInGroup
				.ToArray()
				.ShouldBe([1, 2, 3, 4, 5, 6], ignoreOrder: true);
		}

		// The optimizer decides this for every provider alike, so the SQL text is checked on SQLite only.
		[Test]
		public void OppositeComparisonsFoldInFilter(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string       context,
			[Values]                                           CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			var value  = 3;
			var threes = tb.Where(r => r.A == 3);

			(IQueryable<OppositeRow> Query, int[] Ids)[] queries =
			[
				(tb.Where(r => r.A == 3 && r.A != 3),                           []),
				(tb.Where(r => r.A == value && r.A != value),                   []),
				(tb.Where(r => r.Id > 1 && r.A == 3 && r.A != 3),               []),
				(tb.Where(r => r.Id == 2 || (r.A == 3 && r.A != 3)),            [2]),
				(tb.Where(r => tb.Any(s => s.A == 3 && s.A != 3)),              []),
				(tb.Where(r => !tb.Any(s => s.A == 3 && s.A != 3)),             [1, 2, 3, 4, 5, 6]),
				(tb.Where(r => !(r.A == 3 || r.A != 3)),                        []),
#pragma warning disable MA0213 // Simplify negated boolean expression: the negation is under test
				(tb.Where(r => !(r.Id > 4 && !(r.A == 3 && r.A != 3))),         [1, 2, 3, 4]),
#pragma warning restore MA0213
				(tb.Where(r => (r.A == 3 && r.A != 3) ? r.Id == 1 : r.Id == 2), [2]),
				(tb.Where(r => !(r.A == 3 || r.A != 3) ? r.Id == 1 : r.Id == 2), [2]),
				(tb.Where(r => (r.A == 3 && r.A != 3) ? r.B == 1 : (r.B == 2 && r.B != 2)), []),
				(tb.Where(r => (r.A == 3 && r.A != 3) || (r.B == 2 && r.B != 2)), []),
				// the pair is complete only in the join condition
				(
					from l in tb
					from r in threes.LeftJoin(r => r.Id == l.Id && r.A != 3)
					where r == null
					select l,                                                   [1, 2, 3, 4, 5, 6]
				),
			];

			foreach (var (query, ids) in queries)
			{
				query
					.ToSqlQuery()
					.Sql
					.ShouldNotContain("<>", customMessage: query.Expression.ToString());

				SelectIds(query)
					.ShouldBe(ids, query.Expression.ToString());
			}

			// the FALSE is dropped too, also when the pair is complete only with the value of the parameter
			var anyValue = false;

			var late = tb
				.Where(r => r.Id == 2 || ((r.A == 3 || anyValue) && r.A != 3));
			var lateSql = late
				.ToSqlQuery()
				.Sql;

			lateSql.ShouldNotContain("1 = 0");

			// LikeClr has added its IS NULL by then, and the pair stays
			if (compareNulls != CompareNulls.LikeClr)
				lateSql.ShouldNotContain("<>");

			SelectIds(late)
				.ShouldBe([2]);

			// the subquery doesn't keep a column that only the pair read
			var selected = tb
				.Select(r => new { r.Id, Selected = r.A == 3 })
				.AsSubQuery()
				.Where(r => r.Selected && !r.Selected)
				.Select(r => r.Id);
			var selectedSql = selected
				.ToSqlQuery()
				.Sql;

			selectedSql.ShouldContain("1 = 0");
			selectedSql.ShouldNotContain("Selected");
			selected
				.ToArray()
				.ShouldBeEmpty();

			var branches = tb
				.OrderBy(r => r.Id)
				.Select(r => r.Id == 1 ? 10 : (r.A == 3 && r.A != 3) ? 20 : r.Id == 2 ? 30 : 40);

			branches
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("<>");
			branches
				.ToArray()
				.ShouldBe([10, 30, 40, 40, 40, 40]);

			// this pair is complete only when the branches are one CASE already
			var lateBranches = tb
				.OrderBy(r => r.Id)
				.Select(r => r.Id == 1 ? 10 : ((r.A == 3 || anyValue) && r.A != 3) ? 20 : r.Id == 2 ? 30 : 40);

			if (compareNulls != CompareNulls.LikeClr)
			{
				lateBranches
					.ToSqlQuery()
					.Sql
					.ShouldNotContain("<>");
			}

			lateBranches
				.ToArray()
				.ShouldBe([10, 30, 40, 40, 40, 40]);

			// Having puts the pair into HAVING from the start, Where would move it there after the fold
			var having = tb
				.GroupBy(r => r.B)
				.Having(g => g.Max(r => r.A) == 3 && g.Max(r => r.A) != 3)
				.Select(g => g.Key);

			having
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("<>");
			having
				.ToArray()
				.ShouldBeEmpty();
		}

		// The optimizer decides this for every provider alike, so only DuckDB and PostgreSQL are checked, which have a FILTER.
		[Test]
		public void OppositeComparisonsFoldInAggregateFilter(
			[IncludeDataSources(true, TestProvName.AllDuckDB, TestProvName.AllPostgreSQL95Plus)] string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)]                 CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			var folded =
				from r in tb
				orderby r.Id
				select Sql.Window.Count(w => w
					.Filter(r.Id == 2 || (r.A == 3 && r.A != 3))
					.OrderBy(r.Id));
			var kept =
				from r in tb
				orderby r.Id
				select Sql.Window.Count(w => w
					.Filter(r.A == 3 || r.A != 3)
					.OrderBy(r.Id));

			var sql = folded
				.ToSqlQuery()
				.Sql;

			sql.ShouldContain("FILTER");
			sql.ShouldNotContain("<>");

			folded
				.ToArray()
				.ShouldBe([0, 1, 1, 1, 1, 1]);
			kept
				.ToArray()
				.ShouldBe([0, 1, 1, 2, 3, 4]);
		}

		// The optimizer decides this for every provider alike, so only DuckDB and PostgreSQL are checked, which have a MERGE.
		[Test]
		public void OppositeComparisonsFoldInMerge(
			[IncludeDataSources(TestProvName.AllDuckDB, TestProvName.AllPostgreSQL15Plus)] string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)]           CompareNulls compareNulls)
		{
			using var db = GetDataConnection(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			tb
				.Merge()
				.Using(tb)
				.On((t, s) => t.Id == s.Id && s.A == 3 && s.A != 3)
				.UpdateWhenMatched((t, s) => new OppositeRow { B = 0 })
				.Merge();

			db.LastQuery!.ShouldNotContain("<>");

			tb
				.Merge()
				.Using(tb)
				.On((t, s) => t.Id == s.Id)
				.UpdateWhenMatchedAnd((t, s) => s.A == 3 && s.A != 3, (t, s) => new OppositeRow { B = 0 })
				.Merge();

			db.LastQuery!.ShouldNotContain("<>");

			SelectIds(tb.Where(r => r.B == 0))
				.ShouldBeEmpty();

			tb
				.Merge()
				.Using(tb)
				.On((t, s) => t.Id == s.Id)
				.UpdateWhenMatchedAnd((t, s) => !(s.A == 3 && s.A != 3), (t, s) => new OppositeRow { B = 0 })
				.Merge();

			SelectIds(tb.Where(r => r.B == 0))
				.ShouldBe([2, 4, 5, 6]);
		}

		// Only DuckDB and PostgreSQL are checked, which have a MERGE and write a case-insensitive search as ILIKE.
		[Test]
		public void OppositeComparisonsBesideCaseInsensitiveSearch(
			[IncludeDataSources(TestProvName.AllDuckDB, TestProvName.AllPostgreSQL15Plus)] string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)]           CompareNulls compareNulls)
		{
			using var db = GetDataConnection(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			var anyValue = false;

#pragma warning disable MA0213 // Simplify negated boolean expression: the negation is under test
			var where = tb
				.Where(r => !(r.Text!.StartsWith("A", StringComparison.OrdinalIgnoreCase)
					&& !((r.A == 3 || anyValue) && r.A != 3)));
			var conditional = tb
				.Where(r => !(r.Text!.StartsWith("A", StringComparison.OrdinalIgnoreCase)
					&& !((r.A == 3 || anyValue) && r.A != 3)) ? r.Id > 0 : r.Id < 0);

			SelectIds(where)
				.ShouldBe([5]);
			SelectIds(conditional)
				.ShouldBe([5]);

			tb
				.Merge()
				.Using(tb)
				.On((t, s) => t.Id == s.Id)
				.UpdateWhenMatchedAnd(
					(t, s) => !(s.Text!.StartsWith("A", StringComparison.OrdinalIgnoreCase) && !(s.A == 3 && s.A != 3)),
					(t, s) => new OppositeRow { B = 0 })
				.Merge();
#pragma warning restore MA0213

			SelectIds(tb.Where(r => r.B == 0))
				.ShouldBe([5]);
		}

		// The optimizer decides this for every provider alike, so only SQLite and PostgreSQL are checked, whose upsert has a condition.
		[Test]
		public void OppositeComparisonsFoldInUpsert(
			[IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllPostgreSQL95Plus)] string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)]           CompareNulls compareNulls)
		{
			using var db = GetDataConnection(context, o => o.UseCompareNulls(compareNulls));
			using var tb = db.CreateLocalTable(OppositeRows);

			// this condition is optimized only once, so the fold has to leave no constant beside another condition
			(Expression<Func<OppositeRow, OppositeRow, bool>> Condition, bool IsFalse)[] conditions =
			[
				((t, s) => t.A == 3 && t.A != 3,                 true),
				((t, s) => !(t.A == 3 || t.A != 3),              true),
				((t, s) => t.Id == 7 || (t.A == 3 && t.A != 3),  false),
				((t, s) => t.Id == 7 && !(t.A == 3 || t.A != 3), true),
#pragma warning disable MA0213 // Simplify negated boolean expression: the negation is under test
				((t, s) => !(t.Id < 5 && !(t.A == 3 && t.A != 3)), false),
#pragma warning restore MA0213
			];

			foreach (var (condition, isFalse) in conditions)
			{
				tb.Upsert(new OppositeRow { Id = 2 }, u => u
					.Match((t, s) => t.Id == s.Id)
					.Update(v => v.When(condition).Set(r => r.B, s => 0)));

				var sql = db.LastQuery!;

				sql.ShouldContain("ON CONFLICT");
				sql.ShouldNotContain("<>",    customMessage: condition.ToString());
				sql.ShouldNotContain("1 = 1", customMessage: condition.ToString());
				sql.ShouldNotContain("NOT",   customMessage: condition.ToString());
				sql
					.Contains("1 = 0")
					.ShouldBe(isFalse, condition.ToString());
			}

			SelectIds(tb.Where(r => r.B == 0))
				.ShouldBeEmpty();
		}

		// Only Oracle has a conditional insert.
		[Test]
		public void OppositeComparisonsFoldInConditionalInsert(
			[IncludeDataSources(TestProvName.AllOracle)]                         string       context,
			[Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db     = GetDataConnection(context, o => o.UseCompareNulls(compareNulls));
			using var tb     = db.CreateLocalTable(OppositeRows);
			using var target = db.CreateLocalTable<OppositeRow>("OppositeTarget");

			tb
				.MultiInsert()
				.When(r => r.A == 3 && r.A != 3, target, r => new OppositeRow { Id = r.Id })
				.When(r => r.Id == 2,            target, r => new OppositeRow { Id = r.Id + 10 })
				.InsertAll();

			db.LastQuery!.ShouldNotContain("<>");

			SelectIds(target)
				.ShouldBe([12]);
		}

		// The optimizer decides this for every provider alike, so the SQL text is checked on SQLite only.
		[Test]
		public void OppositeComparisonsFoldLikeClr([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(CompareNulls.LikeClr));
			using var tb = db.CreateLocalTable(OppositeRows);

			foreach (var (condition, _) in OppositeConditions)
			{
				var sql = tb
					.Where(condition)
					.ToSqlQuery()
					.Sql;

				sql.ShouldNotContain("WHERE", Case.Insensitive, condition.ToString());
			}
		}
	}
}
