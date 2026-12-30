using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

namespace Tests.Linq
{
	[TestFixture]
	public class ExpressionTests : TestBase
	{
		public static class Functions
		{
			[Sql.Expression("DATE()", ServerSideOnly = true)]
			public static DateTime DateExpr(DataConnection db, ExpressionTestsFakeType fake)
			{
				throw new ServerSideOnlyException(nameof(DateExpr));
			}

			[Sql.Expression("DATE({1})", ServerSideOnly = true)]
			public static DateTime DateExprKind(DataConnection db, string kind, ExpressionTestsFakeType fake)
			{
				throw new ServerSideOnlyException(nameof(DateExprKind));
			}

			[Sql.Function("DATE", ArgIndices = new[] { 1 }, ServerSideOnly = true)]
			public static DateTime DateFuncKind(DataConnection db, string kind, ExpressionTestsFakeType fake)
			{
				throw new ServerSideOnlyException(nameof(DateFuncKind));
			}

			[Sql.Function("DATE", ServerSideOnly = true)]
			public static DateTime DateFuncFail(DataConnection db, ExpressionTestsFakeType fake)
			{
				throw new ServerSideOnlyException(nameof(DateFuncFail));
			}

			[Sql.Expression("DATE({2})", ServerSideOnly = true)]
			public static DateTime DateExprKindFail(DataConnection db, string kind, ExpressionTestsFakeType fake)
			{
				throw new ServerSideOnlyException(nameof(DateExprKindFail));
			}
		}

		public class ExpressionTestsFakeType;

		[Table]
		private sealed class ExpressionTestClass
		{
			[Column]
			public int Id { get; set; }

			[Column]
			public int Value { get; set; }
		}

		[Test]
		public void PostiveTest([IncludeDataSources(TestProvName.AllSQLite)]
			string context)
		{
			using (var db = (DataConnection)GetDataContext(context))
			using (db.CreateLocalTable<ExpressionTestClass>())
			{
				_ = db.Select(() => new
				{
					Date1 = Functions.DateExpr(db, new ExpressionTestsFakeType()),
					Date2 = Functions.DateExprKind(db, "now", new ExpressionTestsFakeType()),
					Date3 = Functions.DateFuncKind(db, "now", new ExpressionTestsFakeType()),
				});
			}
		}

		[Test]
		public void FailTest([IncludeDataSources(ProviderName.SQLiteMS)]
			string context)
		{
			using (var db = (DataConnection)GetDataContext(context))
			using (db.CreateLocalTable<ExpressionTestClass>())
			{
				Assert.That(() => _ = db.Select(() => Functions.DateFuncFail(db, new ExpressionTestsFakeType())), Throws.TypeOf<LinqToDBException>());
				Assert.That(() => _ = db.Select(() => Functions.DateExprKindFail(db, "now", new ExpressionTestsFakeType())), Throws.TypeOf<LinqToDBException>());
			}
		}

		sealed class MyContext : DataConnection
		{
			public MyContext(string configurationString) : base(configurationString)
			{
			}

			[Sql.Expression("10", ServerSideOnly = true)]
			public int SomeValue 
				=> this.SelectQuery(() => SomeValue).AsEnumerable().First();
		}

		[Test]
		public void TestAsProperty([DataSources(false)] string context)
		{
			using var db = new MyContext(context);
			db.SomeValue.ShouldBe(10);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4226")]
		public void FluentConversionWithDatePartFilter([IncludeDataSources(true, TestProvName.AllSqlServer)] string context)
		{
			var fluentBuilder = new FluentMappingBuilder()
				.Entity<ConvertedDateTable>()
					.HasPrimaryKey(e => e.Id)
					.Property(e => e.Date)
						.HasDataType(DataType.NVarChar)
						.HasLength(11)
						.IsNullable(true)
						.HasConversionFunc(
							s => s!.Value.ToString("MM-dd-yyyy"),
							dt => DateTime.TryParseExact(dt, "MM-dd-yyyy", null, DateTimeStyles.None, out var result) ? result : null,
							false)
				.Build();

			using var db = GetDataContext(context, fluentBuilder.MappingSchema);
			using var tb = db.CreateLocalTable<ConvertedDateTable>();

			db.Insert(new ConvertedDateTable() { Id = 1, Date = TestData.Date });

			tb.Where(e => e.Date!.Value.Month == TestData.Date.Month).Single();
		}

		sealed class ConvertedDateTable
		{
			public int Id { get; set; }
			public DateTime? Date { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3807")]
		public void TableFunctionAssociationArrayProjected([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(StringSplitArrayTable.Data);

			var res = tb
				.Select(a => new
				{
					Id    = a.Id,
					Array = a.Array
				})
				.OrderBy(e => e.Id)
				.ToArray();

			Assert.That(res, Has.Length.EqualTo(3));

			Assert.That(res[0].Array, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Array.Count(), Is.EqualTo(3));

				Assert.That(res[1].Array, Is.Not.Null);
				Assert.That(res[1].Array.Count(), Is.EqualTo(2));

				Assert.That(res[2].Array, Is.Not.Null);
			}

			Assert.That(res[2].Array.Count(), Is.Zero);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3807")]
		public void TableFunctionAssociationArrayContainsAfterProjection([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(StringSplitArrayTable.Data);

			var res = tb
				.Select(a => new StringSplitArrayTable()
				{
					Id    = a.Id,
					Array = a.Array
				})
				.Where(r => r.Array.Contains("two"))
				.OrderBy(e => e.Id)
				.ToArray();

			Assert.That(res, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.EqualTo(1));
				Assert.That(res[0].Array.Count(), Is.EqualTo(3));
				Assert.That(res[0].Array, Is.EqualTo(new string[] { "one", "two", "three" }));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3807")]
		public void TableFunctionAssociationArrayInAfterProjection([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(StringSplitArrayTable.Data);

			var res = tb
				.Select(a => new StringSplitArrayTable()
				{
					Id    = a.Id,
					Array = a.Array
				})
				.Where(r => "two".In(r.Array))
				.OrderBy(e => e.Id)
				.ToArray();

			Assert.That(res, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.EqualTo(1));
				Assert.That(res[0].Array.Count(), Is.EqualTo(3));
				Assert.That(res[0].Array, Is.EqualTo(new string[] { "one", "two", "three" }));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3807")]
		public void TableFunctionAssociationArrayAnyAfterProjection([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(StringSplitArrayTable.Data);

			var res = tb
				.Select(a => new StringSplitArrayTable()
				{
					Id    = a.Id,
					Array = a.Array
				})
				.Where(r => r.Array.Any(i => i == "two"))
				.OrderBy(e => e.Id)
				.ToArray();

			Assert.That(res, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.EqualTo(1));
				Assert.That(res[0].Array.Count(), Is.EqualTo(3));
				Assert.That(res[0].Array, Is.EqualTo(new string[] { "one", "two", "three" }));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3807")]
		public void TableFunctionAssociationArrayContainsBeforeProjection([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(StringSplitArrayTable.Data);

			var res = tb
				.Where(r => r.Array.Contains("two"))
				.Select(a => new
				{
					Id    = a.Id,
					Array = a.Array
				})
				.OrderBy(e => e.Id)
				.ToArray();

			Assert.That(res, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.EqualTo(1));
				Assert.That(res[0].Array.Count(), Is.EqualTo(3));
				Assert.That(res[0].Array, Is.EqualTo(new string[] { "one", "two", "three" }));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3807")]
		public void TableFunctionAssociationArrayInBeforeProjection([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(StringSplitArrayTable.Data);

			var res = tb
				.Where(r => "two".In(r.Array))
				.Select(a => new
				{
					Id    = a.Id,
					Array = a.Array
				})
				.OrderBy(e => e.Id)
				.ToArray();

			Assert.That(res, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.EqualTo(1));
				Assert.That(res[0].Array.Count(), Is.EqualTo(3));
				Assert.That(res[0].Array, Is.EqualTo(new string[] { "one", "two", "three" }));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3807")]
		public void TableFunctionAssociationArrayAnyBeforeProjection([IncludeDataSources(TestProvName.AllSqlServer2016Plus)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable(StringSplitArrayTable.Data);

			var res = tb
				.Where(r => r.Array.Any(i => i == "two"))
				.Select(a => new
				{
					Id    = a.Id,
					Array = a.Array
				})
				.OrderBy(e => e.Id)
				.ToArray();

			Assert.That(res, Has.Length.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].Id, Is.EqualTo(1));
				Assert.That(res[0].Array.Count(), Is.EqualTo(3));
				Assert.That(res[0].Array, Is.EqualTo(new string[] { "one", "two", "three" }));
			}
		}

		static partial class SqlFnEx
		{
			[Sql.TableFunction("STRING_SPLIT")]
			public static IQueryable<StringValue> StringSplit(string? str, char delimiter)
			{
				return (str?.Split(delimiter
#if !NETFRAMEWORK
					, StringSplitOptions.None
#endif
					)
					.Select(e => new StringValue() { Value = e }) ?? Array.Empty<StringValue>()).AsQueryable();
			}
		}

		class StringValue
		{
			// function returns value column
			[Column("value")] public string Value { get; set; } = null!;
		}

		[Table]
		sealed class StringSplitArrayTable
		{
			[PrimaryKey] public int Id { get; set; }
			[Column] public string? ArrayString { get; set; }

			[Association(QueryExpressionMethod = nameof(ArrayExpression))]
			public IEnumerable<string> Array { get; set; } = null!;

			private static Expression<Func<StringSplitArrayTable, IDataContext, IQueryable<string>>> ArrayExpression()
			{
				return (e, dc) => SqlFnEx.StringSplit(e.ArrayString, ',').Select(r => r.Value);
			}

			public static readonly StringSplitArrayTable[] Data =
			[
				new StringSplitArrayTable() { Id = 1, ArrayString = "one,two,three" },
				new StringSplitArrayTable() { Id = 2, ArrayString = "one,three" },
				new StringSplitArrayTable() { Id = 3 },
			];
		}

		public record StockItemRecord([property: PrimaryKey, Column(CanBeNull = false, Length = 50)] string TenantId, string Code, string Description);
		public record StockRoomItemRecord(string TenantId, string StockroomCode, [property:PrimaryKey, Column(CanBeNull = false, Length = 50)] string ItemCode, decimal Quantity);

		static IQueryable<T2> JoinTableByExpression<T2>(IDataContext db, Expression<Func<T2, bool>> joinExpression)
		  where T2 : class
		{
			return db.GetTable<T2>().Where(joinExpression);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/discussions/4674")]
		public void JoinHelperMethodCannotBeConverted([DataSources(false)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable<StockItemRecord>();
			using var t2 = db.CreateLocalTable<StockRoomItemRecord>();

			var qry = from a in t1
					   from b in JoinTableByExpression<StockRoomItemRecord>(db, b => b.TenantId == a.TenantId && b.StockroomCode == a.Code)
					   select new { a.TenantId, a.Code, a.Description, b.StockroomCode, b.Quantity };
			Assert.That(() => qry.ToArray(), Throws.InstanceOf<LinqToDBException>()
				.With.Message.Contain("The LINQ expression could not be converted to SQL."));
		}

		[ExpressionMethod(nameof(GetValueNullableExpr))]
		static int? GetValue(int? value) => throw new ServerSideOnlyException(nameof(GetValue));

		// this function should be a blackbox for linq2db
		[Sql.Expression("IIF({0} IS NULL, -1, {0} + 1)", ServerSideOnly = true)]
		static int GetValueFinal(int value) => throw new ServerSideOnlyException(nameof(GetValueFinal));

		static Expression<Func<int?, int?>> GetValueNullableExpr()
		{
			return value => value == null ? null : GetValueFinal(value.Value);
		}

		[Sql.Expression("{0}", ServerSideOnly = true, IgnoreGenericParameters = true)]
		static T Wrap<T>(T value) => throw new ServerSideOnlyException(nameof(Wrap));

		[Test]
		//public void Test_ConditionalExpressionOptimization([IncludeDataSources(true, TestProvName.AllSqlServer)] string context, [Values] bool inline)
		public void Test_ConditionalExpressionOptimization(
			[DataSources(
			// no IIF or other syntax issues
			ProviderName.SqlCe,
			TestProvName.AllClickHouse,
			TestProvName.AllDB2,
			TestProvName.AllInformix,
			TestProvName.AllMySql,
			TestProvName.AllOracle,
			TestProvName.AllSybase,
			TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(db.Person.Where(r => GetValue(Wrap<int?>(null)) == null).Count(), Is.EqualTo(4));
				Assert.That(db.Person.Where(r => GetValue(Wrap<int?>(null)) != null).Count(), Is.Zero);
				Assert.That(db.Person.Where(r => !(GetValue(Wrap<int?>(null)) != null)).Count(), Is.EqualTo(4));
			}
		}

		[Sql.Expression("PersonID", IsPure = true, ServerSideOnly = true)]
		static int PureRandom() => throw new ServerSideOnlyException(nameof(PureRandom));

		[Sql.Expression("PersonID", IsPure = false, ServerSideOnly = true)]
		static int ImpureRandom() => throw new ServerSideOnlyException(nameof(ImpureRandom));

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5166")]
		public void PureExpressionDetection([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataConnection(context);

			_ = db.Person
				.Select(s => new { Entity = s, Random = (double)PureRandom() })
				.OrderByDescending(s => s.Random)
				.Take(10)
				.ToList();

			Assert.That(db.LastQuery, Does.Not.Contain("ORDER"));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5166")]
		public void ImpureExpressionDetection([IncludeDataSources(TestProvName.AllSqlServer)] string context)
		{
			using var db = GetDataConnection(context);

			_ = db.Person
				.Select(s => new { Entity = s, Random = (double)ImpureRandom() })
				.OrderByDescending(s => s.Random)
				.Take(10)
				.ToList();

			Assert.That(db.LastQuery, Does.Contain("ORDER"));
		}

		[LinqToDB.Sql.ExpressionAttribute("{0} = ANY({1})", ServerSideOnly = true, IsPredicate = true)]
		static bool IsAnyOf1<T>(T left, IReadOnlyList<T> right) => throw new ServerSideOnlyException(nameof(IsAnyOf1));

		[LinqToDB.Sql.ExpressionAttribute("{0} = ANY({1})", ServerSideOnly = true, IsPredicate = true)]
		static bool IsAnyOf2<T>(T left, T[] right) => throw new ServerSideOnlyException(nameof(IsAnyOf2));

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5244")]
		public void CollectionParameterTranslation_IReadOnlyList([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			IReadOnlyList<int> ids = [10, 20];

			db.Person.Where(p => IsAnyOf1(p.ID, ids)).Delete();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5244")]
		public void CollectionParameterTranslation_Array([IncludeDataSources(true, TestProvName.AllPostgreSQL)] string context)
		{
			using var db = GetDataContext(context);
			int[] ids = [10, 20];

			db.Person.Where(p => IsAnyOf2(p.ID, ids)).Delete();
		}

		sealed class WarehouseTableDto
		{
			[PrimaryKey]
			public int Id { get; set; }
			public SomeEnum Value { get; set; }

			public static readonly WarehouseTableDto[] Data =
			[
				new WarehouseTableDto() { Id = 1, Value = SomeEnum.SomeValue | SomeEnum.SomeOtherValue | SomeEnum.FifthValue }
			];

			[Flags]
			public enum SomeEnum
			{
				SomeValue      = 1,
				SecondValue    = 2,
				SomeOtherValue = 4,
				FourthValue    = 8,
				FifthValue     = 16,
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5286")]
		public void MapInvertOperator([DataSources] string context)
		{
			using var db  = GetDataContext(context);
			using var tb  = db.CreateLocalTable(WarehouseTableDto.Data);

			var addMask = WarehouseTableDto.SomeEnum.SomeValue | WarehouseTableDto.SomeEnum.SecondValue;
			var removeMask = WarehouseTableDto.SomeEnum.SomeOtherValue | WarehouseTableDto.SomeEnum.FourthValue;

			tb
				.Set(w => w.Value, w => (w.Value | addMask) & ~removeMask)
				.Update();

			var record = tb.Single();

			Assert.That(record.Value, Is.EqualTo(addMask | WarehouseTableDto.SomeEnum.FifthValue));
		}

		[ActiveIssue(5994, Configurations = [TestProvName.AllDB2, TestProvName.AllSapHana], ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be within{0}0.0001d{0}of{0}1.1234d{1}but was",
			Details = "d + (double)ID drops the cast and the parameter is typed from the integer column, returning 1; measured on DB2 LUW and on CI: SAP HANA Native/ODBC.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5994")]
		// DB2 and SAP HANA: d + (double)column drops the cast and the parameter is typed from the integer column; SQLite is the control
		public void DoubleParameterPlusCastIntColumn([IncludeDataSources(true, TestProvName.AllDB2, TestProvName.AllSapHana, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			var d = 0.1234;

			var parameterFirst = db.Person
				.Where(p => p.ID == 1)
				.Select(p => Sql.AsSql(d + (double)p.ID))
				.Single();

			var columnFirst = db.Person
				.Where(p => p.ID == 1)
				.Select(p => Sql.AsSql((double)p.ID + d))
				.Single();

			using (Assert.EnterMultipleScope())
			{
				parameterFirst.ShouldBe(1.1234, 0.0001);
				columnFirst.ShouldBe(1.1234, 0.0001);
			}
		}

		#region Hand-built IndexExpression

		// The C# compiler never emits IndexExpression: values[0] lowers to BinaryExpression{ArrayIndex}, list[0] to
		// a get_Item call and grid[i, j] to an Array.Get call. Each test builds the IndexExpression by hand and runs
		// the compiler's shape for the same source beside it, so a difference is attributable to the node itself.

		static readonly PropertyInfo _listItem = typeof(List<int>).GetProperty("Item")!;

		static Expression<Func<Model.Person, bool>> IdEquals(Expression value)
		{
			var p = Expression.Parameter(typeof(Model.Person), "p");

			return Expression.Lambda<Func<Model.Person, bool>>(
				Expression.Equal(Expression.Field(p, nameof(Model.Person.ID)), value),
				p);
		}

		static void ShouldReadEachValue<TArg, TResult>(Func<TArg, IQueryable<TResult>> build, TArg first, TResult expectedFirst, TArg second, TResult expectedSecond)
		{
			build(first)
				.ToArray()
				.ShouldBe([expectedFirst]);

			build(second)
				.ToArray()
				.ShouldBe([expectedSecond]);
		}

		static void ShouldHitCacheOnRebuild<TArg>(Func<TArg, IQueryable<int>> build, TArg first, int expectedFirst, TArg second, int expectedSecond)
		{
			var query = build(first);

			query
				.ToArray()
				.ShouldBe([expectedFirst]);

			var missCount = query.GetCacheMissCount();

			build(second)
				.ToArray()
				.ShouldBe([expectedSecond]);

			query
				.GetCacheMissCount()
				.ShouldBe(missCount);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5879")]
		public void HandBuiltArrayAccess([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var ids = new[] { 2, 3 };

			Expression<Func<int[]>> captured = () => ids;

			db.Person
				.Where(IdEquals(Expression.ArrayAccess(captured.Body, Expression.Constant(0))))
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);

			db.Person
				.Where(p => p.ID == ids[0])
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5879")]
		[QueryCacheTest]
		public void HandBuiltArrayAccess_RebuiltTreeHitsCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> HandBuilt(int[] ids)
			{
				Expression<Func<int[]>> captured = () => ids;

				return db.Person
					.Where(IdEquals(Expression.ArrayAccess(captured.Body, Expression.Constant(0))))
					.Select(p => p.ID);
			}

			IQueryable<int> CompilerBuilt(int[] ids)
			{
				return db.Person
					.Where(p => p.ID == ids[0])
					.Select(p => p.ID);
			}

			ShouldHitCacheOnRebuild(CompilerBuilt, new[] { 2, 3 }, 2, new[] { 3, 4 }, 3);
			ShouldHitCacheOnRebuild(HandBuilt,     new[] { 2, 3 }, 2, new[] { 3, 4 }, 3);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5879")]
		[QueryCacheTest]
		public void HandBuiltIndexerProperty([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> HandBuilt(List<int> ids)
			{
				Expression<Func<List<int>>> captured = () => ids;

				return db.Person
					.Where(IdEquals(Expression.MakeIndex(captured.Body, _listItem, [Expression.Constant(0)])))
					.Select(p => p.ID);
			}

			IQueryable<int> CompilerBuilt(List<int> ids)
			{
				return db.Person
					.Where(p => p.ID == ids[0])
					.Select(p => p.ID);
			}

			ShouldHitCacheOnRebuild(CompilerBuilt, new List<int> { 2 }, 2, new List<int> { 3 }, 3);
			ShouldHitCacheOnRebuild(HandBuilt,     new List<int> { 2 }, 2, new List<int> { 3 }, 3);
		}

		// A collection held directly in a ConstantExpression has no compiler shape either, so the controls are the
		// hand-built get_Item and ArrayIndex forms. A list leaves the cache key and is read on reuse; an array stays in
		// the key and its element is inlined, so mutating it must invalidate the cached query.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5879")]
		[QueryCacheTest]
		public void HandBuiltIndexOverConstantCollection([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> IndexOverList(List<int> ids)
			{
				return db.Person
					.Where(IdEquals(Expression.MakeIndex(Expression.Constant(ids), _listItem, [Expression.Constant(0)])))
					.Select(p => p.ID);
			}

			IQueryable<int> GetItemOverList(List<int> ids)
			{
				return db.Person
					.Where(IdEquals(Expression.Call(Expression.Constant(ids), _listItem.GetGetMethod()!, Expression.Constant(0))))
					.Select(p => p.ID);
			}

			IQueryable<int> IndexOverArray(int[] ids)
			{
				return db.Person
					.Where(IdEquals(Expression.ArrayAccess(Expression.Constant(ids), Expression.Constant(0))))
					.Select(p => p.ID);
			}

			IQueryable<int> ArrayIndexOverArray(int[] ids)
			{
				return db.Person
					.Where(IdEquals(Expression.ArrayIndex(Expression.Constant(ids), Expression.Constant(0))))
					.Select(p => p.ID);
			}

			ShouldHitCacheOnRebuild(GetItemOverList, new List<int> { 2 }, 2, new List<int> { 3 }, 3);
			ShouldHitCacheOnRebuild(IndexOverList,   new List<int> { 2 }, 2, new List<int> { 3 }, 3);

			ShouldRebuildOnMutation(ArrayIndexOverArray);
			ShouldRebuildOnMutation(IndexOverArray);
		}

		static void ShouldRebuildOnMutation(Func<int[], IQueryable<int>> build)
		{
			var ids   = new[] { 2 };
			var query = build(ids);

			query
				.ToArray()
				.ShouldBe([2]);

			var missCount = query.GetCacheMissCount();

			ids[0] = 3;

			build(ids)
				.ToArray()
				.ShouldBe([3]);

			query
				.GetCacheMissCount()
				.ShouldBe(missCount + 1);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5879")]
		public void HandBuiltArrayAccessInProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<string> HandBuilt(string[] values)
			{
				Expression<Func<string[]>> captured = () => values;

				var person = Expression.Parameter(typeof(Model.Person), "p");

				var selector = Expression.Lambda<Func<Model.Person, string>>(
					Expression.ArrayAccess(captured.Body, Expression.Constant(0)),
					person);

				return db.Person
					.Where(p => p.ID == 1)
					.Select(selector);
			}

			IQueryable<string> CompilerBuilt(string[] values)
			{
				return db.Person
					.Where(p => p.ID == 1)
					.Select(p => values[0]);
			}

			ShouldReadEachValue(CompilerBuilt, new[] { "a" }, "a", new[] { "b" }, "b");
			ShouldReadEachValue(HandBuilt,     new[] { "a" }, "a", new[] { "b" }, "b");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5879")]
		public void HandBuiltMultiDimArrayAccess([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var grid = new[,] { { 1, 2 }, { 3, 4 } };

			Expression<Func<int[,]>> captured = () => grid;

			db.Person
				.Where(IdEquals(Expression.ArrayAccess(captured.Body, Expression.Constant(1), Expression.Constant(0))))
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([3]);

			db.Person
				.Where(p => p.ID == grid[1, 0])
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([3]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5879")]
		public void HandBuiltArrayAccessCompiledQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var ids = new[] { 2, 3 };

			Expression<Func<Model.ITestDataContext, IQueryable<int>>> compilerBuilt = dc => dc.Person
				.Where(p => p.ID == ids[0])
				.Select(p => p.ID);

			var handBuilt = (Expression<Func<Model.ITestDataContext, IQueryable<int>>>)new ArrayIndexToArrayAccess().Visit(compilerBuilt);

			foreach (var query in new[] { CompiledQuery.Compile(compilerBuilt), CompiledQuery.Compile(handBuilt) })
			{
				ids[0] = 2;

				query(db)
					.ToArray()
					.ShouldBe([2]);

				ids[0] = 3;

				query(db)
					.ToArray()
					.ShouldBe([3]);
			}
		}

		// The branches of a conditional whose test becomes a subquery have to be exposed as well (#6138, #6727).
		// The gap was in expression processing ahead of any provider code, so one provider family (SQLite) is enough.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6138")]
		public void HandBuiltArrayAccessInUnvisitedConditionalBranch([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var closureQuery = db.Person;

			IQueryable<string> HandBuilt(string[] values)
			{
				Expression<Func<string[]>> captured = () => values;
				Expression<Func<bool>>     test     = () => closureQuery.Any();

				var person = Expression.Parameter(typeof(Model.Person), "p");

				var selector = Expression.Lambda<Func<Model.Person, string>>(
					Expression.Condition(test.Body, Expression.ArrayAccess(captured.Body, Expression.Constant(0)), Expression.Constant("x")),
					person);

				return db.Person
					.Where(p => p.ID == 1)
					.Select(selector);
			}

			IQueryable<string> CompilerBuilt(string[] values)
			{
				return db.Person
					.Where(p => p.ID == 1)
					.Select(p => closureQuery.Any() ? values[0] : "x");
			}

			ShouldReadEachValue(CompilerBuilt, new[] { "a" }, "a", new[] { "b" }, "b");
			ShouldReadEachValue(HandBuilt,     new[] { "a" }, "a", new[] { "b" }, "b");
		}

		// The gap is in expression processing ahead of any provider code, so one provider family is enough.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6138")]
		public void HandBuiltArrayAccessInUnvisitedConditionalBranch_Where([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var closureQuery = db.Person;

			IQueryable<int> HandBuilt(int[] ids)
			{
				Expression<Func<int[]>> captured = () => ids;
				Expression<Func<bool>>  test     = () => closureQuery.Any();

				var value = Expression.Condition(test.Body, Expression.ArrayAccess(captured.Body, Expression.Constant(0)), Expression.Constant(0));

				return db.Person
					.Where(IdEquals(value))
					.Select(p => p.ID);
			}

			IQueryable<int> CompilerBuilt(int[] ids)
			{
				return db.Person
					.Where(p => p.ID == (closureQuery.Any() ? ids[0] : 0))
					.Select(p => p.ID);
			}

			ShouldReadEachValue(CompilerBuilt, new[] { 2 }, 2, new[] { 3 }, 3);
			ShouldReadEachValue(HandBuilt,     new[] { 2 }, 2, new[] { 3 }, 3);

			HandBuilt(new[] { 2 })
				.ToSqlQuery()
				.Parameters
				.Select(p => p.Name)
				.ShouldBe(["ids"]);
		}

		// The test only reads the data context; the captured query in a branch still belongs to the statement.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalOverContextMemberRunsOneCommand([DataSources(false)] string context)
		{
			var queries = new SaveQueriesInterceptor();

			using var db = GetDataContext(context, o => o.UseInterceptor(queries));

			var persons = db.Person;

			queries.Queries.Clear();

			db.Person
				.Where(p => p.ID == (db.InlineParameters ? 0 : persons.Count(q => q.ID == 1)))
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([1]);

			queries.Queries.ShouldHaveSingleItem();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalSequenceOverContextMember([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var first  = db.Person.Where(p => p.ID == 1);
			var second = db.Person.Where(p => p.ID == 2);
			var ids    = new List<int> { 2 };

			foreach (var inline in new[] { false, true, false })
			{
				db.InlineParameters = inline;

				db.Person
					.Where(p => (db.InlineParameters ? first : second).Select(q => q.ID).Contains(p.ID))
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([inline ? 1 : 2]);

				db.Person
					.Where(p => p.ID == (db.InlineParameters ? first : second).Count(q => q.ID == 1) + 1)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([inline ? 2 : 1]);

				(
					from p in db.Person
					from q in db.InlineParameters ? first : second
					where p.ID == q.ID
					select p.ID
				)
					.ToArray()
					.ShouldBe([inline ? 1 : 2]);

				// a query and a list
				db.Person
					.Where(p => (db.InlineParameters ? first.Select(q => q.ID).AsEnumerable() : ids).Contains(p.ID))
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([inline ? 1 : 2]);
			}
		}

		[ExpressionMethod(nameof(IsServerYearAfterImpl))]
		static bool IsServerYearAfter(int year) => throw new InvalidOperationException("The C# body must not run.");

		static Expression<Func<int, bool>> IsServerYearAfterImpl() => year => Sql.CurrentTimestamp.Year > year;

		// One provider: the branch is chosen, or refused, before any SQL is built.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalSequenceOverExpressionMethod([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var first  = db.Person.Where(p => p.ID == 1);
			var second = db.Person.Where(p => p.ID == 2);

			Assert.That(
				() => db.Person
					.Where(p => (IsServerYearAfter(2000) ? first : second).Select(q => q.ID).Contains(p.ID))
					.Select(p => p.ID)
					.ToArray(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));

			db.Person
				.Where(p => p.ID == (IsServerYearAfter(2000) ? 1 : 2))
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([1]);
		}

		sealed class BranchConnection(DataOptions options) : DataConnection(options)
		{
			public BranchConnection(string context, MappingSchema? mappingSchema = null)
				: this(CreateOptions(context, mappingSchema))
			{
			}

			static DataOptions CreateOptions(string context, MappingSchema? mappingSchema)
			{
				var options = new DataOptions()
					.UseConfiguration(context);

				return mappingSchema == null ? options : options.UseMappingSchema(mappingSchema);
			}

			public bool UseFirst { get; set; }

			public bool GetUseFirst() => UseFirst;
		}

		// One provider: the flag is read before any SQL is built.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalSequenceOverContextMember_OtherReads([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = new BranchConnection(context);

			var persons = db.GetTable<Model.Person>();
			var first   = persons.Where(p => p.ID == 1);
			var second  = persons.Where(p => p.ID == 2);
			var list    = new List<int> { 1 };

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst = useFirst;

				db.GetTable<Model.Person>()
					.Where(p => (db.UseFirst && list.AsQueryable().Any() ? first : second).Select(q => q.ID).Contains(p.ID))
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				db.GetTable<Model.Person>()
					.Where(p => (db.GetUseFirst() ? first : second).Select(q => q.ID).Contains(p.ID))
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);
			}
		}

		// One provider: the branch is chosen before any SQL is built.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalQueryOverContextItself([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = new BranchConnection(context);
			using var other = new BranchConnection(context);

			var persons = db.GetTable<Model.Person>();
			var first   = persons.Where(p => p.ID == 1);
			var second  = persons.Where(p => p.ID == 2);

			foreach (var useFirst in new[] { true, false, true })
			{
				var optional = useFirst ? other : null;

				db.UseFirst = useFirst;

				persons
					.Where(p => (optional != null ? first : second).Select(q => q.ID).Contains(p.ID))
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				persons
					.Where(p => p.ID == (optional == null ? first : second).Count(q => q.ID == 1) + 1)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				persons
					.Where(p => ((IDataContext)db is BranchConnection && db.UseFirst ? first : second).Select(q => q.ID).Contains(p.ID))
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				persons
					.Where(p => p.ID == Math.Abs(optional != null ? persons.Count(q => q.ID == 1) : 2))
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);
			}
		}

		[ExpressionMethod(nameof(PersonIdsImpl))]
		static IEnumerable<int> PersonIds(IDataContext db, int id) => throw new InvalidOperationException("The C# body must not run.");

		static Expression<Func<IDataContext, int, IEnumerable<int>>> PersonIdsImpl() => (db, id) => db
			.GetTable<Model.Person>()
			.Where(p => p.ID == id)
			.Select(p => p.ID);

		[ExpressionMethod(nameof(IsFirstUsedImpl))]
		static bool IsFirstUsed(BranchConnection connection) => throw new InvalidOperationException("The C# body must not run.");

		[ExpressionMethod(nameof(IsFirstUsedImpl))]
		static bool IsFirstUsed() => throw new InvalidOperationException("The C# body must not run.");

		static Expression<Func<BranchConnection, bool>> IsFirstUsedImpl() => connection => connection.UseFirst;

		// One provider: the branch is chosen before any SQL is built.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalQueryOverContextMember_ExpressionMethod([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = new BranchConnection(context);

			var persons = db.GetTable<Model.Person>();
			var first   = persons.Where(p => p.ID == 1);
			var second  = persons.Where(p => p.ID == 2);

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst = useFirst;

				// the branches become queries when they are expanded
				persons
					.Where(p => (db.UseFirst ? PersonIds(db, 1) : PersonIds(db, 2)).Contains(p.ID))
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				persons
					.Where(p => (IsFirstUsed(db) ? first : second).Select(q => q.ID).Contains(p.ID))
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				persons
					.Where(p => (IsFirstUsed() ? first : second).Select(q => q.ID).Contains(p.ID))
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				persons
					.Where(p => p.ID == (IsFirstUsed(db) ? persons.Count(q => q.ID == 1) : 2))
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);
			}
		}

		// One provider: the branch is chosen before any SQL is built.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalRowOverContextMember([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = new BranchConnection(context);

			var persons = db.GetTable<Model.Person>();
			var first   = persons.Where(p => p.ID == 1);
			var second  = persons.Where(p => p.ID == 2);

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst = useFirst;

				// the branch that is not taken cannot be read
				var missing = useFirst ? null : new { Query = second };

				persons
					.Where(p => p.ID == (db.UseFirst
						? first.First()
						: second.First()).ID)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				persons
					.Where(p => p.ID == (db.UseFirst
						? first.First()
						: missing!.Query.First()).ID)
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalQueryOverContextMember_Projection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var first = db.Person
				.Where(p => p.ID == 1)
				.Select(p => p.ID);

			var second = db.Person
				.Where(p => p.ID == 2)
				.Select(p => p.ID);

			foreach (var inline in new[] { false, true, false })
			{
				db.InlineParameters = inline;

				var row = db.Person
					.Where(p => p.ID == 3)
					.Select(p => new
					{
						p.ID,
						Chosen = (db.InlineParameters ? first : second)
							.ToList(),
						Optional = db.InlineParameters
							? null
							: second.ToList(),
					})
					.Single();

				row.ID.ShouldBe(3);
				row.Chosen.ShouldBe([inline ? 1 : 2]);
				row.Optional.ShouldBe(inline ? null : [2]);
			}
		}

		// The flag of the test above is part of the query-cache key by itself, UseFirst is not.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalQueryOverContextMember_ReusedProjection([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool disableCache)
		{
			using var db = new BranchConnection(new DataOptions()
				.UseConfiguration(context)
				.UseDisableQueryCache(disableCache));

			var persons = db.GetTable<Model.Person>();
			var first   = persons.Where(p => p.ID == 1);
			var second  = persons.Where(p => p.ID == 2);

			var reused = persons
				.Where(p => p.ID == 3)
				.Select(p => (db.UseFirst ? first : second)
					.Select(q => q.ID)
					.ToList());

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst = useFirst;

				reused
					.Single()
					.ShouldBe([useFirst ? 1 : 2]);
			}
		}

		// One provider: the test is about which conditionals are decided before any SQL is built.
		[QueryCacheTest]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalOverContextMember_WithoutQueryKeepsOneCachedQuery([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			using var db = new BranchConnection(context);

			db.UseFirst = true;

			var query = db
				.GetTable<Model.Person>()
				.Where(p => (db.UseFirst ? p.ID : 3 - p.ID) == 1)
				.Select(p => p.ID);

			query
				.ToArray()
				.ShouldBe([1]);

			var missCount = query.GetCacheMissCount();

			db.UseFirst = false;

			query
				.ToArray()
				.ShouldBe([2]);

			query
				.GetCacheMissCount()
				.ShouldBe(missCount);
		}

		// With the query cache disabled a reused IQueryable kept the branch of its first run.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalOverCapturedValue_ReusedQuery([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool disableCache)
		{
			using var db = GetDataContext(context, o => o.UseDisableQueryCache(disableCache));

			var useFirst = false;
			var first    = db.Person.Where(p => p.ID == 1);
			var second   = db.Person.Where(p => p.ID == 2);

			var reused = db.Person
				.Where(p => (useFirst ? first : second).Select(q => q.ID).Contains(p.ID))
				.Select(p => p.ID);

			foreach (var value in new[] { true, false, true })
			{
				useFirst = value;

				reused
					.ToArray()
					.ShouldBe([value ? 1 : 2]);
			}
		}

		// Unlike InlineParameters, UseFirst is not part of the query-cache key by itself: a chosen branch that reached a
		// cached query or stayed in a reused IQueryable would be repeated for the other value.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalSequenceOverContextMember_ReusedQuery([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool disableCache)
		{
			var queries = new SaveQueriesInterceptor();
			var options = new DataOptions()
				.UseConfiguration(context)
				.UseInterceptor(queries)
				.UseDisableQueryCache(disableCache);

			using var db    = new BranchConnection(options);
			using var other = new BranchConnection(options);

			var reused = Query(db);

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst    = useFirst;
				other.UseFirst = !useFirst;

				queries.Queries.Clear();

				reused
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				Query(db)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				Query(other)
					.ToArray()
					.ShouldBe([useFirst ? 2 : 1]);

				queries.Queries.Count.ShouldBe(3);
			}

			static IQueryable<int> Query(BranchConnection connection)
			{
				var persons = connection.GetTable<Model.Person>();
				var first   = persons.Where(p => p.ID == 1);
				var second  = persons.Where(p => p.ID == 2);

				return persons
					.Where(p => (connection.UseFirst ? first : second).Select(q => q.ID).Contains(p.ID))
					.Select(p => p.ID);
			}
		}

		// A filter is applied after the query-cache key is taken, so a choice between queries written in the filter is refused.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalSequenceOverContextMember_QueryFilter([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			BranchConnection captured = null!;

			var builder = new FluentMappingBuilder();

			builder
				.Entity<Model.Person>()
				.HasQueryFilter<BranchConnection>((p, connection) =>
					(captured.UseFirst
						? captured
							.GetTable<Model.Parent>()
							.Where(x => x.ParentID == 1)
						: captured
							.GetTable<Model.Parent>()
							.Where(x => x.ParentID == 2))
					.Select(x => x.ParentID)
					.Contains(p.ID))
				.Build();

			using var db = new BranchConnection(context, builder.MappingSchema);

			captured = db;

			foreach (var useFirst in new[] { true, false })
			{
				db.UseFirst = useFirst;

				Assert.That(
					() => db.GetTable<Model.Person>()
						.Select(p => p.ID)
						.ToArray(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
			}
		}

		// Captured queries are client values, so the filter reads the chosen one on each run.
		// One provider: the query is chosen before any SQL is built.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalSequenceOverContextMember_QueryFilterCapturedQueries([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			BranchConnection captured = null!;
			IQueryable<int>  first    = null!;
			IQueryable<int>  second   = null!;

			var builder = new FluentMappingBuilder();

			builder
				.Entity<Model.Person>()
				.HasQueryFilter<BranchConnection>((p, connection) => (captured.UseFirst ? first : second).Contains(p.ID))
				.Build();

			using var db = new BranchConnection(context, builder.MappingSchema);

			var parents = db.GetTable<Model.Parent>();

			captured = db;
			first    = parents
				.Where(x => x.ParentID == 1)
				.Select(x => x.ParentID);
			second   = parents
				.Where(x => x.ParentID == 2)
				.Select(x => x.ParentID);

			var reused = db
				.GetTable<Model.Person>()
				.Select(p => p.ID);

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst = useFirst;

				reused
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				db.GetTable<Model.Person>()
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);
			}
		}

		// As above, with a row instead of a sequence.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalRowOverContextMember_QueryFilter([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			BranchConnection         captured = null!;
			IQueryable<Model.Parent> first    = null!;
			IQueryable<Model.Parent> second   = null!;

			var builder = new FluentMappingBuilder();

			builder
				.Entity<Model.Person>()
				.HasQueryFilter<BranchConnection>((p, connection) => p.ID == (captured.UseFirst
					? first.First()
					: second.First()).ParentID)
				.Build();

			using var db = new BranchConnection(context, builder.MappingSchema);

			var parents = db.GetTable<Model.Parent>();

			captured = db;
			first    = parents.Where(x => x.ParentID == 1);
			second   = parents.Where(x => x.ParentID == 2);

			var reused = db
				.GetTable<Model.Person>()
				.Select(p => p.ID);

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst = useFirst;

				reused
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				db.GetTable<Model.Person>()
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);
			}
		}

		// The branches become queries only when they are expanded.
		[ExpressionMethod(nameof(ParentIdsImpl))]
		static IEnumerable<int> ParentIds(IDataContext db, int id) => db
			.GetTable<Model.Parent>()
			.Where(p => p.ParentID == id)
			.Select(p => p.ParentID);

		static Expression<Func<IDataContext, int, IEnumerable<int>>> ParentIdsImpl() => (db, id) => db
			.GetTable<Model.Parent>()
			.Where(p => p.ParentID == id)
			.Select(p => p.ParentID);

		// One provider, as above.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalQueryOverContextMember_ExpressionMethodQueryFilter([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			BranchConnection captured = null!;

			var builder = new FluentMappingBuilder();

			builder
				.Entity<Model.Person>()
				.HasQueryFilter<BranchConnection>((p, connection) => (captured.UseFirst ? ParentIds(captured, 1) : ParentIds(captured, 2))
					.Contains(p.ID))
				.Build();

			using var db = new BranchConnection(context, builder.MappingSchema);

			captured = db;

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst = useFirst;

				db.GetTable<Model.Person>()
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);
			}
		}

		// SQL has no form for a test that uses the context itself, so this value stays on the client.
		// One provider, as above.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalQueryOverContextItself_QueryFilter([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			BranchConnection         captured = null!;
			IQueryable<Model.Parent> first    = null!;

			var builder = new FluentMappingBuilder();

			builder
				.Entity<Model.Person>()
				.HasQueryFilter<BranchConnection>((p, connection) => p.ID == Math.Abs(captured != null && captured.UseFirst ? first.Count() : 2))
				.Build();

			using var db = new BranchConnection(context, builder.MappingSchema);

			captured = db;
			first    = db
				.GetTable<Model.Parent>()
				.Where(x => x.ParentID == 1);

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst = useFirst;

				db.GetTable<Model.Person>()
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);
			}
		}

		// SQL can choose between values, so a filter that does it needs no command of its own for a query in a branch.
		// One provider, as above.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalValueOverContextMember_QueryFilter([IncludeDataSources(ProviderName.SQLiteMS)] string context)
		{
			BranchConnection         captured = null!;
			IQueryable<Model.Parent> first    = null!;

			var queries = new SaveQueriesInterceptor();
			var builder = new FluentMappingBuilder();

			builder
				.Entity<Model.Person>()
				.HasQueryFilter<BranchConnection>((p, connection) => p.ID == (captured.UseFirst ? first.Count() : 2))
				.Build();

			using var db = new BranchConnection(new DataOptions()
				.UseConfiguration(context)
				.UseMappingSchema(builder.MappingSchema)
				.UseInterceptor(queries));

			captured = db;
			first    = db
				.GetTable<Model.Parent>()
				.Where(x => x.ParentID == 1);

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst = useFirst;

				queries.Queries.Clear();

				db.GetTable<Model.Person>()
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				queries.Queries.ShouldHaveSingleItem();
			}
		}

		// One provider: the flag is read before any SQL is built.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalOverContextMember_QueryFilter([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var builder = new FluentMappingBuilder();

			builder
				.Entity<Model.Person>()
				.HasQueryFilter<BranchConnection>((p, connection) => connection.UseFirst ? p.ID == 1 : p.ID == 2)
				.Build();

			using var db = new BranchConnection(context, builder.MappingSchema);

			var reused = db
				.GetTable<Model.Person>()
				.Select(p => p.ID);

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst = useFirst;

				reused
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);

				db.GetTable<Model.Person>()
					.Select(p => p.ID)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);
			}
		}

		// One provider: the flag is read before any SQL is built.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6727")]
		public void ConditionalOverContextMember_CompiledQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = new BranchConnection(context);

			var query = CompiledQuery.Compile((BranchConnection connection) => connection
				.GetTable<Model.Person>()
				.Where(p => p.ID == (connection.UseFirst ? 1 : 2))
				.Select(p => p.ID));

			foreach (var useFirst in new[] { true, false, true })
			{
				db.UseFirst = useFirst;

				query(db)
					.ToArray()
					.ShouldBe([useFirst ? 1 : 2]);
			}
		}

		// Parity with the compiler's get_Item call over an association, which may itself be untranslatable: whatever
		// the compiler-built form does, the hand-built one must do the same.
		// Eager-load path over Children; Access is excluded as for LoadWith12.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5879")]
		public void HandBuiltIndexerOverAssociation([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var parent       = Expression.Parameter(typeof(Model.Parent), "p");
			var firstChildId = Expression.Property(
				Expression.MakeIndex(
					Expression.Property(parent, nameof(Model.Parent.Children)),
					typeof(List<Model.Child>).GetProperty("Item"),
					[Expression.Constant(0)]),
				nameof(Model.Child.ChildID));

			ShouldBehaveTheSame(
				db.Parent
					.Where(p => p.ParentID == 1)
					.Select(Expression.Lambda<Func<Model.Parent, int>>(firstChildId, parent)),
				db.Parent
					.Where(p => p.ParentID == 1)
					.Select(p => p.Children[0].ChildID));

			ShouldBehaveTheSame(
				db.Parent
					.Where(Expression.Lambda<Func<Model.Parent, bool>>(Expression.Equal(firstChildId, Expression.Constant(11)), parent))
					.Select(p => p.ParentID),
				db.Parent
					.Where(p => p.Children[0].ChildID == 11)
					.Select(p => p.ParentID));
		}

		static void ShouldBehaveTheSame<T>(IQueryable<T> handBuilt, IQueryable<T> compilerBuilt)
		{
			T[]?       expected      = null;
			Exception? expectedError = null;

			try
			{
				expected = compilerBuilt.ToArray();
			}
			catch (Exception ex)
			{
				expectedError = ex;
			}

			if (expectedError == null)
			{
				handBuilt
					.ToArray()
					.ShouldBe(expected!, ignoreOrder: true);
			}
			else
			{
				var error = Shouldly.Should.Throw<Exception>(() => handBuilt.ToArray());

				error
					.GetType()
					.ShouldBe(expectedError.GetType());

				error.Message.ShouldBe(expectedError.Message);
			}
		}

		[ActiveIssue(6142, ErrorTypeName = "System.NotSupportedException", ErrorMessage = "Unhandled expression type: Switch",
			Details = "PathVisitor has no Switch case, so a hand-built SwitchExpression fails translation; measured on every local provider.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6142")]
		public void HandBuiltSwitchExpression([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var x = 1;
			var y = 3;

			Expression<Func<int>> capturedX = () => x;
			Expression<Func<int>> capturedY = () => y;

			var single = Expression.Switch(
				capturedX.Body,
				Expression.Constant(0),
				Expression.SwitchCase(Expression.Constant(2), Expression.Constant(1)));

			var multi = Expression.Switch(
				capturedY.Body,
				Expression.Constant(0),
				Expression.SwitchCase(Expression.Constant(2), Expression.Constant(1), Expression.Constant(3)));

			db.Person
				.Where(IdEquals(single))
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);

			db.Person
				.Where(IdEquals(multi))
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);

			db.Person
				.Where(p => p.ID == (x == 1 ? 2 : 0))
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);
		}

		sealed class ArrayIndexToArrayAccess : ExpressionVisitor
		{
			protected override Expression VisitBinary(BinaryExpression node)
			{
				return node.NodeType == ExpressionType.ArrayIndex
					? Expression.ArrayAccess(Visit(node.Left), Visit(node.Right))
					: base.VisitBinary(node);
			}
		}

		#endregion
	}
}
