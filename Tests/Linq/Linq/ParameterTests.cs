extern alias MySqlConnector;

using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;
using System.Text;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.DataProvider;
using LinqToDB.DataProvider.ClickHouse;
using LinqToDB.DataProvider.DuckDB;
using LinqToDB.DataProvider.SQLite;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public partial class ParameterTests : TestBase
	{
		[Test]
		public void InlineParameter([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.InlineParameters = true;

			var id = 1;

			var parent1 = db.Parent.FirstOrDefault(p => p.ParentID == id)!;
			id++;
			var parent2 = db.Parent.FirstOrDefault(p => p.ParentID == id)!;

			Assert.That(parent1.ParentID, Is.Not.EqualTo(parent2.ParentID));
		}

		// A provider may rewrite the name of the DbParameter it is handed (managed Sybase; YDB prefixes it with '$').
		// That name must never be written back onto the SqlParameter of the CACHED statement, which every later
		// execution and every concurrent thread shares - the Transform-mode mutation guard reports such a write as
		// "convert mutated the element it was given". The name the query builder assigned must survive execution.
		[Test]
		public void ExecutionDoesNotRenameCachedParameters([DataSources(false)] string context)
		{
			using var db = GetDataContext(context);

			var id    = 1;
			var query = db.GetTable<Parent>().Where(p => p.ParentID == id);

			query.ToArray();

			var parameters = new List<SqlParameter>();

			QueryHelper.CollectParametersAndValues(query.GetStatement(), parameters, new List<SqlValue>());

			parameters.Select(p => p.Name).ShouldBe(new[] { "id" });
		}

		[Test]
		public void TestQueryCacheWithNullParameters([DataSources] string context)
		{
			using var db = GetDataContext(context);
			int? id = null;
			Assert.That(db.Person.Where(_ => _.ID == id).Count(), Is.Zero);

			id = 1;
			Assert.That(db.Person.Where(_ => _.ID == id).Count(), Is.EqualTo(1));
		}

		[Test]
		public void TestOptimizingParameters([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var id = 1;
			Assert.That(db.Person.Where(_ => _.ID == id || _.ID <= id || _.ID == id).Count(), Is.EqualTo(1));
		}

		[Test]
		public void InlineTest([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			var id = 1;
			var query = from t in db.Person
						where t.ID == id
						select t;

			var queryInlined = query.InlineParameters();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(query.GetStatement().CollectParameters(), Has.Length.EqualTo(1));
				Assert.That(queryInlined.GetStatement().CollectParameters(), Is.Empty);
			}
		}

		[Test]
		public void InlineWithSkipTake([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataContext(context);
			var id = 1;
			var query = from t in db.Person
						where t.ID == id
						select t;

			var queryInlined = query.InlineParameters().Skip(1).Take(2);
			query = query.Skip(1).Take(2);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(query.GetStatement().CollectParameters(), Has.Length.EqualTo(3));
				Assert.That(queryInlined.GetStatement().CollectParameters(), Is.Empty);
			}
		}

		// Sybase answers these differently, and the four tests below say so rather than being skipped. Two things
		// compose: the provider cuts a parameter's value at the first 0x00 - a literal is the only way to send one
		// (https://github.com/DataAction/AdoNetCore.AseClient/issues/51#issuecomment-417981677) - and Sybase then
		// gives an empty string back as a single space. So what returns is whatever preceded the 0x00, or " ".
		[Test]
		public void CharAsSqlParameter1(
			[DataSources(
				ProviderName.SqlCe,
				TestProvName.AllSQLite,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracleDevartOCI,
				TestProvName.AllInformix,
				// looks like somebody use nul-terminated strings (yuck...). works with literals
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var s1 = "0 \x0 ' 0";
			var s2 = db.Select(() => Sql.AsSql(s1));

			Assert.That(s2, Is.EqualTo(context.IsAnyOf(TestProvName.AllSybase) ? "0 " : s1));
		}

		[Test]
		public void CharAsSqlParameter2(
			[DataSources(
				ProviderName.SqlCe,
				TestProvName.AllSQLite,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracleDevartOCI,
				TestProvName.AllInformix,
				// looks like somebody use nul-terminated strings (yuck...). works with literals
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var s1 = "\x0 \x0 ' \x0";
			var s2 = db.Select(() => Sql.AsSql(s1));

			Assert.That(s2, Is.EqualTo(context.IsAnyOf(TestProvName.AllSybase) ? " " : s1));
		}

		[Test]
		public void CharAsSqlParameter3(
			[DataSources(
				ProviderName.SqlCe,
				TestProvName.AllPostgreSQL,
				TestProvName.AllOracleDevartOCI,
				TestProvName.AllInformix,
				// looks like somebody use nul-terminated strings (yuck...). works with literals
				TestProvName.AllDuckDB)]
			string context)
		{
			using var db = GetDataContext(context);
			var s1 = "\x0";
			var s2 = db.Select(() => Sql.AsSql(s1));

			Assert.That(s2, Is.EqualTo(context.IsAnyOf(TestProvName.AllSybase) ? " " : s1));
		}

		[Test]
		public void CharAsSqlParameter4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var s1 = "\x1-\x2-\x3";
			var s2 = db.Select(() => Sql.AsSql(s1));

			Assert.That(s2, Is.EqualTo(s1));
		}

		[Test]
		public void CharAsSqlParameter5(
			[DataSources(
				TestProvName.AllPostgreSQL,
				TestProvName.AllInformix)]
			string context)
		{
			using var db = GetDataContext(context);
			var s1 = '\x0';
			var s2 = db.Select(() => Sql.AsSql(s1));

			Assert.That(s2, Is.EqualTo(context.IsAnyOf(TestProvName.AllSybase) ? ' ' : s1));
		}

		sealed class AllTypes
		{
			[Column("decimalDataType")]
			public decimal DecimalDataType;
			[Column("binaryDataType")]
			public byte[]? BinaryDataType;
			[Column("varbinaryDataType")]
			public byte[]? VarBinaryDataType;
			[Column("varcharDataType", DataType = DataType.VarChar)]
			public string? VarcharDataType;
		}

		// SQL CE, PostgreSQL, Oracle, DB2, Firebird, Informix, ClickHouse and YDB: the AllTypes table or one of its columns does
		// not exist there under the mapped name, so the query fails.
		[Test]
		public void ExposeSqlDecimalParameter([DataSources(false, ProviderName.SqlCe, TestProvName.AllPostgreSQL, TestProvName.AllOracle, TestProvName.AllDB2, TestProvName.AllFirebird, TestProvName.AllInformix, TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			var p   = 123.456m;
			db.GetTable<AllTypes>().Where(t => t.DecimalDataType == p).ToArray();

			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(6, 3)"));
		}

		// SQL CE, PostgreSQL, Oracle, DB2, Firebird, Informix, ClickHouse and YDB: the AllTypes table or one of its columns does
		// not exist there under the mapped name, so the query fails.
		[Test]
		public void ExposeSqlBinaryParameter([DataSources(false, ProviderName.SqlCe, TestProvName.AllDB2, TestProvName.AllPostgreSQL, TestProvName.AllOracle, TestProvName.AllInformix, TestProvName.AllFirebird, TestProvName.AllClickHouse, TestProvName.AllYdb)] string context)
		{
			using var db = GetDataContext(context);
			var p   = new byte[] { 0, 1, 2 };
			db.GetTable<AllTypes>().Where(t => t.BinaryDataType == p).ToArray();

			var sql = GetCurrentBaselines();

			Assert.That(sql, Contains.Substring("(3)").Or.Contains("Blob").Or.Contains("(8000)"));
		}

		[Test]
		public void Test1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var dt = TestData.DateTime;

			if (context.IsAnyOf(TestProvName.AllInformix))
				dt = new DateTime(dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, dt.Second);

			var _ = db.Types.Where(t => t.DateTimeValue == Sql.AsSql(dt)).ToList();
		}

		[Test]
		public void Test2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			int id1 = 1, id2 = 10000;

			var parent1 = db.Parent.OrderBy(p => p.ParentID).FirstOrDefault(p => p.ParentID == id1 || p.ParentID >= id1 || p.ParentID >= id2)!;
			id1++;
			var parent2 = db.Parent.OrderBy(p => p.ParentID).FirstOrDefault(p => p.ParentID == id1 || p.ParentID >= id1 || p.ParentID >= id2)!;

			Assert.That(parent1.ParentID, Is.Not.EqualTo(parent2.ParentID));
		}

		static class AdditionalSql
		{
			[Sql.Expression("(({2} * ({1} - {0}) / {2}) * {0})", ServerSideOnly = true)]
			public static int Operation(int item1, int item2, int item3)
			{
				return (item3 * (item2 - item1) / item3) * item1;
			}
		}

		[Test]
		public void TestPositionedParameters([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var x3  = 3;
			var y10 = 10;
			var z2  = 2;

			var query = from child in db.Child
						select new
						{
							Value1 = Sql.AsSql(AdditionalSql.Operation(child.ChildID,
							AdditionalSql.Operation(z2, y10, AdditionalSql.Operation(z2, y10, x3)),
							AdditionalSql.Operation(z2, y10, x3)))
						};

			var expected = from child in Child
						   select new
						   {
							   Value1 = AdditionalSql.Operation(child.ChildID,
							AdditionalSql.Operation(z2, y10, AdditionalSql.Operation(z2, y10, x3)),
							AdditionalSql.Operation(z2, y10, x3))
						   };

			AreEqual(expected, query);
		}

		[Test]
		public void TestQueryableCall([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			db.Parent.Where(p => GetChildren(db).Select(c => c.ParentID).Contains(p.ParentID)).ToList();
		}

		[Test]
		public void TestQueryableCallWithParameters([DataSources(TestProvName.AllClickHouse)] string context)
		{
			// baselines could be affected by cache
			using var db = GetDataContext(context, o => o.UseDisableQueryCache(true));
			db.Parent.Where(p => GetChildrenFiltered(db, c => c.ChildID != 5).Select(c => c.ParentID).Contains(p.ParentID)).ToList();
		}

		[Test]
		public void TestQueryableCallWithParametersWorkaround([DataSources(TestProvName.AllClickHouse)] string context)
		{
			// baselines could be affected by cache
			using var db = GetDataContext(context, o => o.UseDisableQueryCache(true));
			db.Parent.Where(p => GetChildrenFiltered(db, ChildFilter).Select(c => c.ParentID).Contains(p.ParentID)).ToList();
		}

		[Test]
		public void TestInternationalParamName([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var параметр = 1;
			var result1 = db.Parent.Where(p => p.ParentID == параметр).ToList();

			var 参数 = 1;
			var result2 = db.Parent.Where(p => p.ParentID == 参数).ToList();

			var パラメータ = 1;
			var result3 = db.Parent.Where(p => p.ParentID == パラメータ).ToList();
		}

		[Test]
		public void TestQueryableCallWithParametersWorkaround2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			db.Parent.Where(p => GetChildrenFiltered2(db, ChildFilter).Select(c => c.ParentID).Contains(p.ParentID)).ToList();
		}

		[Test]
		public void TestQueryableCallMustFail([DataSources] string context)
		{
			using var db = GetDataContext(context);
			// we use external parameter p in GetChildrenFiltered parameter expression
			// Sequence 'GetChildrenFiltered(value(Tests.Linq.ParameterTests+<>c__DisplayClass18_0).db, c => (c.ChildID != p.ParentID))' cannot be converted to SQL.
			Assert.That(()
				=> db.Parent.Where(p => GetChildrenFiltered(db, c => c.ChildID != p.ParentID).Select(c => c.ParentID).Contains(p.ParentID)).ToList(),
				Throws.TypeOf<LinqToDBException>());
		}

		private static bool ChildFilter(Model.Child c) => c.ChildID != 5;

		private static IQueryable<Model.Child> GetChildren(Model.ITestDataContext db)
		{
			return db.Child;
		}

		private static IQueryable<Model.Child> GetChildrenFiltered(Model.ITestDataContext db, Func<Model.Child, bool> filter)
		{
			// looks strange, but it's just to make testcase work
			var list = db.Child.Where(filter).Select(r => r.ChildID).ToList();
			return db.Child.Where(c => list.Contains(c.ChildID));
		}

		private static IQueryable<Model.Child> GetChildrenFiltered2(Model.ITestDataContext db, Func<Model.Child, bool> filter)
		{
			var list = db.Child.ToList();
			return db.Child.Where(c => list.Where(filter).Select(r => r.ChildID).Contains(c.ChildID));
		}

		enum UsageKind
		{
			Value1,
			Value2,
		}

		[Table]
		sealed class UsageOwner
		{
			[PrimaryKey] public int Id { get; set; }

			public static readonly UsageOwner[] Data = new[]
			{
				new UsageOwner() { Id = 1 },
				new UsageOwner() { Id = 2 }
			};
		}

		[Table]
		sealed class EnumUsageDetail
		{
			[PrimaryKey] public int Id { get; set; }

			[Column] public UsageKind Usage { get; set; }

			[Column] public int FirstTableId { get; set; }

			public static readonly EnumUsageDetail[] Data = new[]
			{
				new EnumUsageDetail() { Id = 1, Usage = UsageKind.Value1, FirstTableId = 1 },
				new EnumUsageDetail() { Id = 2, Usage = UsageKind.Value1, FirstTableId = 1 },
				new EnumUsageDetail() { Id = 3, Usage = UsageKind.Value2, FirstTableId = 1 },
				new EnumUsageDetail() { Id = 4, Usage = UsageKind.Value1, FirstTableId = 2 },
				new EnumUsageDetail() { Id = 5, Usage = UsageKind.Value2, FirstTableId = 2 },
				new EnumUsageDetail() { Id = 6, Usage = UsageKind.Value2, FirstTableId = 2 },
			};
		}

		sealed class FirstTable
		{
			public int Id;
			public List<EnumUsageDetail>? Values;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/404")]
		public void GroupJoinParameterCachingWithEnumFilter([DataSources(TestProvName.AllSybase)] string context)
		{
			// executed twice to test issue #2174
			Execute();
			Execute();

			void Execute()
			{
				using var db = GetDataContext(context);
				using var t1 = db.CreateLocalTable(UsageOwner.Data);
				using var t2 = db.CreateLocalTable(EnumUsageDetail.Data);
				UsageKind? usage = null;
				var allUsages = !usage.HasValue;
				var res1 = Test()!;
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res1.Id, Is.EqualTo(1));
					Assert.That(res1.Values!, Has.Count.EqualTo(3));
					Assert.That(res1.Values!.Where(v => v.FirstTableId == 1).Count(), Is.EqualTo(3));
				}

				usage = UsageKind.Value1;
				allUsages = false;
				var res2 = Test()!;
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res2.Id, Is.EqualTo(1));
					Assert.That(res2.Values!, Has.Count.EqualTo(2));
					Assert.That(res2.Values!.Where(v => v.Usage == usage).Count(), Is.EqualTo(2));
					Assert.That(res2.Values!.Where(v => v.FirstTableId == 1).Count(), Is.EqualTo(2));
				}

				usage = UsageKind.Value2;
				allUsages = false;
				var res3 = Test()!;
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res2.Id, Is.EqualTo(1));
					Assert.That(res3.Values!, Has.Count.EqualTo(1));
					Assert.That(res3.Values!.Where(v => v.Usage == usage).Count(), Is.EqualTo(1));
					Assert.That(res3.Values!.Where(v => v.FirstTableId == 1).Count(), Is.EqualTo(1));
				}

				FirstTable? Test()
				{
					return t1
					  .GroupJoin(t2.Where(v =>
						allUsages || v.Usage == usage.GetValueOrDefault()), c => c.Id, v => v.FirstTableId,
						 (c, v) => new FirstTable { Id = c.Id, Values = v.ToList() })
					  .ToList().OrderBy(_ => _.Id).FirstOrDefault();
				}
			}
		}

		[Table(IsColumnAttributeRequired = true)]
		public partial class DefaultDateTimeCustomer
		{
			[Column("ID"), PrimaryKey, NotNull] public int Id { get; set; } // integer

			[Column("NAME"), NotNull] public string Name { get; set; } = null!; // varchar(20)

			[ExpressionMethod(nameof(DefaultDateTime), IsColumn = true)]
			public DateTime? ToDelete { get; set; }

			static Expression<Func<DefaultDateTimeCustomer, DateTime>> DefaultDateTime()
			{
				return p => Sql.AsSql(TestData.DateTime);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1189")]
		public void ExpressionMethodColumnWithDefaultDateTime([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var table = db.CreateLocalTable<DefaultDateTimeCustomer>();
			table.Where(k => k.ToDelete <= TestData.NonReadonlyDateTime).ToList();
		}

		// Both sides are known on each run, so the comparison folds by the parameter's value. On SQLite it has to fold before
		// the date comparison is rewritten through strftime, which can no longer be evaluated.
		[Test]
		public void DateTimeConstantComparedWithParameterFoldsPerValue([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var date  = TestData.DateTime0.AddDays(1);
			var query = db.Person
				.Where(p => Sql.AsSql(TestData.DateTime0) <= date);

			AssertQuery(query);
			var whenTrue = query.ToSqlQuery();

			date = TestData.DateTime0.AddDays(-1);

			var whenFalseRows = query.ToList();
			var whenFalse     = query.ToSqlQuery();

			whenFalseRows.ShouldBeEmpty();
			whenTrue     .Parameters.ShouldBeEmpty();
			whenFalse    .Parameters.ShouldBeEmpty();
		}

		// SQLite only, direct and remote: the three tests below pin the shared evaluator behind both folds, which no provider
		// overrides for an ordering comparison; before the fix they were red alike on every provider.
		[Test]
		public void NegatedConstantComparedWithNullDateParameter([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			DateTime? date = null;

			var query = db.Person
				.Where(p => !(Sql.AsSql((DateTime?)TestData.DateTime0) <= date));

			AssertQuery(query);

			date = TestData.DateTime0.AddDays(1);

			AssertQuery(query);

			date = null;

			AssertQuery(query);
		}

		[Test]
		public void NegatedConstantComparedWithNullIntParameter([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			int? value = null;

			var query = db.Person
				.Where(p => !(Sql.AsSql((int?)1) > value));

			AssertQuery(query);
		}

		[Test]
		public void NegatedConstantComparedWithNullParameterUnderLikeSql([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(CompareNulls.LikeSql));

			int? value = null;

			var query = db.Person
				.Where(p => !(Sql.AsSql((int?)1) > value));

			query
				.ToList()
				.ShouldBeEmpty();

			value = 0;

			query
				.ToList()
				.ShouldBeEmpty();

			value = 2;

			query
				.ToList()
				.Count
				.ShouldBe(db.Person.Count());
		}

		[ActiveIssue(6256, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2, 3, 4]{1}but was")]
		[Test]
		public void NegatedComparisonWithNullParameterInsideNotUnderLikeSql([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(CompareNulls.LikeSql));

			int? value = null;

			var expected = db.Person
				.Select(p => p.ID)
				.Where(id => id != 1)
				.OrderBy(id => id)
				.ToArray();

			// the un-simplified negation is the shape under test
#pragma warning disable MA0213 // Simplify negated boolean expression
			db.Person
				.Where(p => !(!(Sql.AsSql((int?)1) > value) && p.ID == 1))
#pragma warning restore MA0213
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe(expected);
		}

		[ActiveIssue(6256, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[2, 3, 4]{1}but was")]
		[Test]
		public void ComparisonWithNullParameterInsideNotUnderLikeSql([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(CompareNulls.LikeSql));

			int? value = null;

			var expected = db.Person
				.Select(p => p.ID)
				.Where(id => id != 1)
				.OrderBy(id => id)
				.ToArray();

			db.Person
				.Where(p => !(Sql.AsSql((int?)1) > value && p.ID == 1))
				.Select(p => p.ID)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe(expected);
		}

		[Table]
		sealed class TestEqualsTable1
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(TestEqualsTable2.FK), CanBeNull = true)]
			public IQueryable<TestEqualsTable2> Relation { get; } = null!;
		}

		[Table]
		sealed class TestEqualsTable2
		{
			[PrimaryKey]
			public int Id { get; set; }

			[Column]
			public int? FK { get; set; }
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void TestParameterInEquals([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var table1 = db.CreateLocalTable<TestEqualsTable1>();
			using var table2 = db.CreateLocalTable<TestEqualsTable2>();
			int? param = null;
			table1
			.Where(_ => _.Relation
				.Select(__ => __.Id)
				.Any(__ => __.Equals(param)))
			.ToList();
		}

		IQueryable<Person> GetPersons(ITestDataContext db, int personId)
		{
			return db.Person.Where(p => p.ID == personId);
		}

		IQueryable<Person> GetPersons2(ITestDataContext db, int? personId)
		{
			return db.Person.Where(p => p.ID == personId!.Value);
		}

		[Test, QueryCacheTest]
		public void TestParametersByEquality([DataSources(TestProvName.AllSQLite)] string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);

			// Tho identical for translator query, but they are different by parameteter values
			{
				int personId = 1;

				var ctn = new { personId = 1 };

				var query =
					from p in GetPersons(db, personId)
					from p2 in GetPersons2(db, personId).Where(p2 => p2.ID == p.ID)
					where p.ID == ctn.personId
					select new { p, p2 };

				var cacheMiss = query.GetCacheMissCount();

				query.ToList().Count.ShouldBe(1);

				if (iteration > 1)
					query.GetCacheMissCount().ShouldBe(cacheMiss);

				var parameters = new List<SqlParameter>();
				query.GetSelectQuery().CollectParameters(parameters);
				parameters.Distinct().Count().ShouldBe(2);
			}

			{
				int personId = 1;

				var ctn = new { personId = 2 };

				var query =
					from p in GetPersons(db, personId)
					from p2 in GetPersons2(db, personId).Where(p2 => p2.ID == p.ID)
					where p.ID == ctn.personId
					select new { p, p2 };

				var cacheMiss = query.GetCacheMissCount();

				query.ToList().Count.ShouldBe(0);

				if (iteration > 1)
					query.GetCacheMissCount().ShouldBe(cacheMiss);

				var parameters = new List<SqlParameter>();
				query.GetSelectQuery().CollectParameters(parameters);
				parameters.Distinct().Count().ShouldBe(2);
			}
		}

		[Table]
		public class ParameterDeduplication
		{
			[PrimaryKey                          ] public int     Id      { get; set; }
			[Column                              ] public int     Int1    { get; set; }
			[Column                              ] public int     Int2    { get; set; }
			[Column                              ] public int?    IntN1   { get; set; }
			[Column                              ] public int?    IntN2   { get; set; }
			[Column(DataType = DataType.VarChar) ] public string? String1 { get; set; }
			[Column(DataType = DataType.NVarChar)] public string? String2 { get; set; }
			[Column(DataType = DataType.NVarChar)] public string? String3 { get; set; }

			public static readonly ParameterDeduplication[] UpdateData = new[]
			{
				new ParameterDeduplication() { Id = 1 },
				new ParameterDeduplication() { Id = 2 },
			};
		}

		[Test, QueryCacheTest]
		public void ParameterDeduplication_Insert([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = (DataConnection)GetDataContext(context);
			using var table = db.CreateLocalTable<ParameterDeduplication>();
			var id    = 1;
			var int1  = 2;
			var int2  = 2;
			var intN1 = 2;
			var intN2 = 2;
			var str1  = "str";
			var str2  = "str";
			var str3  = "str";

			table.Insert(() => new ParameterDeduplication()
			{
				Id = id,
				Int1 = int1,
				Int2 = int2,
				IntN1 = intN1,
				IntN2 = intN2,
				String1 = str1,
				String2 = str2,
				String3 = str3,
			});

			var cacheMiss = table.GetCacheMissCount();
			var sql       = db.LastQuery!;

			sql.ShouldContain("@id");
			sql.ShouldContain("@int1");
			sql.ShouldContain("@int2");
			sql.ShouldContain("@intN1");
			sql.ShouldContain("@intN2");
			sql.ShouldContain("@str1");
			sql.ShouldContain("@str2");
			sql.ShouldContain("@str3");

			id = 2;
			int1 = 3;
			int2 = 4;
			intN1 = 5;
			intN2 = 6;
			str1 = "str1";
			str2 = "str2";
			str3 = "str3";

			table.Insert(() => new ParameterDeduplication()
			{
				Id = id,
				Int1 = int1,
				Int2 = int2,
				IntN1 = intN1,
				IntN2 = intN2,
				String1 = str1,
				String2 = str2,
				String3 = str3,
			});

			table.GetCacheMissCount().ShouldBe(cacheMiss);
			sql = db.LastQuery!;

			sql.ShouldContain("@id");
			sql.ShouldContain("@int1");
			sql.ShouldContain("@int2");
			sql.ShouldContain("@intN1");
			sql.ShouldContain("@intN2");
			sql.ShouldContain("@str1");
			sql.ShouldContain("@str2");
			sql.ShouldContain("@str3");

			var res = table.OrderBy(_ => _.Id).ToArray();

			res.Length.ShouldBe(2);

			res[0].Id.ShouldBe(1);
			res[0].Int1.ShouldBe(2);
			res[0].Int2.ShouldBe(2);
			res[0].IntN1.ShouldBe(2);
			res[0].IntN2.ShouldBe(2);
			res[0].String1.ShouldBe("str");
			res[0].String2.ShouldBe("str");
			res[0].String3.ShouldBe("str");

			res[1].Id.ShouldBe(2);
			res[1].Int1.ShouldBe(3);
			res[1].Int2.ShouldBe(4);
			res[1].IntN1.ShouldBe(5);
			res[1].IntN2.ShouldBe(6);
			res[1].String1.ShouldBe("str1");
			res[1].String2.ShouldBe("str2");
			res[1].String3.ShouldBe("str3");
		}

		[Test, QueryCacheTest]
		public void ParameterDeduplication_InsertObject([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = (DataConnection)GetDataContext(context);
			using var table = db.CreateLocalTable<ParameterDeduplication>();
			db.Insert(new ParameterDeduplication()
			{
				Id = 1,
				Int1 = 2,
				Int2 = 2,
				IntN1 = 2,
				IntN2 = 2,
				String1 = "str",
				String2 = "str",
				String3 = "str",
			});

			var cacheMiss = table.GetCacheMissCount();
			var sql       = db.LastQuery!;

			sql.ShouldContain("@Id");
			sql.ShouldContain("@Int1");
			sql.ShouldContain("@Int2");
			sql.ShouldContain("@IntN1");
			sql.ShouldContain("@IntN2");
			sql.ShouldContain("@String1");
			sql.ShouldContain("@String2");
			sql.ShouldContain("@String3");

			db.Insert(new ParameterDeduplication()
			{
				Id = 2,
				Int1 = 3,
				Int2 = 4,
				IntN1 = 5,
				IntN2 = 6,
				String1 = "str1",
				String2 = "str2",
				String3 = "str3",
			});

			table.GetCacheMissCount().ShouldBe(cacheMiss);
			sql = db.LastQuery!;

			sql.ShouldContain("@Id");
			sql.ShouldContain("@Int1");
			sql.ShouldContain("@Int2");
			sql.ShouldContain("@IntN1");
			sql.ShouldContain("@IntN2");
			sql.ShouldContain("@String1");
			sql.ShouldContain("@String2");
			sql.ShouldContain("@String3");

			var res = table.OrderBy(_ => _.Id).ToArray();

			res.Length.ShouldBe(2);

			res[0].Id.ShouldBe(1);
			res[0].Int1.ShouldBe(2);
			res[0].Int2.ShouldBe(2);
			res[0].IntN1.ShouldBe(2);
			res[0].IntN2.ShouldBe(2);
			res[0].String1.ShouldBe("str");
			res[0].String2.ShouldBe("str");
			res[0].String3.ShouldBe("str");

			res[1].Id.ShouldBe(2);
			res[1].Int1.ShouldBe(3);
			res[1].Int2.ShouldBe(4);
			res[1].IntN1.ShouldBe(5);
			res[1].IntN2.ShouldBe(6);
			res[1].String1.ShouldBe("str1");
			res[1].String2.ShouldBe("str2");
			res[1].String3.ShouldBe("str3");
		}

		[Test, QueryCacheTest]
		public void ParameterDeduplication_ValueValue([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = (DataConnection)GetDataContext(context);
			using var table = db.CreateLocalTable<ParameterDeduplication>();
			table
				.Value(_ => _.Id, 1)
				.Value(_ => _.Int1, 2)
				.Value(_ => _.Int2, 2)
				.Value(_ => _.IntN1, 2)
				.Value(_ => _.IntN2, 2)
				.Value(_ => _.String1, "str")
				.Value(_ => _.String2, "str")
				.Value(_ => _.String3, "str")
				.Insert();

			var cacheMiss = table.GetCacheMissCount();
			var sql       = db.LastQuery!;

			sql.ShouldContain("@Id");
			sql.ShouldContain("@Int1");
			sql.ShouldContain("@Int2");
			sql.ShouldContain("@IntN1");
			sql.ShouldContain("@IntN2");
			sql.ShouldContain("@String1");
			sql.ShouldContain("@String2");
			sql.ShouldContain("@String3");

			table
				.Value(_ => _.Id, 2)
				.Value(_ => _.Int1, 3)
				.Value(_ => _.Int2, 4)
				.Value(_ => _.IntN1, 5)
				.Value(_ => _.IntN2, 6)
				.Value(_ => _.String1, "str1")
				.Value(_ => _.String2, "str2")
				.Value(_ => _.String3, "str3")
				.Insert();

			table.GetCacheMissCount().ShouldBe(cacheMiss);
			sql = db.LastQuery!;

			sql.ShouldContain("@Id");
			sql.ShouldContain("@Int1");
			sql.ShouldContain("@Int2");
			sql.ShouldContain("@IntN1");
			sql.ShouldContain("@IntN2");
			sql.ShouldContain("@String1");
			sql.ShouldContain("@String2");
			sql.ShouldContain("@String3");

			var res = table.OrderBy(_ => _.Id).ToArray();

			res.Length.ShouldBe(2);

			res[0].Id.ShouldBe(1);
			res[0].Int1.ShouldBe(2);
			res[0].Int2.ShouldBe(2);
			res[0].IntN1.ShouldBe(2);
			res[0].IntN2.ShouldBe(2);
			res[0].String1.ShouldBe("str");
			res[0].String2.ShouldBe("str");
			res[0].String3.ShouldBe("str");

			res[1].Id.ShouldBe(2);
			res[1].Int1.ShouldBe(3);
			res[1].Int2.ShouldBe(4);
			res[1].IntN1.ShouldBe(5);
			res[1].IntN2.ShouldBe(6);
			res[1].String1.ShouldBe("str1");
			res[1].String2.ShouldBe("str2");
			res[1].String3.ShouldBe("str3");
		}

		[Test, QueryCacheTest]
		public void ParameterDeduplication_ValueExpr([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = (DataConnection)GetDataContext(context);
			using var table = db.CreateLocalTable<ParameterDeduplication>();
			var id    = 1;
			var int1  = 2;
			var int2  = 2;
			var intN1 = 2;
			var intN2 = 2;
			var str1  = "str";
			var str2  = "str";
			var str3  = "str";

			table
				.Value(_ => _.Id, () => id)
				.Value(_ => _.Int1, () => int1)
				.Value(_ => _.Int2, () => int2)
				.Value(_ => _.IntN1, () => intN1)
				.Value(_ => _.IntN2, () => intN2)
				.Value(_ => _.String1, () => str1)
				.Value(_ => _.String2, () => str2)
				.Value(_ => _.String3, () => str3)
				.Insert();

			var cacheMiss = table.GetCacheMissCount();
			var sql       = db.LastQuery!;

			sql.ShouldContain("@id");
			sql.ShouldContain("@int1");
			sql.ShouldContain("@int2");
			sql.ShouldContain("@intN1");
			sql.ShouldContain("@intN2");
			sql.ShouldContain("@str1");
			sql.ShouldContain("@str2");
			sql.ShouldContain("@str3");

			id = 2;
			int1 = 3;
			int2 = 4;
			intN1 = 5;
			intN2 = 6;
			str1 = "str1";
			str2 = "str2";
			str3 = "str3";

			table
				.Value(_ => _.Id, () => id)
				.Value(_ => _.Int1, () => int1)
				.Value(_ => _.Int2, () => int2)
				.Value(_ => _.IntN1, () => intN1)
				.Value(_ => _.IntN2, () => intN2)
				.Value(_ => _.String1, () => str1)
				.Value(_ => _.String2, () => str2)
				.Value(_ => _.String3, () => str3)
				.Insert();

			table.GetCacheMissCount().ShouldBe(cacheMiss);

			sql = db.LastQuery!;

			sql.ShouldContain("@id");
			sql.ShouldContain("@int1");
			sql.ShouldContain("@int2");
			sql.ShouldContain("@intN1");
			sql.ShouldContain("@intN2");
			sql.ShouldContain("@str1");
			sql.ShouldContain("@str2");
			sql.ShouldContain("@str3");

			var res = table.OrderBy(_ => _.Id).ToArray();

			res.Length.ShouldBe(2);

			res[0].Id.ShouldBe(1);
			res[0].Int1.ShouldBe(2);
			res[0].Int2.ShouldBe(2);
			res[0].IntN1.ShouldBe(2);
			res[0].IntN2.ShouldBe(2);
			res[0].String1.ShouldBe("str");
			res[0].String2.ShouldBe("str");
			res[0].String3.ShouldBe("str");

			res[1].Id.ShouldBe(2);
			res[1].Int1.ShouldBe(3);
			res[1].Int2.ShouldBe(4);
			res[1].IntN1.ShouldBe(5);
			res[1].IntN2.ShouldBe(6);
			res[1].String1.ShouldBe("str1");
			res[1].String2.ShouldBe("str2");
			res[1].String3.ShouldBe("str3");
		}

		[Test, QueryCacheTest]
		public void ParameterDeduplication_Update([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = (DataConnection)GetDataContext(context);
			using var table = db.CreateLocalTable(ParameterDeduplication.UpdateData);
			var id    = 1;
			var int1  = 2;
			var int2  = 2;
			var intN1 = 2;
			var intN2 = 2;
			var str1  = "str";
			var str2  = "str";
			var str3  = "str";

			table.Where(_ => _.Id == id)
				.Update(_ => new ParameterDeduplication()
				{
					Int1 = int1,
					Int2 = int2,
					IntN1 = intN1,
					IntN2 = intN2,
					String1 = str1,
					String2 = str2,
					String3 = str3,
				});

			var cacheMiss = table.GetCacheMissCount();
			var sql       = db.LastQuery!;

			sql.ShouldContain("@id");
			sql.ShouldContain("@int1");
			sql.ShouldContain("@int2");
			sql.ShouldContain("@intN1");
			sql.ShouldContain("@intN2");
			sql.ShouldContain("@str1");
			sql.ShouldContain("@str2");
			sql.ShouldContain("@str3");

			id = 2;
			int1 = 3;
			int2 = 4;
			intN1 = 5;
			intN2 = 6;
			str1 = "str1";
			str2 = "str2";
			str3 = "str3";

			table.Where(_ => _.Id == id)
				.Update(_ => new ParameterDeduplication()
				{
					Int1 = int1,
					Int2 = int2,
					IntN1 = intN1,
					IntN2 = intN2,
					String1 = str1,
					String2 = str2,
					String3 = str3,
				});

			table.GetCacheMissCount().ShouldBe(cacheMiss);
			sql = db.LastQuery!;

			sql.ShouldContain("@id");
			sql.ShouldContain("@int1");
			sql.ShouldContain("@int2");
			sql.ShouldContain("@intN1");
			sql.ShouldContain("@intN2");
			sql.ShouldContain("@str1");
			sql.ShouldContain("@str2");
			sql.ShouldContain("@str3");

			var res = table.OrderBy(_ => _.Id).ToArray();

			res.Length.ShouldBe(2);

			res[0].Id.ShouldBe(1);
			res[0].Int1.ShouldBe(2);
			res[0].Int2.ShouldBe(2);
			res[0].IntN1.ShouldBe(2);
			res[0].IntN2.ShouldBe(2);
			res[0].String1.ShouldBe("str");
			res[0].String2.ShouldBe("str");
			res[0].String3.ShouldBe("str");

			res[1].Id.ShouldBe(2);
			res[1].Int1.ShouldBe(3);
			res[1].Int2.ShouldBe(4);
			res[1].IntN1.ShouldBe(5);
			res[1].IntN2.ShouldBe(6);
			res[1].String1.ShouldBe("str1");
			res[1].String2.ShouldBe("str2");
			res[1].String3.ShouldBe("str3");
		}

		[Test, QueryCacheTest]
		public void ParameterDeduplication_UpdateObject([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = (DataConnection)GetDataContext(context);
			using var table = db.CreateLocalTable(ParameterDeduplication.UpdateData);
			db.Update(new ParameterDeduplication()
			{
				Id = 1,
				Int1 = 2,
				Int2 = 2,
				IntN1 = 2,
				IntN2 = 2,
				String1 = "str",
				String2 = "str",
				String3 = "str",
			});

			var cacheMiss = table.GetCacheMissCount();
			var sql       = db.LastQuery!;

			sql.ShouldContain("@Id");
			sql.ShouldContain("@Int1");
			sql.ShouldContain("@Int2");
			sql.ShouldContain("@IntN1");
			sql.ShouldContain("@IntN2");
			sql.ShouldContain("@String1");
			sql.ShouldContain("@String2");
			sql.ShouldContain("@String3");

			db.Update(new ParameterDeduplication()
			{
				Id = 2,
				Int1 = 3,
				Int2 = 4,
				IntN1 = 5,
				IntN2 = 6,
				String1 = "str1",
				String2 = "str2",
				String3 = "str3",
			});

			table.GetCacheMissCount().ShouldBe(cacheMiss);
			sql = db.LastQuery!;

			sql.ShouldContain("@Id");
			sql.ShouldContain("@Int1");
			sql.ShouldContain("@Int2");
			sql.ShouldContain("@IntN1");
			sql.ShouldContain("@IntN2");
			sql.ShouldContain("@String1");
			sql.ShouldContain("@String2");
			sql.ShouldContain("@String3");

			var res = table.OrderBy(_ => _.Id).ToArray();

			res.Length.ShouldBe(2);

			res[0].Id.ShouldBe(1);
			res[0].Int1.ShouldBe(2);
			res[0].Int2.ShouldBe(2);
			res[0].IntN1.ShouldBe(2);
			res[0].IntN2.ShouldBe(2);
			res[0].String1.ShouldBe("str");
			res[0].String2.ShouldBe("str");
			res[0].String3.ShouldBe("str");

			res[1].Id.ShouldBe(2);
			res[1].Int1.ShouldBe(3);
			res[1].Int2.ShouldBe(4);
			res[1].IntN1.ShouldBe(5);
			res[1].IntN2.ShouldBe(6);
			res[1].String1.ShouldBe("str1");
			res[1].String2.ShouldBe("str2");
			res[1].String3.ShouldBe("str3");
		}

		[Test, QueryCacheTest]
		public void ParameterDeduplication_SetValue([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = (DataConnection)GetDataContext(context);
			using var table = db.CreateLocalTable(ParameterDeduplication.UpdateData);
			var id = 1;
			table.Where(_ => _.Id == id)
				.Set(_ => _.Int1, 2)
				.Set(_ => _.Int2, 2)
				.Set(_ => _.IntN1, 2)
				.Set(_ => _.IntN2, 2)
				.Set(_ => _.String1, "str")
				.Set(_ => _.String2, "str")
				.Set(_ => _.String3, "str")
				.Update();

			var cacheMiss = table.GetCacheMissCount();
			var sql       = db.LastQuery!;

			sql.ShouldContain("@id");
			sql.ShouldContain("@Int1");
			sql.ShouldContain("@Int2");
			sql.ShouldContain("@IntN1");
			sql.ShouldContain("@IntN2");
			sql.ShouldContain("@String1");
			sql.ShouldContain("@String2");
			sql.ShouldContain("@String3");

			id = 2;
			table.Where(_ => _.Id == id)
				.Set(_ => _.Int1, 3)
				.Set(_ => _.Int2, 4)
				.Set(_ => _.IntN1, 5)
				.Set(_ => _.IntN2, 6)
				.Set(_ => _.String1, "str1")
				.Set(_ => _.String2, "str2")
				.Set(_ => _.String3, "str3")
				.Update();

			table.GetCacheMissCount().ShouldBe(cacheMiss);
			sql = db.LastQuery!;

			sql.ShouldContain("@id");
			sql.ShouldContain("@Int1");
			sql.ShouldContain("@Int2");
			sql.ShouldContain("@IntN1");
			sql.ShouldContain("@IntN2");
			sql.ShouldContain("@String1");
			sql.ShouldContain("@String2");
			sql.ShouldContain("@String3");

			var res = table.OrderBy(_ => _.Id).ToArray();

			res.Length.ShouldBe(2);

			res[0].Id.ShouldBe(1);
			res[0].Int1.ShouldBe(2);
			res[0].Int2.ShouldBe(2);
			res[0].IntN1.ShouldBe(2);
			res[0].IntN2.ShouldBe(2);
			res[0].String1.ShouldBe("str");
			res[0].String2.ShouldBe("str");
			res[0].String3.ShouldBe("str");

			res[1].Id.ShouldBe(2);
			res[1].Int1.ShouldBe(3);
			res[1].Int2.ShouldBe(4);
			res[1].IntN1.ShouldBe(5);
			res[1].IntN2.ShouldBe(6);
			res[1].String1.ShouldBe("str1");
			res[1].String2.ShouldBe("str2");
			res[1].String3.ShouldBe("str3");
		}

		[Test, QueryCacheTest]
		public void ParameterDeduplication_SetExpr([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = (DataConnection)GetDataContext(context);
			using var table = db.CreateLocalTable(ParameterDeduplication.UpdateData);
			var id    = 1;
			var int1  = 2;
			var int2  = 2;
			var intN1 = 2;
			var intN2 = 2;
			var str1  = "str";
			var str2  = "str";
			var str3  = "str";

			table.Where(_ => _.Id == id)
				.Set(_ => _.Int1, () => int1)
				.Set(_ => _.Int2, () => int2)
				.Set(_ => _.IntN1, () => intN1)
				.Set(_ => _.IntN2, () => intN2)
				.Set(_ => _.String1, () => str1)
				.Set(_ => _.String2, () => str2)
				.Set(_ => _.String3, () => str3)
				.Update();

			var cacheMiss = table.GetCacheMissCount();
			var sql       = db.LastQuery!;

			sql.ShouldContain("@id");
			sql.ShouldContain("@int1");
			sql.ShouldContain("@int2");
			sql.ShouldContain("@intN1");
			sql.ShouldContain("@intN2");
			sql.ShouldContain("@str1");
			sql.ShouldContain("@str2");
			sql.ShouldContain("@str3");

			id = 2;
			int1 = 3;
			int2 = 4;
			intN1 = 5;
			intN2 = 6;
			str1 = "str1";
			str2 = "str2";
			str3 = "str3";

			table.Where(_ => _.Id == id)
				.Set(_ => _.Int1, () => int1)
				.Set(_ => _.Int2, () => int2)
				.Set(_ => _.IntN1, () => intN1)
				.Set(_ => _.IntN2, () => intN2)
				.Set(_ => _.String1, () => str1)
				.Set(_ => _.String2, () => str2)
				.Set(_ => _.String3, () => str3)
				.Update();

			table.GetCacheMissCount().ShouldBe(cacheMiss);

			sql = db.LastQuery!;

			sql.ShouldContain("@id");
			sql.ShouldContain("@int1");
			sql.ShouldContain("@int2");
			sql.ShouldContain("@intN1");
			sql.ShouldContain("@intN2");
			sql.ShouldContain("@str1");
			sql.ShouldContain("@str2");
			sql.ShouldContain("@str3");

			var res = table.OrderBy(_ => _.Id).ToArray();

			res.Length.ShouldBe(2);

			res[0].Id.ShouldBe(1);
			res[0].Int1.ShouldBe(2);
			res[0].Int2.ShouldBe(2);
			res[0].IntN1.ShouldBe(2);
			res[0].IntN2.ShouldBe(2);
			res[0].String1.ShouldBe("str");
			res[0].String2.ShouldBe("str");
			res[0].String3.ShouldBe("str");

			res[1].Id.ShouldBe(2);
			res[1].Int1.ShouldBe(3);
			res[1].Int2.ShouldBe(4);
			res[1].IntN1.ShouldBe(5);
			res[1].IntN2.ShouldBe(6);
			res[1].String1.ShouldBe("str1");
			res[1].String2.ShouldBe("str2");
			res[1].String3.ShouldBe("str3");
		}

		private int _cnt;
		private int _cnt1;
		private int _cnt2;
		private int _cnt3;
		private int _param;

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3450"), QueryCacheTest]
		public void TestIQueryableParameterEvaluation([DataSources(TestProvName.AllClickHouse)] string context)
		{
			// cached queries affect cnt values due to extra comparisons in cache
			LinqToDB.Internal.Linq.Query.ClearCaches();

			using (var db = GetDataContext(context))
			{
				_cnt1       = 0;
				_cnt2       = 0;
				_cnt3       = 0;
				_param      = 1;
				var persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(persons[0].ID, Is.EqualTo(1));
					Assert.That(_cnt1, Is.EqualTo(1));
					Assert.That(_cnt2, Is.EqualTo(1));
					Assert.That(_cnt3, Is.EqualTo(1));
				}

				_cnt1   = 0;
				_cnt2   = 0;
				_cnt3   = 0;
				_param  = 2;
				persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(3));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(persons.Count(_ => _.ID == 1), Is.EqualTo(1));
					Assert.That(persons.Count(_ => _.ID == 2), Is.EqualTo(1));
					Assert.That(persons.Count(_ => _.ID == 4), Is.EqualTo(1));
					Assert.That(_cnt1, Is.EqualTo(1));
					Assert.That(_cnt2, Is.EqualTo(1));
					Assert.That(_cnt3, Is.EqualTo(1));
				}

				_cnt1   = 0;
				_cnt2   = 0;
				_cnt3   = 0;
				_param  = 3;
				persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(2));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(persons.Count(_ => _.ID == 2), Is.EqualTo(1));
					Assert.That(persons.Count(_ => _.ID == 3), Is.EqualTo(1));
					Assert.That(_cnt1, Is.EqualTo(1));
					Assert.That(_cnt2, Is.EqualTo(1));
					Assert.That(_cnt3, Is.EqualTo(1));
				}

				_cnt1   = 0;
				_cnt2   = 0;
				_cnt3   = 0;
				_param  = 1;
				persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(persons[0].ID, Is.EqualTo(1));
					Assert.That(_cnt1, Is.EqualTo(1));
					Assert.That(_cnt2, Is.EqualTo(1));
					Assert.That(_cnt3, Is.EqualTo(1));
				}

				_cnt1   = 0;
				_cnt2   = 0;
				_cnt3   = 0;
				_param  = 3;
				persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(2));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(persons.Count(_ => _.ID == 2), Is.EqualTo(1));
					Assert.That(persons.Count(_ => _.ID == 3), Is.EqualTo(1));
					Assert.That(_cnt1, Is.EqualTo(1));
					Assert.That(_cnt2, Is.EqualTo(1));
					Assert.That(_cnt3, Is.EqualTo(1));
				}

				_cnt1   = 0;
				_cnt2   = 0;
				_cnt3   = 0;
				_param  = 2;
				persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(3));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(persons.Count(_ => _.ID == 1), Is.EqualTo(1));
					Assert.That(persons.Count(_ => _.ID == 2), Is.EqualTo(1));
					Assert.That(persons.Count(_ => _.ID == 4), Is.EqualTo(1));
					Assert.That(_cnt1, Is.EqualTo(1));
					Assert.That(_cnt2, Is.EqualTo(1));
					Assert.That(_cnt3, Is.EqualTo(1));
				}
			}

			List<Person> Query(ITestDataContext db)
			{
				return db.Person
					.Where(_ => 
					 GetQuery1(db).Select(p => p.ID).Contains(_.ID) &&
					(GetQuery2(db).Select(p => p.ID).Contains(_.ID) ||
					 GetQuery3(db).Select(p => p.ID).Contains(_.ID)))
					.ToList();
			}
		}

		private IQueryable<Person> GetQuery1(ITestDataContext db)
		{
			_cnt1++;
			var paramCopy = _param;
			if (paramCopy == 1)
				return db.Person.Where(p => p.ID == paramCopy);

			return db.Person.Where(p => paramCopy + 1 != p.ID);
		}

		private IQueryable<Person> GetQuery2(ITestDataContext db)
		{
			_cnt2++;
			var paramCopy = _param;
			if (paramCopy == 2)
				return db.Person.Where(p => paramCopy == p.ID);

			return db.Person.Where(p => p.ID == paramCopy - 1);
		}

		private IQueryable<Person> GetQuery3(ITestDataContext db)
		{
			_cnt3++;
			var paramCopy = _param;
			if (paramCopy == 3)
				return db.Person.Where(p => p.ID == paramCopy);

			return db.Person.Where(p => paramCopy + 1 != p.ID);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3450"), QueryCacheTest]
		public void TestIQueryableParameterEvaluationCaching([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			{
				_cnt1       = 0;
				_param      = 1;
				var persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(1));
				Assert.That(persons[0].ID, Is.EqualTo(1));
				//Assert.AreEqual(1, _cnt1);

				_cnt1   = 0;
				_param  = 2;
				persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(1));
				Assert.That(persons[0].ID, Is.EqualTo(2));
				//Assert.AreEqual(1, _cnt1);

				_cnt1   = 0;
				_param  = 3;
				persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(1));
				Assert.That(persons[0].ID, Is.EqualTo(3));
				//Assert.AreEqual(1, _cnt1);

				_cnt1   = 0;
				_param  = 4;
				persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(1));
				Assert.That(persons[0].ID, Is.EqualTo(4));
				//Assert.AreEqual(1, _cnt1);

				_cnt1   = 0;
				_param  = 1;
				persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(1));
				Assert.That(persons[0].ID, Is.EqualTo(1));
				//Assert.AreEqual(1, _cnt1);
			}

			List<Person> Query(ITestDataContext db)
			{
				return db.Person
					.Where(_ => GetQuery4(db).Select(p => p.ID).Contains(_.ID))
					.ToList();
			}
		}

		private IQueryable<Person> GetQuery4(ITestDataContext db)
		{
			_cnt1++;
			var paramCopy = _param;
			return db.Person.Where(p => p.ID == paramCopy);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3450")]
		// Async by necessity, not preference. The remote (LinqService) contexts route every sync call
		// through SafeAwaiter.Run - Task.Run(...).GetAwaiter().GetResult() - so a blocking runner holds
		// two thread-pool threads per worker, 60 for the 30 below, while the in-process Kestrel/gRPC
		// host serving those same calls needs pool threads of its own. Nothing raises the pool floor,
		// so it starts at processor count and grows ~1 thread/sec: on CI this test sat for 11 minutes
		// on SqlServer.2017.MS.LinqService (build 22779) and was killed by --hangdump-timeout 5m on
		// SqlServer.Contained.LinqService (22810), starving unrelated tests meanwhile. Awaiting frees
		// the thread for the duration of the round-trip, so the burst no longer exhausts the pool.
		[NoBaselines("multi-threading")]
		public async Task TestIQueryableParameterEvaluationMultiThreaded([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			// per-invocation state: a shared instance field is clobbered when parallel execution runs
			// this test concurrently for several SqlServer contexts (thread index collides across them).
			var paramValues = new int[30];
			var tasks       = new Task[30];

			for (var i = 0; i < tasks.Length; i++)
			{
				var thread = i;
				tasks[i] = TestRunnerAsync(context, paramValues, thread);
			}

			await Task.WhenAll(tasks);
		}

		private async Task TestRunnerAsync(string context, int[] paramValues, int thread)
		{
			// don't use Assert.Multiple in multi-threading tests
#pragma warning disable NUnit2045 // Use Assert.Multiple
			using var db = GetDataContext(context);
			paramValues[thread] = 1;
			var persons = await QueryAsync(db, thread);

			Assert.That(persons, Has.Count.EqualTo(1));
			Assert.That(persons[0].ID, Is.EqualTo(1));

			paramValues[thread] = 2;
			persons = await QueryAsync(db, thread);

			Assert.That(persons, Has.Count.EqualTo(3));
			Assert.That(persons.Count(_ => _.ID == 1), Is.EqualTo(1));
			Assert.That(persons.Count(_ => _.ID == 2), Is.EqualTo(1));
			Assert.That(persons.Count(_ => _.ID == 4), Is.EqualTo(1));

			paramValues[thread] = 3;
			persons = await QueryAsync(db, thread);

			Assert.That(persons, Has.Count.EqualTo(2));
			Assert.That(persons.Count(_ => _.ID == 2), Is.EqualTo(1));
			Assert.That(persons.Count(_ => _.ID == 3), Is.EqualTo(1));

			paramValues[thread] = 1;
			persons = await QueryAsync(db, thread);

			Assert.That(persons, Has.Count.EqualTo(1));
			Assert.That(persons[0].ID, Is.EqualTo(1));

			paramValues[thread] = 3;
			persons = await QueryAsync(db, thread);

			Assert.That(persons, Has.Count.EqualTo(2));
			Assert.That(persons.Count(_ => _.ID == 2), Is.EqualTo(1));
			Assert.That(persons.Count(_ => _.ID == 3), Is.EqualTo(1));

			paramValues[thread] = 2;
			persons = await QueryAsync(db, thread);

			Assert.That(persons, Has.Count.EqualTo(3));
			Assert.That(persons.Count(_ => _.ID == 1), Is.EqualTo(1));
			Assert.That(persons.Count(_ => _.ID == 2), Is.EqualTo(1));
			Assert.That(persons.Count(_ => _.ID == 4), Is.EqualTo(1));

			Task<List<Person>> QueryAsync(ITestDataContext db, int thread)
			{
				return db.Person
					.Where(_ =>
					 GetQueryT1(db, paramValues, thread).Select(p => p.ID).Contains(_.ID) &&
					(GetQueryT2(db, paramValues, thread).Select(p => p.ID).Contains(_.ID) ||
					 GetQueryT3(db, paramValues, thread).Select(p => p.ID).Contains(_.ID)))
					.ToListAsync();
			}
#pragma warning restore NUnit2045 // Use Assert.Multiple
		}

		private IQueryable<Person> GetQueryT1(ITestDataContext db, int[] paramValues, int thread)
		{
			var paramCopy = paramValues[thread];
			if (paramCopy == 1)
				return db.Person.Where(p => p.ID == paramCopy);

			return db.Person.Where(p => paramCopy + 1 != p.ID);
		}

		private IQueryable<Person> GetQueryT2(ITestDataContext db, int[] paramValues, int thread)
		{
			var paramCopy = paramValues[thread];
			if (paramCopy == 2)
				return db.Person.Where(p => paramCopy == p.ID);

			return db.Person.Where(p => p.ID == paramCopy - 1);
		}

		private IQueryable<Person> GetQueryT3(ITestDataContext db, int[] paramValues, int thread)
		{
			var paramCopy = paramValues[thread];
			if (paramCopy == 3)
				return db.Person.Where(p => p.ID == paramCopy);

			return db.Person.Where(p => paramCopy + 1 != p.ID);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3450"), QueryCacheTest]
		public void TestSimpleParameterEvaluation([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			{
				_cnt        = 0;
				_param      = 1;
				var persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(3));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(persons.All(p => p.ID != _param), Is.True);
					Assert.That(_cnt, Is.EqualTo(1));
				}

				_cnt    = 0;
				_param  = 2;
				persons = Query(db);

				Assert.That(persons, Has.Count.EqualTo(3));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(persons.All(p => p.ID != _param), Is.True);
					Assert.That(_cnt, Is.EqualTo(1));
				}
			}

			List<Person> Query(ITestDataContext db)
			{
				return db.Person.Where(_ => GetPersonsEnumerable().Contains(_.ID)).ToList();
			}
		}

		private IEnumerable<int> GetPersonsEnumerable()
		{
			_cnt++;
			return new[] { 1, 2, 3, 4 }.Where(_ => _ != _param);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4052")]
		public void ConditionalOperatorOnParameterInWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var data = new Person()
			{
				ID = 1,
			};

			var query1 = (from c in db.Person
						  where c.ID == data.ID
						  && (c.MiddleName != null ? c.MiddleName.Trim().ToLower() : string.Empty) == (data.MiddleName != null ? data.MiddleName.Trim().ToLower() : string.Empty)
						  select c).ToList();
		}

		int GetId(int id, int increment)
		{
			return id + increment;
		}

		/// <summary>
		/// Tests that we do not have cache hit for similar parameters
		/// </summary>
		/// <param name="context"></param>
		[Test, QueryCacheTest]
		public void Caching([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var id = 1;

			var query1  = db.Parent.Where(x => x.ParentID == GetId(id, 0) || x.ParentID == GetId(id, 0));
			AssertQuery(query1);

			// check only one parameter generated
			if(!context.IsAnyOf(TestProvName.AllClickHouse))
				Assert.That(query1.ToSqlQuery().Parameters, Has.Count.EqualTo(1));

			id = 2;

			var query2  = db.Parent.Where(x => x.ParentID == GetId(id, 1) || x.ParentID == GetId(id, 0));
			AssertQuery(query2);

			id = 1;
			query1  = db.Parent.Where(x => x.ParentID == GetId(id, 0) || x.ParentID == GetId(id, 0));
			AssertQuery(query1);

			// query1 third call is structurally identical to the first; cache must reuse the
			// 1-parameter plan, not promote to query2's 2-parameter plan
			if (!context.IsAnyOf(TestProvName.AllClickHouse))
				query1.ToSqlQuery().Parameters.Count.ShouldBe(1);
		}

#if SUPPORTS_DATEONLY
		[Table]
		public sealed class CultureDateOnlyTable
		{
			[Column(DataType = DataType.VarChar)] public DateOnly?       ColumnDO  { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4371")]
		public void DateOnlyParameterUnderChangedCulture([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<CultureDateOnlyTable>();

			var dt = TestData.DateOnly;
			db.Insert(new CultureDateOnlyTable() { ColumnDO = dt });

			using var _ = new CultureRegion("fa-IR");
			Assert.That(tb.Where(r => r.ColumnDO == dt).Count(), Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4371")]
		public void DateOnlyBeyondCalendarRangeUnderChangedCulture([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<CultureDateOnlyTable>();

			var dt = DateOnly.FromDateTime(new DateTime(50284592391540000));
			db.Insert(new CultureDateOnlyTable() { ColumnDO = dt });

			using var _ = new CultureRegion("fa-IR");
			Assert.That(tb.Where(r => r.ColumnDO == dt).Count(), Is.EqualTo(1));
		}
#endif

		[ActiveIssue(6385, Configurations = [TestProvName.AllSQLiteClassic, TestProvName.AllSqlServer, TestProvName.AllPostgreSQL], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}0.4m{1}but was",
			Details = "A reused DataParameter keeps the Int64 type of its first value, so 0.4m is sent as 0; measured on SQLite.Classic, SQL Server 2022, PostgreSQL 18.")]
		[ActiveIssue(6385, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}System.Decimal{1}but was",
			Details = "Microsoft.Data.Sqlite returns 0.4 but the cached DbDataType stays Int64; measured on SQLite.MS.")]
		// no remote contexts: raw-SQL Execute needs a DataConnection
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6385")]
		public void ReusedDataParameterRebindsTypeOfCurrentValue([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllSqlServer, ProviderName.PostgreSQL18)] string context)
		{
			using var db = GetDataContext(context);

			var amount = new DataParameter { Name = "amount" };

			amount.Value = 1L;
			db
				.Execute<long>("SELECT @amount", amount)
				.ShouldBe(1L);

			amount.Value = 0.4m;
			db
				.Execute<decimal>("SELECT @amount", amount)
				.ShouldBe(0.4m);

			amount
				.DbDataType
				.SystemType
				.ShouldBe(typeof(decimal));
		}

		[Table]
		public sealed class BoxedValueStringTable
		{
			[PrimaryKey] public int     Id      { get; set; }
			[Column]     public string? Version { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6400")]
		public void BoxedValueComparedWithStringColumnUsesInvariantCulture([DataSources] string context, [Values("de-DE", "sv-SE")] string culture)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[]
			{
				new BoxedValueStringTable { Id = 1, Version = "1.5" },
				new BoxedValueStringTable { Id = 2, Version = "-5"  },
				new BoxedValueStringTable { Id = 3, Version = "3"   },
				new BoxedValueStringTable { Id = 4, Version = null  },
			});

			// de-DE formats 1.5 as "1,5" and sv-SE formats -5 with U+2212 MINUS SIGN
			using var _ = new CultureRegion(culture);

			List<object?> hidden = [1.5, -5];
			tb
				.Where(r => !hidden.Contains(r.Version))
				.Select(r => r.Id)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([3, 4]);

			object version = 1.5;
			tb
				.Where(r => r.Version!.Equals(version))
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);
			tb
				.Where(r => Sql.Property<object>(r, nameof(BoxedValueStringTable.Version)) != version)
				.Select(r => r.Id)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([2, 3, 4]);

			List<object?> shown = [1.5, null];
			tb
				.Where(r => shown.Contains(Sql.Property<object>(r, nameof(BoxedValueStringTable.Version))))
				.Select(r => r.Id)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([1, 4]);
		}

		[Table]
		public sealed class CultureDateTimeTable
		{
			[Column(DataType = DataType.VarChar)] public DateTime?       ColumnDT  { get; set; }
			[Column(DataType = DataType.VarChar)] public DateTimeOffset? ColumnDTO { get; set; }
			[Column(DataType = DataType.VarChar)] public TimeSpan?       ColumnTS  { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4371")]
		public void DateTimeOffsetParameterUnderChangedCulture([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<CultureDateTimeTable>();

			var dto = TestData.DateTimeOffset;
			db.Insert(new CultureDateTimeTable() { ColumnDTO = dto });

			using var _ = new CultureRegion("fa-IR");
			Assert.That(tb.Where(r => r.ColumnDTO == dto).Count(), Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4371")]
		public void DateTimeBeyondCalendarRangeUnderChangedCulture([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<CultureDateTimeTable>();

			var dt = new DateTime(50284592391540000);
			db.Insert(new CultureDateTimeTable() { ColumnDT = dt });

			using var _ = new CultureRegion("fa-IR");
			Assert.That(tb.Where(r => r.ColumnDT == dt).Count(), Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4371")]
		public void DateTimeOffsetBeyondCalendarRangeUnderChangedCulture([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<CultureDateTimeTable>();

			var dto = new DateTimeOffset(50284592391540000, default);
			db.Insert(new CultureDateTimeTable() { ColumnDTO = dto });

			using var _ = new CultureRegion("fa-IR");
			Assert.That(tb.Where(r => r.ColumnDTO == dto).Count(), Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4371")]
		public void TimeSpanParameterUnderChangedCulture([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<CultureDateTimeTable>();

			var ts = TestData.TimeOfDay;
			db.Insert(new CultureDateTimeTable() { ColumnTS = ts });

			using var _ = new CultureRegion("fa-IR");
			Assert.That(tb.Where(r => r.ColumnTS == ts).Count(), Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4359")]
		public void PrimaryConstructorParameterName([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			// primary constructor parameter use reference to backing field with ugly name
			// we use field name to derive parameter name
			var result = new TestParameterNames("John").Test(db);

			Assert.That(result, Is.Not.Null);
			Assert.That(result!.ID, Is.EqualTo(1));
		}

		private class TestParameterNames(string Parameter)
		{
			public Person? Test(ITestDataContext db)
			{
				return db.Person.Where(p => p.FirstName == Parameter).SingleOrDefault();
			}
		}

		sealed class TestBool
		{
			[PrimaryKey] public int Id { get; set; }
			[Column(Configuration = ProviderName.Sybase, CanBeNull = false)]
			public bool? Value { get; set; }
		}

		[Test]
		public void NullableBooleanNullPreserved([DataSources] string context, [Values] bool inline, [Values] bool? value)
		{
			if (value == null && context.IsAnyOf(TestProvName.AllAccess, TestProvName.AllSybase))
				Assert.Ignore("Database doesn't support NULL as boolean");

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<TestBool>();

			db.InlineParameters = inline;

			// test parameter
			tb.Insert(() => new TestBool()
			{
				Id = 1,
				Value = !value
			});

			var record = tb.Single();

			Assert.That(record.Value, Is.EqualTo(!value));

			// test field
			tb.Update(r => new TestBool()
			{
				Value = !r.Value
			});

			record = tb.Single();

			Assert.That(record.Value, Is.EqualTo(value));

			// disabled temporary due to
			// https://github.com/ClickHouse/ClickHouse/issues/73934
			if (!context.IsAnyOf(TestProvName.AllClickHouse))
			{
				// test parameter in update
				tb.Where(r => r.Id == 1).Update(r => new TestBool()
				{
					Value = !value
				});

				record = tb.Single();

				Assert.That(record.Value, Is.EqualTo(!value));
			}
		}

		[Test]
		public void NullableComparisonAsSetValue([DataSources(TestProvName.AllNativeAccess, TestProvName.AllSybase)] string context)
		{
			var data = new[]
			{
				new TestBool { Id = 1, Value = null  },
				new TestBool { Id = 2, Value = false },
				new TestBool { Id = 3, Value = true  },
			};

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(data);

			// C# reads NULL != true as true, so the stored value must not be NULL
			tb.Update(r => new TestBool()
			{
				Value = r.Value != true
			});

			tb
				.OrderBy(r => r.Id)
				.Select(r => r.Value)
				.ToArray()
				.ShouldBe(new bool?[] { true, true, false });
		}

		[Test]
		public void NullableComparisonAsConditionalSetValue([DataSources(TestProvName.AllNativeAccess, TestProvName.AllSybase)] string context)
		{
			var data = new[]
			{
				new TestBool { Id = 1, Value = null  },
				new TestBool { Id = 2, Value = false },
				new TestBool { Id = 3, Value = true  },
			};

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(data);

			// the comparison is a result of the conditional, so it is folded there, not by the SET slot
			tb.Update(r => new TestBool()
			{
				Value = r.Id > 0 ? r.Value != true : null
			});

			tb
				.OrderBy(r => r.Id)
				.Select(r => r.Value)
				.ToArray()
				.ShouldBe(new bool?[] { true, true, false });
		}

		[Table]
		sealed class SetFlagTable
		{
			[PrimaryKey] public int   Id { get; set; }
			[Column    ] public bool? F  { get; set; }
			[Column    ] public int?  A  { get; set; }
			[Column    ] public int?  B  { get; set; }
			[Column    ] public int?  C  { get; set; }
		}

		[Test]
		public void NullableComparisonAsConditionalElseSetValue([DataSources(TestProvName.AllNativeAccess, TestProvName.AllSybase)] string context)
		{
			var data = new[]
			{
				new SetFlagTable { Id = 1, F = true,  A = 1,    B = 1,    C = null },
				new SetFlagTable { Id = 2, F = true,  A = 1,    B = 2,    C = 1    },
				new SetFlagTable { Id = 3, F = null,  A = null, B = 1,    C = 1    },
				new SetFlagTable { Id = 4, F = null,  A = null, B = null, C = 1    },
			};

			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(data);

			tb
				.Set(r => r.F, r => r.C == null ? r.F : r.A == r.B)
				.Update();

			tb
				.OrderBy(r => r.Id)
				.Select(r => r.F)
				.ToArray()
				.ShouldBe(new bool?[] { true, false, false, true });
		}

		[ActiveIssue(ErrorTypeName = "System.NullReferenceException", ErrorMessage = "Object reference not set to an instance of an object.",
			Details = "no-issue: a null first argument to Sql.PadLeft throws while the accessor is built, before any SQL is produced. #4799 is the only PadLeft issue on the tracker and reports trimming, which is a different defect.")]
		[Test]
		public void PadLeftNullArgumentInAccessor([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			Assert.That(db.Select(() => Sql.AsSql(Sql.PadLeft(null, 1, '.'))), Is.Null);
		}

		sealed class BoolSetDedupTable
		{
			public int Id { get; set; }
			public bool? Value1 { get; set; }
			public bool? Value2 { get; set; }
			public bool? Value3 { get; set; }
			public bool? Value4 { get; set; }
			public bool? Value5 { get; set; }
		}

		[Test, QueryCacheTest]
		public void DedupOfParameters([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values(1, 2)] int iteration)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable([new BoolSetDedupTable()]);

			Test(new Wrap<bool>(true), new Wrap<bool>(false), new Wrap<bool>(true), new Wrap<bool>(false), new Wrap<bool>(false));
			Test(new Wrap<bool>(true), new Wrap<bool>(false), new Wrap<bool>(false), new Wrap<bool>(true), new Wrap<bool>(false));
			Test(new Wrap<bool>(false), new Wrap<bool>(true), new Wrap<bool>(false), new Wrap<bool>(true), new Wrap<bool>(false));
			Test(new Wrap<bool>(true), new Wrap<bool>(true), new Wrap<bool>(false), new Wrap<bool>(true), new Wrap<bool>(true));

			void Test(Wrap<bool> f1, Wrap<bool> f2, Wrap<bool> f3, Wrap<bool> f4, Wrap<bool> f5)
			{
				var cacheMissCount = tb.GetCacheMissCount();

				tb
					.Set(r => r.Value1, r => f1.Value)
					.Set(r => r.Value2, r => f2.Value)
					.Set(r => r.Value3, r => f3.Value)
					.Set(r => r.Value4, r => f4.Value)
					.Set(r => r.Value5, r => f5.Value)
					.Update();

				if (iteration > 1)
				{
					Assert.That(tb.GetCacheMissCount(), Is.EqualTo(cacheMissCount));
				}

				var record = tb.Single();
				using (Assert.EnterMultipleScope())
				{
					Assert.That(record.Value1, Is.EqualTo(f1.Value));
					Assert.That(record.Value2, Is.EqualTo(f2.Value));
					Assert.That(record.Value3, Is.EqualTo(f3.Value));
					Assert.That(record.Value4, Is.EqualTo(f4.Value));
					Assert.That(record.Value5, Is.EqualTo(f5.Value));
				}
			}
		}

		readonly struct Wrap<TValue>
		{
			public Wrap(TValue? value)
			{
				Value = value;
			}

			public TValue? Value { get; }
		}

		[Test]
		public void LambdaParameterTest([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var valueGetter = () => 1;

			AssertQuery(db.Parent.Where(r => r.ParentID == valueGetter()));
		}

		[Test]
		public void LambdaBodyInQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			Expression<Func<Parent, int>> valueGetter = p => p.ParentID;

			var query = db.Parent
				.Select(p => (valueGetter.Body as MemberExpression)!.Member.Name);

			AssertQuery(query);
		}

		sealed class ByteFieldUpdateTable
		{
			[PrimaryKey] public int Id { get; set; }
			public byte Field { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4963")]
		public void UpdateByteColumnWithNegativeVariableOffset([DataSources] string context, [Values] bool inline)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[] { new ByteFieldUpdateTable() { Id = 1, Field = 2 } });

			db.InlineParameters = inline;
			var offset = -1;

			tb.Update(r => new ByteFieldUpdateTable()
			{
				Field = (byte)(r.Field + offset)
			});

			var record = tb.Single();

			Assert.That(record.Field, Is.EqualTo(1));
		}

		sealed class ParameterCastUnderCastTable
		{
			[PrimaryKey]                        public int     Id    { get; set; }
			[Column(Length = 50)]               public string? Value { get; set; }
			[Column(Precision = 10, Scale = 2)] public decimal Money { get; set; }
		}

		// A constant fold whose source usage carried a per-usage cast folds to a cast-wrapped parameter
		// (QueryHelper.CreateSqlValue). When that fold sits directly under an explicit cast, the marker
		// reaches BuildTypedExpression, whose provider overrides match only SqlValue / SqlParameter - so
		// Firebird dropped the declared cast entirely for a string target and skipped the decimal facet
		// correction for a numeric one. The captured SQL baseline is what pins the rendering.
		[Test]
		public void ParameterCastDirectlyUnderExplicitCast([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(new[] { new ParameterCastUnderCastTable() { Id = 1, Value = "4", Money = 4m } });

			var name = "john";

			// Sql.AsSql keeps the length evaluation on the server, so the optimizer folds it - and the fold's
			// basedOn carries the cast-wrapped @name usage, so the folded parameter is cast-wrapped in turn.
			var byString = tb.Where(t => t.Value == Sql.Convert<string, int>(Sql.AsSql(name).Length)).ToArray();
			var byNumber = tb.Where(t => t.Money == Sql.Convert<decimal, int>(Sql.AsSql(name).Length)).ToArray();

			byString.Length.ShouldBe(1);
			byNumber.Length.ShouldBe(1);
		}

		[Table]
		sealed class ArrayLengthTable
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Value { get; set; }
		}

		[Test]
		public void ArrayLengthInWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var arr = new[] { 0 };

			var query = db.Person
				.Where(p => p.ID == arr.Length);

			AssertQuery(query);
		}

		[Test]
		public void ArrayLengthInInsertSetter([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<ArrayLengthTable>();

			var arr = new[] { 0, 0, 0 };

			table.Insert(() => new ArrayLengthTable
			{
				Id    = 1,
				Value = arr.Length,
			});

			table
				.Single()
				.Value
				.ShouldBe(3);
		}

		[Test, QueryCacheTest]
		public void ArrayLengthIsReadPerExecution([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(new[]
			{
				new ArrayLengthTable { Id = 1, Value = 10 },
				new ArrayLengthTable { Id = 2, Value = 20 },
			});

			var arr = new[] { 0 };

			var query = table
				.Where(t => t.Id == arr.Length);

			query
				.Single()
				.Value
				.ShouldBe(10);

			var cacheMissCount = query.GetCacheMissCount();

			arr = new[] { 0, 0 };

			query
				.Single()
				.Value
				.ShouldBe(20);

			query
				.GetCacheMissCount()
				.ShouldBe(cacheMissCount);
		}

		[Test]
		public void ArrayLengthInCompiledQuery([DataSources] string context)
		{
			var query = CompiledQuery.Compile((ITestDataContext db, int[] arr) =>
				db.Person
					.Where(p => p.ID == arr.Length)
					.Select(p => p.ID));

			using var db = GetDataContext(context);

			query(db, new[] { 0 })
				.Single()
				.ShouldBe(1);

			query(db, new[] { 0, 0 })
				.Single()
				.ShouldBe(2);
		}

		[Test]
		public void ArrayLengthInSetProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var arr = new[] { 0, 0 };

			var query = db.Person
				.Where(p => p.ID == 1)
				.Select(p => new { p.ID, L = arr.Length })
				.Concat(db.Person
					.Where(p => p.ID == 2)
					.Select(p => new { p.ID, L = 0 }));

			AssertQuery(query);
		}

		[Test]
		public void ArrayLengthInProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var arr = new[] { 0, 0 };

			var query =
				from p in db.Person
				where p.ID == 1
				select new
				{
					p.ID,
					L = arr.Length,
				};

			query
				.GetSelectQuery()
				.Select
				.Columns
				.Count
				.ShouldBe(1);

			AssertQuery(query);
		}

		#region Parameter type names in the trace DECLARE block

		static string PrintParameterDeclaration(IDataProvider provider, DbParameter parameter, DbDataType? dataType = null, object? value = null)
		{
			// the connection is never opened: SetParameter and PrintParameters only touch the parameter
			var options = new DataOptions()
				.UseConnectionString(provider, "Data Source=:memory:");

			using var db = new DataConnection(options);

			if (dataType != null)
				provider.SetParameter(db, parameter, "p", dataType.Value, value);
			else
				parameter.ParameterName = "p";

			var sb = new StringBuilder();

			provider
				.CreateSqlBuilder(db.MappingSchema, db.Options)
				.PrintParameters(db, sb, [parameter]);

			return sb
				.ToString()
				.Split('\n')[0]
				.TrimEnd('\r');
		}

		static TestCaseData ParameterTypeCase(object?[] arguments, params string[] displayNames)
		{
			var testCase = new TestCaseData(arguments);

			testCase.SetArgDisplayNames(displayNames);

			return testCase;
		}

		static TestCaseData ParameterTypeCase(string name, DbDataType dataType, object? value, string expected)
		{
			return ParameterTypeCase([dataType, value, expected], name);
		}

		static IEnumerable<TestCaseData> SQLiteMSParameterTypeCases()
		{
			yield return ParameterTypeCase("Int32"     , new DbDataType(typeof(int)     , DataType.Int32)       , 1                , "DECLARE @p Integer -- Int32"     );
			yield return ParameterTypeCase("DateTime"  , new DbDataType(typeof(DateTime), DataType.DateTime)    , TestData.DateTime, "DECLARE @p Text(23) -- DateTime" );
			yield return ParameterTypeCase("Guid"      , new DbDataType(typeof(Guid)    , DataType.Guid)        , TestData.Guid1   , "DECLARE @p Blob(16) -- Guid"     );
			yield return ParameterTypeCase("GuidAsText", new DbDataType(typeof(Guid)    , DataType.Guid, "TEXT"), TestData.Guid1   , "DECLARE @p Text(36) -- Guid"     );
			yield return ParameterTypeCase("Boolean"   , new DbDataType(typeof(bool)    , DataType.Boolean)     , true             , "DECLARE @p Integer -- Boolean"   );
			yield return ParameterTypeCase("Double"    , new DbDataType(typeof(double)  , DataType.Double)      , 1.5              , "DECLARE @p Real -- Double"       );
			yield return ParameterTypeCase("NullInt32" , new DbDataType(typeof(int?)    , DataType.Int32)       , null             , "DECLARE @p Integer -- Int32"     );
			yield return ParameterTypeCase("String"    , new DbDataType(typeof(string)  , DataType.NVarChar)    , "abc"            , "DECLARE @p NVarChar(3) -- String");
			yield return ParameterTypeCase("Binary"    , new DbDataType(typeof(byte[])  , DataType.Binary)      , new byte[3]      , "DECLARE @p Binary(3)"            );
			yield return ParameterTypeCase("Decimal"   , new DbDataType(typeof(decimal) , DataType.Decimal)     , 1.5m             , "DECLARE @p Decimal(2, 1)"        );
		}

		[TestCaseSource(nameof(SQLiteMSParameterTypeCases))]
		public void ParameterTypeNameSQLiteMS(DbDataType dataType, object? value, string expected)
		{
			PrintParameterDeclaration(SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft), new Microsoft.Data.Sqlite.SqliteParameter(), dataType, value)
				.ShouldBe(expected);
		}

		[Test]
		public void ParameterTypeNameSQLiteMSObject()
		{
			var parameter = new Microsoft.Data.Sqlite.SqliteParameter
			{
				DbType = DbType.Object,
				Value  = 1,
			};

			PrintParameterDeclaration(SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft), parameter)
				.ShouldBe("DECLARE @p Integer -- Object");
		}

		[Test]
		public void ParameterTypeNameSQLiteMSUnmappedValue()
		{
			// Microsoft.Data.Sqlite throws for a CLR type it cannot bind; the trace must still be written
			var parameter = new Microsoft.Data.Sqlite.SqliteParameter
			{
				DbType = DbType.Object,
				Value  = new object(),
			};

			PrintParameterDeclaration(SQLiteTools.GetDataProvider(SQLiteProvider.Microsoft), parameter)
				.ShouldBe("DECLARE @p  -- Object");
		}

		static IEnumerable<TestCaseData> SQLiteClassicParameterTypeCases()
		{
			yield return ParameterTypeCase("Int32"   , new DbDataType(typeof(int)     , DataType.Int32)   , 1                , "DECLARE @p Integer -- Int32"         );
			yield return ParameterTypeCase("Boolean" , new DbDataType(typeof(bool)    , DataType.Boolean) , true             , "DECLARE @p Integer -- Boolean"       );
			yield return ParameterTypeCase("Guid"    , new DbDataType(typeof(Guid)    , DataType.Guid)    , TestData.Guid1   , "DECLARE @p Blob -- Guid"             );
			yield return ParameterTypeCase("Double"  , new DbDataType(typeof(double)  , DataType.Double)  , 1.5              , "DECLARE @p Real -- Double"           );
			yield return ParameterTypeCase("DateTime", new DbDataType(typeof(DateTime), DataType.DateTime), TestData.DateTime, "DECLARE @p VarChar(23) -- AnsiString");
			yield return ParameterTypeCase("String"  , new DbDataType(typeof(string)  , DataType.NVarChar), "abc"            , "DECLARE @p NVarChar(3) -- String"    );
			yield return ParameterTypeCase("Binary"  , new DbDataType(typeof(byte[])  , DataType.Binary)  , new byte[3]      , "DECLARE @p Binary(3)"                );
			yield return ParameterTypeCase("Decimal" , new DbDataType(typeof(decimal) , DataType.Decimal) , 1.5m             , "DECLARE @p Decimal(2, 1)"            );
		}

		[TestCaseSource(nameof(SQLiteClassicParameterTypeCases))]
		public void ParameterTypeNameSQLiteClassic(DbDataType dataType, object? value, string expected)
		{
			PrintParameterDeclaration(SQLiteTools.GetDataProvider(SQLiteProvider.System), new System.Data.SQLite.SQLiteParameter(), dataType, value)
				.ShouldBe(expected);
		}

		[Test]
		public void ParameterTypeNameSQLiteClassicObject()
		{
			// System.Data.SQLite binds a DbType.Object parameter by the type of its value
			var parameter = new System.Data.SQLite.SQLiteParameter
			{
				DbType = DbType.Object,
				Value  = 1,
			};

			PrintParameterDeclaration(SQLiteTools.GetDataProvider(SQLiteProvider.System), parameter)
				.ShouldBe("DECLARE @p Integer -- Object");
		}

#if !NETFRAMEWORK
		static IEnumerable<TestCaseData> DuckDBParameterTypeCases()
		{
			yield return ParameterTypeCase("Boolean"   , new DbDataType(typeof(bool)      , DataType.Boolean)  , true          , "DECLARE $p BOOLEAN -- Boolean"   );
			yield return ParameterTypeCase("SByte"     , new DbDataType(typeof(sbyte)     , DataType.SByte)    , (sbyte)1      , "DECLARE $p TINYINT -- SByte"     );
			yield return ParameterTypeCase("Byte"      , new DbDataType(typeof(byte)      , DataType.Byte)     , (byte)1       , "DECLARE $p UTINYINT -- Byte"     );
			yield return ParameterTypeCase("Int16"     , new DbDataType(typeof(short)     , DataType.Int16)    , (short)1      , "DECLARE $p SMALLINT -- Int16"    );
			yield return ParameterTypeCase("UInt16"    , new DbDataType(typeof(ushort)    , DataType.UInt16)   , (ushort)1     , "DECLARE $p USMALLINT -- UInt16"  );
			yield return ParameterTypeCase("Int32"     , new DbDataType(typeof(int)       , DataType.Int32)    , 1             , "DECLARE $p INTEGER -- Int32"     );
			yield return ParameterTypeCase("UInt32"    , new DbDataType(typeof(uint)      , DataType.UInt32)   , 1U            , "DECLARE $p UINTEGER -- UInt32"   );
			yield return ParameterTypeCase("Int64"     , new DbDataType(typeof(long)      , DataType.Int64)    , 1L            , "DECLARE $p BIGINT -- Int64"      );
			yield return ParameterTypeCase("UInt64"    , new DbDataType(typeof(ulong)     , DataType.UInt64)   , 1UL           , "DECLARE $p UBIGINT -- UInt64"    );
			yield return ParameterTypeCase("Single"    , new DbDataType(typeof(float)     , DataType.Single)   , 1.5f          , "DECLARE $p FLOAT -- Single"      );
			yield return ParameterTypeCase("Double"    , new DbDataType(typeof(double)    , DataType.Double)   , 1.5           , "DECLARE $p DOUBLE -- Double"     );
			yield return ParameterTypeCase("Money"     , new DbDataType(typeof(decimal)   , DataType.Money)    , 1.5m          , "DECLARE $p DECIMAL -- Currency"  );
			yield return ParameterTypeCase("BigInteger", new DbDataType(typeof(System.Numerics.BigInteger), DataType.Undefined), System.Numerics.BigInteger.One, "DECLARE $p BIGNUM -- VarNumeric");
			yield return ParameterTypeCase("Date"      , new DbDataType(typeof(DateTime)  , DataType.Date)     , TestData.Date , "DECLARE $p DATE -- Date"         );
			yield return ParameterTypeCase("Time"      , new DbDataType(typeof(TimeSpan)  , DataType.Time)     , TimeSpan.FromHours(1), "DECLARE $p TIME -- Time"  );
			yield return ParameterTypeCase("DateTime"  , new DbDataType(typeof(DateTime)  , DataType.DateTime) , TestData.DateTime, "DECLARE $p TIMESTAMP -- DateTime");
			yield return ParameterTypeCase("DateTime2" , new DbDataType(typeof(DateTime)  , DataType.DateTime2), TestData.DateTime, "DECLARE $p TIMESTAMP -- DateTime2");
			yield return ParameterTypeCase("DateTimeOffset", new DbDataType(typeof(DateTimeOffset), DataType.DateTimeOffset), TestData.DateTimeOffset, "DECLARE $p TIMESTAMPTZ -- DateTimeOffset");
			yield return ParameterTypeCase("Guid"      , new DbDataType(typeof(Guid)      , DataType.Guid)     , TestData.Guid1, "DECLARE $p UUID -- Guid"         );
			yield return ParameterTypeCase("String"    , new DbDataType(typeof(string)    , DataType.NVarChar) , "abc"         , "DECLARE $p NVarChar(3) -- String");
			yield return ParameterTypeCase("Binary"    , new DbDataType(typeof(byte[])    , DataType.Binary)   , new byte[3]   , "DECLARE $p Binary(3)"            );
			yield return ParameterTypeCase("Decimal"   , new DbDataType(typeof(decimal)   , DataType.Decimal)  , 1.5m          , "DECLARE $p Decimal(2, 1)"        );
		}

		[TestCaseSource(nameof(DuckDBParameterTypeCases))]
		public void ParameterTypeNameDuckDB(DbDataType dataType, object? value, string expected)
		{
			PrintParameterDeclaration(DuckDBTools.GetDataProvider(), new DuckDB.NET.Data.DuckDBParameter(), dataType, value)
				.ShouldBe(expected);
		}

		[Test]
		public void ParameterTypeNameDuckDBObject()
		{
			// no value: DuckDBParameter.Value's setter would re-derive DbType from it
			var parameter = new DuckDB.NET.Data.DuckDBParameter
			{
				DbType = DbType.Object,
			};

			PrintParameterDeclaration(DuckDBTools.GetDataProvider(), parameter)
				.ShouldBe("DECLARE $p  -- Object");
		}
#endif

		static IEnumerable<TestCaseData> ClickHouseParameterTypeCases()
		{
			var int64    = new DbDataType(typeof(long?)   , DataType.Int64);
			var guid     = new DbDataType(typeof(Guid)    , DataType.Guid);
			var dateTime = new DbDataType(typeof(DateTime), DataType.DateTime);
			var boolean  = new DbDataType(typeof(bool)    , DataType.Boolean);

#if !NETFRAMEWORK
			yield return ParameterTypeCase([ClickHouseProvider.Octonica        , int64   , 1L               , "DECLARE @p Int64"                    ], "Octonica"      , "Int64"    );
			yield return ParameterTypeCase([ClickHouseProvider.Octonica        , int64   , null             , "DECLARE @p Int64"                    ], "Octonica"      , "NullInt64");
			yield return ParameterTypeCase([ClickHouseProvider.Octonica        , guid    , TestData.Guid1   , "DECLARE @p Guid"                     ], "Octonica"      , "Guid"     );
			yield return ParameterTypeCase([ClickHouseProvider.Octonica        , dateTime, TestData.DateTime, "DECLARE @p DateTime"                 ], "Octonica"      , "DateTime" );
			yield return ParameterTypeCase([ClickHouseProvider.Octonica        , boolean , true             , "DECLARE @p Boolean"                  ], "Octonica"      , "Boolean"  );
#endif
			yield return ParameterTypeCase([ClickHouseProvider.ClickHouseDriver, int64   , 1L               , "DECLARE @p Int64"                    ], "Driver"        , "Int64"    );
			yield return ParameterTypeCase([ClickHouseProvider.ClickHouseDriver, int64   , null             , "DECLARE @p Nullable(Nothing) -- Int64"], "Driver"        , "NullInt64");
			yield return ParameterTypeCase([ClickHouseProvider.ClickHouseDriver, guid    , TestData.Guid1   , "DECLARE @p UUID -- Guid"             ], "Driver"        , "Guid"     );
			yield return ParameterTypeCase([ClickHouseProvider.ClickHouseDriver, dateTime, TestData.DateTime, "DECLARE @p DateTime"                 ], "Driver"        , "DateTime" );
			yield return ParameterTypeCase([ClickHouseProvider.ClickHouseDriver, boolean , true             , "DECLARE @p Bool -- Boolean"          ], "Driver"        , "Boolean"  );
			yield return ParameterTypeCase([ClickHouseProvider.MySqlConnector  , int64   , 1L               , "DECLARE @p Int64"                    ], "MySqlConnector", "Int64"    );
			yield return ParameterTypeCase([ClickHouseProvider.MySqlConnector  , int64   , null             , "DECLARE @p Int64"                    ], "MySqlConnector", "NullInt64");
			yield return ParameterTypeCase([ClickHouseProvider.MySqlConnector  , guid    , TestData.Guid1   , "DECLARE @p Guid"                     ], "MySqlConnector", "Guid"     );
			yield return ParameterTypeCase([ClickHouseProvider.MySqlConnector  , dateTime, TestData.DateTime, "DECLARE @p Datetime -- DateTime"     ], "MySqlConnector", "DateTime" );
			yield return ParameterTypeCase([ClickHouseProvider.MySqlConnector  , boolean , true             , "DECLARE @p Bool -- Boolean"          ], "MySqlConnector", "Boolean"  );
		}

		[TestCaseSource(nameof(ClickHouseParameterTypeCases))]
		public void ParameterTypeNameClickHouse(ClickHouseProvider clickHouseProvider, DbDataType dataType, object? value, string expected)
		{
			DbParameter parameter = clickHouseProvider switch
			{
#if !NETFRAMEWORK
				ClickHouseProvider.Octonica       => new Octonica.ClickHouseClient.ClickHouseParameter(),
#endif
				ClickHouseProvider.MySqlConnector => new MySqlConnector::MySqlConnector.MySqlParameter(),
				_                                 => new ClickHouse.Driver.ADO.Parameters.ClickHouseDbParameter(),
			};

			PrintParameterDeclaration(ClickHouseTools.GetDataProvider(clickHouseProvider), parameter, dataType, value)
				.ShouldBe(expected);
		}

		// the providers this naming covers that take LINQ parameters (ClickHouse inlines them)
		[Test]
		public void ParameterTypeNameInTrace([IncludeDataSources(true, TestProvName.AllSQLite, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var id = 1;

			db.Person
				.Where(p => p.ID == id)
				.ToList();

			GetCurrentBaselines()
				.ShouldContain(context.IsAnyOf(ProviderName.DuckDB) ? "DECLARE $id INTEGER -- Int32" : "DECLARE @id Integer -- Int32");
		}

		#endregion

		[Table(Name = "Emails")]
		public class ClosureCachedEmail
		{
			[Identity]
			[PrimaryKey]
			public int Id { get; set; }

			[Association(ThisKey = "Id", OtherKey = "EmailId")]
			public IEnumerable<ClosureCachedEmailAttachment> Attachments { get; set; } = null!;
		}

		[Table(Name = "EmailAttachment")]
		public class ClosureCachedEmailAttachment
		{
			[Identity]
			[PrimaryKey]
			public int Id { get; set; }

			[Column]
			[NotNull]
			public int EmailId { get; set; }

			[Column]
			[NotNull]
			public string FileName { get; set; } = null!;
		}

		private sealed class ClosureEmailReader : IDisposable
		{
			private bool disposed;
			private readonly int id;

			public ClosureEmailReader(int id)
			{
				this.id = id;
			}

			public void Dispose()
			{
				disposed = true;
			}

			public int GetId()
			{
				ObjectDisposedException.ThrowIf(disposed, typeof(ClosureEmailReader));

				return id;
			}

			public ClosureCachedEmail? GetEmail(string context)
			{
				using var db = new DataConnection(context);
				return db.GetTable<ClosureCachedEmail>().LoadWith(c => c.Attachments).FirstOrDefault(c => c.Id == GetId());
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2602")]
		public void ParameterFromInstanceMethodNotCachedAcrossCalls([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<ClosureCachedEmail>())
			using (db.CreateLocalTable<ClosureCachedEmailAttachment>())
			{
				var reader1 = new ClosureEmailReader(35);
				reader1.GetEmail(context);
				reader1.Dispose();
				using var reader2 = new ClosureEmailReader(36);

				reader2.GetEmail(context);
			}
		}
	}
}
