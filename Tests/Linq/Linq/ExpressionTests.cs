using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Internal.SqlQuery;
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

		// A client-side condition evaluated while the query is built and then folded out of the SQL
		// (`true AND p.ID = 2` -> `p.ID = 2`) still decided the SQL. The cached query is reused only while that value is
		// the same.
		static readonly int[]          _foldedElements = [2];
		static readonly List<int>      _foldedList     = [1];
		static readonly FoldedSettings _foldedSettings = new() { Enabled = true };

		sealed class FoldedSettings
		{
			public bool Enabled;
		}

		sealed class FoldedHolder
		{
			public int Value { get; init; }
		}

		static readonly string[]        _foldedParts     = ["a"];
		static readonly FoldedText      _foldedText      = new() { Text = "a" };
		static readonly int[]           _foldedWrapped   = [2];
		static readonly FoldedWrapper   _foldedWrapper   = new(_foldedWrapped);
		static readonly FoldedReference _foldedReference = new();

		sealed class FoldedText
		{
			public string Text = "";

			public override string ToString() => Text;
		}

		readonly struct FoldedWrapper(int[] values)
		{
			public int First => values[0];
		}

		sealed class FoldedReference
		{
			public object? Value = new();
		}

		void AssertSeesMutation(
			string                                        context,
			Func<Model.ITestDataContext, IQueryable<int>> createQuery,
			int[]                                         before,
			int[]                                         after,
			Action                                        mutate,
			Action                                        restore)
		{
			using var db = GetDataContext(context);

			try
			{
				var query = createQuery(db);

				query
					.ToArray()
					.ShouldBe(before);

				var missCount = query.GetCacheMissCount();

				createQuery(db)
					.ToArray()
					.ShouldBe(before);

				query
					.GetCacheMissCount()
					.ShouldBe(missCount);

				mutate();

				createQuery(db)
					.ToArray()
					.ShouldBe(after);
			}
			finally
			{
				restore();
			}
		}

		// The key holds only the field, not the contents of the array.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedStaticArrayReadWholeSeesMutation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			AssertSeesMutation(
				context,
				db => db.Person
					.Where(p => string.Concat(_foldedParts) == "a" && p.ID == 2)
					.Select(p => p.ID),
				before:  [2],
				after:   [],
				mutate:  () => _foldedParts[0] = "b",
				restore: () => _foldedParts[0] = "a");
		}

#if !NETFRAMEWORK
		static readonly int[]             _foldedSegmented = [2];
		static readonly ArraySegment<int> _foldedSegment   = new(_foldedSegmented);

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedStaticSegmentElementSeesMutation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			AssertSeesMutation(
				context,
				db => db.Person
					.Where(p => _foldedSegment[0] > 0 && p.ID == 2)
					.Select(p => p.ID),
				before:  [2],
				after:   [],
				mutate:  () => _foldedSegmented[0] = 0,
				restore: () => _foldedSegmented[0] = 2);
		}
#endif

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedStaticObjectToStringSeesMutation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			AssertSeesMutation(
				context,
				db => db.Person
					.Where(p => _foldedText.ToString() == "a" && p.ID == 2)
					.Select(p => p.ID),
				before:  [2],
				after:   [],
				mutate:  () => _foldedText.Text = "b",
				restore: () => _foldedText.Text = "a");
		}

		// A struct property can read state that the struct references.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedStaticStructPropertySeesMutation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			AssertSeesMutation(
				context,
				db => db.Person
					.Where(p => _foldedWrapper.First > 0 && p.ID == 2)
					.Select(p => p.ID),
				before:  [2],
				after:   [],
				mutate:  () => _foldedWrapped[0] = 0,
				restore: () => _foldedWrapped[0] = 2);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedStaticMutableReferenceNullTestSeesMutation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			AssertSeesMutation(
				context,
				db => db.Person
					.Where(p => _foldedReference.Value == null && p.ID == 2)
					.Select(p => p.ID),
				before:  [],
				after:   [2],
				mutate:  () => _foldedReference.Value = null,
				restore: () => _foldedReference.Value = new());
		}

		// A Skip literal is a parameter, while the same hand-built constant also decides a fold; the fold is compared,
		// so a Skip value with the same fold reuses the query and one that changes the fold rebuilds it.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedConstantBesideSkipParameter([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int value)
			{
				var p    = Expression.Parameter(typeof(Model.Person), "p");
				var c    = Expression.Constant(value);
				var body = Expression.OrElse(
					Expression.GreaterThan(c, Expression.Constant(0)),
					Expression.Equal(Expression.PropertyOrField(p, nameof(Model.Person.ID)), Expression.Constant(2)));

				var ordered = db.Person.OrderBy(x => x.ID);

				var where = Expression.Call(
					typeof(Queryable),
					nameof(Queryable.Where),
					[typeof(Model.Person)],
					ordered.Expression,
					Expression.Quote(Expression.Lambda<Func<Model.Person, bool>>(body, p)));

				var skip = Expression.Call(typeof(Queryable), nameof(Queryable.Skip), [typeof(Model.Person)], where, c);

				return ordered.Provider
					.CreateQuery<Model.Person>(skip)
					.Select(x => x.ID);
			}

			var query = Query(1);

			query
				.ToArray()
				.ShouldBe([2, 3, 4]);

			var missCount = query.GetCacheMissCount();

			Query(2)
				.ToArray()
				.ShouldBe([3, 4]);

			query
				.GetCacheMissCount()
				.ShouldBe(missCount);

			Query(0)
				.ToArray()
				.ShouldBe([2]);
		}

		sealed class FoldedFlagConverter() : ValueConverter<bool, string>(v => v ? "Y" : "N", p => p == "Y", false);

		sealed class FoldedLevelConverter() : ValueConverter<int, int>(v => v + 10, p => p - 10, false);

		[Table]
		sealed class FoldedFlagRow
		{
			[PrimaryKey] public int Id { get; set; }

			[Column(DataType = DataType.VarChar, Length = 1), ValueConverter(ConverterType = typeof(FoldedFlagConverter))]
			public bool Active { get; set; }

			[Column, ValueConverter(ConverterType = typeof(FoldedLevelConverter))]
			public int Level { get; set; }

			[Column]
			public bool Plain { get; set; }

			[Column]
			public string Short { get; set; } = "a";

			[Column]
			public string Long { get; set; } = "bb";

			[Association(QueryExpressionMethod = nameof(SameExpr), CanBeNull = true)]
			public FoldedFlagRow? Same(bool flag) => throw new ServerSideOnlyException(nameof(Same));

			static Expression<Func<FoldedFlagRow, bool, IDataContext, IQueryable<FoldedFlagRow>>> SameExpr() =>
				(row, flag, db) => db
					.GetTable<FoldedFlagRow>()
					.Where(r => r.Id == row.Id && flag && r.Active == flag);

			public static readonly FoldedFlagRow[] Data =
			[
				new() { Id = 1, Active = false, Plain = false, Level = 1 },
				new() { Id = 2, Active = true,  Plain = true,  Level = 2 },
			];
		}

		[ExpressionMethod(nameof(FlagBeforeColumnExpr))]
		static bool FlagBeforeColumn(FoldedFlagRow row, bool flag) => throw new ServerSideOnlyException(nameof(FlagBeforeColumn));

		static Expression<Func<FoldedFlagRow, bool, bool>> FlagBeforeColumnExpr() => (row, flag) => flag && row.Active == flag;

		[ExpressionMethod(nameof(FlagAfterColumnExpr))]
		static bool FlagAfterColumn(FoldedFlagRow row, bool flag) => throw new ServerSideOnlyException(nameof(FlagAfterColumn));

		static Expression<Func<FoldedFlagRow, bool, bool>> FlagAfterColumnExpr() => (row, flag) => row.Active == flag && flag;

		[ExpressionMethod(nameof(FlagInBothColumnsExpr))]
		static bool FlagInBothColumns(FoldedFlagRow row, bool flag) => throw new ServerSideOnlyException(nameof(FlagInBothColumns));

		static Expression<Func<FoldedFlagRow, bool, bool>> FlagInBothColumnsExpr() => (row, flag) => row.Plain == flag && row.Active == flag;

		[ExpressionMethod(nameof(FlagInProjectionExpr))]
		static int FlagInProjection(FoldedFlagRow row, bool flag) => throw new ServerSideOnlyException(nameof(FlagInProjection));

		static Expression<Func<FoldedFlagRow, bool, int>> FlagInProjectionExpr() =>
			(row, flag) => flag && row.Active == flag ? 1 : 3;

		[ExpressionMethod(nameof(FlagInMemberExpr))]
		static bool FlagInMember(FoldedFlagRow row, bool flag) => throw new ServerSideOnlyException(nameof(FlagInMember));

		static Expression<Func<FoldedFlagRow, bool, bool>> FlagInMemberExpr() =>
			(row, flag) => (flag && row.Id > 0 ? row.Short : row.Long).Length == 1 && row.Active == flag;

		[ExpressionMethod(nameof(FlagInMethodCallExpr))]
		static bool FlagInMethodCall(FoldedFlagRow row, bool flag) => throw new ServerSideOnlyException(nameof(FlagInMethodCall));

		static Expression<Func<FoldedFlagRow, bool, bool>> FlagInMethodCallExpr() =>
			(row, flag) => (flag && row.Id > 0 ? row.Short : row.Long)
				.ToUpper() == "A" && row.Active == flag;

		[Sql.Expression("lower({0})", ServerSideOnly = true)]
		static string MappedLower(string value) => throw new ServerSideOnlyException(nameof(MappedLower));

		[ExpressionMethod(nameof(FlagInMappedFunctionExpr))]
		static bool FlagInMappedFunction(FoldedFlagRow row, bool flag) => throw new ServerSideOnlyException(nameof(FlagInMappedFunction));

		static Expression<Func<FoldedFlagRow, bool, bool>> FlagInMappedFunctionExpr() =>
			(row, flag) => MappedLower(flag && row.Id > 0 ? row.Short : row.Long) == "a" && row.Active == flag;

		public enum FoldedLiteralPlace { ComparedSubquery, ComparedAny, SubqueryColumn, LimitedColumn, CteColumn, UnionColumn, Member, MethodCall, MappedFunction, Association }

		// The comparison translates its operands twice, and the second time reads the stored translation of the first.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedLiteralInStoredTranslation([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] FoldedLiteralPlace place)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(FoldedFlagRow.Data);

			IQueryable<int> Query(bool flag)
			{
				return (place, flag) switch
				{
					(FoldedLiteralPlace.ComparedSubquery, true) => t
						.Where(p => t
							.Where(r => FlagBeforeColumn(r, true))
							.OrderBy(r => r.Id)
							.Select(r => r.Id)
							.FirstOrDefault() == p.Id)
						.Select(p => p.Id),
					(FoldedLiteralPlace.ComparedSubquery, false) => t
						.Where(p => t
							.Where(r => FlagBeforeColumn(r, false))
							.OrderBy(r => r.Id)
							.Select(r => r.Id)
							.FirstOrDefault() == p.Id)
						.Select(p => p.Id),
					(FoldedLiteralPlace.ComparedAny, true) => t
						.Where(p => p.Id == (t.Any(r => FlagBeforeColumn(r, true)) ? 2 : 5))
						.Select(p => p.Id),
					(FoldedLiteralPlace.ComparedAny, false) => t
						.Where(p => p.Id == (t.Any(r => FlagBeforeColumn(r, false)) ? 2 : 5))
						.Select(p => p.Id),
					(FoldedLiteralPlace.SubqueryColumn, true) => t
						.Select(r => new { r.Id, Value = FlagInProjection(r, true) })
						.Distinct()
						.Where(x => x.Value == 1)
						.Select(x => x.Id),
					(FoldedLiteralPlace.SubqueryColumn, false) => t
						.Select(r => new { r.Id, Value = FlagInProjection(r, false) })
						.Distinct()
						.Where(x => x.Value == 1)
						.Select(x => x.Id),
					(FoldedLiteralPlace.LimitedColumn, true) => t
						.OrderBy(r => r.Id)
						.Select(r => new { r.Id, Value = FlagInProjection(r, true) })
						.Take(5)
						.Where(x => x.Value == 1)
						.Select(x => x.Id),
					(FoldedLiteralPlace.CteColumn, true) => t
						.Select(r => new { r.Id, Value = FlagInProjection(r, true) })
						.AsCte()
						.Where(x => x.Value == 1)
						.Select(x => x.Id),
					(FoldedLiteralPlace.UnionColumn, true) => t
						.Select(r => new { r.Id, Value = FlagInProjection(r, true) })
						.Concat(t.Select(r => new { r.Id, Value = 0 }))
						.Where(x => x.Value == 1)
						.Select(x => x.Id),
					(FoldedLiteralPlace.LimitedColumn, false) => t
						.OrderBy(r => r.Id)
						.Select(r => new { r.Id, Value = FlagInProjection(r, false) })
						.Take(5)
						.Where(x => x.Value == 1)
						.Select(x => x.Id),
					(FoldedLiteralPlace.CteColumn, false) => t
						.Select(r => new { r.Id, Value = FlagInProjection(r, false) })
						.AsCte()
						.Where(x => x.Value == 1)
						.Select(x => x.Id),
					(FoldedLiteralPlace.UnionColumn, false) => t
						.Select(r => new { r.Id, Value = FlagInProjection(r, false) })
						.Concat(t.Select(r => new { r.Id, Value = 0 }))
						.Where(x => x.Value == 1)
						.Select(x => x.Id),
					(FoldedLiteralPlace.Member, true) => t
						.Where(r => FlagInMember(r, true))
						.Select(r => r.Id),
					(FoldedLiteralPlace.Member, false) => t
						.Where(r => FlagInMember(r, false))
						.Select(r => r.Id),
					(FoldedLiteralPlace.MethodCall, true) => t
						.Where(r => FlagInMethodCall(r, true))
						.Select(r => r.Id),
					(FoldedLiteralPlace.MethodCall, false) => t
						.Where(r => FlagInMethodCall(r, false))
						.Select(r => r.Id),
					(FoldedLiteralPlace.MappedFunction, true) => t
						.Where(r => FlagInMappedFunction(r, true))
						.Select(r => r.Id),
					(FoldedLiteralPlace.MappedFunction, false) => t
						.Where(r => FlagInMappedFunction(r, false))
						.Select(r => r.Id),
					(FoldedLiteralPlace.Association, true) => t
						.Where(r => r.Same(true)!.Id == r.Id)
						.Select(r => r.Id),
					(FoldedLiteralPlace.Association, false) => t
						.Where(r => r.Same(false)!.Id == r.Id)
						.Select(r => r.Id),
					_ => throw new InvalidOperationException(),
				};
			}

			Query(true)
				.ToArray()
				.ShouldBe([2]);

			Query(false)
				.ToArray()
				.ShouldBeEmpty();
		}

		// One literal is a parameter in one place, because of the value converter, and a folded condition in the other.
		// `FlagInBothColumns` is a control: the plain column keeps the literal in the SQL.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedLiteralBesideConvertedParameter([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(FoldedFlagRow.Data);

			int[] Before(bool flag)
			{
				return flag
					? t
						.Where(r => FlagBeforeColumn(r, true))
						.Select(r => r.Id)
						.ToArray()
					: t
						.Where(r => FlagBeforeColumn(r, false))
						.Select(r => r.Id)
						.ToArray();
			}

			int[] After(bool flag)
			{
				return flag
					? t
						.Where(r => FlagAfterColumn(r, true))
						.Select(r => r.Id)
						.ToArray()
					: t
						.Where(r => FlagAfterColumn(r, false))
						.Select(r => r.Id)
						.ToArray();
			}

			int[] Both(bool flag)
			{
				return flag
					? t
						.Where(r => FlagInBothColumns(r, true))
						.Select(r => r.Id)
						.ToArray()
					: t
						.Where(r => FlagInBothColumns(r, false))
						.Select(r => r.Id)
						.ToArray();
			}

			void CheckRows()
			{
				Before(true)
					.ShouldBe([2]);

				Before(false)
					.ShouldBeEmpty();

				After(true)
					.ShouldBe([2]);

				After(false)
					.ShouldBeEmpty();

				Both(true)
					.ShouldBe([2]);

				Both(false)
					.ShouldBe([1]);
			}

			CheckRows();

			var missCount = t
				.Select(r => r.Id)
				.GetCacheMissCount();

			CheckRows();

			t.Select(r => r.Id)
				.GetCacheMissCount()
				.ShouldBe(missCount);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void LiteralBesideConvertedColumnReusesQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(FoldedFlagRow.Data);

			var first = t
				.Where(r => 1 == r.Level)
				.Select(r => r.Id);

			first
				.ToArray()
				.ShouldBe([1]);

			var missCount = first.GetCacheMissCount();

			t.Where(r => 2 == r.Level)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([2]);

			first
				.GetCacheMissCount()
				.ShouldBe(missCount);

			t.Where(r => r.Level == 1)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			missCount = first.GetCacheMissCount();

			t.Where(r => r.Level == 2)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([2]);

			first
				.GetCacheMissCount()
				.ShouldBe(missCount);

			t.Where(r => (r.Id == 1 ? 1 : 5) == r.Level)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([1]);

			missCount = first.GetCacheMissCount();

			t.Where(r => (r.Id == 1 ? 7 : 2) == r.Level)
				.Select(r => r.Id)
				.ToArray()
				.ShouldBe([2]);

			first
				.GetCacheMissCount()
				.ShouldBe(missCount);
		}

		// The same constant object is the Skip count, which is a parameter, and a value in a condition that is folded.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedSharedConstantBesideSkipParameter([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int value)
			{
				var p    = Expression.Parameter(typeof(Model.Person), "p");
				var c    = Expression.Constant(value);
				var body = Expression.OrElse(
					Expression.GreaterThan(Expression.Call(typeof(Sql), nameof(Sql.AsSql), [typeof(int)], c), Expression.Constant(1)),
					Expression.Equal(Expression.PropertyOrField(p, nameof(Model.Person.ID)), Expression.Constant(4)));

				var where = db.Person
					.OrderBy(x => x.ID)
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p));

				return where.Provider
					.CreateQuery<Model.Person>(Expression.Call(typeof(Queryable), nameof(Queryable.Skip), [typeof(Model.Person)], where.Expression, c))
					.Select(x => x.ID);
			}

			Query(2)
				.ToArray()
				.ShouldBe([3, 4]);

			Query(0)
				.ToArray()
				.ShouldBe([4]);
		}

		static readonly decimal _foldedRate = 1.5m;

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedToStringSeesCulture([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query()
			{
				return db.Person
					.Where(p => _foldedRate.ToString() == "1.5" && p.ID == 2)
					.Select(p => p.ID);
			}

			using (new CultureRegion("en-US"))
			{
				Query()
					.ToArray()
					.ShouldBe([2]);
			}

			using (new CultureRegion("de-DE"))
			{
				Query()
					.ToArray()
					.ShouldBeEmpty();
			}
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedMethodCallSeesCulture([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query()
			{
				return db.Person
					.Where(p => _foldedRate.ToString().CompareTo("1.5") == 0 && p.ID == 2)
					.Select(p => p.ID);
			}

			using (new CultureRegion("en-US"))
			{
				Query()
					.ToArray()
					.ShouldBe([2]);
			}

			using (new CultureRegion("de-DE"))
			{
				Query()
					.ToArray()
					.ShouldBeEmpty();
			}
		}

		static          int         _currentLevel = 1;
		static readonly LevelReader _levelReader  = new(1);

		readonly struct LevelReader(int factor)
		{
			readonly int _factor = factor;

			public int Level => _currentLevel * _factor;
		}

		sealed class LevelSnapshot
		{
			public int Level { get; } = _currentLevel;
		}

		// On modern .NET both values are literals that the cache compares, so a changed one builds the query again.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedValueSeesStaticState([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool created)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query()
			{
				var persons = created
					? db.Person.Where(p => new LevelSnapshot().Level > 0 && p.ID == 2)
					: db.Person.Where(p => _levelReader.Level > 0 && p.ID == 2);

				return persons.Select(p => p.ID);
			}

			try
			{
				Query()
					.ToArray()
					.ShouldBe([2]);

				_currentLevel = 0;

				Query()
					.ToArray()
					.ShouldBeEmpty();
			}
			finally
			{
				_currentLevel = 1;
			}
		}

		// The compiler turns "x" + decimal into an Add node implemented by string.Concat.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedConcatSeesCulture([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query()
			{
				return db.Person
					.Where(p => ("x" + _foldedRate) == "x1.5" && p.ID == 2)
					.Select(p => p.ID);
			}

			using (new CultureRegion("en-US"))
			{
				Query()
					.ToArray()
					.ShouldBe([2]);
			}

			using (new CultureRegion("de-DE"))
			{
				Query()
					.ToArray()
					.ShouldBeEmpty();
			}
		}

		static Expression<Func<Model.Person, bool>> IdIsTwoWhen(Expression condition)
		{
			var p = Expression.Parameter(typeof(Model.Person), "p");

			return Expression.Lambda<Func<Model.Person, bool>>(
				Expression.AndAlso(
					condition,
					Expression.Equal(Expression.Field(p, nameof(Model.Person.ID)), Expression.Constant(2))),
				p);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedStaticArrayElementSeesMutation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			AssertSeesMutation(
				context,
				db => db.Person
					.Where(p => _foldedElements[0] > 0 && p.ID == 2)
					.Select(p => p.ID),
				before:  [2],
				after:   [],
				mutate:  () => _foldedElements[0] = 0,
				restore: () => _foldedElements[0] = 2);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedStaticFieldSeesMutation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			AssertSeesMutation(
				context,
				db => db.Person
					.Where(p => _foldedSettings.Enabled && p.ID == 2)
					.Select(p => p.ID),
				before:  [2],
				after:   [],
				mutate:  () => _foldedSettings.Enabled = false,
				restore: () => _foldedSettings.Enabled = true);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedStaticListCountSeesMutation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			AssertSeesMutation(
				context,
				db => db.Person
					.Where(p => _foldedList.Count > 0 && p.ID == 2)
					.Select(p => p.ID),
				before:  [2],
				after:   [],
				mutate:  _foldedList.Clear,
				restore: () => _foldedList.Add(1));
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedConstantMemberSeesNewInstance([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(FoldedHolder holder)
			{
				var condition = Expression.GreaterThan(
					Expression.Property(Expression.Constant(holder), nameof(FoldedHolder.Value)),
					Expression.Constant(0));

				return db.Person
					.Where(IdIsTwoWhen(condition))
					.Select(p => p.ID);
			}

			Query(new FoldedHolder { Value = 1 })
				.ToArray()
				.ShouldBe([2]);

			Query(new FoldedHolder { Value = 0 })
				.ToArray()
				.ShouldBeEmpty();
		}

		static IQueryable<int> FoldedElementQuery(Model.ITestDataContext db, int[] ids)
		{
			var condition = Expression.GreaterThan(
				Expression.ArrayIndex(Expression.Constant(ids), Expression.Constant(0)),
				Expression.Constant(0));

			return db.Person
				.Where(IdIsTwoWhen(condition))
				.Select(p => p.ID);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedConstantArrayElementSeesMutation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var ids   = new[] { 2 };
			var query = FoldedElementQuery(db, ids);

			query
				.ToArray()
				.ShouldBe([2]);

			ids[0] = 0;

			FoldedElementQuery(db, ids)
				.ToArray()
				.ShouldBeEmpty();
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedConstantArrayElementHitsOnEqualArray([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			ShouldHitCacheOnRebuild(ids => FoldedElementQuery(db, ids), new[] { 2 }, 2, new[] { 2 }, 2);
		}

		static IQueryable<int> FoldedElementsQuery(Model.ITestDataContext db, int[] ids)
		{
			var c = Expression.Constant(ids);

			// Two client items: the builder merges them into one condition that is not in the query tree.
			var condition = Expression.AndAlso(
				Expression.GreaterThan(Expression.ArrayIndex(c, Expression.Constant(0)), Expression.Constant(0)),
				Expression.GreaterThan(Expression.ArrayIndex(c, Expression.Constant(1)), Expression.Constant(0)));

			return db.Person
				.Where(IdIsTwoWhen(condition))
				.Select(p => p.ID);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedConstantArrayElementsSeeMutation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var ids   = new[] { 1, 2 };
			var query = FoldedElementsQuery(db, ids);

			query
				.ToArray()
				.ShouldBe([2]);

			ids[1] = 0;

			FoldedElementsQuery(db, ids)
				.ToArray()
				.ShouldBeEmpty();
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedConstantArrayElementsHitOnEqualArray([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			ShouldHitCacheOnRebuild(ids => FoldedElementsQuery(db, ids), new[] { 1, 2 }, 2, new[] { 1, 2 }, 2);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedConstantArrayElementBesideEqualArray([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			// Sql.AsSql keeps `folded[0] > 0` from being evaluated whole, so only the element reaches the SQL and is folded there.
			IQueryable<int> Query(int[] folded, int[] used)
			{
				var p = Expression.Parameter(typeof(Model.Person), "p");

				var predicate = Expression.Lambda<Func<Model.Person, bool>>(
					Expression.AndAlso(
						Expression.GreaterThan(
							Expression.Call(
								typeof(Sql).GetMethod(nameof(Sql.AsSql))!.MakeGenericMethod(typeof(int)),
								Expression.ArrayIndex(Expression.Constant(folded), Expression.Constant(0))),
							Expression.Constant(0)),
						Expression.Equal(
							Expression.Field(p, nameof(Model.Person.ID)),
							Expression.ArrayIndex(Expression.Constant(used), Expression.Constant(0)))),
					p);

				return db.Person
					.Where(predicate)
					.Select(p => p.ID);
			}

			var folded = new[] { 2 };
			var used   = new[] { 2 };

			Query(folded, used)
				.ToArray()
				.ShouldBe([2]);

			folded[0] = 0;

			Query(folded, used)
				.ToArray()
				.ShouldBeEmpty();
		}

		// The build never reads the value of a column that the query doesn't use, so changing it keeps the cached query.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void PrunedStaticFieldKeepsCachedQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query()
			{
				return db.Person
					.Select(p => new { p.ID, Flag = _foldedSettings.Enabled })
					.Select(x => x.ID)
					.Where(id => id == 2);
			}

			try
			{
				var query = Query();

				query
					.ToArray()
					.ShouldBe([2]);

				var missCount = query.GetCacheMissCount();

				_foldedSettings.Enabled = false;

				Query()
					.ToArray()
					.ShouldBe([2]);

				query
					.GetCacheMissCount()
					.ShouldBe(missCount);
			}
			finally
			{
				_foldedSettings.Enabled = true;
			}
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedConstantArrayNullCheckHitsOnEqualArray([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int[]? ids)
			{
				var condition = Expression.NotEqual(
					Expression.Constant(ids, typeof(int[])),
					Expression.Constant(null, typeof(int[])));

				return db.Person
					.Where(IdIsTwoWhen(condition))
					.Select(p => p.ID);
			}

			ShouldHitCacheOnRebuild(Query, new[] { 1, 2 }, 2, new[] { 1, 2 }, 2);

			Query(null)
				.ToArray()
				.ShouldBeEmpty();
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedConstantArrayLength([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int[] ids)
			{
				var condition = Expression.GreaterThan(
					Expression.ArrayLength(Expression.Constant(ids)),
					Expression.Constant(0));

				return db.Person
					.Where(IdIsTwoWhen(condition))
					.Select(p => p.ID);
			}

			ShouldHitCacheOnRebuild(Query, new[] { 1, 2 }, 2, new[] { 1, 2 }, 2);

			Query([])
				.ToArray()
				.ShouldBeEmpty();
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedScalarConstant([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int value)
			{
				var condition = Expression.GreaterThan(Expression.Constant(value), Expression.Constant(0));

				return db.Person
					.Where(IdIsTwoWhen(condition))
					.Select(p => p.ID);
			}

			var query = Query(5);

			query
				.ToArray()
				.ShouldBe([2]);

			var missCount = query.GetCacheMissCount();

			Query(-1)
				.ToArray()
				.ShouldBeEmpty();

			query
				.GetCacheMissCount()
				.ShouldBe(missCount + 1);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedScalarNullCheckKeepsConstantInKey([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(bool flag)
			{
				var p     = Expression.Parameter(typeof(Model.Person), "p");
				var c     = Expression.Constant(flag, typeof(bool?));
				var isOne = Expression.Equal(Expression.PropertyOrField(p, nameof(Model.Person.ID)), Expression.Constant(1));

				var body = Expression.OrElse(
					Expression.OrElse(
						Expression.Equal(c, Expression.Constant(null, typeof(bool?))),
						Expression.AndAlso(Expression.Property(c, nameof(Nullable<>.Value)), isOne)),
					Expression.AndAlso(Expression.Not(Expression.Property(c, nameof(Nullable<>.Value))), Expression.Not(isOne)));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			Query(false)
				.ToArray()
				.ShouldNotContain(1);

			Query(true)
				.ToArray()
				.ShouldBe([1]);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedScalarBesideSurvivingValueKeepsConstantInKey([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int? value)
			{
				var p  = Expression.Parameter(typeof(Model.Person), "p");
				var c  = Expression.Constant(value, typeof(int?));
				var id = Expression.PropertyOrField(p, nameof(Model.Person.ID));

				var body = Expression.OrElse(
					Expression.Equal(id, Expression.Coalesce(c, Expression.Constant(2))),
					Expression.AndAlso(Expression.Property(c, nameof(Nullable<>.HasValue)), Expression.Equal(id, Expression.Constant(3))));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			Query(2)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([2, 3]);

			Query(null)
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([2]);
		}

		sealed class BoolLiteralBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				builder.ResultExpression = new SqlValue(builder.GetValue<bool>(0));
			}
		}

		[Sql.Extension("", BuilderType = typeof(BoolLiteralBuilder), ServerSideOnly = true)]
		static bool BoolLiteral(bool value) => value;

		static readonly MethodInfo _boolLiteral = typeof(ExpressionTests).GetMethod(nameof(BoolLiteral), BindingFlags.NonPublic | BindingFlags.Static)!;

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedScalarBesideExtensionArgumentKeepsCompare([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(bool flag)
			{
				var p     = Expression.Parameter(typeof(Model.Person), "p");
				var c     = Expression.Constant(flag, typeof(bool?));
				var isOne = Expression.Equal(Expression.PropertyOrField(p, nameof(Model.Person.ID)), Expression.Constant(1));

				var body = Expression.AndAlso(
					Expression.Not(Expression.Call(_boolLiteral, Expression.Equal(c, Expression.Constant(null, typeof(bool?))))),
					Expression.OrElse(
						Expression.AndAlso(Expression.Property(c, nameof(Nullable<>.Value)), isOne),
						Expression.AndAlso(Expression.Not(Expression.Property(c, nameof(Nullable<>.Value))), Expression.Not(isOne))));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			Query(false)
				.ToArray()
				.ShouldNotContain(1);

			Query(true)
				.ToArray()
				.ShouldBe([1]);
		}

		sealed class MaxLiteralBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				builder.ResultExpression = new SqlValue(builder.GetValue<int[]>(0).Max());
			}
		}

		[Sql.Extension("", BuilderType = typeof(MaxLiteralBuilder), ServerSideOnly = true)]
		static int MaxLiteral(int[] values) => values.Max();

		static readonly MethodInfo _maxLiteral = typeof(ExpressionTests).GetMethod(nameof(MaxLiteral), BindingFlags.NonPublic | BindingFlags.Static)!;

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ConstantArrayElementBesideExtensionArgument([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool elementInSql)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int[] ids)
			{
				var p  = Expression.Parameter(typeof(Model.Person), "p");
				var c  = Expression.Constant(ids);
				var id = Expression.PropertyOrField(p, nameof(Model.Person.ID));

				var element = elementInSql
					? Expression.GreaterThanOrEqual(id, Expression.ArrayIndex(c, Expression.Constant(0)))
					: Expression.GreaterThan(Expression.ArrayIndex(c, Expression.Constant(0)), Expression.Constant(0));

				var body = Expression.AndAlso(element, Expression.Equal(id, Expression.Call(_maxLiteral, c)));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			ShouldHitCacheOnRebuild(Query, new[] { 1, 3 }, 3, new[] { 1, 3 }, 3);

			Query([1, 2])
				.ToArray()
				.ShouldBe([2]);

			// Changed in place: the cached query keeps a copy of the contents it was built from.
			var ids = new[] { 1, 4 };

			Query(ids)
				.ToArray()
				.ShouldBe([4]);

			ids[1] = 1;

			Query(ids)
				.ToArray()
				.ShouldBe([1]);
		}

		sealed class BinaryRow
		{
			[PrimaryKey] public int     Id    { get; set; }
			[Column]     public byte[]? Value { get; set; }
		}

		static readonly byte[] _staticBinary = [1];

		// The SQL holds the array's contents, the field always the same array.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void StaticBinaryLiteralSeesMutation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable<BinaryRow>([new() { Id = 1, Value = [1] }, new() { Id = 2, Value = [2] }]);

			IQueryable<int> Query()
			{
				return table
					.Where(r => r.Value == _staticBinary)
					.Select(r => r.Id);
			}

			try
			{
				var query = Query();

				query
					.ToArray()
					.ShouldBe([1]);

				var missCount = query.GetCacheMissCount();

				Query()
					.ToArray()
					.ShouldBe([1]);

				query
					.GetCacheMissCount()
					.ShouldBe(missCount);

				_staticBinary[0] = 2;

				Query()
					.ToArray()
					.ShouldBe([2]);
			}
			finally
			{
				_staticBinary[0] = 1;
			}
		}

		// The key must not follow the first array when the caller changes it: the query was built from the old contents.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ConstantArrayChangedInPlaceBesideEqualArray([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int[] ids)
			{
				var p  = Expression.Parameter(typeof(Model.Person), "p");
				var id = Expression.PropertyOrField(p, nameof(Model.Person.ID));

				var body = Expression.Equal(id, Expression.Call(_maxLiteral, Expression.Constant(ids)));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			var ids = new[] { 1, 2 };

			Query(ids)
				.ToArray()
				.ShouldBe([2]);

			ids[1] = 3;

			Query([1, 3])
				.ToArray()
				.ShouldBe([3]);
		}

		sealed class RowCountBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				builder.ResultExpression = new SqlValue(builder.GetValue<Array>(0).GetLength(0));
			}
		}

		[Sql.Extension("", BuilderType = typeof(RowCountBuilder), ServerSideOnly = true)]
		static int RowCount(Array values) => values.GetLength(0);

		static readonly MethodInfo _rowCount = typeof(ExpressionTests).GetMethod(nameof(RowCount), BindingFlags.NonPublic | BindingFlags.Static)!;

		// The same elements in another shape are another value.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ConstantArrayOfAnotherShape([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(Array values)
			{
				var p    = Expression.Parameter(typeof(Model.Person), "p");
				var body = Expression.Equal(
					Expression.PropertyOrField(p, nameof(Model.Person.ID)),
					Expression.Call(_rowCount, Expression.Constant(values, typeof(Array))));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			Query(new int[4])
				.ToArray()
				.ShouldBe([4]);

			Query(new int[2, 2])
				.ToArray()
				.ShouldBe([2]);

			Query(new int[1, 4])
				.ToArray()
				.ShouldBe([1]);
		}

		sealed class ElementTypeBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				builder.ResultExpression = new SqlValue(ElementType(builder.GetValue<Array>(0)));
			}
		}

		[Sql.Extension("", BuilderType = typeof(ElementTypeBuilder), ServerSideOnly = true)]
		static int ElementType(Array values) => values.GetType() == typeof(byte[]) ? 2 : 1;

		// The runtime lets an sbyte[] be read as a byte[], but they are different values.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void CapturedArrayOfAnotherElementType([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(Array values)
			{
				return db.Person
					.Where(p => p.ID == ElementType(values))
					.Select(p => p.ID);
			}

			Query(new sbyte[] { 1 })
				.ToArray()
				.ShouldBe([1]);

			Query(new byte[] { 1 })
				.ToArray()
				.ShouldBe([2]);
		}

		// Without items only the type tells the arrays apart.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ConstantEmptyArrayOfAnotherElementType([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			LiteralQuery(db, nameof(ElementType), Array.Empty<sbyte>(), typeof(Array))
				.ToArray()
				.ShouldBe([1]);

			LiteralQuery(db, nameof(ElementType), Array.Empty<byte>(), typeof(Array))
				.ToArray()
				.ShouldBe([2]);
		}

		sealed class LowerBoundBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				builder.ResultExpression = new SqlValue(builder.GetValue<Array>(0).GetLowerBound(0));
			}
		}

		[Sql.Extension("", BuilderType = typeof(LowerBoundBuilder), ServerSideOnly = true)]
		static int LowerBound(Array values) => values.GetLowerBound(0);

		// The same elements from another first index are another value.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ConstantArrayOfAnotherLowerBound([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			LiteralQuery(db, nameof(LowerBound), Array.CreateInstance(typeof(int), [2], [1]), typeof(Array))
				.ToArray()
				.ShouldBe([1]);

			LiteralQuery(db, nameof(LowerBound), Array.CreateInstance(typeof(int), [2], [3]), typeof(Array))
				.ToArray()
				.ShouldBe([3]);
		}

		static IQueryable<int> LiteralQuery(Model.ITestDataContext db, string method, object value, Type type)
		{
			var p    = Expression.Parameter(typeof(Model.Person), "p");
			var body = Expression.Equal(
				Expression.PropertyOrField(p, nameof(Model.Person.ID)),
				Expression.Call(typeof(ExpressionTests), method, null, Expression.Constant(value, type)));

			return db.Person
				.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
				.Select(p => p.ID);
		}

		// An array that the key can't copy whole still finds its own query.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void SameMultiDimensionalArrayHitsCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var values = new int[2, 2];
			var query  = LiteralQuery(db, nameof(RowCount), values, typeof(Array));

			query
				.ToArray()
				.ShouldBe([2]);

			var missCount = query.GetCacheMissCount();

			LiteralQuery(db, nameof(RowCount), values, typeof(Array))
				.ToArray()
				.ShouldBe([2]);

			query
				.GetCacheMissCount()
				.ShouldBe(missCount);
		}

		sealed class NestedMaxLiteralBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				builder.ResultExpression = new SqlValue(builder.GetValue<int[][]>(0).Max(v => v.Max()));
			}
		}

		[Sql.Extension("", BuilderType = typeof(NestedMaxLiteralBuilder), ServerSideOnly = true)]
		static int NestedMaxLiteral(int[][] values) => values.Max(v => v.Max());

		// A copy of the outer array still holds the caller's inner one.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ConstantNestedArrayChangedInPlace([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var inner = new[] { 1, 2 };

			LiteralQuery(db, nameof(NestedMaxLiteral), new[] { inner }, typeof(int[][]))
				.ToArray()
				.ShouldBe([2]);

			inner[1] = 3;

			LiteralQuery(db, nameof(NestedMaxLiteral), new[] { inner }, typeof(int[][]))
				.ToArray()
				.ShouldBe([3]);
		}

		sealed class ListMaxLiteralBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				builder.ResultExpression = new SqlValue(builder.GetValue<List<int>>(0).Max());
			}
		}

		[Sql.Extension("", BuilderType = typeof(ListMaxLiteralBuilder), ServerSideOnly = true)]
		static int ListMaxLiteral(List<int> values) => values.Max();

		// The key holds the caller's list, so an equal new one must not match it.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ScalarListChangedInPlaceBesideEqualList([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var ms = new MappingSchema();
			ms.SetScalarType(typeof(List<int>));

			using var db = GetDataContext(context, ms);

			var ids = new List<int> { 1, 3 };

			LiteralQuery(db, nameof(ListMaxLiteral), ids, typeof(List<int>))
				.ToArray()
				.ShouldBe([3]);

			ids[1] = 2;

			LiteralQuery(db, nameof(ListMaxLiteral), new List<int> { 1, 2 }, typeof(List<int>))
				.ToArray()
				.ShouldBe([2]);
		}

		sealed class ParameterLiteralBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				builder.ResultExpression = new SqlValue(
					builder.GetValue<DataParameter>(0).Value switch
					{
						byte[] bytes    => bytes[0],
						FoldedText text => int.Parse(text.Text, CultureInfo.InvariantCulture),
						var value       => (int)value!,
					});
			}
		}

		[Sql.Extension("", BuilderType = typeof(ParameterLiteralBuilder), ServerSideOnly = true)]
		static int ParameterLiteral(DataParameter parameter) => throw new ServerSideOnlyException(nameof(ParameterLiteral));

		public enum ParameterChange { SharedBytes, EqualBytes, SharedObject, ObjectToValue, SetValue, SetValueOfSame }

		// The recorded parameter must not follow the caller's one.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void DataParameterLiteralSeesMutation([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] ParameterChange change)
		{
			using var db = GetDataContext(context);

			int[] Query(DataParameter parameter)
			{
				return db.Person
					.Where(p => p.ID == ParameterLiteral(parameter))
					.Select(p => p.ID)
					.ToArray();
			}

			var bytes = new byte[] { 1 };
			var text  = new FoldedText { Text = "1" };
			var first = change switch
			{
				ParameterChange.SharedBytes or ParameterChange.EqualBytes => new DataParameter("p", bytes, DataType.VarBinary),
				ParameterChange.SharedObject                              => new DataParameter("p", text, DataType.Int32),
				ParameterChange.ObjectToValue                             => new DataParameter("p", text),
				_                                                         => new DataParameter("p", 1, DataType.Int32),
			};

			Query(first)
				.ShouldBe([1]);

			bytes[0]  = 2;
			text.Text = "2";

			if (change is ParameterChange.ObjectToValue or ParameterChange.SetValue or ParameterChange.SetValueOfSame)
				first.Value = 2;

			var second = change switch
			{
				ParameterChange.SharedBytes   => new DataParameter("p", bytes, DataType.VarBinary),
				ParameterChange.EqualBytes    => new DataParameter("p", new byte[] { 2 }, DataType.VarBinary),
				ParameterChange.SharedObject  => new DataParameter("p", text, DataType.Int32),
				ParameterChange.ObjectToValue => new DataParameter("p", 2),
				ParameterChange.SetValue      => new DataParameter("p", 2, DataType.Int32),
				_                             => first,
			};

			Query(second)
				.ShouldBe([2]);
		}

		// An equal new parameter finds the cached query, and so does the same one when its value can't be copied.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void DataParameterLiteralReusesQuery([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool copied)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(DataParameter parameter)
			{
				return db.Person
					.Where(p => p.ID == ParameterLiteral(parameter))
					.Select(p => p.ID);
			}

			var first  = copied ? new DataParameter("p", new byte[] { 1 }) : new DataParameter("p", new FoldedText { Text = "1" });
			var second = copied ? new DataParameter("p", new byte[] { 1 }) : first;
			var query  = Query(first);

			query
				.ToArray()
				.ShouldBe([1]);

			var missCount = query.GetCacheMissCount();

			Query(second)
				.ToArray()
				.ShouldBe([1]);

			query
				.GetCacheMissCount()
				.ShouldBe(missCount);
		}

		public enum ValueForm { DecimalScale, DoubleZeroSign, FloatZeroSign, DateTimeKind, DateTimeOffset }

		sealed class ValueFormBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				var argument = builder.GetValue<object>(0);

				builder.ResultExpression = new SqlValue(FormOf(argument is DataParameter parameter ? parameter.Value : ((Array)argument).GetValue(0)));
			}
		}

		[Sql.Extension("", BuilderType = typeof(ValueFormBuilder), ServerSideOnly = true)]
		static int ArrayForm(Array values) => FormOf(values.GetValue(0));

		[Sql.Extension("", BuilderType = typeof(ValueFormBuilder), ServerSideOnly = true)]
		static int ParameterForm(DataParameter parameter) => FormOf(parameter.Value);

		static int FormOf(object? value)
		{
			return value switch
			{
				decimal v        => (decimal.GetBits(v)[3] >> 16) & 0xFF,
				double v         => 1 / v > 0 ? 1 : 2,
				float v          => 1 / v > 0 ? 1 : 2,
				DateTime v       => (int)v.Kind,
				DateTimeOffset v => v.Offset.Hours,
				_                => 0,
			};
		}

		public enum ValueHolder { Array, NullableArray, Parameter }

		// The two values are equal for Equals, but they have different forms, and the query is built from the form.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void EqualValuesOfAnotherForm([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] ValueForm form, [Values] ValueHolder holder)
		{
			using var db = GetDataContext(context);

			Array Values<T>(T value)
				where T : struct
			{
				return holder == ValueHolder.NullableArray ? new T?[] { value } : new[] { value };
			}

			IQueryable<int> Query(bool second)
			{
				var values = form switch
				{
					ValueForm.DecimalScale   => Values(second ? 1.00m : 1.0m),
					ValueForm.DoubleZeroSign => Values(second ? -0.0 : 0.0),
					ValueForm.FloatZeroSign  => Values(second ? -0.0f : 0.0f),
					ValueForm.DateTimeKind   => Values(new DateTime(2020, 1, 1, 0, 0, 0, second ? DateTimeKind.Local : DateTimeKind.Utc)),
					_                        => Values(new DateTimeOffset(2020, 1, 1, second ? 2 : 1, 0, 0, TimeSpan.FromHours(second ? 2 : 1))),
				};

				if (holder != ValueHolder.Parameter)
					return LiteralQuery(db, nameof(ArrayForm), values, typeof(Array));

				var parameter = new DataParameter("p", values.GetValue(0));

				return db.Person
					.Where(p => p.ID == ParameterForm(parameter))
					.Select(p => p.ID);
			}

			Query(second: false)
				.ToArray()
				.ShouldBe([1]);

			var query = Query(second: true);

			query
				.ToArray()
				.ShouldBe([2]);

			var missCount = query.GetCacheMissCount();

			Query(second: true)
				.ToArray()
				.ShouldBe([2]);

			query
				.GetCacheMissCount()
				.ShouldBe(missCount);
		}

		[Sql.Extension("", BuilderType = typeof(MaxLiteralBuilder), ServerSideOnly = true)]
		static int DependentMaxLiteral([SqlQueryDependent] int[] values) => values.Max();

		static readonly MethodInfo _dependentMaxLiteral = typeof(ExpressionTests).GetMethod(nameof(DependentMaxLiteral), BindingFlags.NonPublic | BindingFlags.Static)!;

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ConstantArrayElementBesideDependentArgument([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool elementInSql)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int[] ids)
			{
				var p  = Expression.Parameter(typeof(Model.Person), "p");
				var c  = Expression.Constant(ids);
				var id = Expression.PropertyOrField(p, nameof(Model.Person.ID));

				var element = elementInSql
					? Expression.GreaterThanOrEqual(id, Expression.ArrayIndex(c, Expression.Constant(0)))
					: Expression.GreaterThan(Expression.ArrayIndex(c, Expression.Constant(0)), Expression.Constant(0));

				var body = Expression.AndAlso(element, Expression.Equal(id, Expression.Call(_dependentMaxLiteral, c)));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			Query([1, 3])
				.ToArray()
				.ShouldBe([3]);

			Query([1, 2])
				.ToArray()
				.ShouldBe([2]);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ConstantArrayElementBesideConvertedColumnHitsOnEqualArray([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(Model.Gender[] genders)
			{
				var p = Expression.Parameter(typeof(Model.Person), "p");

				var body = Expression.AndAlso(
					Expression.Equal(
						Expression.PropertyOrField(p, nameof(Model.Person.Gender)),
						Expression.ArrayIndex(Expression.Constant(genders), Expression.Constant(0))),
					Expression.Equal(Expression.PropertyOrField(p, nameof(Model.Person.ID)), Expression.Constant(1)));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			ShouldHitCacheOnRebuild(Query, new[] { Model.Gender.Male }, 1, new[] { Model.Gender.Male }, 1);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ExtensionArgumentsOverEqualArrays([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int[] a, int[] b)
			{
				var p  = Expression.Parameter(typeof(Model.Person), "p");
				var c1 = Expression.Constant(a);
				var c2 = Expression.Constant(b);
				var id = Expression.PropertyOrField(p, nameof(Model.Person.ID));

				var body = Expression.AndAlso(
					Expression.AndAlso(
						Expression.Equal(id, Expression.Call(_maxLiteral, c1)),
						Expression.Equal(id, Expression.Call(_maxLiteral, c2))),
					Expression.GreaterThan(Expression.ArrayIndex(c2, Expression.Constant(0)), Expression.Constant(0)));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			Query([1, 3], [1, 3])
				.ToArray()
				.ShouldBe([3]);

			Query([1, 3], [1, 2])
				.ToArray()
				.ShouldBeEmpty();
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedScalarListElement([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var ms = new MappingSchema();
			ms.SetScalarType(typeof(List<int>));

			using var db = GetDataContext(context, ms);

			db.MappingSchema
				.IsScalarType(typeof(List<int>))
				.ShouldBeTrue();

			IQueryable<int> Query(List<int> ids)
			{
				var condition = Expression.GreaterThan(
					Expression.MakeIndex(Expression.Constant(ids), _listItem, [Expression.Constant(0)]),
					Expression.Constant(0));

				return db.Person
					.Where(IdIsTwoWhen(condition))
					.Select(p => p.ID);
			}

			var ids = new List<int> { 2 };

			Query(ids)
				.ToArray()
				.ShouldBe([2]);

			ids[0] = 0;

			Query(ids)
				.ToArray()
				.ShouldBeEmpty();
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void QueryFilterFoldedElementBesideDependentArgument([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			var ids = new[] { 1, 3 };

			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<Model.Person>()
					// keyed per context: another invocation's schema would share this ID and its cached query (#6235)
					.HasQueryFilter(context, (q, _) =>
					{
						var p    = Expression.Parameter(typeof(Model.Person), "p");
						var c    = Expression.Constant(ids);
						var body = Expression.AndAlso(
							Expression.GreaterThan(Expression.ArrayIndex(c, Expression.Constant(0)), Expression.Constant(0)),
							Expression.Equal(
								Expression.PropertyOrField(p, nameof(Model.Person.ID)),
								Expression.Call(_dependentMaxLiteral, c)));

						return q.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p));
					})
				.Build();

			using var db = GetDataContext(context, ms);

			db.Person
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([3]);

			ids = [1, 2];

			db.Person
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedConstantArrayElementsOverSharedNode([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			static Expression Positive(Expression ids)
			{
				return Expression.GreaterThan(Expression.ArrayIndex(ids, Expression.Constant(0)), Expression.Constant(0));
			}

			IQueryable<int> Query(Expression first, Expression second)
			{
				return db.Person
					.Where(IdIsTwoWhen(Expression.AndAlso(Positive(first), Positive(second))))
					.Select(p => p.ID);
			}

			var shared = Expression.Constant(new[] { 2 });

			Query(shared, shared)
				.ToArray()
				.ShouldBe([2]);

			Query(Expression.Constant(new[] { 2 }), Expression.Constant(new[] { 0 }))
				.ToArray()
				.ShouldBeEmpty();
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ConstantArrayElementsOverSharedNode([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(Expression first, Expression second)
			{
				var p    = Expression.Parameter(typeof(Model.Person), "p");
				var id   = Expression.Field(p, nameof(Model.Person.ID));
				var body = Expression.OrElse(
					Expression.Equal(id, Expression.ArrayIndex(first,  Expression.Constant(0))),
					Expression.Equal(id, Expression.ArrayIndex(second, Expression.Constant(0))));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID)
					.OrderBy(id => id);
			}

			var shared = Expression.Constant(new[] { 2 });

			Query(shared, shared)
				.ToArray()
				.ShouldBe([2]);

			Query(Expression.Constant(new[] { 2 }), Expression.Constant(new[] { 3 }))
				.ToArray()
				.ShouldBe([2, 3]);
		}

		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void TrimOverEqualConstantCharArraysHitsCache([IncludeDataSources(true, TestProvName.AllSQLite)] string context, [Values] bool start)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(char[] chars)
			{
				var p    = Expression.Parameter(typeof(Model.Person), "p");
				var trim = typeof(string).GetMethod(start ? nameof(string.TrimStart) : nameof(string.TrimEnd), [typeof(char[])])!;
				var body = Expression.Equal(
					Expression.Call(Expression.PropertyOrField(p, nameof(Model.Person.FirstName)), trim, Expression.Constant(chars)),
					Expression.Constant("John"));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			ShouldHitCacheOnRebuild(Query, new[] { 'x', 'y' }, 1, new[] { 'x', 'y' }, 1);
		}

		// The second call reuses the translation of the first one while the arrays are equal.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void TrimsOverEqualArraysBesideElement([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(char[] a, char[] b)
			{
				var p    = Expression.Parameter(typeof(Model.Person), "p");
				var c1   = Expression.Constant(a);
				var c2   = Expression.Constant(b);
				var name = Expression.PropertyOrField(p, nameof(Model.Person.FirstName));
				var trim = typeof(string).GetMethod(nameof(string.TrimStart), [typeof(char[])])!;

				var body = Expression.AndAlso(
					Expression.AndAlso(
						Expression.Equal(Expression.Call(name, trim, c1), Expression.Constant("John")),
						Expression.Equal(Expression.Call(name, trim, c2), Expression.Constant("John"))),
					Expression.NotEqual(Expression.ArrayIndex(c2, Expression.Constant(0)), Expression.Constant('\0')));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			Query(['x'], ['x'])
				.ToArray()
				.ShouldBe([1]);

			Query(['x'], ['J'])
				.ToArray()
				.ShouldBeEmpty();
		}

		// As TrimsOverEqualArraysBesideElement, but the translation is reused one level up, for the Length of the call.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void TrimLengthsOverEqualArraysBesideElement([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(char[] a, char[] b)
			{
				var p    = Expression.Parameter(typeof(Model.Person), "p");
				var c1   = Expression.Constant(a);
				var c2   = Expression.Constant(b);
				var name = Expression.PropertyOrField(p, nameof(Model.Person.FirstName));
				var trim = typeof(string).GetMethod(nameof(string.TrimStart), [typeof(char[])])!;

				Expression TrimmedToFour(Expression chars)
				{
					return Expression.Equal(
						Expression.Property(Expression.Call(name, trim, chars), nameof(string.Length)),
						Expression.Constant(4));
				}

				var body = Expression.AndAlso(
					Expression.AndAlso(
						Expression.AndAlso(TrimmedToFour(c1), TrimmedToFour(c2)),
						Expression.NotEqual(Expression.ArrayIndex(c2, Expression.Constant(0)), Expression.Constant('\0'))),
					Expression.Equal(Expression.PropertyOrField(p, nameof(Model.Person.ID)), Expression.Constant(1)));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			Query(['x'], ['x'])
				.ToArray()
				.ShouldBe([1]);

			Query(['x'], ['J'])
				.ToArray()
				.ShouldBeEmpty();
		}

		// One constant in two IN lists is a parameter at both: other contents reuse the query.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void ContainsOverSharedConstantArray([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int[] ids)
			{
				var p  = Expression.Parameter(typeof(Model.Person), "p");
				var c  = Expression.Constant(ids);
				var id = Expression.PropertyOrField(p, nameof(Model.Person.ID));

				Expression In(Expression value)
				{
					return Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(int)], c, value);
				}

				var body = Expression.OrElse(In(id), In(Expression.Add(id, Expression.Constant(1))));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.OrderBy(p => p.ID)
					.Select(p => p.ID);
			}

			var query = Query([2]);

			query
				.ToArray()
				.ShouldBe([1, 2]);

			var missCount = query.GetCacheMissCount();

			Query([3])
				.ToArray()
				.ShouldBe([2, 3]);

			query
				.GetCacheMissCount()
				.ShouldBe(missCount);
		}

		sealed class PersonName(string? text)
		{
			public string? Text { get; } = text;
		}

		// The object is not in the key, and the null check is folded, so its value is not in the SQL either.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void FoldedObjectConstantNullCheck([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var ms = new MappingSchema();

			ms.SetValueToSqlConverter(typeof(PersonName), (sb, _, v) => sb.Append('\'').Append(((PersonName)v).Text).Append('\''));

			using var db = GetDataContext(context, ms);

			IQueryable<int> Query(PersonName? name)
			{
				var p     = Expression.Parameter(typeof(Model.Person), "p");
				var value = Expression.Call(typeof(Sql), nameof(Sql.AsSql), [typeof(PersonName)], Expression.Constant(name, typeof(PersonName)));
				var body  = Expression.AndAlso(
					Expression.Equal(value, Expression.Constant(null, typeof(PersonName))),
					Expression.Equal(Expression.PropertyOrField(p, nameof(Model.Person.ID)), Expression.Constant(2)));

				return db.Person
					.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p))
					.Select(p => p.ID);
			}

			Query(new PersonName("a"))
				.ToArray()
				.ShouldBeEmpty();

			Query(null)
				.ToArray()
				.ShouldBe([2]);
		}

		sealed class UnsignedKey
		{
			[PrimaryKey] public uint Id { get; set; }
		}

		// The conversion creates a new DataParameter on every evaluation, PostgreSQL has such ones for unsigned types.
		// Query-cache test: provider-independent.
		[Test]
		[QueryCacheTest]
		public void ConstantConvertedToDataParameterReusesQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var ms = new MappingSchema();

			ms.SetConvertExpression<uint, DataParameter>(v => new DataParameter(null, (long)v, DataType.Int64));

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable([new UnsignedKey { Id = 1 }, new UnsignedKey { Id = 2 }]);

			IQueryable<uint> Query() => table
				.Where(r => r.Id == 2u)
				.Select(r => r.Id);

			var query = Query();

			query
				.ToArray()
				.ShouldBe([2u]);

			var missCount = query.GetCacheMissCount();

			Query()
				.ToArray()
				.ShouldBe([2u]);

			query
				.GetCacheMissCount()
				.ShouldBe(missCount);
		}

		// ConstantArrayElementsOverSharedNode inside a query filter, which is a tree of its own in the cache key.
		// Query-cache test: provider-independent.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5843")]
		[QueryCacheTest]
		public void QueryFilterElementsOverSharedNode([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var first  = new[] { 2 };
			var second = first;

			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<Model.Person>()
					// keyed per context and test: another schema would share this ID and its cached query (#6235)
					.HasQueryFilter(context + nameof(QueryFilterElementsOverSharedNode), (q, _) =>
					{
						var p  = Expression.Parameter(typeof(Model.Person), "p");
						var c1 = Expression.Constant(first);
						var c2 = ReferenceEquals(first, second) ? c1 : Expression.Constant(second);
						var id = Expression.PropertyOrField(p, nameof(Model.Person.ID));

						var body = Expression.OrElse(
							Expression.Equal(id, Expression.ArrayIndex(c1, Expression.Constant(0))),
							Expression.Equal(id, Expression.ArrayIndex(c2, Expression.Constant(0))));

						return q.Where(Expression.Lambda<Func<Model.Person, bool>>(body, p));
					})
				.Build();

			using var db = GetDataContext(context, ms);

			db.Person
				.OrderBy(p => p.ID)
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2]);

			first  = [2];
			second = [3];

			db.Person
				.OrderBy(p => p.ID)
				.Select(p => p.ID)
				.ToArray()
				.ShouldBe([2, 3]);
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

		// The branches of a client-evaluable conditional whose test becomes a subquery are not exposed (#6138), so the
		// IndexExpression reaches the cache manager and the cache compare unrewritten.
		// The gap is in expression processing ahead of any provider code, so one provider family is enough.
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
