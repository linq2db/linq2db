using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Dynamic.Core;
using System.Linq.Expressions;
using System.Reflection;

using LinqToDB;
using LinqToDB.Data;
using LinqToDB.Extensions;
using LinqToDB.Internal.Linq;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class QueryFilterTests : TestBase
	{
		interface ISoftDelete
		{
			public bool IsDeleted { get; set; }
		}

		[Table]
		sealed class MasterClass : ISoftDelete
		{
			[Column] public int     Id        { get; set; }
			[Column] public string? Value     { get; set; }
			[Column] public bool    IsDeleted { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(DetailClass.MasterId))]
			public DetailClass[]? Details { get; set; }

			public DetailClass[]? DetailsViaQuery { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(InfoClass.MasterId))]
			public InfoClass? Info { get; set; }
		}

		[Table]
		sealed class InfoClass : ISoftDelete
		{
			[Column] public int     Id    { get; set; }
			[Column] public string? Value { get; set; }
			[Column] public bool    IsDeleted { get; set; }

			[Column] public int? MasterId { get; set; }
		}

		[Table]
		sealed class DetailClass : ISoftDelete
		{
			[Column] public int     Id    { get; set; }
			[Column] public string? Value { get; set; }
			[Column] public bool    IsDeleted { get; set; }

			[Column] public int? MasterId { get; set; }
		}

		class FilterBaseEntity : ISoftDelete
		{
			[Column] public int  Id        { get; set; }
			[Column] public bool IsDeleted { get; set; }
		}

		[Table]
		sealed class FilterDerivedEntity : FilterBaseEntity
		{
			[Column] public string? Value { get; set; }
		}

		static MappingSchema _filterMappingSchema = GetFilterMappingSchema();

		static MappingSchema GetFilterMappingSchema()
		{
			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter((q, dc) => q.Where(e => !((DcParams)((MyDataContext)dc).Params).IsSoftDeleteFilterEnabled || !e.IsDeleted));

			builder.Build();

			return builder.MappingSchema;
		}

		static Tuple<MasterClass[], InfoClass[], DetailClass[]> GenerateTestData()
		{
			var masterRecords = Enumerable.Range(1, 10)
				.Select(i => new MasterClass
					{
						Id = i,
						Value = "MasterValue_" + i,
						IsDeleted = i % 3 == 0
					}
				)
				.ToArray();

			var infoRecords = Enumerable.Range(1, 10)
				.Select(i => new InfoClass
					{
						Id = i,
						Value = "InfoValue_" + i,
						IsDeleted = i % 2 == 0,
						MasterId = i % 4 == 0 ? (int?)i : null
					}
				)
				.ToArray();

			var detailRecords = Enumerable.Range(1, 1000)
				.Select(i => new DetailClass
				{
					Id = i,
					Value = "DetailValue_" + i,
					IsDeleted = i % 4 == 0,
					MasterId = i / 100
				})
				.ToArray();

			return Tuple.Create(masterRecords, infoRecords, detailRecords);
		}

		sealed class MyDataContext : DataConnection
		{
			public MyDataContext(string configuration, MappingSchema mappingSchema) : base(new DataOptions().UseConfiguration(configuration, mappingSchema))
			{

			}

			public bool IsSoftDeleteFilterEnabled { get; set; } = true;

			public object Params { get; } = new DcParams();
		}

		sealed class DcParams
		{
			public bool IsSoftDeleteFilterEnabled { get; set; } = true;
		}

		[Test, QueryCacheTest]
		public void EntityFilterTests([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter<MyDataContext>((q, dc) => q.Where(e => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>((q, dc) => q.Where(e => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted));

			builder.Build();

			var ms = builder.MappingSchema;

			using var db = new MyDataContext(context, ms);
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			{
				var query = from m in db.GetTable<MasterClass>()
					select m;

				CheckFiltersForQuery(db, query);
			}
		}

		void CheckFiltersForQuery<T>(MyDataContext db, IQueryable<T> query)
		{
			db.IsSoftDeleteFilterEnabled = true;
			var resultFiltered1 = query.ToArray();

			db.IsSoftDeleteFilterEnabled = false;
			var resultNotFiltered1 = query.ToArray();

			Assert.That(resultFiltered1, Has.Length.LessThan(resultNotFiltered1.Length));

			var currentMissCount = query.GetCacheMissCount();

			db.IsSoftDeleteFilterEnabled = true;
			query                        = Internals.CreateExpressionQueryInstance<T>(db, query.Expression);
			var resultFiltered2 = query.ToArray();

			db.IsSoftDeleteFilterEnabled = false;
			query                        = Internals.CreateExpressionQueryInstance<T>(db, query.Expression);
			var resultNotFiltered2 = query.ToArray();

			Assert.That(resultFiltered2, Has.Length.LessThan(resultNotFiltered2.Length));

			AreEqualWithComparer(resultFiltered1,    resultFiltered2);
			AreEqualWithComparer(resultNotFiltered1, resultNotFiltered2);

			Assert.That(currentMissCount, Is.EqualTo(query.GetCacheMissCount()), () => "Caching is wrong.");
		}

		[Test, QueryCacheTest]
		public void EntityFilterTestsCache([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context, [Values(1, 2, 3)] int iteration, [Values] bool filtered)
		{
			var testData = GenerateTestData();

			using var db = new MyDataContext(context, _filterMappingSchema);
			using var tb = db.CreateLocalTable(testData.Item1);

				var currentMissCount = tb.GetCacheMissCount();

				var query =
					from m in db.GetTable<MasterClass>()
					from d in db.GetTable<MasterClass>().Where(d => d.Id == m.Id) // for ensuring that we do not cache two dynamic filters comparators. See ParametersContext.RegisterDynamicExpressionAccessor
					select m;

				((DcParams)db.Params).IsSoftDeleteFilterEnabled = filtered;

				var result = query.ToList();

				if (filtered)
					result.Count.ShouldBeLessThan(testData.Item1.Length);
				else
					result.Count.ShouldBe(testData.Item1.Length);

				if (iteration > 1)
				{
					tb.GetCacheMissCount().ShouldBe(currentMissCount);
				}
			}

		[Test, QueryCacheTest]
		public void AssociationToFilteredEntity([IncludeDataSources(false, ProviderName.SQLiteMS, TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter<MyDataContext>((q, dc) => q.Where(e => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>((q, dc) => q.Where(e => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted));

			builder.Build();

			var ms = builder.MappingSchema;

			using var db = new MyDataContext(context, ms);
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			{
				var query = from m in db.GetTable<MasterClass>().IgnoreFilters(typeof(MasterClass))
					from d in m.Details!
					select d;

				CheckFiltersForQuery(db, query);
			}
		}

		[Test, QueryCacheTest]
		public void AssociationToFilteredEntityFunc([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();

			Expression<Func<ISoftDelete, MyDataContext, bool>> softDeleteCheck = (e, dc) => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted;
			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter<MyDataContext>((q, dc) => q.Where(e => softDeleteCheck.Compile()(e, dc)));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>((q, dc) => q.Where(e => softDeleteCheck.Compile()(e, dc)));

			builder.Build();

			var ms = builder.MappingSchema;

			using var db = new MyDataContext(context, ms);
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			{
				var query = from m in db.GetTable<MasterClass>().IgnoreFilters(typeof(MasterClass))
					from d in m.Details!
					select d;

				CheckFiltersForQuery(db, query);
			}
		}

		static IQueryable<T> FilterDeleted<T>(IQueryable<T> query)
			where T: ISoftDelete
		{
			query = query.Where(e => !e.IsDeleted);
			return query;
		}

		static IQueryable<T> FilterDeletedCondition<T>(IQueryable<T> query, MyDataContext dc)
		where T: ISoftDelete
		{
			if (dc.IsSoftDeleteFilterEnabled)
				query = FilterDeleted(query);
			return query;
		}

		[Test, QueryCacheTest]
		public void AssociationToFilteredEntityMethod([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter<MyDataContext>(FilterDeletedCondition);
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(FilterDeletedCondition);

			builder.Build();

			var ms = builder.MappingSchema;

			using var db = new MyDataContext(context, ms);
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			{
				var query = from m in db.GetTable<MasterClass>().IgnoreFilters(typeof(MasterClass))
					from d in m.Details!
					select d;

				CheckFiltersForQuery(db, query);
			}
		}

		[Test]
		public void AssociationNesting([IncludeDataSources(false, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter<MyDataContext>(FilterDeletedCondition);
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(FilterDeletedCondition);
			builder.Entity<InfoClass>()  .HasQueryFilter<MyDataContext>(FilterDeletedCondition);

			builder.Build();

			var ms = builder.MappingSchema;

			using var db = new MyDataContext(context, ms);
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			{
				var query = from m in db.GetTable<MasterClass>()
						.LoadWith(x => x.Info)
						.IgnoreFilters(typeof(InfoClass))
					where m.Info != null && m.Info.IsDeleted == true
					select m;

				var result = query.ToArray();

				result.ShouldAllSatisfy(m =>
				{
					m.IsDeleted.ShouldBeFalse();
					m.Info?.IsDeleted.ShouldBeTrue();
				});
			}
		}

		[Test]
		public void QueryFilterInnerJoinDistinctRepeatedQuery([DataSources] string context)
		{
			var builder = new FluentMappingBuilder(new MappingSchema());

			builder
				.Entity<Child>()
				.HasQueryFilter((q, ctx) => q.InnerJoin(
					ctx.GetTable<Parent>(),
					(p, u) => p.ParentID == u.ParentID && u.Value1 > 5,
					(p, u) => p)
				.Distinct());

			builder.Build();

			using var db = GetDataContext(context, builder.MappingSchema);

			var query = db.Child.Where(x => x.ChildID > 30);

			query.ToArray();

			// StackOverflow on query comparison
			query.ToArray();
		}

		int QueryFilterCounter;

		[Test, QueryCacheTest]
		public void QueryFilterCapturedCounterReevaluated([DataSources] string context)
		{
			Test(context);
			Test(context);

			void Test(string context)
			{
				var builder = new FluentMappingBuilder(new MappingSchema());

				QueryFilterCounter = 0;

				builder
					.Entity<Person>()
					.HasQueryFilter((q, ctx) =>
					{
						var idCopy = QueryFilterCounter++;
						return q.Where(p => p.ID > idCopy);
					});

				builder.Build();
				using var db = GetDataContext(context, builder.MappingSchema);

				var query = db.Person;

				var arr1 = query.ToArray();
				var arr2 = query.ToArray();

				Assert.That(arr1, Has.Length.EqualTo(arr2.Length + 1));

				QueryFilterCounter = 0;

				arr1 = query.ToArray();
				arr2 = query.ToArray();

				Assert.That(arr1, Has.Length.EqualTo(arr2.Length + 1));
			}
		}

		[Table]
		public partial class SoftDeletedPictureTable
		{
			[PrimaryKey] public int  Id        { get; set; }
			[Column    ] public int? PictureId { get; set; }
			[Column    ] public bool  Deleted  { get; init; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5289")]
		public void InsertOrUpdate([InsertOrUpdateDataSources] string context)
		{
			var builder = new FluentMappingBuilder();
			builder.Entity<SoftDeletedPictureTable>().HasQueryFilter((r, db) => !r.Deleted);
			builder.Build();

			using var db = GetDataContext(context, builder.MappingSchema);
			using var tb = db.CreateLocalTable<SoftDeletedPictureTable>();

			tb.InsertOrUpdate(
				() => new SoftDeletedPictureTable()
				{
					Id = 1,
					PictureId = 2,
					Deleted = false
				},
				r => new SoftDeletedPictureTable()
				{
					PictureId = 3,
				});

			var record = tb.SingleOrDefault(r => r.Id == 1);

			Assert.That(record, Is.Not.Null);
			Assert.That(record.PictureId, Is.EqualTo(2));

			tb.InsertOrUpdate(
				() => new SoftDeletedPictureTable()
				{
					Id = 1,
					PictureId = 2,
					Deleted = false
				},
				r => new SoftDeletedPictureTable()
				{
					PictureId = 3
				});

			record = tb.SingleOrDefault(r => r.Id == 1);

			Assert.That(record, Is.Not.Null);
			Assert.That(record.PictureId, Is.EqualTo(3));
		}

		[Test]
		public void NestedIgnoreFiltersAccumulation([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter<MyDataContext>(FilterDeletedCondition);
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(FilterDeletedCondition);
			builder.Entity<InfoClass>().HasQueryFilter<MyDataContext>(FilterDeletedCondition);

			builder.Build();

			var ms = builder.MappingSchema;

			using var db = new MyDataContext(context, ms);
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			{
				db.IsSoftDeleteFilterEnabled = true;

				var query =
					from m in db.GetTable<MasterClass>()
					select new { m, DetailCount = m.Details!.Count() };

				query = query.IgnoreFilters(typeof(MasterClass));
				query = query.IgnoreFilters(typeof(DetailClass));

				var result = query.ToList();

				result.Count.ShouldBe(10);
				result.ShouldAllBe(item => item.DetailCount > 0);
			}
		}

		const string SoftDeleteKey = "SoftDelete";
		const string IdRangeKey    = "IdRange";

		[Test]
		public void NamedFilters_AllApplyAsAnd([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey,  (q, dc) => q.Where(e => e.Id < 500));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				db.IsSoftDeleteFilterEnabled = true;

				var result = db.GetTable<DetailClass>().ToList();

				result.ShouldAllBe(e => !e.IsDeleted && e.Id < 500);
				result.Count.ShouldBeLessThan(testData.Item3.Length);
			}
		}

		[Test]
		public void NamedFilter_NullRemoves([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (Expression<Func<DetailClass, MyDataContext, bool>>?)null);

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				var result = db.GetTable<DetailClass>().ToList();

				result.Count.ShouldBe(testData.Item3.Length);
			}
		}

		[Test]
		public void IgnoreFilters_ByKey_SkipsOnlyNamed([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey,  (q, dc) => q.Where(e => e.Id < 500));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				var result = db.GetTable<DetailClass>().IgnoreFilters([SoftDeleteKey]).ToList();

				result.ShouldAllBe(e => e.Id < 500);
				result.ShouldContain(e => e.IsDeleted);
				result.Count.ShouldBeLessThan(testData.Item3.Length);
			}
		}

		[Test]
		public void IgnoreFilters_ByKey_Empty_DisablesNothing([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			// An explicit empty key list disables nothing (mirrors EF Core) — every filter, anonymous and named, stays.
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>((q, dc) => q.Where(e => e.Id < 750));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey,  (q, dc) => q.Where(e => e.Id < 500));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				var result = db.GetTable<DetailClass>().IgnoreFilters(Array.Empty<string>()).ToList();

				result.ShouldAllBe(e => e.Id < 500 && !e.IsDeleted);
				result.Count.ShouldBeLessThan(testData.Item3.Length);
			}
		}

		[Test]
		public void IgnoreFilters_ByKey_Null_DisablesNothing([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey,  (q, dc) => q.Where(e => e.Id < 500));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				// A null key list disables nothing and does not throw.
				var result = db.GetTable<DetailClass>().IgnoreFilters((IEnumerable<string>)null!).ToList();

				result.ShouldAllBe(e => e.Id < 500 && !e.IsDeleted);
				result.Count.ShouldBeLessThan(testData.Item3.Length);
			}
		}

		[Test]
		public void IgnoreFilters_EmptyKeys_WithTypes_DisablesNothing([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey,  (q, dc) => q.Where(e => e.Id < 500));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				// The key list gates: empty keys disable nothing even when entity types are supplied.
				var result = db.GetTable<DetailClass>().IgnoreFilters(Array.Empty<string>(), typeof(DetailClass)).ToList();

				result.ShouldAllBe(e => e.Id < 500 && !e.IsDeleted);
				result.Count.ShouldBeLessThan(testData.Item3.Length);
			}
		}

		[Test]
		public void IgnoreFilters_ByType_SkipsAllNamed([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey,  (q, dc) => q.Where(e => e.Id < 500));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				var result = db.GetTable<DetailClass>().IgnoreFilters(typeof(DetailClass)).ToList();

				result.Count.ShouldBe(testData.Item3.Length);
			}
		}

		[Test]
		public void IgnoreFilters_ByKeyAndType_TargetsIntersection([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item3))
			{
				var masters = db.GetTable<MasterClass>().IgnoreFilters([SoftDeleteKey], [typeof(MasterClass)]).ToList();
				var details = db.GetTable<DetailClass>().IgnoreFilters([SoftDeleteKey], [typeof(MasterClass)]).ToList();

				masters.Count.ShouldBe(testData.Item1.Length);          // SoftDelete on MasterClass disabled
				details.ShouldAllBe(e => !e.IsDeleted);                 // SoftDelete on DetailClass still applies
				details.Count.ShouldBeLessThan(testData.Item3.Length);
			}
		}

		[Test]
		public void AnonymousAndNamed_Coexist([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			// anonymous (default key) — drop deleted rows
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>((q, dc) => q.Where(e => !e.IsDeleted));
			// named — keep only rows with Id < 500 (so the predicate actually filters the seeded 1..1000 data)
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey, (q, dc) => q.Where(e => e.Id < 500));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				// Both apply
				var both = db.GetTable<DetailClass>().ToList();
				both.ShouldAllBe(e => !e.IsDeleted && e.Id < 500);

				// Disabling anonymous via empty-string key keeps named filter active
				var onlyNamed = db.GetTable<DetailClass>().IgnoreFilters([""]).ToList();
				onlyNamed.ShouldAllBe(e => e.Id < 500);
				onlyNamed.ShouldContain(e => e.IsDeleted);

				// Disabling named keeps anonymous active
				var onlyAnonymous = db.GetTable<DetailClass>().IgnoreFilters([IdRangeKey]).ToList();
				onlyAnonymous.ShouldAllBe(e => !e.IsDeleted);
				onlyAnonymous.ShouldContain(e => e.Id >= 500);
			}
		}

		[Test]
		public void NamedFilter_FuncOverload([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey,  (Func<IQueryable<DetailClass>, MyDataContext, IQueryable<DetailClass>>)((q, dc) => q.Where(e => e.Id < 500)));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				var result = db.GetTable<DetailClass>().ToList();

				result.ShouldAllBe(e => !e.IsDeleted && e.Id < 500);
				result.Count.ShouldBeLessThan(testData.Item3.Length);
			}
		}

		[Test]
		public void IgnoreFilters_ScopeAccumulation([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey,  (q, dc) => q.Where(e => e.Id < 500));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				var query = db.GetTable<DetailClass>()
					.IgnoreFilters([SoftDeleteKey])
					.IgnoreFilters([IdRangeKey]);

				var result = query.ToList();

				result.Count.ShouldBe(testData.Item3.Length);
			}
		}

		[Test]
		public void NamedFilter_DerivedOverridesBase([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			var data = Enumerable.Range(1, 200)
				.Select(i => new FilterDerivedEntity
				{
					Id        = i,
					IsDeleted = i % 2 == 0,
					Value     = "v" + i,
				})
				.ToArray();

			var builder = new FluentMappingBuilder(new MappingSchema());

			// Base registers "Common" => drop soft-deleted rows.
			builder.Entity<FilterBaseEntity>()   .HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));
			// Derived overrides the same key with a different predicate.
			builder.Entity<FilterDerivedEntity>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => e.Id < 100));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(data))
			{
				var result = db.GetTable<FilterDerivedEntity>().ToList();

				// Derived filter wins: only rows with Id < 100, deleted-or-not.
				result.ShouldAllBe(e => e.Id < 100);
				result.ShouldContain(e => e.IsDeleted);
			}
		}

		[Test]
		public void NamedFilter_InlineAssociationKeepsParentRow([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			// Regression for AssociationHelper inline-association optional-result detection:
			// when an inline (single-target) navigation targets an entity with ONLY named filters,
			// the parent row must still surface with a null navigation when the target is filter-excluded.
			// Pre-fix the back-compat QueryFilterLambda shim was null for named-only setups and the join
			// became INNER instead of LEFT-with-DefaultIfEmpty, silently dropping the parent.

			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			// Named-only filter on the inline-association target — anonymous slot is intentionally empty
			// so QueryFilterLambda stays null while QueryFilters.Count > 0.
			builder.Entity<InfoClass>().HasQueryFilter<MyDataContext>("InfoSoftDelete", (q, dc) => q.Where(e => !e.IsDeleted));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			{
				var result = (from m in db.GetTable<MasterClass>()
				              select new { m.Id, InfoId = (int?)m.Info!.Id })
				             .ToList();

				// Every master row must survive even when its Info is filter-excluded or absent.
				result.Count.ShouldBe(testData.Item1.Length);
				result.ShouldContain(r => r.InfoId == null);
			}
		}

		[Test]
		public void FilteredLeftJoinNullCheckSurvivesSetOperation([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			// Regression: with a query filter on the joined entity, the `joined != null ? joined.X : fallback`
			// conditional was discarded in every set-operation branch except the first, so a non-matching left
			// join produced NULL instead of the fallback. Two ingredients keep the shape intact: the filter must
			// not fold to a constant, and the projected column must be computed — with a plain column the join
			// is flattened and the null check never has to survive on its own.

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter<MyDataContext>((e, dc) => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted);

			builder.Build();

			var masters = new[] { new MasterClass { Id = 1, Value = "Master" } };
			var details = new[]
			{
				new DetailClass { Id = 1, MasterId = 1   }, // resolves
				new DetailClass { Id = 2, MasterId = 100 }, // does not
				new DetailClass { Id = 3, MasterId = 200 }  // does not either
			};

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(masters))
			using (db.CreateLocalTable(details))
			{
				IQueryable<string> Values(int id) =>
					from d in db.GetTable<DetailClass>().Where(d => d.Id == id)
					from m in db.GetTable<MasterClass>()
						.Select(x => new { x.Id, Value = x.Value + "!" })
						.LeftJoin(x => x.Id == d.MasterId)
					select m != null ? m.Value : "Unknown";

				Values(1).Concat(Values(2)).Concat(Values(3)).ToList().ShouldBe(["Master!", "Unknown", "Unknown"], ignoreOrder: true);
			}
		}

		[Test]
		public void FilteredLeftJoinFallbackChainSurvivesSetOperation([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			// Companion to FilteredLeftJoinNullCheckSurvivesSetOperation: with a two-level fallback the whole chain
			// collapsed to the first join's column in every branch after the first, so the second join stayed in the
			// FROM clause but was never referenced in the projection.

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter<MyDataContext>((e, dc) => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted);
			builder.Entity<InfoClass>().HasQueryFilter<MyDataContext>((e, dc) => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted);

			builder.Build();

			var masters = new[] { new MasterClass { Id = 1, Value = "Master" } };
			var infos   = new[] { new InfoClass   { Id = 1, Value = "Info", MasterId = 2 } };
			var details = new[]
			{
				new DetailClass { Id = 1, MasterId = 1   }, // resolves through master
				new DetailClass { Id = 2, MasterId = 2   }, // resolves through info only
				new DetailClass { Id = 3, MasterId = 100 }  // resolves through neither
			};

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(masters))
			using (db.CreateLocalTable(infos))
			using (db.CreateLocalTable(details))
			{
				IQueryable<string> Values(int id) =>
					from d in db.GetTable<DetailClass>().Where(d => d.Id == id)
					from m in db.GetTable<MasterClass>()
						.Select(x => new { x.Id, Value = x.Value + "!" })
						.LeftJoin(x => x.Id == d.MasterId)
					from i in db.GetTable<InfoClass>()
						.Select(x => new { x.Id, x.MasterId, Value = x.Value + "?" })
						.LeftJoin(x => x.MasterId == d.MasterId)
					select m != null ? m.Value : i != null ? i.Value : "Unknown";

				Values(1).Concat(Values(2)).Concat(Values(3)).ToList().ShouldBe(["Master!", "Info?", "Unknown"], ignoreOrder: true);
			}
		}

		[Test]
		public void SetOperationBranchNullabilityReachesEnclosingQuery([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			// The enclosing query resolves a set-operation column by fanning out over SetOperators. Branch 1 is
			// deliberately non-nullable so that the fan-out is the only thing that can report the column nullable,
			// and branch 2 is nullable only through a LEFT JOIN living inside the branch - which the source walk
			// cannot see unless the branch query is registered in the nullability scope. Without that the null
			// check folds away and the NULL surfaces as a default value.

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter<MyDataContext>((e, dc) => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted);

			builder.Build();

			var masters = new[] { new MasterClass { Id = 1, Value = "Master" } };
			var details = new[]
			{
				new DetailClass { Id = 1, MasterId = 1   },
				new DetailClass { Id = 2, MasterId = 100 }
			};

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(masters))
			using (db.CreateLocalTable(details))
			{
				// branch 1 is non-nullable, so CanBeNull cannot short-circuit before the set-operator fan-out
				var branch1 = from d in db.GetTable<DetailClass>().Where(d => d.Id == 1)
					select new { Key = (int?)d.Id };

				// branch 2's key is nullable only through the LEFT JOIN, which lives inside SetOperators
				var branch2 = from d in db.GetTable<DetailClass>().Where(d => d.Id == 2)
					from m in db.GetTable<MasterClass>()
						.Select(x => new { x.Id, Value = x.Value + "!" })
						.LeftJoin(x => x.Id == d.MasterId)
					select new { Key = (int?)m.Id };

				var query = from u in branch1.Concat(branch2)
					select u.Key != null ? u.Key.Value : -1;

				query.ToList().ShouldBe([1, -1], ignoreOrder: true);
			}
		}

		[Test]
		public void SetOperationNullabilityIgnoresNarrowingBranches([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			// EXCEPT / INTERSECT narrow the accumulated left side and contribute no values of their own, so a
			// branch that is nullable only through a join inside itself must not make the enclosing column
			// nullable. The UNION ALL case shares the shape and must keep the check - that is the #5792 fix.

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<MasterClass>().HasQueryFilter<MyDataContext>((e, dc) => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted);

			builder.Build();

			var masters = new[] { new MasterClass { Id = 1, Value = "Master" } };
			var details = new[]
			{
				new DetailClass { Id = 1, MasterId = 1   },
				new DetailClass { Id = 2, MasterId = 100 }
			};

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(masters))
			using (db.CreateLocalTable(details))
			{
				var head = from d in db.GetTable<DetailClass>().Where(d => d.Id == 1)
					select new { Key = (int?)d.Id };

				// nullable only through the LEFT JOIN, which lives inside the branch
				var branch = from d in db.GetTable<DetailClass>().Where(d => d.Id == 2)
					from m in db.GetTable<MasterClass>()
						.Select(x => new { x.Id, Value = x.Value + "!" })
						.LeftJoin(x => x.Id == d.MasterId)
					select new { Key = (int?)m.Id };

				head.Concat(branch).Select(u => u.Key != null ? u.Key.Value : -1).ToList().ShouldBe([1, -1], ignoreOrder: true);
				db.LastQuery!.ShouldContain("IS NOT NULL");

				head.Except(branch).Select(u => u.Key != null ? u.Key.Value : -1).ToList().ShouldBe([1]);
				db.LastQuery!.ShouldNotContain("IS NOT NULL");

				head.Intersect(branch).Select(u => u.Key != null ? u.Key.Value : -1).ToList().ShouldBeEmpty();
				db.LastQuery!.ShouldNotContain("IS NOT NULL");
			}
		}

		[Test]
		public void NamedFilter_InterfaceTypedLambda_FastPath([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			// Regression: a filter lambda typed against an interface (Func<ISoftDelete, ...>) applied to a concrete
			// entity must be adapted to the entity type before Queryable.Where<DetailClass>, otherwise query build
			// throws ArgumentException. This declares only a lambda filter, exercising the lambda-only fast path.

			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<DetailClass>().HasAttribute(new QueryFilterAttribute
			{
				FilterKey    = SoftDeleteKey,
				FilterLambda = (Expression<Func<ISoftDelete, MyDataContext, bool>>)((e, dc) => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted)
			});

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				db.IsSoftDeleteFilterEnabled = true;

				var result = db.GetTable<DetailClass>().ToList();

				result.ShouldAllBe(e => !e.IsDeleted);
				result.Count.ShouldBeLessThan(testData.Item3.Length);
			}
		}

		[Test]
		public void NamedFilter_InterfaceTypedLambda_WithFunc_DynamicPath([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			// Same interface-typed lambda regression on the dynamic-accessor path: pairing the interface-typed
			// lambda filter with a func filter on the same entity forces the func branch of ApplyQueryFilters,
			// which must apply the same entity-type adaptation as the fast path.

			var testData = GenerateTestData();

			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<DetailClass>().HasAttribute(new QueryFilterAttribute
			{
				FilterKey    = SoftDeleteKey,
				FilterLambda = (Expression<Func<ISoftDelete, MyDataContext, bool>>)((e, dc) => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted)
			});
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey, (Func<IQueryable<DetailClass>, MyDataContext, IQueryable<DetailClass>>)((q, dc) => q.Where(e => e.Id < 500)));

			builder.Build();

			using var db = new MyDataContext(context, builder.MappingSchema);
			using (db.CreateLocalTable(testData.Item3))
			{
				db.IsSoftDeleteFilterEnabled = true;

				var result = db.GetTable<DetailClass>().ToList();

				result.ShouldAllBe(e => !e.IsDeleted && e.Id < 500);
				result.Count.ShouldBeLessThan(testData.Item3.Length);
			}
		}

		[Test]
		public void QueryFilters_Introspection_ShapeOrderAndDefaultSlot()
		{
			// Directly asserts the public introspection surface (EntityDescriptor.QueryFilters / EntityQueryFilter)
			// rather than going through query results: entry count, declaration order, per-entry key, and which
			// entries carry FilterLambda vs FilterFunc. No DB roundtrip needed.

			var builder = new FluentMappingBuilder(new MappingSchema());

			// Declaration order: anonymous predicate, named predicate, named func.
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>((e, dc) => !e.IsDeleted);
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (e, dc) => !e.IsDeleted);
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey, (q, dc) => q.Where(e => e.Id < 500));

			builder.Build();

			var ed = builder.MappingSchema.GetEntityDescriptor(typeof(DetailClass));

			ed.QueryFilters.Count.ShouldBe(3);
			ed.QueryFilters.Select(f => f.FilterKey).ShouldBe(new[] { "", SoftDeleteKey, IdRangeKey });

			var anon = ed.QueryFilters[0];
			anon.FilterLambda.ShouldNotBeNull();
			anon.FilterFunc.ShouldBeNull();

			var soft = ed.QueryFilters[1];
			soft.FilterLambda.ShouldNotBeNull();
			soft.FilterFunc.ShouldBeNull();

			var idRange = ed.QueryFilters[2];
			idRange.FilterLambda.ShouldBeNull();
			idRange.FilterFunc.ShouldNotBeNull();

			// Legacy single-slot accessors mirror the default (anonymous, empty-key) entry.
			ed.QueryFilterLambda.ShouldBeSameAs(anon.FilterLambda);
			ed.QueryFilterFunc.ShouldBeNull();
		}

		[Test]
		public void QueryFilters_Introspection_NullRemovesEntry()
		{
			var builder = new FluentMappingBuilder(new MappingSchema());

			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (e, dc) => !e.IsDeleted);
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(IdRangeKey, (q, dc) => q.Where(e => e.Id < 500));
			// Null under an existing key removes that entry from the collection.
			builder.Entity<DetailClass>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (Expression<Func<DetailClass, MyDataContext, bool>>?)null);

			builder.Build();

			var ed = builder.MappingSchema.GetEntityDescriptor(typeof(DetailClass));

			ed.QueryFilters.Count.ShouldBe(1);
			ed.QueryFilters.Select(f => f.FilterKey).ShouldBe(new[] { IdRangeKey });
		}

		[Test]
		public void QueryFilters_Introspection_DerivedOverridesBase()
		{
			var builder = new FluentMappingBuilder(new MappingSchema());

			// Base declares the key as a func; derived overrides the same key with a predicate lambda.
			builder.Entity<FilterBaseEntity>()   .HasQueryFilter<MyDataContext>(SoftDeleteKey, (q, dc) => q.Where(e => !e.IsDeleted));
			builder.Entity<FilterDerivedEntity>().HasQueryFilter<MyDataContext>(SoftDeleteKey, (e, dc) => !e.IsDeleted);

			builder.Build();

			var ms = builder.MappingSchema;

			// Base keeps its own func entry.
			var edBase = ms.GetEntityDescriptor(typeof(FilterBaseEntity));
			edBase.QueryFilters.Count.ShouldBe(1);
			edBase.QueryFilters[0].FilterFunc.ShouldNotBeNull();

			// Derived collapses to a single entry under the shared key, carrying the derived lambda (not the base func).
			var edDerived = ms.GetEntityDescriptor(typeof(FilterDerivedEntity));
			edDerived.QueryFilters.Count.ShouldBe(1);
			edDerived.QueryFilters[0].FilterKey.ShouldBe(SoftDeleteKey);
			edDerived.QueryFilters[0].FilterLambda.ShouldNotBeNull();
			edDerived.QueryFilters[0].FilterFunc.ShouldBeNull();
		}

		sealed class ConcreteSoftDeleteQueryFilterAttribute : QueryFilterAttribute
		{
			public ConcreteSoftDeleteQueryFilterAttribute()
			{
				FilterKey = SoftDeleteKey;

				FilterLambda =
					(Expression<Func<AttrFilteredEntity, MyDataContext, bool>>)
					((e, dc) => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted);
			}
		}

		[Table]
		[ConcreteSoftDeleteQueryFilter]
		sealed class AttrFilteredEntity
		{
			[Column] public int  Id        { get; set; }
			[Column] public bool IsDeleted { get; set; }
		}

		[Test]
		public void QueryFilterAttribute_ConcreteTypedLambda([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			// Declarative query-filter coverage: a QueryFilterAttribute subclass applied to the entity via [Attribute]
			// and discovered from CLR metadata with a bare MappingSchema (the only declarative form, since a lambda
			// can't be an attribute argument). The lambda is typed to the concrete entity, so no interface adaptation
			// is involved — this isolates the attribute-discovery + named-filter application path.

			var data = Enumerable.Range(1, 10)
				.Select(i => new AttrFilteredEntity { Id = i, IsDeleted = i % 2 == 0 })
				.ToArray();

			using var db = new MyDataContext(context, new MappingSchema());
			using (db.CreateLocalTable(data))
			{
				db.IsSoftDeleteFilterEnabled = true;

				var result = db.GetTable<AttrFilteredEntity>().ToList();

				result.ShouldAllBe(e => !e.IsDeleted);
				result.Count.ShouldBe(5);
			}
		}

		sealed class InterfaceSoftDeleteQueryFilterAttribute : QueryFilterAttribute
		{
			public InterfaceSoftDeleteQueryFilterAttribute()
			{
				FilterKey = SoftDeleteKey;

				FilterLambda =
					(Expression<Func<ISoftDelete, MyDataContext, bool>>)
					((e, dc) => !dc.IsSoftDeleteFilterEnabled || !e.IsDeleted);
			}
		}

		[Table]
		[InterfaceSoftDeleteQueryFilter]
		sealed class InterfaceAttrFilteredEntity : ISoftDelete
		{
			[Column] public int  Id        { get; set; }
			[Column] public bool IsDeleted { get; set; }
		}

		[Test]
		public void QueryFilterAttribute_InterfaceTypedLambda([IncludeDataSources(false, TestProvName.AllSQLite)] string context)
		{
			// Declarative + interface-typed: a QueryFilterAttribute subclass whose FilterLambda is typed against an
			// interface (Func<ISoftDelete, ...>), applied via [Attribute] to a concrete entity and discovered from CLR
			// metadata. Exercises both the declarative-attribute path and the TableBuilder interface->entityType lambda
			// adaptation; before that fix this threw ArgumentException at query build.

			var data = Enumerable.Range(1, 10)
				.Select(i => new InterfaceAttrFilteredEntity { Id = i, IsDeleted = i % 2 == 0 })
				.ToArray();

			using var db = new MyDataContext(context, new MappingSchema());
			using (db.CreateLocalTable(data))
			{
				db.IsSoftDeleteFilterEnabled = true;

				var result = db.GetTable<InterfaceAttrFilteredEntity>().ToList();

				result.ShouldAllBe(e => !e.IsDeleted);
				result.Count.ShouldBe(5);
			}
		}

		public enum CapturedValue
		{
			Array,
			List,
			ListInCte,
			Number,
			Object,
		}

		public enum RepeatedReference
		{
			CountPredicate,
			SelfJoin,
			Union,
			EagerLoad,
		}

		sealed class ReadableParents(int limit)
		{
			public int[] Ids { get; } = GetParentIds(limit);
		}

		static int[] GetParentIds(int limit)
		{
			return Enumerable
				.Range(1, limit)
				.ToArray();
		}

		// Reads the limit into a local first, as a filter that isolates tenants does: each call of the function gives the
		// expression a new closure.
		static IQueryable<Parent> LimitParents(IQueryable<Parent> parents, int limit, CapturedValue captured)
		{
			switch (captured)
			{
				case CapturedValue.Array:
				{
					var ids = GetParentIds(limit);
					return parents.Where(p => ids.Contains(p.ParentID));
				}

				case CapturedValue.List:
				{
					var ids = new List<int>(GetParentIds(limit));
					return parents.Where(p => ids.Contains(p.ParentID));
				}

				case CapturedValue.ListInCte:
				{
					var ids = new List<int>(GetParentIds(limit));

					return parents
						.Where(p => ids.Contains(p.ParentID))
						.AsCte();
				}

				case CapturedValue.Number:
				{
					// a plain "<= last" is compared by its parameter name and value, an expression over it is not
					var last = limit - 1;
					return parents.Where(p => p.ParentID <= last + 1);
				}

				case CapturedValue.Object:
				{
					var readable = new ReadableParents(limit);
					return parents.Where(p => readable.Ids.Contains(p.ParentID));
				}

				default:
					throw new ArgumentOutOfRangeException(nameof(captured), captured, message: null);
			}
		}

		static MappingSchema GetParentFilterSchema(Func<IQueryable<Parent>, IDataContext, IQueryable<Parent>> filter)
		{
			return new FluentMappingBuilder(new MappingSchema())
				.Entity<Parent>()
					.HasQueryFilter(filter)
				.Build()
				.MappingSchema;
		}

		// Queries that build the filtered table more than once. The rows differ for every two limits.
		static int[] ReadParents(IQueryable<Parent> parents, RepeatedReference reference)
		{
			switch (reference)
			{
				case RepeatedReference.CountPredicate:
					return [parents.Count(p => p.ParentID > 0)];

				case RepeatedReference.SelfJoin:
				{
					var query = parents
						.Where(p => parents.Any(o => o.ParentID > p.ParentID))
						.Select(p => p.ParentID);

					return query
						.ToArray()
						.OrderBy(id => id)
						.ToArray();
				}

				case RepeatedReference.Union:
				{
					var last = parents
						.Where(p => p.ParentID >= 3)
						.Select(p => p.ParentID);

					var query = parents
						.Where(p => p.ParentID < 3)
						.Select(p => p.ParentID)
						.Union(last);

					return query
						.ToArray()
						.OrderBy(id => id)
						.ToArray();
				}

				case RepeatedReference.EagerLoad:
				{
					var query = parents
						.Select(p => p.Children
							.Select(c => c.ChildID)
							.ToList());

					return query
						.ToArray()
						.SelectMany(ids => ids)
						.OrderBy(id => id)
						.ToArray();
				}

				default:
					throw new ArgumentOutOfRangeException(nameof(reference), reference, message: null);
			}
		}

		int[] ExpectedParents(int limit, RepeatedReference reference)
		{
			var parents = Parent
				.Where(p => p.ParentID <= limit)
				.AsQueryable();

			return ReadParents(parents, reference);
		}

		// A query that refers to a filtered table more than once: every reference takes the value the filter function
		// captured for the executing context, not the one it captured when the query was built.
		// Query-cache behaviour, independent of the provider.
		[Test, QueryCacheTest]
		public void FunctionFilterCapturedValue(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string            context,
			[Values]                                           CapturedValue     captured,
			[Values]                                           RepeatedReference reference)
		{
			Query.ClearCaches();

			var limits = new Dictionary<IDataContext, int>();
			var ms     = GetParentFilterSchema((q, dc) => LimitParents(q, limits[dc], captured));

			using var db2 = GetDataContext(context, ms);
			using var db3 = GetDataContext(context, ms);

			limits.Add(db2, 2);
			limits.Add(db3, 3);

			AssertRows(db2, "limit 2");

			var misses = GetMissCount();

			AssertRows(db3, "limit 3");
			AssertRows(db2, "limit 2 again");

			GetMissCount()
				.ShouldBe(misses, "the second context reuses the query");

			void AssertRows(IDataContext db, string message)
			{
				ReadParents(db.GetTable<Parent>(), reference)
					.ShouldBe(ExpectedParents(limits[db], reference), message);
			}

			static long GetMissCount() => Query<int>.CacheMissCount + Query<List<int>>.CacheMissCount;
		}

		static readonly Func<IDataContext, IQueryable<int>> _compiledParentIds = CompiledQuery.Compile((IDataContext db) => db
			.GetTable<Parent>()
			.Select(p => p.ParentID));

		static readonly Func<IDataContext, IQueryable<int>> _compiledParentsBelowAnother = CompiledQuery.Compile((IDataContext db) => db
			.GetTable<Parent>()
			.Where(p => db.GetTable<Parent>().Any(o => o.ParentID > p.ParentID))
			.Select(p => p.ParentID));

		static readonly Func<IDataContext, int> _compiledParentCount = CompiledQuery.Compile((IDataContext db) => db
			.GetTable<Parent>()
			.Count());

		// A compiled query, even with one reference to the filtered table, takes the value the filter function captures for
		// the context of each call.
		// Query-cache behaviour, independent of the provider.
		[Test, QueryCacheTest]
		public void FunctionFilterCapturedValueInCompiledQuery(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string        context,
			[Values]                                           CapturedValue captured)
		{
			Query.ClearCaches();

			var limits = new Dictionary<IDataContext, int>();
			var ms     = GetParentFilterSchema((q, dc) => LimitParents(q, limits[dc], captured));

			using var db2 = GetDataContext(context, ms);
			using var db3 = GetDataContext(context, ms);

			limits.Add(db2, 2);
			limits.Add(db3, 3);

			AssertRows(db2, "limit 2");
			AssertRows(db3, "limit 3");
			AssertRows(db2, "limit 2 again");

			void AssertRows(IDataContext db, string message)
			{
				var limit = limits[db];

				_compiledParentIds(db)
					.ToArray()
					.ShouldBe(Enumerable.Range(1, limit), ignoreOrder: true, message);

				_compiledParentsBelowAnother(db)
					.ToArray()
					.ShouldBe(Enumerable.Range(1, limit - 1), ignoreOrder: true, message);

				_compiledParentCount(db)
					.ShouldBe(limit, message);
			}
		}

		// The function chooses the condition in C#: a query compiled for a context without a limit is not reused for a
		// context with one, and each finds its own query again.
		// Query-cache behaviour, independent of the provider.
		[Test, QueryCacheTest]
		public void FunctionFilterConditionInCompiledQuery([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			Query.ClearCaches();

			var limits = new Dictionary<IDataContext, int?>();
			var ms     = GetParentFilterSchema((q, dc) => limits[dc] is { } limit
				? LimitParents(q, limit, CapturedValue.List)
				: q);

			using var all = GetDataContext(context, ms);
			using var db2 = GetDataContext(context, ms);

			limits.Add(all, null);
			limits.Add(db2, 2);

			var allInfo = AssertRows(all, "no limit");
			var db2Info = AssertRows(db2, "limit 2");

			AssertRows(all, "no limit again")
				.ShouldBeSameAs(allInfo);
			AssertRows(db2, "limit 2 again")
				.ShouldBeSameAs(db2Info);

			object AssertRows(IDataContext db, string message)
			{
				var query    = _compiledParentIds(db);
				var expected = Parent
					.Where(p => limits[db] is not { } limit || p.ParentID <= limit)
					.Select(p => p.ParentID);

				query
					.ToArray()
					.ShouldBe(expected, ignoreOrder: true, message);

				return query.GetCompiledQueryInfo();
			}
		}

		// The IQueryable a compiled query returned, enumerated again after the value changed, follows it. The function runs
		// once for each enumeration of a query that is built already.
		// Query-cache behaviour, independent of the provider.
		[Test, QueryCacheTest]
		public void FunctionFilterCompiledQueryEnumeratedAgain([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			Query.ClearCaches();

			var limit = 2;
			var calls = 0;

			var ms = GetParentFilterSchema((q, _) =>
			{
				calls++;
				return LimitParents(q, limit, CapturedValue.List);
			});

			using var db = GetDataContext(context, ms);

			AssertRows(_compiledParentIds(db), "built");

			calls = 0;

			var query = _compiledParentIds(db);

			AssertRows(query, "another call");
			calls.ShouldBe(1, "another call");

			limit = 3;

			AssertRows(query, "enumerated again");
			calls.ShouldBe(2, "enumerated again");

			void AssertRows(IQueryable<int> parents, string message)
			{
				parents
					.ToArray()
					.ShouldBe(Enumerable.Range(1, limit), ignoreOrder: true, message);
			}
		}

		// The same for a statement that changes rows: its target and its subquery take the executing context's value.
		// Query-cache behaviour, independent of the provider.
		[Test, QueryCacheTest]
		public void FunctionFilterCapturedValueInDelete([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			Query.ClearCaches();

			var limit = 0;
			var ms    = GetParentFilterSchema((q, _) => LimitParents(q, limit, CapturedValue.List));

			using var db    = GetDataContext(context, ms);
			using var table = db.CreateLocalTable("ParentsToDelete", Parent.Where(p => p.ParentID <= 4));

			// every readable parent but the last one is deleted: 1, then 2 and 3
			foreach (var readable in new[] { 2, 4 })
			{
				limit = readable;

				table
					.Where(p => table.Any(o => o.ParentID > p.ParentID))
					.Delete();

				var left = table
					.IgnoreFilters()
					.Select(p => p.ParentID)
					.ToArray();

				left
					.OrderBy(id => id)
					.ShouldBe(Enumerable.Range(readable, 5 - readable), $"limit {readable}");
			}
		}

		// What the filter function reads changes while the query is built, after the first call: no execution mixes two
		// limits, then or when the query is reused.
		// Query-cache behaviour, independent of the provider.
		[Test, QueryCacheTest]
		public void FunctionFilterStateChangedDuringBuild(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string context,
			[Values]                                           bool   otherShape)
		{
			Query.ClearCaches();

			var limits = new Queue<int>();

			var ms = GetParentFilterSchema((q, _) =>
			{
				var limit = limits.Count > 1 ? limits.Dequeue() : limits.Peek();
				var ids   = new List<int>(GetParentIds(limit));

				return otherShape && limit == 3
					? q.Where(p => p.ParentID > 0 && ids.Contains(p.ParentID))
					: q.Where(p => ids.Contains(p.ParentID));
			});

			using var db = GetDataContext(context, ms);

			AssertRows("changed after the first call", 2, 3);
			AssertRows("limit 2",                      2);
			AssertRows("limit 3",                      3);
			AssertRows("limit 2 again",                2);

			void AssertRows(string message, params int[] states)
			{
				limits.Clear();

				foreach (var state in states)
					limits.Enqueue(state);

				ReadParents(db.GetTable<Parent>(), RepeatedReference.Union)
					.ShouldBe(ExpectedParents(states[0], RepeatedReference.Union), message);
			}
		}

		// The function may load what it captures: it runs once for a query, however many references the query has.
		// Query-cache behaviour, independent of the provider.
		[Test, QueryCacheTest]
		public void FunctionFilterCalledOncePerExecution(
			[IncludeDataSources(true, TestProvName.AllSQLite)] string            context,
			[Values]                                           RepeatedReference reference)
		{
			Query.ClearCaches();

			var calls = 0;

			var ms = GetParentFilterSchema((q, _) =>
			{
				calls++;
				return LimitParents(q, 2, CapturedValue.List);
			});

			using var db = GetDataContext(context, ms);

			ReadParents(db.GetTable<Parent>(), reference);
			calls.ShouldBe(1, "built");

			ReadParents(db.GetTable<Parent>(), reference);
			calls.ShouldBe(2, "reused");
		}

#if !NETFRAMEWORK
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5069")]
		public void AssociationAsInterfaceMethod([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			var ms = InterfaceEntityFilterModel.ModelBuilderExtensions.ApplyEntityFilters();

			using var db = GetDataContext(context, ms);
			using var t1 = db.CreateLocalTable<InterfaceEntityFilterModel.EntityFilterUser>();
			using var t2 = db.CreateLocalTable<InterfaceEntityFilterModel.EntityFilterAccount>();

			var q = t2
				.Take(1)
				.Select(x => x.GetOwnerUsers());

			_ = q.ToList();
		}

		sealed class InterfaceEntityFilterModel
		{
			static int? UserId { get; set; } = 123;

			public interface IBaseEntity;

			public interface IIdentifiable<T> : IBaseEntity
			{
				T Id { get; set; }
			}

			[EntityFilter(typeof(IUserOwned<>), nameof(Filter))]
			public interface IUserOwned<out TOwner>
				where TOwner : IIdentifiable<int>
			{
				TOwner[] GetOwnerUsers();

				private static IQueryable<T> Filter<T>(IQueryable<T> q, IDataContext dbCtx)
					where T : IUserOwned<IIdentifiable<int>>
					=> q.Where(x => x.GetOwnerUsers().Any(y => y.Id == UserId));
			}

			public class EntityFilterAccount : IBaseEntity, IIdentifiable<int>, IUserOwned<EntityFilterUser>
			{
				[PrimaryKey]
				public int Id { get; set; }

				[Column]
				public int UserId { get; set; }

				[Association(CanBeNull = false, ThisKey = nameof(UserId), OtherKey = nameof(EntityFilterUser.Id))]
				public EntityFilterUser User { get; } = null!;

				[Association(ThisKey = nameof(UserId), OtherKey = nameof(EntityFilterUser.Id), CanBeNull = false)]
				public EntityFilterUser[] GetOwnerUsers() => null!;
			}

			public class EntityFilterUser : IBaseEntity, IIdentifiable<int>
			{
				[PrimaryKey]
				public int Id { get; set; }

				[Association(ThisKey = nameof(Id), OtherKey = nameof(EntityFilterAccount.UserId))]
				public EntityFilterAccount[] Accounts { get; } = null!;
			}

			[AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface, AllowMultiple = true)]
			public class EntityFilterAttribute(Type providerType, string propertyName) : Attribute
			{
				public Type ProviderType { get; } = providerType;

				public string PropertyName { get; } = propertyName;
			}

			internal static class EntityFilterHelper
			{
				public static Func<IQueryable<TEntity>, IDataContext, IQueryable<TEntity>>?
					GetEntityFilter<TEntity>()
				{
					var filters = FindAllInheritances(typeof(TEntity))
						.SelectMany(
							x => x
								.GetAttributes<EntityFilterAttribute>()
								.Select(y => (InheritType: x, Attribute: y)))
						.Select(x => GetLambda<TEntity>(x.InheritType, x.Attribute))
						.ToArray();

					return filters.Any()
						? (q, dbCtx) => filters.Aggregate(q, (currQ, nextFunc) => nextFunc(currQ, dbCtx))
						: null;
				}

				private static HashSet<Type> FindAllInheritances(Type entityType)
				{
					var relevantTypes = new HashSet<Type>();
					var processQueue = new Queue<Type>();

					processQueue.Enqueue(entityType);

					while (processQueue.TryDequeue(out var processType))
					{
						if (processType.BaseType != null)
							processQueue.Enqueue(processType.BaseType);

						foreach (var iFace in processType.GetInterfaces())
							processQueue.Enqueue(iFace);

						relevantTypes.Add(processType);
					}

					return relevantTypes;
				}

				private static Func<IQueryable<TEntity>, IDataContext, IQueryable<TEntity>> GetLambda<TEntity>(
					Type inheritType,
					EntityFilterAttribute entityFilter)
				{
					var providerType = entityFilter.ProviderType;

					if (providerType.IsGenericType)
						providerType = providerType.MakeGenericType(inheritType.GetGenericArguments());

					var methodInfo = providerType
						.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
						.FirstOrDefault(m => m.Name == entityFilter.PropertyName && m.IsGenericMethodDefinition)
						?.MakeGenericMethod(typeof(TEntity))
						?? throw new ArgumentException($"Method '{entityFilter.PropertyName}' not found in type '{providerType.FullName}' or is not a generic method definition.");

					var qParam = Expression.Parameter(typeof(IQueryable<TEntity>), "q");
					var dbCtxParam = Expression.Parameter(typeof(IDataContext), "dbCtx");

					var methodCall = Expression.Call(null, methodInfo, qParam, dbCtxParam);

					var lambda = Expression.Lambda<Func<IQueryable<TEntity>, IDataContext, IQueryable<TEntity>>>(
						methodCall,
						qParam,
						dbCtxParam);

					return lambda.Compile();
				}
			}

			public static class ModelBuilderExtensions
			{
				public static MappingSchema ApplyEntityFilters()
				{
					var ms = new MappingSchema();

					var builder = new FluentMappingBuilder(ms);
					var baseEntityType = typeof(IBaseEntity);

					ProcessEntity<EntityFilterAccount>(builder);
					ProcessEntity<EntityFilterUser>(builder);

					builder.Build();

					return ms;
				}

				private static void ProcessEntity<TEntity>(FluentMappingBuilder builder)
				{
					var filter = EntityFilterHelper.GetEntityFilter<TEntity>();

					if (filter != null)
						builder.Entity<TEntity>().HasQueryFilter(filter);
				}
			}
		}
#endif
	}
}
