using System.Collections.Generic;
using System.Linq;

using LinqToDB;
using LinqToDB.Mapping;

using NUnit.Framework;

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
