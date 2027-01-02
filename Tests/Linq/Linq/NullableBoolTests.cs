using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class NullableBoolTests : TestBase
	{
		record NullableBoolClass
		{
			[PrimaryKey] public int Id;
			public bool? Value;

			public static readonly NullableBoolClass[] Data = new NullableBoolClass[]
			{
				new () { Id = 1, Value = null },
				new () { Id = 2, Value = true },
				new () { Id = 3, Value = false },
			};
		}

		const string ProvidersThatDoNotSupportNullableBool = $"{TestProvName.AllAccess},{TestProvName.AllSybase}";

		[Test]
		public void TrueTest([DataSources(ProvidersThatDoNotSupportNullableBool)] string context)
		{
			using var db = GetDataContext(context);
			using var tt = db.CreateLocalTable(NullableBoolClass.Data);

			AreEqual(
				[NullableBoolClass.Data[1] ]
				,
				from t in tt
				where t.Value == true
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));

			AreEqual(
				[NullableBoolClass.Data[1] ]
				,
				from t in tt
				where Sql.AsNotNull(t.Value) == true
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));

			AreEqual(
				[NullableBoolClass.Data[0], NullableBoolClass.Data[2] ]
				,
				from t in tt
				where t.Value != true
				select t);

			Assert.That(LastQuery, Contains.Substring("IS NULL"));

			AreEqual(
				[NullableBoolClass.Data[2] ]
				,
				from t in tt
				where Sql.AsNotNull(t.Value) != true
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));
		}

		[Test]
		public void FalseTest([DataSources(ProvidersThatDoNotSupportNullableBool)] string context)
		{
			using var db = GetDataContext(context);
			using var tt = db.CreateLocalTable(NullableBoolClass.Data);

			AreEqual(
				[NullableBoolClass.Data[2] ]
				,
				from t in tt
				where t.Value == false
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));

			AreEqual(
				[NullableBoolClass.Data[2] ]
				,
				from t in tt
				where Sql.AsNotNull(t.Value) == false
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));

			AreEqual(
				[NullableBoolClass.Data[0], NullableBoolClass.Data[1] ]
				,
				from t in tt
				where t.Value != false
				select t);

			Assert.That(LastQuery, Contains.Substring("IS NULL"));

			AreEqual(
				[NullableBoolClass.Data[1] ]
				,
				from t in tt
				where Sql.AsNotNull(t.Value) != false
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));
		}

		[Test]
		public void NullTest([DataSources(ProvidersThatDoNotSupportNullableBool)] string context)
		{
			using var db = GetDataContext(context);
			using var tt = db.CreateLocalTable(NullableBoolClass.Data);

			AreEqual(
				[NullableBoolClass.Data[0] ]
				,
				from t in tt
				where t.Value == null
				select t);

			//TODO: weird test, we should not check for NULL in this case
			/*AreEqual(
				[ NullableBoolClass.Data[0] ]
				,
				from t in tt
				where Sql.AsNotNull(t.Value) == null
				select t);*/

			AreEqual(
				[NullableBoolClass.Data[1], NullableBoolClass.Data[2] ]
				,
				from t in tt
				where t.Value != null
				select t);

			//TODO: weird test, we should not check for NULL in this case
			/*AreEqual(
				[ NullableBoolClass.Data[1], NullableBoolClass.Data[2] ]
				,
				from t in tt
				where Sql.AsNotNull(t.Value) != null
				select t);*/
		}

		[Test]
		public void ValueTest([DataSources(ProvidersThatDoNotSupportNullableBool)] string context, [Values] bool? value)
		{
			using var db = GetDataContext(context);
			using var tt = db.CreateLocalTable(NullableBoolClass.Data);

			AreEqual(
				[NullableBoolClass.Data[value switch { null => 0, true => 1, false => 2 }] ]
				,
				from t in tt
				where t.Value == value
				select t);

			if (value is not null)
				Assert.That(LastQuery, Is.Not.Contains(" NULL"));

			AreEqual(
				value is null ? [] : [NullableBoolClass.Data[value switch { true => 1, false => 2 }] ]
				,
				from t in tt
				where Sql.AsNotNull(t.Value) == value
				select t, allowEmpty: true);

			if (value is not null)
				Assert.That(LastQuery, Is.Not.Contains(" NULL"));

			AreEqual(
				value switch { null => [NullableBoolClass.Data[1], NullableBoolClass.Data[2]], true => [NullableBoolClass.Data[0], NullableBoolClass.Data[2]], false => [NullableBoolClass.Data[0], NullableBoolClass.Data[1]] }
				,
				from t in tt
				where t.Value != value
				select t);

			if (value is not null)
				Assert.That(LastQuery, Contains.Substring("IS NULL"));

			AreEqual(
				value switch { null => NullableBoolClass.Data, true => [NullableBoolClass.Data[2]], false => [NullableBoolClass.Data[1]] }
				,
				from t in tt
				where Sql.AsNotNull(t.Value) != value
				select t);

			if (value is not null)
				Assert.That(LastQuery, Is.Not.Contains(" NULL"));
		}

		record NotNullableBoolClass
		{
			[PrimaryKey] public int Id;
			public bool Value;

			public static readonly NotNullableBoolClass[] Data = new NotNullableBoolClass[]
			{
				new () { Id = 2, Value = true },
				new () { Id = 3, Value = false },
			};

		}

		[Test]
		public void NotNullableTest([DataSources(ProvidersThatDoNotSupportNullableBool)] string context, [Values] bool compareNullsAsValues)
		{
			var data = NotNullableBoolClass.Data;

			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNullsAsValues ? CompareNulls.LikeClr : CompareNulls.LikeSql));
			using var tt = db.CreateLocalTable(data);

			AreEqual(
				[ data[0] ]
				,
				from t in tt
				where t.Value
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));

			AreEqual(
				[ data[0] ]
				,
				from t in tt
				where t.Value == true
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));

			AreEqual(
				[ data[1] ]
				,
				from t in tt
				where t.Value != true
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));

			AreEqual(
				[ data[1] ]
				,
				from t in tt
				where !t.Value
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));

			AreEqual(
				[ data[1] ]
				,
				from t in tt
				where t.Value == false
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));

			AreEqual(
				[ data[0] ]
				,
				from t in tt
				where t.Value != false
				select t);

			Assert.That(LastQuery, Is.Not.Contains(" NULL"));
		}

		[ActiveIssue(6964, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}1{1}but was",
			Details = "r.V == null over a subquery column holding !x.Value finds no row for a NULL Value; measured on every local provider of this test")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6964")]
		public void NegatedNullableBoolFromSubQueryStaysNull([DataSources(ProvidersThatDoNotSupportNullableBool)] string context)
		{
			using var db = GetDataContext(context);
			using var tt = db.CreateLocalTable(new[] { new NullableBoolClass { Id = 1, Value = null } });

			var count = tt
				.Select(x => new { V = !x.Value })
				.AsSubQuery()
				.Where(r => r.V == null)
				.Count();

			count.ShouldBe(1);
		}

		[ActiveIssue(6964, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be null but was",
			Details = "A subquery column holding !x.Value reads back as false for a NULL Value; measured on every local provider of this test")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6964")]
		public void NegatedNullableBoolFromSubQueryReadsNull([DataSources(ProvidersThatDoNotSupportNullableBool)] string context)
		{
			using var db = GetDataContext(context);
			using var tt = db.CreateLocalTable(new[] { new NullableBoolClass { Id = 1, Value = null } });

			var plain = tt
				.Select(x => !x.Value)
				.ToArray();

			plain.ShouldBe(new bool?[] { null });

			var rows = tt
				.Select(x => new { V = !x.Value })
				.AsSubQuery()
				.ToArray();

			rows.Length.ShouldBe(1);
			rows[0].V.ShouldBeNull();
		}

		// ClickHouse is not gated: it reads null there.
		[ActiveIssue(6964,
			Configurations =
			[
				TestProvName.AllDB2,
				TestProvName.AllDuckDB,
				TestProvName.AllFirebird,
				TestProvName.AllInformix,
				TestProvName.AllMySql,
				TestProvName.AllOracle,
				TestProvName.AllPostgreSQL,
				TestProvName.AllSapHana,
				ProviderName.SqlCe,
				TestProvName.AllSQLite,
				TestProvName.AllSqlServer,
				TestProvName.AllYdb,
			],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be null but was",
			Details = "Max() over !t.Value returns false for a set whose only value is NULL. Measured on DB2, DuckDB, Firebird 2.5, 3 and 5, Informix.DB2, MySqlConnector 5.7 and 8.0, MariaDB 11, Oracle 11 to 23 (managed), PostgreSQL 9.2, 9.3, 9.5, 18 and 19, SapHana.Native, SqlCe, SQLite.Classic, SQLite.MS, SQL Server 2017, 2022 and 2025 (MS client) and YDB; the other versions and clients of these families were not measured")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6964")]
		public void MaxOfNegatedNullableBoolOverOnlyNullIsNull([DataSources(ProvidersThatDoNotSupportNullableBool)] string context)
		{
			using var db = GetDataContext(context);
			using var tt = db.CreateLocalTable(new[] { new NullableBoolClass { Id = 1, Value = null } });

			var max = tt
				.Select(t => !t.Value)
				.Max();

			max.ShouldBeNull();
		}

		sealed class LiftedBoolOperandRow
		{
			[PrimaryKey] public int   Id   { get; set; }
			             public int?  A    { get; set; }
			             public int?  B    { get; set; }
			             public bool? Flag { get; set; }
		}

		[ActiveIssue(6244, Configuration = TestProvName.AllSqlServerSystem, ErrorTypeName = "System.Data.SqlClient.SqlException", ErrorMessage = "Incorrect syntax near '='",
			Details = "Lifted bool? & / | over a comparison renders a comparison as a bitwise operand; measured on SqlServer.2022")]
		[ActiveIssue(6244, Configuration = TestProvName.AllSqlServerMS, ErrorTypeName = "Microsoft.Data.SqlClient.SqlException", ErrorMessage = "Incorrect syntax near '='",
			Details = "Lifted bool? & / | over a comparison renders a comparison as a bitwise operand; measured on SqlServer.2022 (System client), MS client CI-only")]
		[ActiveIssue(6244, Configuration = TestProvName.AllFirebird3Plus, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException", ErrorMessage = "Arguments for BIN_AND must be integral types",
			Details = "Lifted bool? & over a comparison is rendered as BIN_AND over booleans; measured on Firebird.5")]
		[ActiveIssue(6244, Configuration = TestProvName.AllFirebirdLess3, ErrorTypeName = "FirebirdSql.Data.FirebirdClient.FbException", ErrorMessage = "SQL error code = -104",
			Details = "Lifted bool? & / | over a comparison renders invalid SQL; reported on Firebird 2.5 in the issue, not measured locally")]
		[ActiveIssue(6244, Configuration = TestProvName.AllSQLiteBase, ErrorMessage = "{ Id = 1, And = , Or = True } <> { Id = 1, And = , Or =  }",
			Details = "Lifted bool? | over a comparison is rendered as bitwise |, so NULL | true gives NULL instead of true; measured on SQLite.MS and SQLite.Classic")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6244")]
		// SQL Server, Firebird and SQLite: a lifted bool? &/| over a comparison renders a bitwise operator over a predicate; all affected, no control
		public void LiftedBoolAndOrOverNullableComparison([IncludeDataSources(true, TestProvName.AllSqlServer, TestProvName.AllFirebird, TestProvName.AllSQLiteBase)] string context)
		{
			var data = new List<LiftedBoolOperandRow>();

			var id = 1;
			foreach (var (a, b) in new (int?, int?)[] { (1, 1), (1, 2), (null, null), (null, 1) })
				foreach (var flag in new bool?[] { null, false, true })
					data.Add(new LiftedBoolOperandRow { Id = id++, A = a, B = b, Flag = flag });

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(data);

			var query =
				from r in tb
				select new
				{
					r.Id,
					And = Sql.AsSql(r.Flag & (r.A == r.B)),
					Or  = Sql.AsSql(r.Flag | (r.A == r.B)),
				};

			AssertQuery(query);
		}
	}
}
