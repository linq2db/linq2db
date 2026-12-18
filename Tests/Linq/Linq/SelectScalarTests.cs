using System;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

using LinqToDB;
using LinqToDB.Internal.Common;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class SelectScalarTests : TestBase
	{
		[Test]
		public void Parameter1([DataSources] string context)
		{
			var p = 1;
			using var db = GetDataContext(context);
			Assert.That(db.Select(() => p), Is.EqualTo(p));
		}

		[Test]
		public async Task Parameter1Async([DataSources] string context)
		{
			var p = 1;
			using var db = GetDataContext(context);
			Assert.That(await db.SelectAsync(() => p), Is.EqualTo(p));
		}

		[Test]
		public void Parameter2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var p = 1;
			Assert.That(db.Select(() => new { p }).p, Is.EqualTo(p));
		}

		[Test]
		public void Constant1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(db.Select(() => 1), Is.EqualTo(1));
		}

		[Test]
		public void Constant2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(db.Select(() => new { p = 1 }).p, Is.EqualTo(1));
		}

		[Test]
		public void Constant3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(db.Select(() => new Person { ID = 1, FirstName = "John" }).ID, Is.EqualTo(1));
		}

		[Test]
		public void StrLen([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(db.Select(() => "1".Length), Is.EqualTo("1".Length));
		}

		[Test]
		public void IntMaxValue([DataSources] string context)
		{
			using var db = GetDataContext(context);
			Assert.That(db.Select(() => int.MaxValue), Is.EqualTo(int.MaxValue));
		}

		[Test]
		public void Substring([DataSources] string context)
		{
			const string s = "123";
			using var db = GetDataContext(context);
			Assert.That(db.Select(() => s.Substring(1)), Is.EqualTo(s.Substring(1)));
		}

		[Test]
		public void Add([DataSources] string context)
		{
			const string s = "123";
			using var db = GetDataContext(context);
			Assert.That(db.Select(() => s.Substring(1).Length + 3), Is.EqualTo(s.Substring(1).Length + 3));
		}

		[Test]
		public void Scalar1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = (from p in db.Person select new { p } into p1 select p1.p).ToList().Where(p => p.ID == 1).First();
			Assert.That(q.ID, Is.EqualTo(1));
		}

		[Test]
		public void Scalar11([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var n = (from p in db.Person select p.ID).ToList().Where(id => id == 1).First();
			Assert.That(n, Is.EqualTo(1));
		}

		[Test]
		public void Scalar2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q = (from p in db.Person select new { p }).ToList().Where(p => p.p.ID == 1).First();
			Assert.That(q.p.ID, Is.EqualTo(1));
		}

		[Test]
		public void Scalar21([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var n = (from p in db.Person select p.FirstName.Length).ToList().Where(len => len == 4).First();
			Assert.That(n, Is.EqualTo(4));
		}

		[Test]
		public void Scalar22([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from p in Person
					select new { p1 = p, p2 = p }
					into p1
					where p1.p1.ID == 1 && p1.p2.ID == 1
					select p1;

			var result =
					from p in db.Person
					select new { p1 = p, p2 = p }
					into p1
					where p1.p1.ID == 1 && p1.p2.ID == 1
					select p1;

			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void Scalar23([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from p in Person
					select p.ID
					into p1
					where p1 == 1
					select new { p1 };

			var result =
					from p in db.Person
					select p.ID
					into p1
					where p1 == 1
					select new { p1 };

			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void Scalar3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected = from p in    Person where p.ID == 1 select 1;
			var result   = from p in db.Person where p.ID == 1 select 1;
			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void Scalar31([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var n = 1;
			var expected = from p in    Person where p.ID == 1 select n;
			var result   = from p in db.Person where p.ID == 1 select n;
			Assert.That(result.ToList().SequenceEqual(expected), Is.True);
		}

		[Test]
		public void Scalar4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from p in Parent
					join c in Child on p.ParentID equals c.ParentID
					where c.ChildID > 20
					select p;

			var result =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					where c.ChildID > 20
					select p;

			Assert.That(result.Where(p => p.ParentID == 3).First(), Is.EqualTo(expected.Where(p => p.ParentID == 3).First()));
		}

		[Test]
		public void Function([DataSources] string context)
		{
			var text = "123";

			using var db = GetDataContext(context);
			Assert.That(
				db.Child.Select(c => string.Format("{0},{1}", c.ChildID, text)).FirstOrDefault(), Is.EqualTo(Child.Select(c => string.Format("{0},{1}", c.ChildID, text)).FirstOrDefault()));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		public void FunctionWithAlignment([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			db.Person
				.Where(p => p.ID == 1)
				.Select(p => string.Format("{0,5}|{1}", p.ID, p.FirstName))
				.ToArray()
				.ShouldBe(["    1|John"]);

			var act = () => db.Person
				.Where(p => string.Format("{0,5}", p.ID) == "    1")
				.ToArray();

			act.ShouldThrow<LinqToDBException>();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/6008")]
		public void FunctionWithInvalidFormat([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var format = "{0x}";

			var select = () => db.Person
				.Where(p => p.ID == 1)
				.Select(p => string.Format(format, p.FirstName))
				.ToArray();

			var where = () => db.Person
				.Where(p => string.Format(format, p.FirstName) == "John")
				.ToArray();

			select.ShouldThrow<FormatException>();
			where.ShouldThrow<LinqToDBException>();
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Sybase.Error_JoinToDerivedTableWithTakeInvalid)]
		public void SubQueryTest([DataSources(TestProvName.AllNativeAccess)]
			string context)
		{
			using var db = GetDataContext(context);
			db.Select(() => new
			{
				f1 = db.Parent.Select(p => p.Value1).FirstOrDefault()
			});
		}

		// An empty First empties the one row the select reads, which reports as First on an empty source does; the element
		// path is provider-independent.
		[Test]
		public async Task EmptyFirstThrowsAsFirst([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] bool isAsync)
		{
			using var db = GetDataContext(context);

			var plain = Shouldly.Should.Throw<InvalidOperationException>(() => db.Parent
				.Where(p => p.ParentID < 0)
				.First());

			var select = isAsync
				? await Shouldly.Should.ThrowAsync<InvalidOperationException>(() => db.SelectAsync(() => db.Parent
					.Where(p => p.ParentID < 0)
					.First()))
				: Shouldly.Should.Throw<InvalidOperationException>(() => db.Select(() => db.Parent
					.Where(p => p.ParentID < 0)
					.First()));

			select.Message.ShouldBe(plain.Message);
		}

		// The nested select is a value of the enclosing row, filtered on and projected; the binding is the builder's, so one
		// provider shows it.
		[Test]
		public void NestedInQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Parent
				.Where(p => db.Select(() => db.Child.Count(c => c.ParentID == p.ParentID)) > 1)
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Total    = db.Select(() => db.Child.Count()),
					Children = db.Select(() => db.Child.Count(c => c.ParentID == p.ParentID)),
				})
				.ToList()
				.Select(r => $"{r.ParentID}:{r.Total}:{r.Children}")
				.ToArray();

			var expected = Parent
				.Where(p => Child.Count(c => c.ParentID == p.ParentID) > 1)
				.OrderBy(p => p.ParentID)
				.Select(p => $"{p.ParentID}:{Child.Count()}:{Child.Count(c => c.ParentID == p.ParentID)}")
				.ToArray();

			result.ShouldBe(expected);
		}

		// A nested select that reads no table, or reads an entity, is a value of the enclosing row too.
		[Test]
		public void NestedValueAndEntityInQuery([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Parent
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Next  = db.Select(() => p.ParentID + 1),
					Child = db.Select(() => db.Child
						.Where(c => c.ParentID == p.ParentID)
						.OrderBy(c => c.ChildID)
						.FirstOrDefault()),
				})
				.ToList()
				.Select(r => $"{r.ParentID}:{r.Next}:{r.Child?.ChildID}")
				.ToArray();

			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Select(p => $"{p.ParentID}:{p.ParentID + 1}:{Child.Where(c => c.ParentID == p.ParentID).OrderBy(c => c.ChildID).FirstOrDefault()?.ChildID}")
				.ToArray();

			result.ShouldBe(expected);
		}

		// Beside an eager-loaded collection, inside one, and inside one that reads the enclosing row only through the nested
		// select. SQLite only: the nested select binds its scope when the query is built, before any provider code.
		[Test]
		public void NestedSelectWithEagerLoadedCollections(
			[IncludeDataSources(TestProvName.AllSQLite)] string context,
			[Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			AssertNestedSelectWithEagerLoadedCollections(context, strategy);
		}

		// SQLite only, as above.
		[Test]
		public void NestedSelectWithEagerLoadedCollectionsUnderCteUnion([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			AssertNestedSelectWithEagerLoadedCollections(context, EagerLoadingStrategy.CteUnion);
		}

		// A nested select beside a collection of plain scalars, under CteUnion. SQLite only, as above.
		[Test]
		public void NestedSelectBesideEagerLoadedScalarCollectionUnderCteUnion([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(EagerLoadingStrategy.CteUnion));

			var result = db.Parent
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Count = db.Select(() => db.Child.Count(c => c.ParentID == p.ParentID)),
					Kids  = p.Children
						.Select(c => c.ChildID)
						.ToList(),
				})
				.ToList()
				.Select(r => $"{r.ParentID}:{r.Count}:{string.Join(",", r.Kids.OrderBy(id => id))}")
				.ToArray();

			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Select(p =>
				{
					var kids = Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => c.ChildID)
						.OrderBy(id => id);

					return $"{p.ParentID}:{kids.Count()}:{string.Join(",", kids)}";
				})
				.ToArray();

			result.ShouldBe(expected);
		}

		void AssertNestedSelectWithEagerLoadedCollections(string context, EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var result = db.Parent
				.OrderBy(p => p.ParentID)
				.Select(p => new
				{
					p.ParentID,
					Count    = db.Select(() => db.Child.Count(c => c.ParentID == p.ParentID)),
					Children = p.Children
						.OrderBy(c => c.ChildID)
						.Select(c => new
						{
							c.ChildID,
							Count = db.Select(() => db.GrandChild.Count(g => g.ChildID == c.ChildID)),
							Next  = db.Select(() => c.ChildID + 1),
						})
						.ToList(),
					All      = db.Child
						.OrderBy(c => c.ChildID)
						.Select(c => new
						{
							c.ChildID,
							Count = db.Select(() => db.GrandChild.Count(g => g.ParentID == p.ParentID)),
						})
						.ToList(),
				})
				.ToList()
				.Select(r => $"{r.ParentID}:{r.Count}:{string.Join(",", r.Children.Select(c => $"{c.ChildID}={c.Count}/{c.Next}"))}:{string.Join(",", r.All.Select(c => $"{c.ChildID}={c.Count}"))}")
				.ToArray();

			var expected = Parent
				.OrderBy(p => p.ParentID)
				.Select(p => $"{p.ParentID}:{Child.Count(c => c.ParentID == p.ParentID)}:{string.Join(",", Child.Where(c => c.ParentID == p.ParentID).OrderBy(c => c.ChildID).Select(c => $"{c.ChildID}={GrandChild.Count(g => g.ChildID == c.ChildID)}/{c.ChildID + 1}"))}:{string.Join(",", Child.OrderBy(c => c.ChildID).Select(c => $"{c.ChildID}={GrandChild.Count(g => g.ParentID == p.ParentID)}"))}")
				.ToArray();

			result.ShouldBe(expected);
		}

		[Test]
		public void SubQueryAggregate([DataSources(TestProvName.AllNativeAccess)]
			string context)
		{
			using var db = GetDataContext(context);

			var result = db.Select(() => new
			{
				Parents  = db.Parent.Count(),
				Children = db.Child.Count()
			});

			result.Parents.ShouldBe(Parent.Count());
			result.Children.ShouldBe(Child.Count());
		}

		// Access refuses a FROM-less SELECT holding a subquery, as in SubQueryAggregate.
		[Test]
		public void SubQueryFirstBesideCollection([DataSources(TestProvName.AllAccess)] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Select(() => new
			{
				FirstId  = db.Parent
					.OrderBy(p => p.ParentID)
					.First()
					.ParentID,
				Children = db.Child
					.OrderBy(c => c.ChildID)
					.Take(2)
					.ToList(),
			});

			var firstId = Parent
				.OrderBy(p => p.ParentID)
				.First()
				.ParentID;

			var childIds = Child
				.OrderBy(c => c.ChildID)
				.Take(2)
				.Select(c => c.ChildID);

			result.FirstId.ShouldBe(firstId);
			result.Children
				.Select(c => c.ChildID)
				.ShouldBe(childIds);
		}

		public enum EagerElementRead
		{
			LoadWithFirst,
			LoadWithSingle,
			LoadWithFirstOrDefault,
			ProjectedFirst,
		}

		// Validating the read as a subquery (SQLite has no APPLY) clones the context chain of its eager load, which leads
		// back to the select's own context; the cloning is the builder's, so one provider shows it.
		[Test]
		public async Task ElementReadWithEagerLoadedCollection([IncludeDataSources(TestProvName.AllSQLite)] string context, [Values] EagerElementRead read, [Values] bool isAsync)
		{
			using var db = GetDataContext(context);

			Expression<Func<Parent>> selector = read switch
			{
				EagerElementRead.LoadWithFirst          => () => db.Parent
					.LoadWith(p => p.Children)
					.Where(p => p.ParentID == 3)
					.First(),
				EagerElementRead.LoadWithSingle         => () => db.Parent
					.LoadWith(p => p.Children)
					.Where(p => p.ParentID == 3)
					.Single(),
				EagerElementRead.LoadWithFirstOrDefault => () => db.Parent
					.LoadWith(p => p.Children)
					.Where(p => p.ParentID == 3)
					.FirstOrDefault()!,
				EagerElementRead.ProjectedFirst         => () => db.Parent
					.Where(p => p.ParentID == 3)
					.Select(p => new Parent { ParentID = p.ParentID, Children = p.Children.ToList() })
					.First(),
				_                                       => throw new ArgumentOutOfRangeException(nameof(read)),
			};

			var parent = isAsync
				? await db.SelectAsync(selector)
				: db.Select(selector);

			var childIds = Child
				.Where(c => c.ParentID == 3)
				.Select(c => c.ChildID)
				.OrderBy(id => id);

			parent.ParentID.ShouldBe(3);
			parent.Children
				.Select(c => c.ChildID)
				.OrderBy(id => id)
				.ShouldBe(childIds);
		}

		[Test]
		public void SubQueryWithCastAndHasValue([DataSources(TestProvName.AllSybase, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			db
				.Parent
				.Where(_ =>
					db
						.Parent
						.Select(r => (int?)r.Value1)
						.FirstOrDefault()
						.HasValue)
				.ToList();
		}

		[Test]
		public void SubQueryWithCast([DataSources(TestProvName.AllSybase, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			db
				.Parent
				.Where(_ =>
					db
						.Parent
						.Select(r => (int?)r.Value1)
						.FirstOrDefault() != null)
				.ToList();
		}

		[Test]
		public void SubQueryWithHasValue([DataSources(TestProvName.AllSybase, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			db
				.Parent
				.Where(_ =>
					db
						.Parent
						.Select(r => r.Value1)
						.FirstOrDefault()
						.HasValue)
				.ToList();
		}

		[Test]
		public void SubQueryWithoutCastAndHasValue([DataSources(TestProvName.AllSybase, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			db
				.Parent
				.Where(_ =>
					db
						.Parent
						.Select(r => r.Value1)
						.FirstOrDefault() != null)
				.ToList();
		}

		[Test]
		public void SubQueryWithCastAndHasValueByGuid([DataSources(TestProvName.AllSybase, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			db
				.Parent
				.Where(_ =>
					db
						.Types2
						.Select(r => (Guid?)r.GuidValue)
						.FirstOrDefault()
						.HasValue)
				.ToList();
		}

		[Test]
		public void SubQueryWithCastByGuid([DataSources(TestProvName.AllSybase, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			db
				.Parent
				.Where(_ =>
					db
						.Types2
						.Select(r => (Guid?)r.GuidValue)
						.FirstOrDefault() != null)
				.ToList();
		}

		[Test]
		public void SubQueryWithHasValueByGuid([DataSources(TestProvName.AllSybase, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			db
				.Parent
				.Where(_ =>
					db
						.Types2
						.Select(r => r.GuidValue)
						.FirstOrDefault()
						.HasValue)
				.ToList();
		}

		[Test]
		public void SubQueryWithoutCastAndHasValueByGuid([DataSources(TestProvName.AllSybase, ProviderName.SqlCe)] string context)
		{
			using var db = GetDataContext(context);
			db
				.Parent
				.Where(_ =>
					db
						.Types2
						.Select(r => r.GuidValue)
						.FirstOrDefault() != null)
				.ToList();
		}
	}
}
