using System;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;
using LinqToDB.SqlQuery;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class TestQueryCache : TestBase
	{
		[Table]
		sealed class SampleClass
		{
			public int Id         { get; set; }
			public string? StrKey { get; set; }
			public string? Value  { get; set; }
		}

		[Table]
		sealed class SampleClassWithIdentity
		{
			[Identity]
			public int Id         { get; set; }
			public string? Value  { get; set; }
		}

		[Table]
		sealed class ManyFields
		{
			[PrimaryKey]
			public int  Id     { get; set; }
			[Column] public int? Field1 { get; set; }
			[Column] public int? Field2 { get; set; }
			[Column] public int? Field3 { get; set; }
			[Column] public int? Field4 { get; set; }
			[Column] public int? Field5 { get; set; }
		}

		static class Helper
		{
			[ExpressionMethod(nameof(GetFieldImpl))]
			public static int? GetField(ManyFields entity, [SqlQueryDependent] int i)
			{
				throw new ServerSideOnlyException(nameof(GetField));
			}

			private static Expression<Func<ManyFields, int, int?>> GetFieldImpl()
			{
				return (entity, i) => Sql.Property<int?>(entity, $"Field{i}");
			}
		}

		[Test]
		public void BasicOperations([IncludeDataSources(ProviderName.SQLiteMS)] string context, [Values("Value1", "Value2")] string columnName)
		{
			var ms = CreateMappingSchema(columnName);

			using (var db = GetDataContext(context, ms))
			using (var table = db.CreateLocalTable<SampleClass>())
			using (db.CreateLocalTable<SampleClassWithIdentity>())
			{
				db.Insert(new SampleClass() { Id = 1, StrKey = "K1", Value = "V1" });
				db.Insert(new SampleClass() { Id = 2, StrKey = "K2", Value = "V2" });
				db.InsertOrReplace(new SampleClass() { Id = 3, StrKey = "K3", Value = "V3" });
				db.InsertWithIdentity(new SampleClassWithIdentity() { Value = "V4" });

				db.Delete(new SampleClass() { Id = 1, StrKey = "K1" });
				db.Update(new SampleClass() { Id = 2, StrKey = "K2", Value = "VU" });

				var found = null != table.GetSelectQuery().Find(columnName,
								static (columnName, e) => e is SqlField f && f.PhysicalName == columnName);

				var foundKey = null != table.GetSelectQuery().Find(columnName,
					               static (columnName, e) => e is SqlField f && f.PhysicalName == columnName);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(found, Is.True);
					Assert.That(foundKey, Is.True);
				}

				var result = table.ToArray();
			}
		}

		[Test]
		public async Task BasicOperationsAsync([IncludeDataSources(ProviderName.SQLiteMS)] string context, [Values("Value1", "Value2")] string columnName)
		{
			var ms = CreateMappingSchema(columnName);

			using (var db = GetDataContext(context, ms))
			using (var table = db.CreateLocalTable<SampleClass>())
			using (db.CreateLocalTable<SampleClassWithIdentity>())
			{
				await db.InsertAsync(new SampleClass() { Id = 1, StrKey = "K1", Value = "V1" });
				await db.InsertAsync(new SampleClass() { Id = 2, StrKey = "K2", Value = "V2" });
				await db.InsertOrReplaceAsync(new SampleClass() { Id = 3, StrKey = "K3", Value = "V3" });
				await db.InsertWithIdentityAsync(new SampleClassWithIdentity() { Value = "V4" });

				await db.DeleteAsync(new SampleClass() { Id = 1, StrKey = "K1" });
				await db.UpdateAsync(new SampleClass() { Id = 2, StrKey = "K2", Value = "VU" });

				var found = null != table.GetSelectQuery().Find(columnName,
					            static (columnName, e) => e is SqlField f && f.PhysicalName == columnName);

				var foundKey = null != table.GetSelectQuery().Find(columnName,
								static (columnName, e) => e is SqlField f && f.PhysicalName == columnName);
				using (Assert.EnterMultipleScope())
				{
					Assert.That(found, Is.True);
					Assert.That(foundKey, Is.True);
				}

				var result = await table.ToArrayAsync();
			}
		}

		[Test]
		public void TestSchema([IncludeDataSources(ProviderName.SQLiteMS, TestProvName.AllClickHouse)] string context)
		{
			void TestMethod(string columnName, string? schemaName = null)
			{
				var ms = CreateMappingSchema(columnName, schemaName);
				using (var db = (DataConnection)GetDataContext(context, ms))
				using (db.CreateLocalTable<SampleClass>())
				{
					db.Insert(new SampleClass() { Id = 1, StrKey = "K1", Value = "V1" });
					if (!db.LastQuery!.Contains(columnName))
						throw new AssertionException("Invalid schema");
				}
			}

			TestMethod("Value1");
			TestMethod("Value2");

			TestMethod("ValueF1", "FAIL");
			// Fluent mapping makes schema unique.
			TestMethod("ValueF2", "FAIL");
		}

		private static MappingSchema CreateMappingSchema(string columnName, string? schemaName = null)
		{
			var ms = new MappingSchema(schemaName);
			var builder = new FluentMappingBuilder(ms);

			builder.Entity<SampleClass>()
				.Property(e => e.Id).IsPrimaryKey()
				.Property(e => e.StrKey).IsNullable(false).IsPrimaryKey().HasColumnName("Key" + columnName).HasLength(50)
				.Property(e => e.Value).HasColumnName(columnName).HasLength(50);

			builder.Entity<SampleClassWithIdentity>()
				.Property(e => e.Id).IsPrimaryKey()
				.Property(e => e.Value).HasColumnName(columnName).HasLength(50);

			builder.Build();

			return ms;
		}

		[Test, QueryCacheTest]
		public void TestSqlQueryDepended([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			using var tb = db.CreateLocalTable<ManyFields>();
			tb.ClearCache();

			var currentMiss = tb.GetCacheMissCount();

			int i;
			for (i = 1; i <= 5; i++)
			{
				var test = db
						.GetTable<ManyFields>()
						.Where(x => Helper.GetField(x, i) == i);

				_ = test.ToSqlQuery();
			}

			Assert.That(tb.GetCacheMissCount() - currentMiss, Is.EqualTo(5));

			currentMiss = tb.GetCacheMissCount();

			for (i = 1; i <= 5; i++)
			{
				var test = db
						.GetTable<ManyFields>()
						.Where(x => Helper.GetField(x, i) == i);

				_ = test.ToSqlQuery();
			}

			Assert.That(tb.GetCacheMissCount(), Is.EqualTo(currentMiss));
		}

		[ActiveIssue(6002, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"John-B\"]{1}but was",
			Details = "The string.Format format is evaluated by the builder but not compared by the query cache, so the second execution reuses the first SQL; measured on every local provider.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6002")]
		[QueryCacheTest]
		public void CapturedStringFormatChangesBetweenExecutions([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var format = "{0}-A";

			string[] Query() => db.Person
				.Where(p => p.ID == 1)
				.Select(p => string.Format(format, p.FirstName))
				.ToArray();

			Query()
				.ShouldBe(["John-A"]);

			format = "{0}-B";

			Query()
				.ShouldBe(["John-B"]);
		}

		[ActiveIssue(6002, ErrorTypeName = "System.InvalidOperationException", ErrorMessage = "variable 'ps' of type 'System.Object[]' referenced from scope",
			Details = "The builder evaluates the string.Format format at build time, where the compiled-query argument array is not in scope; measured on every local provider.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6002")]
		[QueryCacheTest]
		public void CompiledStringFormatArgumentChangesBetweenExecutions([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = CompiledQuery.Compile((IDataContext dc, string format) =>
				dc.GetTable<Person>()
					.Where(p => p.ID == 1)
					.Select(p => string.Format(format, p.FirstName)));

			query(db, "{0}-A")
				.ToArray()
				.ShouldBe(["John-A"]);

			query(db, "{0}-B")
				.ToArray()
				.ShouldBe(["John-B"]);
		}

		[ActiveIssue(6002, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should contain{0}\"cte_name_b\"",
			Details = "The AsCte name is not compared by the query cache, so the second SQL keeps the first CTE name; measured on every local CTE provider and on CI.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6002")]
		[QueryCacheTest]
		public void CapturedCteNameChangesBetweenExecutions([CteContextSource] string context)
		{
			using var db = GetDataContext(context);

			var name = "cte_name_a";

			string Query()
			{
				var query =
					from p in db.Person
					where db.Person
						.Select(x => x.ID)
						.AsCte(name)
						.Contains(p.ID)
					select p.ID;

				return query.ToSqlQuery().Sql;
			}

			Query()
				.ShouldContain("cte_name_a");

			name = "cte_name_b";

			var sql = Query();

			sql.ShouldContain("cte_name_b");
			sql.ShouldNotContain("cte_name_a");
		}

		sealed class InlineFormatBuilder : Sql.IExtensionCallBuilder
		{
			public void Build(Sql.ISqlExtensionBuilder builder)
			{
				var sql = builder.GetValue<FormattableString>("sql");
				builder.ResultExpression = new SqlExpression(builder.Mapping.GetDbDataType(typeof(int)), sql.ToString(CultureInfo.InvariantCulture), Precedence.Primary);
			}
		}

		[Sql.Extension("", BuilderType = typeof(InlineFormatBuilder), ServerSideOnly = true)]
		static int InlineFormat([SqlQueryDependent] FormattableString sql) => throw new ServerSideOnlyException(nameof(InlineFormat));

		[ActiveIssue(6059, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[4]{1}but was",
			Details = "1.0m and 1.00m are Equals-equal, so the second query reuses the cached SQL rendered for 1.0m; measured on SQLite.MS and DuckDB.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6059")]
		[QueryCacheTest]
		// SQLite.MS and DuckDB: Equals-equal 1.0m and 1.00m share one cache entry but render differently; both affected, no control
		public void SqlQueryDependentValuesRenderingDifferentlyDoNotShareCacheEntry([IncludeDataSources(true, ProviderName.SQLiteMS, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context);

			int[] Query(decimal value) => db.Person
				.Where(p => p.ID == 1)
				.Select(_ => InlineFormat($"LENGTH('{value}')"))
				.ToArray();

			Query(1.0m)
				.ShouldBe([3]);
			Query(1.00m)
				.ShouldBe([4]);
		}

		[ActiveIssue(6059, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[4]{1}but was",
			Details = "The compiled query reuses the SQL rendered for 1.0m when called with the Equals-equal 1.00m; measured on SQLite.MS and DuckDB.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6059")]
		[QueryCacheTest]
		// SQLite.MS and DuckDB: a compiled query reuses the SQL rendered for 1.0m when called with 1.00m; both affected, no control
		public void SqlQueryDependentValuesRenderingDifferentlyCompiled([IncludeDataSources(true, ProviderName.SQLiteMS, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query = CompiledQuery.Compile((IDataContext dc, decimal value) =>
				dc.GetTable<Person>()
					.Where(p => p.ID == 1)
					.Select(_ => InlineFormat($"LENGTH('{value}')")));

			query(db, 1.0m)
				.ToArray()
				.ShouldBe([3]);

			query(db, 1.00m)
				.ToArray()
				.ShouldBe([4]);
		}

		[Test]
		public void TestContextLeak([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var ctxRef = ExecuteQuery(context);

			GC.Collect();
			Assert.That(ctxRef.TryGetTarget(out _), Is.False);

			WeakReference<IDataContext> ExecuteQuery(string ctx)
			{
				using var db = GetDataContext(ctx);
				db.Person.ClearCache();

				_ = db.Person.FirstOrDefault();

				return new WeakReference<IDataContext>(db);
			}
		}

		// Query-cache test: provider-independent.
		[Test]
		[QueryCacheTest]
		public void LambdaParameterBindingIsPartOfTheKey([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			Expression<Func<Model.Person, bool>> P(bool correlated)
			{
				var a = Expression.Parameter(typeof(Model.Person), "p");
				var b = Expression.Parameter(typeof(Model.Person), "p");
				var inner = Expression.Lambda(
					Expression.GreaterThan(
						Expression.Field(b, nameof(Model.Person.ID)),
						Expression.Field(correlated ? a : b, nameof(Model.Person.ID))), b);
				var body = Expression.Call(typeof(Queryable), nameof(Queryable.Any),
					[typeof(Model.Person)], db.Person.Expression, Expression.Quote(inner));
				return Expression.Lambda<Func<Model.Person, bool>>(body, a);
			}

			var uncorrelated = db.Person
				.Where(P(false))
				.Select(p => p.ID);
			uncorrelated.ClearCache();
			var missCount = uncorrelated.GetCacheMissCount();
			uncorrelated
				.ToArray()
				.ShouldBeEmpty();
			uncorrelated
				.GetCacheMissCount()
				.ShouldBe(missCount + 1);

			var correlated = db.Person
				.Where(P(true))
				.Select(p => p.ID);
			correlated
				.ToArray()
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([1, 2, 3]);
			correlated
				.GetCacheMissCount()
				.ShouldBe(missCount + 2);

			var correlatedAgain = db.Person
				.Where(P(true))
				.Select(p => p.ID);
			correlatedAgain
				.ToArray()
				.Length
				.ShouldBe(3);
			correlatedAgain
				.GetCacheMissCount()
				.ShouldBe(missCount + 2);

			var uncorrelatedAgain = db.Person
				.Where(P(false))
				.Select(p => p.ID);
			uncorrelatedAgain
				.ToArray()
				.ShouldBeEmpty();
			uncorrelatedAgain
				.GetCacheMissCount()
				.ShouldBe(missCount + 2);
		}

		// Query-cache test: provider-independent.
		[Test]
		[QueryCacheTest]
		public void CompilerLambdaParameterBindingsAndAccessors([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query(int minimumId, bool rename, bool reverse = false)
			{
				if (reverse)
					return db.Person
						.Where(p2 => db.Person.Any(p => p2.ID > p.ID) && p2.ID >= minimumId)
						.Select(p2 => p2.ID);

				if (rename)
					return db.Person
						.Where(p2 => db.Person.Any(p => p.ID > p2.ID) && p2.ID >= minimumId)
						.Select(p2 => p2.ID);

				return db.Person
					.Where(p => db.Person.Any(p2 => p2.ID > p.ID) && p.ID >= minimumId)
					.Select(p => p.ID);
			}

			var original = Query(1, false);
			original.ClearCache();
			var missCount = original.GetCacheMissCount();
			original
				.ToArray()
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([1, 2, 3]);
			original
				.GetCacheMissCount()
				.ShouldBe(missCount + 1);

			// Swapping names preserves bindings, but the names become table aliases in the SQL, so this is a new entry.
			var renamed = Query(2, true);
			renamed
				.ToArray()
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([2, 3]);
			renamed
				.GetCacheMissCount()
				.ShouldBe(missCount + 2);

			var reversed = Query(2, true, reverse: true);
			reversed
				.ToArray()
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([2, 3, 4]);
			reversed
				.GetCacheMissCount()
				.ShouldBe(missCount + 3);

			var originalAgain = Query(3, false);
			originalAgain
				.ToArray()
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([3]);
			originalAgain
				.GetCacheMissCount()
				.ShouldBe(missCount + 3);

			var renamedAgain = Query(3, true);
			renamedAgain
				.ToArray()
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([3]);
			renamedAgain
				.GetCacheMissCount()
				.ShouldBe(missCount + 3);

			var reversedAgain = Query(3, true, reverse: true);
			reversedAgain
				.ToArray()
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([3, 4]);
			reversedAgain
				.GetCacheMissCount()
				.ShouldBe(missCount + 3);
		}

		// Query-cache test: provider-independent.
		[Test]
		[QueryCacheTest]
		public void CompilerLambdaShadowingIsPartOfTheKey([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var shadowed = db.Person
				.Where(p => db.Person.Any(p => p.ID > p.ID + 0))
				.Select(p => p.ID);
			shadowed.ClearCache();
			var missCount = shadowed.GetCacheMissCount();
			shadowed
				.ToArray()
				.ShouldBeEmpty();
			shadowed
				.GetCacheMissCount()
				.ShouldBe(missCount + 1);

			var correlated = db.Person
				.Where(p => db.Person.Any(p2 => p2.ID > p.ID + 0))
				.Select(p => p.ID);
			correlated
				.ToArray()
				.OrderBy(id => id)
				.ToArray()
				.ShouldBe([1, 2, 3]);
			correlated
				.GetCacheMissCount()
				.ShouldBe(missCount + 2);

			long Nested(int minimumId)
			{
				var query = db.Person
					.Where(p => db.Person.Any(p2 => p2.ID > p.ID) && p.ID >= minimumId)
					.Select(p => p.ID);
				query.ToArray();
				return query.GetCacheMissCount();
			}

			var nestedMisses = Nested(1);
			Nested(2)
				.ShouldBe(nestedMisses);
			Nested(3)
				.ShouldBe(nestedMisses);
		}

		// Query-cache test: provider-independent.
		[Test]
		[QueryCacheTest]
		public void CapturedQueryableInstanceHitsTheCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			// The captured table and query are inlined as the same instances on every run, inside lambdas whose
			// parameters are new on every run.
			var children = db.GetTable<Model.Child>();
			var filtered = db.Child.Where(c => c.ChildID > 0);

			IQueryable<int> Table(int id)
			{
				return db.Parent
					.Where(p => children.Any(c => c.ParentID == p.ParentID) && p.ParentID >= id)
					.Select(p => p.ParentID);
			}

			IQueryable<int> Query(int id)
			{
				return db.Parent
					.Where(p => filtered.Any(c => c.ParentID == p.ParentID) && p.ParentID >= id)
					.Select(p => p.ParentID);
			}

			int[] Expected(int id)
			{
				return Parent
					.Where(p => Child.Any(c => c.ChildID > 0 && c.ParentID == p.ParentID) && p.ParentID >= id)
					.Select(p => p.ParentID)
					.OrderBy(v => v)
					.ToArray();
			}

			void Check(Func<int, IQueryable<int>> build)
			{
				var first = build(1);
				first.ClearCache();
				var missCount = first.GetCacheMissCount();

				for (var id = 1; id <= 3; id++)
				{
					var query = id == 1 ? first : build(id);
					query
						.ToArray()
						.OrderBy(v => v)
						.ToArray()
						.ShouldBe(Expected(id));
					query
						.GetCacheMissCount()
						.ShouldBe(missCount + 1);
				}
			}

			Check(Table);
			Check(Query);
		}

		static int ClientSide(Sql.IQueryableContainer? container) => container == null ? 1 : 2;

		// Query-cache test: provider-independent.
		[Test]
		[QueryCacheTest]
		public void NullQueryableContainerArgumentHitsCache([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			IQueryable<int> Query()
			{
				return db.Person
					.Where(p => p.ID == 1)
					.Select(p => ClientSide(null));
			}

			Query()
				.ToArray()
				.ShouldBe([1]);

			var missCount = Query().GetCacheMissCount();

			Query()
				.ToArray()
				.ShouldBe([1]);

			Query()
				.GetCacheMissCount()
				.ShouldBe(missCount);
		}

		[Table]
		sealed class ShapeRow
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Group { get; set; }

			// one row in group 1, two in group 2, ...: a shape built for group n returns n rows
			public static ShapeRow[] Data(int groups)
			{
				return Enumerable.Range(1, groups)
					.SelectMany(g => Enumerable.Range(0, g).Select(_ => g))
					.Select((g, i) => new ShapeRow { Id = i + 1, Group = g })
					.ToArray();
			}
		}

		// More shapes than a bucket of the query cache compares in full.
		const int ShapeCount = 24;

		// Each shape inlines its own constant into the SQL, so the shapes are separate cached queries that share their
		// method chain; the second pass must find every one of them.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6297")]
		[QueryCacheTest]
		public void ShapesDifferingInInlinedConstantsKeepTheirEntries([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(ShapeRow.Data(ShapeCount));

			var row     = Expression.Parameter(typeof(ShapeRow), "r");
			var filters = Enumerable.Range(1, ShapeCount)
				.Select(g => Expression.Lambda<Func<ShapeRow, bool>>(
					Expression.Equal(Expression.Property(row, nameof(ShapeRow.Group)), Expression.Constant(g)), row))
				.ToArray();

			t.ClearCache();

			var start = t.GetCacheMissCount();

			for (var pass = 1; pass <= 2; pass++)
			{
				for (var g = 1; g <= ShapeCount; g++)
				{
					t.Where(filters[g - 1])
						.ToArray()
						.Length
						.ShouldBe(g);
				}

				(t.GetCacheMissCount() - start)
					.ShouldBe(ShapeCount, $"pass {pass}");
			}
		}

		// The bucket key follows the source chain of a query, which a root db.Select has none of: every root db.Select of one
		// result type shares one bucket, where only the selector tells the queries apart.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6297")]
		[QueryCacheTest]
		public void RootSelectShapesKeepTheirEntries([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(ShapeRow.Data(ShapeCount));

			var row       = Expression.Parameter(typeof(ShapeRow), "r");
			var selectors = Enumerable.Range(1, ShapeCount)
				.Select(g => Expression.Lambda<Func<long>>(
					Expression.Call(
						typeof(Queryable), nameof(Queryable.LongCount), [typeof(ShapeRow)],
						t.Expression,
						Expression.Quote(Expression.Lambda<Func<ShapeRow, bool>>(
							Expression.Equal(Expression.Property(row, nameof(ShapeRow.Group)), Expression.Constant(g)), row)))))
				.ToArray();

			// db.Select<long> queries count their misses with every other query of long
			var probe = t.Select(r => (long)r.Id);

			probe.ClearCache();

			var start = probe.GetCacheMissCount();

			for (var pass = 1; pass <= 2; pass++)
			{
				for (var g = 1; g <= ShapeCount; g++)
				{
					db.Select(selectors[g - 1])
						.ShouldBe(g);
				}

				(probe.GetCacheMissCount() - start)
					.ShouldBe(ShapeCount, $"pass {pass}");
			}
		}

		// The captured value of a shape is still a parameter: one cached query serves every value, also when more shapes
		// share its bucket.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6297")]
		[QueryCacheTest]
		public void ParameterValuesShareOneEntryBesideManyShapes([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(ShapeRow.Data(ShapeCount));

			var row     = Expression.Parameter(typeof(ShapeRow), "r");
			var filters = Enumerable.Range(1, ShapeCount)
				.Select(g => Expression.Lambda<Func<ShapeRow, bool>>(
					Expression.Equal(Expression.Property(row, nameof(ShapeRow.Group)), Expression.Constant(g)), row))
				.ToArray();

			t.ClearCache();

			foreach (var filter in filters)
				_ = t
					.Where(filter)
					.ToArray();

			var start = t.GetCacheMissCount();

			for (var g = 1; g <= ShapeCount; g++)
			{
				t.Where(r => r.Group == g)
					.ToArray()
					.Length
					.ShouldBe(g);
			}

			(t.GetCacheMissCount() - start)
				.ShouldBe(1);
		}
	}
}
