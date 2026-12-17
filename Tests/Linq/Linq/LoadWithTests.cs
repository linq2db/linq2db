using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;
using System.Transactions;

using LinqToDB;
using LinqToDB.Async;
using LinqToDB.Data;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class LoadWithTests : TestBase
	{
		[Test]
		public void LoadWith1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from t in db.Child.LoadWith(p => p.Parent)
					select t;

			var ch = q.First();

			Assert.That(ch.Parent, Is.Not.Null);
		}

		// LoadWith returns a wrapper over linq2db query, so linq2db-only extensions must still see the
		// query behind it instead of rejecting it as a non-linq2db IQueryable.
		[Test]
		public void LoadWithQueryIsLinqToDbSource([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child.LoadWith(c => c.Parent);

			query.ToSqlQuery().Sql.ShouldNotBeNullOrWhiteSpace();

			var child = query.ElementAtOrDefault(() => 0);

			child.ShouldNotBeNull();
			child.Parent.ShouldNotBeNull();
		}

		[Test]
		public void LoadWithAsTable1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from t in db.Child.LoadWithAsTable(p => p.Parent)
					select t;

			var ch = q.First();

			Assert.That(ch.Parent, Is.Not.Null);
		}

		[Test]
		public void LoadWith2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from t in db.GrandChild.LoadWith(p => p.Child!.Parent)
					select t;

			var ch = q.First();

			Assert.That(ch.Child, Is.Not.Null);
			Assert.That(ch.Child!.Parent, Is.Not.Null);
		}

		[Test]
		public void LoadWithAsTable2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from t in db.GrandChild.LoadWithAsTable(p => p.Child!.Parent)
					select t;

			var ch = q.First();

			Assert.That(ch.Child, Is.Not.Null);
			Assert.That(ch.Child!.Parent, Is.Not.Null);
		}

		[Test]
		public void LoadWithAsTable4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from t in db.Parent.LoadWithAsTable(p => p.Children.First().Parent)
					select t;

			var ch = q.FirstOrDefault()!;

			Assert.That(ch.Children[0].Parent, Is.Not.Null);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void LoadWith3([DataSources] string context)
		{
			var ms = new MappingSchema();
			ms.SetConvertExpression<IEnumerable<Child>, ImmutableList<Child>>(t => ImmutableList.Create(t.ToArray()));

			using var db = GetDataContext(context, ms);
			var q =
					from p in db.Parent.LoadWith(p => p.Children3)
					select new
					{
						p.GrandChildren.Count,
						p
					};

			var ch = q.ToList().Select(t => t.p).SelectMany(p => p.Children3).FirstOrDefault();

			Assert.That(ch, Is.Not.Null);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void LoadWithAsTable3([DataSources] string context)
		{
			var ms = new MappingSchema();

			ms.SetConvertExpression<IEnumerable<Child>, ImmutableList<Child>>(t => ImmutableList.Create(t.ToArray()));

			using var db = GetDataContext(context, ms);
			var q =
					from p in db.Parent.LoadWithAsTable(p => p.Children3)
					select new
					{
						p.GrandChildren.Count,
						p
					};

			var ch = q.ToList().Select(t => t.p).SelectMany(p => p.Children3).FirstOrDefault();

			Assert.That(ch, Is.Not.Null);
		}

		sealed class EnumerableToImmutableListConvertProvider<T> : IGenericInfoProvider
		{
			public void SetInfo(MappingSchema mappingSchema)
			{
				mappingSchema.SetConvertExpression<IEnumerable<T>,ImmutableList<T>>(
					t => ImmutableList.Create(t.ToArray()));
			}
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void LoadWith4([DataSources] string context)
		{
			var ms = new MappingSchema();
			ms.SetGenericConvertProvider(typeof(EnumerableToImmutableListConvertProvider<>));

			using var db = GetDataContext(context, ms);
			var q =
					from p in db.Parent.LoadWith(p => p.Children3)
					select new
					{
						p.GrandChildren.Count,
						p
					};

			var ch = q.ToList().Select(t => t.p).SelectMany(p => p.Children3).FirstOrDefault();

			Assert.That(ch, Is.Not.Null);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void LoadWith5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent.LoadWith(p => p.Children.First().GrandChildren[0].Child!.Parent)
					select new
					{
						p.GrandChildren.Count,
						p
					};

			var ch = q.ToList().Select(t => t.p).SelectMany(p => p.Children).SelectMany(p => p.GrandChildren).FirstOrDefault()!;

			Assert.That(ch, Is.Not.Null);
			Assert.That(ch.Child, Is.Not.Null);
			Assert.That(ch.Child!.Parent, Is.Not.Null);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void LoadWith6([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Child.LoadWith(p => p.GrandChildren2[0].Child!.Parent)
					select new
					{
						p.GrandChildren.Count,
						p
					};

			var ch = q.ToList().Select(t => t.p).SelectMany(p => p.GrandChildren2).FirstOrDefault()!;

			Assert.That(ch, Is.Not.Null);
			Assert.That(ch.Child, Is.Not.Null);
			Assert.That(ch.Child!.Parent, Is.Not.Null);
		}

		[Test]
		public void LoadWith7([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Child.LoadWith(p => p.GrandChildren2[0].Child!.Parent)
					select new
					{
						p.GrandChildren.Count,
						p
					};

			var ch = q.Select(t => t.p).SelectMany(p => p.GrandChildren2).FirstOrDefault()!;

			Assert.That(ch, Is.Not.Null);
			Assert.That(ch.Child, Is.Not.Null);
			Assert.That(ch.Child!.Parent, Is.Not.Null);
		}

		[Test]
		public void LoadWith8([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.GrandChild.LoadWith(p => p.Child!.GrandChildren[0].Child!.Parent)
					select p;

			var ch = q.SelectMany(p => p.Child!.GrandChildren).FirstOrDefault()!;

			Assert.That(ch, Is.Not.Null);
			Assert.That(ch.Child, Is.Not.Null);
			Assert.That(ch.Child!.Parent, Is.Not.Null);
		}

		[Test]
		public void LoadWith9([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.GrandChild.LoadWith(p => p.Child!.GrandChildren)
					select p;

			var ch = q.SelectMany(p => p.Child!.GrandChildren).FirstOrDefault()!;

			Assert.That(ch, Is.Not.Null);
			Assert.That(ch.Child, Is.Null);
		}

		[Test]
//		[Timeout(15000)]
		public void LoadWith10([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent.LoadWith(p => p.Children)
					where p.ParentID < 2
					select p;

			for (var i = 0; i < 100; i++)
			{
				var _ = q.ToList();
			}
		}

		[Test]
		public void LoadWith11([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent.LoadWith(p => p.Children).LoadWith(p => p.GrandChildren)
					where p.ParentID < 2
					select p;

			foreach (var parent in q)
			{
				using (Assert.EnterMultipleScope())
				{
					Assert.That(parent.Children, Is.Not.Null);
					Assert.That(parent.GrandChildren, Is.Not.Null);
					Assert.That(parent.Children, Is.Not.Empty);
					Assert.That(parent.GrandChildren, Is.Not.Empty);
					Assert.That(parent.Children3, Is.Null);
				}
			}
		}

		[Test]
		public void LoadWith12([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			var q1 =
					(from p in db.Parent.LoadWith(p => p.Children[0].Parent!.Children)
					 where p.ParentID < 2
					 select new
					 {
						 p,
					 });

			var result = q1.FirstOrDefault()!;

			result.p.Children.Single().Parent!.Children.Single();
		}

		// LoadWith12 through a hand-built IndexExpression in place of the compiler's get_Item call; Access is excluded
		// as it is for LoadWith12.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5879")]
		public void LoadWithHandBuiltIndexer([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var p     = Expression.Parameter(typeof(Parent), "p");
			var first = Expression.MakeIndex(
				Expression.Property(p, nameof(Model.Parent.Children)),
				typeof(List<Child>).GetProperty("Item"),
				[Expression.Constant(0)]);

			var path = Expression.Lambda<Func<Parent, List<Child>?>>(
				Expression.Property(Expression.Property(first, nameof(Model.Child.Parent)), nameof(Model.Parent.Children)),
				p);

			var query =
				from parent in db.Parent.LoadWith(path)
				where parent.ParentID < 2
				select parent;

			var result = query.FirstOrDefault()!;

			result.Children.Single().Parent!.Children.Single();
		}

		[Test]
		public void LoadWithFirstOrDefaultParameter([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context, [Values(2, 3)] int id)
		{
			using var db = GetDataContext(context);
			var q1 = db.Parent
					.LoadWith(p => p.Children)
					.ThenLoad(x => x.Parent)
					.ThenLoad(x => x!.Children);

			var result = q1.FirstOrDefault(p=> p.ParentID == id);
			Assert.That(result, Is.Not.Null);
			Assert.That(result!.Children[0].Parent!.Children[0].ParentID, Is.EqualTo(id));
		}

		[Test]
		public void TransactionScope([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var transaction = new TransactionScope(TransactionScopeOption.Required, new TransactionOptions { IsolationLevel = IsolationLevel.Serializable }, TransactionScopeAsyncFlowOption.Enabled);
			var result = db.Parent
					.Where(x => x.ParentID == 1)
					.Select(p => new
					{
						Id = p.ParentID,
						Children = p.Children.Select(c => new
						{
							Id = c.ChildID,
						}).ToArray()
					})
					.FirstOrDefault();

			transaction.Complete();
		}

		[Test]
		public async Task TransactionScopeAsync([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var transaction = new TransactionScope(TransactionScopeOption.Required, new TransactionOptions { IsolationLevel = IsolationLevel.Serializable }, TransactionScopeAsyncFlowOption.Enabled);
			var result = await db.Parent
					.Where(x => x.ParentID == 1)
					.Select(p => new
					{
						Id = p.ParentID,
						Children = p.Children.Select(c => new
						{
							Id = c.ChildID,
						}).ToArray()
					})
					.FirstOrDefaultAsync();

			transaction.Complete();
		}

		sealed class MainItem
		{
			[Column]
			public int Id { get; set; }
			[Column(Length = 50)]
			public string? Value { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(SubItem1.ParentId))]
			public SubItem1[] SubItems1 { get; set; } = null!;

			[Association(ThisKey = nameof(Id), OtherKey = nameof(SubItem2.ParentId))]
			public SubItem2[] SubItems2 { get; set; } = null!;
		}

		sealed class MainItem2
		{
			[Column]
			public int Id { get; set; }
			[Column(Length = 50)]
			public string? Value { get; set; }

			[Column]
			public int? MainItemId { get; set; }

			[Association(ThisKey = nameof(MainItemId), OtherKey = nameof(LoadWithTests.MainItem.Id), CanBeNull = true)]
			public MainItem? MainItem { get;set; }
		}

		sealed class SubItem1
		{
			[Column]
			public int Id { get; set; }
			[Column(Length = 50)]
			public string? Value { get; set; }
			[Column]
			public int? ParentId { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(MainItem.Id))]
			public MainItem? Parent { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(SubItem1_Sub.ParentId))]
			public SubItem1_Sub[] SubSubItems { get; set; } = null!;
		}

		sealed class SubItem1_Sub
		{
			[Column]
			public int Id { get; set; }
			[Column(Length = 50)]
			public string? Value { get; set; }
			[Column]
			public int? ParentId { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(SubItem1.Id))]
			public SubItem1? ParentSubItem { get; set; }
		}

		sealed class SubItem2
		{
			[Column]
			public int Id { get; set; }
			[Column(Length = 50)]
			public string? Value { get; set; }
			[Column]
			public int? ParentId { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(MainItem.Id))]
			public MainItem? Parent { get; set; }
		}

		Tuple<MainItem[], MainItem2[], SubItem1[], SubItem1_Sub[], SubItem2[]> GenerateTestData()
		{
			var mainItems = Enumerable.Range(0, 10).Select(i => new MainItem
			{
				Id = i,
				Value = "Main_" + i
			}).ToArray();

			var mainItems2 = Enumerable.Range(0, 5).Select(i => new MainItem2
			{
				Id = i * 2,
				Value = "Main2_" + i,
				MainItemId = i
			}).ToArray();

			var subItems1 = Enumerable.Range(0, 20).Select(i => new SubItem1
			{
				Id = i * 10,
				Value = "Sub1_" + i,
				ParentId = i % 2 == 0 ? (int?)i / 2 : null
			}).ToArray();

			var subSubItems1 = Enumerable.Range(0, 20).Select(i => new SubItem1_Sub()
			{
				Id = i * 100,
				Value = "SubSub1_" + i,
				ParentId = (i * 10) / 3
			}).ToArray();

			var subItems2 = Enumerable.Range(0, 20).Select(i => new SubItem2
			{
				Id = i * 10,
				Value = "Sub2_" + i,
				ParentId = i % 2 == 0 ? (int?)i / 2 : null
			}).ToArray();

			return Tuple.Create(mainItems, mainItems2, subItems1, subSubItems1, subItems2);
		}

		[Test]
		public void LoadWithAndFilter([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();

			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			using (db.CreateLocalTable(testData.Item4))
			using (db.CreateLocalTable(testData.Item5))
			{
				var filterQuery = from m in db.GetTable<MainItem>()
					from m2 in db.GetTable<MainItem2>().InnerJoin(m2 => m2.Id == m.Id)
					from mm in db.GetTable<MainItem2>().InnerJoin(mm => mm.Id == m2.Id)
					where m.Id > 1
					select m;

				var query = filterQuery
					.LoadWith(m => m.SubItems1)
					.ThenLoad(c => c.SubSubItems)
					.ThenLoad(ss => ss.ParentSubItem)
					.LoadWith(m => m.SubItems2);

				var result = query.OrderBy(_ => _.Id).ToArray();
				foreach (var item in result)
				{
					item.SubItems1 = item.SubItems1.OrderBy(_ => _.Id).ToArray();
					item.SubItems2 = item.SubItems2.OrderBy(_ => _.Id).ToArray();
					foreach (var subItem in item.SubItems1)
						subItem.SubSubItems = subItem.SubSubItems.OrderBy(_ => _.Id).ToArray();
				}

				Assert.That(result[0].SubItems1[0].SubSubItems[0].ParentSubItem, Is.Not.Null);

				var query2 = filterQuery
					.LoadWith(m => m.SubItems1, q => q.Where(e => e.Value == e.Value))
					.ThenLoad(c => c.SubSubItems, q => q.Where(e => e.Value == e.Value))
					.ThenLoad(ss => ss.ParentSubItem, q => q.Where(e => e!.Value == e.Value))
					.LoadWith(m => m.SubItems2, q => q.Where(e => e.Value == e.Value))
					.ThenLoad(e => e.Parent);

				var result2 = query2.OrderBy(_ => _.Id).ToArray();
				foreach (var item in result2)
				{
					item.SubItems1 = item.SubItems1.OrderBy(_ => _.Id).ToArray();
					item.SubItems2 = item.SubItems2.OrderBy(_ => _.Id).ToArray();
					foreach (var subItem in item.SubItems1)
						subItem.SubSubItems = subItem.SubSubItems.OrderBy(_ => _.Id).ToArray();
				}

				using (Assert.EnterMultipleScope())
				{
					Assert.That(result2[0].SubItems1[0].SubSubItems[0].ParentSubItem, Is.Not.Null);
					Assert.That(result2[0].SubItems2[0].Parent, Is.Not.Null);
				}

				var query3 = filterQuery
					.LoadWith(m => m.SubItems1)
					.ThenLoad(c => c.SubSubItems)
					.ThenLoad(ss => ss.ParentSubItem)
					.LoadWith(m => m.SubItems2)
					.ThenLoad(e => e.Parent);

				var result3 = query3.OrderBy(_ => _.Id).ToArray();
				foreach (var item in result3)
				{
					item.SubItems1 = item.SubItems1.OrderBy(_ => _.Id).ToArray();
					item.SubItems2 = item.SubItems2.OrderBy(_ => _.Id).ToArray();
					foreach (var subItem in item.SubItems1)
						subItem.SubSubItems = subItem.SubSubItems.OrderBy(_ => _.Id).ToArray();
				}

				using (Assert.EnterMultipleScope())
				{
					Assert.That(result3[0].SubItems1[0].SubSubItems[0].ParentSubItem, Is.Not.Null);
					Assert.That(result3[0].SubItems2[0].Parent, Is.Not.Null);
				}
			}
		}

		[Test]
		public void LoadWithCacheAssociation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var testData = GenerateTestData();

			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			using (db.CreateLocalTable(testData.Item4))
			using (db.CreateLocalTable(testData.Item5))
			{
				var filterQuery =
					from m2 in db.GetTable<MainItem2>().LoadWith(m2 => m2.MainItem)
					where m2.MainItem != null && m2.MainItem!.SubItems1.Count() > 1
					select m2;

				var xx = filterQuery.ToArray();
			}
		}

		[Test]
		public void LoadWithAndFilteredProperty([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse, TestProvName.AllSqlServer)] string context)
		{
			var testData = GenerateTestData();

			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			using (db.CreateLocalTable(testData.Item4))
			using (db.CreateLocalTable(testData.Item5))
			{
				var filterQuery = from m in db.GetTable<MainItem>()
					where m.Id > 1
					select m;

				var query1 = filterQuery
					.LoadWith(m => m.SubItems1.Where(e => e.ParentId % 2 == 0).OrderBy(_ => _.Id).Take(2));

				var result1 = query1.OrderBy(_ => _.Id).ToArray();

				Assert.That(result1[0].SubItems1, Is.Not.Empty);

				var query2 = filterQuery
					.LoadWith(m => m.SubItems1.Where(e => e.ParentId % 2 == 0).OrderBy(_ => _.Id).Take(2),
						e => e.Where(i => i.Value!.StartsWith("Sub1_")));

				var result2 = query2.OrderBy(_ => _.Id).ToArray();

				Assert.That(result2[0].SubItems1, Is.Not.Empty);

				var query3 = filterQuery
					.LoadWith(m => m.SubItems1[0].Parent!.SubItems2.Where(e => e.ParentId % 2 == 0).OrderBy(_ => _.Id).Take(2),
						e => e.Where(i => i.Value!.StartsWith("Sub2_")));

				var result3 = query3.OrderBy(_ => _.Id).ToArray();

				Assert.That(result3[0].SubItems1[0].Parent!.SubItems2, Is.Not.Empty);

				var query3_1 = filterQuery
					.LoadWith(m => m.SubItems1)
					.ThenLoad(s => s.Parent)
					.ThenLoad(p => p!.SubItems2.Where(e => e.ParentId % 2 == 0).OrderBy(_ => _.Id).Take(2), e => e.Where(i => i.Value!.StartsWith("Sub2_")));

				var result3_1 = query3_1.OrderBy(_ => _.Id).ToArray();

				Assert.That(result3_1[0].SubItems1[0].Parent!.SubItems2, Is.Not.Empty);

				var query4 = filterQuery
					.LoadWith(m => m.SubItems1.Where(e => e.ParentId % 2 == 0),
						e => e.Where(i => i.Value!.StartsWith("Sub1_")));

				var result4 = query4.OrderBy(_ => _.Id).ToArray();

				Assert.That(result4[0].SubItems1, Is.Not.Empty);

			}
		}

		[Test]
		public void LoadWithAndQuery([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();

			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			using (db.CreateLocalTable(testData.Item4))
			using (db.CreateLocalTable(testData.Item5))
			{
				var filterQuery = from m in db.GetTable<MainItem>()
					where m.Id > 1
					select m;

				var query = filterQuery
					.LoadWith(m => m.SubItems1,
						q => q
							.Where(i => i.Id % 2 == 0)
							.Join(db.GetTable<MainItem2>(), qq => qq.Id / 10, mm => mm.Id, (qq, mm) => qq)
							.Select(qq => new SubItem1 { Id = qq.Id, Value = "QueryResult" + qq.Id })
					);

				var result = query.ToArray();

				var query2 = filterQuery
					.LoadWith(m => m.SubItems1)
					.ThenLoad(s => s.SubSubItems, q => q.Where(c => c.Id == 1).Take(2));

				var result2 = query2.ToArray();

				var mainQuery = from s in db.GetTable<SubItem1>()
					select s;

				var query3 = mainQuery
					.LoadWith(s => s.Parent, q => q.Where(p => p.Id % 3 == 0));

				var result3 = query3.ToArray();
			}
		}

		[Test]
		public void LoadWithRecursive([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();

			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			using (db.CreateLocalTable(testData.Item4))
			using (db.CreateLocalTable(testData.Item5))
			{
				var filterQuery = from m in db.GetTable<MainItem>()
					from mm in db.GetTable<MainItem2>().InnerJoin(mm => mm.Id == m.Id)
					where m.Id > 1
					select m;

				var query = filterQuery
					.LoadWith(m => m.SubItems1,
						ms => ms.LoadWith(c => c.SubSubItems, cq => cq.LoadWith(ss => ss.ParentSubItem)))
					.LoadWith(m => m.SubItems2);

				var result = query.ToArray();

				var query2 = filterQuery
					.LoadWith(m => m.SubItems1)
					.ThenLoad(si => si.SubSubItems, qsi => qsi.LoadWith(_ => _.ParentSubItem));

				var result2 = query2.ToArray();

			}
		}

		[Test]
		public void LoadWithPlain([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var testData = GenerateTestData();

			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(testData.Item1))
			using (db.CreateLocalTable(testData.Item2))
			using (db.CreateLocalTable(testData.Item3))
			using (db.CreateLocalTable(testData.Item4))
			using (db.CreateLocalTable(testData.Item5))
			{
				var filterQuery = from m in db.GetTable<MainItem2>()
					where m.Id > 1
					select m;

				var query = filterQuery
					.LoadWith(m => m.MainItem)
					.ThenLoad(m => m!.SubItems2);

				var result = query.ToArray();

			}
		}

		[Table]
		sealed class ParentRecord
		{
			[Column] public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ChildRecord.ParentId))]
			public List<ChildRecord> Children = null!;

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ChildRecord.ParentId), ExpressionPredicate = nameof(ActiveChildrenPredicate))]
			public List<ChildRecord> ActiveChildren = null!;

			public static Expression<Func<ParentRecord, ChildRecord, bool>> ActiveChildrenPredicate => (p, c) => c.IsActive;

			public static readonly ParentRecord[] Items = new[]
			{
				new ParentRecord() { Id = 1 }
			};
		}

		[Table]
		sealed class ChildRecord
		{
			[Column] public int Id        { get; set; }
			[Column] public int ParentId  { get; set; }
			[Column] public bool IsActive { get; set; }

			public static readonly ChildRecord[] Items = new[]
			{
				new ChildRecord() { Id = 11, ParentId = 1, IsActive = true  },
				new ChildRecord() { Id = 12, ParentId = 1, IsActive = false },
				new ChildRecord() { Id = 13, ParentId = 1, IsActive = true  },
			};
		}

		[Test]
		public void LoadWithAssociationPredicateExpression([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using (var db      = GetDataContext(context))
			using (var parents = db.CreateLocalTable(ParentRecord.Items))
			using (              db.CreateLocalTable(ChildRecord.Items))
			{
				var result = parents
					.LoadWith(p => p.Children)
					.LoadWith(p => p.ActiveChildren)
					.ToArray();

				Assert.That(result, Has.Length.EqualTo(1));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(result[0].Children, Has.Count.EqualTo(3));
					Assert.That(result[0].ActiveChildren, Has.Count.EqualTo(2));
				}
			}
		}

		[Table(Name = "PeopleForLoadWith")]
		public sealed class PersonX
		{
			[Column, PrimaryKey]
			public int Id { get; set; }

			[Column]
			public string? Name { get; set; }

			[Column]
			public int? ParentId { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ParentId))]
			public PersonX[]? Children { get; set; }
		}

		[Test]
		public void LoadWithChainedAfterFilter([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var data = new[]
			{
				new PersonX { Id = 1, Name = "Grandparent" }, 
				new PersonX { Id = 2, Name = "Parent", ParentId = 1 },
				new PersonX { Id = 3, Name = "Child",  ParentId = 2 }
			};

			using var db      = GetDataContext(context);
			using var parents = db.CreateLocalTable(data);

			var singleItem = parents
				.Where(p => p.Children!.Any(c => c.ParentId != null))
				.LoadWith(p => p.Children, children => children.LoadWith(child => child.Children))
				.First();

			singleItem.Children.ShouldHaveSingleItem();
			singleItem.Children[0].Children.ShouldHaveSingleItem();
			singleItem.Children![0].Children![0].Children.ShouldBeNull();
		}

		sealed class TestEntity
		{
			public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(Id))]
			public List<TestEntity>? Children;

			[Association(ThisKey = nameof(Id), OtherKey = nameof(Id))]
			public TestEntity? Child { get; set; }
		}

		// It is a compile test, not a unit test.
		private void NullableAssociationTest()
		{
			using var db = GetDataContext("");

			_ = db.GetTable<TestEntity>()
				.LoadWith(t => t.Children)
				.ThenLoad(t => t.Children)
				.ThenLoad(t => t.Children)
				.LoadWith(t => t.Children, t => t.Where(e => e.Id == 1))
				.ThenLoad(t => t.Children, t => t.Where(e => e.Id == 1))
				.ThenLoad(t => t.Child,    t => t.Where(e => e.Id == 1))
				.LoadWith(t => t.Child,    t => t.Where(e => e.Id == 1))
				;
		}
		// The filter closes over an optional value: null means "no filter". The captured set is not part
		// of the query cache key, so a plan compiled for one closure state must not be reused for another.
		// See https://github.com/linq2db/linq2db/issues/5793 - wrong in both directions: unfiltered first
		// dropped the filter, filtered first produced WHERE 1 = 0.
		static (MainItem[] main, SubItem1[] subs, SubItem1_Sub[] subSubs) OptionalFilterData()
		{
			return (
				[new MainItem { Id = 1, Value = "Main_1" }],
				[
					new SubItem1 { Id = 1, ParentId = 1, Value = "A" },
					new SubItem1 { Id = 2, ParentId = 1, Value = "B" },
				],
				[
					new SubItem1_Sub { Id = 1, ParentId = 1, Value = "A" },
					new SubItem1_Sub { Id = 2, ParentId = 1, Value = "B" },
				]);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5793"), QueryCacheTest]
		public void LoadWithOptionalFilter([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool filteredFirst)
		{
			var data = OptionalFilterData();

			using var db   = GetDataContext(context);
			using var main = db.CreateLocalTable(data.main);
			using var subs = db.CreateLocalTable(data.subs);

			// Both cases share the query shape, so the sibling case's cache entry would decide this one.
			LinqToDB.Internal.Linq.Query.ClearCaches();

			if (filteredFirst)
			{
				Values(["A"]).ShouldBe(new[] { "A" });
				Values(null).ShouldBe(new[] { "A", "B" });
			}
			else
			{
				Values(null).ShouldBe(new[] { "A", "B" });
				Values(["A"]).ShouldBe(new[] { "A" });
			}

			List<string> Values(HashSet<string>? values)
			{
				return db.GetTable<MainItem>()
					.LoadWith(m => m.SubItems1, q => q.Where(s => values == null || values.Contains(s.Value!)))
					.ToList()
					.SelectMany(m => m.SubItems1)
					.Select(s => s.Value!)
					.OrderBy(v => v)
					.ToList();
			}
		}

		// The same filter, but with a parent-level predicate over the association. That inlines the filter
		// into the main query's EXISTS as well, a second consumer of the association lambda - and the one
		// whose pre-fix symptom was total row loss: reusing a plan compiled for a non-null set collapsed
		// the parent query to WHERE 1 = 0, so it returned nothing rather than unfiltered children.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5793"), QueryCacheTest]
		public void LoadWithOptionalFilterParentPredicate([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool filteredFirst)
		{
			var data = OptionalFilterData();

			using var db   = GetDataContext(context);
			using var main = db.CreateLocalTable(data.main);
			using var subs = db.CreateLocalTable(data.subs);

			LinqToDB.Internal.Linq.Query.ClearCaches();

			if (filteredFirst)
			{
				Values(["A"]).ShouldBe(new[] { "A" });
				Values(null).ShouldBe(new[] { "A", "B" });
			}
			else
			{
				Values(null).ShouldBe(new[] { "A", "B" });
				Values(["A"]).ShouldBe(new[] { "A" });
			}

			List<string> Values(HashSet<string>? values)
			{
				return db.GetTable<MainItem>()
					.LoadWith(m => m.SubItems1, q => q.Where(s => values == null || values.Contains(s.Value!)))
					.Where(m => m.SubItems1.Any())
					.ToList()
					.SelectMany(m => m.SubItems1)
					.Select(s => s.Value!)
					.OrderBy(v => v)
					.ToList();
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/5793"), QueryCacheTest]
		public void ThenLoadOptionalFilter([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool filteredFirst)
		{
			var data = OptionalFilterData();

			using var db      = GetDataContext(context);
			using var main    = db.CreateLocalTable(data.main);
			using var subs    = db.CreateLocalTable(data.subs);
			using var subSubs = db.CreateLocalTable(data.subSubs);

			LinqToDB.Internal.Linq.Query.ClearCaches();

			if (filteredFirst)
			{
				Values(["A"]).ShouldBe(new[] { "A" });
				Values(null).ShouldBe(new[] { "A", "B" });
			}
			else
			{
				Values(null).ShouldBe(new[] { "A", "B" });
				Values(["A"]).ShouldBe(new[] { "A" });
			}

			List<string> Values(HashSet<string>? values)
			{
				return db.GetTable<MainItem>()
					.LoadWith(m => m.SubItems1)
					.ThenLoad(s => s.SubSubItems, q => q.Where(ss => values == null || values.Contains(ss.Value!)))
					.ToList()
					.SelectMany(m => m.SubItems1)
					.SelectMany(s => s.SubSubItems)
					.Select(ss => ss.Value!)
					.OrderBy(v => v)
					.ToList();
			}
		}

		// The inline form goes through LoadWithMember.FilterExpression, a different branch of
		// AssociationHelper than the loadFunc overload above.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5793"), QueryCacheTest]
		public void LoadWithInlineOptionalFilter([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool filteredFirst)
		{
			var data = OptionalFilterData();

			using var db   = GetDataContext(context);
			using var main = db.CreateLocalTable(data.main);
			using var subs = db.CreateLocalTable(data.subs);

			LinqToDB.Internal.Linq.Query.ClearCaches();

			if (filteredFirst)
			{
				Values(["A"]).ShouldBe(new[] { "A" });
				Values(null).ShouldBe(new[] { "A", "B" });
			}
			else
			{
				Values(null).ShouldBe(new[] { "A", "B" });
				Values(["A"]).ShouldBe(new[] { "A" });
			}

			List<string> Values(HashSet<string>? values)
			{
				return db.GetTable<MainItem>()
					.LoadWith(m => m.SubItems1.Where(s => values == null || values.Contains(s.Value!)))
					.ToList()
					.SelectMany(m => m.SubItems1)
					.Select(s => s.Value!)
					.OrderBy(v => v)
					.ToList();
			}
		}

		// Counterpart to the filter tests above: the same optional-filter idiom as a plain top-level
		// Where. One compiled plan serves both closure states - the filter is re-rendered from the
		// current closure on every execution rather than folded into the plan, which is exactly what a
		// LoadWith filter failed to do.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5793"), QueryCacheTest]
		public void OptionalFilterReusesPlan([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool filteredFirst)
		{
			var data = OptionalFilterData();

			using var db   = GetDataContext(context);
			using var subs = db.CreateLocalTable(data.subs);

			subs.ClearCache();

			long missAfterFirst;

			if (filteredFirst)
			{
				Values(["A"]).ShouldBe(new[] { "A" });
				missAfterFirst = subs.GetCacheMissCount();

				Values(null).ShouldBe(new[] { "A", "B" });
			}
			else
			{
				Values(null).ShouldBe(new[] { "A", "B" });
				missAfterFirst = subs.GetCacheMissCount();

				Values(["A"]).ShouldBe(new[] { "A" });
			}

			missAfterFirst.ShouldBeGreaterThan(0);
			subs.GetCacheMissCount().ShouldBe(missAfterFirst);

			List<string> Values(HashSet<string>? values)
			{
				return db.GetTable<SubItem1>()
					.Where(s => values == null || values.Contains(s.Value!))
					.ToList()
					.Select(s => s.Value!)
					.OrderBy(v => v)
					.ToList();
			}
		}

		[Table("Parent")]
		sealed class ParentWithLinkedChildren
		{
			[Column] public int  ParentID { get; set; }
			[Column] public int? Value1   { get; set; }

			[Association(QueryExpressionMethod = nameof(ChildrenExpression), CanBeNull = true)]
			public IEnumerable<ChildWithLinkedParent> Children { get; set; } = null!;

			public static Expression<Func<ParentWithLinkedChildren, IDataContext, IQueryable<ChildWithLinkedParent>>> ChildrenExpression()
			{
				return (p, db) => db.GetTable<ChildWithLinkedParent>()
					.Where(c => c.ParentID == p.ParentID)
					.OrderBy(c => c.ChildID);
			}
		}

		[Table("Child")]
		sealed class ChildWithLinkedParent
		{
			[Column] public int ParentID { get; set; }
			[Column] public int ChildID  { get; set; }

			[Association(QueryExpressionMethod = nameof(LinkedParentExpression), CanBeNull = true)]
			public Parent? LinkedParent { get; set; }

			[Association(QueryExpressionMethod = nameof(LinkedParentExpression), CanBeNull = false)]
			public Parent LinkedParentRequired { get; set; } = null!;

			[Association(QueryExpressionMethod = nameof(LinkedParentByOuterKeyExpression), CanBeNull = true)]
			public Parent? LinkedParentByOuterKey { get; set; }

			public static Expression<Func<ChildWithLinkedParent, IDataContext, IQueryable<Parent>>> LinkedParentExpression()
			{
				return (c, db) =>
					from g in db.GetTable<GrandChild>()
						.Where(g => g.ChildID == c.ChildID)
						.Take(1)
					join p in db.GetTable<Parent>() on g.ParentID equals (int?)p.ParentID
					select p;
			}

			public static Expression<Func<ChildWithLinkedParent, IDataContext, IQueryable<Parent>>> LinkedParentByOuterKeyExpression()
			{
				return (c, db) =>
					from g in db.GetTable<GrandChild>()
						.Where(g => g.ChildID == c.ChildID)
						.Take(1)
					from p in db.GetTable<Parent>()
						.Where(p => p.ParentID == c.ParentID)
						.DefaultIfEmpty()
					select p;
			}
		}

		List<(int ChildID, int? LinkedParentID)> LinkedParentExpected()
		{
			return Child
				.Select(c => (
					c.ChildID,
					GrandChild
						.Where(g => g.ChildID == c.ChildID)
						.Select(g => g.ParentID)
						.FirstOrDefault()))
				.OrderBy(c => c.ChildID)
				.ToList();
		}

		List<(int ChildID, int? LinkedParentID)> LinkedParentByOuterKeyExpected()
		{
			return Child
				.Select(c => (
					c.ChildID,
					GrandChild.Any(g => g.ChildID == c.ChildID) ? c.ParentID : (int?)null))
				.OrderBy(c => c.ChildID)
				.ToList();
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6208")]
		public void ThenLoadNullableJoinedAssociationKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var parents = db.GetTable<ParentWithLinkedChildren>()
				.LoadWith(p => p.Children)
				.ThenLoad(c => c.LinkedParent)
				.ToList();

			parents
				.SelectMany(p => p.Children)
				.Select(c => (c.ChildID, LinkedParentID: c.LinkedParent?.ParentID))
				.OrderBy(c => c.ChildID)
				.ToList()
				.ShouldBe(LinkedParentExpected());
		}

		[Test]
		public void LoadWithAfterDistinctByQueryExpression([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var parents = db.GetTable<ParentWithLinkedChildren>()
				.Distinct()
				.LoadWith(p => p.Children)
				.ToList();

			parents.Count.ShouldBe(Parent.Count());
			parents
				.Sum(p => p.Children.Count())
				.ShouldBe(Child.Count());

			// The association's query reads ParentID, which this Distinct does not select: the collection is left unloaded.
			var withoutKey = db.GetTable<ParentWithLinkedChildren>()
				.Select(p => new ParentWithLinkedChildren { Value1 = p.Value1 })
				.Distinct()
				.LoadWith(p => p.Children)
				.ToList();

			var expectedCount = Parent
				.Select(p => p.Value1)
				.Distinct()
				.Count();

			withoutKey.Count.ShouldBe(expectedCount);
			withoutKey.ShouldAllBe(p => p.Children == null);
		}

		// The filter of a LoadWith is the filter of the association, also where the association is read by the query.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void LoadWithFilterInLaterNavigation([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Parent
				.Select(p => new { p.ParentID, Count = p.Children.Count(c => c.ChildID > 20) })
				.OrderBy(r => r.ParentID)
				.ToList();

			expected
				.Sum(r => r.Count)
				.ShouldBeLessThan(Child.Count());

			db.Parent
				.LoadWith(p => p.Children, q => q.Where(c => c.ChildID > 20))
				.Select(p => new { p.ParentID, Count = p.Children.Count() })
				.OrderBy(r => r.ParentID)
				.ToList()
				.ShouldBe(expected);

			db.Parent
				.Distinct()
				.LoadWith(p => p.Children, q => q.Where(c => c.ChildID > 20))
				.Select(p => new { p.ParentID, Count = p.Children.Count() })
				.OrderBy(r => r.ParentID)
				.ToList()
				.ShouldBe(expected);

			db.Parent
				.Where(p => p.ParentID < 3)
				.Concat(db.Parent.Where(p => p.ParentID >= 3))
				.LoadWith(p => p.Children, q => q.Where(c => c.ChildID > 20))
				.Select(p => new { p.ParentID, Count = p.Children.Count() })
				.OrderBy(r => r.ParentID)
				.ToList()
				.ShouldBe(expected);
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6208")]
		public void SelectNullableJoinedAssociationKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.GetTable<ChildWithLinkedParent>()
				select new
				{
					c.ChildID,
					c.LinkedParent,
				};

			query
				.ToList()
				.Select(c => (c.ChildID, LinkedParentID: c.LinkedParent?.ParentID))
				.OrderBy(c => c.ChildID)
				.ToList()
				.ShouldBe(LinkedParentExpected());
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6208")]
		public void SelectRequiredJoinedAssociationKeepsOnlyMatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.GetTable<ChildWithLinkedParent>()
				select new
				{
					c.ChildID,
					c.LinkedParentRequired,
				};

			var expected = LinkedParentExpected()
				.Where(c => c.LinkedParentID != null)
				.ToList();

			query
				.ToList()
				.Select(c => (c.ChildID, LinkedParentID: (int?)c.LinkedParentRequired.ParentID))
				.OrderBy(c => c.ChildID)
				.ToList()
				.ShouldBe(expected);
		}

		[ThrowsForProvider("DuckDB.NET.Data.DuckDBException", TestProvName.AllDuckDB, ErrorMessage = "Not implemented Error: Non-inner join on correlated columns not supported")]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ActiveIssue(6224, Configurations = [TestProvName.AllSQLite], ErrorMessage = "no such column: c_1.ParentID")]
		[ActiveIssue(6224, Configurations = [TestProvName.AllDB2, TestProvName.AllInformix], ErrorMessage = "An ON clause")]
		[ActiveIssue(6224, Configurations = [TestProvName.AllMariaDB], ErrorMessage = "Unknown column 'c_1.ParentID' in 'ON'")]
		[ActiveIssue(6224, Configurations = [TestProvName.AllOracle11], ErrorMessage = "ORA-00904")]
		[ActiveIssue(6224, Configurations = [ProviderName.PostgreSQL92], ErrorMessage = "invalid reference to FROM-clause entry for table \"c_1\"")]
		[ActiveIssue(6224, Configurations = [ProviderName.Firebird3], ErrorMessage = "Column unknown")]
		[ActiveIssue(6224, Configurations = [TestProvName.AllClickHouse], ErrorMessage = "Correlated subqueries are not supported in JOINs")]
		[ActiveIssue(6224, Configurations = [TestProvName.AllYdb], ErrorMessage = "unknown corellation name: c_1")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6208")]
		public void SelectNullableLeftJoinedAssociationKeepsNulls([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.GetTable<ChildWithLinkedParent>()
				select new
				{
					c.ChildID,
					c.LinkedParentByOuterKey,
				};

			query
				.ToList()
				.Select(c => (c.ChildID, LinkedParentID: c.LinkedParentByOuterKey?.ParentID))
				.OrderBy(c => c.ChildID)
				.ToList()
				.ShouldBe(LinkedParentByOuterKeyExpected());
		}

		[Table]
		sealed class ClashOrg
		{
			[PrimaryKey] public int Id { get; set; }
		}

		[Table]
		sealed class ClashOrgSystem
		{
			[PrimaryKey] public int Id             { get; set; }
			[Column    ] public int SystemId       { get; set; }
			[Column    ] public int OrganisationId { get; set; }
		}

		[Table]
		sealed class ClashProductOrg
		{
			[PrimaryKey] public int Id             { get; set; }
			[Column    ] public int ProductId      { get; set; }
			[Column    ] public int OrganisationId { get; set; }

			// same name and element type as ClashSystem.Stages, different keys
			[Association(ThisKey = nameof(ProductId), OtherKey = nameof(ClashStage.ProductId))]
			public List<ClashStage> Stages { get; set; } = null!;
		}

		[Table]
		sealed class ClashProduct
		{
			[PrimaryKey] public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ClashProductOrg.ProductId))]
			public List<ClashProductOrg> Organisations { get; set; } = null!;
		}

		[Table]
		sealed class ClashStage
		{
			[PrimaryKey] public int Id        { get; set; }
			[Column    ] public int SystemId  { get; set; }
			[Column    ] public int ProductId { get; set; }

			[Association(ThisKey = nameof(ProductId), OtherKey = nameof(ClashProduct.Id))]
			public ClashProduct Product { get; set; } = null!;
		}

		[Table]
		sealed class ClashSystem
		{
			[PrimaryKey] public int Id { get; set; }

			// same name as ClashProduct.Organisations, different element type
			[Association(QueryExpressionMethod = nameof(GetOrganisations), CanBeNull = true)]
			public List<ClashOrg> Organisations { get; set; } = null!;

			[Association(ThisKey = nameof(Id), OtherKey = nameof(ClashStage.SystemId))]
			public List<ClashStage> Stages { get; set; } = null!;

			static Expression<Func<ClashSystem, IDataContext, IQueryable<ClashOrg>>> GetOrganisations()
				=> (s, db) =>
					from a in db.GetTable<ClashOrgSystem>().Where(x => x.SystemId == s.Id)
					join o in db.GetTable<ClashOrg>() on a.OrganisationId equals o.Id
					select o;
		}

		[Test]
		public void ThenLoadOnSelectManySourceWithRootMemberNameClash([DataSources] string context, [Values] bool filtered)
		{
			using var db         = GetDataContext(context);
			using var orgs       = db.CreateLocalTable(
				Enumerable
					.Range(1, 5)
					.Select(i => new ClashOrg { Id = i }));
			using var orgSystems = db.CreateLocalTable(new[]
			{
				new ClashOrgSystem { Id = 1, SystemId = 10, OrganisationId = 5 },
				new ClashOrgSystem { Id = 2, SystemId = 20, OrganisationId = 5 },
				new ClashOrgSystem { Id = 3, SystemId = 30, OrganisationId = 4 },
			});
			using var systems    = db.CreateLocalTable(new[] { new ClashSystem { Id = 10 }, new ClashSystem { Id = 20 }, new ClashSystem { Id = 30 } });
			using var stages     = db.CreateLocalTable(new[]
			{
				new ClashStage { Id = 100, SystemId = 10, ProductId = 1000 },
				new ClashStage { Id = 200, SystemId = 20, ProductId = 2000 },
			});
			using var products   = db.CreateLocalTable(new[] { new ClashProduct { Id = 1000 }, new ClashProduct { Id = 2000 } });
			using var prodOrgs   = db.CreateLocalTable(new[]
			{
				new ClashProductOrg { Id = 1, ProductId = 1000, OrganisationId = 1 },
				new ClashProductOrg { Id = 2, ProductId = 1000, OrganisationId = 3 },
				new ClashProductOrg { Id = 3, ProductId = 2000, OrganisationId = 2 },
				new ClashProductOrg { Id = 4, ProductId = 2000, OrganisationId = 4 },
			});

			var orgIds = new List<int> { 1, 2 };

			var query =
				from o in db.GetTable<ClashOrg>()
				where o.Id == 5
				from a in db.GetTable<ClashOrgSystem>()
				where a.OrganisationId == o.Id
				join s in db.GetTable<ClashSystem>() on a.SystemId equals s.Id
				select s;

			var withProduct = query
				.LoadWith(x => x.Stages)
					.ThenLoad(x => x.Product);

			IQueryable<ClashSystem> loaded = filtered
				? withProduct.ThenLoad(x => x.Organisations, x => x.Where(y => orgIds.Contains(y.OrganisationId)))
				: withProduct.ThenLoad(x => x.Organisations);

			var result = loaded
				.ToList()
				.OrderBy(s => s.Id)
				.ToList();

			result
				.Select(s => s.Id)
				.ShouldBe(new[] { 10, 20 });

			result[0].Stages
				.Single()
				.Product.Organisations
				.Select(po => po.Id)
				.OrderBy(id => id)
				.ShouldBe(filtered ? new[] { 1 } : new[] { 1, 2 });

			result[1].Stages
				.Single()
				.Product.Organisations
				.Select(po => po.Id)
				.OrderBy(id => id)
				.ShouldBe(filtered ? new[] { 3 } : new[] { 3, 4 });
		}

		[Test]
		public void ThenLoadOnSelectManySourceWithRootMemberNameAndTypeClash([DataSources] string context)
		{
			using var db         = GetDataContext(context);
			using var orgs       = db.CreateLocalTable(
				Enumerable
					.Range(1, 5)
					.Select(i => new ClashOrg { Id = i }));
			using var orgSystems = db.CreateLocalTable(new[]
			{
				new ClashOrgSystem { Id = 1, SystemId = 10, OrganisationId = 5 },
				new ClashOrgSystem { Id = 2, SystemId = 20, OrganisationId = 5 },
			});
			using var systems    = db.CreateLocalTable(new[] { new ClashSystem { Id = 10 }, new ClashSystem { Id = 20 }, new ClashSystem { Id = 30 } });
			using var stages     = db.CreateLocalTable(new[]
			{
				new ClashStage { Id = 100, SystemId = 10, ProductId = 1000 },
				new ClashStage { Id = 200, SystemId = 20, ProductId = 2000 },
				new ClashStage { Id = 300, SystemId = 30, ProductId = 1000 },
			});
			using var products   = db.CreateLocalTable(new[] { new ClashProduct { Id = 1000 }, new ClashProduct { Id = 2000 } });
			using var prodOrgs   = db.CreateLocalTable(new[]
			{
				new ClashProductOrg { Id = 1, ProductId = 1000, OrganisationId = 1 },
				new ClashProductOrg { Id = 2, ProductId = 2000, OrganisationId = 2 },
			});

			var query =
				from o in db.GetTable<ClashOrg>()
				where o.Id == 5
				from a in db.GetTable<ClashOrgSystem>()
				where a.OrganisationId == o.Id
				join s in db.GetTable<ClashSystem>() on a.SystemId equals s.Id
				select s;

			// a wrong binding to ClashSystem.Stages passes the filter type check and fails silently
			var result = query
				.LoadWith(x => x.Stages)
					.ThenLoad(x => x.Product)
						.ThenLoad(x => x.Organisations)
							.ThenLoad(x => x.Stages)
				.ToList()
				.OrderBy(s => s.Id)
				.ToList();

			result
				.Select(s => s.Id)
				.ShouldBe(new[] { 10, 20 });

			// stage 300 belongs to system 30, which the query does not return
			result[0].Stages
				.Single()
				.Product.Organisations
				.Single()
				.Stages
				.Select(st => st.Id)
				.OrderBy(id => id)
				.ShouldBe(new[] { 100, 300 });

			result[1].Stages
				.Single()
				.Product.Organisations
				.Single()
				.Stages
				.Select(st => st.Id)
				.ShouldBe(new[] { 200 });
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2161")]
		public void LoadWithOnInheritanceMappedEntityCommandCount([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<DiscriminatedOrder>(new []{new DiscriminatedOrderType1() { OrderId = 1, OrderName = "Order1" }}))
			using (db.CreateLocalTable<DiscriminatedOrderDetail>(new []{new DiscriminatedOrderDetail() { OrderDetailId = 100, OrderId = 1, Title = "Detail1" }}))
			{
				var interceptor = new EagerLoadCommandCounter();
				db.AddInterceptor(interceptor);
				var query = db.GetTable<DiscriminatedOrder>().LoadWith(o => o.Details).Where(o => o.OrderId == 1);
				var order = query.FirstOrDefault();

				// A First/Single over an eager LoadWith batches the main query and the eager query into one combined
				// multi-result-set command — when the UseCombinedCommands policy switch is on (off by default in 6.x) AND
				// the provider supports multi-statement batches + multiple result sets. Otherwise, and on remote contexts,
				// they still run as two separate commands.
				interceptor.Count.ShouldBe(db.UsesCombinedEagerLoading() ? 1 : 2);
			}
		}

		public enum DiscriminatedOrderKind
		{
			Type1,Type2
		}

		[InheritanceMapping(Code = DiscriminatedOrderKind.Type1, Type = typeof(DiscriminatedOrderType1))]
		[InheritanceMapping(Code = DiscriminatedOrderKind.Type2, Type = typeof(DiscriminatedOrderType2))]
		public class DiscriminatedOrder
		{
			[PrimaryKey]
			public int OrderId { get; set; }

			[Column(IsDiscriminator = true)]
			public DiscriminatedOrderKind OrderType { get; set; }
			public string? OrderName { get; set; }

			[Association(ThisKey = nameof(OrderId), OtherKey = nameof(DiscriminatedOrderDetail.OrderId))]
			public IEnumerable<DiscriminatedOrderDetail> Details { get; set; } = null!;
		}

		public class DiscriminatedOrderType1 : DiscriminatedOrder;
		public class DiscriminatedOrderType2 : DiscriminatedOrder;

		public class DiscriminatedOrderDetail
		{
			[PrimaryKey]
			public int OrderDetailId { get; set; }

			public string? Title { get; set; }

			public int OrderId { get; set; }
		}

		sealed class EagerLoadCommandCounter : CommandInterceptor
		{
			public int Count { get; private set; }

			public override DbCommand CommandInitialized(CommandEventData eventData, DbCommand command)
			{
				Count++;
				return command;
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2474")]
		public void LoadWithQueryExpressionMethodAssociation([IncludeDataSources(TestProvName.AllSQLite)]
			string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<QueryAssociationDetail>())
			using (db.CreateLocalTable<QueryAssociationStatusData>())
			using (db.CreateLocalTable<QueryAssociationCash>())
			{
				var q = from n in db.GetTable<QueryAssociationDetail>()
						.LoadWith(n => n.Status)
					where n.StatusType == 2
					select n;
				_ = q.ToList();
			}
		}

		[Table(Name = "STATUS_DATA")]
		public class QueryAssociationStatusData
		{
			[Column("STATUS_TYPE_ID")]
			[PrimaryKey(0)]
			[NotNull]
			public int StatusTypeId { get; set; }

			[Column]
			[PrimaryKey(1)]
			[NotNull]
			public string NR { get; set; } = null!;
		}

		[Table(Name = "DETAIL")]
		public class QueryAssociationDetail
		{
			[Column]
			[PrimaryKey]
			[NotNull]
			public int ID { get; set; }

			[Column("TYP_STATUS")]
			[NotNull]
			public int StatusType { get; set; }

			[Column]
			[NotNull]
			public string NR { get; set; } = null!;

			[Column]
			[NotNull]
			public DateTime DATUM { get; set; }

			[Association(QueryExpressionMethod = nameof(StatusDataDataExpr), CanBeNull = true)]
			public QueryAssociationStatusData Status { get; set; } = null!;

			[ExpressionMethod(nameof(CashExistsExpr), IsColumn = true)]
			public bool HasCash { get; set; }

			public static Expression<Func<QueryAssociationDetail, IDataContext, bool>> CashExistsExpr()
			{
				return (n, db) => db.GetTable<QueryAssociationCash>().Any(u => u.IdDetail == n.ID);
			}

			public static Expression<Func<QueryAssociationDetail, IDataContext, IQueryable<QueryAssociationStatusData>>> StatusDataDataExpr()
			{
				return (n, db) => db.GetTable<QueryAssociationStatusData>().Where(c => c.StatusTypeId == n.StatusType && c.NR == n.NR);
			}
		}

		[Table(Name = "CASH")]
		public class QueryAssociationCash
		{
			[Column("ID_DETAIL")]
			[NotNull]
			public int IdDetail { get; set; }

			[Column("ID_TEXT")]
			[NotNull]
			public int IdText { get; set; }

			[Column]
			[NotNull]
			public decimal Fee { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2642")]
		public void LoadWithCombinedWithJoinFilterAndOrderBy([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<LoadWithMail>())
			using (db.CreateLocalTable<LoadWithMailAttachment>())
			using (db.CreateLocalTable<LoadWithIir>())
			{
				var query = from p in db.GetTable<LoadWithMail>().LoadWith(c => c.Attachments)
					join i in db.GetTable<LoadWithIir>() on p.Id equals i.Id
					where p.AddTime > TestData.DateTime
					orderby p.AddTime
					select p;

				var result = query
					.ToArray();
			}
		}

		[Table("mails")]
		sealed class LoadWithMail
		{
			[Column]
			public int Id { get; set; }
			[Column]
			public DateTime AddTime { get; set; }
			[Association(ThisKey = "Id", OtherKey = "EmailId")]
			public IEnumerable<LoadWithMailAttachment> Attachments { get; set; } = null!;
		}

		[Table("EmailAttachments")]
		sealed class LoadWithMailAttachment
		{
			[Column]
			public int Id { get; set; }
			[Column]
			public int EmailId { get; set; }
			[Column]
			public string Data { get; set; } = null!;
		}

		[Table("IIRs")]
		sealed class LoadWithIir
		{
			[Column]
			public int Id { get; set; }
		}

#nullable disable

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2596")]
		public void LoadWithCyclicAssociationsDoesNotLoop([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t01 = db.CreateLocalTable<BillingPriceList>();
			using var t02 = db.CreateLocalTable<BillingProduct>();
			using var t03 = db.CreateLocalTable<BillingAccessTariff>();
			using var t04 = db.CreateLocalTable<BillingCountryState>();
			using var t05 = db.CreateLocalTable<BillingCommunity>();
			using var t06 = db.CreateLocalTable<BillingCountry>();
			using var t07 = db.CreateLocalTable<BillingPendingState>();
			using var t08 = db.CreateLocalTable<BillingTypeBMeasures>();
			using var t09 = db.CreateLocalTable<BillingTown>();
			using var t10 = db.CreateLocalTable<BillingInvoiceLine>();
			using var t11 = db.CreateLocalTable<BillingAccountTax>();
			using var t12 = db.CreateLocalTable<BillingInvTaxLine>();
			using var t13 = db.CreateLocalTable<BillingInvoice>();
			using var t14 = db.CreateLocalTable<BillingMeasureSource>();
			using var t15 = db.CreateLocalTable<BillingTypeAMeasures>();
			using var t16 = db.CreateLocalTable<BillingStreetType>();
			using var t17 = db.CreateLocalTable<BillingServicePoint>();
			using var t18 = db.CreateLocalTable<BillingProductUnit>();
			using var t19 = db.CreateLocalTable<BillingContract>();
			using var t20 = db.CreateLocalTable<BillingCustomInvoice>();
			using var t21 = db.CreateLocalTable<BillingCustomInvLine>();

			var query = db
					.GetTable<BillingCustomInvoice>()
					.LoadWith(i => i.Invoice)
					.LoadWith(i => i.Invoice.Rectifying)
					.LoadWith(i => i.Invoice.RefundBy)
					.LoadWith(i => i.Invoice.PendingState)
					.LoadWith(i => i.Invoice.Lines)
					.LoadWith(i => i.Invoice.Lines.First().ProductUnit)
					.LoadWith(i => i.Invoice.Lines.First().Product)
					.LoadWith(i => i.Invoice.TaxLines)
					.LoadWith(i => i.Invoice.TaxLines.First().Tax)
					.LoadWith(i => i.Contract)
					.LoadWith(i => i.AccessTariff)
					.LoadWith(i => i.ServicePoint)
					.LoadWith(i => i.ServicePoint.Town)
					.LoadWith(i => i.ServicePoint.Town.State.Community)
					.LoadWith(i => i.ServicePoint.StreetType)
					.LoadWith(i => i.InvoiceLines)
					.LoadWith(i => i.TypeAMeasures)
					.LoadWith(i => i.TypeAMeasures.First().Source)
					.LoadWith(i => i.TypeAMeasures.First().PreviousSource)
					.LoadWith(i => i.TypeBMeasures)
					.LoadWith(i => i.PriceList)
					.Where(f => f.Id == 1);

			query.ToArray();
		}

		public abstract class BillingBaseEntity
		{
			[Column, PrimaryKey, Identity] public int Id { get; set; } // integer
		}

		[Table]
		public class BillingCustomInvoice : BillingBaseEntity
		{
			[Column, NotNull] public int ContractId { get; set; } // integer

			[Column, NotNull] public int InvoiceId { get; set; } // integer

			[Column, NotNull] public int ServicePointId { get; set; } // integer

			[Column, NotNull] public int AccessTariffId { get; set; } // integer

			[Association(ThisKey = "InvoiceId", OtherKey = "Id", CanBeNull = false)]
			public BillingInvoice Invoice { get; set; }

			[Association(ThisKey = "ServicePointId", OtherKey = "Id", CanBeNull = false)]
			public BillingServicePoint ServicePoint { get; set; }

			[Association(ThisKey = "ContractId", OtherKey = "Id", CanBeNull = false)]
			public BillingContract Contract { get; set; }

			[Association(ThisKey = "AccessTariffId", OtherKey = "Id", CanBeNull = false)]
			public BillingAccessTariff AccessTariff { get; set; }

			[Association(ThisKey = "Id", OtherKey = "CustomInvoiceId", CanBeNull = true)]
			public ICollection<BillingCustomInvLine> InvoiceLines { get; set; }

			[Association(ThisKey = "Id", OtherKey = "CustomInvoiceId", CanBeNull = true)]
			public ICollection<BillingTypeAMeasures> TypeAMeasures { get; set; }

			[Association(ThisKey = "Id", OtherKey = "CustomInvoiceId", CanBeNull = true)]
			public ICollection<BillingTypeBMeasures> TypeBMeasures { get; set; }

			[Column, NotNull] public int PriceListId { get; set; } // integer

			[Association(ThisKey = "PriceListId", OtherKey = "Id", CanBeNull = true)]
			public BillingPriceList PriceList { get; set; }
		}

		[Table]
		public class BillingCustomInvLine : BillingBaseEntity
		{
			[Column, NotNull] public int CustomInvoiceId { get; set; }
		}

		[Table]
		public class BillingContract : BillingBaseEntity;

		[Table]
		public class BillingProductUnit : BillingBaseEntity;

		[Table]
		public class BillingServicePoint : BillingBaseEntity
		{
			[Column, NotNull] public int TownId { get; set; }

			[Column, NotNull] public int StreetTypeId { get; set; }

			[Association(ThisKey = "TownId", OtherKey = "Id", CanBeNull = true)]
			public BillingTown Town { get; set; }

			[Association(ThisKey = "StreetTypeId", OtherKey = "Id", CanBeNull = true)]
			public BillingStreetType StreetType { get; set; }
		}

		[Table]
		public class BillingStreetType : BillingBaseEntity;

		[Table]
		public class BillingTypeAMeasures : BillingBaseEntity
		{
			/// <summary>
			/// Factura
			/// </summary>
			[Column, NotNull] public int CustomInvoiceId { get; set; }

			[Column, NotNull] public int MeasuresSourceId { get; set; }

			[Column, NotNull] public int PreviousSourceId { get; set; }

			[Association(ThisKey = "MeasuresSourceId", OtherKey = "Id", CanBeNull = true)]
			public BillingMeasureSource Source { get; set; }

			[Association(ThisKey = "PreviousSourceId", OtherKey = "Id", CanBeNull = true)]
			public BillingMeasureSource PreviousSource { get; set; }
		}

		[Table]
		public class BillingMeasureSource : BillingBaseEntity;

		[Table]
		public class BillingInvoice : BillingBaseEntity
		{
			/// <summary>
			/// BillingInvoice Lines
			/// </summary>
			[Association(ThisKey = "Id", OtherKey = "InvoiceId", CanBeNull = true)]
			public ICollection<BillingInvoiceLine> Lines { get; set; }

			/// <summary>
			/// Tax Lines
			/// </summary>
			[Association(ThisKey = "Id", OtherKey = "InvoiceId", CanBeNull = true)]
			public ICollection<BillingInvTaxLine> TaxLines { get; set; }

			[Column, Nullable] public int PendingStateId { get; set; }

			[Association(ThisKey = "PendingStateId", OtherKey = "Id", CanBeNull = true)]
			public BillingPendingState PendingState { get; set; }

			[Column, Nullable] public int? RectifyingInvoiceId { get; set; }

			[Association(ThisKey = "RectifyingInvoiceId", OtherKey = "Id", CanBeNull = true)]
			public BillingInvoice Rectifying { get; set; }

			[Column, Nullable] public int? RefundByInvoiceId { get; set; }

			[Association(ThisKey = "RefundByInvoiceId", OtherKey = "Id", CanBeNull = true)]
			public BillingInvoice RefundBy { get; set; }
		}

		[Table]
		public class BillingInvTaxLine : BillingBaseEntity
		{
			[Column, Nullable] public int InvoiceId { get; set; } // integer

			[Column, Nullable] public int? TaxId { get; set; } // integer

			[Association(ThisKey = "TaxId", OtherKey = "Id", CanBeNull = false)]
			public BillingAccountTax Tax { get; set; }
		}

		[Table]
		public class BillingAccountTax : BillingBaseEntity;

		[Table]
		public class BillingInvoiceLine : BillingBaseEntity
		{
			[Column, Nullable] public int? ProductUnitId { get; set; } // integer
			[Column, Nullable] public int? InvoiceId { get; set; } // integer
			[Column, Nullable] public int? ProductId { get; set; } // integer

			[Association(ThisKey = "ProductUnitId", OtherKey = "Id", CanBeNull = true)]
			public BillingProductUnit ProductUnit { get; set; }

			[Association(ThisKey = "ProductId", OtherKey = "Id", CanBeNull = true)]
			public BillingProduct Product { get; set; }
		}

		[Table]
		public class BillingTown : BillingBaseEntity
		{
			[Column, Nullable] public int? StateId { get; set; } // integer

			[Association(ThisKey = "StateId", OtherKey = "Id", CanBeNull = true)]
			public BillingCountryState State { get; set; }
		}

		[Table]
		public class BillingCountryState : BillingBaseEntity
		{
			[Column, NotNull] public int CountryId { get; set; } // integer
			[Column, Nullable] public int? AutonomousCommunityId { get; set; } // integer

			[Association(ThisKey = "AutonomousCommunityId", OtherKey = "Id", CanBeNull = true)]
			public BillingCommunity Community { get; set; }

			[Association(ThisKey = "CountryId", OtherKey = "Id", CanBeNull = true)]
			public BillingCountry Country { get; set; }
		}

		[Table]
		public class BillingCommunity : BillingBaseEntity;

		[Table]
		public class BillingCountry : BillingBaseEntity;

		[Table]
		public class BillingPendingState : BillingBaseEntity;

		[Table]
		public class BillingTypeBMeasures : BillingBaseEntity
		{
			[Column, NotNull] public int CustomInvoiceId { get; set; }
		}

		[Table]
		public class BillingAccessTariff : BillingBaseEntity;

		[Table]
		public class BillingProduct : BillingBaseEntity;

		[Table]
		public class BillingPriceList : BillingBaseEntity;

#nullable restore

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3230")]
		public void InheritedAssociation([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(new InheritedGrandParent[]{new(){ID = 1}}))
			using (db.CreateLocalTable(new InheritedParent[]{new(){ID = 1, GrandParentID = 1}}))
			using (db.CreateLocalTable(new InheritedChild[]{new(){ID = 1, ParentID = 1}}))
			{
				var items1 = db.GetTable<InheritedChild>()
					.LoadWith(p => p.Parent)
					.LoadWith(p => p.Parent!.GrandParent)
					.ToList();

				items1.Count.ShouldBe(1);
				items1[0].Parent?.GrandParent.ShouldNotBeNull();

				var items2 = db.GetTable<InheritedChildViewModel>()
					.LoadWith(p => p.Parent)
					.LoadWith(p => p.Parent!.GrandParent)
					.ToList();				

				items2.Count.ShouldBe(1);
				items2[0].Parent?.GrandParent.ShouldNotBeNull();
			}
		}

		[Table("InheritedGrandParent")]
		public class InheritedGrandParent
		{
			[Column] public int ID { get; set; }
		}

		[Table("InheritedParent")]
		public class InheritedParent
		{
			[Column]                                                  public int          ID            { get; set; }
			[Column]                                                  public int          GrandParentID { get; set; }
			[Association(ThisKey = "GrandParentID", OtherKey = "ID")] public InheritedGrandParent? GrandParent   { get; set; }
		}

		[Table("InheritedChild")]
		public class InheritedChild
		{
			[Column]                                             public int     ID       { get; set; }
			[Column]                                             public int     ParentID { get; set; }
			[Association(ThisKey = "ParentID", OtherKey = "ID")] public InheritedParent? Parent   { get; set; }
		}

		public class InheritedChildViewModel : InheritedChild;

		private static EntityMappingBuilder<T> MapGuidObject<T>(FluentMappingBuilder builder, string tableName)
			where T : LoadWithGuidObject
		{
			return builder.Entity<T>()
				.HasTableName(tableName)
				.HasPrimaryKey(x => x.Id)
				.Ignore(x => x.IsNew);
		}

		private static MappingSchema GetLoadWithMappingSchema()
		{
			var result  = new MappingSchema();
			var builder = new FluentMappingBuilder(result);

			// other entities

			MapGuidObject<LoadWithCategoryGroup>(builder, "t_category_groups")
				.Property(x => x.Id).HasColumnName("Id").HasDataType(DataType.Guid)
				.Property(x => x.TelegramBotName).HasColumnName("TelegramBotName")
				.Property(x => x.GroupIcon).HasColumnName("GroupIcon")
				.Association(x => x.Categories, x => x.Id, x => x.CategoryGroupId);

			MapGuidObject<LoadWithDialogCategory>(builder, "t_dialog_categories")
				.Property(x => x.Id).HasColumnName("Id").HasDataType(DataType.Guid)
				.Property(x => x.Category).HasColumnName("Category")
				.Property(x => x.CategoryGroupId).HasColumnName("CategoryGroupId").HasDataType(DataType.Guid)
				.Association(x => x.CategoryGroup, x => x.CategoryGroupId, x => x.Id);

			MapGuidObject<LoadWithCallMeta>(builder, "t_call_metas")
				.Property(x => x.Id).HasColumnName("Id").HasDataType(DataType.Guid)
				// a lot of simple scalar fields
				.Association(x => x.CallRecord!, x => x.Id, x => x.Id)
				.Association(x => x.CallTranscription!, x => x.Id, x => x.Id)
				.Association(x => x.DialogCategory, x => x.DialogCategoryId, x => x.Id);

			builder.Build();

			return result;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3926")]
		public void LoadWithAfterFilterByAssociation([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			var ms = GetLoadWithMappingSchema();

			using (var db = GetDataContext(context, ms))
			using (db.CreateLocalTable<LoadWithCategoryGroup>())
			using (db.CreateLocalTable<LoadWithDialogCategory>())
			using (db.CreateLocalTable<LoadWithCallRecord>())
			using (db.CreateLocalTable<LoadWithCallTranscription>())
			using (db.CreateLocalTable<LoadWithCallMeta>())
			{
				var query = db.GetTable<LoadWithCallMeta>()
					.Where(x => x.DialogCategory.CategoryGroup.TelegramBotName == new { ProfileId = 1, Category = "Some", Count = 2 }.Category)
					.LoadWith(x => x.DialogCategory.CategoryGroup)
					.LoadWith(x => x.CallTranscription)
					.LoadWith(x => x.CallRecord)
					.OrderByDescending(x => x.ProfileId).Take(new { ProfileId = 1, Category = "Some", Count = 2 }.Count);

				_ = query.ToList();

				var selectQuery = query.GetSelectQuery();

				selectQuery.Select.Columns.Any(c =>
					(c.Expression is SqlField field) && field.Name == "TelegramBotName").ShouldBeTrue();
			}
		}

		[Table("Parent")]
		sealed class TableAssociationParent
		{
			[Column] public int ParentID { get; set; }

			[Association(ThisKey = nameof(ParentID), OtherKey = nameof(TableAssociationChild.ParentID))]
			public ITable<TableAssociationChild> Children { get; set; } = null!;
		}

		[Table("Child")]
		sealed class TableAssociationChild
		{
			[Column] public int ParentID { get; set; }
			[Column] public int ChildID  { get; set; }
		}

		// Sybase: the eager-load query of First() is not translatable ("could not be converted to SQL"), unrelated to #5816
		[ActiveIssue(5816, ErrorTypeName = "System.ArgumentOutOfRangeException", ErrorMessage = "Index was out of range", Details = "ToSqlQuery() on an eager-loaded ITable<T> association indexes the empty PersistentTable<T>.GetSqlQueries(). The issue also accepts a guard that refuses the call, which would need this test changed; measured on SQLite, PostgreSQL, SQL Server, MySQL, DB2, Oracle 11, Firebird 5, ClickHouse, DuckDB, YDB, Access, SqlCe")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5816")]
		public void EagerLoadedITableAssociationToSqlQuery([DataSources(false, TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);

			var parent = db
				.GetTable<TableAssociationParent>()
				.LoadWith(p => p.Children)
				.OrderBy(p => p.ParentID)
				.First();

			var children = parent.Children;

			children
				.Count()
				.ShouldBeGreaterThan(0);

			// master: ArgumentOutOfRangeException from PersistentTable<T>.GetSqlQueries() being empty
			children
				.ToSqlQuery()
				.Sql
				.ShouldNotBeNullOrWhiteSpace();
		}

		[ActiveIssue(6276, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[1, 2, 3, 4, 0, 6, 1]{1}but was", Details = "LoadWith after AsCte() is ignored and Children stays null. The issue also accepts a descriptive error, which would need this test changed; measured on SQLite, PostgreSQL, SQL Server, MySQL, DB2, Oracle 11, Firebird 5, ClickHouse, DuckDB, YDB")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6276")]
		public void LoadWithAfterAsCteLoadsAssociation([CteContextSource] string context)
		{
			using var db = GetDataContext(context);

			var result = db
				.Parent
				.AsCte()
				.LoadWith(p => p.Children)
				.ToArray();

			var actual = result
				.OrderBy(p => p.ParentID)
				.Select(p => p.Children?.Count ?? -1)
				.ToArray();

			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Select(p => p.Children.Count)
				.ToArray();

			actual.ShouldBe(expected);
		}

		public abstract class LoadWithBaseObject
		{
			public abstract bool IsNew { get; }
		}

		public abstract class LoadWithGuidObject: LoadWithBaseObject
		{
			public Guid Id { get; internal set; }

			protected LoadWithGuidObject()
			{
				Id = Guid.Empty;
			}

			public override bool IsNew => Id == Guid.Empty;
		}

		public class LoadWithCallMeta : LoadWithGuidObject
		{
			public int ProfileId { get; set; }
			// a lot of simple scalar attributes

			public LoadWithCallRecord?        CallRecord        { get; set; }
			public LoadWithCallTranscription? CallTranscription { get; set; }

			public Guid?           DialogCategoryId { get; set; }
			public LoadWithDialogCategory DialogCategory   { get; set; } = null!;
		}

		public class LoadWithCallRecord : LoadWithGuidObject;

		public class LoadWithCallTranscription : LoadWithGuidObject;

		public class LoadWithDialogCategory: LoadWithGuidObject
		{
			public string Category { get; set; } = null!;

			public Guid CategoryGroupId { get; set; }

			public LoadWithCategoryGroup CategoryGroup { get; set; } = null!;
		}

		public class LoadWithCategoryGroup: LoadWithGuidObject
		{
			public string GroupIcon { get; set; } = null!;

			public string TelegramBotName { get; set; } = null!;

			public List<LoadWithDialogCategory> Categories { get; set; } = null!;
		}
	}
}
