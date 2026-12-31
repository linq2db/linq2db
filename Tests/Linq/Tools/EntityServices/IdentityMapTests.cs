using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.Internal.Linq;
using LinqToDB.Mapping;
using LinqToDB.Tools.EntityServices;

using NUnit.Framework;

using Tests.Model;

namespace Tests.Tools.EntityServices
{
	[TestFixture]
	public class IdentityMapTests : TestBase
	{
		[Test]
		public void IdentityTest()
		{
			using var db = new TestDataConnection();
			using var map = new IdentityMap(db);
			var p1 = db.Person.First(p => p.ID == 1);
			var p2 = db.Person.First(p => p.ID == 1);
			var p3 = db.Person.First(p => p.ID == 2);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(p2, Is.SameAs(p1));

				Assert.That(
					map.GetEntityEntries<Person>().Select(ee => new { ee.Entity, StoreCount = ee.DBCount, ee.CacheCount }),
					Is.EquivalentTo(new[]
					{
						new { Entity = p1, StoreCount = 2, CacheCount = 0 },
						new { Entity = p3, StoreCount = 1, CacheCount = 0 },
					}));
			}

			var c1 = db.Child.First(p => p.ParentID == 1 && p.ChildID == 11);
			var c2 = db.Child.First(p => p.ParentID == 1 && p.ChildID == 11);
			var c3 = db.Child.First(p => p.ParentID == 2 && p.ChildID == 21);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(c2, Is.SameAs(c1));

				Assert.That(
					map.GetEntityMap<Child>().Entities?.Select(ee => new { ee.Value.Entity, StoreCount = ee.Value.DBCount, ee.Value.CacheCount }),
					Is.EquivalentTo(new[]
					{
						new { Entity = c1, StoreCount = 2, CacheCount = 0 },
						new { Entity = c3, StoreCount = 1, CacheCount = 0 },
					}));
			}
		}

		[Test]
		public void GetEntityTest()
		{
			using var db = new TestDataConnection();
			using var map = new IdentityMap(db);
			var p1 = db.Person.First(p => p.ID == 1);
			var p2 = map.GetEntity<Person>(1);
			var p3 = map.GetEntity<Person>(new { ID = 1 });
			using (Assert.EnterMultipleScope())
			{
				Assert.That(p2, Is.SameAs(p1));
				Assert.That(p3, Is.SameAs(p1));
			}

			var p4 = map.GetEntity<Person>(2)!;
			var p5 = map.GetEntity<Person>(new { ID = 3L })!;

			Assert.That(
				map.GetEntityEntries<Person>().Select(ee => new { ee.Entity, StoreCount = ee.DBCount, ee.CacheCount }),
				Is.EquivalentTo(new[]
				{
						new { Entity = p1, StoreCount = 1, CacheCount = 2 },
						new { Entity = p4, StoreCount = 1, CacheCount = 0 },
						new { Entity = p5, StoreCount = 1, CacheCount = 0 },
				}));

			var c1 = map.GetEntity<Child>(new { ParentID = 1, ChildID = 11 });

			Assert.That(
				map.GetEntityMap<Child>().Entities?.Values.Select(ee => new { ee.Entity, StoreCount = ee.DBCount, ee.CacheCount }),
				Is.EquivalentTo(new[]
				{
						new { Entity = c1, StoreCount = 1, CacheCount = 0 },
				}));
		}

		// The entity descriptor is built before the caches are cleared and the key comparer after it, and the caches are cleared
		// again while the map is in use: the map must still tell the rows apart. It clears the process-wide caches.
		[NonParallelizable]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6933")]
		public void IdentityWhenCachesAreCleared()
		{
			using var db = new TestDataConnection();

			_ = db.Person.First(p => p.ID == 1);

			Query.ClearCaches();

			using var map = new IdentityMap(db);

			var p1 = db.Person.First(p => p.ID == 1);

			Query.ClearCaches();

			var p2 = db.Person.First(p => p.ID == 1);
			var p3 = db.Person.First(p => p.ID == 2);
			var p4 = map.GetEntity<Person>(2);

			var entries = map
				.GetEntityEntries<Person>()
				.Select(ee => new { ee.Entity, StoreCount = ee.DBCount, ee.CacheCount });

			using (Assert.EnterMultipleScope())
			{
				Assert.That(p2, Is.SameAs(p1));
				Assert.That(p4, Is.SameAs(p3));

				Assert.That(
					entries,
					Is.EquivalentTo(new[]
					{
						new { Entity = p1, StoreCount = 2, CacheCount = 0 },
						new { Entity = p3, StoreCount = 1, CacheCount = 1 },
					}));
			}
		}

		sealed class IdentityMapRow
		{
			[PrimaryKey] public int Id    { get; set; }
			             public int Value { get; set; }
		}

		// IdentityMap needs a DataConnection, so there is no remote variant.
		[ActiveIssue(6396, ErrorMessage = "Expected: not same as <Tests.Tools.EntityServices.IdentityMapTests+IdentityMapRow>", Details = "IdentityMap keys entities by CLR type only, so the same key from a second table returns the first table's object; measured on all local providers")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6396")]
		public void SameKeyFromDifferentTablesAreSeparateEntities([DataSources(false)] string context)
		{
			using var db     = GetDataConnection(context);
			using var tableA = db.CreateLocalTable("IdentityMapRowA", new[] { new IdentityMapRow { Id = 2, Value = 100 } });
			using var tableB = db.CreateLocalTable("IdentityMapRowB", new[] { new IdentityMapRow { Id = 2, Value = 200 } });
			using var map    = new IdentityMap(db);

			var a = tableA.First(x => x.Id == 2);
			var b = tableB.First(x => x.Id == 2);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(b, Is.Not.SameAs(a));
				Assert.That(a.Value, Is.EqualTo(100));
				Assert.That(b.Value, Is.EqualTo(200));
			}
		}

		[Test]
		public void NegativeTest()
		{
			using var db = new DataConnection();
			using var map = new IdentityMap(db);
			Assert.That(() => map.GetEntity<Person>(new { ID1 = 1 }), Throws.TypeOf<LinqToDBConvertException>());
		}

		[Test]
		public async Task CompiledQueryTest()
		{
			await using var db  = new TestDataConnection();
			using       var map = new IdentityMap(db);

			var query = CompiledQuery.Compile<TestDataConnection,CancellationToken,Task<List<Person>>>(static (db, ct) => db.Person.Where(p => p.ID == 1).ToListAsync(ct));

			var result1 = await query(db, default);
			var result2 = await query(db, default);

			Assert.That(result1[0], Is.SameAs(result2[0]));
		}
	}
}
