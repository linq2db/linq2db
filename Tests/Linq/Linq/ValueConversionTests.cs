using System;
using System.Collections.Generic;
using System.Data.SqlTypes;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.Mapping;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NodaTime;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class ValueConversionTests : TestBase
	{

		sealed class ItemClass
		{
			public string? Value { get; set; }
		}

		enum EnumValue
		{
			Value1,
			Value2,
			Value3,
			Null
		}

		[Table("ValueConversion")]
		sealed class MainClass
		{
			[PrimaryKey]
			public int Id    { get; set; }

			[Column(DataType = DataType.NVarChar, Length = 200, CanBeNull = true)]
			public JToken? Value1 { get; set; }

			[Column(DataType = DataType.NVarChar, Length = 200, CanBeNull = true)]
			public List<ItemClass>? Value2 { get; set; }

			[Column(DataType = DataType.NVarChar, Length = 50)]
			public EnumValue Enum { get; set; }

			[Column(DataType = DataType.VarChar, Length = 50, CanBeNull = true)]
			public EnumValue? EnumNullable { get; set; }

			[Column(DataType = DataType.VarChar, Length = 50, CanBeNull = true)]
			public EnumValue EnumWithNull { get; set; }

			[Column(DataType = DataType.VarChar, Length = 50, CanBeNull = true)]
			[ValueConverter(ConverterType = typeof(WithNullConverter))]
			public EnumValue EnumWithNullDeclarative { get; set; }

			[Column(DataType = DataType.VarChar, Length = 1, CanBeNull = false)]
			public bool BoolValue { get; set; }

			[Column(DataType = DataType.VarChar, Length = 1, CanBeNull = false)]
			public bool AnotherBoolValue { get; set; }

			[Column]
			public DateTime? DateTimeNullable { get; set; }

			public static MainClass[] TestData()
			{
				return Enumerable.Range(1, 10)
					.Select(i =>
						new MainClass
						{
							Id = i, Value1 = i == 10 ? null : JToken.Parse($"{{ some : \"str{i}\" }}"),
							Value2 = i == 10 ? null : new List<ItemClass> { new ItemClass { Value = "Value" + i } },
							Enum = i % 3 == 1 ? EnumValue.Value1 : i % 3 == 2 ? EnumValue.Value2 : EnumValue.Value3,
							EnumNullable = i % 4 == 1 ? EnumValue.Value1 : i % 4 == 2 ? EnumValue.Value2 : i % 4 == 3 ? EnumValue.Value3 : (EnumValue?)null,
							EnumWithNull = i % 4 == 1 ? EnumValue.Value1 : i % 4 == 2 ? EnumValue.Value2 : i % 4 == 3 ? EnumValue.Value3 : EnumValue.Null,
							EnumWithNullDeclarative = i % 4 == 1 ? EnumValue.Value1 : i % 4 == 2 ? EnumValue.Value2 : i % 4 == 3 ? EnumValue.Value3 : EnumValue.Null,
							BoolValue = i % 4 == 1,
							DateTimeNullable = i % 3 == 1 ? (DateTime?)null : Tests.TestData.Date
						}
					).ToArray();
			}
		}

		sealed class WithNullConverter : ValueConverter<EnumValue, string?>
		{
#pragma warning disable CA2263 // Prefer generic overload when type is known
			public WithNullConverter() : base(v => v == EnumValue.Null ? null : v.ToString(), p=> p == null ? EnumValue.Null : (EnumValue)Enum.Parse(typeof(EnumValue), p), true)
#pragma warning restore CA2263 // Prefer generic overload when type is known
			{

			}
		}

		[Table("ValueConversion")]
		sealed class MainClassRaw
		{
			[PrimaryKey]
			public int Id    { get; set; }

			[Column(DataType = DataType.NVarChar, Length = 200, CanBeNull = true)]
			public string? Value1 { get; set; }

			[Column(DataType = DataType.NVarChar, Length = 200, CanBeNull = true)]
			public string? Value2 { get; set; }

			[Column(DataType = DataType.NVarChar, Length = 50)]
			public string Enum { get; set; } = null!;

			[Column(DataType = DataType.VarChar, Length = 50, CanBeNull = true)]
			public string? EnumNullable { get; set; }

			[Column(DataType = DataType.VarChar, Length = 50, CanBeNull = true)]
			public string? EnumWithNull { get; set; }

			[Column(DataType = DataType.VarChar, Length = 50, CanBeNull = true)]
			public string? EnumWithNullDeclarative { get; set; }

			[Column(DataType = DataType.VarChar, Length = 1, CanBeNull = false)]
			public char BoolValue { get; set; }

			[Column(DataType = DataType.VarChar, Length = 1, CanBeNull = false)]
			public char AnotherBoolValue { get; set; }

			[Column]
			public DateTime? DateTimeNullable { get; set; }
		}

		[Sql.Extension("{value1} = {value2}", ServerSideOnly = true, IsPredicate = true, Precedence = Precedence.Comparison)]
		static bool AnyEquality<T>([ExprParameter] T value1, [ExprParameter] T value2)
			=> throw new ServerSideOnlyException(nameof(AnyEquality));

		private static MappingSchema CreateMappingSchema()
		{
			var ms = new MappingSchema();
			var builder = new FluentMappingBuilder(ms);

#pragma warning disable CA2263 // Prefer generic overload when type is known
			builder.Entity<MainClass>()
				.Property(e => e.Value1)
				.HasConversion(v => JsonConvert.SerializeObject(v), p => JsonConvert.DeserializeObject<JToken>(p))
				.Property(e => e.Value2)
				.HasConversionFunc(JsonConvert.SerializeObject, JsonConvert.DeserializeObject<List<ItemClass>>)
				.Property(e => e.Enum)
				.HasConversion(v => v.ToString(), p => (EnumValue)Enum.Parse(typeof(EnumValue), p))
				.Property(e => e.EnumNullable)
				.HasConversion(v => v.ToString()!, p => (EnumValue)Enum.Parse(typeof(EnumValue), p))
				.Property(e => e.EnumWithNull)
				.HasConversion(
					v => v == EnumValue.Null ? null : v.ToString(),
					p => p == null ? EnumValue.Null : (EnumValue)Enum.Parse(typeof(EnumValue), p),
					true
				)
				.Property(e => e.BoolValue)
				.HasConversion(v => v ? 'Y' : 'N', p => p == 'Y')
				.Property(e => e.AnotherBoolValue)
				.HasConversion(v => v ? 'T' : 'F', p => p == 'T')
				.Property(e => e.DateTimeNullable)
				.HasConversion(
					_ => _.HasValue ? _.Value.ToLocalTime() : new DateTime?(),
					_ => _.HasValue ? new DateTime(_.Value.Ticks, DateTimeKind.Local) : new DateTime?()
				)
				.Build();
#pragma warning restore CA2263 // Prefer generic overload when type is known

			return ms;
		}

		[Test]
		public void Select([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			// Table Materialization
			var result = table.OrderBy(_ => _.Id).ToArray();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].Value1, Is.Not.Null);
				Assert.That(result[0].Value2!, Is.Not.Empty);

				Assert.That(result[0].Enum, Is.EqualTo(EnumValue.Value1));
				Assert.That(result[1].Enum, Is.EqualTo(EnumValue.Value2));
				Assert.That(result[2].Enum, Is.EqualTo(EnumValue.Value3));

				Assert.That(result[0].EnumNullable, Is.EqualTo(EnumValue.Value1));
				Assert.That(result[1].EnumNullable, Is.EqualTo(EnumValue.Value2));
				Assert.That(result[2].EnumNullable, Is.EqualTo(EnumValue.Value3));
				Assert.That(result[3].EnumNullable, Is.Null);

				Assert.That(result[0].EnumWithNull, Is.EqualTo(EnumValue.Value1));
				Assert.That(result[1].EnumWithNull, Is.EqualTo(EnumValue.Value2));
				Assert.That(result[2].EnumWithNull, Is.EqualTo(EnumValue.Value3));
				Assert.That(result[3].EnumWithNull, Is.EqualTo(EnumValue.Null));

				Assert.That(result[0].EnumWithNullDeclarative, Is.EqualTo(EnumValue.Value1));
				Assert.That(result[1].EnumWithNullDeclarative, Is.EqualTo(EnumValue.Value2));
				Assert.That(result[2].EnumWithNullDeclarative, Is.EqualTo(EnumValue.Value3));
				Assert.That(result[3].EnumWithNullDeclarative, Is.EqualTo(EnumValue.Null));

				Assert.That(result[9].Value1, Is.Null);
				Assert.That(result[9].Value2, Is.Null);

				Assert.That(result[0].BoolValue, Is.True);
				Assert.That(result[1].BoolValue, Is.False);
				Assert.That(result[2].BoolValue, Is.False);
				Assert.That(result[3].BoolValue, Is.False);
			}

			var query = from t in table
						select new
						{
							t.Id,
							t.Value1,
							t.Value2,
						};

			var selectResult = query.OrderBy(_ => _.Id).ToArray();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(selectResult[0].Value1, Is.Not.Null);
				Assert.That(selectResult[0].Value2!, Is.Not.Empty);
			}

			var subqueryResult = query.AsSubQuery().OrderBy(_ => _.Id).ToArray();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(subqueryResult[0].Value1, Is.Not.Null);
				Assert.That(subqueryResult[0].Value2!, Is.Not.Empty);
			}

			var unionResult = query.Concat(query.AsSubQuery()).OrderBy(_ => _.Id).ToArray();

			var firstItem = unionResult.First();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(firstItem.Value1, Is.Not.Null);
				Assert.That(firstItem.Value2!, Is.Not.Empty);
			}

			var lastItem = unionResult.Last();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(lastItem.Value1, Is.Null);
				Assert.That(lastItem.Value2, Is.Null);
			}

			var firstList = query.AsSubQuery().OrderBy(e => e.Id).Skip(1).Select(q => q.Value2).FirstOrDefault();
			Assert.That(firstList![0].Value, Is.EqualTo("Value2"));
		}

		[Test]
		public void ParameterTests([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var testedList = testData[0].Value2;

			var query = from t in table
						where testedList == t.Value2
						select new
						{
							t.Id,
							t.Value1,
							t.Value2,
						};

			var selectResult = query.ToArray();

			Assert.That(selectResult, Has.Length.EqualTo(1));
		}

		[Test]
		public void ParameterTestsNullable([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var testDate = TestData.Date;

			var query1 = from t in table
						 where testDate == t.DateTimeNullable!.Value
						 select t.DateTimeNullable;

			var query2 = from t in table
						 where t.DateTimeNullable!.Value == testDate
						 select t.DateTimeNullable;

			var result1 = query1.ToArray();
			var result2 = query2.ToArray();

			AreEqual(result1, result2);
		}

		[Test]
		public void GroupByTest([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var testedList = testData[0].Value2;

			var query = from t in table
						where testedList == t.Value2
						group t by t.Id
					into g
						select g;

			query = query.DisableGuard();

			foreach (var item in query)
			{
				var elements = item.ToArray();
			}
		}

		[Test]
		public void ExtensionTest([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var testedList = testData[0].Value2;

			var query = from t in table
						where AnyEquality(t.Value2, testedList)
						select t;

			var selectResult = query.ToArray();

			Assert.That(selectResult, Has.Length.EqualTo(1));
		}

		[Test]
		public void BoolTest([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var query = from t in table
						where t.BoolValue
						select new
						{
							t.Id,
							t.Value1,
							t.Value2,
							t.BoolValue
						};

			var selectResult = query.ToArray();

			Assert.That(selectResult, Has.Length.EqualTo(3));
		}

		[Test]
		public void BoolNotTest([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var query = from t in table
						where !t.BoolValue
						select new
						{
							t.Id,
							t.Value1,
							t.Value2,
							t.BoolValue
						};

			var selectResult = query.ToArray();

			Assert.That(selectResult, Has.Length.EqualTo(7));
		}

		[Test]
		public void CoalesceTest([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var query = from t1 in table
						select new
						{
							Converted = t1.EnumNullable ?? t1.Enum,
						};

			var selectResult = query.ToArray();

			selectResult.Length.ShouldBe(10);
		}

		[Test]
		public void ConditionUnionTest([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var query = from t1 in table
						select new
						{
							Converted = t1.EnumNullable != null ? t1.EnumNullable : t1.Enum,
						};

			var selectResult = query.Concat(query).ToArray();

			selectResult.Length.ShouldBe(20);
		}

		/// <summary>
		/// A set operation distincts the value the condition chose, not the columns it chose between.
		/// </summary>
		/// <remarks>
		/// The sibling above concatenates, so leaving the choice on the client costs nothing but columns. Here the
		/// branches meet under a UNION, and a choice the database never made is a choice DISTINCT cannot see: ten
		/// rows come back, one per pairing of the columns the rows were assembled from, where three values were
		/// asked for. The two arms carry one conversion spelled against a nullable member and against a plain one.
		/// </remarks>
		[Test]
		public void UnionDistinctsTheValueTheConditionChose([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var query = from t1 in table
						select new
						{
							Converted = t1.EnumNullable != null ? t1.EnumNullable : t1.Enum,
						};

			var selectResult = query.Union(query).ToArray();

			selectResult.Length.ShouldBe(3);
		}

		/// <summary>
		/// A condition between two converted columns is answered where the rows are, so it can filter.
		/// </summary>
		/// <remarks>
		/// A projection that cannot be folded still has somewhere to go - the client reads both columns and chooses
		/// per row. A predicate has not: the choice has to be made in SQL or not at all.
		/// </remarks>
		[Test]
		public void WhereChoosesBetweenTwoConvertedColumns([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);

			var count = table.Count(t => (t.EnumNullable != null ? t.EnumNullable : t.Enum) == EnumValue.Value1);

			count.ShouldBe(4);
		}

		enum BranchKind
		{
			A,
			B,
		}

		[Table]
		sealed class ConvertedBranchRow
		{
			[PrimaryKey]          public int        Id { get; set; }
			[Column]              public int        I  { get; set; }
			[Column(Length = 1)]  public bool       YN { get; set; }
			[Column(Length = 1)]  public BranchKind E  { get; set; }
			[Column(Length = 10)] public int        N  { get; set; }
		}

		static MappingSchema ConvertedBranchMappingSchema()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<ConvertedBranchRow>()
					.Property(e => e.YN)
						.HasConversion(v => v ? "Y" : "N", v => v == "Y")
					.Property(e => e.E)
						.HasConversion(v => v == BranchKind.A ? "A" : "B", v => v == "A" ? BranchKind.A : BranchKind.B)
					.Property(e => e.N)
						.HasConversion(v => v.ToString(CultureInfo.InvariantCulture), v => int.Parse(v, CultureInfo.InvariantCulture))
				.Build();

			return ms;
		}

		static readonly ConvertedBranchRow[] ConvertedBranchData =
		[
			new() { Id = 1, I = 1, YN = true, E = BranchKind.B, N = 20 },
			new() { Id = 2, I = 5, YN = true, E = BranchKind.B, N = 20 },
		];

		[ActiveIssue(6774, Configuration = TestProvName.AllPostgreSQL, ErrorMessage = "CASE types boolean and text cannot be matched",
			Details = "The query fails. Measured on PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote; 10 to 17 are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Conversion failed when converting the nvarchar value 'Y' to data type int",
			Details = "The query fails. Measured on SQL Server 2017, 2022 and 2025 with Microsoft.Data.SqlClient, direct and remote; other versions and System.Data.SqlClient are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00932",
			Details = "The query fails. Measured on Oracle 11, 12, 18, 19, 21 and 23 with the managed client, direct and remote; the native and Devart clients are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllDB2, ErrorMessage = "ERROR [22018]",
			Details = "The query fails. Measured on DB2 LUW, direct and remote, where the client lost the server text; DB2 z/OS is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllInformix, ErrorMessage = "ERROR [IX000]",
			Details = "The query fails. Measured on Informix.DB2, direct and remote, where the client lost the server text; the native client is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSapHana, ErrorMessage = "invalid number",
			Details = "The query fails. Measured on SAP HANA with the native client, direct and remote; ODBC is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSqlCe, ErrorMessage = "Data conversion failed.",
			Details = "The query fails. Measured on SQL CE, direct and remote.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSybase, ErrorMessage = "Implicit conversion from datatype 'VARCHAR' to 'INT' is not allowed",
			Details = "The query fails. Measured on Sybase.Managed, direct and remote; the native client is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Cannot mix values of type BOOLEAN and VARCHAR in CASE expression",
			Details = "The query fails. Measured on DuckDB, direct and remote.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllYdb, ErrorMessage = "Cannot infer common type for Utf8 and Bool",
			Details = "The query fails. Measured on YDB, direct and remote.")]
		[ActiveIssue(6774, Configuration = ProviderName.ClickHouseDriver, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[False, True]{1}but was",
			Details = "The column branch is read as false. Measured on ClickHouse.Driver, direct and remote; the other two clients return the expected values.")]
		[ActiveIssue(6774, Configuration = ProviderName.SQLiteMS, SkipForLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[False, True]{1}but was",
			Details = "The column branch is read as false. Measured on SQLite.MS, direct; the remote context returns the expected values.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6774")]
		public void ConditionalConstantBranchUsesColumnConverter([DataSources] string context)
		{
			using var db = GetDataContext(context, ConvertedBranchMappingSchema());
			using var t  = db.CreateLocalTable(ConvertedBranchData);

			var result = t
				.OrderBy(r => r.I)
				.Select(r => r.I > 1 ? r.YN : false)
				.ToArray();

			result.ShouldBe([false, true]);
		}

		[ActiveIssue(6774, Configuration = TestProvName.AllPostgreSQL, ErrorMessage = "CASE types boolean and text cannot be matched",
			Details = "The query fails. Measured on PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote; 10 to 17 are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Conversion failed when converting the nvarchar value 'Y' to data type int",
			Details = "The query fails. Measured on SQL Server 2017, 2022 and 2025 with Microsoft.Data.SqlClient, direct and remote; other versions and System.Data.SqlClient are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00932",
			Details = "The query fails. Measured on Oracle 11, 12, 18, 19, 21 and 23 with the managed client, direct and remote; the native and Devart clients are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllDB2, ErrorMessage = "ERROR [22018]",
			Details = "The query fails. Measured on DB2 LUW, direct and remote, where the client lost the server text; DB2 z/OS is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllInformix, ErrorMessage = "ERROR [IX000]",
			Details = "The query fails. Measured on Informix.DB2, direct and remote, where the client lost the server text; the native client is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSapHana, ErrorMessage = "invalid number",
			Details = "The query fails. Measured on SAP HANA with the native client, direct and remote; ODBC is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSqlCe, ErrorMessage = "Data conversion failed.",
			Details = "The query fails. Measured on SQL CE, direct and remote.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSybase, ErrorMessage = "Implicit conversion from datatype 'VARCHAR' to 'INT' is not allowed",
			Details = "The query fails. Measured on Sybase.Managed, direct and remote; the native client is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Cannot mix values of type BOOLEAN and VARCHAR in CASE expression",
			Details = "The query fails. Measured on DuckDB, direct and remote.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllYdb, ErrorMessage = "Cannot infer common type for Utf8 and Bool",
			Details = "The query fails. Measured on YDB, direct and remote.")]
		[ActiveIssue(6774, Configurations = [TestProvName.AllAccess, TestProvName.AllClickHouse, TestProvName.AllFirebird, TestProvName.AllMySql, TestProvName.AllSQLite], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[True, True]{1}but was",
			Details = "The constant true is read as false; on SQLite.MS (direct) and ClickHouse.Driver the column branch is read as false too. Measured on Access ACE (OLE DB, ODBC), Access.LibRed.Accdb, ClickHouse (three clients), Firebird 2.5, 3 and 5, MySQL 5.7 and 8 (MySqlConnector), MariaDB 11 and both SQLite clients, direct and remote; Jet, LibRed.Mdb, Firebird 4 and MySql.Data are untested.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6774")]
		public void ConditionalTrueConstantBranchUsesColumnConverter([DataSources] string context)
		{
			using var db = GetDataContext(context, ConvertedBranchMappingSchema());
			using var t  = db.CreateLocalTable(ConvertedBranchData);

			var result = t
				.OrderBy(r => r.I)
				.Select(r => r.I > 1 ? r.YN : true)
				.ToArray();

			result.ShouldBe([true, true]);
		}

		[ActiveIssue(6774, Configuration = TestProvName.AllPostgreSQL, ErrorMessage = "CASE types integer and text cannot be matched",
			Details = "The query fails. Measured on PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote; 10 to 17 are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Conversion failed when converting the nvarchar value 'B' to data type int",
			Details = "The query fails. Measured on SQL Server 2017, 2022 and 2025 with Microsoft.Data.SqlClient, direct and remote; other versions and System.Data.SqlClient are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00932",
			Details = "The query fails. Measured on Oracle 11, 12, 18, 19, 21 and 23 with the managed client, direct and remote; the native and Devart clients are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllDB2, ErrorMessage = "ERROR [22018]",
			Details = "The query fails. Measured on DB2 LUW, direct and remote, where the client lost the server text; DB2 z/OS is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllInformix, ErrorMessage = "ERROR [IX000]",
			Details = "The query fails. Measured on Informix.DB2, direct and remote, where the client lost the server text; the native client is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSapHana, ErrorMessage = "invalid number",
			Details = "The query fails. Measured on SAP HANA with the native client, direct and remote; ODBC is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSqlCe, ErrorMessage = "Data conversion failed.",
			Details = "The query fails. Measured on SQL CE, direct and remote.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSybase, ErrorMessage = "Implicit conversion from datatype 'VARCHAR' to 'INT' is not allowed",
			Details = "The query fails. Measured on Sybase.Managed, direct and remote; the native client is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Cannot mix values of type INTEGER_LITERAL and VARCHAR in CASE expression",
			Details = "The query fails. Measured on DuckDB, direct and remote.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllYdb, ErrorMessage = "Cannot infer common type for Utf8 and Int32",
			Details = "The query fails. Measured on YDB, direct and remote.")]
		[ActiveIssue(6774, Configurations = [TestProvName.AllAccess, TestProvName.AllClickHouse, TestProvName.AllFirebird, TestProvName.AllMySql, TestProvName.AllSQLite], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[BranchKind.A, BranchKind.B]{1}but was",
			Details = "The constant A is read as B. Measured on Access ACE (OLE DB, ODBC), Access.LibRed.Accdb, ClickHouse (three clients), Firebird 2.5, 3 and 5, MySQL 5.7 and 8 (MySqlConnector), MariaDB 11 and both SQLite clients, direct and remote; Jet, LibRed.Mdb, Firebird 4 and MySql.Data are untested.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6774")]
		public void ConditionalEnumConstantBranchUsesColumnConverter([DataSources] string context)
		{
			using var db = GetDataContext(context, ConvertedBranchMappingSchema());
			using var t  = db.CreateLocalTable(ConvertedBranchData);

			var result = t
				.OrderBy(r => r.I)
				.Select(r => r.I > 1 ? r.E : BranchKind.A)
				.ToArray();

			result.ShouldBe([BranchKind.A, BranchKind.B]);
		}

		// SQLite is not gated: the issue reports LinqToDBConvertException there with 6.6.0, and this test passes.
		[ActiveIssue(6774,Configuration = TestProvName.AllPostgreSQL, ErrorMessage = "CASE types integer and text cannot be matched",
			Details = "The query fails. Measured on PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote; 10 to 17 are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00932",
			Details = "The query fails. Measured on Oracle 11, 12, 18, 19, 21 and 23 with the managed client, direct and remote; the native and Devart clients are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllInformix, ErrorMessage = "ERROR [IX000]",
			Details = "The query fails. Measured on Informix.DB2, direct and remote, where the client lost the server text; the native client is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSybase, ErrorMessage = "Implicit conversion from datatype 'VARCHAR' to 'INT' is not allowed",
			Details = "The query fails. Measured on Sybase.Managed, direct and remote; the native client is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Cannot mix values of type INTEGER_LITERAL and VARCHAR in CASE expression",
			Details = "The query fails. Measured on DuckDB, direct and remote.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllYdb, ErrorMessage = "Cannot infer common type for Utf8 and Int32",
			Details = "The query fails. Measured on YDB, direct and remote.")]
		[ActiveIssue(6774, Configuration = ProviderName.ClickHouseDriver, ErrorTypeName = "LinqToDB.Common.LinqToDBConvertException", ErrorMessage = "Mapping of column{0}value failed",
			Details = "The result cannot be read. Measured on ClickHouse.Driver, direct and remote; the other two clients return the expected values.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6774")]
		public void ConditionalNumberConstantBranchUsesColumnConverter([DataSources] string context)
		{
			using var db = GetDataContext(context, ConvertedBranchMappingSchema());
			using var t  = db.CreateLocalTable(ConvertedBranchData);

			var result = t
				.OrderBy(r => r.I)
				.Select(r => r.I > 1 ? r.N : 7)
				.ToArray();

			result.ShouldBe([7, 20]);
		}

		[ActiveIssue(6774, Configuration = TestProvName.AllPostgreSQL, ErrorMessage = "CASE types boolean and text cannot be matched",
			Details = "The query fails. Measured on PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote; 10 to 17 are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Conversion failed when converting the nvarchar value 'Y' to data type bit",
			Details = "The query fails. Measured on SQL Server 2017, 2022 and 2025 with Microsoft.Data.SqlClient, direct and remote; other versions and System.Data.SqlClient are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00932",
			Details = "The query fails. Measured on Oracle 11, 12, 18, 19, 21 and 23 with the managed client, direct and remote; the native and Devart clients are untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllDB2, ErrorMessage = "ERROR [22018]",
			Details = "The query fails. Measured on DB2 LUW, direct and remote, where the client lost the server text; DB2 z/OS is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllInformix, ErrorMessage = "ERROR [IX000]",
			Details = "The query fails. Measured on Informix.DB2, direct and remote, where the client lost the server text; the native client is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSqlCe, ErrorMessage = "Data conversion failed.",
			Details = "The query fails. Measured on SQL CE, direct and remote.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllSybase, ErrorMessage = "Implicit conversion from datatype 'VARCHAR' to 'BIT' is not allowed",
			Details = "The query fails. Measured on Sybase.Managed, direct and remote; the native client is untested.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Cannot mix values of type BOOLEAN and VARCHAR in CASE expression",
			Details = "The query fails. Measured on DuckDB, direct and remote.")]
		[ActiveIssue(6774, Configuration = TestProvName.AllYdb, ErrorMessage = "Cannot infer common type for Utf8 and Bool",
			Details = "The query fails. Measured on YDB, direct and remote.")]
		[ActiveIssue(6774, Configuration = ProviderName.ClickHouseDriver, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[False, True]{1}but was",
			Details = "The column branch is read as false. Measured on ClickHouse.Driver, direct and remote; the other two clients return the expected values.")]
		[ActiveIssue(6774, Configuration = ProviderName.SQLiteMS, SkipForLinqService = true, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[False, True]{1}but was",
			Details = "The column branch is read as false. Measured on SQLite.MS, direct; the remote context returns the expected values.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6774")]
		public void ConditionalVariableBranchUsesColumnConverter([DataSources] string context)
		{
			var fallback = false;

			using var db = GetDataContext(context, ConvertedBranchMappingSchema());
			using var t  = db.CreateLocalTable(ConvertedBranchData);

			var result = t
				.OrderBy(r => r.I)
				.Select(r => r.I > 1 ? r.YN : fallback)
				.ToArray();

			result.ShouldBe([false, true]);
		}

		sealed class JNConverter() : ValueConverter<bool, string>(v => v ? "J" : "N", v => v == "J", false);

		[Table]
		sealed class JNRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(Length = 1), ValueConverter(ConverterType = typeof(JNConverter))]
			public bool JN { get; set; }
		}

		[ActiveIssue(6791, Configuration = TestProvName.AllPostgreSQL, ErrorMessage = "CASE types boolean and text cannot be matched",
			Details = "The query fails. Measured on PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote; 10 to 17 are untested.")]
		[ActiveIssue(6791, Configuration = TestProvName.AllSqlServer, ErrorMessage = "Conversion failed when converting the nvarchar value 'N' to data type int",
			Details = "The query fails. Measured on SQL Server 2017, 2022 and 2025 with Microsoft.Data.SqlClient, direct and remote; other versions and System.Data.SqlClient are untested.")]
		[ActiveIssue(6791, Configuration = TestProvName.AllOracle, ErrorMessage = "ORA-00932",
			Details = "The query fails. Measured on Oracle 11, 12, 18, 19, 21 and 23 with the managed client, direct and remote; the native and Devart clients are untested.")]
		[ActiveIssue(6791, Configuration = TestProvName.AllDB2, ErrorMessage = "ERROR [22018]",
			Details = "The query fails. Measured on DB2 LUW, direct and remote, where the client lost the server text; DB2 z/OS is untested.")]
		[ActiveIssue(6791, Configuration = TestProvName.AllInformix, ErrorMessage = "ERROR [IX000]",
			Details = "The query fails. Measured on Informix.DB2, direct and remote, where the client lost the server text; the native client is untested.")]
		[ActiveIssue(6791, Configuration = TestProvName.AllSapHana, ErrorMessage = "invalid number",
			Details = "The query fails. Measured on SAP HANA with the native client, direct and remote; ODBC is untested.")]
		[ActiveIssue(6791, Configuration = TestProvName.AllSqlCe, ErrorMessage = "Data conversion failed.",
			Details = "The query fails. Measured on SQL CE, direct and remote.")]
		[ActiveIssue(6791, Configuration = TestProvName.AllSybase, ErrorMessage = "Implicit conversion from datatype 'VARCHAR' to 'INT' is not allowed",
			Details = "The query fails. Measured on Sybase.Managed, direct and remote; the native client is untested.")]
		[ActiveIssue(6791, Configuration = TestProvName.AllDuckDB, ErrorMessage = "Cannot mix values of type BOOLEAN and VARCHAR in CASE expression",
			Details = "The query fails. Measured on DuckDB, direct and remote.")]
		[ActiveIssue(6791, Configuration = TestProvName.AllYdb, ErrorMessage = "Cannot infer common type for Utf8 and Bool",
			Details = "The query fails. Measured on YDB, direct and remote.")]
		[ActiveIssue(6791, Configuration = ProviderName.ClickHouseDriver, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[False, True]{1}but was",
			Details = "The column value true is read as false. Measured on ClickHouse.Driver, direct and remote; the other two clients return the expected values.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6791")]
		public void ConditionalBooleanConstantBranchUsesColumnConverter([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new JNRow[] { new() { Id = 1, JN = false }, new() { Id = 2, JN = true } });

			var result = table
				.OrderBy(t => t.Id)
				.Select(t => Sql.AsSql(t.Id > 0 ? t.JN : false))
				.ToList();

			result.ShouldBe([false, true]);
		}

		[Test]
		public void CoalesceConcatTest([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var query = from t1 in table
						select new
						{
							Converted1 = t1.EnumNullable ?? t1.Enum,
							Converted2 = t1.Value1,
							Converted3 = t1.EnumNullable ?? t1.Enum,
						};

			var selectResult = query.Union(query).ToArray();

			selectResult.Length.ShouldBe(10);
		}

		[Test]
		public void BoolJoinTest([DataSources(false, TestProvName.AllClickHouse)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var query = from t1 in table
						from t2 in table.Where(t2 => t2.BoolValue && t1.BoolValue).AsSubQuery()
						select new
						{
							t1.Enum,
						};

			var selectResult = query.ToArray();

			Assert.That(selectResult, Has.Length.EqualTo(9));
		}

		[Test]
		public void NullTest([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var query = from t in table
						where null == t.Value2
						select new
						{
							t.Id,
							t.Value1,
							t.Value2,
						};

			var selectResult = query.ToArray();

			Assert.That(selectResult, Has.Length.EqualTo(1));
		}

		[Test]
		public void NullParameterTests([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			List<ItemClass>? testedList = null;

			var query = from t in table
						where testedList == t.Value2
						select new
						{
							t.Id,
							t.Value1,
							t.Value2,
						};

			var selectResult = query.ToArray();

			Assert.That(selectResult, Has.Length.EqualTo(1));
		}

		[Test]
		public void Update([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			var testData = MainClass.TestData();
			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable(testData);
			var rawTable = db.GetTable<MainClassRaw>();

			var updated = new List<ItemClass> { new ItemClass { Value = "updated" } };
			var affected = table.Where(e => e.Id == 1)
					.Set(e => e.Value1, p => p.Value1)
					.Set(e => e.Value2, updated)
					.Set(e => e.EnumWithNull, EnumValue.Null)
					.Set(e => e.EnumWithNullDeclarative, EnumValue.Null)
					.Update();

			var update1Check = rawTable.First(e => e.Id == 1);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(update1Check.Value1, Is.EqualTo(JsonConvert.SerializeObject(testData[0].Value1)));
				Assert.That(update1Check.Value2, Is.EqualTo(JsonConvert.SerializeObject(updated)));
				Assert.That(update1Check.EnumWithNull, Is.Null);
				Assert.That(update1Check.EnumWithNullDeclarative, Is.Null);
			}

			var toUpdate2 = new MainClass
			{
				Id = 2,
				Value1 = JToken.Parse("{ some: \"updated2}\" }"),
				Value2 = new List<ItemClass> { new ItemClass { Value = "updated2" } },
				EnumWithNull = EnumValue.Value2,
				EnumWithNullDeclarative = EnumValue.Value2
			};

			db.Update(toUpdate2);

			var update2Check = rawTable.First(e => e.Id == 2);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(update2Check.Value1, Is.EqualTo(/*lang=json,strict*/ "{\"some\":\"updated2}\"}"));
				Assert.That(update2Check.Value2, Is.EqualTo(JsonConvert.SerializeObject(new List<ItemClass> { new ItemClass { Value = "updated2" } })));
				Assert.That(update2Check.EnumWithNull, Is.EqualTo("Value2"));
				Assert.That(update2Check.EnumWithNullDeclarative, Is.EqualTo("Value2"));
			}

			var toUpdate3 = new MainClass
			{
				Id = 3,
				Value1 = null,
				Value2 = null,
				EnumWithNull = EnumValue.Null,
				EnumWithNullDeclarative = EnumValue.Null,
			};
			db.Update(toUpdate3);

			var update3Check = rawTable.First(e => e.Id == 3)!;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(update3Check.Value1, Is.Null);
				Assert.That(update3Check.Value2, Is.Null);
				Assert.That(update3Check.EnumWithNull, Is.Null);
				Assert.That(update3Check.EnumWithNullDeclarative, Is.Null);
			}
		}

		[Test]
		public void Insert([DataSources(false)] string context)
		{
			var ms = CreateMappingSchema();

			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable<MainClass>();
			var rawTable = db.GetTable<MainClassRaw>();

			var inserted = new List<ItemClass> { new ItemClass { Value = "inserted" } };
			table
				.Value(e => e.Id, 1)
				.Value(e => e.Value1, new JArray())
				.Value(e => e.Enum, EnumValue.Value1)
				.Value(e => e.Value2, inserted)
				.Value(e => e.BoolValue, true)
				.Value(e => e.AnotherBoolValue, true)
				.Insert();
			var insert1Check = rawTable.First(e => e.Id == 1);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(insert1Check.Value1, Is.EqualTo(JsonConvert.SerializeObject(new JArray())));
				Assert.That(insert1Check.Value2, Is.EqualTo(JsonConvert.SerializeObject(inserted)));
				Assert.That(insert1Check.Enum, Is.EqualTo("Value1"));
				Assert.That(insert1Check.EnumWithNull, Is.Null);
				Assert.That(insert1Check.EnumWithNullDeclarative, Is.Null);
				Assert.That(insert1Check.BoolValue, Is.EqualTo('Y'));
				Assert.That(insert1Check.AnotherBoolValue, Is.EqualTo('T'));
			}

			table
				.Value(e => e.Id, 2)
				.Value(e => e.Value1, (JToken?)null)
				.Value(e => e.Value2, (List<ItemClass>?)null)
				.Value(e => e.Enum, EnumValue.Value2)
				.Value(e => e.BoolValue, false)
				.Value(e => e.AnotherBoolValue, false)
				.Insert();

			var insert2Check = rawTable.First(e => e.Id == 2);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(insert2Check.Value1, Is.Null);
				Assert.That(insert2Check.Value2, Is.Null);
				Assert.That(insert2Check.Enum, Is.EqualTo("Value2"));
				Assert.That(insert2Check.EnumWithNull, Is.Null);
				Assert.That(insert2Check.EnumWithNullDeclarative, Is.Null);
				Assert.That(insert2Check.BoolValue, Is.EqualTo('N'));
				Assert.That(insert2Check.AnotherBoolValue, Is.EqualTo('F'));
			}

			var toInsert = new MainClass
			{
				Id = 3,
				Value1 = JToken.Parse("{ some: \"inserted3}\" }"),
				Value2 = new List<ItemClass> { new ItemClass { Value = "inserted3" } },
				Enum = EnumValue.Value3,
				BoolValue = true,
				AnotherBoolValue = true,
			};

			db.Insert(toInsert);

			var insert3Check = rawTable.First(e => e.Id == 3);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(insert3Check.Value1, Is.EqualTo(/*lang=json,strict*/ "{\"some\":\"inserted3}\"}"));
				Assert.That(insert3Check.Value2, Is.EqualTo(JsonConvert.SerializeObject(new List<ItemClass> { new ItemClass { Value = "inserted3" } })));
				Assert.That(insert3Check.Enum, Is.EqualTo("Value3"));
				Assert.That(insert3Check.EnumNullable, Is.Null);
				Assert.That(insert3Check.EnumWithNull, Is.EqualTo("Value1"));
				Assert.That(insert3Check.EnumWithNullDeclarative, Is.EqualTo("Value1"));
				Assert.That(insert3Check.BoolValue, Is.EqualTo('Y'));
				Assert.That(insert3Check.AnotherBoolValue, Is.EqualTo('T'));

				Assert.That(table.Count(), Is.EqualTo(3));
			}
		}

		[Test]
		public void InsertExpression([DataSources(false)] string context, [Values(1, 2)] int iteration)
		{
			var ms = CreateMappingSchema();

			using var db = GetDataContext(context, ms);
			using var table = db.CreateLocalTable<MainClass>();
			var rawTable = db.GetTable<MainClassRaw>();

			var inserted  = new List<ItemClass> { new ItemClass { Value = "inserted" } };
			var boolValue = iteration % 2 == 0;
			table.Insert(() => new MainClass
			{
				Id = iteration,
				Value1 = new JArray(),
				Enum = EnumValue.Value1,
				Value2 = inserted,
				BoolValue = boolValue,
				AnotherBoolValue = boolValue
			});

			var record = rawTable.Single(e => e.Id == iteration);

			record.Id.ShouldBe(iteration);
			record.Value1.ShouldBe(JsonConvert.SerializeObject(new JArray()));
			record.Value2.ShouldBe(JsonConvert.SerializeObject(inserted));
			record.Enum.ShouldBe("Value1");
			record.EnumWithNull.ShouldBeNull();
			record.EnumWithNullDeclarative.ShouldBeNull();
			record.BoolValue.ShouldBe(boolValue ? 'Y' : 'N');
			record.AnotherBoolValue.ShouldBe(boolValue ? 'T' : 'F');
		}

		public class SqlDateTimeNullHandlingConverter : ValueConverterFunc<DateTime?, System.Data.SqlTypes.SqlDateTime>
		{
			public SqlDateTimeNullHandlingConverter() : base(
				model =>
				{
					if (model == null)
						return SqlDateTime.Null;

					return new SqlDateTime(model.Value);
				},
				provider =>
				{
					if (provider.IsNull)
						return null;

					return provider.Value;
				}, true)
			{
			}
		}

		[Table]
		public class SqlDateTimeConvTable
		{
			[PrimaryKey, Identity                                                  ] public int       Id                   { get; set; }
			[ValueConverter(ConverterType = typeof(SqlDateTimeNullHandlingConverter))]
			[Column(DataType = DataType.DateTime2, Precision = 0)                  ] public DateTime? FirstAppointmentTime { get; set; }
			[ValueConverter(ConverterType = typeof(SqlDateTimeNullHandlingConverter))]
			[Column(DataType = DataType.DateTime)                                  ] public DateTime? PassportDateOfIssue  { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3684")]
		public void ValueConverterFuncHandlesNullsForSqlDateTime([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			// remote context serialization for SqlDateTime
			var ms = new MappingSchema();
			ms.SetConvertExpression<SqlDateTime, string>(value => ((DateTime)value).ToBinary().ToString(CultureInfo.InvariantCulture));
			ms.SetConvertExpression<string, SqlDateTime>(value => DateTime.FromBinary(long.Parse(value, CultureInfo.InvariantCulture)));

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable<SqlDateTimeConvTable>();

			table.Insert(() => new SqlDateTimeConvTable());
			table.Insert(() => new SqlDateTimeConvTable() { FirstAppointmentTime = TestData.DateTime0, PassportDateOfIssue = TestData.DateTime3 });

			var data = table.OrderBy(_ => _.Id).ToArray();

			Assert.That(data, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(data[0].Id, Is.EqualTo(1));
				Assert.That(data[0].FirstAppointmentTime, Is.Null);
				Assert.That(data[0].PassportDateOfIssue, Is.Null);

				Assert.That(data[1].Id, Is.EqualTo(2));
				Assert.That(data[1].FirstAppointmentTime, Is.EqualTo(TestData.DateTime0));
				Assert.That(data[1].PassportDateOfIssue, Is.EqualTo(TestData.DateTime3));
			}
		}

		sealed class BoolConverterAttribute : ValueConverterAttribute
		{
			public BoolConverterAttribute()
			{
				ValueConverter = new ValueConverter<bool, string>(b => b ? "Y" : "N", m => m == "Y", false);
			}
		}

		sealed class BoolConverterNullableAttribute : ValueConverterAttribute
		{
			public BoolConverterNullableAttribute()
			{
				ValueConverter = new ValueConverter<bool?, string>(b => b == true ? "Y" : "N", m => m == "Y", false);
			}
		}

		sealed class BoolConverterNullsAttribute : ValueConverterAttribute
		{
			public BoolConverterNullsAttribute()
			{
				ValueConverter = new ValueConverter<bool, string?>(b => b ? "Y" : null, m => m == "Y", true);
			}
		}

		[Table]
		public class BoolConverterTable
		{
			[PrimaryKey                                                                        ] public int   Id    { get; set; }
			[Column(DataType = DataType.Char, Length = 1), BoolConverter                       ] public bool  Bool1 { get; set; }
			[Column(DataType = DataType.Char, Length = 1), BoolConverterNullable               ] public bool? Bool2 { get; set; }
			[Column(DataType = DataType.Char, Length = 1, CanBeNull = true), BoolConverterNulls] public bool  Bool3 { get; set; }

			public static readonly BoolConverterTable[] TestData = new BoolConverterTable[]
			{
				new BoolConverterTable() { Id = 1, Bool1 = true,  Bool2 = null,  Bool3 = false },
				new BoolConverterTable() { Id = 2, Bool1 = false, Bool2 = null,  Bool3 = true  },
				new BoolConverterTable() { Id = 3, Bool1 = false, Bool2 = true,  Bool3 = false },
				new BoolConverterTable() { Id = 4, Bool1 = true,  Bool2 = false, Bool3 = true  },
			};
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3830")]
		public void BoolColumnConverterInPredicates([DataSources] string context, [Values] bool inline)
		{
			using var db        = GetDataContext(context);
			db.InlineParameters = inline;
			using var table     = db.CreateLocalTable(BoolConverterTable.TestData);

			foreach (var record in BoolConverterTable.TestData)
			{
				// bool_field=value
				AssertRecord(record, table.Where(r => r.Bool1 == record.Bool1 && r.Bool2 == record.Bool2 && r.Bool3 == record.Bool3).ToArray());
				// bool_field
				if (record.Bool1 == true ) AssertRecord(record, table.Where(r => r.Bool1 && r.Bool2 == record.Bool2 && r.Bool3 == record.Bool3).ToArray());
				if (record.Bool3 == true ) AssertRecord(record, table.Where(r => r.Bool3 && r.Bool1 == record.Bool1 && r.Bool2 == record.Bool2).ToArray());
				// !bool_field
				if (record.Bool1 == false) AssertRecord(record, table.Where(r => !r.Bool1 && r.Bool2 == record.Bool2 && r.Bool3 == record.Bool3).ToArray());
				if (record.Bool3 == false) AssertRecord(record, table.Where(r => !r.Bool3 && r.Bool1 == record.Bool1 && r.Bool2 == record.Bool2).ToArray());
				// bool_field is null
				if (record.Bool2 == null ) AssertRecord(record, table.Where(r => r.Bool2 == null && r.Bool1 == record.Bool1 && r.Bool3 == record.Bool3).ToArray());
				// bool_field is not null
				if (record.Bool2 != null ) AssertRecord(record, table.Where(r => r.Bool2 != null && r.Bool1 == record.Bool1 && r.Bool3 == record.Bool3).ToArray());
			}

			static void AssertRecord(BoolConverterTable record, BoolConverterTable[] result)
			{
				Assert.That(result, Has.Length.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(result[0].Id, Is.EqualTo(record.Id));
					Assert.That(result[0].Bool1, Is.EqualTo(record.Bool1));
					Assert.That(result[0].Bool2, Is.EqualTo(record.Bool2));
					Assert.That(result[0].Bool3, Is.EqualTo(record.Bool3));
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3830")]
		public void OrderByBoolColumnWithConverter([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(BoolConverterTable.TestData);

			var expected = BoolConverterTable.TestData
				.OrderBy(r => r.Bool1)
				.ThenBy(r => r.Id)
				.Select(r => r.Id)
				.ToArray();

			table
				.OrderBy(r => r.Bool1)
				.ThenBy(r => r.Id)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe(expected);
		}

		[Test]
		public void ConditionNullTest([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			AreEqual(
				from p in Parent
				from i in new[] { 0, 1 }
				select new
				{
					ID    = i == 0 ? null : (int?)p.ParentID,
					Value = p.Value1
				} into p
				where p.ID == p.Value
				select p
				,
				from p in db.Parent
				from i in new[] { 0, 1 }
				select new
				{
					ID    = i == 0 ? null : (int?)p.ParentID,
					Value = p.Value1
				} into p
				where p.ID == p.Value
				select p);
		}

		static class EnumConverterModel
		{
			public sealed class Table
			{
				public required int Id { get; init; }

				[ValueConverter(ConverterType = typeof(EnumConverter))]
				[Column(DataType = DataType.NVarChar)]
				public required EnumValue EnumValue { get; init; }

				[ValueConverter(ConverterType = typeof(EnumConverter))]
				[Column(DataType = DataType.NVarChar, CanBeNull = true)]
				public required EnumValue EnumValueNullable { get; init; }

				[ValueConverter(ConverterType = typeof(EnumConverter))]
				[Column(DataType = DataType.NVarChar)]
				public required EnumValue? EnumValueNull { get; init; }

				sealed class EnumConverter() : ValueConverter<EnumValue, string>(
					v => v.ToString(),
#pragma warning disable CA2263 // Prefer generic overload when type is known
					v => (EnumValue)Enum.Parse(typeof(EnumValue), v),
#pragma warning restore CA2263 // Prefer generic overload when type is known
					false);

				public static readonly Table[] Data =
				[
					new (){ Id = 1, EnumValue = EnumValue.Admin, EnumValueNullable = EnumValue.Admin, EnumValueNull = null },
					new (){ Id = 2, EnumValue = EnumValue.User, EnumValueNullable = EnumValue.User, EnumValueNull = EnumValue.Admin },
					new (){ Id = 3, EnumValue = EnumValue.User, EnumValueNullable = EnumValue.User, EnumValueNull = EnumValue.User },
				];
			}

			public enum EnumValue
			{
				Admin,
				User
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5075")]
		public void EnumWithStringConverterComparedToNullable([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(EnumConverterModel.Table.Data);

			EnumConverterModel.EnumValue? value = EnumConverterModel.EnumValue.User;

			using (Assert.EnterMultipleScope())
			{
				Assert.That(tb.Where(t => t.EnumValue == value.Value).Count(), Is.EqualTo(2));
				Assert.That(tb.Where(t => t.EnumValue == value).Count(), Is.EqualTo(2));

				Assert.That(tb.Where(t => t.EnumValueNullable == value.Value).Count(), Is.EqualTo(2));
				Assert.That(tb.Where(t => t.EnumValueNullable == value).Count(), Is.EqualTo(2));

				Assert.That(tb.Where(t => t.EnumValueNull == value.Value).Count(), Is.EqualTo(1));
				Assert.That(tb.Where(t => t.EnumValueNull == value).Count(), Is.EqualTo(1));
			}

			value = null;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(tb.Where(t => t.EnumValue == value).Count(), Is.Zero);
				Assert.That(tb.Where(t => t.EnumValue == value!.Value).Count(), Is.Zero);

				Assert.That(tb.Where(t => t.EnumValueNullable == value).Count(), Is.Zero);
				Assert.That(tb.Where(t => t.EnumValueNullable == value!.Value).Count(), Is.Zero);

				Assert.That(tb.Where(t => t.EnumValueNull == value!.Value).Count(), Is.EqualTo(1));
				Assert.That(tb.Where(t => t.EnumValueNull == value).Count(), Is.EqualTo(1));
			}
		}

		[Table]
		class ConvertedArrayColumnTable
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DbType = "smallint[]"), ValueConverter(ConverterType = typeof(CustomConverter))]
			public PaymentType[]? Types { get; set; }

			sealed class CustomConverter() : ValueConverter<PaymentType[], short[]>(
				types => types.Select(t => (short)t).ToArray(),
				values => values.Select(v => (PaymentType)v).ToArray(),
				false);

			public enum PaymentType : short
			{
				One = 1,
				Two = 2
			}

			public static readonly ConvertedArrayColumnTable[] Data =
			[
				new () { Id = 1 }
			];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5310")]
		public void UpdateWithOutputAppliesValueConverter([IncludeDataSources(false, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(ConvertedArrayColumnTable.Data);

			var data = tb
				.Where(s => s.Id == 1)
				.Set(s => s.Types, [ConvertedArrayColumnTable.PaymentType.One])
				.UpdateWithOutput((_, inserted) => inserted)
				.ToArray();

			Assert.That(data, Has.Length.EqualTo(1));
			Assert.That(data[0].Types, Is.Not.Null.And.Length.EqualTo(1));
			Assert.That(data[0].Types[0], Is.EqualTo(ConvertedArrayColumnTable.PaymentType.One));
		}

		sealed class YesNoConverterAttribute : ValueConverterAttribute
		{
			public YesNoConverterAttribute(string yes, string? no)
			{
				ValueConverter = new ValueConverter<bool, string?>(
					b => b ? yes : no,
					s => s == yes,
					handlesNulls: no == null
				);
			}
		}

		[Table(Name = "TableWithConverterValue")]
		public class TableWithConverterValueRaw
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Char, Length = 1, CanBeNull = true)]
			public string? NoConversion { get; set; }

			[Column(DataType = DataType.Char, Length = 1, CanBeNull = true)]
			public string? Test1 { get; set; }

			[Column(DataType = DataType.Char, Length = 1, CanBeNull = true)]
			public string? Test2 { get; set; }

			public static readonly TableWithConverterValueRaw[] TestData = new TableWithConverterValueRaw[]
			{
				new () { Id = 1, NoConversion = "X", Test1 = "X", Test2 = "X" },
				new () { Id = 2, NoConversion = "X", Test1 = "X", Test2 = "X" },
				new () { Id = 3, NoConversion = null, Test1 = null, Test2 = null },
				new () { Id = 4, NoConversion = null, Test1 = null, Test2 = null },
			};
		}

		[Table(Name = "TableWithConverterValue")]
		public class TableWithConverterValue
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Char, Length = 1, CanBeNull = true)]
			public string? NoConversion { get; set; }

			[Column(DataType = DataType.Char, Length = 1, CanBeNull = true), YesNoConverter(yes: "X", no: null)]
			public bool Test1 { get; set; }

			[Column(DataType = DataType.Char, Length = 1, CanBeNull = true), YesNoConverter(yes: "X", no: null)]
			public bool Test2 { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5351")]
		public void UpdateValuesWithConversion([DataSources] string context, [Values] bool inline)
		{
			using var db        = GetDataContext(context);
			db.InlineParameters = inline;

			using var rawTable = db.CreateLocalTable(TableWithConverterValueRaw.TestData);
			var       table    = db.GetTable<TableWithConverterValue>();

			string key = "Valid";

			var updatedFalse = db.GetTable<TableWithConverterValue>().Update(
			  x => x.Id == 1, 
			  x => new() { Test1 = key == "Invalid" }
		    );

			var updatedFalseRecord = db.GetTable<TableWithConverterValue>().Where(x => x.Id == 1).Single();

			updatedFalseRecord.Test1.ShouldBeFalse();

			var updatedTrue = db.GetTable<TableWithConverterValue>().Update(
				x => x.Id == 2,
				x => new() { Test1 = key == "Valid" }
			);

			var updatedTrueRecord = db.GetTable<TableWithConverterValue>().Where(x => x.Id == 2).Single();
			updatedTrueRecord.Test1.ShouldBeTrue();

			var trueRecords = db.GetTable<TableWithConverterValue>().Where(x => x.Test1 == (key == "Valid")).ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5505")]
		public void UpdateValuesWithFieldOnRhsConversion([DataSources] string context, [Values] bool inline)
		{
			using var db        = GetDataContext(context);
			db.InlineParameters = inline;

			using var rawTable = db.CreateLocalTable(TableWithConverterValueRaw.TestData);

			// Id=1 starts with Test1='X' (true), Test2='X' (true).
			// RHS `!Test2` is a CLR-style boolean predicate over a converted column.
			// It must still be wrapped by the column's ToProvider (bool -> 'X'/null),
			// otherwise the SQL assigns a boolean predicate to a CHAR(1) column.
			var affected = db.GetTable<TableWithConverterValue>()
				.Where(x => x.Id == 1)
				.Set(x => x.Test1, x => !x.Test2)
				.Update();

			if (context.SupportsRowcount())
				affected.ShouldBe(1);

			var record = db.GetTable<TableWithConverterValue>().Where(x => x.Id == 1).Single();
			record.Test1.ShouldBeFalse();
			record.Test2.ShouldBeTrue();

			var raw = db.GetTable<TableWithConverterValueRaw>().Where(x => x.Id == 1).Single();
			raw.Test1.ShouldBeNull();
			raw.Test2.ShouldBe("X");
		}

		[Sql.Expression("({0} > 0)", ServerSideOnly = true, IsPredicate = true)]
		static bool IsPositive(int x) => throw new ServerSideOnlyException(nameof(IsPositive));

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5505")]
		public void UpdateValuesWithUnrelatedFunctionConversion([DataSources] string context, [Values] bool inline)
		{
			using var db        = GetDataContext(context);
			db.InlineParameters = inline;

			using var rawTable = db.CreateLocalTable(TableWithConverterValueRaw.TestData);

			// Id=1 starts with Test1='X' (true).
			// RHS is an [Sql.Expression] returning CLR bool computed from an unrelated
			// column (Id, not Test1). The function does not reference the target
			// column, so its result is still in CLR form and the column's ToProvider
			// must wrap it — otherwise the raw bool expression is assigned to a
			// CHAR(1) column (e.g. PG rejects with 22001 "value too long for type
			// character(1)").
			var affected = db.GetTable<TableWithConverterValue>()
				.Where(x => x.Id == 1)
				.Set(x => x.Test1, x => IsPositive(x.Id))
				.Update();

			if (context.SupportsRowcount())
				affected.ShouldBe(1);

			// Id=1 → (Id > 0) → true → converter writes 'X'
			var raw = db.GetTable<TableWithConverterValueRaw>().Where(x => x.Id == 1).Single();
			raw.Test1.ShouldBe("X");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5351")]
		public void UpdateValuesWithConversionWithARowShouldThrow([IncludeDataSources(TestProvName.AllOracle)] string context, [Values] bool inline)
		{
			using var db        = GetDataContext(context);
			db.InlineParameters = inline;

			using var rawTable = db.CreateLocalTable(TableWithConverterValueRaw.TestData);
			var       table    = db.GetTable<TableWithConverterValue>();

			Assert.That(() =>
				_ = table
					.Where(x => x.Id == 1)
					.Set(x => Sql.Row(x.Test1, x.Test2), x => Sql.Row(true, x.Test2))
					.Update(),
				Throws.TypeOf<LinqToDBException>());
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5351")]
		public void UpdateValuesWithConversionWithARowFromOtherTable([IncludeDataSources(TestProvName.AllOracle)] string context, [Values] bool inline)
		{
			using var db        = GetDataContext(context);
			db.InlineParameters = inline;

			using var rawTable = db.CreateLocalTable(TableWithConverterValueRaw.TestData);
			var       table    = db.GetTable<TableWithConverterValue>();

			_ = table
				.Where(x => x.Id == 1)
				.Set(
					x => Sql.Row(x.Test1, x.Test2, x.NoConversion),
					x => table
						.Where(o => o.Id == 2)
						.Select(o => Sql.Row(o.Test1, o.Test2, x.NoConversion))
						.Single()
				)
				.Update();
		}

		sealed class DefaultValuesTable
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(CanBeNull = false, DataType = DataType.Int32), ValueConverter(ConverterType = typeof(ClassToIntConverter))]
			public IntClass IntClassRequired { get; set; } = default!;
			[Column(CanBeNull = true, DataType = DataType.Int32), ValueConverter(ConverterType = typeof(ClassToIntConverter))]
			public IntClass? IntClassNullable { get; set; }

			[Column(CanBeNull = false, DataType = DataType.Int32), ValueConverter(ConverterType = typeof(ClassToIntWithNullConverter))]
			public IntClass? IntClassRequiredWithNull { get; set; }
			[Column(CanBeNull = true, DataType = DataType.Int32), ValueConverter(ConverterType = typeof(ClassToIntWithNullConverter))]
			public IntClass? IntClassNullableWithNull { get; set; }

			[Column(CanBeNull = false, DataType = DataType.VarChar, Length = 10), ValueConverter(ConverterType = typeof(StructToStringConverter))]
			public StringStruct StringStructRequired { get; set; } = default!;
			[Column(CanBeNull = true, DataType = DataType.VarChar, Length = 10), ValueConverter(ConverterType = typeof(StructToStringConverter))]
			public StringStruct? StringStructNullable { get; set; }

			[Column(CanBeNull = false, DataType = DataType.VarChar, Length = 10), ValueConverter(ConverterType = typeof(StructToStringWithNullConverter))]
			public StringStruct? StringStructRequiredWithNull { get; set; }
			[Column(CanBeNull = true, DataType = DataType.VarChar, Length = 10), ValueConverter(ConverterType = typeof(StructToStringWithNullConverter))]
			public StringStruct? StringStructNullableWithNull { get; set; }

			[Column(CanBeNull = false, DataType = DataType.VarChar, Length = 10), ValueConverter(ConverterType = typeof(ClassToStringConverter))]
			public StringClass StringClassRequired { get; set; } = default!;
			[Column(CanBeNull = true, DataType = DataType.VarChar, Length = 10), ValueConverter(ConverterType = typeof(ClassToStringConverter))]
			public StringClass? StringClassNullable { get; set; }

			[Column(CanBeNull = false, DataType = DataType.VarChar, Length = 10), ValueConverter(ConverterType = typeof(ClassToStringWithNullConverter))]
			public StringClass? StringClassRequiredWithNull { get; set; }
			[Column(CanBeNull = true, DataType = DataType.VarChar, Length = 10), ValueConverter(ConverterType = typeof(ClassToStringWithNullConverter))]
			public StringClass? StringClassNullableWithNull { get; set; }

			[Column(CanBeNull = false, DataType = DataType.Int32), ValueConverter(ConverterType = typeof(StructToIntConverter))]
			public IntStruct IntStructRequired { get; set; } = default!;
			[Column(CanBeNull = true, DataType = DataType.Int32), ValueConverter(ConverterType = typeof(StructToIntConverter))]
			public IntStruct? IntStructNullable { get; set; }

			[Column(CanBeNull = false, DataType = DataType.Int32), ValueConverter(ConverterType = typeof(StructToIntWithNullConverter))]
			public IntStruct? IntStructRequiredWithNull { get; set; }
			[Column(CanBeNull = true, DataType = DataType.Int32), ValueConverter(ConverterType = typeof(StructToIntWithNullConverter))]
			public IntStruct? IntStructNullableWithNull { get; set; }

			sealed class ClassToIntConverter() : ValueConverter<IntClass, int>(v => v.Value, v => new(v), false);
			sealed class ClassToIntWithNullConverter() : ValueConverter<IntClass?, int>(v => v == null ? -1 : v.Value, v => new(v), true);

			sealed class StructToStringConverter() : ValueConverter<StringStruct, string>(v => v.Value, v => new(v), false);
			sealed class StructToStringWithNullConverter() : ValueConverter<StringStruct?, string>(v => v == null ? "-1" : v.Value.Value, v => new(v), true);

			sealed class ClassToStringConverter() : ValueConverter<StringClass, string>(v => v.Value, v => new(v), false);
			sealed class ClassToStringWithNullConverter() : ValueConverter<StringClass?, string>(v => v == null ? "-1" : v.Value, v => new(v), true);

			sealed class StructToIntConverter() : ValueConverter<IntStruct, int>(v => v.Value, v => new(v), false);
			sealed class StructToIntWithNullConverter() : ValueConverter<IntStruct?, int>(v => v == null ? -1 : v.Value.Value, v => new(v), true);

			public sealed class IntClass(int value)
			{
				public int Value => value;
			}

			public readonly struct StringStruct(string value)
			{
				public string Value => value;
			}

			public sealed class StringClass(string value)
			{
				public string Value => value;
			}

			public readonly struct IntStruct(int value)
			{
				public int Value => value;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5427")]
		public void TestNullConversion([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<DefaultValuesTable>();

			db.Insert(new DefaultValuesTable()
			{
				Id = 1,
				StringStructRequired = new("must_set"),
				StringClassRequired = new("must_set")
			});
			db.Insert(new DefaultValuesTable()
			{
				Id = 2,

				IntClassRequired = new(1),
				IntClassNullable = new(1),
				IntClassRequiredWithNull = new(1),
				IntClassNullableWithNull = new(1),

				StringStructRequired = new("one"),
				StringStructNullable = new("one"),
				StringStructRequiredWithNull = new("one"),
				StringStructNullableWithNull = new("one"),

				StringClassRequired = new("one"),
				StringClassNullable = new("one"),
				StringClassRequiredWithNull = new("one"),
				StringClassNullableWithNull = new("one"),

				IntStructRequired = new(1),
				IntStructNullable = new(1),
				IntStructRequiredWithNull = new(1),
				IntStructNullableWithNull = new(1),
			});

			var res = tb.OrderBy(r => r.Id).ToArray();

			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].IntClassRequired.Value, Is.Zero);
				Assert.That(res[0].IntClassNullable, Is.Null);

				Assert.That(res[0].IntClassRequiredWithNull?.Value, Is.EqualTo(-1));
				Assert.That(res[0].IntClassNullableWithNull?.Value, Is.EqualTo(-1));

				Assert.That(res[0].StringStructRequired.Value, Is.EqualTo("must_set"));
				Assert.That(res[0].StringStructNullable, Is.Null);

				Assert.That(res[0].StringStructRequiredWithNull?.Value, Is.EqualTo("-1"));
				Assert.That(res[0].StringStructNullableWithNull?.Value, Is.EqualTo("-1"));

				Assert.That(res[0].StringClassRequired.Value, Is.EqualTo("must_set"));
				Assert.That(res[0].StringClassNullable, Is.Null);

				Assert.That(res[0].StringClassRequiredWithNull?.Value, Is.EqualTo("-1"));
				Assert.That(res[0].StringClassNullableWithNull?.Value, Is.EqualTo("-1"));

				Assert.That(res[0].IntStructRequired.Value, Is.Zero);
				Assert.That(res[0].IntStructNullable, Is.Null);

				Assert.That(res[0].IntStructRequiredWithNull?.Value, Is.EqualTo(-1));
				Assert.That(res[0].IntStructNullableWithNull?.Value, Is.EqualTo(-1));

				Assert.That(res[1].IntClassRequired.Value, Is.EqualTo(1));
				Assert.That(res[1].IntClassNullable?.Value, Is.EqualTo(1));

				Assert.That(res[1].IntClassRequiredWithNull?.Value, Is.EqualTo(1));
				Assert.That(res[1].IntClassNullableWithNull?.Value, Is.EqualTo(1));

				Assert.That(res[1].StringStructRequired.Value, Is.EqualTo("one"));
				Assert.That(res[1].StringStructNullable?.Value, Is.EqualTo("one"));

				Assert.That(res[1].StringStructRequiredWithNull?.Value, Is.EqualTo("one"));
				Assert.That(res[1].StringStructNullableWithNull?.Value, Is.EqualTo("one"));

				Assert.That(res[1].StringClassRequired.Value, Is.EqualTo("one"));
				Assert.That(res[1].StringClassNullable?.Value, Is.EqualTo("one"));

				Assert.That(res[1].StringClassRequiredWithNull?.Value, Is.EqualTo("one"));
				Assert.That(res[1].StringClassNullableWithNull?.Value, Is.EqualTo("one"));

				Assert.That(res[1].IntStructRequired.Value, Is.EqualTo(1));
				Assert.That(res[1].IntStructNullable?.Value, Is.EqualTo(1));

				Assert.That(res[1].IntStructRequiredWithNull?.Value, Is.EqualTo(1));
				Assert.That(res[1].IntStructNullableWithNull?.Value, Is.EqualTo(1));
			}
		}

		[Table]
		sealed class ScaledRow
		{
			[PrimaryKey] public int Id { get; set; }

			// Access has no 64-bit integer type, so it stores the count as CURRENCY - which carries one exactly.
			// The storage type is a provider detail here: what is under test is that the conversion survives.
			[Column(DataType = DataType.Int64)]
			[Column(Configuration = ProviderName.Access, DataType = DataType.Money)]
			public TimeSpan Span { get; set; }
		}

		/// <summary>
		/// A converted column keeps its conversion when it is read through a set operation.
		/// </summary>
		/// <remarks>
		/// The conversion is not applied by the SQL - it is applied when the row is materialised, by walking the
		/// column expression back to the descriptor that carries it. A provider that wraps a set-operation column
		/// breaks that walk unless the wrapper is transparent to it, and then the stored number is read raw: this
		/// one stores seconds, so losing the conversion reads ninety minutes as fifty-four hundred ticks.
		/// <para>
		/// Informix is the provider that does the wrapping, in <c>NVL(x, NULL)</c>, to stop its driver typing the
		/// column from the first branch alone. Nothing here is provider-specific though, and the assertion is the
		/// same everywhere.
		/// </para>
		/// </remarks>
		[Test]
		public void ConversionSurvivesASetOperation([DataSources] string context)
		{
			var value = TimeSpan.FromMinutes(90);
			var ms    = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<ScaledRow>()
					.Property(e => e.Span)
						.HasConversion(
							ts => ts.Ticks / TimeSpan.TicksPerSecond,
							v  => TimeSpan.FromTicks(v * TimeSpan.TicksPerSecond))
				.Build();

			using var db = GetDataContext(context, ms);
			using var t  = db.CreateLocalTable<ScaledRow>();

			db.Insert(new ScaledRow { Id = 1, Span = value });

			var rows = t
				.Select(r => new { Source = 1, r.Span })
				.Concat(t.Select(r => new { Source = 2, r.Span }))
				.OrderBy(r => r.Source)
				.ToList();

			rows.Count.ShouldBe(2);
			rows.Select(r => r.Span).ShouldBe([value, value]);
		}

		sealed class SeparatelyDeclaredRowA
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Int64)]
			[Column(Configuration = ProviderName.Access, DataType = DataType.Money)]
			public TimeSpan Span { get; set; }
		}

		sealed class SeparatelyDeclaredRowB
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.Int64)]
			[Column(Configuration = ProviderName.Access, DataType = DataType.Money)]
			public TimeSpan Span { get; set; }
		}

		/// <summary>
		/// Two columns declaring the same conversion separately are read the same way, and the comparison that
		/// establishes it does not depend on how the conversion spells its nullability.
		/// </summary>
		/// <remarks>
		/// The sibling above pairs a column with itself, so the two descriptors are one object and the comparison
		/// short-circuits on identity before looking at either conversion. Declared twice they are two objects that
		/// behave alike, which is what the comparison exists to recognise - and the only shape that reaches it.
		/// <para>
		/// Nullable storage under a non-nullable member is what makes the parameter and the value it stands for
		/// disagree: the conversion reads <c>v.Value</c>, so substituting a bare <see cref="long"/> for a
		/// <c>long?</c> parameter asks for a member that type does not have. That threw
		/// <em>Property 'Int64 Value' is not defined for type 'System.Int64'</em> while the query was still being
		/// built. The nullable-member spelling of the same thing failed the other way, silently: its conversion is
		/// wrapped in a nullability cast, and stripping the cast used to abandon the substitution underneath it, so
		/// two identical conversions compared unequal.
		/// </para>
		/// </remarks>
		[Test]
		public void SeparatelyDeclaredConversionsAreReadTheSameWay([DataSources] string context)
		{
			var value = TimeSpan.FromMinutes(90);
			var ms    = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<SeparatelyDeclaredRowA>()
					.Property(e => e.Span)
						.HasConversion(ts => (long?)ts.Ticks, v => TimeSpan.FromTicks(v!.Value))
				.Entity<SeparatelyDeclaredRowB>()
					.Property(e => e.Span)
						.HasConversion(ts => (long?)ts.Ticks, v => TimeSpan.FromTicks(v!.Value))
				.Build();

			using var db = GetDataContext(context, ms);
			using var a  = db.CreateLocalTable<SeparatelyDeclaredRowA>();
			using var b  = db.CreateLocalTable<SeparatelyDeclaredRowB>();

			db.Insert(new SeparatelyDeclaredRowA { Id = 1, Span = value });
			db.Insert(new SeparatelyDeclaredRowB { Id = 2, Span = value });

			var rows = a
				.Select(r => new { r.Id, r.Span })
				.Concat(b.Select(r => new { r.Id, r.Span }))
				.OrderBy(r => r.Id)
				.ToList();

			rows.Count.ShouldBe(2);
			rows.Select(r => r.Span).ShouldBe([value, value]);
		}

		/// <summary>
		/// Two columns whose conversions are the same conversion, declared once each rather than shared, meeting in
		/// one comparison.
		/// </summary>
		/// <remarks>
		/// The refusal below rests on a comparison of what two conversions do, and that comparison answers "no" when
		/// it cannot tell - so anything it fails to recognise is a query that used to work and now throws. Two
		/// separately declared instances of one conversion are the shape where that would bite, and the only one
		/// reaching the expression comparison at all: paired with itself a column is one descriptor object, and
		/// identity settles it before either conversion is looked at.
		/// </remarks>
		[Test]
		public void SeparatelyDeclaredConversionsStillCompare([DataSources] string context)
		{
			var value = TimeSpan.FromMinutes(90);
			var ms    = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<SeparatelyDeclaredRowA>()
					.Property(e => e.Span)
						.HasConversion(ts => (long?)ts.Ticks, v => TimeSpan.FromTicks(v!.Value))
				.Entity<SeparatelyDeclaredRowB>()
					.Property(e => e.Span)
						.HasConversion(ts => (long?)ts.Ticks, v => TimeSpan.FromTicks(v!.Value))
				.Build();

			using var db = GetDataContext(context, ms);
			using var a  = db.CreateLocalTable<SeparatelyDeclaredRowA>();
			using var b  = db.CreateLocalTable<SeparatelyDeclaredRowB>();

			db.Insert(new SeparatelyDeclaredRowA { Id = 1, Span = value });
			db.Insert(new SeparatelyDeclaredRowB { Id = 2, Span = value });

			var matched =
				(from x in a
				 from y in b
				 where x.Span == y.Span
				 select x.Id)
				.ToArray();

			matched.ShouldBe([1]);
		}

		sealed class BlankPaddedCharConverter : ValueConverter<char?, char>
		{
			public BlankPaddedCharConverter() : base(
				x => (!x.HasValue || x == default || x == '\0') ? ' ' : x.Value,
				x => char.IsLetterOrDigit(x) ? x : null,
				true)
			{
			}
		}

		[Table]
		sealed class SharedConverterRowA
		{
			[PrimaryKey                                                   ] public int   Id   { get; set; }
			[ValueConverter(ConverterType = typeof(BlankPaddedCharConverter))]
			[Column(Length = 1)                                           ] public char? Code { get; set; }
		}

		[Table]
		sealed class SharedConverterRowB
		{
			[PrimaryKey                                                   ] public int   Id   { get; set; }
			[ValueConverter(ConverterType = typeof(BlankPaddedCharConverter))]
			[Column(Length = 1)                                           ] public char? Code { get; set; }
		}

		/// <summary>
		/// Two columns naming the same converter class get one converter instance each, and still combine in a set
		/// operation.
		/// </summary>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6052")]
		public void SetOperationOverColumnsSharingAConverterClass([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var a  = db.CreateLocalTable([new SharedConverterRowA { Id = 1, Code = 'A' }, new SharedConverterRowA { Id = 2, Code = null }]);
			using var b  = db.CreateLocalTable([new SharedConverterRowB { Id = 3, Code = 'B' }]);

			var rows = a
				.Select(r => new { r.Id, r.Code })
				.Union(b.Select(r => new { r.Id, r.Code }))
				.OrderBy(r => r.Id)
				.ToList();

			rows.Select(r => r.Code).ShouldBe(['A', null, 'B']);
		}

		static DateTime HourShiftToStore  (DateTime v) => v.AddHours(1);
		static DateTime HourShiftFromStore(DateTime v) => v.AddHours(-1);

		[Table]
		sealed class ShiftedDateRow
		{
			[PrimaryKey] public int       Id    { get; set; }
			[Column]     public DateTime  Plain { get; set; }
			[Column]     public DateTime? Date  { get; set; }
		}

		static MappingSchema HourShiftMappingSchema()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<ShiftedDateRow>()
					.Property(e => e.Plain)
						.HasConversion(v => HourShiftToStore(v), v => HourShiftFromStore(v))
					.Property(e => e.Date)
						.HasConversion(
							v => v != null ? (DateTime?)HourShiftToStore(v.Value) : null,
							v => v != null ? (DateTime?)HourShiftFromStore(v.Value) : null)
				.Build();

			return ms;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5975")]
		public void InsertServerSideValueIntoClientConvertedColumn([DataSources] string context)
		{
			using var db = GetDataContext(context, HourShiftMappingSchema());
			using var t  = db.CreateLocalTable<ShiftedDateRow>();

			t.Insert(() => new ShiftedDateRow { Id = 1, Plain = Sql.CurrentTimestamp, Date = Sql.CurrentTimestamp });

			var row = t.Single();
			row.Date.ShouldNotBeNull();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5975")]
		public void UpdateServerSideValueIntoClientConvertedColumn([DataSources] string context)
		{
			var stored = new DateTime(2020, 1, 1, 10, 0, 0);
			var test   = new DateTime(2026, 6, 6, 1, 1, 1);

			using var db = GetDataContext(context, HourShiftMappingSchema());
			using var t  = db.CreateLocalTable(
			[
				new ShiftedDateRow { Id = 1, Plain = stored, Date = stored },
				new ShiftedDateRow { Id = 2, Plain = stored, Date = null   },
			]);

			t.Update(x => new ShiftedDateRow { Date = x.Date != null ? test : Sql.DateAdd(Sql.DateParts.Day, 1, x.Plain) });

			var rows = t.OrderBy(r => r.Id).ToArray();

			rows[0].Date.ShouldBe(test);
			rows[1].Date.ShouldNotBeNull();
		}

		/// <summary>
		/// A column converted on a plain member and one converted on a nullable member compare when the two
		/// conversions are one conversion, spelled once for each.
		/// </summary>
		/// <remarks>
		/// The nullable spelling guards the conversion with <c>v != null ? … : null</c>. A converter that does not
		/// handle nulls is never handed one, so the guard is not part of what it does to a stored value, and the
		/// two spellings must not be refused as divergent.
		/// </remarks>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void PlainAndNullableSpellingsOfOneConversionCompare([DataSources] string context)
		{
			var value = new DateTime(2020, 1, 1, 10, 0, 0);

			using var db = GetDataContext(context, HourShiftMappingSchema());
			using var t  = db.CreateLocalTable(
			[
				new ShiftedDateRow { Id = 1, Plain = value, Date = value             },
				new ShiftedDateRow { Id = 2, Plain = value, Date = value.AddDays(1) },
				new ShiftedDateRow { Id = 3, Plain = value, Date = null              },
			]);

			t
				.Where(r => r.Plain == r.Date)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Plain < r.Date)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([2]);
		}

		public enum NullableConversionSpelling
		{
			NullOnTheLeft,
			HasValue,
			EqualsNull,
			NotHasValue,
			DefaultForNull,
			NewForNull,
			GetValueOrDefault,
			UnguardedValue,
		}

		static MappingSchema NullableSpellingMappingSchema(
			Expression<Func<DateTime?, DateTime?>> toStore,
			Expression<Func<DateTime?, DateTime?>> fromStore)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<ShiftedDateRow>()
					.Property(e => e.Plain)
						.HasConversion(v => HourShiftToStore(v), v => HourShiftFromStore(v))
					.Property(e => e.Date)
						.HasConversion(toStore, fromStore)
				.Build();

			return ms;
		}

		static MappingSchema NullableSpellingMappingSchema(NullableConversionSpelling spelling)
		{
			return spelling switch
			{
				NullableConversionSpelling.NullOnTheLeft => NullableSpellingMappingSchema(
					v => null != v ? (DateTime?)HourShiftToStore(v.Value)   : null,
					v => null != v ? (DateTime?)HourShiftFromStore(v.Value) : null),

				NullableConversionSpelling.HasValue => NullableSpellingMappingSchema(
					v => v.HasValue ? (DateTime?)HourShiftToStore(v.Value)   : null,
					v => v.HasValue ? (DateTime?)HourShiftFromStore(v.Value) : null),

				NullableConversionSpelling.EqualsNull => NullableSpellingMappingSchema(
					v => v == null ? null : (DateTime?)HourShiftToStore(v.Value),
					v => v == null ? null : (DateTime?)HourShiftFromStore(v.Value)),

				NullableConversionSpelling.NotHasValue => NullableSpellingMappingSchema(
					v => !v.HasValue ? null : (DateTime?)HourShiftToStore(v.Value),
					v => !v.HasValue ? null : (DateTime?)HourShiftFromStore(v.Value)),

				NullableConversionSpelling.DefaultForNull => NullableSpellingMappingSchema(
					v => v != null ? HourShiftToStore(v.Value)   : default(DateTime?),
					v => v != null ? HourShiftFromStore(v.Value) : default(DateTime?)),

				NullableConversionSpelling.NewForNull => NullableSpellingMappingSchema(
					v => v != null ? HourShiftToStore(v.Value)   : new DateTime?(),
					v => v != null ? HourShiftFromStore(v.Value) : new DateTime?()),

				NullableConversionSpelling.GetValueOrDefault => NullableSpellingMappingSchema(
					v => HourShiftToStore(v.GetValueOrDefault()),
					v => HourShiftFromStore(v.GetValueOrDefault())),

				NullableConversionSpelling.UnguardedValue => NullableSpellingMappingSchema(
					v => HourShiftToStore(v!.Value),
					v => HourShiftFromStore(v!.Value)),

				_ => throw new ArgumentOutOfRangeException(nameof(spelling)),
			};
		}

		/// <summary>
		/// Every way of writing the conversion against a nullable member that only sets a null aside is the
		/// conversion its plain-member twin performs.
		/// </summary>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void NullableSpellingsOfOneConversionCompare([DataSources] string context, [Values] NullableConversionSpelling spelling)
		{
			var value = new DateTime(2020, 1, 1, 10, 0, 0);

			using var db = GetDataContext(context, NullableSpellingMappingSchema(spelling));
			using var t  = db.CreateLocalTable(
			[
				new ShiftedDateRow { Id = 1, Plain = value, Date = value             },
				new ShiftedDateRow { Id = 2, Plain = value, Date = value.AddDays(1) },
				new ShiftedDateRow { Id = 3, Plain = value, Date = null              },
			]);

			t
				.Where(r => r.Plain == r.Date)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);
		}

		/// <summary>
		/// A conditional choosing between the plain and the nullable spelling of one conversion is one SQL value read
		/// through one of them, and a NULL from the nullable branch stays NULL.
		/// </summary>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void ConditionalOverPlainAndNullableSpellingsReadsNull([DataSources] string context)
		{
			var value  = new DateTime(2020, 1, 1, 10, 0, 0);
			var value2 = value.AddDays(1);

			using var db = GetDataContext(context, HourShiftMappingSchema());
			using var t  = db.CreateLocalTable(
			[
				new ShiftedDateRow { Id = 1, Plain = value, Date = value2 },
				new ShiftedDateRow { Id = 2, Plain = value, Date = null   },
				new ShiftedDateRow { Id = 3, Plain = value, Date = value2 },
			]);

			t
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(r.Id == 1 ? (DateTime?)r.Plain : r.Date))
				.ToArray()
				.ShouldBe([value, null, value2]);
		}

		[Table]
		sealed class TicksConversionRow
		{
			[PrimaryKey] public int       Id    { get; set; }
			[Column]     public DateTime  Plain { get; set; }
			[Column]     public DateTime? Date  { get; set; }
		}

		static MappingSchema TicksConversionMappingSchema()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<TicksConversionRow>()
					.Property(e => e.Plain)
						.HasConversion(v => v.Ticks, v => new DateTime(v))
					.Property(e => e.Date)
						.HasConversion(
							v => v != null ? (long?)v.Value.Ticks : null,
							v => v != null ? (DateTime?)new DateTime(v.Value) : null)
				.Build();

			return ms;
		}

		/// <summary>
		/// The plain and the nullable spelling of one conversion compare, and share one reading, when the conversion
		/// changes the stored type as well.
		/// </summary>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void PlainAndNullableSpellingsOfOneTypeChangingConversionCompare([DataSources(TestProvName.AllAccess)] string context)
		{
			var value  = new DateTime(2020, 1, 1, 10, 0, 0);
			var value2 = value.AddDays(1);

			using var db = GetDataContext(context, TicksConversionMappingSchema());
			using var t  = db.CreateLocalTable(
			[
				new TicksConversionRow { Id = 1, Plain = value,  Date = value  },
				new TicksConversionRow { Id = 2, Plain = value,  Date = value2 },
				new TicksConversionRow { Id = 3, Plain = value2, Date = null   },
			]);

			t
				.Where(r => r.Plain == r.Date)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			t
				.Where(r => r.Plain < r.Date)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([2]);

			// the nullable arm first, so the plain value is read through the nullable conversion
			t
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(r.Id != 1 ? r.Date : (DateTime?)r.Plain))
				.ToArray()
				.ShouldBe([value, value2, null]);
		}

		[Table]
		sealed class ReferenceConversionRow
		{
			[PrimaryKey] public int     Id      { get; set; }
			[Column]     public string  Plain   { get; set; } = null!;
			[Column]     public string? Guarded { get; set; }
		}

		/// <summary>
		/// The null guard of a reference-typed conversion is set aside just as a nullable one's is.
		/// </summary>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void ReferenceSpellingsOfOneConversionCompare([DataSources] string context)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<ReferenceConversionRow>()
					.Property(e => e.Plain)
						.HasConversion(v => "#" + v, v => v.Substring(1))
					.Property(e => e.Guarded)
						.HasConversion(v => v != null ? "#" + v : null, v => v != null ? v.Substring(1) : null)
				.Build();

			using var db = GetDataContext(context, ms);
			using var t  = db.CreateLocalTable(
			[
				new ReferenceConversionRow { Id = 1, Plain = "a", Guarded = "a"  },
				new ReferenceConversionRow { Id = 2, Plain = "a", Guarded = "b"  },
				new ReferenceConversionRow { Id = 3, Plain = "a", Guarded = null },
			]);

			t
				.Where(r => r.Plain == r.Guarded)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);
		}

		static readonly Func<DateTime, DateTime> DelegateToStore   = HourShiftToStore;
		static readonly Func<DateTime, DateTime> DelegateFromStore = HourShiftFromStore;
		static readonly Func<DateTime, DateTime> OtherToStore      = v => v.AddHours(2);
		static readonly Func<DateTime, DateTime> OtherFromStore    = v => v.AddHours(-2);

		static Expression<Func<DateTime, DateTime>> PlainInvoking(Func<DateTime, DateTime> convert)
			=> v => convert(v);

		static Expression<Func<DateTime?, DateTime?>> GuardedInvoking(Func<DateTime, DateTime> convert)
			=> v => v != null ? (DateTime?)convert(v.Value) : null;

		static MappingSchema DelegateMappingSchema(Func<DateTime, DateTime> toStore, Func<DateTime, DateTime> fromStore)
			=> DelegateMappingSchema(DelegateToStore, DelegateFromStore, toStore, fromStore);

		static MappingSchema DelegateMappingSchema(
			Func<DateTime, DateTime> plainToStore,
			Func<DateTime, DateTime> plainFromStore,
			Func<DateTime, DateTime> guardedToStore,
			Func<DateTime, DateTime> guardedFromStore)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<ShiftedDateRow>()
					.Property(e => e.Plain)
						.HasConversion(PlainInvoking(plainToStore), PlainInvoking(plainFromStore))
					.Property(e => e.Date)
						.HasConversion(GuardedInvoking(guardedToStore), GuardedInvoking(guardedFromStore))
				.Build();

			return ms;
		}

		static Func<DateTime, DateTime> AddingHours(int hours) => v => v.AddHours(hours);

		/// <summary>
		/// Two conversions invoking one captured delegate are one conversion, though each holds it in a closure of its
		/// own.
		/// </summary>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void ConversionsInvokingOneDelegateCompare([DataSources] string context)
		{
			var value = new DateTime(2020, 1, 1, 10, 0, 0);

			using var db = GetDataContext(context, DelegateMappingSchema(DelegateToStore, DelegateFromStore));
			using var t  = db.CreateLocalTable(
			[
				new ShiftedDateRow { Id = 1, Plain = value, Date = value             },
				new ShiftedDateRow { Id = 2, Plain = value, Date = value.AddDays(1) },
			]);

			t
				.Where(r => r.Plain == r.Date)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);
		}

		static MappingSchema CapturedHoursMappingSchema(int hours)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<SchemaScopedConversionRow>()
					.Property(e => e.Value)
						.HasConversion(v => v.AddHours(hours), v => v.AddHours(-hours))
				.Build();

			return ms;
		}

		/// <summary>
		/// Two schemas whose conversions differ only in a captured value each keep their own conversion.
		/// </summary>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void SchemasConvertingOneMemberThroughACapturedValueStayApart([DataSources] string context)
		{
			var value = new DateTime(2020, 1, 1, 10, 0, 0);

			using var writer = GetDataContext(context, CapturedHoursMappingSchema(3));
			using var t      = CreateCommittedTable(writer, value);

			using var reader = GetDataContext(context, CapturedHoursMappingSchema(4));

			reader
				.GetTable<SchemaScopedConversionRow>()
				.Single()
				.Value
				.ShouldBe(value.AddHours(-1));
		}

		[Table]
		sealed class SchemaScopedConversionRow
		{
			[PrimaryKey] public int      Id    { get; set; }
			[Column]     public DateTime Value { get; set; }
		}

		// Access commits an implicit transaction asynchronously, so a second connection could read the table before the row lands
		static TempTable<SchemaScopedConversionRow> CreateCommittedTable(ITestDataContext writer, DateTime value)
		{
			var table = writer.CreateLocalTable<SchemaScopedConversionRow>();

			// a remote context has no transaction, so a traced commit would make the direct and remote baselines differ
			using (new DisableBaseline("test setup"))
			using (var tr = writer.BeginTransaction())
			{
				writer.Insert(new SchemaScopedConversionRow { Id = 1, Value = value });
				tr?.Commit();
			}

			return table;
		}

		static MappingSchema SchemaScopedConversionMappingSchema(
			Expression<Func<DateTime, DateTime>> toStore,
			Expression<Func<DateTime, DateTime>> fromStore)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<SchemaScopedConversionRow>()
					.Property(e => e.Value)
						.HasConversion(toStore, fromStore)
				.Build();

			return ms;
		}

		/// <summary>
		/// Two schemas converting one member differently each keep their own conversion.
		/// </summary>
		/// <remarks>
		/// A schema's identity is built from its mapping attributes, so an attribute that does not say which
		/// conversion it carries gives both schemas one identity, and whichever reaches the mapping caches first
		/// converts for both.
		/// </remarks>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void SchemasConvertingOneMemberDifferentlyStayApart([DataSources] string context)
		{
			var value = new DateTime(2020, 1, 1, 10, 0, 0);

			using var writer = GetDataContext(context, SchemaScopedConversionMappingSchema(v => v.AddHours(1), v => v.AddHours(-1)));
			using var t      = CreateCommittedTable(writer, value);

			using var reader = GetDataContext(context, SchemaScopedConversionMappingSchema(v => v.AddHours(2), v => v.AddHours(-2)));

			reader
				.GetTable<SchemaScopedConversionRow>()
				.Single()
				.Value
				.ShouldBe(value.AddHours(-1));
		}

		public enum DivergentNullableConversion
		{
			OtherConversion,
			ReversedGuard,
			OtherDelegate,
			OneLambdaTwoClosures,
		}

		/// <summary>
		/// A null guard is set aside only when what is left is the plain member's conversion: a guard around
		/// another conversion, or one that answers null for a value, is still refused.
		/// </summary>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void NullableSpellingOfAnotherConversionIsRefused([DataSources] string context, [Values] DivergentNullableConversion divergence)
		{
			var ms = divergence switch
			{
				DivergentNullableConversion.OtherConversion => NullableSpellingMappingSchema(
					v => v != null ? (DateTime?)v.Value.AddHours(2)  : null,
					v => v != null ? (DateTime?)v.Value.AddHours(-2) : null),

				DivergentNullableConversion.ReversedGuard => NullableSpellingMappingSchema(
					v => v != null ? null : (DateTime?)HourShiftToStore(v.GetValueOrDefault()),
					v => v != null ? null : (DateTime?)HourShiftFromStore(v.GetValueOrDefault())),

				DivergentNullableConversion.OtherDelegate => DelegateMappingSchema(OtherToStore, OtherFromStore),

				// one lambda, so one method, but two delegates: which closure each reads is not known to be the same
				DivergentNullableConversion.OneLambdaTwoClosures => DelegateMappingSchema(
					AddingHours(1), AddingHours(-1),
					AddingHours(1), AddingHours(-1)),

				_ => throw new ArgumentOutOfRangeException(nameof(divergence)),
			};

			using var db = GetDataContext(context, ms);
			using var t  = db.CreateLocalTable<ShiftedDateRow>();

			var compared = () => t
				.Where(r => r.Plain == r.Date)
				.ToArray();

			var refusal = string.Format(
				CultureInfo.InvariantCulture,
				ErrorHelper.Error_ValueConverter_DivergentOperands,
				nameof(ShiftedDateRow.Plain),
				nameof(ShiftedDateRow.Date));

			compared
				.ShouldThrow<LinqToDBException>()
				.Message
				.ShouldContain(refusal);
		}

		[ActiveIssue(6188, ErrorMessage = "<System.ArgumentException: Argument types do not match",
			Details = "Sql.AsSql over a conditional of two differently converted columns fails in Expression.Condition instead of the divergent-operands refusal; every measured provider.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6188")]
		public void AsSqlConditionalOfDivergentConvertersIsRefused([DataSources] string context)
		{
			var ms = NullableSpellingMappingSchema(
				v => v != null ? (DateTime?)v.Value.AddHours(2)  : null,
				v => v != null ? (DateTime?)v.Value.AddHours(-2) : null);

			using var db = GetDataContext(context, ms);
			using var t  = db.CreateLocalTable<ShiftedDateRow>();

			var query = t
				.Select(r => Sql.AsSql(r.Id == 1 ? (DateTime?)r.Plain : r.Date));

			var refusal = string.Format(
				CultureInfo.InvariantCulture,
				ErrorHelper.Error_ValueConverter_DivergentOperands,
				nameof(ShiftedDateRow.Plain),
				nameof(ShiftedDateRow.Date));

			Assert.That(() => query.ToArray(), Throws.TypeOf<LinqToDBException>().And.Message.Contains(refusal));
		}

		/// <summary>
		/// A reference type that answers its own null test: <see cref="HasValue"/> and the equality operators treat an
		/// instance without a value as null.
		/// </summary>
		sealed class CountOption
		{
			public CountOption(bool hasValue, int value)
			{
				HasValue = hasValue;
				Value    = value;
			}

			public bool HasValue { get; }
			public int  Value    { get; }

			static bool IsEmpty(CountOption? option) => option is null || !option.HasValue;

			public static bool operator ==(CountOption? left, CountOption? right)
				=> IsEmpty(left) ? IsEmpty(right) : !IsEmpty(right) && left!.Value == right!.Value;

			public static bool operator !=(CountOption? left, CountOption? right) => !(left == right);

			public override bool Equals(object? obj) => obj is CountOption other && this == other;

			public override int GetHashCode() => IsEmpty(this) ? 0 : Value.GetHashCode();
		}

		[Table]
		sealed class CountOptionRow
		{
			[PrimaryKey] public int          Id      { get; set; }
			[Column]     public CountOption  Plain   { get; set; } = null!;
			[Column]     public CountOption? Guarded { get; set; }
		}

		public enum OwnNullTest
		{
			HasValueMember,
			EqualityOperator,
		}

		/// <summary>
		/// A null test a reference type answers itself is not set aside: it can answer null for an instance, which
		/// the converter is handed, so the guarded conversion stores something else for it.
		/// </summary>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void OwnNullTestOfAReferenceTypeIsRefused([DataSources] string context, [Values] OwnNullTest nullTest)
		{
			Expression<Func<CountOption?, int?>> guarded = nullTest switch
			{
				OwnNullTest.HasValueMember   => v => v!.HasValue ? (int?)v.Value : null,
				OwnNullTest.EqualityOperator => v => v != null ? (int?)v.Value : null,
				_                            => throw new ArgumentOutOfRangeException(nameof(nullTest)),
			};

			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<CountOptionRow>()
					.Property(e => e.Plain)
						.HasConversion(v => (int?)v.Value, v => new CountOption(true, v.GetValueOrDefault()))
					.Property(e => e.Guarded)
						.HasConversion(guarded, v => new CountOption(true, v.GetValueOrDefault()))
				.Build();

			using var db = GetDataContext(context, ms);
			using var t  = db.CreateLocalTable<CountOptionRow>();

			var compared = () => t
				.Where(r => r.Plain == r.Guarded)
				.ToArray();

			var refusal = string.Format(
				CultureInfo.InvariantCulture,
				ErrorHelper.Error_ValueConverter_DivergentOperands,
				nameof(CountOptionRow.Plain),
				nameof(CountOptionRow.Guarded));

			compared
				.ShouldThrow<LinqToDBException>()
				.Message
				.ShouldContain(refusal);
		}

		/// <summary>
		/// A value type whose equality, declared on its nullable form, treats a zero count as null.
		/// </summary>
		readonly struct SentinelCount : IEquatable<SentinelCount>
		{
			public SentinelCount(int value) => Value = value;

			public int Value { get; }

			static bool IsNull(SentinelCount? count) => count.GetValueOrDefault().Value == 0;

			public static bool operator ==(SentinelCount? left, SentinelCount? right)
				=> IsNull(left) ? IsNull(right) : !IsNull(right) && left.GetValueOrDefault().Value == right.GetValueOrDefault().Value;

			public static bool operator !=(SentinelCount? left, SentinelCount? right) => !(left == right);

			public bool Equals(SentinelCount other) => this == other;

			public override bool Equals(object? obj) => obj is SentinelCount other && Equals(other);

			public override int GetHashCode() => IsNull(this) ? 0 : Value.GetHashCode();
		}

		[Table]
		sealed class SentinelCountRow
		{
			[PrimaryKey] public int            Id      { get; set; }
			[Column]     public SentinelCount  Plain   { get; set; }
			[Column]     public SentinelCount? Guarded { get; set; }
		}

		/// <summary>
		/// A null comparison on a nullable value type is set aside only when it is lifted: an operator declared on the
		/// nullable form itself can answer null for a value, so the guarded conversion stores something else for it.
		/// </summary>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void NonLiftedNullComparisonOfAValueTypeIsRefused([DataSources] string context)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<SentinelCountRow>()
					.Property(e => e.Plain)
						.HasConversion(v => (int?)v.Value, v => new SentinelCount(v.GetValueOrDefault()))
					.Property(e => e.Guarded)
						.HasConversion(
							v => v != null ? (int?)v.Value.Value : null,
							v => v != null ? (SentinelCount?)new SentinelCount(v.Value) : null)
				.Build();

			using var db = GetDataContext(context, ms);
			using var t  = db.CreateLocalTable<SentinelCountRow>();

			var compared = () => t
				.Where(r => r.Plain == r.Guarded)
				.ToArray();

			var refusal = string.Format(
				CultureInfo.InvariantCulture,
				ErrorHelper.Error_ValueConverter_DivergentOperands,
				nameof(SentinelCountRow.Plain),
				nameof(SentinelCountRow.Guarded));

			compared
				.ShouldThrow<LinqToDBException>()
				.Message
				.ShouldContain(refusal);
		}

		[Table]
		sealed class NullableConvertedDateRowA
		{
			[PrimaryKey] public int       Id   { get; set; }
			[Column]     public DateTime? Date { get; set; }
		}

		[Table]
		sealed class NullableConvertedDateRowB
		{
			[PrimaryKey] public int       Id   { get; set; }
			[Column]     public DateTime? Date { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5976")]
		public void SetOperationOverNullableConversionsWithLiftedComparison([DataSources] string context)
		{
			var value = new DateTime(2020, 1, 1, 10, 0, 0);
			var ms    = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<NullableConvertedDateRowA>()
					.Property(e => e.Date)
						.HasConversion(
							v => v != null ? (DateTime?)HourShiftToStore(v.Value) : null,
							v => v != null ? (DateTime?)HourShiftFromStore(v.Value) : null)
				.Entity<NullableConvertedDateRowB>()
					.Property(e => e.Date)
						.HasConversion(
							v => v != null ? (DateTime?)HourShiftToStore(v.Value) : null,
							v => v != null ? (DateTime?)HourShiftFromStore(v.Value) : null)
				.Build();

			using var db = GetDataContext(context, ms);
			using var a  = db.CreateLocalTable([new NullableConvertedDateRowA { Id = 1, Date = value }]);
			using var b  = db.CreateLocalTable([new NullableConvertedDateRowB { Id = 2, Date = value }]);

			var rows = a
				.Select(r => new { r.Id, r.Date })
				.Concat(b.Select(r => new { r.Id, r.Date }))
				.OrderBy(r => r.Id)
				.ToList();

			rows.Count.ShouldBe(2);
			rows.Select(r => r.Date).ShouldBe([value, value]);
		}

		[Table]
		sealed class PlainConvertedDateRow
		{
			[PrimaryKey] public int      Id   { get; set; }
			[Column]     public DateTime Date { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5976")]
		public void SetOperationOverNullableAndPlainConversions([DataSources] string context)
		{
			var value = new DateTime(2020, 1, 1, 10, 0, 0);
			var ms    = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<NullableConvertedDateRowA>()
					.Property(e => e.Date)
						.HasConversion(
							v => v != null ? (DateTime?)HourShiftToStore(v.Value) : null,
							v => v != null ? (DateTime?)HourShiftFromStore(v.Value) : null)
				.Entity<PlainConvertedDateRow>()
					.Property(e => e.Date)
						.HasConversion(v => HourShiftToStore(v), v => HourShiftFromStore(v))
				.Build();

			using var db = GetDataContext(context, ms);
			using var a  = db.CreateLocalTable([new NullableConvertedDateRowA { Id = 1, Date = value }]);
			using var c  = db.CreateLocalTable([new PlainConvertedDateRow { Id = 2, Date = value }]);

			var rows = a
				.Select(r => new { r.Id, r.Date })
				.Concat(c.Select(r => new { r.Id, Date = (DateTime?)r.Date }))
				.OrderBy(r => r.Id)
				.ToList();

			rows.Count.ShouldBe(2);
			rows.Select(r => r.Date).ShouldBe([value, value]);
		}

		/// <summary>
		/// The plain-member branch first, so the set operation's column is read through the plain conversion, and a
		/// NULL in the nullable branch that this reading has to leave alone.
		/// </summary>
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6181")]
		public void SetOperationOverPlainAndNullableConversionsReadsNull([DataSources] string context)
		{
			var value = new DateTime(2020, 1, 1, 10, 0, 0);
			var ms    = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<NullableConvertedDateRowA>()
					.Property(e => e.Date)
						.HasConversion(
							v => v != null ? (DateTime?)HourShiftToStore(v.Value) : null,
							v => v != null ? (DateTime?)HourShiftFromStore(v.Value) : null)
				.Entity<PlainConvertedDateRow>()
					.Property(e => e.Date)
						.HasConversion(v => HourShiftToStore(v), v => HourShiftFromStore(v))
				.Build();

			using var db = GetDataContext(context, ms);
			using var c  = db.CreateLocalTable([new PlainConvertedDateRow { Id = 1, Date = value }]);
			using var a  = db.CreateLocalTable(
			[
				new NullableConvertedDateRowA { Id = 2, Date = value },
				new NullableConvertedDateRowA { Id = 3, Date = null  },
			]);

			var rows = c
				.Select(r => new { r.Id, Date = (DateTime?)r.Date })
				.Concat(a.Select(r => new { r.Id, r.Date }))
				.OrderBy(r => r.Id)
				.ToList();

			rows
				.Select(r => r.Date)
				.ShouldBe([value, value, null]);
		}

		[Table]
		sealed class DivergentConversionRow
		{
			[PrimaryKey] public int Id      { get; set; }

			// One CLR type, one storage type, two conversions that disagree about what the stored number is. Both
			// are lossless and neither is unusual on its own; nothing but the conversions says they differ.
			[Column    ] public int Doubled { get; set; }
			[Column    ] public int Tripled { get; set; }

			// No conversion, which disagrees with either of them just as sharply: what this column stores is the
			// value, and what they store is not.
			[Column    ] public int Plain   { get; set; }
		}

		/// <summary>
		/// An operator between two columns whose value converters do not agree about what a stored value counts.
		/// </summary>
		/// <remarks>
		/// A conversion is not arithmetic on the SQL side, so an operator between two columns runs on the numbers
		/// they happen to be stored as: ten doubled and ten tripled add to fifty, which is then read back through
		/// one of the two conversions and answers twenty-five for a sum the CLR puts at twenty. Compared, the same
		/// two numbers answer no rows where the CLR answers one.
		/// <para>
		/// Not a duration problem - the pairing that reported it holds two <see cref="TimeSpan"/> columns counting
		/// different units, but the shape is any two columns of one type whose converters disagree, and integers
		/// scaled by two and by three are the smallest form of it.
		/// </para>
		/// <para>
		/// A column carrying no conversion at all is refused against a converted one on the same terms, and it is
		/// the commoner half of the shape: what it stores is the value itself and what the other stores is not, so
		/// an operator between them counts neither. Nothing about that pairing looks unusual in the query text,
		/// which is what makes it worth refusing rather than answering in the storage domain.
		/// </para>
		/// <para>
		/// Refused only where the answer has to come from the database. A projection reads each column on its own
		/// terms and the reader combines them, which is exact - and the two controls beside it are the pairings that
		/// were never in doubt: a column with itself, and a column with a plain value, which is written down through
		/// that column's own conversion and so arrives in its terms.
		/// </para>
		/// </remarks>
		[Test]
		public void DivergentConversionsRefuseToCombine([DataSources] string context)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<DivergentConversionRow>()
					.Property(e => e.Doubled)
						.HasConversion(v => v * 2, p => p / 2)
					.Property(e => e.Tripled)
						.HasConversion(v => v * 3, p => p / 3)
				.Build();

			using var db = GetDataContext(context, ms);
			using var t  = db.CreateLocalTable<DivergentConversionRow>();

			db.Insert(new DivergentConversionRow { Id = 1, Doubled = 10, Tripled = 10, Plain = 10 });

			string Refusal(string member1, string member2)
			{
				return string.Format(
					CultureInfo.InvariantCulture,
					ErrorHelper.Error_ValueConverter_DivergentOperands,
					member1,
					member2);
			}

			var combined = () => t
				.Select(r => Sql.AsSql(r.Doubled + r.Tripled))
				.ToArray();

			var compared = () => t
				.Where(r => r.Doubled == r.Tripled)
				.ToArray();

			var unconverted = () => t
				.Select(r => Sql.AsSql(r.Doubled + r.Plain))
				.ToArray();

			combined   .ShouldThrow<LinqToDBException>().Message.ShouldContain(Refusal(nameof(DivergentConversionRow.Doubled), nameof(DivergentConversionRow.Tripled)));
			compared   .ShouldThrow<LinqToDBException>().Message.ShouldContain(Refusal(nameof(DivergentConversionRow.Doubled), nameof(DivergentConversionRow.Tripled)));
			unconverted.ShouldThrow<LinqToDBException>().Message.ShouldContain(Refusal(nameof(DivergentConversionRow.Doubled), nameof(DivergentConversionRow.Plain)));

			var row = t
				.Select(r => new
				{
					Divergent   = r.Doubled + r.Tripled,
					Unmapped    = r.Doubled + r.Plain,
					SameColumn  = Sql.AsSql(r.Doubled + r.Doubled),
					NoConverter = Sql.AsSql(r.Plain   + r.Plain),
					PlainValue  = Sql.AsSql(r.Doubled + 5),
				})
				.Single();

			row.Divergent.ShouldBe(20);
			row.Unmapped.ShouldBe(20);
			row.SameColumn.ShouldBe(20);
			row.NoConverter.ShouldBe(20);
			row.PlainValue.ShouldBe(15);

			t.Count(r => r.Doubled == 10).ShouldBe(1);
		}

		sealed class StorageTransparentConverter : ValueConverter<int, int>, IStorageTransparentConverter
		{
			public StorageTransparentConverter() : base(v => v, p => p, false)
			{
			}
		}

		[Table]
		sealed class StorageTransparentRow
		{
			[PrimaryKey] public int Id     { get; set; }
			[Column, ValueConverter(ConverterType = typeof(StorageTransparentConverter))]
			             public int Marked { get; set; }
			[Column    ] public int Plain  { get; set; }
		}

		/// <summary>
		/// A converter marked as storing the value unchanged is not refused against a column without conversion.
		/// </summary>
		[Test]
		public void StorageTransparentConversionCombines([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable<StorageTransparentRow>();

			db.Insert(new StorageTransparentRow { Id = 1, Marked = 5, Plain = 5 });
			db.Insert(new StorageTransparentRow { Id = 2, Marked = 6, Plain = 7 });

			var ids = t
				.Where(r => r.Marked == r.Plain)
				.Select(r => r.Id)
				.ToArray();

			ids.ShouldBe([1]);

			var sums = t
				.OrderBy(r => r.Id)
				.Select(r => Sql.AsSql(r.Marked + r.Plain))
				.ToArray();

			sums.ShouldBe([10, 13]);
		}

		sealed class ScaledValueRow
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column    ] public int Value { get; set; }

			public static readonly ScaledValueRow[] Data =
			{
				new() { Id = 1, Value = 10 },
				new() { Id = 2, Value = 20 },
				new() { Id = 3, Value = 30 },
			};
		}

		/// <summary>
		/// A count over a column carrying a conversion answers how many rows there are, not a value of that column.
		/// </summary>
		/// <remarks>
		/// The descriptor walk treats a single-argument aggregate as transparent, which is right for <c>MIN</c>,
		/// <c>MAX</c> and <c>SUM</c> - they answer in the operand's own domain - and wrong for <c>COUNT</c>, which
		/// answers in a type of its own. The type guard meant to separate them compares the result type with the
		/// column's <em>member</em> type, so it cannot tell the two apart once that type is already <see cref="int"/>.
		/// <para>
		/// The conversion is deliberately <see langword="int"/> to <see langword="int"/> and lossy in a visible way: one mapping to a
		/// different provider type would be stopped by that guard and hide the defect. Halving is what makes it
		/// show - a running count of 1, 2, 3 came back as 0, 1, 1.
		/// </para>
		/// </remarks>
		[Test]
		public void CountOverAConvertedColumnIsNotConverted([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllPostgreSQL)] string context)
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<ScaledValueRow>()
					.Property(e => e.Value)
						.HasConversion(v => v * 2, p => p / 2)
				.Build();

			using var db = GetDataContext(context, ms);
			using var t  = db.CreateLocalTable(ScaledValueRow.Data);

			var counted = t
				.OrderBy(r => r.Id)
				.Select(r => Sql.Window.Count(r.Value, w => w.OrderBy(r.Id)))
				.ToArray();

			counted.ShouldBe([1, 2, 3]);

			// The aggregates that do answer in the column's own domain still read through the conversion.
			t.Max(r => r.Value).ShouldBe(30);
			t.Min(r => r.Value).ShouldBe(10);
		}

		sealed class TimesHundredConverter() : ValueConverter<int, int>(v => v * 100, v => v / 100, false);

		[Table]
		sealed class ConvertedAmount
		{
			[PrimaryKey]                                                             public int Id    { get; set; }
			[Column]                                                                 public int Group { get; set; }
			[Column, ValueConverter(ConverterType = typeof(TimesHundredConverter))] public int Cents { get; set; }
		}

		/// <summary>
		/// A value compared with a <c>SUM</c> over a converted column goes through the column's converter.
		/// </summary>
		[Test]
		public void SumOfConvertedColumnComparedWithValue([DataSources] string context)
		{
			var total = 7;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new ConvertedAmount[]
			{
				new() { Id = 1, Group = 1, Cents = 3 },
				new() { Id = 2, Group = 1, Cents = 4 },
				new() { Id = 3, Group = 2, Cents = 5 },
			});

			var count = table
				.GroupBy(x => x.Group)
				.Where(g => g.Sum(x => x.Cents) == total)
				.Count();

			count.ShouldBe(1);
		}

		/// <summary>
		/// A value added to, subtracted from or taken as a modulus of a converted column or its <c>SUM</c> goes
		/// through the column's converter; a factor or divisor does not.
		/// </summary>
		[Test]
		public void ArithmeticWithConvertedColumn([DataSources] string context)
		{
			var operand = 2;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new ConvertedAmount[]
			{
				new() { Id = 1, Group = 1, Cents = 3 },
				new() { Id = 2, Group = 1, Cents = 4 },
			});

			var group = table.GroupBy(x => x.Group);
			var row   = table.Where(x => x.Id == 1);

			group
				.Select(g => g.Sum(x => x.Cents) * operand)
				.Single()
				.ShouldBe(14);

			group
				.Select(g => operand * g.Sum(x => x.Cents))
				.Single()
				.ShouldBe(14);

			group
				.Select(g => g.Sum(x => x.Cents) / operand)
				.Single()
				.ShouldBe(3);

			group
				.Select(g => g.Sum(x => x.Cents) % operand)
				.Single()
				.ShouldBe(1);

			group
				.Select(g => g.Sum(x => x.Cents) + operand)
				.Single()
				.ShouldBe(9);

			row
				.Select(x => x.Cents * operand)
				.Single()
				.ShouldBe(6);

			row
				.Select(x => x.Cents % operand)
				.Single()
				.ShouldBe(1);

			row
				.Select(x => x.Cents + operand)
				.Single()
				.ShouldBe(5);

			row
				.Select(x => x.Cents - operand)
				.Single()
				.ShouldBe(1);
		}

		/// <summary>
		/// A value searched in a projected <c>SUM</c> over a converted column goes through the column's converter.
		/// </summary>
		[Test]
		public void SequenceContainsSumOfConvertedColumn([DataSources] string context)
		{
			var total = 7;

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new ConvertedAmount[]
			{
				new() { Id = 1, Group = 1, Cents = 3 },
				new() { Id = 2, Group = 1, Cents = 4 },
				new() { Id = 3, Group = 2, Cents = 5 },
			});

			var count = table
				.Count(t => table
					.GroupBy(x => x.Group)
					.Select(g => g.Sum(x => x.Cents))
					.Contains(total));

			count.ShouldBe(3);
		}

		[ActiveIssue(6850, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}6{1}but was",
			Details = "The column is read back as 600. Measured on every provider family, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6850")]
		public void UpdateExpressionOverConvertedColumnConvertsOnce([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new ConvertedAmount[]
			{
				new() { Id = 1, Group = 1, Cents = 5 },
			});

			table
				.Where(r => r.Id == 1)
				.Set(r => r.Cents, r => r.Cents + 1)
				.Update();

			var row = table.Single();

			row.Cents.ShouldBe(6);
		}

		sealed class HourConverter() : ValueConverter<DateTime, DateTime>(v => v.AddHours(-1), v => v.AddHours(1), false);

		[Table]
		sealed class HourShiftedAppointment
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.DateTime), ValueConverter(ConverterType = typeof(HourConverter))]
			public DateTime StartsAt { get; set; }

			[Column(DataType = DataType.DateTime), ValueConverter(ConverterType = typeof(HourConverter))]
			public DateTime EndsAt { get; set; }
		}

		static readonly DateTime AppointmentStart = new(2026, 5, 4, 12, 30, 0);

		static HourShiftedAppointment[] HourShiftedData() =>
		[
			new() { Id = 1, StartsAt = AppointmentStart, EndsAt = AppointmentStart },
		];

		// YDB is left out: it refuses the computed value, which is optional there, for a not null column;
		// https://github.com/linq2db/linq2db/issues/5595 is the same server error for a string
		[ActiveIssue(6850, Configurations = [TestProvName.AllAccess, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}15:30:00{1}but was",
			Details = "The column is read back one hour early, as 14:30:00. Measured on every provider family except YDB, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6850")]
		public void UpdateFromOtherColumnExpressionConvertsOnce([DataSources(TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(HourShiftedData());

			table
				.Set(r => r.EndsAt, r => r.StartsAt.AddHours(3))
				.Update();

			var row = table.Single();

			row.EndsAt.ShouldBe(AppointmentStart.AddHours(3));
		}

		// YDB is left out: it refuses the computed value, which is optional there, for a not null column;
		// https://github.com/linq2db/linq2db/issues/5595 is the same server error for a string
		[ActiveIssue(6850, Configurations = [TestProvName.AllAccess, TestProvName.AllClickHouse, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSQLite, TestProvName.AllSqlServer, TestProvName.AllSybase],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}15:30:00{1}but was",
			Details = "The column is read back one hour early, as 14:30:00. Measured on every provider family except YDB, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6850")]
		public void InsertFromOtherColumnExpressionConvertsOnce([DataSources(TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(HourShiftedData());

			table
				.Where(r => r.Id == 1)
				.Insert(table, r => new HourShiftedAppointment { Id = 2, StartsAt = r.StartsAt, EndsAt = r.StartsAt.AddHours(3) });

			var row = table.Single(r => r.Id == 2);

			row.EndsAt.ShouldBe(AppointmentStart.AddHours(3));
		}

		// YDB is left out: it refuses the computed value, which is optional there, for a not null column;
		// https://github.com/linq2db/linq2db/issues/5595 is the same server error for a string
		[ActiveIssue(6850, Configurations = [TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllInformix, TestProvName.AllOracle, TestProvName.AllPostgreSQL], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}15:30:00{1}but was",
			Details = "The column is read back one hour early, as 14:30:00. Measured on DB2 LUW, DuckDB, Informix.DB2, Oracle 11 to 23 (managed client) and PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6850")]
		public void UpdateSameColumnDateExpressionConvertsOnce([DataSources(TestProvName.AllYdb)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(HourShiftedData());

			table
				.Set(r => r.StartsAt, r => r.StartsAt.AddHours(3))
				.Update();

			var row = table.Single();

			row.StartsAt.ShouldBe(AppointmentStart.AddHours(3));
		}

		// The excluded providers fail on "date + TimeSpan" itself, see DateTimeFunctionsTests.DateTimeAddTimeSpan; SQLite writes a wrong date for it
		// (https://github.com/linq2db/linq2db/issues/6850#issuecomment-8136445472), and Access refuses a time parameter there over OLE DB.
		// YDB is left out: it refuses the computed value, which is optional there, for a not null column;
		// https://github.com/linq2db/linq2db/issues/5595 is the same server error for a string
		[ActiveIssue(6850, Configurations = [TestProvName.AllAccessOdbc, TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}15:30:00{1}but was",
			Details = "The column is read back one hour early, as 14:30:00. Measured on Access ACE ODBC, Access.LibRed.Accdb, ClickHouse (three clients), DuckDB, MySQL 5.7 and 8 (MySqlConnector), MariaDB 11, Oracle 11 to 23 (managed client) and PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote; Jet, LibRed.Mdb and MySql.Data are untested.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6850")]
		public void UpdateFromOtherColumnPlusTimeSpanConvertsOnce([DataSources(TestProvName.AllAccessOleDb, TestProvName.AllSqlServer, TestProvName.AllSQLite, TestProvName.AllDB2, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllYdb)] string context)
		{
			var span = TimeSpan.FromHours(3);

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(HourShiftedData());

			table
				.Set(r => r.EndsAt, r => r.StartsAt + span)
				.Update();

			var row = table.Single();

			row.EndsAt.ShouldBe(AppointmentStart.AddHours(3));
		}

		// The excluded providers fail on "date + TimeSpan" itself, see DateTimeFunctionsTests.DateTimeAddTimeSpan; SQLite writes a wrong date for it
		// (https://github.com/linq2db/linq2db/issues/6850#issuecomment-8136445472), and Access refuses a time parameter there over OLE DB.
		// YDB is left out: it refuses the computed value, which is optional there, for a not null column;
		// https://github.com/linq2db/linq2db/issues/5595 is the same server error for a string
		[ActiveIssue(6850, Configurations = [TestProvName.AllAccessOdbc, TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}15:30:00{1}but was",
			Details = "The column is read back one hour early, as 14:30:00. Measured on Access ACE ODBC, Access.LibRed.Accdb, ClickHouse (three clients), DuckDB, MySQL 5.7 and 8 (MySqlConnector), MariaDB 11, Oracle 11 to 23 (managed client) and PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote; Jet, LibRed.Mdb and MySql.Data are untested.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6850")]
		public void InsertFromOtherColumnPlusTimeSpanConvertsOnce([DataSources(TestProvName.AllAccessOleDb, TestProvName.AllSqlServer, TestProvName.AllSQLite, TestProvName.AllDB2, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllYdb)] string context)
		{
			var span = TimeSpan.FromHours(3);

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(HourShiftedData());

			table
				.Where(r => r.Id == 1)
				.Insert(table, r => new HourShiftedAppointment { Id = 2, StartsAt = r.StartsAt, EndsAt = r.StartsAt + span });

			var row = table.Single(r => r.Id == 2);

			row.EndsAt.ShouldBe(AppointmentStart.AddHours(3));
		}

		// The excluded providers fail on "date + TimeSpan" itself, see DateTimeFunctionsTests.DateTimeAddTimeSpan; SQLite writes a wrong date for it
		// (https://github.com/linq2db/linq2db/issues/6850#issuecomment-8136445472), and Access refuses a time parameter there over OLE DB.
		// YDB is left out: it refuses the computed value, which is optional there, for a not null column;
		// https://github.com/linq2db/linq2db/issues/5595 is the same server error for a string
		[ActiveIssue(6850, Configurations = [TestProvName.AllAccessOdbc, TestProvName.AllAccessLibRed, TestProvName.AllClickHouse, TestProvName.AllDuckDB, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllPostgreSQL], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}15:30:00{1}but was",
			Details = "The column is read back one hour early, as 14:30:00. Measured on Access ACE ODBC, Access.LibRed.Accdb, ClickHouse (three clients), DuckDB, MySQL 5.7 and 8 (MySqlConnector), MariaDB 11, Oracle 11 to 23 (managed client) and PostgreSQL 9.2, 9.3, 9.5, 18 and 19, direct and remote; Jet, LibRed.Mdb and MySql.Data are untested.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6850")]
		public void UpdateSameColumnPlusTimeSpanConvertsOnce([DataSources(TestProvName.AllAccessOleDb, TestProvName.AllSqlServer, TestProvName.AllSQLite, TestProvName.AllDB2, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllSapHana, TestProvName.AllSqlCe, TestProvName.AllSybase, TestProvName.AllYdb)] string context)
		{
			var span = TimeSpan.FromHours(3);

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(HourShiftedData());

			table
				.Set(r => r.StartsAt, r => r.StartsAt + span)
				.Update();

			var row = table.Single();

			row.StartsAt.ShouldBe(AppointmentStart.AddHours(3));
		}

		[Table]
		sealed class ScaledColumnsRow
		{
			[PrimaryKey] public int Id     { get; set; }
			[Column]     public int Cents  { get; set; }
			[Column]     public int Plain  { get; set; }
			[Column]     public int Tenths { get; set; }
		}

		static MappingSchema ScaledColumnsMappingSchema()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<ScaledColumnsRow>()
					.Property(e => e.Cents)
						.HasConversion(v => v * 100, v => v / 100)
					.Property(e => e.Tenths)
						.HasConversion(v => v * 10, v => v / 10)
				.Build();

			return ms;
		}

		static ScaledColumnsRow[] ScaledColumnsData() =>
		[
			new() { Id = 1, Cents = 5 },
		];

		[ActiveIssue(6849, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}5{1}but was",
			Details = "The plain column receives 500. Measured on every provider family, direct and remote. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6849")]
		public void AssignConvertedColumnToPlainColumn([DataSources] string context)
		{
			using var db = GetDataContext(context, ScaledColumnsMappingSchema());
			using var t  = db.CreateLocalTable(ScaledColumnsData());

			t
				.Where(r => r.Id == 1)
				.Set(r => r.Plain, r => r.Cents)
				.Update();

			var row = t.Single();

			row.Plain.ShouldBe(5);
		}

		[ActiveIssue(6849, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}5{1}but was",
			Details = "The target column is read back as 50. Measured on every provider family, direct and remote. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6849")]
		public void AssignBetweenDifferentlyConvertedColumns([DataSources] string context)
		{
			using var db = GetDataContext(context, ScaledColumnsMappingSchema());
			using var t  = db.CreateLocalTable(ScaledColumnsData());

			t
				.Where(r => r.Id == 1)
				.Set(r => r.Tenths, r => r.Cents)
				.Update();

			var row = t.Single();

			row.Tenths.ShouldBe(5);
		}

		[ActiveIssue(6849, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}{ Plain = 5, Tenths = 5 }{1}but was",
			Details = "The inserted row is read back as Plain = 500, Tenths = 50. Measured on every provider family, direct and remote. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6849")]
		public void InsertFromSelectBetweenDifferentlyConvertedColumns([DataSources] string context)
		{
			using var db = GetDataContext(context, ScaledColumnsMappingSchema());
			using var t  = db.CreateLocalTable(ScaledColumnsData());

			t
				.Where(r => r.Id == 1)
				.Insert(t, r => new ScaledColumnsRow { Id = 2, Cents = r.Cents, Plain = r.Cents, Tenths = r.Cents });

			var row = t.Single(r => r.Id == 2);

			new { row.Plain, row.Tenths }.ShouldBe(new { Plain = 5, Tenths = 5 });
		}

		[ActiveIssue(6849, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}{ Plain = 5, Tenths = 5 }{1}but was",
			Details = "The updated row is read back as Plain = 500, Tenths = 50. Measured on every provider family that runs the test, direct and remote. A refusal turns this red too.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6849")]
		public void MergeBetweenDifferentlyConvertedColumns([MergeDataContextSource] string context)
		{
			using var db = GetDataContext(context, ScaledColumnsMappingSchema());
			using var t  = db.CreateLocalTable(ScaledColumnsData());

			t
				.Merge()
				.Using(t.Where(r => r.Id == 1))
				.On((target, source) => target.Id == source.Id)
				.UpdateWhenMatched((target, source) => new ScaledColumnsRow { Plain = source.Cents, Tenths = source.Cents })
				.Merge();

			var row = t.Single();

			new { row.Plain, row.Tenths }.ShouldBe(new { Plain = 5, Tenths = 5 });
		}

		public class CustomStringField
		{
			public string Field1 { get; set; } = null!;

			public static CustomStringField? FromString(string? str)
			{
				if (string.IsNullOrEmpty(str))
					return null;
				return new CustomStringField { Field1 = str! };
			}

			public override string ToString()
			{
				return Field1;
			}
		}

		[Table("CustomFieldRecord")]
		public class CustomFieldStringRecord
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column]
			public string? Field1 { get; set; }
		}

		[Table("CustomFieldRecord")]
		public class CustomFieldRecord
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column]
			public CustomStringField? Field1 { get; set; }
		}

		[Table("CustomFieldRecord")]
		public class CustomFieldNVarCharRecord
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column(DataType = DataType.NVarChar)]
			public CustomStringField? Field1 { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1373")]
		public void InsertCustomTypeUntypedParameterConverter([DataSources] string context)
		{
			var ms = new MappingSchema();
			ms.SetConvertExpression<string?, CustomStringField?>(s => CustomStringField.FromString(s));
			ms.SetConvertExpression<CustomStringField, DataParameter>(
				_ => new DataParameter(null, _ != null ? _.ToString() : null), false);

			using var db = GetDataContext(context, ms);
			using var tbl = db.CreateLocalTable<CustomFieldStringRecord>();
			db.Insert(new CustomFieldNVarCharRecord()
			{
				Id = 1
			});

			db.Insert(new CustomFieldNVarCharRecord()
			{
				Id = 2,
				Field1 = new CustomStringField()
			});

			db.Insert(new CustomFieldNVarCharRecord()
			{
				Id = 3,
				Field1 = new CustomStringField() { Field1 = "test" }
			});

			AssertCustomFieldRows(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1373")]
		public void InsertCustomTypeTypedParameterConverter([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetConvertExpression<string?, CustomStringField?>(s => CustomStringField.FromString(s));
			ms.SetConvertExpression<CustomStringField, DataParameter>(
				_ => _ == null
					? new DataParameter(null, null, DataType.NVarChar)
					: new DataParameter(null, _.ToString(), DataType.NVarChar), false);

			using var db = GetDataContext(context, ms);
			using var tbl = db.CreateLocalTable<CustomFieldStringRecord>();
			db.Insert(new CustomFieldRecord()
			{
				Id = 1
			});

			db.Insert(new CustomFieldRecord()
			{
				Id = 2,
				Field1 = new CustomStringField()
			});

			db.Insert(new CustomFieldRecord()
			{
				Id = 3,
				Field1 = new CustomStringField() { Field1 = "test" }
			});

			AssertCustomFieldRows(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1373")]
		public void InsertCustomTypeTypedParameterConverterConditionalValue([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetConvertExpression<string?, CustomStringField?>(s => CustomStringField.FromString(s));
			ms.SetConvertExpression<CustomStringField, DataParameter>(
				_ => new DataParameter(null, _ == null ? null : _.ToString(), DataType.NVarChar), false);

			using var db = GetDataContext(context, ms);
			using var tbl = db.CreateLocalTable<CustomFieldStringRecord>();
			db.Insert(new CustomFieldRecord()
			{
				Id = 1
			});

			db.Insert(new CustomFieldRecord()
			{
				Id = 2,
				Field1 = new CustomStringField()
			});

			db.Insert(new CustomFieldRecord()
			{
				Id = 3,
				Field1 = new CustomStringField() { Field1 = "test" }
			});

			AssertCustomFieldRows(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1373")]
		public void InsertExpressionCustomTypeUntypedParameterConverter([DataSources] string context)
		{
			var ms = new MappingSchema();
			ms.SetConvertExpression<string?, CustomStringField?>(s => CustomStringField.FromString(s));
			ms.SetConvertExpression<CustomStringField, DataParameter>(
				_ => new DataParameter(null, _ != null ? _.ToString() : null), false);

			using var db = GetDataContext(context, ms);
			using var tbl = db.CreateLocalTable<CustomFieldStringRecord>();
			db.GetTable<CustomFieldNVarCharRecord>().Insert(() => new CustomFieldNVarCharRecord()
			{
				Id = 1,
				Field1 = null
			});

			db.GetTable<CustomFieldNVarCharRecord>().Insert(() => new CustomFieldNVarCharRecord()
			{
				Id = 2,
				Field1 = new CustomStringField()
			});

			db.GetTable<CustomFieldNVarCharRecord>().Insert(() => new CustomFieldNVarCharRecord()
			{
				Id = 3,
				Field1 = new CustomStringField() { Field1 = "test" }
			});

			AssertCustomFieldRows(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1373")]
		public void InsertExpressionCustomTypeTypedParameterConverter([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetConvertExpression<string?, CustomStringField?>(s => CustomStringField.FromString(s));
			ms.SetConvertExpression<CustomStringField?, DataParameter>(
				_ => _ == null
					? new DataParameter(null, null, DataType.NVarChar)
					: new DataParameter(null, _.ToString(), DataType.NVarChar), false);

			using var db = GetDataContext(context, ms);
			using var tbl = db.CreateLocalTable<CustomFieldStringRecord>();
			db.GetTable<CustomFieldRecord>().Insert(() => new CustomFieldRecord()
			{
				Id = 1,
				Field1 = null
			});

			db.GetTable<CustomFieldRecord>().Insert(() => new CustomFieldRecord()
			{
				Id = 2,
				Field1 = new CustomStringField()
			});

			db.GetTable<CustomFieldRecord>().Insert(() => new CustomFieldRecord()
			{
				Id = 3,
				Field1 = new CustomStringField() { Field1 = "test" }
			});

			AssertCustomFieldRows(db);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1373")]
		public void InsertExpressionCustomTypeTypedParameterConverterConditionalValue([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetConvertExpression<string?, CustomStringField?>(s => CustomStringField.FromString(s));
			ms.SetConvertExpression<CustomStringField, DataParameter>(
				_ => new DataParameter(null, _ == null ? null : _.ToString(), DataType.NVarChar), false);

			using var db = GetDataContext(context, ms);
			using var tbl = db.CreateLocalTable<CustomFieldStringRecord>();
			db.GetTable<CustomFieldRecord>().Insert(() => new CustomFieldRecord()
			{
				Id = 1,
				Field1 = null
			});

			db.GetTable<CustomFieldRecord>().Insert(() => new CustomFieldRecord()
			{
				Id = 2,
				Field1 = new CustomStringField()
			});

			db.GetTable<CustomFieldRecord>().Insert(() => new CustomFieldRecord()
			{
				Id = 3,
				Field1 = new CustomStringField() { Field1 = "test" }
			});

			AssertCustomFieldRows(db);
		}

		private static void AssertCustomFieldRows(Model.ITestDataContext db)
		{
			var result = db.GetTable<CustomFieldRecord>().OrderBy(_ => _.Id).ToArray();
			Assert.That(result, Has.Length.EqualTo(3));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(result[0].Id, Is.EqualTo(1));
				Assert.That(result[0].Field1, Is.Null);
				Assert.That(result[1].Id, Is.EqualTo(2));
				Assert.That(result[1].Field1, Is.Null);
				Assert.That(result[2].Id, Is.EqualTo(3));
				Assert.That(result[2].Field1, Is.Not.Null);
			}

			Assert.That(result[2].Field1!.Field1, Is.EqualTo("test"));
		}

		[Table]
		sealed class NodaLocalDateTimeTable
		{
			[Column] public int Id    { get; set; }
			[Column] public LocalDateTime Value { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2560")]
		public void InsertCustomTimeStructWithConvertersAndValueToSql([IncludeDataSources(TestProvName.AllSqlServer, TestProvName.AllClickHouse)] string context)
		{
			var ms = new MappingSchema();

			ms.SetDataType(typeof(LocalDateTime), new SqlDataType(new DbDataType(typeof(DateTime), DataType.DateTime)));

			ms.SetConverter<LocalDateTime, DataParameter>(timeStamp =>
				new DataParameter
				{
					Value = new DateTime(timeStamp.Year, timeStamp.Month, timeStamp.Day, timeStamp.Hour,
						timeStamp.Minute, timeStamp.Second, timeStamp.Millisecond),
					DataType = DataType.DateTime
				});

			ms.SetConverter<LocalDateTime, DateTime>(timeStamp =>
				new DateTime(timeStamp.Year, timeStamp.Month, timeStamp.Day, timeStamp.Hour,
					timeStamp.Minute, timeStamp.Second, timeStamp.Millisecond));

			ms.SetValueToSqlConverter(typeof(LocalDateTime), (sb, dt, v) =>
				{
					var d = (LocalDateTime)v;
					var d1 = new DateTime(d.Year, d.Month, d.Day, d.Hour,
						d.Minute, d.Second, d.Millisecond);

					sb.Append($"'{d1}'");
				}
			);

			using (var db = GetDataContext(context, ms))
			using (db.CreateLocalTable<NodaLocalDateTimeTable>())
			{
				var item = new NodaLocalDateTimeTable
				{
					Value = LocalDateTime.FromDateTime(TestData.DateTime),
				};

				db.Insert(item);
			}
		}

		[Table]
		sealed class CustomTypeConvertedTable
		{
			[Column] [PrimaryKey] public int Id { get; set; }

			private string? _value;

			[Column(DataType = DataType.NVarChar)]
			public AnredeAuswahlliste? Value
			{
				get => new AnredeAuswahlliste(_value);
				set => _value = value?.Value;
			}
		}

		public class AnredeAuswahlliste
		{
			public string? Value { get; set; }

			public const string Herr = "Herr";

			public const string Frau = "Frau";
			
			public AnredeAuswahlliste(string? value)
			{
				Value = value;
			}

			public static implicit operator AnredeAuswahlliste(string value)
				=> new AnredeAuswahlliste(value);

			public static implicit operator string?(AnredeAuswahlliste auswahlliste)
				=> auswahlliste.Value;

			public static bool operator ==(AnredeAuswahlliste? leftSide, string? rightSide)
				=> leftSide?.Value == rightSide;

			public static bool operator !=(AnredeAuswahlliste? leftSide, string? rightSide)
				=> leftSide?.Value != rightSide;

			public override bool Equals(object? obj)
			{
				return base.Equals(obj);
			}

			public override int GetHashCode()
			{
				return base.GetHashCode();
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2566")]
		public void CustomTypeWithConvertersInPredicate([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var items = new[]
			{
				new CustomTypeConvertedTable { Id = 1, Value = AnredeAuswahlliste.Frau },
				new CustomTypeConvertedTable { Id = 2, Value = AnredeAuswahlliste.Herr }
			};

			var ms = new MappingSchema();
			ms.SetConverter<string, AnredeAuswahlliste>(s => new AnredeAuswahlliste(s));
			ms.SetConverter<AnredeAuswahlliste, DataParameter>(v => new DataParameter("", v.Value));

			using var db = GetDataContext(context, ms);
			using var dataClasses = db.CreateLocalTable(items);
			var simple = dataClasses
					.Where(m => m.Value == AnredeAuswahlliste.Frau)
					.ToList();

			Assert.That(simple, Has.Count.EqualTo(1));

			var inList = dataClasses
					.Where(m => m.Value!.In<AnredeAuswahlliste>(AnredeAuswahlliste.Frau, AnredeAuswahlliste.Herr))
					.ToList();

			Assert.That(inList, Has.Count.EqualTo(2));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2566")]
		public void CustomTypeWithFluentConversionInPredicate([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var items = new[]
			{
				new CustomTypeConvertedTable { Id = 1, Value = AnredeAuswahlliste.Frau },
				new CustomTypeConvertedTable { Id = 2, Value = AnredeAuswahlliste.Herr }
			};

			var ms = new MappingSchema();
			var builder = new FluentMappingBuilder(ms);
			builder.Entity<CustomTypeConvertedTable>().Property(e => e.Value).HasConversion(v => v!.Value, s => new AnredeAuswahlliste(s)).Build();

			using var db = GetDataContext(context, ms);
			using var dataClasses = db.CreateLocalTable(items);
			var simple = dataClasses
					.Where(m => m.Value == AnredeAuswahlliste.Frau)
					.ToList();

			Assert.That(simple, Has.Count.EqualTo(1));

			var inList = dataClasses
					.Where(m => m.Value!.In<AnredeAuswahlliste>(AnredeAuswahlliste.Frau, AnredeAuswahlliste.Herr))
					.ToList();

			Assert.That(inList, Has.Count.EqualTo(2));
		}

		public readonly record struct Did(DateTime V)
		{
			public static bool operator <(Did left, Did right) => left.V < right.V;
			public static bool operator >(Did left, Did right) => left.V > right.V;
		}

		public enum DidMapping
		{
			Conversion,
			ConversionWithDataType,
			DateTimeParameter,
			DateTime2Parameter,
		}

		[Table]
		sealed class DidRow
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public Did Stamp { get; set; }
		}

		static MappingSchema DidMappingSchema(DidMapping mapping)
		{
			var ms = new MappingSchema();

			if (mapping is DidMapping.Conversion or DidMapping.ConversionWithDataType)
			{
				var property = new FluentMappingBuilder(ms)
					.Entity<DidRow>()
						.Property(e => e.Stamp);

				if (mapping is DidMapping.ConversionWithDataType)
					property.HasDataType(DataType.DateTime);

				property
					.HasConversion(v => v.V, v => new Did(v))
					.Build();
			}
			else
			{
				var dataType = mapping is DidMapping.DateTimeParameter ? DataType.DateTime : DataType.DateTime2;

				ms.AddScalarType(typeof(Did), dataType);
				ms.SetConverter<Did, DataParameter>(v => new DataParameter { Value = v.V, DataType = dataType });
				ms.SetConverter<DateTime, Did>(v => new Did(v));
			}

			return ms;
		}

		static DidRow[] DidData() =>
		[
			new() { Id = 1, Stamp = new(new DateTime(2026, 5, 1)) },
			new() { Id = 2, Stamp = new(new DateTime(2026, 5, 2)) },
			new() { Id = 3, Stamp = new(new DateTime(2026, 5, 3)) },
			new() { Id = 4, Stamp = new(new DateTime(2025, 5, 1)) },
		];

		// The report is about SQLite, where the list form returns the right row; DuckDB is the unaffected control.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6951")]
		public void ConvertedDateTimeColumnInList([IncludeDataSources(true, TestProvName.AllSQLite, ProviderName.DuckDB)] string context, [Values] DidMapping mapping)
		{
			var mayTwo = new Did(new DateTime(2026, 5, 2));
			var list   = new[] { mayTwo };

			using var db = GetDataContext(context, DidMappingSchema(mapping));
			using var t  = db.CreateLocalTable(DidData());

			var contained = t
				.Where(a => list.Contains(a.Stamp))
				.Select(a => a.Id)
				.ToArray();

			contained.ShouldBe([2]);
		}

		// The report is about SQLite (System.Data.SQLite was not run there); DuckDB is the unaffected control.
		[ActiveIssue(6951, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2]{1}but was",
			Details = "The filter returns the three rows of 2026. Measured on SQLite.MS and SQLite.Classic, direct and remote, with all four mappings.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6951")]
		public void ConvertedDateTimeColumnComparison([IncludeDataSources(true, TestProvName.AllSQLite, ProviderName.DuckDB)] string context, [Values] DidMapping mapping)
		{
			var mayTwo = new Did(new DateTime(2026, 5, 2));

			using var db = GetDataContext(context, DidMappingSchema(mapping));
			using var t  = db.CreateLocalTable(DidData());

			var equal = t
				.Where(a => a.Stamp == mayTwo)
				.Select(a => a.Id)
				.ToArray();

			equal.ShouldBe([2]);
		}

		// The report is about SQLite (System.Data.SQLite was not run there); DuckDB is the unaffected control.
		[ActiveIssue(6951, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 3, 4]{1}but was",
			Details = "The filter returns only the row of 2025. Measured on SQLite.MS and SQLite.Classic, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6951")]
		public void ConvertedDateTimeColumnInequality([IncludeDataSources(true, TestProvName.AllSQLite, ProviderName.DuckDB)] string context)
		{
			var mayTwo = new Did(new DateTime(2026, 5, 2));

			using var db = GetDataContext(context, DidMappingSchema(DidMapping.Conversion));
			using var t  = db.CreateLocalTable(DidData());

			var result = t
				.Where(a => a.Stamp != mayTwo)
				.OrderBy(a => a.Id)
				.Select(a => a.Id)
				.ToArray();

			result.ShouldBe([1, 3, 4]);
		}

		// The report is about SQLite (System.Data.SQLite was not run there); DuckDB is the unaffected control.
		[ActiveIssue(6951, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 4]{1}but was",
			Details = "The filter returns only the row of 2025. Measured on SQLite.MS and SQLite.Classic, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6951")]
		public void ConvertedDateTimeColumnLessThan([IncludeDataSources(true, TestProvName.AllSQLite, ProviderName.DuckDB)] string context)
		{
			var mayTwo = new Did(new DateTime(2026, 5, 2));

			using var db = GetDataContext(context, DidMappingSchema(DidMapping.Conversion));
			using var t  = db.CreateLocalTable(DidData());

			var result = t
				.Where(a => a.Stamp < mayTwo)
				.OrderBy(a => a.Id)
				.Select(a => a.Id)
				.ToArray();

			result.ShouldBe([1, 4]);
		}

		// The report is about SQLite (System.Data.SQLite was not run there); DuckDB is the unaffected control.
		[ActiveIssue(6951, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 3, 4]{1}but was",
			Details = "The three rows of 2026 are deleted instead of one. Measured on SQLite.MS and SQLite.Classic, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6951")]
		public void ConvertedDateTimeColumnDeleteByValue([IncludeDataSources(true, TestProvName.AllSQLite, ProviderName.DuckDB)] string context)
		{
			var mayTwo = new Did(new DateTime(2026, 5, 2));

			using var db = GetDataContext(context, DidMappingSchema(DidMapping.Conversion));
			using var t  = db.CreateLocalTable(DidData());

			t
				.Where(a => a.Stamp == mayTwo)
				.Delete();

			var left = t
				.OrderBy(a => a.Id)
				.Select(a => a.Id)
				.ToArray();

			left.ShouldBe([1, 3, 4]);
		}

		// The report is about SQLite (System.Data.SQLite was not run there); DuckDB is the unaffected control.
		[ActiveIssue(6951, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 9, 3, 1]{1}but was",
			Details = "The three rows of 2026 are updated instead of one. Measured on SQLite.MS and SQLite.Classic, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6951")]
		public void ConvertedDateTimeColumnUpdateByValue([IncludeDataSources(true, TestProvName.AllSQLite, ProviderName.DuckDB)] string context)
		{
			var mayTwo  = new Did(new DateTime(2026, 5, 2));
			var mayNine = new Did(new DateTime(2026, 5, 9));

			using var db = GetDataContext(context, DidMappingSchema(DidMapping.Conversion));
			using var t  = db.CreateLocalTable(DidData());

			t
				.Where(a => a.Stamp == mayTwo)
				.Set(a => a.Stamp, mayNine)
				.Update();

			var stamps = t
				.OrderBy(a => a.Id)
				.ToArray()
				.Select(a => a.Stamp.V.Day)
				.ToArray();

			stamps.ShouldBe([1, 9, 3, 1]);
		}

		// The report is about SQLite (System.Data.SQLite was not run there); DuckDB is the unaffected control.
		[ActiveIssue(6951, Configuration = TestProvName.AllSQLite, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[{ Left = 1, Right = 1 }, { Left = 2, Right = 2 }, { Left = 3, Right = 3 }, { Left = 4, Right = 4 }]{1}but was",
			Details = "The join matches every pair of rows of 2026. Measured on SQLite.MS and SQLite.Classic, direct and remote.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6951")]
		public void ConvertedDateTimeColumnJoin([IncludeDataSources(true, TestProvName.AllSQLite, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context, DidMappingSchema(DidMapping.Conversion));
			using var t  = db.CreateLocalTable(DidData());

			var query =
				from a in t
				join b in t on a.Stamp equals b.Stamp
				orderby a.Id, b.Id
				select new { Left = a.Id, Right = b.Id };

			var result = query.ToArray();

			result.ShouldBe(
			[
				new { Left = 1, Right = 1 },
				new { Left = 2, Right = 2 },
				new { Left = 3, Right = 3 },
				new { Left = 4, Right = 4 },
			]);
		}

		public readonly struct WrappedShort(short value) : IEquatable<WrappedShort>
		{
			[ExpressionMethod(nameof(GetRawValueExpression))]
			public short RawValue
			{
				get;
			} = value;

			/*
			public static implicit operator short(WrappedShort v) => v.RawValue;
			public static implicit operator WrappedShort(short v) => new(v);
			*/

			public override bool Equals     (object? obj)        => obj is WrappedShort other && RawValue == other.RawValue;
			public override int  GetHashCode()                   => RawValue.GetHashCode();
			public          bool Equals     (WrappedShort other) => RawValue == other.RawValue;

			private static Expression<Func<WrappedShort, short>> GetRawValueExpression()
			{
				return x => (short)(object)x;
			}
		}

		[Table]
		sealed class GroupStatsType
		{
			[Column, PrimaryKey]       public int    Id          { get; set; }
			[Column]                   public int    GroupId     { get; set; }
			[Column(CanBeNull = true)] public short? StatsTypeId { get; set; }
		}

		[Table]
		sealed class StatsType
		{
			[Column(DataType = DataType.Int16), PrimaryKey] public WrappedShort Id       { get; set; }
			[Column(CanBeNull = false)]                     public string       FullName { get; set; } = default!;
		}

		static MappingSchema CreateWrappedShortMappingSchema()
		{
			var ms      = new MappingSchema();
			var builder = new FluentMappingBuilder(ms);

			builder.Entity<StatsType>()
				.Property(e => e.Id)
				.HasConversion(v => v.RawValue, v => new WrappedShort(v));

			builder.Build();
			return ms;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5454")]
		public void StructRawValueLeftJoin([DataSources] string context)
		{
			var groupData = new[]
			{
				new GroupStatsType { Id = 1, GroupId = 10, StatsTypeId = 1 },
				new GroupStatsType { Id = 2, GroupId = 20, StatsTypeId = 2 },
				new GroupStatsType { Id = 3, GroupId = 30, StatsTypeId = null },
			};

			var typeData = new[]
			{
				new StatsType { Id = new WrappedShort(1), FullName = "Type1" },
				new StatsType { Id = new WrappedShort(2), FullName = "Type2" },
			};

			using var db     = GetDataContext(context, CreateWrappedShortMappingSchema());
			using var groups = db.CreateLocalTable(groupData);
			using var types  = db.CreateLocalTable(typeData);

			// Issue #5454: x.Id.RawValue == g.StatsTypeId throws
			// "The LINQ expression '(int?)(int)x.Id.RawValue' could not be converted to SQL"
			var query =
				from g in groups
				from st in types.LeftJoin(x => x.Id.RawValue == g.StatsTypeId)
				select new
				{
					g.StatsTypeId,
					StatsTypeName = st.FullName,
					g.GroupId,
				};

			var result = query.ToList();

			Assert.That(result, Has.Count.EqualTo(3));
		}
	}
}
