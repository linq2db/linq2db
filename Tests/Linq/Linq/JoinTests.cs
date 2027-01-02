using System;
using System.Collections;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Linq;
using System.Linq.Expressions;

using LinqToDB;
using LinqToDB.Common;
using LinqToDB.Data;
using LinqToDB.DataProvider.Firebird;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Common;
using LinqToDB.Internal.DataProvider.Firebird;
using LinqToDB.Internal.SqlQuery;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	public static class EnumerableExtensions
	{
		public static IEnumerable<TResult> SqlJoinInternal<TOuter, TInner, TResult>(
			this IEnumerable<TOuter>        outer,
			IEnumerable<TInner>             inner,
			SqlJoinType                     joinType,
			Func<TOuter, TInner, bool>      predicate,
			Func<TOuter?, TInner?, TResult> resultSelector)
			where TOuter : class
			where TInner : class
		{
			ArgumentNullException.ThrowIfNull(outer);
			ArgumentNullException.ThrowIfNull(inner);
			ArgumentNullException.ThrowIfNull(predicate);
			ArgumentNullException.ThrowIfNull(resultSelector);

			switch (joinType)
			{
				case SqlJoinType.Inner:
					return outer.SelectMany(f => inner.Where(s => predicate(f, s)).Select(s => resultSelector(f, s)));
				case SqlJoinType.Left:
					return outer.SelectMany(f => inner.Where(s => predicate(f, s)).DefaultIfEmpty().Select(s => resultSelector(f, s)));
				case SqlJoinType.Right:
					return inner.SelectMany(s => outer.Where(f => predicate(f, s)).DefaultIfEmpty().Select(f => resultSelector(f, s)));
				case SqlJoinType.Full:
					var firstItems = outer.ToList();
					var secondItems = inner.ToList();
					var firstResult = firstItems.SelectMany(f =>
						secondItems.Where(s => predicate(f, s)).DefaultIfEmpty().Select(s => new {First = (TOuter?)f, Second = (TInner?)s }));

					var secondResult = secondItems.Where(s => !firstItems.Any(f => predicate(f, s)))
						.Select(s => new {First = default(TOuter), Second = (TInner?)s });

					var res = firstResult.Concat(secondResult).Select(r => resultSelector(r.First!, r.Second));
					return res;
				default:
					throw new ArgumentOutOfRangeException(nameof(joinType), joinType, null);
			}
		}

		public static IEnumerable<TResult> SqlJoinInternal<TOuter, TInner, TKey, TResult>(
			this IEnumerable<TOuter>        outer,
			IEnumerable<TInner>             inner,
			SqlJoinType                     joinType,
			Func<TOuter, TKey>              outerKeySelector,
			Func<TInner, TKey>              innerKeySelector,
			Func<TOuter?, TInner?, TResult> resultSelector)
			where TOuter: class
			where TInner: class
		{
			ArgumentNullException.ThrowIfNull(outer);
			ArgumentNullException.ThrowIfNull(inner);
			ArgumentNullException.ThrowIfNull(outerKeySelector);
			ArgumentNullException.ThrowIfNull(innerKeySelector);
			ArgumentNullException.ThrowIfNull(resultSelector);

			switch (joinType)
			{
				case SqlJoinType.Inner:
					return outer.Join(inner, outerKeySelector, innerKeySelector, resultSelector);
				case SqlJoinType.Left:
					return outer
						.GroupJoin(inner, outerKeySelector, innerKeySelector, (o, gr) => new {o, gr})
						.SelectMany(t => t.gr.DefaultIfEmpty(), (t1, t2) => resultSelector(t1.o, t2));
				case SqlJoinType.Right:
					return inner
						.GroupJoin(outer, innerKeySelector, outerKeySelector, (o, gr) => new { o, gr })
						.SelectMany(t => t.gr.DefaultIfEmpty(), (t1, t2) => resultSelector(t2, t1.o));
				case SqlJoinType.Full:
					var keys1 = outer.ToLookup(outerKeySelector);
					var keys2 = inner.ToLookup(innerKeySelector);
					var res = new List<TResult>();
					foreach (var pair1 in keys1)
					{
						if (keys2.Contains(pair1.Key))
						{
							res.AddRange(pair1.Join(keys2[pair1.Key], outerKeySelector, innerKeySelector, resultSelector));
							continue;
						}

						res.AddRange(pair1.Select(r => resultSelector(r, default!)));
					}

					foreach (var pair2 in keys2)
					{
						if (keys1.Contains(pair2.Key))
						{
							continue;
						}

						res.AddRange(pair2.Select(r => resultSelector(default!, r)));
					}

					return res;
				default:
					throw new ArgumentOutOfRangeException(nameof(joinType), joinType, null);
			}
		}
	}

	[TestFixture]
	public class JoinTests : TestBase
	{
		[Test]
		public void InnerJoin1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			TestJohn(
				from p1 in db.Person
				join p2 in db.Person on p1.ID equals p2.ID
				where p1.ID == 1
				select new Person { ID = p1.ID, FirstName = p2.FirstName });
		}

		[Test]
		public void InnerJoin2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			TestJohn(
				from p1 in db.Person
				join p2 in db.Person on new { p1.ID, p1.FirstName } equals new { p2.ID, p2.FirstName }
				where p1.ID == 1
				select new Person { ID = p1.ID, FirstName = p2.FirstName });
		}

		[Test]
		public void InnerJoin3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			TestJohn(
				from p1 in db.Person
				join p2 in
						from p2 in db.Person join p3 in db.Person on new { p2.ID, p2.LastName } equals new { p3.ID, p3.LastName } select new { p2, p3 }
					on new { p1.ID, p1.FirstName } equals new { p2.p2.ID, p2.p2.FirstName }
				where p1.ID == 1
				select new Person { ID = p1.ID, FirstName = p2.p2.FirstName, LastName = p2.p3.LastName });
		}

		[Test]
		public void InnerJoin4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			TestJohn(
				from p1 in db.Person
				join p2 in db.Person on new { p1.ID, p1.FirstName } equals new { p2.ID, p2.FirstName }
				join p3 in db.Person on new { p2.ID, p2.LastName } equals new { p3.ID, p3.LastName }
				where p1.ID == 1
				select new Person { ID = p1.ID, FirstName = p2.FirstName, LastName = p3.LastName });
		}

		[Test]
		public void InnerJoin5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			TestJohn(
				from p1 in db.Person
				join p2 in db.Person on new { p1.ID, p1.FirstName } equals new { p2.ID, p2.FirstName }
				join p3 in db.Person on new { p1.ID, p2.LastName } equals new { p3.ID, p3.LastName }
				where p1.ID == 1
				select new Person { ID = p1.ID, FirstName = p2.FirstName, LastName = p3.LastName });
		}

		[Test]
		public void InnerJoin6([DataSources] string context)
		{
			using var db = GetDataContext(context);

			TestJohn(
				from p1 in db.Person
					join p2 in from p3 in db.Person select new { ID = p3.ID + 1, p3.FirstName } on p1.ID equals p2.ID - 1
				where p1.ID == 1
				select new Person { ID = p1.ID, FirstName = p2.FirstName });

			Assert.That(GetCurrentBaselines(), Does.Not.Contain("JOIN"));
		}

		[Test]
		public void InnerJoin7([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in
					from ch in Child
					join p in Parent on ch.ParentID equals p.ParentID
					select ch.ParentID + p.ParentID
				where t > 2
				select t
				,
				from t in
					from ch in db.Child
					join p in db.Parent on ch.ParentID equals p.ParentID
					select ch.ParentID + p.ParentID
				where t > 2
				select t);
		}

		[Test]
		public void InnerJoin8([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from t in
					from ch in Child
					join p in Parent on ch.ParentID equals p.ParentID
					select new { ID = ch.ParentID + p.ParentID }
				where t.ID > 2
				select t,
				from t in
					from ch in db.Child
					join p in db.Parent on ch.ParentID equals p.ParentID
					select new { ID = ch.ParentID + p.ParentID }
				where t.ID > 2
				select t);
		}

		[Test]
		public void InnerJoin9([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from g in GrandChild
				join p in Parent4 on g.Child!.ParentID equals p.ParentID
				where g.ParentID < 10 && p.Value1 == TypeValue.Value3
				select g,
				from g in db.GrandChild
				join p in db.Parent4 on g.Child!.ParentID equals p.ParentID
				where g.ParentID < 10 && p.Value1 == TypeValue.Value3
				select g);
		}

		[Test]
		public void InnerJoin10([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join g in GrandChild on p.ParentID equals g.ParentID into q
				from q1 in q
				select new { p.ParentID, q1.GrandChildID },
				from p in db.Parent
				join g in db.GrandChild on p.ParentID equals g.ParentID into q
				from q1 in q
				select new { p.ParentID, q1.GrandChildID });
		}

		[Test]
		public void GroupJoin1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join ch in Child on p.ParentID equals ch.ParentID into lj1
				where p.ParentID == 1
				select p,
				from p in db.Parent
				join ch in db.Child on p.ParentID equals ch.ParentID into lj1
				where p.ParentID == 1
				select p);
		}

		[Test]
		public void GroupJoin2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID into lj
					where p.ParentID == 1
					select new { p, lj };

			var list = q.ToList();

			Assert.That(list, Has.Count.EqualTo(1));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(list[0].p.ParentID, Is.EqualTo(1));
				Assert.That(list[0].lj.Count(), Is.EqualTo(1));
			}

			var ch = list[0].lj.ToList();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ch[0].ParentID, Is.EqualTo(1));
				Assert.That(ch[0].ChildID, Is.EqualTo(11));
			}
		}

		[Test]
		public void GroupJoin3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q1 = Parent
					.GroupJoin(
						Child,
						p  => p.ParentID,
						ch => ch.ParentID,
						(p, lj1) => new { p, lj1 = new { lj1 } }
					)
					.Where (t => t.p.ParentID == 2)
					.Select(t => new { t.p, t.lj1 });

			var list1 = q1.ToList();

			var q2 = db.Parent
					.GroupJoin(
						db.Child,
						p  => p.ParentID,
						ch => ch.ParentID,
						(p, lj1) => new { p, lj1 = new { lj1 } }
					)
					.Where (t => t.p.ParentID == 2)
					.Select(t => new { t.p, t.lj1 });

			var list2 = q2.ToList();

			Assert.That(list2, Has.Count.EqualTo(list1.Count));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(list2[0].p.ParentID, Is.EqualTo(list1[0].p.ParentID));
				Assert.That(list2[0].lj1.lj1.Count(), Is.EqualTo(list1[0].lj1.lj1.Count()));
			}
		}

		[Test]
		public void GroupJoin4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q1 =
					from p in Parent
					join ch in
							from c in Child select new { c.ParentID, c.ChildID }
						on p.ParentID equals ch.ParentID into lj1
					where p.ParentID == 3
					select new { p, lj1 };

			var list1 = q1.ToList();

			var q2 =
					from p in db.Parent
					join ch in
							from c in db.Child select new { c.ParentID, c.ChildID }
						on p.ParentID equals ch.ParentID into lj1
					where p.ParentID == 3
					select new { p, lj1 };

			var list2 = q2.ToList();

			Assert.That(list2, Has.Count.EqualTo(list1.Count));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(list2[0].p.ParentID, Is.EqualTo(list1[0].p.ParentID));
				Assert.That(list2[0].lj1.Count(), Is.EqualTo(list1[0].lj1.Count()));
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void GroupJoin5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expectedQuery = from p in Parent
								join ch in Child on p.ParentID equals ch.ParentID into lj1
								orderby p.ParentID
								where p.ParentID >= 1
								select lj1.OrderBy(c => c.ChildID).FirstOrDefault();

			var actualQuery = from p in db.Parent
							  join ch in db.Child on p.ParentID equals ch.ParentID into lj1
							  orderby p.ParentID
							  where p.ParentID >= 1
							  select lj1.OrderBy(c => c.ChildID).FirstOrDefault();

			var expected = expectedQuery.ToArray();
			var actual   = actualQuery.ToArray();

			AreEqual(expected, actual);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void GroupJoin51([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result =
				(
					from p in db.Parent
					join ch in db.Child on p.ParentID equals ch.ParentID into lj1
					where p.ParentID == 1
					select new { p1 = lj1, p2 = lj1.OrderByDescending(e => e.ChildID).First() }
				).ToList();

			var expected =
				(
					from p in Parent
					join ch in Child on p.ParentID equals ch.ParentID into lj1
					where p.ParentID == 1
					select new { p1 = lj1, p2 = lj1.OrderByDescending(e => e.ChildID).First() }
				).ToList();

			Assert.That(result, Has.Count.EqualTo(expected.Count));
			AreEqual(expected[0].p1, result[0].p1);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void GroupJoin52([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join ch in Child on p.ParentID equals ch.ParentID into lj1
				where p.ParentID == 1
				select lj1.First().ParentID
				,
				from p in db.Parent
				join ch in db.Child on p.ParentID equals ch.ParentID into lj1
				where p.ParentID == 1
				select lj1.First().ParentID);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void GroupJoin53([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join ch in Child on p.ParentID equals ch.ParentID into lj1
				where p.ParentID == 1
				select lj1.Select(_ => _.ParentID).First()
				,
				from p in db.Parent
				join ch in db.Child on p.ParentID equals ch.ParentID into lj1
				where p.ParentID == 1
				select lj1.Select(_ => _.ParentID).First());
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ProviderName.Firebird25, TestProvName.AllMySql57, TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void GroupJoin54([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join ch in Child on p.ParentID equals ch.ParentID into lj1
				where p.ParentID == 1
				select new { p1 = lj1.Count(), p2 = lj1.First() }
				,
				from p in db.Parent
				join ch in db.Child on p.ParentID equals ch.ParentID into lj1
				where p.ParentID == 1
				select new { p1 = lj1.Count(), p2 = lj1.First() });
		}

		[Test]
		public void GroupJoin6([DataSources] string context)
		{
			var n = 1;

			using var db = GetDataContext(context);
			var q1 =
					from p in Parent
					join c in Child on p.ParentID + n equals c.ParentID into lj
					where p.ParentID == 1
					select new { p, lj };

			var list1 = q1.ToList();
			var ch1   = list1[0].lj.ToList();

			var q2 =
					from p in db.Parent
					join c in db.Child on p.ParentID + n equals c.ParentID into lj
					where p.ParentID == 1
					select new { p, lj };

			var list2 = q2.ToList();

			Assert.That(list2, Has.Count.EqualTo(list1.Count));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(list2[0].p.ParentID, Is.EqualTo(list1[0].p.ParentID));
				Assert.That(list2[0].lj.Count(), Is.EqualTo(list1[0].lj.Count()));
			}

			var ch2 = list2[0].lj.OrderBy(_ => _.ChildID).ToList();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ch2[0].ParentID, Is.EqualTo(ch1[0].ParentID));
				Assert.That(ch2[0].ChildID, Is.EqualTo(ch1[0].ChildID));
			}
		}

		[Test]
		public void GroupJoin7([DataSources(TestProvName.AllFirebird)] string context)
		{
			var n = 1;

			using var db = GetDataContext(context);
			var q1 =
					from p in Parent
					join c in Child on new { id = p.ParentID } equals new { id = c.ParentID - n } into j
					where p.ParentID == 1
					select new { p, j };

			var list1 = q1.ToList();
			var ch1   = list1[0].j.OrderBy(_ => _.ChildID).ThenBy(_ => _.ParentID).ToList();

			var q2 =
					from p in db.Parent
					join c in db.Child on new { id = p.ParentID } equals new { id = c.ParentID - n } into j
					where p.ParentID == 1
					select new { p, j };

			var list2 = q2.ToList();

			Assert.That(list2, Has.Count.EqualTo(list1.Count));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(list2[0].p.ParentID, Is.EqualTo(list1[0].p.ParentID));
				Assert.That(list2[0].j.Count(), Is.EqualTo(list1[0].j.Count()));
			}

			var ch2 = list2[0].j.OrderBy(_ => _.ChildID).ThenBy(_ => _.ParentID).ToList();
			using (Assert.EnterMultipleScope())
			{
				Assert.That(ch2[0].ParentID, Is.EqualTo(ch1[0].ParentID));
				Assert.That(ch2[0].ChildID, Is.EqualTo(ch1[0].ChildID));
			}
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void GroupJoin8([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join c in Child on p.ParentID equals c.ParentID into g
				select new { Child = g.OrderBy(c => c.ChildID).FirstOrDefault() }
				,
				from p in db.Parent
				join c in db.Child on p.ParentID equals c.ParentID into g
				select new { Child = g.OrderBy(c => c.ChildID).FirstOrDefault() });
		}

		// Access has strange order strategy
		// Informix move constant column value from left-joined subquery to top level even for null records
		[Test]
		public void GroupJoin9([DataSources(TestProvName.AllNativeAccess, TestProvName.AllInformix)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.GroupJoin(
					db.Parent,
					x => new { Id = x.ParentID },
					y => new { Id = y.ParentID },
					(xid, yid) => new { xid, yid }
				)
				.SelectMany(
					y => y.yid.DefaultIfEmpty(),
					(x1, y) => new { x1.xid, y }
				)
				.GroupJoin(
					db.Parent,
					x => new { Id = x.xid.ParentID },
					y => new { Id = y.ParentID     },
					(x2, y) => new { x2.xid, x2.y, h = y }
				)
				.SelectMany(
					a => a.h.DefaultIfEmpty(),
					(x3, a) => new { x3.xid, x3.y, a }
				)
				.GroupJoin(
					db.Parent,
					x => new { Id = x.xid.ParentID },
					y => new { Id = y.ParentID     },
					(x4, y) => new { x4.xid, x4.y, x4.a, p = y }
				)
				.SelectMany(
					z => z.p.DefaultIfEmpty(),
					(x5, z) => new { x5.xid, z, x5.y, x5.a }
				)
				.GroupJoin(
					db.Parent,
					x => new { Id = x.xid.ParentID },
					y => new { Id = y.Value1 ?? 1 },
					(x6, y) => new { x6.xid, xy = x6.y, x6.a, x6.z, y }
				)
				.SelectMany(
					z => z.y.DefaultIfEmpty(),
					(x7, z) => new { x7.xid, z, x7.xy, x7.a, xz = x7.z }
				)
				.GroupJoin(
					db.Parent,
					x => new { Id = x.xid.ParentID },
					y => new { Id = y.ParentID     },
					(x8, y) => new { x8.xid, x8.z, x8.xy, x8.a, x8.xz, y }
				)
				.SelectMany(
					a => a.y.DefaultIfEmpty(),
					(x9, a) => new { x9.xid, x9.z, x9.xy, xa = x9.a, x9.xz, a }
				);

			var sql = query.ToSqlQuery().Sql;

			// Result SQL should not contain JOINs with subqueries
			sql.ShouldContain("SELECT", Exactly.Once());

			AssertQuery(query);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void GroupJoinAny1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join c in Child on p.ParentID equals c.ParentID into t
				select new { p.ParentID, n = t.Any() },
				from p in db.Parent
				join c in db.Child on p.ParentID equals c.ParentID into t
				select new { p.ParentID, n = t.Any() });
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void GroupJoinAny2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join c in Child on p.ParentID equals c.ParentID into t
				select new { p.ParentID, n = t.Select(t1 => t1.ChildID > 0).Any() },
				from p in db.Parent
				join c in db.Child on p.ParentID equals c.ParentID into t
				select new { p.ParentID, n = t.Select(t1 => t1.ChildID > 0).Any() });
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void GroupJoinAny3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				let c = from c in Child where p.ParentID == c.ParentID select c
				select new { p.ParentID, n = c.Any() },
				from p in db.Parent
				let c = from c in db.Child where p.ParentID == c.ParentID select c
				select new { p.ParentID, n = c.Any() });
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void GroupJoinAny4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				select new { p.ParentID, n = (from c in Child where p.ParentID == c.ParentID select c).Any() },
				from p in db.Parent
				select new { p.ParentID, n = (from c in db.Child where p.ParentID == c.ParentID select c).Any() });
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test]
		public void GroupJoinAny5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join c in Child on p.ParentID equals c.ParentID into t
				select new { n = t.Any() },
				from p in db.Parent
				join c in db.Child on p.ParentID equals c.ParentID into t
				where 1 > 0
				select new { n = t.Any() });
		}

		[Test]
		public void LeftJoin1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join ch in Child on p.ParentID equals ch.ParentID into lj1
				from ch in lj1.DefaultIfEmpty()
				where p.ParentID >= 4
				select new { p, ch }
				,
				from p in db.Parent
				join ch in db.Child on p.ParentID equals ch.ParentID into lj1
				from ch in lj1.DefaultIfEmpty()
				where p.ParentID >= 4
				select new { p, ch });
		}

		[Test]
		public void LeftJoin2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join ch in Child on p.ParentID equals ch.ParentID into lj1
				from ch in lj1.DefaultIfEmpty()
				select new { p, ch }
				,
				from p in db.Parent
				join ch in db.Child on p.ParentID equals ch.ParentID into lj1
				from ch in lj1.DefaultIfEmpty()
				select new { p, ch });
		}

		[Test]
		public void LeftJoin3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from c in Child select c.Parent,
				from c in db.Child select c.Parent);
		}

		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void LeftJoin4([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				Parent
					.GroupJoin(Child,
						x => new { x.ParentID, x.Value1 },
						y => new { y.ParentID, Value1 = (int?)y.ParentID },
						(x1, y1) => new { Parent = x1, Child = y1 })
					.SelectMany(
						y2 => y2.Child.DefaultIfEmpty(),
						(x3, y3) => new { x3.Parent, Child = x3.Child.FirstOrDefault() })
					.Where(x4 => x4.Parent.ParentID == 1 && x4.Parent.Value1 != null)
					.OrderBy(x5 => x5.Parent.ParentID)
				,
				db.Parent
					.GroupJoin(db.Child,
						x1 => new { x1.ParentID, x1.Value1 },
						y1 => new { y1.ParentID, Value1 = (int?)y1.ParentID },
						(x2, y2) => new { Parent = x2, Child = y2 })
					.SelectMany(
						y3 => y3.Child.DefaultIfEmpty(),
						(x4, y4) => new { x4.Parent, Child = x4.Child.FirstOrDefault() })
					.Where(x5 => x5.Parent.ParentID == 1 && x5.Parent.Value1 != null)
					.OrderBy(x6 => x6.Parent.ParentID));
		}

		[Test]
		public void LeftJoinRemoval([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = 
				from p in db.Parent
				from ch in db.Child.Where(ch => p.ParentID == ch.ParentID).DefaultIfEmpty()
				from ch1 in db.Child.Where(ch1 => ch.ChildID == ch1.ChildID)
				select ch1;

			var ts = query.GetTableSource();

			ts.Joins.ShouldAllBe(j => j.JoinType == JoinType.Inner);

			AssertQuery(query);
		}

		// `!(v <= 20)` is inverted into `v > 20` that also takes a NULL, so it keeps the parents without children
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6608")]
		public void LeftJoinKeptByNegatedComparison([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var notLessOrEqual =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where !(v <= 20)
				select new { p.ParentID, V = v };

			AssertQuery(notLessOrEqual);

			var notGreaterOrEqual =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where !(v >= 20)
				select new { p.ParentID, V = v };

			AssertQuery(notGreaterOrEqual);

			var notGreater =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where !(v > 20)
				select new { p.ParentID, V = v };

			AssertQuery(notGreater);

			var notLess =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where !(v < 20)
				select new { p.ParentID, V = v };

			AssertQuery(notLess);

			// the column on the right
			var columnOnRight =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where !(20 <= v)
				select new { p.ParentID, V = v };

			AssertQuery(columnOnRight);

			var entityMember =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				where !((int?)c.ChildID <= 20)
				select new { p.ParentID, ChildID = (int?)c.ChildID };

			AssertQuery(entityMember);

			var expected =
				from p in Parent
				from v in Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where !(v <= 20)
				select p.ParentID;

			var entityMemberWithoutCast =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.DefaultIfEmpty()
				where !(c.ChildID <= 20)
				select p.ParentID;

			// not AssertQuery: its expected side reads the member of a missing child as 0, the database as NULL
			AreEqual(expected, entityMemberWithoutCast);
		}

		// native Access rejects an INNER JOIN whose ON also filters another table ("JOIN expression not supported")
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6608")]
		public void LeftJoinKeptByNegatedComparisonInNextJoin([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				from p2 in db.Parent
					.Where(p2 => p2.ParentID == p.ParentID && !(v <= 20))
				select new { p2.ParentID, V = v };

			AssertQuery(query);
		}

		// CLR orders a NULL string before any other: only the parents without a person match
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6608")]
		public void LeftJoinKeptByStringCompare([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected =
				from p in Parent
				from n in Person
					.Where(x => x.ID == p.ParentID)
					.Select(x => x.FirstName)
					.DefaultIfEmpty()
				where string.Compare(n, "A") < 0
				select new { p.ParentID, Name = n };

			var query =
				from p in db.Parent
				from n in db.Person
					.Where(x => x.ID == p.ParentID)
					.Select(x => x.FirstName)
					.DefaultIfEmpty()
				where string.Compare(n, "A") < 0
				select new { p.ParentID, Name = n };

			// not AssertQuery: its expected side answers 0 for a comparison of a NULL string and finds no rows
			AreEqual(expected, query);

			var columnOnRight =
				from p in db.Parent
				from n in db.Person
					.Where(x => x.ID == p.ParentID)
					.Select(x => x.FirstName)
					.DefaultIfEmpty()
				where string.Compare("A", n) > 0
				select new { p.ParentID, Name = n };

			AssertQuery(columnOnRight);

			var lessOrEqual =
				from p in db.Parent
				from n in db.Person
					.Where(x => x.ID == p.ParentID)
					.Select(x => x.FirstName)
					.DefaultIfEmpty()
				where string.Compare(n, "A") <= 0
				select new { p.ParentID, Name = n };

			AssertQuery(lessOrEqual);

			var greaterOrEqualColumnOnRight =
				from p in db.Parent
				from n in db.Person
					.Where(x => x.ID == p.ParentID)
					.Select(x => x.FirstName)
					.DefaultIfEmpty()
				where string.Compare("A", n) >= 0
				select new { p.ParentID, Name = n };

			AssertQuery(greaterOrEqualColumnOnRight);
		}

		[Test]
		public void LeftJoinReplacedByComparison([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var greater =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where v > 20
				select new { p.ParentID, V = v };

			greater
				.GetTableSource()
				.Joins
				.ShouldAllBe(j => j.JoinType == JoinType.Inner);

			AssertQuery(greater);

			var less =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where v < 20
				select new { p.ParentID, V = v };

			less
				.GetTableSource()
				.Joins
				.ShouldAllBe(j => j.JoinType == JoinType.Inner);

			AssertQuery(less);

			var equal =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where v == 21
				select new { p.ParentID, V = v };

			equal
				.GetTableSource()
				.Joins
				.ShouldAllBe(j => j.JoinType == JoinType.Inner);

			AssertQuery(equal);
		}

		[Test]
		public void LeftJoinReplacedByComparisonOrEqual([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var greaterOrEqual =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where v >= 21
				select new { p.ParentID, V = v };

			greaterOrEqual
				.GetTableSource()
				.Joins
				.ShouldAllBe(j => j.JoinType == JoinType.Inner);

			AssertQuery(greaterOrEqual);

			var lessOrEqual =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where v <= 20
				select new { p.ParentID, V = v };

			lessOrEqual
				.GetTableSource()
				.Joins
				.ShouldAllBe(j => j.JoinType == JoinType.Inner);

			AssertQuery(lessOrEqual);
		}

		// without CompareNulls.LikeClr a NULL satisfies no comparison, inverted or not
		[Test]
		public void LeftJoinReplacedByNegatedComparisonWithSqlNulls([DataSources] string context, [Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			using var db = GetDataContext(context, o => o.UseCompareNulls(compareNulls));

			var query =
				from p in db.Parent
				from v in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => (int?)c.ChildID)
					.DefaultIfEmpty()
				where !(v <= 20)
				select new { p.ParentID, V = v };

			query
				.GetTableSource()
				.Joins
				.ShouldAllBe(j => j.JoinType == JoinType.Inner);

			var expected =
				from p in Parent
				from c in Child
					.Where(c => c.ParentID == p.ParentID)
				where c.ChildID > 20
				select new { p.ParentID, V = (int?)c.ChildID };

			// not AssertQuery: LINQ to Objects keeps the parents without children, as CompareNulls.LikeClr does
			AreEqual(expected, query);
		}

		[Test]
		public void LeftJoinSubqueryDoNotOptimize([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			var q1 =
				from p in db.Person
				select new
				{
					p.ID,
					MiddleName = p.MiddleName ?? "default1",
				};

			var q2 =
				from p in db.Person
				join m in q1 on p.ID equals m.ID + 1 into lj1
				from m in lj1.DefaultIfEmpty()
				select new
				{
					p.ID,
					MiddleName = Sql.AsSql(m.MiddleName ?? "default2"),
				};

			var sql = q2.ToSqlQuery().Sql;

			sql.ShouldContain("default1");
			sql.ShouldContain("default2");

			sql.ShouldContain("SELECT", Exactly.Twice());

			AssertQuery(q2);
		}

		[ActiveIssue("Oracle 11g bug: merged outer-joined view returns COALESCE constant for null-extended row", Configurations = [TestProvName.AllOracle11])]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/5970")]
		public void LeftJoinOverCoalescedProjection([DataSources(TestProvName.AllNativeAccess)] string context, [Values] bool parameterDependent)
		{
			using var db = GetDataContext(context);

			var ids = new[] { 1, 2, 3, 4 };

			var q1 =
				from p in db.Person
				select new
				{
					p.ID,
					MiddleName = p.MiddleName ?? "default1",
				};

			var q2 =
				from p in db.Person
				join m in q1 on p.ID equals m.ID + 1 into lj1
				from m in lj1.DefaultIfEmpty()
				select new
				{
					p.ID,
					MiddleName = Sql.AsSql(m.MiddleName == null ? "default2" : m.MiddleName),
				};

			if (parameterDependent)
				q2 = q2.Where(r => ids.Contains(r.ID));

			AssertQuery(q2.OrderBy(r => r.ID));
		}

		[Table("Child")]
		public class CountedChild
		{
			public static int Count;

			public CountedChild()
			{
				Count++;
			}

			[Column] public int ParentID;
			[Column] public int ChildID;
		}

		[Test]
		public void LeftJoin5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join ch in db.GetTable<CountedChild>() on p.ParentID equals ch.ParentID into lj1
					from ch in lj1.DefaultIfEmpty()
					where ch == null
					select new { p, ch, ch1 = ch };

			CountedChild.Count = 0;

			var _ = q.ToList();

			Assert.That(CountedChild.Count, Is.Zero);
		}

		[Test]
		public void LeftJoin6([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				from ch in Child.Where(c => p.ParentID == c.ParentID).DefaultIfEmpty()
				where p.ParentID >= 4
				select new { p, ch }
				,
				from p in db.Parent
				from ch in db.Child.Where(c => p.ParentID == c.ParentID).DefaultIfEmpty()
				where p.ParentID >= 4
				select new { p, ch });
		}

		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "JOIN ON expression must be a conjunction of equality predicates")]
		// #6215: Jet applies a false ON conjunct that reads no joined column as a filter, dropping the outer rows
		[ThrowsForProvider(typeof(ShouldAssertException), TestProvName.AllNativeAccess, ErrorMessage = "is missing", AlsoWhenParameter = "matches", AlsoWhenValue = false)]
		[Test]
		public void LeftJoinTableFreePredicateOverNestedRightJoin([DataSources] string context, [Values] bool matches)
		{
			using var db = GetDataContext(context);

			// server-decided, so the optimizer cannot fold it away; compared as a year because Firebird 4+ types a
			// parameter compared to CURRENT_TIMESTAMP as TIMESTAMP WITH TIME ZONE (#5915)
			var year = 2000;

			var nested =
				from c in db.Child
				from g in db.GrandChild.RightJoin(g => g.ChildID == c.ChildID)
				select new { c, g };

			var query = matches
				? db.Parent.LeftJoin(nested, (p, x) => p.ParentID == x.g.ParentID && Sql.CurrentTimestamp.Year > year, (p, x) => new { p.ParentID, GrandChildID = (int?)x.g.GrandChildID })
				: db.Parent.LeftJoin(nested, (p, x) => p.ParentID == x.g.ParentID && Sql.CurrentTimestamp.Year < year, (p, x) => new { p.ParentID, GrandChildID = (int?)x.g.GrandChildID });

			var actual = query
				.ToList()
				.Select(r => (r.ParentID, r.GrandChildID));

			var nestedRows = GrandChild
				.SelectMany(g => Child
					.Where(c => c.ChildID == g.ChildID)
					.Select(c => g)
					.DefaultIfEmpty(g));

			var expected = Parent
				.SelectMany(p => nestedRows
					.Where(g => p.ParentID == g.ParentID && matches)
					.Select(g => (p.ParentID, (int?)g.GrandChildID))
					.DefaultIfEmpty((p.ParentID, null)));

			actual.ShouldBe(expected, ignoreOrder: true);
		}

		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "JOIN ON expression must be a conjunction of equality predicates")]
		[Test]
		public void LeftJoinJoinedSidePredicateOverNestedRightJoin([DataSources] string context, [Values(11, -1)] int id)
		{
			using var db = GetDataContext(context);

			var nested =
				from c in db.Child
				from g in db.GrandChild.RightJoin(g => g.ChildID == c.ChildID)
				select new { c, g };

			var actual = db.Parent
				.LeftJoin(nested, (p, x) => p.ParentID == x.g.ParentID && x.c.ChildID > id, (p, x) => new { p.ParentID, GrandChildID = (int?)x.g.GrandChildID })
				.ToList()
				.Select(r => (r.ParentID, r.GrandChildID));

			var nestedRows = GrandChild
				.SelectMany(g => Child
					.Where(c => c.ChildID == g.ChildID)
					.Select(c => (c: (Child?)c, g))
					.DefaultIfEmpty((c: null, g)));

			var expected = Parent
				.SelectMany(p => nestedRows
					.Where(x => p.ParentID == x.g.ParentID && x.c != null && x.c.ChildID > id)
					.Select(x => (p.ParentID, (int?)x.g.GrandChildID))
					.DefaultIfEmpty((p.ParentID, null)));

			actual.ShouldBe(expected, ignoreOrder: true);
		}

		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "JOIN ON expression must be a conjunction of equality predicates")]
		[Test]
		public void LeftJoinPredicateOverNestedJoinColumn([DataSources] string context, [Values] bool inner)
		{
			using var db = GetDataContext(context);

			var nested = inner
				? from c in db.Child
				  from g in db.GrandChild.InnerJoin(g => g.ChildID == c.ChildID)
				  select new { c, g }
				: from c in db.Child
				  from g in db.GrandChild.LeftJoin(g => g.ChildID == c.ChildID)
				  select new { c, g };

			var query = db.Parent.LeftJoin(
				nested,
				(p, x) => p.ParentID == x.c.ParentID && x.g.GrandChildID > 300,
				(p, x) => new { p.ParentID, ChildID = (int?)x.c.ChildID, GrandChildID = (int?)x.g.GrandChildID });

			var actual = query
				.ToList()
				.Select(r => (r.ParentID, r.ChildID, r.GrandChildID));

			var nestedRows = Child
				.SelectMany(c => GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => (c, g: (Model.GrandChild?)g))
					.DefaultIfEmpty((c, g: null))
					.Where(x => !inner || x.g != null))
				.ToList();

			var expected = Parent
				.SelectMany(p => nestedRows
					.Where(x => p.ParentID == x.c.ParentID && x.g?.GrandChildID > 300)
					.Select(x => (p.ParentID, (int?)x.c.ChildID, x.g?.GrandChildID))
					.DefaultIfEmpty((p.ParentID, null, null)));

			actual.ShouldBe(expected, ignoreOrder: true);
		}

		[Test]
		public void MultipleLeftJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var result =
					from parent             in db.Parent
					join child              in db.Child      on parent.ParentID equals child.ParentID      into childTemp
					join grandChild         in db.GrandChild on parent.ParentID equals grandChild.ParentID into grandChildTemp
					from grandChildLeftJoin in grandChildTemp.DefaultIfEmpty()
					from childLeftJoin      in childTemp.DefaultIfEmpty()
					select new { parent.ParentID, ChildID = (int?)childLeftJoin.ChildID, GrandChildID = (int?)grandChildLeftJoin.GrandChildID };

			var expected =
					from parent             in Parent
					join child              in Child      on parent.ParentID equals child.ParentID      into childTemp
					join grandChild         in GrandChild on parent.ParentID equals grandChild.ParentID into grandChildTemp
					from grandChildLeftJoin in grandChildTemp.DefaultIfEmpty()
					from childLeftJoin      in childTemp.DefaultIfEmpty()
					select new { parent.ParentID, childLeftJoin?.ChildID, grandChildLeftJoin?.GrandChildID };

			AreEqual(expected, result);
		}

		[Test]
		public void SubQueryJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join ch in
						from c in Child
						where c.ParentID > 0
						select new { c.ParentID, c.ChildID }
					on p.ParentID equals ch.ParentID into lj1
				from ch in lj1.DefaultIfEmpty()
				select p
				,
				from p in db.Parent
				join ch in
						from c in db.Child
						where c.ParentID > 0
						select new { c.ParentID, c.ChildID }
					on p.ParentID equals ch.ParentID into lj1
				from ch in lj1.DefaultIfEmpty()
				select p);
		}

		[Test]
		public void ReferenceJoin1([DataSources(TestProvName.AllAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var query = from c in db.Child
				join g in db.GrandChild on c equals g.Child
				select new { c.ParentID, g.GrandChildID };

			var xx = query.ToList();

			AreEqual(
				from c in    Child join g in    GrandChild on c equals g.Child select new { c.ParentID, g.GrandChildID },
				from c in db.Child join g in db.GrandChild on c equals g.Child select new { c.ParentID, g.GrandChildID });
		}

		[Test]
		public void ReferenceJoin2([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			AreEqual(
				from g in    GrandChild
					join c in    Child on g.Child equals c
				select new { c.ParentID, g.GrandChildID },
				from g in db.GrandChild
					join c in db.Child on g.Child equals c
				select new { c.ParentID, g.GrandChildID });
		}

		[Test]
		public void JoinByAnonymousTest([DataSources(TestProvName.AllAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join c in Child on new { Parent = p, p.ParentID } equals new { c.Parent, c.ParentID }
				select new { p.ParentID, c.ChildID },
				from p in db.Parent
				join c in db.Child on new { Parent = p, p.ParentID } equals new { c.Parent, c.ParentID }
				select new { p.ParentID, c.ChildID });
		}

		[Test]
		public void FourTableJoin([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join c1 in Child on p.ParentID equals c1.ParentID
				join c2 in GrandChild on c1.ParentID equals c2.ParentID
				join c3 in GrandChild on c2.ParentID equals c3.ParentID
				select new { p, c1Key = c1.ChildID, c2Key = c2.GrandChildID, c3Key = c3.GrandChildID }
				,
				from p in db.Parent
				join c1 in db.Child on p.ParentID equals c1.ParentID
				join c2 in db.GrandChild on c1.ParentID equals c2.ParentID
				join c3 in db.GrandChild on c2.ParentID equals c3.ParentID
				select new { p, c1Key = c1.ChildID, c2Key = c2.GrandChildID, c3Key = c3.GrandChildID });
		}

		[Test]
		public void ProjectionTest1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p1 in Person
				join p2 in Person on p1.ID equals p2.ID
				select new { ID1 = new { Value = p1.ID }, FirstName2 = p2.FirstName, } into p1
				select p1.ID1.Value
				,
				from p1 in db.Person
				join p2 in db.Person on p1.ID equals p2.ID
				select new { ID1 = new { Value = p1.ID }, FirstName2 = p2.FirstName, } into p1
				select p1.ID1.Value);
		}

		[Test]
		public void LeftJoinTest([DataSources] string context)
		{
			// Reproduces the problem described here: http://rsdn.ru/forum/prj.rfd/4221837.flat.aspx
			using var db = GetDataContext(context);
			var q =
					from p1 in db.Person
					join p2 in db.Person on p1.ID equals p2.ID into g
					from p2 in g.DefaultIfEmpty() // yes I know the join will always succeed and it'll never be null, but just for test's sake :)
					select new { p1, p2 };

			var list = q.ToList(); // NotImplementedException? :(
			Assert.That(list, Is.Not.Empty);
		}

		[Test]
		public void LeftJoinTest2([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			// THIS TEST MUST BE RUN IN RELEASE CONFIGURATION (BECAUSE IT PASSES UNDER DEBUG CONFIGURATION)
			// Reproduces the problem described here: http://rsdn.ru/forum/prj.rfd/4221837.flat.aspx

			using var db = GetDataContext(context);
			var q =
					from p1 in db.Patient
					join p2 in db.Patient on p1.Diagnosis equals p2.Diagnosis into g
					from p2 in g.DefaultIfEmpty() // yes I know the join will always succeed and it'll never be null, but just for test's sake :)
					join p3 in db.Person on p2.PersonID equals p3.ID
					select new { p1, p2, p3 };

			var arr = q.ToArray(); // NotImplementedException? :(
			Assert.That(arr, Is.Not.Empty);
		}

		// Query is not executed: Parent has no unique key, so JoinsOptimizer cannot collapse the self-join
		// chain, and no server optimizes 101 joins within the default 30s command timeout. What this test
		// guards is the query build, which needs no server - see StackOverflowExecute for the executed one.
		[Test]
		public void StackOverflow([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from c in db.Child
					join p in db.Parent on c.ParentID equals p.ParentID
					select new { p, c };

			for (var i = 0; i < 100; i++)
			{
				q =
					from c in q
					join p in db.Parent on c.p.ParentID equals p.ParentID
					select new { p, c.c };
			}

			var sql = q.ToSqlQuery().Sql;
			sql.ShouldNotBeNullOrEmpty();

			BaselinesManager.LogQuery(sql);
		}

		[Test]
		public void StackOverflowExecute([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from c in db.Child
					join p in db.Parent on c.ParentID equals p.ParentID
					select new { p, c };

			for (var i = 0; i < 10; i++)
			{
				q =
					from c in q
					join p in db.Parent on c.p.ParentID equals p.ParentID
					select new { p, c.c };
			}

			var list = q.ToList();
			list.ShouldNotBeEmpty();
		}

		[Test]
		public void ApplyJoin([IncludeDataSources(TestProvName.AllSqlServer2008Plus, TestProvName.AllPostgreSQL93Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from ch in db.Child
					from p in new Model.Functions(db).GetParentByID(ch.Parent!.ParentID)
					select p;

			var _ = q.ToList();
		}

		// MySQL doesn't support user-defined table functions
		// system-defined JSON_TABLE function could be used with LATERAL, but it is not an easy task to define it...
		[ActiveIssue(ErrorTypeName = "System.FormatException", ErrorMessage = "Input string was not in a correct format.",
			Details = "no-issue: Implement JSON_TABLE-like functions support. Without it the apply source is emitted as something MySQL parses as a number and rejects. A tracker search for JSON_TABLE found nothing.")]
		[Test]
		public void ApplyJoin_MySql([IncludeDataSources(TestProvName.AllMySqlWithApply)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from ch in db.Child
					from p in JsonTable()
					select p;

			var _ = q.ToList();
		}

		[Sql.TableExpression("JSON_TABLE('[ {\"ParentID\": 1}, {\"Value1\": 2} ]', '$[*]' COLUMNS( ParentID INT PATH '$.ParentID', Value1 INT PATH '$.Value1')")]
		private static ITable<Parent> JsonTable() => throw new ServerSideOnlyException(nameof(JsonTable));

		[Test(Description = "https://github.com/igor-tkachev/bltoolkit/issues/257")]
		public void GroupByDateAfterJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from m in db.Types
					join p in db.Parent on m.ID equals p.ParentID
					group m by new
					{
						m.DateTimeValue.Date
					}
					into b
					select new
					{
						QualiStatusByDate = b.Key,
						Count             = b.Count()
					};

			var _ = q.ToList();
		}

		[Test]
		public void NullJoin1([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p1 in Parent
				join p2 in Parent on new { p1.ParentID, p1.Value1 } equals new { p2.ParentID, p2.Value1 }
				select p2
				,
				from p1 in db.Parent
				join p2 in db.Parent on new { p1.ParentID, p1.Value1 } equals new { p2.ParentID, p2.Value1 }
				select p2);
		}

		[Test]
		public void NullJoin2([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p1 in Parent
				join p2 in Parent
					on new { a = new { p1.ParentID, p1.Value1 } }
					equals new { a = new { p2.ParentID, p2.Value1 } }
				select p2
				,
				from p1 in db.Parent
				join p2 in db.Parent
					on new { a = new { p1.ParentID, p1.Value1 } }
					equals new { a = new { p2.ParentID, p2.Value1 } }
				select p2);
		}

		[Test]
		public void NullWhereJoin([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p1 in Parent
				from p2 in Parent.Where(p => p1.ParentID == p.ParentID && p1.Value1 == p.Value1)
				select p2
				,
				from p1 in db.Parent
				from p2 in db.Parent.Where(p => p1.ParentID == p.ParentID && p1.Value1 == p.Value1)
				select p2);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void JoinSubQueryCount([DataSources(TestProvName.AllClickHouse)]
			string context)
		{
			var n = 1;

			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				where p.ParentID > 0
				join c in Child on p.ParentID equals c.ParentID into t
				//select new { p.ParentID, count = t.Count() }
				select new { p.ParentID, count = t.Where(c => c.ChildID != p.ParentID * 10 + n).Count() }
				,
				from p in db.Parent
				where p.ParentID > 0
				join c in db.Child on p.ParentID equals c.ParentID into t
				//select new { p.ParentID, count = t.Count() }
				select new { p.ParentID, count = t.Where(c => c.ChildID != p.ParentID * 10 + n).Count() }
				);
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void JoinSubQuerySum([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				where p.ParentID > 0
				join c in Child on p.ParentID equals c.ParentID into t
				//select new { p.ParentID, count = t.Count() }
				select new { p.ParentID, count = t.Where(c => c.ChildID != p.ParentID * 10 + 1).Sum(c => c.ChildID) }
				,
				from p in db.Parent
				where p.ParentID > 0
				join c in db.Child on p.ParentID equals c.ParentID into t
				//select new { p.ParentID, count = t.Count() }
				select new { p.ParentID, count = t.Where(c => c.ChildID != p.ParentID * 10 + 1).Sum(c => c.ChildID) }
				);
		}

		[Test]
		public void FromLeftJoinTest([IncludeDataSources(true, TestProvName.AllSqlServer2012Plus)] string context)
		{
			using var db = GetDataContext(context);
			var q =
					from p in db.Parent
					join c in db.Child on p.ParentID equals c.ParentID
					from g in db.GrandChild
						.Where(t =>
							db.Person
								.Select(r => r.ID)
								.Contains(c.ChildID))
						.DefaultIfEmpty()
					select new { p.ParentID }
				;

			var _ = q.ToList();
		}

		[Test]
		public void SqlJoinSimple([AllJoinsSource] string context, [Values] SqlJoinType joinType)
		{
			using var db = GetDataContext(context);
			var expected = from p in Parent
						.SqlJoinInternal(Child, joinType, (p, c) => p.ParentID == c.ParentID, (p, c) => new {p, c})
						   select new { ParentID = p.p == null ? (int?) null : p.p.ParentID, ChildID = p.c == null ? (int?) null : p.c.ChildID};

			var actual = from p in db.Parent
						 from c in db.Child.Join(joinType, r => p.ParentID == r.ParentID)
						 select new {ParentID = (int?) p.ParentID, ChildID = (int?) c.ChildID};

			AreEqual(expected.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID));
		}

		[Test]
		public void SqlLeftJoinSimple1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from p in Parent.SqlJoinInternal(Child, SqlJoinType.Left, (p, c) => p.ParentID == c.ParentID, (p, c) => new {p, c})
					select new { p.p?.ParentID, p.c?.ChildID };

			var actual =
					from p in db.Parent
					from c in db.Child.Join(SqlJoinType.Left, r => p.ParentID == r.ParentID)
					select new {ParentID = (int?)p.ParentID, ChildID = (int?)c.ChildID};

			AreEqual(expected.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID));
		}

		[Test]
		public void SqlLeftJoinSimple2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from p in Parent.SqlJoinInternal(Child, SqlJoinType.Left, (p, c) => p.ParentID == c.ParentID, (p, c) => new {p, c})
					select new { p.p?.ParentID, p.c?.ChildID };

			var actual =
					from p in db.Parent
					from c in db.Child.LeftJoin(r => p.ParentID == r.ParentID)
					select new {ParentID = (int?)p.ParentID, ChildID = (int?)c.ChildID};

			AreEqual(expected.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID));
		}

		[Test]
		public void SqlJoinSubQuery([AllJoinsSource] string context, [Values] SqlJoinType joinType)
		{
			using var db = GetDataContext(context);
			var expected = from p in Parent.Where(p => p.ParentID > 0).Take(10)
						.SqlJoinInternal(Child, joinType, (p, c) => p.ParentID == c.ParentID, (p, c) => new { p, c })
						   select new { ParentID = p.p == null ? (int?)null : p.p.ParentID, ChildID = p.c == null ? (int?)null : p.c.ChildID };

			var actual = from p in db.Parent.Where(p => p.ParentID > 0).Take(10)
						 from c in db.Child.Join(joinType, r => p.ParentID == r.ParentID)
						 select new { ParentID = (int?)p.ParentID, ChildID = (int?)c.ChildID };

			AreEqual(expected.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID));
		}

		[Test]
		public void SqlNullWhereJoin([AllJoinsSource(TestProvName.AllClickHouse)] string context, [Values] SqlJoinType joinType)
		{
			using var db = GetDataContext(context);
			var expected = Parent.SqlJoinInternal(Parent, joinType, (p1, p) => p1.ParentID == p.ParentID && p1.Value1 == p.Value1, (p1, p2) => p2);

			var actual =
					from p1 in db.Parent
					from p2 in db.Parent.Join(joinType, p => p1.ParentID == p.ParentID && p1.Value1 == p.Value1)
					select p2;

			AreEqual(expected.ToList().OrderBy(r => r!.ParentID).ThenBy(r => r!.Value1),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.Value1));
		}

		[Test]
		public void SqlNullWhereSubqueryJoin([AllJoinsSource(TestProvName.AllClickHouse)] string context, [Values] SqlJoinType joinType)
		{
			using var db = GetDataContext(context);
			var expected = Parent.Take(10).SqlJoinInternal(Parent.Take(10), joinType, (p1, p) => p1.ParentID == p.ParentID && p1.Value1 == p.Value1, (p1, p2) => p2);

			var actual =
					from p1 in db.Parent.Take(10)
					from p2 in db.Parent.Take(10).Join(joinType, p => p1.ParentID == p.ParentID && p1.Value1 == p.Value1)
					select p2;

			AreEqual(expected.ToList().OrderBy(r => r!.ParentID).ThenBy(r => r!.Value1),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.Value1));
		}

		[Test]
		public void SqlLinqJoinSimple([AllJoinsSource] string context, [Values] SqlJoinType joinType)
		{
			using var db = GetDataContext(context);
			var expected = from p in Parent
						.SqlJoinInternal(Child, joinType, (p, c) => p.ParentID == c.ParentID, (p, c) => new {p, c})
						   select new { ParentID = p.p == null ? (int?) null : p.p.ParentID, ChildID = p.c == null ? (int?) null : p.c.ChildID};

			var actual = db.Parent.Join(db.Child, joinType, (p, c) => p.ParentID == c.ParentID,
					(p, c) => new {ParentID = (int?)p.ParentID, ChildID = (int?)c.ChildID});

			AreEqual(expected.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID));
		}

		[Test]
		public void SqlLinqLeftJoinSimple1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from p in Parent.SqlJoinInternal(Child, SqlJoinType.Left, (p, c) => p.ParentID == c.ParentID, (p, c) => new {p, c})
					select new { p.p?.ParentID, p.c?.ChildID };

			var actual = db.Parent.Join(db.Child, SqlJoinType.Left, (p, c) => p.ParentID == c.ParentID,
					(p, c) => new {ParentID = (int?)p.ParentID, ChildID = (int?)c.ChildID});

			AreEqual(expected.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID));
		}

		[Test]
		public void SqlLinqLeftJoinSimple2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected =
					from p in Parent.SqlJoinInternal(Child, SqlJoinType.Left, (p, c) => p.ParentID == c.ParentID, (p, c) => new {p, c})
					select new { p.p?.ParentID, p.c?.ChildID };

			var actual = db.Parent.LeftJoin(db.Child, (p, c) => p.ParentID == c.ParentID,
					(p, c) => new {ParentID = (int?)p.ParentID, ChildID = (int?)c.ChildID});

			AreEqual(expected.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID));
		}

		[Test]
		public void SqlLinqJoinSubQuery([AllJoinsSource] string context, [Values] SqlJoinType joinType)
		{
			using var db = GetDataContext(context);
			var expected = from p in Parent.Where(p => p.ParentID > 0).Take(10)
						.SqlJoinInternal(Child, joinType, (p, c) => p.ParentID == c.ParentID, (p, c) => new { p, c })
						   select new { ParentID = p.p == null ? (int?)null : p.p.ParentID, ChildID = p.c == null ? (int?)null : p.c.ChildID };

			var actual = db.Parent.Where(p => p.ParentID > 0).Take(10)
					.Join(db.Child, joinType, (p, c) => p.ParentID == c.ParentID,
						(p, c) => new { ParentID = (int?)p.ParentID, ChildID = (int?)c.ChildID });

			AreEqual(expected.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID));
		}

		[Test]
		public void SqlLinqNullWhereJoin([AllJoinsSource(TestProvName.AllClickHouse)] string context, [Values] SqlJoinType joinType)
		{
			using var db = GetDataContext(context);
			var expected = Parent.SqlJoinInternal(Parent, joinType, (p1, p) => p1.ParentID == p.ParentID && p1.Value1 == p.Value1, (p1, p2) => p2);

			var actual = db.Parent.Join(db.Parent, joinType, (p1, p2) => p1.ParentID == p2.ParentID && p1.Value1 == p2.Value1,
					(p1, p2) => p2)
					.ToList();

			AreEqual(expected.ToList().OrderBy(r => r!.ParentID).ThenBy(r => r!.Value1),
				actual.OrderBy(r => r.ParentID).ThenBy(r => r.Value1));
		}

		[Test]
		public void SqlLinqNullWhereSubqueryJoin([AllJoinsSource(TestProvName.AllClickHouse)] string context, [Values] SqlJoinType joinType)
		{
			using var db = GetDataContext(context);
			var expected = Parent.Take(10).SqlJoinInternal(Parent.Take(10), joinType,
					(p1, p) => p1.ParentID == p.ParentID && p1.Value1 == p.Value1, (p1, p2) => p2);

			var actual = db.Parent.Take(10).Join(db.Parent.Take(10), joinType,
					(p1, p2) => p1.ParentID == p2.ParentID && p1.Value1 == p2.Value1, (p1, p2) => p2);

			AreEqual(expected.ToList().OrderBy(r => r!.ParentID).ThenBy(r => r!.Value1),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.Value1));
		}

		// https://imgflip.com/i/2a6oc8
		[ActiveIssue(5895,
			Configuration = TestProvName.AllSybase,
			ErrorMessage  = "Assert.That(resultList, Has.Count.EqualTo(expectedList.Count))",
			Details       = "Sybase applies a derived table's TOP to the outer result, so this returns 10 rows where 70 are due. Not the cross join: without Take the same query answers 7 x 17 = 119 correctly.")]
		[Test]
		public void SqlLinqCrossJoinSubQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var expected = from p in Parent.Where(p => p.ParentID > 0).Take(10)
						.SqlJoinInternal(Child.Take(10), SqlJoinType.Inner, (p, c) => true, (p, c) => new { p, c })
						   select new { ParentID = p.p == null ? (int?)null : p.p.ParentID, ChildID = p.c == null ? (int?)null : p.c.ChildID };

			var actual = db.Parent.Where(p => p.ParentID > 0).Take(10)
					.CrossJoin(db.Child.Take(10), (p, c) => new { ParentID = (int?)p.ParentID, ChildID = (int?)c.ChildID });

			AreEqual(expected.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID),
				actual.ToList().OrderBy(r => r.ParentID).ThenBy(r => r.ChildID));
		}

		[Test]
		public void SqlFullJoinWithCount1([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var areEqual =
					(from left in db.Parent
					 from right in db.Parent.FullJoin(p => p.ParentID == left.ParentID)
					 select Sql.Ext.Count(left.ParentID, Sql.AggregateModifier.None).ToValue() == Sql.Ext.Count(right.ParentID, Sql.AggregateModifier.None).ToValue()
					&& Sql.Ext.Count(left.ParentID, Sql.AggregateModifier.None).ToValue() == Sql.Ext.Count().ToValue())
					.Single();

			Assert.That(areEqual, Is.True);
		}

		[Test]
		public void SqlFullJoinWithCount2([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var id = Parent.First().ParentID;

			var areEqual =
					(from left in db.Parent.Where(p => p.ParentID != id)
					 from right in db.Parent.FullJoin(p => p.ParentID == left.ParentID)
					 select Sql.Ext.Count(left.ParentID, Sql.AggregateModifier.None).ToValue() == Sql.Ext.Count(right.ParentID, Sql.AggregateModifier.None).ToValue()
					 && Sql.Ext.Count(left.ParentID, Sql.AggregateModifier.None).ToValue() == Sql.Ext.Count().ToValue())
					.Single();

			Assert.That(areEqual, Is.False);
		}

		[Test]
		public void SqlFullJoinWithCount3([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var id = Parent.First().ParentID;

			var areEqual =
					(from left in db.Parent
					 from right in db.Parent.Where(p => p.ParentID != id).FullJoin(p => p.ParentID == left.ParentID)
					 select Sql.Ext.Count(left.ParentID, Sql.AggregateModifier.None).ToValue() == Sql.Ext.Count(right.ParentID, Sql.AggregateModifier.None).ToValue()
					 && Sql.Ext.Count(left.ParentID, Sql.AggregateModifier.None).ToValue() == Sql.Ext.Count().ToValue())
					.Single();

			Assert.That(areEqual, Is.False);
		}

		[Test]
		public void SqlFullJoinWithCount4([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var id1 = Parent.First().ParentID;
			var id2 = Parent.Skip(1).First().ParentID;

			var areEqual =
					(from left in db.Parent.Where(p => p.ParentID != id1)
					 from right in db.Parent.Where(p => p.ParentID != id2).FullJoin(p => p.ParentID == left.ParentID)
					 select Sql.Ext.Count(left.ParentID, Sql.AggregateModifier.None).ToValue() == Sql.Ext.Count(right.ParentID, Sql.AggregateModifier.None).ToValue()
					 && Sql.Ext.Count(left.ParentID, Sql.AggregateModifier.None).ToValue() == Sql.Ext.Count().ToValue())
					.Single();

			Assert.That(areEqual, Is.False);
		}

		[Test]
		public void SqlFullJoinWithCount5([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var id = Parent.First().ParentID;

			var areEqual =
					(from left in db.Parent.Where(p => p.ParentID != id)
					 from right in db.Parent.Where(p => p.ParentID != id).FullJoin(p => p.ParentID == left.ParentID)
					 select Sql.Ext.Count(left.ParentID, Sql.AggregateModifier.None).ToValue() == Sql.Ext.Count(right.ParentID, Sql.AggregateModifier.None).ToValue()
					 && Sql.Ext.Count(left.ParentID, Sql.AggregateModifier.None).ToValue() == Sql.Ext.Count().ToValue())
					.Single();

			Assert.That(areEqual, Is.True);
		}

		[Test]
		public void SqlFullJoinWithBothFilters([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var id1 = Parent.First().ParentID;
			var id2 = Parent.Skip(1).First().ParentID;

			var actual =
					from left in db.Parent.Where(p => p.ParentID != id1)
					from right in db.Parent.Where(p => p.ParentID != id2).FullJoin(p => p.ParentID == left.ParentID)
					select new
					{
						Left = left != null ? (int?)left.ParentID : null,
						Right = right != null ? (int?)right.ParentID : null,
					};

			var expected =
					Parent.Where(p => p.ParentID != id1)
						.SqlJoinInternal(
							Parent.Where(p => p.ParentID != id2), SqlJoinType.Full, o => o.ParentID, i => i.ParentID, (left, right) => new
							{
								Left = left?.ParentID,
								Right = right?.ParentID
							});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlFullJoinWithBothFiltersAlternative([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			var id1 = Parent.First().ParentID;
			var id2 = Parent.Skip(1).First().ParentID;

			var actual =
					from lr in db.Parent.Where(p => p.ParentID != id1)
						.FullJoin(db.Parent.Where(p => p.ParentID != id2), (left, right) => right.ParentID == left.ParentID, (left, right) => new { left, right})
					select new
					{
						Left = lr.left != null ? (int?)lr.left.ParentID : null,
						Right = lr.right != null ? (int?)lr.right.ParentID : null,
					};

			var expected =
					Parent.Where(p => p.ParentID != id1)
						.SqlJoinInternal(
							Parent.Where(p => p.ParentID != id2), SqlJoinType.Full, o => o.ParentID, i => i.ParentID, (left, right) => new
							{
								Left = left?.ParentID,
								Right = right?.ParentID
							});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlFullJoinWithInnerJoinOnLeftWithConditions([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllPostgreSQL,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var id1 = Parent.First().ParentID;
			var id2 = Parent.Skip(1).First().ParentID;

			var actual =
					from left in db.Parent.Where(p => p.ParentID != id1)
					from right in (
						from right in db.Parent.Where(p => p.ParentID != id2)
						join right2 in db.Parent.Where(p => p.ParentID != id1)
							on right.Value1 equals right2.Value1 + 2
						select new { right, right2})
						.FullJoin(p => p.right.Value1 + 2 == left.Value1)
					select new
					{
						Left  = left != null ? (int?)left.ParentID : null,
						Right = right.right != null ? (int?)right.right.ParentID : null,
					};

			var expected =
					Parent.Where(p => p.ParentID != id1)
						.SqlJoinInternal(
							Parent.Where(p => p.ParentID != id2)
								.SqlJoinInternal(
								Parent.Where(p => p.ParentID != id1), SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (right, right2) => new
								{
									Right  = right?.ParentID,
									Right2 = right2?.ParentID,
									Value1 = right?.Value1
								}), SqlJoinType.Full, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.ParentID,
									Right = right?.Right
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlFullJoinWithInnerJoinOnLeftWithoutConditions([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllPostgreSQL,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var id1 = Parent.First().ParentID;

			var actual =
					from left in db.Parent.Where(p => p.ParentID != id1)
					from right in (
						from right in db.Parent
						join right2 in db.Parent
							on right.Value1 equals right2.Value1 + 2
						select new { right, right2 })
						.FullJoin(p => p.right.Value1 + 2 == left.Value1)
					select new
					{
						Left = left != null ? (int?)left.ParentID : null,
						Right = right.right != null ? (int?)right.right.ParentID : null,
					};

			var expected =
					Parent.Where(p => p.ParentID != id1)
						.SqlJoinInternal(
							Parent
								.SqlJoinInternal(
								Parent, SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (right, right2) => new
								{
									Right = right?.ParentID,
									Right2 = right2?.ParentID,
									Value1 = right?.Value1
								}), SqlJoinType.Full, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.ParentID,
									Right = right?.Right
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlFullJoinWithInnerJoinOnLeftWithoutAllConditions([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllPostgreSQL,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var actual =
					from left in db.Parent
					from right in (
						from right in db.Parent
						join right2 in db.Parent
							on right.Value1 equals right2.Value1 + 2
						select new { right, right2 })
						.FullJoin(p => p.right.Value1 + 2 == left.Value1)
					select new
					{
						Left = left != null ? (int?)left.ParentID : null,
						Right = right.right != null ? (int?)right.right.ParentID : null,
					};

			var expected =
					Parent
						.SqlJoinInternal(
							Parent
								.SqlJoinInternal(
								Parent, SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (right, right2) => new
								{
									Right = right?.ParentID,
									Right2 = right2?.ParentID,
									Value1 = right?.Value1
								}), SqlJoinType.Full, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.ParentID,
									Right = right?.Right
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlFullJoinWithInnerJoinOnRightWithConditions([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllPostgreSQL,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var id1 = Parent.First().ParentID;
			var id2 = Parent.Skip(1).First().ParentID;

			var actual =
					from left in (
						from left in db.Parent.Where(p => p.ParentID != id2)
						join left2 in db.Parent.Where(p => p.ParentID != id1)
							on left.Value1 equals left2.Value1 + 2
						select new { left, left2 })
					from right in db.Parent.Where(p => p.ParentID != id1)
						.FullJoin(p => p.Value1 + 2 == left.left.Value1)
					select new
					{
						Left  = left.left != null ? (int?)left.left.ParentID : null,
						Right = right != null ? (int?)right.ParentID : null,
					};

			var expected =
					Parent.Where(p => p.ParentID != id2)
						.SqlJoinInternal(
							Parent.Where(p => p.ParentID != id1), SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (left, left2) => new
							{
								Value1 = left?.Value1,
								Left = left?.ParentID,
								left2 = left2?.ParentID
							})
							.SqlJoinInternal(
								Parent.Where(p => p.ParentID != id1), SqlJoinType.Full, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.Left,
									Right = right?.ParentID
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlFullJoinWithInnerJoinOnRightWithoutConditions([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllPostgreSQL,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var id1 = Parent.First().ParentID;

			var actual =
					from left in (
						from left in db.Parent
						join left2 in db.Parent
							on left.Value1 equals left2.Value1 + 2
						select new { left, left2 })
					from right in db.Parent.Where(p => p.ParentID != id1)
						.FullJoin(p => p.Value1 + 2 == left.left.Value1)
					select new
					{
						Left  = left.left != null ? (int?)left.left.ParentID : null,
						Right = right != null ? (int?)right.ParentID : null,
					};

			var expected =
					Parent
						.SqlJoinInternal(
							Parent, SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (left, left2) => new
							{
								Value1 = left?.Value1,
								Left = left?.ParentID,
								left2 = left2?.ParentID
							})
							.SqlJoinInternal(
								Parent.Where(p => p.ParentID != id1), SqlJoinType.Full, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.Left,
									Right = right?.ParentID
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlFullJoinWithInnerJoinOnRightWithoutAllConditions([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllPostgreSQL,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var actual =
					from left in (
						from left in db.Parent
						join left2 in db.Parent
							on left.Value1 equals left2.Value1 + 2
						select new { left, left2 })
					from right in db.Parent
						.FullJoin(p => p.Value1 + 2 == left.left.Value1)
					select new
					{
						Left = left.left != null ? (int?)left.left.ParentID : null,
						Right = right != null ? (int?)right.ParentID : null,
					};

			var expected =
					Parent
						.SqlJoinInternal(
							Parent, SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (left, left2) => new
							{
								Value1 = left?.Value1,
								Left = left?.ParentID,
								left2 = left2?.ParentID
							})
							.SqlJoinInternal(
								Parent, SqlJoinType.Full, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.Left,
									Right = right?.ParentID
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlRightJoinWithInnerJoinOnLeftWithConditions([DataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var id1 = Parent.First().ParentID;
			var id2 = Parent.Skip(1).First().ParentID;

			var actual =
					from left in db.Parent.Where(p => p.ParentID != id1)
					from right in (
						from right in db.Parent.Where(p => p.ParentID != id2)
						join right2 in db.Parent.Where(p => p.ParentID != id1)
							on right.Value1 equals right2.Value1 + 2
						select new { right, right2 })
						.RightJoin(p => p.right.Value1 + 2 == left.Value1)
					select new
					{
						Left = left != null ? (int?)left.ParentID : null,
						Right = right.right != null ? (int?)right.right.ParentID : null,
					};

			var expected =
					Parent.Where(p => p.ParentID != id1)
						.SqlJoinInternal(
							Parent.Where(p => p.ParentID != id2)
								.SqlJoinInternal(
								Parent.Where(p => p.ParentID != id1), SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (right, right2) => new
								{
									Right = right?.ParentID,
									Right2 = right2?.ParentID,
									Value1 = right?.Value1
								}), SqlJoinType.Right, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.ParentID,
									Right = right?.Right
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlRightJoinWithInnerJoinOnLeftWithoutConditions([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var id1 = Parent.First().ParentID;

			var actual =
					from left in db.Parent.Where(p => p.ParentID != id1)
					from right in (
						from right in db.Parent
						join right2 in db.Parent
							on right.Value1 equals right2.Value1 + 2
						select new { right, right2 })
						.RightJoin(p => p.right.Value1 + 2 == left.Value1)
					select new
					{
						Left = left != null ? (int?)left.ParentID : null,
						Right = right.right != null ? (int?)right.right.ParentID : null,
					};

			var expected =
					Parent.Where(p => p.ParentID != id1)
						.SqlJoinInternal(
							Parent
								.SqlJoinInternal(
								Parent, SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (right, right2) => new
								{
									Right = right?.ParentID,
									Right2 = right2?.ParentID,
									Value1 = right?.Value1
								}), SqlJoinType.Right, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.ParentID,
									Right = right?.Right
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlRightJoinWithInnerJoinOnLeftWithoutAllConditions([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var actual =
					from left in db.Parent
					from right in (
						from right in db.Parent
						join right2 in db.Parent
							on right.Value1 equals right2.Value1 + 2
						select new { right, right2 })
						.RightJoin(p => p.right.Value1 + 2 == left.Value1)
					select new
					{
						Left = left != null ? (int?)left.ParentID : null,
						Right = right.right != null ? (int?)right.right.ParentID : null,
					};

			var expected =
					Parent
						.SqlJoinInternal(
							Parent
								.SqlJoinInternal(
								Parent, SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (right, right2) => new
								{
									Right = right?.ParentID,
									Right2 = right2?.ParentID,
									Value1 = right?.Value1
								}), SqlJoinType.Right, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.ParentID,
									Right = right?.Right
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlRightJoinWithInnerJoinOnRightWithConditions([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var id1 = Parent.First().ParentID;
			var id2 = Parent.Skip(1).First().ParentID;

			var actual =
					from left in (
						from left in db.Parent.Where(p => p.ParentID != id2)
						join left2 in db.Parent.Where(p => p.ParentID != id1)
							on left.Value1 equals left2.Value1 + 2
						select new { left, left2 })
					from right in db.Parent.Where(p => p.ParentID != id1)
						.RightJoin(p => p.Value1 + 2 == left.left.Value1)
					select new
					{
						Left = left.left != null ? (int?)left.left.ParentID : null,
						Right = right != null ? (int?)right.ParentID : null,
					};

			var expected =
					Parent.Where(p => p.ParentID != id2)
						.SqlJoinInternal(
							Parent.Where(p => p.ParentID != id1), SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (left, left2) => new
							{
								Value1 = left?.Value1,
								Left = left?.ParentID,
								left2 = left2?.ParentID
							})
							.SqlJoinInternal(
								Parent.Where(p => p.ParentID != id1), SqlJoinType.Right, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.Left,
									Right = right?.ParentID
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlRightJoinWithInnerJoinOnRightWithoutConditions([DataSources(TestProvName.AllSQLite, TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var id1 = Parent.First().ParentID;

			var actual =
					from left in (
						from left in db.Parent
						join left2 in db.Parent
							on left.Value1 equals left2.Value1 + 2
						select new { left, left2 })
					from right in db.Parent.Where(p => p.ParentID != id1)
						.RightJoin(p => p.Value1 + 2 == left.left.Value1)
					select new
					{
						Left = left.left != null ? (int?)left.left.ParentID : null,
						Right = right != null ? (int?)right.ParentID : null,
					};

			var expected =
					Parent
						.SqlJoinInternal(
							Parent, SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (left, left2) => new
							{
								Value1 = left?.Value1,
								Left = left?.ParentID,
								left2 = left2?.ParentID
							})
							.SqlJoinInternal(
								Parent.Where(p => p.ParentID != id1), SqlJoinType.Right, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.Left,
									Right = right?.ParentID
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		[Test]
		public void SqlRightJoinWithInnerJoinOnRightWithoutAllConditions([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			var actual =
					from left in (
						from left in db.Parent
						join left2 in db.Parent
							on left.Value1 equals left2.Value1 + 2
						select new { left, left2 })
					from right in db.Parent
						.RightJoin(p => p.Value1 + 2 == left.left.Value1)
					select new
					{
						Left = left.left != null ? (int?)left.left.ParentID : null,
						Right = right != null ? (int?)right.ParentID : null,
					};

			var expected =
					Parent
						.SqlJoinInternal(
							Parent, SqlJoinType.Inner, o => o.Value1, i => i.Value1 + 2, (left, left2) => new
							{
								Value1 = left?.Value1,
								Left = left?.ParentID,
								left2 = left2?.ParentID
							})
							.SqlJoinInternal(
								Parent, SqlJoinType.Right, o => o.Value1, i => i.Value1 + 2, (left, right) => new
								{
									Left = left?.Left,
									Right = right?.ParentID
								});

			AreEqual(expected.OrderBy(p => p.Left), actual.OrderBy(p => p.Left));
		}

		/// <summary>
		/// Tests that AllJoinsBuilder do not handle standard Joins
		/// </summary>
		/// <param name="context"></param>
		[Test]
		public void JoinBuildersConflicts([IncludeDataSources(TestProvName.AllSQLiteClassic, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var query1 = db.Parent.Join(db.Child, SqlJoinType.Inner,
						(p, c) => p.ParentID == c.ChildID,
						(p, c) => new { p, c });

			var result1 = query1.ToArray();

			var query2 = from p in db.Parent
						 join c in db.Child on p.ParentID equals c.ChildID
						 select new
						 {
							 p,
							 c
						 };

			var result2 = query2.ToArray();
		}

		[Table]
		public class Fact
		{
			[PrimaryKey] public int Id { get; set; }

			[Association(ThisKey = "Id", OtherKey = "FactId", CanBeNull = true)]
			public IEnumerable<Tag> TagFactIdIds { get; set; } = null!;

			public static readonly Fact[] Data = new[]
			{
				new Fact() { Id = 3 },
				new Fact() { Id = 4 },
				new Fact() { Id = 5 }
			};
		}

		[Table]
		public partial class Tag
		{
			[PrimaryKey]      public int    Id     { get; set; }
			[Column]          public int    FactId { get; set; }
			[Column, NotNull] public string Name   { get; set; } = null!;

			public static readonly Tag[] Data = new[]
			{
				new Tag() { Id = 1, FactId = 3, Name = "Tag3" },
				new Tag() { Id = 2, FactId = 3, Name = "Tag3" },
				new Tag() { Id = 3, FactId = 4, Name = "Tag4" }
			};

			public static readonly Tag[] FullJoinData = new[]
			{
				new Tag() { Id = 1, FactId = 3, Name = "Tag3" },
				new Tag() { Id = 2, FactId = 3, Name = "Tag3" },
				new Tag() { Id = 3, FactId = 4, Name = "Tag4" },
				new Tag() { Id = 4, FactId = 6, Name = "Tag6" }
			};
		}

		// https://github.com/linq2db/linq2db/issues/1773
		[Test]
		public void LeftJoinWithRecordSelection1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.Data);
			var t =
					from fact in factTable
					join tag in tagTable on fact.Id equals tag.FactId into tagGroup
					from leftTag in tagGroup.DefaultIfEmpty()
					where fact.Id > 3
					select new { fact, leftTag };

			var results = t.OrderBy(_ => _.fact.Id).ToArray();

			Assert.That(results, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].fact.Id, Is.EqualTo(4));
				Assert.That(results[0].leftTag.Name, Is.EqualTo("Tag4"));
				Assert.That(results[1].fact.Id, Is.EqualTo(5));
				Assert.That(results[1].leftTag, Is.Null);
			}
		}

		[Test]
		public void LeftJoinWithRecordSelection2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.Data);
			var t =
					from fact in factTable
					from leftTag in tagTable.LeftJoin(tag => tag.FactId == fact.Id)
					where fact.Id > 3
					select new { fact, leftTag };

			var results = t.OrderBy(_ => _.fact.Id).ToArray();

			Assert.That(results, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].fact.Id, Is.EqualTo(4));
				Assert.That(results[0].leftTag.Name, Is.EqualTo("Tag4"));
				Assert.That(results[1].fact.Id, Is.EqualTo(5));
				Assert.That(results[1].leftTag, Is.Null);
			}
		}

		[Test]
		public void LeftJoinWithRecordSelection3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.Data);
			var t =
					from fact in factTable
					from leftTag in tagTable.Where(tag => tag.FactId == fact.Id).DefaultIfEmpty()
					where fact.Id > 3
					select new { fact, leftTag };

			var results = t.OrderBy(_ => _.fact.Id).ToArray();

			Assert.That(results, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].fact.Id, Is.EqualTo(4));
				Assert.That(results[0].leftTag.Name, Is.EqualTo("Tag4"));
				Assert.That(results[1].fact.Id, Is.EqualTo(5));
				Assert.That(results[1].leftTag, Is.Null);
			}
		}

		[Test]
		public void LeftJoinWithRecordSelection4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.Data);
			var t =
					from fact in factTable
					from leftTag in tagTable.LeftJoin(tag => tag.FactId == fact.Id)
					where fact.Id > 3
					select new { fact, leftTag = leftTag != null ? leftTag : null };

			var results = t.OrderBy(_ => _.fact.Id).ToArray();

			Assert.That(results, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].fact.Id, Is.EqualTo(4));
				Assert.That(results[0].leftTag.Name, Is.EqualTo("Tag4"));
				Assert.That(results[1].fact.Id, Is.EqualTo(5));
				Assert.That(results[1].leftTag, Is.Null);
			}
		}

		[Test]
		public void LeftJoinWithRecordSelection5([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.Data);
			var q =
					from ft in factTable.LeftJoin(tagTable, (f, t) => t.FactId == f.Id, (f, t) => new { fact = f, leftTag = t })
					where ft.fact.Id > 3
					select ft;

			var results = q.OrderBy(_ => _.fact.Id).ToArray();

			Assert.That(results, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].fact.Id, Is.EqualTo(4));
				Assert.That(results[0].leftTag.Name, Is.EqualTo("Tag4"));
				Assert.That(results[1].fact.Id, Is.EqualTo(5));
				Assert.That(results[1].leftTag, Is.Null);
			}
		}

		[Test]
		public void LeftJoinWithRecordSelection6([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.Data);
			var q =
					from ft in factTable.Join(tagTable, SqlJoinType.Left, (f, t) => t.FactId == f.Id, (f, t) => new { fact = f, leftTag = t })
					where ft.fact.Id > 3
					select ft;

			var results = q.OrderBy(_ => _.fact.Id).ToArray();

			Assert.That(results, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].fact.Id, Is.EqualTo(4));
				Assert.That(results[0].leftTag.Name, Is.EqualTo("Tag4"));
				Assert.That(results[1].fact.Id, Is.EqualTo(5));
				Assert.That(results[1].leftTag, Is.Null);
			}
		}

		[Test]
		public void LeftJoinWithRecordSelection7([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.Data);
			var t =
					from fact in factTable
					from leftTag in tagTable.Join(SqlJoinType.Left, tag => tag.FactId == fact.Id)
					where fact.Id > 3
					select new { fact, leftTag };

			var results = t.OrderBy(_ => _.fact.Id).ToArray();

			Assert.That(results, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].fact.Id, Is.EqualTo(4));
				Assert.That(results[0].leftTag.Name, Is.EqualTo("Tag4"));
				Assert.That(results[1].fact.Id, Is.EqualTo(5));
				Assert.That(results[1].leftTag, Is.Null);
			}
		}

		[Test]
		public void RightJoinWithRecordSelection1([DataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.Data);
			var t =
					from leftTag in tagTable
					from fact in factTable.RightJoin(fact => leftTag.FactId == fact.Id)
					where fact.Id > 3
					orderby fact.Id
					select new { fact, leftTag };

			var results = t.ToArray();

			Assert.That(results, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].fact.Id, Is.EqualTo(4));
				Assert.That(results[0].leftTag.Name, Is.EqualTo("Tag4"));
				Assert.That(results[1].fact.Id, Is.EqualTo(5));
				Assert.That(results[1].leftTag, Is.Null);
			}
		}

		[Test]
		public void RightJoinWithRecordSelection2([DataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.Data);
			var t =
					from leftTag in tagTable
					from fact in factTable.Join(SqlJoinType.Right, fact => leftTag.FactId == fact.Id)
					where fact.Id > 3
					orderby fact.Id
					select new { fact, leftTag };

			var results = t.ToArray();

			Assert.That(results, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].fact.Id, Is.EqualTo(4));
				Assert.That(results[0].leftTag.Name, Is.EqualTo("Tag4"));
				Assert.That(results[1].fact.Id, Is.EqualTo(5));
				Assert.That(results[1].leftTag, Is.Null);
			}
		}

		[Test]
		public void RightJoinWithRecordSelection3([DataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.Data);
			var q =
					from ft in tagTable.RightJoin(factTable, (t, f) => t.FactId == f.Id, (t, f) => new { fact = f, leftTag = t })
					where ft.fact.Id > 3
					orderby ft.fact.Id
					select ft;

			var results = q.ToArray();

			Assert.That(results, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].fact.Id, Is.EqualTo(4));
				Assert.That(results[0].leftTag.Name, Is.EqualTo("Tag4"));
				Assert.That(results[1].fact.Id, Is.EqualTo(5));
				Assert.That(results[1].leftTag, Is.Null);
			}
		}

		[Test]
		public void RightJoinWithRecordSelection4([DataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.Data);
			var q =
					from ft in tagTable.Join(factTable, SqlJoinType.Right, (t, f) => t.FactId == f.Id, (t, f) => new { fact = f, leftTag = t })
					where ft.fact.Id > 3
					orderby ft.fact.Id
					select ft;

			var results = q.ToArray();

			Assert.That(results, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results[0].fact.Id, Is.EqualTo(4));
				Assert.That(results[0].leftTag.Name, Is.EqualTo("Tag4"));
				Assert.That(results[1].fact.Id, Is.EqualTo(5));
				Assert.That(results[1].leftTag, Is.Null);
			}
		}

		[Test]
		public void FullJoinWithRecordSelection1([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.FullJoinData);
			var t =
					from leftTag in tagTable
					from fact in factTable.FullJoin(fact => leftTag.FactId == fact.Id)
					where fact.Id > 3 || leftTag.FactId > 3
					select new { fact, leftTag };

			var results = t.ToArray();

			Assert.That(results, Has.Length.EqualTo(3));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results.Count(r => r.fact != null && r.fact.Id == 5 && r.leftTag == null), Is.EqualTo(1));
				Assert.That(results.Count(r => r.fact == null && r.leftTag != null && r.leftTag.Name == "Tag6"), Is.EqualTo(1));
				Assert.That(results.Count(r => r.fact != null && r.fact.Id == 4 && r.leftTag != null && r.leftTag.Name == "Tag4"), Is.EqualTo(1));
			}
		}

		[Test]
		public void FullJoinWithRecordSelection2([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.FullJoinData);
			var t =
					from leftTag in tagTable
					from fact in factTable.Join(SqlJoinType.Full, fact => leftTag.FactId == fact.Id)
					where fact.Id > 3 || leftTag.FactId > 3
					select new { fact, leftTag };

			var results = t.ToArray();

			Assert.That(results, Has.Length.EqualTo(3));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results.Count(r => r.fact != null && r.fact.Id == 5 && r.leftTag == null), Is.EqualTo(1));
				Assert.That(results.Count(r => r.fact == null && r.leftTag != null && r.leftTag.Name == "Tag6"), Is.EqualTo(1));
				Assert.That(results.Count(r => r.fact != null && r.fact.Id == 4 && r.leftTag != null && r.leftTag.Name == "Tag4"), Is.EqualTo(1));
			}
		}

		[Test]
		public void FullJoinWithRecordSelection3([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.FullJoinData);
			var q =
					from ft in tagTable.FullJoin(factTable, (t, f) => t.FactId == f.Id, (t, f) => new { fact = f, leftTag = t })
					where ft.fact.Id > 3 || ft.leftTag.FactId > 3
					select ft;

			var results = q.ToArray();

			Assert.That(results, Has.Length.EqualTo(3));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results.Count(r => r.fact != null && r.fact.Id == 5 && r.leftTag == null), Is.EqualTo(1));
				Assert.That(results.Count(r => r.fact == null && r.leftTag != null && r.leftTag.Name == "Tag6"), Is.EqualTo(1));
				Assert.That(results.Count(r => r.fact != null && r.fact.Id == 4 && r.leftTag != null && r.leftTag.Name == "Tag4"), Is.EqualTo(1));
			}
		}

		[Test]
		public void FullJoinWithRecordSelection4([DataSources(
			TestProvName.AllSQLite,
			TestProvName.AllNativeAccess,
			ProviderName.SqlCe,
			TestProvName.AllMySql,
			TestProvName.AllSybase)] string context)
		{
			using var db = GetDataContext(context);
			using var factTable = db.CreateLocalTable(Fact.Data);
			using var tagTable = db.CreateLocalTable(Tag.FullJoinData);
			var q =
					from ft in tagTable.Join(factTable, SqlJoinType.Full, (t, f) => t.FactId == f.Id, (t, f) => new { fact = f, leftTag = t })
					where ft.fact.Id > 3 || ft.leftTag.FactId > 3
					select ft;

			var results = q.ToArray();

			Assert.That(results, Has.Length.EqualTo(3));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(results.Count(r => r.fact != null && r.fact.Id == 5 && r.leftTag == null), Is.EqualTo(1));
				Assert.That(results.Count(r => r.fact == null && r.leftTag != null && r.leftTag.Name == "Tag6"), Is.EqualTo(1));
				Assert.That(results.Count(r => r.fact != null && r.fact.Id == 4 && r.leftTag != null && r.leftTag.Name == "Tag4"), Is.EqualTo(1));
			}
		}

		[Table]
		public class StLink
		{
			[PrimaryKey] public int     InId          { get; set; }
			[Column]     public double? InMaxQuantity { get; set; }
			[Column]     public double? InMinQuantity { get; set; }

			public static StLink[] Data = new[]
			{
				new StLink { InId = 1, InMinQuantity = 1,    InMaxQuantity = 2    },
				new StLink { InId = 2, InMinQuantity = null, InMaxQuantity = null }
			};
		}

		[Table]
		public class EdtLink
		{
			[PrimaryKey] public int     InId          { get; set; }
			[Column]     public double? InMaxQuantity { get; set; }
			[Column]     public double? InMinQuantity { get; set; }

			public static EdtLink[] Data = new[]
			{
				new EdtLink { InId = 2, InMinQuantity = 3, InMaxQuantity = 4 }
			};
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1815")]
		public void LeftJoinTernaryProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var stLinks = db.CreateLocalTable(StLink.Data);
			using var edtLinks = db.CreateLocalTable(EdtLink.Data);
			var query1 = from l in stLinks
						 from e in edtLinks.LeftJoin(j => l.InId == j.InId)
						 select new
						 {
							 LinkId = l.InId,
							 MinQuantity = e == null ? l.InMinQuantity : e.InMinQuantity,
							 MaxQuantity = e == null ? l.InMaxQuantity : e.InMaxQuantity
						 };

			var query2 = from q in query1
						 select new
						 {
							 q.LinkId,
							 q.MinQuantity,
							 q.MaxQuantity
						 };

			var r = query2.SingleOrDefault(x => x.LinkId == 1)!;
			Assert.That(r, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(r.MinQuantity, Is.EqualTo(1));
				Assert.That(r.MaxQuantity, Is.EqualTo(2));
			}

			var r2 = query2.SingleOrDefault(x => x.LinkId == 2)!;
			Assert.That(r2, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(r2.MinQuantity, Is.EqualTo(3));
				Assert.That(r2.MaxQuantity, Is.EqualTo(4));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1815")]
		public void LeftJoinTernaryAsSqlInInnerProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var stLinks = db.CreateLocalTable(StLink.Data);
			using var edtLinks = db.CreateLocalTable(EdtLink.Data);
			var query1 = from l in stLinks
						 from e in edtLinks.LeftJoin(j => l.InId == j.InId)
						 select new
						 {
							 LinkId = l.InId,
							 MinQuantity = Sql.AsSql(e == null ? l.InMinQuantity : e.InMinQuantity),
							 MaxQuantity = Sql.AsSql(e == null ? l.InMaxQuantity : e.InMaxQuantity)
						 };

			var query2 = from q in query1
						 select new
						 {
							 q.LinkId,
							 q.MinQuantity,
							 q.MaxQuantity
						 };

			var r = query2.SingleOrDefault(x => x.LinkId == 1)!;
			Assert.That(r, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(r.MinQuantity, Is.EqualTo(1));
				Assert.That(r.MaxQuantity, Is.EqualTo(2));
			}

			var r2 = query2.SingleOrDefault(x => x.LinkId == 2)!;
			Assert.That(r2, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(r2.MinQuantity, Is.EqualTo(3));
				Assert.That(r2.MaxQuantity, Is.EqualTo(4));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1815")]
		public void LeftJoinTernaryAsSqlInOuterProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var stLinks = db.CreateLocalTable(StLink.Data);
			using var edtLinks = db.CreateLocalTable(EdtLink.Data);
			var query1 = from l in stLinks
						 from e in edtLinks.LeftJoin(j => l.InId == j.InId)
						 select new
						 {
							 LinkId = l.InId,
							 MinQuantity = e == null ? l.InMinQuantity : e.InMinQuantity,
							 MaxQuantity = e == null ? l.InMaxQuantity : e.InMaxQuantity
						 };

			var query2 = from q in query1
						 select new
						 {
							 q.LinkId,
							 MinQuantity = Sql.AsSql(q.MinQuantity),
							 MaxQuantity = Sql.AsSql(q.MaxQuantity)
						 };

			var r = query2.SingleOrDefault(x => x.LinkId == 1)!;
			Assert.That(r, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(r.MinQuantity, Is.EqualTo(1));
				Assert.That(r.MaxQuantity, Is.EqualTo(2));
			}

			var r2 = query2.SingleOrDefault(x => x.LinkId == 2)!;
			Assert.That(r2, Is.Not.Null);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(r2.MinQuantity, Is.EqualTo(3));
				Assert.That(r2.MaxQuantity, Is.EqualTo(4));
			}
		}

		[Table("stVersions")]
		public class StVersion
		{
			[Column("inId"), PrimaryKey] public int InId { get; set; }
			[Column("inIdMain")]         public int InIdMain { get; set; }

			[Association(ThisKey = "InIdMain", OtherKey = "InId", CanBeNull = false)]
			public StMain Main { get; set; } = null!;

			public static StVersion[] Data = [];
		}

		[Table("rlStatesTypesAndUserGroups")]
		public class RlStatesTypesAndUserGroup
		{
			[Column("inIdState"), PrimaryKey(1)] public int InIdState { get; set; }
			[Column("inIdType"),  PrimaryKey(2)] public int InIdType { get; set; }

			public static RlStatesTypesAndUserGroup[] Data = [];
		}

		[Table("stMain")]
		public class StMain
		{
			[Column("inId"), PrimaryKey]  public int InId { get; set; }
			[Column("inIdType")]          public int InIdType { get; set; }

			public static StMain[] Data = [];
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1816")]
		public void NavigationInOuterJoinPredicate([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var stVersion = db.CreateLocalTable(StVersion.Data);
			using var rlStatesTypesAndUserGroup = db.CreateLocalTable(RlStatesTypesAndUserGroup.Data);
			using var stMain = db.CreateLocalTable(StMain.Data);
			var q = from v in stVersion
					from t in rlStatesTypesAndUserGroup.Where(r => r.InIdType == v.Main.InIdType).DefaultIfEmpty()
					select new
					{
						v.InId,
						t.InIdState
					};

			q.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1816")]
		public void NavigationInOuterJoinPredicateWithProjectedNavigation([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var stVersion = db.CreateLocalTable(StVersion.Data);
			using var rlStatesTypesAndUserGroup = db.CreateLocalTable(RlStatesTypesAndUserGroup.Data);
			using var stMain = db.CreateLocalTable(StMain.Data);
			var q = from v in stVersion
					from t in rlStatesTypesAndUserGroup.Where(r => r.InIdType == v.Main.InIdType).DefaultIfEmpty()
					select new
					{
						v.InId,
						t.InIdState,
						v.Main.InIdType
					};

			q.ToList();
		}

		public class Alert
		{
			[PrimaryKey] public int Id { get; set; }
			[Column(CanBeNull = false)]
			public string    AlertKey     { get; set; } = null!;
			[Column(CanBeNull = false)]
			public string    AlertCode    { get; set; } = null!;
			[Column(CanBeNull = false)]
			public DateTime CreationDate { get { return DateTime.Today; } }
		}
		public class AuditAlert : Alert
		{
			public DateTime? TransactionDate { get; set; }
		}
		public class Trade
		{
			[PrimaryKey] public int     DealId       { get; set; }
			[PrimaryKey] public int     ParcelId     { get; set; }
			public string? CounterParty { get; set; }
		}
		public class Nomin
		{
			[PrimaryKey] public int     CargoId              { get; set; }
			[PrimaryKey] public int     DeliveryId           { get; set; }
			public string? DeliveryCounterParty { get; set; }
		}
		public class Flat
		{
			[PrimaryKey] public int Id { get; set; }
			public string?   AlertKey             { get; set; }
			public string?   AlertCode            { get; set; }
			public int?      CargoId              { get; set; }
			public int?      DeliveryId           { get; set; }
			public string?   DeliveryCounterParty { get; set; }
			public int?      DealId               { get; set; }
			public int?      ParcelId             { get; set; }
			public string?   CounterParty         { get; set; }
			public DateTime? TransactionDate      { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1455")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void GroupedAuditOuterJoinsContains([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context, o => o.UseGuardGrouping(false)))
			using (var queryLastUpd = db.CreateLocalTable<Alert>())
			using (db.CreateLocalTable<AuditAlert>())
			using (db.CreateLocalTable<Trade>())
			using (db.CreateLocalTable<Nomin>())
			using (db.CreateLocalTable<Flat>())
			{
				var queryAudit = from al in db.GetTable<Alert>()
								 from au in db.GetTable<AuditAlert>()
									.Where(au1 => au1.AlertKey == al.AlertKey && au1.AlertCode == au1.AlertCode).DefaultIfEmpty()
								 group au.TransactionDate by al into al_group
								 select new { alert = al_group.Key, LastUpdate = al_group.Max() ?? al_group.Key.CreationDate };

				var ungrouped =
					from al in queryAudit
					from trade in db.GetTable<Trade>()
						.Where(trade1 => al.alert.AlertKey == trade1.DealId.ToString()).DefaultIfEmpty()
					from nomin in db.GetTable<Nomin>()
						.Where(nomin1 => al.alert.AlertKey == nomin1.CargoId.ToString()).DefaultIfEmpty()
					select new { al, nomin, trade };

				string cpty = "C";

				if (!string.IsNullOrWhiteSpace(cpty))
					ungrouped = ungrouped
					.Where(u =>
						 u.nomin.DeliveryCounterParty!.Contains(cpty)
						 ||
						 u.trade.CounterParty!.Contains(cpty)
						 ||
						 u.al.alert.AlertCode!.Contains(cpty)
						 );

				var query =
					from u in ungrouped
					group new { u.nomin, u.trade, u.al.LastUpdate } by u.al.alert into al_group
					select new { alert = al_group.Key, first = al_group.FirstOrDefault() };
				var extract = query.ToArray();

				extract
					.Select(sql => new Flat()
					{
						AlertCode            = sql.alert.AlertCode,
						AlertKey             = sql.alert.AlertKey,
						TransactionDate      = sql.first?.LastUpdate,
						CargoId              = sql.first?.nomin?.CargoId,
						DeliveryId           = sql.first?.nomin?.DeliveryId,
						DeliveryCounterParty = sql.first?.nomin?.DeliveryCounterParty,
						DealId               = sql.first?.trade?.DealId,
						ParcelId             = sql.first?.trade?.ParcelId,
						CounterParty         = sql.first?.trade?.CounterParty
					}).ToArray();
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1455")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void GroupedAuditOuterJoinsSqlLike([DataSources(TestProvName.AllClickHouse)] string context)
		{
			// UseGuardGrouping: For Sybase, which do not support Window functions
			using (var db = GetDataContext(context, o => o.UseGuardGrouping(false)))
			using (db.CreateLocalTable<Alert>())
			using (db.CreateLocalTable<AuditAlert>())
			using (db.CreateLocalTable<Trade>())
			using (db.CreateLocalTable<Nomin>())
			using (db.CreateLocalTable<Flat>())
			{
				var queryAudit = from al in db.GetTable<Alert>()
								 from au in db.GetTable<AuditAlert>()
									.Where(au1 => au1.AlertKey == al.AlertKey && au1.AlertCode == au1.AlertCode).DefaultIfEmpty()
								 group au.TransactionDate by al into al_group
								 select new { alert = al_group.Key, LastUpdate = al_group.Max() ?? al_group.Key.CreationDate };

				var ungrouped =
					from al in queryAudit
					from trade in db.GetTable<Trade>()
						.Where(trade1 => al.alert.AlertKey == trade1.DealId.ToString()).DefaultIfEmpty()
					from nomin in db.GetTable<Nomin>()
						.Where(nomin1 => al.alert.AlertKey == nomin1.CargoId.ToString()).DefaultIfEmpty()
					select new { al, nomin, trade };

				string cpty = "C";

				if (!string.IsNullOrWhiteSpace(cpty))
					ungrouped = ungrouped
					.Where(u =>
						 Sql.Like(u.nomin.DeliveryCounterParty, $"%{cpty}%")
						 ||
						 Sql.Like(u.trade.CounterParty, $"%{cpty}%")
						 ||
						 Sql.Like(u.al.alert.AlertCode, $"%{cpty}%")
						 );

				var query =
					from u in ungrouped
					group new { u.nomin, u.trade, u.al.LastUpdate } by u.al.alert into al_group
					select new { alert = al_group.Key, first = al_group.FirstOrDefault() };
				var extract = query.ToArray();

				extract
					.Select(sql => new Flat()
					{
						AlertCode            = sql.alert.AlertCode,
						AlertKey             = sql.alert.AlertKey,
						TransactionDate      = sql.first?.LastUpdate,
						CargoId              = sql.first?.nomin?.CargoId,
						DeliveryId           = sql.first?.nomin?.DeliveryId,
						DeliveryCounterParty = sql.first?.nomin?.DeliveryCounterParty,
						DealId               = sql.first?.trade?.DealId,
						ParcelId             = sql.first?.trade?.ParcelId,
						CounterParty         = sql.first?.trade?.CounterParty
					}).ToArray();
			}
		}

		[Table]
		public class UserDTO
		{
			[PrimaryKey, Identity] public int     UserId { get; set; }
			[Column,     Nullable] public string? UserName { get; set; }
		}

		[Table]
		public class UserPositionDTO
		{
			[PrimaryKey, Identity] public int UserPositionId { get; set; }
			[Column,     NotNull ] public int UserId         { get; set; }
			[Column,     NotNull ] public int PositionId     { get; set; }

			[Association(ThisKey = nameof(UserId), OtherKey = nameof(UserDTO.UserId), CanBeNull = false)]
			public UserDTO User { get; set; } = null!;

			[Association(ThisKey = nameof(PositionId), OtherKey = nameof(PositionDTO.PositionId), CanBeNull = false)]
			public PositionDTO Position { get; set; } = null!;
		}

		[Table("UPS")]
		public class UserPositionSectorDTO
		{
			[PrimaryKey, Identity] public int UserPositionSectorId { get; set; }
			[Column,     NotNull ] public int UserPositionId       { get; set; }
			[Column,     NotNull ] public int SectorId             { get; set; }

			[Association(ThisKey = nameof(UserPositionId), OtherKey = nameof(UserPositionDTO.UserPositionId), CanBeNull = false)]
			public UserPositionDTO UserPosition { get; set; } = null!;

			[Association(ThisKey = nameof(SectorId), OtherKey = nameof(SectorDTO.SectorId), CanBeNull = false)]
			public SectorDTO Sector { get; set; } = null!;
		}

		[Table]
		public class PositionDTO
		{
			[PrimaryKey, Identity] public int    PositionId   { get; set; }
			[Column,     NotNull ] public string PositionName { get; set; } = null!;
		}

		[Table]
		public class SectorDTO
		{
			[PrimaryKey, Identity] public int    SectorId { get; set; }
			[Column,     NotNull ] public string SectorName { get; set; } = null!;

			[Association(ThisKey = nameof(SectorId), OtherKey = nameof(UserPositionSectorDTO.SectorId))]
			public List<UserPositionSectorDTO> UserPositionSectors { get; set; } = null!;
		}

		// to sdanyliv: we generate same sql for sqlite and it works there, so fix should affect only access
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2421")]
		public void NestedAssociationSubqueryInProjection([DataSources] string context)
		{
			using var db                  = GetDataContext(context);
			using var users               = db.CreateLocalTable<UserDTO>();
			using var userPositions       = db.CreateLocalTable<UserPositionDTO>();
			using var userPositionSectors = db.CreateLocalTable<UserPositionSectorDTO>();
			using var positions           = db.CreateLocalTable<PositionDTO>();
			using var sectors             = db.CreateLocalTable<SectorDTO>();

			var query = sectors
				.Select(x => new
				{
					SectorId = x.SectorId,
					UserId   = x.UserPositionSectors
						.Where(y => y.UserPosition.PositionId == 1)
						.Select(y => y.UserPosition.User.UserId)
				});

			var result = query.ToArray();
		}

		[ActiveIssue(1224, Configurations = new[]
		{
			TestProvName.AllNativeAccess,
			TestProvName.AllMySql,
			TestProvName.AllSybase,
			ProviderName.SqlCe
		}, Details = "no-declaration: one mechanism - the server has no FULL OUTER JOIN and linq2db does not yet emulate it - reported five ways: SqlCe names the offending token ('Token in error = FULL'), Sybase says \"Incorrect syntax near 'FULL'\", MySQL gives its generic syntax-error paragraph, and the two Access ACE drivers give no usable text at all ('Reserved error (-1001)' on ODBC, 'Unspecified error: E_FAIL' on OleDb). Same text arrives wrapped in RpcException over LinqService.")]
		[Test(Description = "Tests regression in v3.3 when for RightCount generated SQL started to use same field as for LeftCount")]
		// InformixDB2 disabled due to serious bug in provider: while query returns 3, data reader returns 0 here
		public void FullJoinCondition_Regression([DataSources(ProviderName.InformixDB2, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			// query returns 0 if subqueries contain same values and number of non-matching records otherwise
			var count = LinqExtensions.FullJoin(
						db.Person.Select(p => p.ID).GroupBy(id => id).Select(g => new { g.Key, Count = g.Count() }),
						db.Patient.Select(p => p.PersonID).GroupBy(id => id).Select(g => new { g.Key, Count = g.Count() }),
						(q1, q2) => q1.Key == q2.Key && q1.Count == q2.Count,
						(q1, q2) => new { LeftCount = (int?)q1.Count, RightCount = (int?)q2.Count })
					.Where(q => q.LeftCount == null || q.RightCount == null)
					.Count();

			Assert.That(count, Is.Not.Zero);
		}

		[Table]
		private class LookupPerson
		{
			[PrimaryKey] public int Id { get; set; }
			[Column] public string Code { get; set; } = default!;

			public static readonly LookupPerson[] Data = new[]
			{
				new LookupPerson() { Id = 1, Code = "SD" },
				new LookupPerson() { Id = 2, Code = "SD" },
				new LookupPerson() { Id = 3, Code = "SH" },
			};
		}

		[Table]
		private class LookupCity
		{
			[PrimaryKey] public int Id { get; set; }
			[Column] public string  Code { get; set; } = default!;
			[Column] public string? Name { get; set; }

			public static readonly LookupCity[] Data = new[]
			{
				new LookupCity() { Id = 1, Code = "SD", Name = "SYDNEY" },
				new LookupCity() { Id = 2, Code = "SD", Name = "SUNDAY" },
				new LookupCity() { Id = 3, Code = "SH", Name = "SYDHIP" }
			};
		}

		[ActiveIssue(4160, Configuration = TestProvName.AllOracle12, ErrorMessage = "Assert.That(data, Has.Count.EqualTo(2))",
			Details = "Oracle 12 returns one row where two are due - the invalid sub-query SQL #4160 describes, still wrong on that version.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4160")]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		public void DistinctOverFirstOrDefaultSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			using var persons = db.CreateLocalTable(LookupPerson.Data);
			using var cities  = db.CreateLocalTable(LookupCity.Data);

			var query = (
			 from pe in persons
			 select new
			 {
				 Value = (from cc in cities
						  where cc.Code == pe.Code
						  select cc.Name).FirstOrDefault()
			 }).Distinct();

			var data = query.ToList();

			Assert.That(data, Has.Count.EqualTo(2));
			// TODO: disable is_empty field generation for this query as it is not needed
			//Assert.That(query.GetSelectQuery().Select.Columns.Count, Is.EqualTo(1));
		}

		[ThrowsForProvider(typeof(LinqToDBException), [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/4160")]
		public void DistinctOverTakeOneOuterJoin([DataSources(TestProvName.AllOracle12)] string context)
		{
			using var db = GetDataContext(context, o => o.OmitUnsupportedCompareNulls(context));
			using var persons = db.CreateLocalTable(LookupPerson.Data);
			using var cities  = db.CreateLocalTable(LookupCity.Data);

			var data = (
				from pe in persons
				from cc in cities.Where(cc => cc.Code == pe.Code).Take(1).DefaultIfEmpty()
				select new
				{
					Value = cc.Name
				}).Distinct().ToList();

			Assert.That(data, Has.Count.EqualTo(2));
		}

		class t_ws_submissions
		{
			public int submission_id;
		}

		class t_ws_policies
		{
			public int    submission_id;
			public string policy_nbr = null!;
		}

		class DoNotExecuteCommandInterceptor : CommandInterceptor
		{
			public static readonly IInterceptor Instance = new DoNotExecuteCommandInterceptor();

			class DoNotExecuteDataReader : DbDataReader
			{
				public override bool     GetBoolean (int ordinal) => default;
				public override byte     GetByte    (int ordinal) => default;
				public override char     GetChar    (int ordinal) => default;
				public override DateTime GetDateTime(int ordinal) => default;
				public override decimal  GetDecimal (int ordinal) => default;
				public override double   GetDouble  (int ordinal) => default;
				public override float    GetFloat   (int ordinal) => default;
				public override Guid     GetGuid    (int ordinal) => default;
				public override short    GetInt16   (int ordinal) => default;
				public override int      GetInt32   (int ordinal) => default;
				public override long     GetInt64   (int ordinal) => default;
				public override string   GetString  (int ordinal) => default!;
				public override object   GetValue   (int ordinal) => default!;

				public override long GetBytes(int ordinal, long dataOffset, byte[]? buffer, int bufferOffset, int length) => default;
				public override long GetChars(int ordinal, long dataOffset, char[]? buffer, int bufferOffset, int length) => default;

				public override Type   GetFieldType   (int      ordinal) => throw new NotImplementedException();
				public override string GetDataTypeName(int      ordinal) => throw new NotImplementedException();
				public override string GetName        (int      ordinal) => throw new NotImplementedException();
				public override int    GetOrdinal     (string   name)    => throw new NotImplementedException();
				public override int    GetValues      (object[] values)  => throw new NotImplementedException();
				public override bool   IsDBNull       (int      ordinal) => throw new NotImplementedException();

				public override object this[int    ordinal] => default!;
				public override object this[string name]    => default!;

				public override int  FieldCount      { get; }
				public override int  RecordsAffected { get; }
				public override bool HasRows         { get; }
				public override bool IsClosed        { get; }
				public override int  Depth           { get; }

				public override bool NextResult() => false;
				public override bool Read      () => false;

				public override IEnumerator GetEnumerator()
				{
					return Array.Empty<int>().GetEnumerator();
				}
			}

			public override Option<DbDataReader> ExecuteReader(CommandEventData eventData, DbCommand command, CommandBehavior commandBehavior, Option<DbDataReader> result)
			{
				return new DoNotExecuteDataReader();
			}
		}

		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2912")]
		public void LetFirstOrDefaultChildInProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = (from employee in db.Parent
						  let user = employee.Children.FirstOrDefault()
						  select user != null ? user.ChildID : 0);
			query.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2912")]
		public void ChainedGroupJoinsDefaultIfEmpty([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = (from employee in db.Parent
						  join x in db.GrandChild on employee.ParentID equals x.ParentID into y
						  from names in y.DefaultIfEmpty()
						  join x2 in db.Parent on employee.ParentID equals x2.ParentID into y2
						  from user in y2.DefaultIfEmpty()
						  select user.ParentID);
			query.ToArray();
		}

		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2912")]
		public void GroupJoinThenLetFirstOrDefault([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = (from employee in db.Parent
						 join x in db.GrandChild on employee.ParentID equals x.ParentID into y
						  from names in y.DefaultIfEmpty()
						  let user = employee.Children.FirstOrDefault()
						  select user != null ? user.ChildID : 0);
			query.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3311")]
		public void SelectQueryCorrelatedCrossApply([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from x in db.GetTable<Person>()
				from apply in db.SelectQuery(() => Sql.AsSql(x.ID + 1))
				select apply;

			query.ToArray();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3311")]
		public void SelectQueryCorrelatedOuterApply([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from x in db.GetTable<Person>()
				from apply in db.SelectQuery(() => Sql.AsSql(x.ID + 1)).DefaultIfEmpty()
				select apply;

			query.ToArray();
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSQLite, TestProvName.AllNativeAccess, TestProvName.AllDB2, TestProvName.AllFirebirdLess4, TestProvName.AllInformix, TestProvName.AllMariaDB, TestProvName.AllMySql57, TestProvName.AllOracle11, TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsRequiresCorrelatedSubquery]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3311")]
		// PostgreSQL 9.3+ (LATERAL); 9.2 excluded
		public void LeftJoinInsideAsSubQueryCorrelated([DataSources(ProviderName.PostgreSQL92)] string context)
		{
			using var db = GetDataContext(context);

			(from u in db.Person
			 from x in (from r in db.SelectQuery(() => 1)
						from l in db.Patient.LeftJoin(l => l.PersonID == u.ID)
						select l.PersonID).AsSubQuery()
			 select new { u.ID, x, }
			).ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3560")]
		public void CompareNullsJoinOnNullableStringKey([DataSources(false, TestProvName.AllClickHouse)] string context, [Values] CompareNulls compareNulls)
		{
			using var db = GetDataConnection(context, o => o.UseCompareNulls(compareNulls));

			var query = (from p1 in db.Person
						 join p2 in db.Person on new { p1.MiddleName } equals new { p2.MiddleName }
						 select new { p1, p2 });

			query.ToArray();

			var isNullCount = db.LastQuery!.Split(["IS NULL"], StringSplitOptions.None).Length - 1;
			Assert.That(isNullCount, Is.EqualTo(compareNulls is CompareNulls.LikeSql or CompareNulls.LikeSqlExceptParameters ? 0 : 2));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3560")]
		public void CompareNullsJoinOnConcatenatedKey([DataSources(false, TestProvName.AllClickHouse, TestProvName.AllMySql, TestProvName.AllAccess)] string context, [Values] CompareNulls compareNulls)
		{
			// Access excluded: it has no native Coalesce. AccessSqlExpressionConvertVisitor
			// lowers `Coalesce(x, '')` to `IIF(x IS NULL, '', x)`, which contains a literal
			// `IS NULL` token that this test asserts to be absent. The lowering is correct
			// (`Nz(...)` is not reachable through the Access ODBC driver — '[42000] Undefined
			// function Nz' — so IIF is the only portable emulation), the assertion just
			// doesn't fit Access's dialect.
			using var db = GetDataConnection(context, o => o.UseCompareNulls(compareNulls));

			// null + str => str
			var query = (from p1 in db.Person
						 join p2 in db.Person on p1.MiddleName equals p2.MiddleName + " Jr."
						 select new { p1, p2 });
			query.ToArray();

			var isNullCount = db.LastQuery!.Split(["IS NULL"], StringSplitOptions.None).Length - 1;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(isNullCount, Is.Zero);
				Assert.That(db.LastQuery, Does.Contain(" Jr."));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3560")]
		public void CompareNullsJoinOnNullableIntKey([DataSources(false, TestProvName.AllClickHouse)] string context, [Values] CompareNulls compareNulls)
		{
			using var db = GetDataConnection(context, o => o.UseCompareNulls(compareNulls));

			var query = (from p1 in db.Parent
						 join p2 in db.Parent on new { p1.Value1 } equals new { p2.Value1 }
						 select new { p1, p2 });
			query.ToArray();

			var isNullCount = db.LastQuery!.Split(["IS NULL"], StringSplitOptions.None).Length - 1;
			Assert.That(isNullCount, Is.EqualTo(compareNulls is CompareNulls.LikeSql or CompareNulls.LikeSqlExceptParameters ? 0 : 2));
		}

		// Only the LikeClr mode is broken here, so the two SQL modes stay in this test and LikeClr moves to its own
		// gated one below - a gate over the whole [Values] set would mark two working cases as failing.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3560")]
		public void CompareNullsJoinOnArithmeticKey([DataSources(false, TestProvName.AllClickHouse)] string context, [Values(CompareNulls.LikeSql, CompareNulls.LikeSqlExceptParameters)] CompareNulls compareNulls)
		{
			AssertCompareNullsJoinOnArithmeticKey(context, compareNulls);
		}

		[ActiveIssue(3560, ErrorMessage = "Assert.That(isNullCount, Is.EqualTo(compareNulls is CompareNulls.LikeSql or CompareNulls.LikeSqlExceptParameters ? 0 : 2))",
			Details = "Issue number taken from the test's own Description, which the bare attribute did not carry. Fails on every provider: the join key is an arithmetic expression and the compare-nulls rewrite does not reach through it.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/3560")]
		public void CompareNullsJoinOnArithmeticKeyLikeClr([DataSources(false, TestProvName.AllClickHouse)] string context)
		{
			AssertCompareNullsJoinOnArithmeticKey(context, CompareNulls.LikeClr);
		}

		void AssertCompareNullsJoinOnArithmeticKey(string context, CompareNulls compareNulls)
		{
			using var db = GetDataConnection(context, o => o.UseCompareNulls(compareNulls));

			// null + int => null
			var query = (from p1 in db.Parent
						 join p2 in db.Parent on p1.Value1 equals p2.Value1 + 321
						 select new { p1, p2 });
			query.ToArray();

			var isNullCount = db.LastQuery!.Split(["IS NULL"], StringSplitOptions.None).Length - 1;
			using (Assert.EnterMultipleScope())
			{
				Assert.That(isNullCount, Is.EqualTo(compareNulls is CompareNulls.LikeSql or CompareNulls.LikeSqlExceptParameters ? 0 : 2));
				Assert.That(db.LastQuery, Does.Contain("321"));
			}
		}

		public class YearMap
		{
			public DateTime StartDate { get; set; }
			public DateTime EndDate { get; set; }
			[PrimaryKey] public int Year { get; set; }
		}

		public class Sample
		{
			[PrimaryKey] public int SampleId { get; set; }
		}

		public class Source
		{
			[PrimaryKey] public int Key1 { get; set; }
			[PrimaryKey] public int Key2 { get; set; }
		}

		public class SelectionMap
		{
			[PrimaryKey] public int Key1 { get; set; }
			[PrimaryKey] public int Key2 { get; set; }
			public decimal SelectionProperty { get; set; }
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4714")]
		public void CrossJoinAfterInnerJoinInSelectMany([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var sampleTable = db.CreateLocalTable<Sample>();
			using var sourceTable = db.CreateLocalTable<Source>();
			using var selectionMap = db.CreateLocalTable<SelectionMap>();
			using var yearTable = db.CreateLocalTable<YearMap>();

			var sampleIds = sampleTable.Select(entity => entity.SampleId);

			var sourcesBySelection = sourceTable
				.InnerJoin(selectionMap,
					(source, map) => source.Key1 == map.Key1 && source.Key2 == map.Key2,
					(source, map) => map.SelectionProperty)
				.CrossJoin(sampleIds, (selection, id) => new { Selection = selection, Id = id });

			var failure = yearTable
				.SelectMany(
					year => sourcesBySelection,
					(year, source) => new { source.Id, year.Year, year.StartDate, year.EndDate })
				.ToList();
		}

		[ActiveIssue(Configuration = TestProvName.AllYdb, ErrorTypeName = "Ydb.Sdk.Ado.YdbException", ErrorMessage = "Creating temporary table is not supported.",
			Details = "no-issue: YDB does not implement CREATE TEMPORARY TABLE (feature under development upstream)")]
		[Test]
		public void NullableCoalesceJoinTest([DataSources(false, [TestProvName.AllNativeAccess, TestProvName.AllClickHouse])] string context)
		{
			using var db   = GetDataContext(context);

			var data1 = new []
			{
				new { ID = 1, Value = (string?)"Value1" },
				new { ID = 2, Value = (string?)null     },
			};

			var data2 = new []
			{
				new { ID = 1, Value = "Value1" },
				new { ID = 3, Value = "Value2" },
			};

			var data3 = new []
			{
				new { ID = 1, Value = (string?)"Value1" },
				new { ID = 2, Value = (string?)null     },
			};

			using var temp1 = db.CreateTempTable("tmptbl1", data1, ed => ed.Property(p => p.Value).IsNullable().Property(p => p.ID).IsPrimaryKey());
			using var temp2 = db.CreateTempTable("tmptbl2", data2, ed => ed.Property(p => p.Value).IsNotNull().Property(p => p.ID).IsPrimaryKey());
			using var temp3 = db.CreateTempTable("tmptbl3", data3, ed => ed.Property(p => p.Value).IsNullable().Property(p => p.ID).IsPrimaryKey());

			var query =
				from t2 in temp1
				join t3 in temp2 on t2.ID equals t3.ID into gt3
				from t3 in gt3.DefaultIfEmpty()
				let Value = t3.Value ?? t2.Value
				join t4 in temp3 on new { Value } equals new { t4.Value } into gt5
				from t4 in gt5.DefaultIfEmpty()
				select t4;

			AssertQuery(query);

			if (db is DataConnection { DataProvider: FirebirdDataProvider } dc && dc.TryGetDbConnection() is { } cn)
				FirebirdTools.ClearPool(cn);
		}

		// Captured selectors cannot be written in query syntax.
		[Test]
		[ThrowsRequiresCorrelatedSubquery]
		public void JoinWithCapturedExpressionsInCorrelatedSubquery([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);

			Expression<Func<Patient, int>>         patientKey = pa => pa.PersonID;
			Expression<Func<Person, int>>          personKey  = pe => pe.ID;
			Expression<Func<Patient, Person, int>> result     = (pa, pe) => pe.ID;

			var query = db.Person
				.Select(p => new
				{
					p.ID,
					Count = db.Patient
						.Where(pa => pa.PersonID == p.ID)
						.Join(db.Person, patientKey, personKey, result)
						.Count(),
				});

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6208")]
		public void OuterApplyTakeWithInnerJoinKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				from x in (
					from g in db.GrandChild
						.Where(g => g.ChildID == c.ChildID)
						.OrderBy(g => g.GrandChildID)
						.Take(1)
					join p in db.Parent on g.ParentID equals (int?)p.ParentID
					select p
				).DefaultIfEmpty()
				select new
				{
					c.ChildID,
					ParentID = x == null ? (int?)null : x.ParentID,
				};

			AssertQuery(query);
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, TestProvName.AllSybase, TestProvName.AllInformix, TestProvName.AllOracle11], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllClickHouse, ProviderName.Ydb], ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		[ThrowsForProvider("Sap.Data.Hana.HanaException", ProviderName.SapHanaNative, ErrorMessage = "nested LATERAL")]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", ProviderName.SapHanaOdbc, ErrorMessage = "nested LATERAL")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6208")]
		public void NestedOuterApplyTakeWithInnerJoinKeepsUnmatchedRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				from x in (
					from g in db.GrandChild
						.Where(g => g.ChildID == c.ChildID)
						.OrderBy(g => g.GrandChildID)
						.Take(1)
					join p in db.Parent on g.ParentID equals (int?)p.ParentID
					from ch in db.Child
						.Where(ch => ch.ParentID == p.ParentID && ch.ChildID != c.ChildID)
						.OrderBy(ch => ch.ChildID)
						.Take(1)
						.DefaultIfEmpty()
					select new
					{
						p.ParentID,
						OtherChildID = ch == null ? (int?)null : ch.ChildID,
					}
				).DefaultIfEmpty()
				select new
				{
					c.ChildID,
					ParentID     = x == null ? (int?)null : x.ParentID,
					OtherChildID = x == null ? null       : x.OtherChildID,
				};

			AssertQuery(query);
		}

		// Oracle 12+: Oracle 11 and SQLite have no APPLY, so the correlated UNION source cannot be translated there
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void OuterApplyCorrelatedThroughUnionAndTakeInJoinCondition([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from d in db.Child
					.Select(x => new { x.ParentID })
					.Concat(
						from x in db.Child
						where p.ParentID == x.ParentID
						select new { x.ParentID })
				from d2 in db.Child
					.Where(x => x.ParentID == d.ParentID)
					.DefaultIfEmpty()
					.Take(1)
				from p2 in db.Parent
					.Where(x => x.ParentID == d2!.ParentID)
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					Other = p2 == null ? (int?)null : p2.ParentID,
				};

			AssertQuery(query);
		}

		// Every parent, joined to a UNION ALL that reads it. That needs an APPLY, which Oracle 11 does not have. With an APPLY
		// in the statement, Oracle 12+ also raises ORA-01799.
		static IQueryable<Parent> ParentsWithApply(IQueryable<Parent> parents, IQueryable<Child> children)
		{
			return
				from p in parents
				from d in children
					.Where(x => x.ParentID == 1)
					.Select(x => new { x.ParentID })
					.Concat(
						from x in children
						where p.ParentID == x.ParentID
						select new { x.ParentID })
				select p;
		}

		void LeftJoinOnMaxOfParent(ITestDataContext db, IQueryable<Parent> parents)
		{
			var leftJoin =
				from p in parents
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			var rows = AssertQuery(leftJoin);

			var defaultIfEmpty =
				from p in parents
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID && c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(defaultIfEmpty);

			var groupJoin =
				from p in parents
				join c in db.Child
					on db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID) equals c.ChildID into g
				from c in g.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(groupJoin);

			// AssertQuery can evaluate neither this overload nor an association on the client, and the rows are the same
			var leftJoinWithSelector = parents
				.LeftJoin(
					db.Child,
					(p, c) => c.ParentID == p.ParentID && c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID),
					(p, c) => new
					{
						p.ParentID,
						ChildID = c == null ? (int?)null : c.ChildID,
					});

			AreEqual(rows, leftJoinWithSelector);

			var association =
				from p in parents
				from c in p.Children
					.Where(c => c.ChildID == p.Children.Max(x => (int?)x.ChildID))
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AreEqual(rows, association);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("System.Data.Odbc.OdbcException",   TestProvName.AllAccessOdbc,  ErrorMessage = "Syntax error{0} in query expression")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Syntax error{0} in query expression")]
		public void LeftJoinComparedWithMaxOfParent([DataSources] string context)
		{
			using var db = GetDataContext(context);

			LeftJoinOnMaxOfParent(db, db.Parent);
		}

		// With the subquery left in the condition, Oracle 12+ raises ORA-01799 because of the APPLY
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithMaxOfParentBesideApply([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			LeftJoinOnMaxOfParent(db, ParentsWithApply(db.Parent, db.Child));
		}

		void LeftJoinOfSourceFilteredByOwnMax(ITestDataContext db, IQueryable<Parent> parents)
		{
			var filtered =
				from p in parents
				from c in db.Child
					.Where(c => c.ChildID == db.Child
						.Where(x => x.ParentID == c.ParentID)
						.Max(x => (int?)x.ChildID))
					.LeftJoin(c => c.ParentID == p.ParentID)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(filtered);

			var lastChildren =
				from c in db.Child
				let max = db.Child
					.Where(x => x.ParentID == c.ParentID)
					.Max(x => (int?)x.ChildID)
				where c.ChildID == max
				select c;

			var filteredByLet =
				from p in parents
				from c in lastChildren.LeftJoin(c => c.ParentID == p.ParentID)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(filteredByLet);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		[ThrowsRequiresCorrelatedSubquery]
		[ThrowsForProvider("System.Data.Odbc.OdbcException",   TestProvName.AllAccessOdbc,  ErrorMessage = "Syntax error{0} in query expression")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Syntax error{0} in query expression")]
		public void LeftJoinOfSourceComparedWithItsMax([DataSources] string context)
		{
			using var db = GetDataContext(context);

			LeftJoinOfSourceFilteredByOwnMax(db, db.Parent);
		}

		// With the subquery left in the condition, Oracle 12+ raises ORA-01799 because of the APPLY
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinOfSourceComparedWithItsMaxBesideApply([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			LeftJoinOfSourceFilteredByOwnMax(db, ParentsWithApply(db.Parent, db.Child));
		}

		// With the subquery left in the condition, Oracle 11 raises ORA-01799
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void OuterJoinComparedWithEarlierSubquery(
			[IncludeDataSources(true, TestProvName.AllOracle)]              string      context,
			[Values(SqlJoinType.Left, SqlJoinType.Right, SqlJoinType.Full)] SqlJoinType joinType)
		{
			using var db = GetDataContext(context);

			var parents =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Max = db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ParentID),
				};

			// the compared column has to be on the nullable side of the join
			var query = joinType == SqlJoinType.Right
				? from p in parents
				  from other in db.Parent.RightJoin(other => other.ParentID == p.ParentID && p.ParentID == p.Max)
				  select new
				  {
					  ParentID = (int?)p.ParentID,
					  Other    = (int?)other.ParentID,
				  }
				: from p in parents
				  from other in db.Parent.Join(joinType, other => other.ParentID == p.Max)
				  select new
				  {
					  ParentID = (int?)p.ParentID,
					  Other    = (int?)other.ParentID,
				  };

			var withChildren = Parent
				.Where(p => Child.Any(x => x.ParentID == p.ParentID));

			// AssertQuery cannot evaluate RIGHT and FULL joins on the client.
			// Every join finds the parents that have children, and the preserved sides add the others
			var expected = Parent
				.SqlJoinInternal(
					Parent,
					joinType,
					(p, other) => other.ParentID == p.ParentID && withChildren.Contains(p),
					(p, other) => new { p?.ParentID, Other = other?.ParentID });

			AreEqual(expected, query);
		}

		// With the subquery left in the condition, Oracle 11 raises ORA-01799 and Oracle 12 returns wrong rows
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithSubqueryColumnOfSource([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var children = db.Child
				.Select(c => new
				{
					c.ParentID,
					c.ChildID,
					Max = db.Child
						.Where(x => x.ParentID == c.ParentID)
						.Max(x => (int?)x.ParentID),
				});

			var laterJoin =
				from p in db.Parent
				from c in children.InnerJoin(c => c.ParentID == p.ParentID)
				from other in db.Parent.LeftJoin(other => other.ParentID == c.Max)
				select new
				{
					p.ParentID,
					c.ChildID,
					Other = other == null ? (int?)null : other.ParentID,
				};

			AssertQuery(laterJoin);

			var joined =
				from c in children
				from other in db.Parent.LeftJoin(other => other.ParentID == c.Max)
				select new
				{
					c.ParentID,
					c.ChildID,
					Other = other == null ? (int?)null : other.ParentID,
				};

			var ownJoin =
				from p in db.Parent
				from c in joined.LeftJoin(c => c.ParentID == p.ParentID)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
					Other   = c == null ? null       : c.Other,
				};

			AssertQuery(ownJoin);
		}

		// With the subquery left in the condition, Oracle raises ORA-01799
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithSubqueryInsideSubquery([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var column = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Max =
						(
							from d in db.Child
							where d.ParentID == p.ParentID
							from c in db.Child
								.LeftJoin(c => c.ParentID == d.ParentID && c.ChildID == db.Child
									.Where(x => x.ParentID == d.ParentID)
									.Max(x => (int?)x.ChildID))
							select c == null ? (int?)null : c.ChildID
						)
						.Max(),
				});

			AssertQuery(column);

			var exists =
				from p in db.Parent
				where
					(
						from d in db.Child
						where d.ParentID == p.ParentID
						from c in db.Child
							.LeftJoin(c => c.ParentID == d.ParentID && c.ChildID == db.Child
								.Where(x => x.ParentID == d.ParentID)
								.Max(x => (int?)x.ChildID))
						select c == null ? (int?)null : c.ChildID
					)
					.Any(id => id > 12)
				select new { p.ParentID };

			AssertQuery(exists);
		}

		// Oracle 12+: 11 has no APPLY for a source with TAKE
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithSubqueryOverFirstRow([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Max =
						(
							from d in db.Child
								.Where(d => d.ParentID == p.ParentID)
								.OrderBy(d => d.ChildID)
								.Take(1)
							from c in db.Child
								.LeftJoin(c => c.ParentID == d.ParentID && c.ChildID == db.Child
									.Where(x => x.ParentID == d.ParentID)
									.Max(x => (int?)x.ChildID))
							select c == null ? (int?)null : c.ChildID
						)
						.Max(),
				});

			AssertQuery(query);
		}

		// With the subquery left in the condition, Oracle 11 raises ORA-01799. Computed before the first join, COUNT gives wrong rows everywhere
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithCountOverNullExtendedRow(
			[IncludeDataSources(true, TestProvName.AllOracle)] string      context,
			[Values(SqlJoinType.Right, SqlJoinType.Full)]      SqlJoinType joinType)
		{
			using var db = GetDataContext(context);

			var query =
				from c in db.Child
				from p in db.Parent.Join(joinType, p => p.ParentID == c.ParentID && c.ChildID > 30)
				let count = db.Child.Count(x => x.ParentID == c.ParentID)
				from other in db.Parent.LeftJoin(other => other.ParentID - 1 == count)
				select new
				{
					ChildID  = (int?)c.ChildID,
					ParentID = (int?)p.ParentID,
					Other    = (int?)other.ParentID,
				};

			// AssertQuery cannot evaluate RIGHT and FULL joins on the client
			var joined = Child
				.SqlJoinInternal(
					Parent,
					joinType,
					(c, p) => p.ParentID == c.ParentID && c.ChildID > 30,
					(c, p) => new { Child = c, Parent = p });

			var expected =
				from j in joined
				let count = Child.Count(x => x.ParentID == j.Child?.ParentID)
				from other in Parent
					.Where(other => other.ParentID - 1 == count)
					.DefaultIfEmpty()
				select new
				{
					j.Child?.ChildID,
					j.Parent?.ParentID,
					Other = other?.ParentID,
				};

			AreEqual(expected, query);
		}

		// Every Oracle returns the right rows for a LEFT or RIGHT join with a subquery inside arithmetic with the column
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithSubqueryInArithmeticKeepsIt([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var correlated =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID - db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID) == 0)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(correlated);
			AssertSubqueryStaysInCondition(correlated);

			var uncorrelated =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID - db.Child.Max(x => x.ChildID) == 0)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(uncorrelated);
			AssertSubqueryStaysInCondition(uncorrelated);

			var multiplied =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && (c.ChildID - db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID)) * 2 == 0)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(multiplied);
			AssertSubqueryStaysInCondition(multiplied);

			var besideJoin =
				from q in correlated
				from sibling in db.Child.InnerJoin(sibling => sibling.ParentID == q.ParentID)
				select new
				{
					q.ParentID,
					q.ChildID,
					SiblingID = sibling.ChildID,
				};

			AssertQuery(besideJoin);
			AssertSubqueryStaysInCondition(besideJoin);

			var right = db.Child
				.RightJoin(
					db.Parent,
					(c, p) => c.ParentID == p.ParentID && c.ChildID - db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID) == 0,
					(c, p) => new
					{
						p.ParentID,
						ChildID = (int?)c.ChildID,
					});

			// AssertQuery cannot evaluate a RIGHT join on the client, and the rows are those of the LEFT join
			AreEqual(correlated, right);
			AssertSubqueryStaysInCondition(right);
		}

		// With the subquery left in the condition, Oracle 11 can return wrong rows for the default value, for something computed
		// from the subquery on the right side of an operation and beside a FULL JOIN, and raises ORA-01799 when the other operand
		// has the column or a subquery too
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void OuterJoinComparedWithSubqueryInOtherArithmetic([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var withDefault =
				from p in db.Child
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID - (db.Child
						.Where(x => x.ChildID < p.ChildID)
						.Max(x => (int?)x.ChildID) ?? 33) == 0)
				where db.Parent.Any(x => x.ParentID == p.ParentID && x.ParentID > 2)
				select new
				{
					p.ChildID,
					OtherID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(withDefault);
			AssertMovedOnOracle11(withDefault);

			var sum =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID - (db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Min(x => (int?)x.ChildID) + 1) == 0)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(sum);
			AssertMovedOnOracle11(sum);

			var nestedOnTheRight =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID - (c.ChildID - db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID)) > 100)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(nestedOnTheRight);
			AssertMovedOnOracle11(nestedOnTheRight);

			var bothOperands =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID - db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID) > -c.ParentID)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(bothOperands);
			AssertMovedOnOracle11(bothOperands);

			var otherSubquery =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID - db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID) < db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Min(x => (int?)x.ChildID) - 41)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(otherSubquery);
			AssertMovedOnOracle11(otherSubquery);

			// Oracle 11 keeps the first subquery here and moves the second one
			var twoPredicates =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID
						&& c.ChildID - db.Child
							.Where(x => x.ParentID == p.ParentID)
							.Max(x => (int?)x.ChildID) == 0
						&& c.ChildID > db.Child
							.Where(x => x.ParentID == p.ParentID)
							.Min(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(twoPredicates);
			AssertMovedOnOracle11(twoPredicates);

			if (context.IsAnyOf(TestProvName.AllOracle11))
			{
				twoPredicates
					.GetSelectQuery()
					.Find(e => e is SqlJoinedTable join && join.Condition.Find(x => x is SelectQuery) != null)
					.ShouldNotBeNull();
			}

			var full = db.Parent
				.FullJoin(
					db.Child,
					(p, c) => c.ParentID == p.ParentID && c.ChildID - db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID) == 0,
					(p, c) => new
					{
						ParentID = (int?)p.ParentID,
						ChildID  = (int?)c.ChildID,
					});

			// AssertQuery cannot evaluate a FULL join on the client
			var expected = Parent
				.SqlJoinInternal(
					Child,
					SqlJoinType.Full,
					(p, c) => c.ParentID == p.ParentID && c.ChildID == Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID),
					(p, c) => new { p?.ParentID, c?.ChildID });

			AreEqual(expected, full);
			AssertMovedOnOracle11(full);

			var besideFull = db.Parent
				.LeftJoin(
					db.Child,
					(p, c) => c.ParentID == p.ParentID && c.ChildID - db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID) == 0,
					(p, c) => new
					{
						ParentID = (int?)p.ParentID,
						ChildID  = (int?)c.ChildID,
					})
				.FullJoin(
					db.Child,
					(r, sibling) => sibling.ParentID == r.ParentID + 1,
					(r, sibling) => new
					{
						r.ParentID,
						r.ChildID,
						SiblingID = (int?)sibling.ChildID,
					});

			var expectedBesideFull = Parent
				.SqlJoinInternal(
					Child,
					SqlJoinType.Left,
					(p, c) => c.ParentID == p.ParentID && c.ChildID == Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID),
					(p, c) => new { p?.ParentID, c?.ChildID })
				.SqlJoinInternal(
					Child,
					SqlJoinType.Full,
					(r, sibling) => sibling.ParentID == r.ParentID + 1,
					(r, sibling) => new { r?.ParentID, r?.ChildID, SiblingID = sibling?.ChildID });

			AreEqual(expectedBesideFull, besideFull);
			AssertMovedOnOracle11(besideFull);

			void AssertMovedOnOracle11<T>(IQueryable<T> query)
			{
				if (context.IsAnyOf(TestProvName.AllOracle11))
					AssertSubqueryIsMoved(query);
			}
		}

		static Expression<Func<Parent, Child, bool>>[] GetConditionsWithSubquery(IQueryable<Parent> parents, IQueryable<Child> children, bool compareColumns)
		{
			if (compareColumns)
			{
				return
				[
					(p, c) => c.ParentID == p.ParentID && c.ChildID == children
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID),

					(p, c) => c.ParentID == p.ParentID && c.ChildID < children
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID),

					(p, c) => c.ParentID == p.ParentID && c.ChildID - children
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID) == 0,

					(p, c) => c.ParentID == p.ParentID && c.ChildID == children
						.Where(x => x.ParentID == c.ParentID)
						.Min(x => (int?)x.ChildID),
				];
			}

			return
			[
				(p, c) => c.ParentID == (children
					.Where(x => x.ParentID == p.ParentID && x.ChildID > 21)
					.Max(x => (int?)x.ParentID) ?? 1),

				(p, c) => c.ParentID == children.Count(x => x.ParentID == p.ParentID),

				(p, c) => c.ChildID == children
					.Where(x => x.ParentID == p.ParentID && parents.Any(y => y.ParentID == x.ParentID - 1))
					.Max(x => (int?)x.ChildID),

				(p, c) => c.ParentID == p.ParentID || c.ChildID == children
					.Where(x => x.ParentID == p.ParentID)
					.Max(x => (int?)x.ChildID),

				(p, c) => c.ParentID >= p.ParentID && c.ChildID == children
					.Where(x => x.ParentID == p.ParentID)
					.Max(x => (int?)x.ChildID),

				(p, c) => c.ParentID == p.ParentID + 1 && c.ChildID > children
					.Where(x => x.ParentID == p.ParentID)
					.Max(x => (int?)x.ChildID),

				(p, c) => p.ParentID == p.Value1 && c.ChildID == children
					.Where(x => x.ParentID == p.ParentID)
					.Max(x => (int?)x.ChildID),
			];
		}

		// Oracle 12+ returns the right rows, and a few of them faster, with the subquery left in the condition when that also
		// compares a column of each side. Without it Oracle 18 uses the value of the first row for every other one
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void OnlyJoinComparedWithSubquery(
			[IncludeDataSources(true, TestProvName.AllOracle12Plus)]        string      context,
			[Values(SqlJoinType.Left, SqlJoinType.Right, SqlJoinType.Full)] SqlJoinType joinType,
			[Values]                                                        bool        compareColumns)
		{
			using var db = GetDataContext(context);

			var conditions = GetConditionsWithSubquery(db.Parent, db.Child, compareColumns);
			var predicates = GetConditionsWithSubquery(Parent.AsQueryable(), Child.AsQueryable(), compareColumns);

			for (var i = 0; i < conditions.Length; i++)
			{
				var condition = conditions[i];
				var predicate = predicates[i].Compile();

				// a RIGHT join with the sides swapped gives the rows of the LEFT join
				var query = joinType == SqlJoinType.Right
					? db.Child
						.RightJoin(
							db.Parent,
							Expression.Lambda<Func<Child, Parent, bool>>(condition.Body, condition.Parameters[1], condition.Parameters[0]),
							(c, p) => new
							{
								ParentID = (int?)p.ParentID,
								ChildID  = (int?)c.ChildID,
							})
					: db.Parent
						.Join(
							db.Child,
							joinType,
							condition,
							(p, c) => new
							{
								ParentID = (int?)p.ParentID,
								ChildID  = (int?)c.ChildID,
							});

				// AssertQuery cannot evaluate a RIGHT or FULL join on the client
				var expected = Parent
					.SqlJoinInternal(
						Child,
						joinType == SqlJoinType.Full ? SqlJoinType.Full : SqlJoinType.Left,
						predicate,
						(p, c) => new { p?.ParentID, c?.ChildID });

				AreEqual(expected, query);

				if (compareColumns)
					AssertSubqueryStaysInCondition(query);
				else
					AssertSubqueryIsMoved(query);
			}
		}

		// Oracle 12+: 11 raises ORA-01799 for these conditions, so the subquery moves there
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithSubqueryBesideJoinKeepsIt([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context, [Values] SqlJoinType joinType)
		{
			using var db = GetDataContext(context);

			var conditions = GetConditionsWithSubquery(db.Parent, db.Child, true);
			var predicates = GetConditionsWithSubquery(Parent.AsQueryable(), Child.AsQueryable(), true);

			for (var i = 0; i < conditions.Length; i++)
			{
				var condition = conditions[i];
				var predicate = predicates[i].Compile();

				var before = db.Parent
					.LeftJoin(
						db.Child,
						condition,
						(p, c) => new
						{
							ParentID = (int?)p.ParentID,
							ChildID  = (int?)c.ChildID,
						})
					.Join(
						db.Child,
						joinType,
						(r, sibling) => sibling.ParentID == r.ParentID + 1,
						(r, sibling) => new
						{
							r.ParentID,
							r.ChildID,
							SiblingID = (int?)sibling.ChildID,
						});

				// AssertQuery cannot evaluate a RIGHT or FULL join on the client
				var expected = Parent
					.SqlJoinInternal(
						Child,
						SqlJoinType.Left,
						predicate,
						(p, c) => new { p?.ParentID, c?.ChildID })
					.SqlJoinInternal(
						Child,
						joinType,
						(r, sibling) => sibling.ParentID == r.ParentID + 1,
						(r, sibling) => new { r?.ParentID, r?.ChildID, SiblingID = sibling?.ChildID });

				AreEqual(expected, before);
				AssertSubqueryStaysInCondition(before);
			}

			var after = db.Parent
				.Join(
					db.Child,
					joinType,
					(p, sibling) => sibling.ParentID == p.ParentID + 1,
					(p, sibling) => new
					{
						ParentID  = (int?)p.ParentID,
						SiblingID = (int?)sibling.ChildID,
					})
				.LeftJoin(
					db.Child,
					(r, c) => c.ParentID == r.ParentID && c.ChildID - db.Child.Max(x => x.ChildID) == 0,
					(r, c) => new
					{
						r.ParentID,
						r.SiblingID,
						ChildID = (int?)c.ChildID,
					});

			var max           = Child.Max(x => x.ChildID);
			var expectedAfter = Parent
				.SqlJoinInternal(
					Child,
					joinType,
					(p, sibling) => sibling.ParentID == p.ParentID + 1,
					(p, sibling) => new { p?.ParentID, SiblingID = sibling?.ChildID })
				.SqlJoinInternal(
					Child,
					SqlJoinType.Left,
					(r, c) => c.ParentID == r.ParentID && c.ChildID == max,
					(r, c) => new { r?.ParentID, r?.SiblingID, c?.ChildID });

			AreEqual(expectedAfter, after);
			AssertSubqueryStaysInCondition(after);
		}

		// linq2db refuses to select a subquery that checks a column of the outer row for NULL on Oracle 11.
		// As a column of the derived table the server answers it rightly
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithSubqueryCheckingOuterRow([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var withDefault =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID - (db.Child
						.Where(x => x.ParentID == p.ParentID && p.Value1 != null)
						.Max(x => (int?)x.ChildID) ?? 0) == 0)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(withDefault);

			var compared =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID && p.Value1 != null)
						.Max(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(compared);
		}

		static IQueryable<Child>[] GetLimitedSources(IQueryable<Child> children, IQueryable<GrandChild> grandChildren)
		{
			var limited = children
				.OrderBy(c => c.ChildID)
				.Take(10);

			return
			[
				limited,

				limited
					.Where(c => c.ChildID > 11),

				grandChildren
					.Select(g => new Child { ParentID = g.ParentID!.Value, ChildID = g.ChildID!.Value })
					.Distinct(),

				grandChildren
					.GroupBy(g => new { g.ParentID, g.ChildID })
					.Select(g => new Child { ParentID = g.Key.ParentID!.Value, ChildID = g.Key.ChildID!.Value }),

				from sibling in children
				join c in limited on sibling.ChildID equals c.ChildID
				select c,
			];
		}

		// With the subquery left in the condition, Oracle 12 and 18 ignore the comparison with it.
		// Oracle 12+: linq2db refuses the first row of a correlated subquery on 11
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void OuterJoinOfLimitedSourceComparedWithFirstRow(
			[IncludeDataSources(true, TestProvName.AllOracle12Plus)]        string      context,
			[Values(SqlJoinType.Left, SqlJoinType.Right, SqlJoinType.Full)] SqlJoinType joinType)
		{
			using var db = GetDataContext(context);

			var condition       = GetCondition(db.Child);
			var clientCondition = GetCondition(Child.AsQueryable());
			var predicate       = clientCondition.Compile();

			var sources = GetLimitedSources(db.Child, db.GrandChild);
			var rows    = GetLimitedSources(Child.AsQueryable(), GrandChild.AsQueryable());

			for (var i = 0; i < sources.Length; i++)
			{
				var query = JoinWith(sources[i], condition);

				AssertRows(rows[i], predicate, query);
				AssertSubqueryIsMoved(query);
			}

			var conditionWithRest = GetConditionWithRest(Child.AsQueryable());
			var comparedWithRest  = JoinWith(sources[0], GetConditionWithRest(db.Child));

			AssertRows(rows[0], conditionWithRest.Compile(), comparedWithRest);
			AssertSubqueryIsMoved(comparedWithRest);

			var ofTable = JoinWith(db.Child, condition);

			AssertRows(Child, predicate, ofTable);

			if (joinType == SqlJoinType.Full)
				AssertSubqueryIsMoved(ofTable);
			else
				AssertSubqueryStaysInCondition(ofTable);

			var conditionWithMax = GetConditionWithMax(Child.AsQueryable());
			var comparedWithMax  = JoinWith(sources[0], GetConditionWithMax(db.Child));

			AssertRows(rows[0], conditionWithMax.Compile(), comparedWithMax);
			AssertSubqueryStaysInCondition(comparedWithMax);

			static Expression<Func<Parent, Child, bool>> GetCondition(IQueryable<Child> children)
			{
				return (p, c) => c.ParentID == p.ParentID && c.ChildID == children
					.Where(x => x.ParentID == p.ParentID)
					.OrderByDescending(x => x.ChildID)
					.Select(x => (int?)x.ChildID)
					.FirstOrDefault();
			}

			static Expression<Func<Parent, Child, bool>> GetConditionWithRest(IQueryable<Child> children)
			{
				return (p, c) => c.ParentID == p.ParentID && c.ChildID == children
					.Where(x => x.ParentID == p.ParentID)
					.OrderByDescending(x => x.ChildID)
					.Skip(1)
					.Max(x => (int?)x.ChildID);
			}

			static Expression<Func<Parent, Child, bool>> GetConditionWithMax(IQueryable<Child> children)
			{
				return (p, c) => c.ParentID == p.ParentID && c.ChildID == children
					.Where(x => x.ParentID == p.ParentID)
					.Max(x => (int?)x.ChildID);
			}

			// a RIGHT join with the sides swapped gives the rows of the LEFT join
			IQueryable<(int?, int?)> JoinWith(IQueryable<Child> children, Expression<Func<Parent, Child, bool>> on)
			{
				return joinType == SqlJoinType.Right
					? children
						.RightJoin(
							db.Parent,
							Expression.Lambda<Func<Child, Parent, bool>>(on.Body, on.Parameters[1], on.Parameters[0]),
							(c, p) => new ValueTuple<int?, int?>(p.ParentID, c.ChildID))
					: db.Parent
						.Join(
							children,
							joinType,
							on,
							(p, c) => new ValueTuple<int?, int?>(p.ParentID, c.ChildID));
			}

			// AssertQuery cannot evaluate a RIGHT or FULL join on the client
			void AssertRows(IEnumerable<Child> children, Func<Parent, Child, bool> on, IQueryable<(int?, int?)> query)
			{
				var expected = Parent
					.SqlJoinInternal(
						children,
						joinType == SqlJoinType.Full ? SqlJoinType.Full : SqlJoinType.Left,
						on,
						(p, c) => (p?.ParentID, c?.ChildID));

				AreEqual(expected, query);
			}
		}

		// Oracle 12 and 18 return the value of another row for a selected first row that checks a column of the outer row with
		// IS [NOT] NULL. Oracle 12+: linq2db refuses the first row of a correlated subquery on 11
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithFirstRowCheckingOuterRow([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var parents =
				from p in db.Parent
				from sibling in db.Parent.InnerJoin(sibling => sibling.ParentID == p.ParentID)
				select new { p.ParentID, sibling.Value1 };

			// NULL is equal to NULL here
			var nullableKey =
				from p in parents
				from other in db.Parent
					.LeftJoin(other => other.ParentID == db.Parent
						.Where(x => x.Value1 == p.Value1)
						.OrderByDescending(x => x.ParentID)
						.Select(x => (int?)x.ParentID)
						.FirstOrDefault())
				select new
				{
					p.ParentID,
					OtherID = other == null ? (int?)null : other.ParentID,
				};

			AssertQuery(nullableKey);
			AssertChecksOuterRowWithFunction(nullableKey);

			// the check of the subquery's own column can use an index
			nullableKey
				.ToSqlQuery()
				.Sql
				.ShouldContain("\"Value1\" IS NULL");

			var ownCheck =
				from p in parents
				from other in db.Parent
					.LeftJoin(other => other.ParentID == db.Parent
						.Where(x => x.ParentID <= p.ParentID && p.Value1 != null)
						.OrderByDescending(x => x.ParentID)
						.Select(x => (int?)x.ParentID)
						.FirstOrDefault())
				select new
				{
					p.ParentID,
					OtherID = other == null ? (int?)null : other.ParentID,
				};

			AssertQuery(ownCheck);
			AssertChecksOuterRowWithFunction(ownCheck);
		}

		// The checked row belongs to a query further out than the join. Oracle 12+: linq2db refuses the first row of a correlated
		// subquery on 11
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinInsideSubqueryComparedWithFirstRowCheckingOuterRow([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var notNull =
				from p in db.Parent
				let lastChildren =
					from d in db.Child
					where d.ParentID == p.ParentID
					from c in db.Child
						.LeftJoin(c => c.ChildID == db.Child
							.Where(x => x.ParentID == d.ParentID && p.Value1 != null)
							.OrderByDescending(x => x.ChildID)
							.Select(x => (int?)x.ChildID)
							.FirstOrDefault())
					select c
				select new
				{
					p.ParentID,
					Count = lastChildren.Count(c => c != null),
					Any   = lastChildren.Any(c => c != null),
				};

			AssertQuery(notNull);
			AssertChecksOuterRowWithFunction(notNull);

			var isNull =
				from p in db.Parent
				let lastChildren =
					from d in db.Child
					where d.ParentID == p.ParentID
					from c in db.Child
						.LeftJoin(c => c.ChildID == db.Child
							.Where(x => x.ParentID == d.ParentID && p.Value1 == null)
							.OrderByDescending(x => x.ChildID)
							.Select(x => (int?)x.ChildID)
							.FirstOrDefault())
					select c
				select new
				{
					p.ParentID,
					Count = lastChildren.Count(c => c != null),
					Any   = lastChildren.Any(c => c != null),
				};

			AssertQuery(isNull);
			AssertChecksOuterRowWithFunction(isNull);
		}

		// A source below the derived table that filters its own rows can use an index of the column
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinOfFilteredSourceComparedWithSubqueryKeepsNullCheck([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
					.Where(p => p.Value1 != null)
					.OrderBy(p => p.ParentID)
					.Take(3)
				from c in db.Child
					.LeftJoin(c => c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(query);
			AssertSubqueryIsMoved(query);

			query
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("NVL2(");
		}

		// The first row with the check stands below the derived table, and so does the row that it checks.
		// Oracle 12+: linq2db refuses the first row of a correlated subquery on 11
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinOfSourceWithFirstRowCheckingItsRow([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var parents = db.Parent
				.Select(p => new
				{
					p.ParentID,
					LastID = db.Child
						.Where(x => x.ParentID == p.ParentID && p.Value1 != null)
						.OrderByDescending(x => x.ChildID)
						.Select(x => (int?)x.ChildID)
						.FirstOrDefault(),
				})
				.OrderBy(p => p.ParentID)
				.Take(5);

			var query =
				from p in parents
				from c in db.Child
					.LeftJoin(c => c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					p.LastID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(query);
			AssertSubqueryIsMoved(query);
			AssertChecksOuterRowWithFunction(query);
		}

		// With the subquery left in the condition, Oracle 12 and 18 return wrong rows or corrupted values for an equality with
		// an aggregate. AsSubQuery keeps the LEFT JOIN: without it the condition becomes a HAVING in an APPLY.
		// Oracle 12+: linq2db refuses the first row of a correlated subquery on 11
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinOfGroupedSourceComparedWithFirstRow([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var families = db.Child
				.GroupBy(c => c.ParentID)
				.Select(g => new
				{
					ParentID = g.Key,
					Count    = g.Count(),
					LastID   = g.Max(x => x.ChildID),
				})
				.AsSubQuery();

			var query =
				from p in db.Parent
				from f in families
					.LeftJoin(f => f.Count == p.ParentID && f.LastID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.OrderByDescending(x => x.ChildID)
						.Select(x => (int?)x.ChildID)
						.FirstOrDefault())
				select new
				{
					p.ParentID,
					FamilyID = f == null ? (int?)null : f.ParentID,
				};

			AssertQuery(query);
			AssertSubqueryIsMoved(query);
		}

		// With the subquery left in the condition, Oracle 12 and later raise ORA-01799. Oracle 12+: 11 has no APPLY
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinBesideOuterApplyComparedWithSubquery([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from first in db.GrandChild
					.Where(x => x.ParentID == p.ParentID)
					.OrderBy(x => x.GrandChildID)
					.Take(2)
					.DefaultIfEmpty()
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					FirstID = first == null ? null : first.GrandChildID,
					ChildID = c     == null ? (int?)null : c.ChildID,
				};

			AssertQuery(query);

			query
				.ToSqlQuery()
				.Sql
				.ShouldContain("OUTER APPLY");
		}

		// With the subquery left in the condition, Oracle 11 raises ORA-01799 and Oracle 12 returns wrong rows
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithSubqueryOverInnerJoinedTable([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var inner =
				from p in db.Parent
				from sibling in db.Child.InnerJoin(sibling => sibling.ParentID == p.ParentID)
				from other in db.Parent
					.LeftJoin(other => other.ParentID == db.Child
						.Where(x => x.ParentID == sibling.ParentID)
						.Max(x => (int?)x.ParentID))
				select new
				{
					p.ParentID,
					sibling.ChildID,
					OtherID = other == null ? (int?)null : other.ParentID,
				};

			AssertQuery(inner);
			AssertSubqueryIsMoved(inner);

			var cross =
				from p in db.Parent
				from sibling in db.Parent
				from other in db.Parent
					.LeftJoin(other => other.ParentID == db.Child
						.Where(x => x.ParentID == sibling.ParentID)
						.Max(x => (int?)x.ParentID))
				select new
				{
					p.ParentID,
					SiblingID = sibling.ParentID,
					OtherID   = other == null ? (int?)null : other.ParentID,
				};

			AssertQuery(cross);
			AssertSubqueryIsMoved(cross);
		}

		// Oracle 12+: one condition without an equality of the two sides is enough to move the subquery of the other one too
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinsComparedWithSubqueriesMoveBoth([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from last in db.Child
					.LeftJoin(last => last.ParentID == p.ParentID && last.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				from first in db.Child
					.LeftJoin(first => first.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Min(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					LastID  = last  == null ? (int?)null : last.ChildID,
					FirstID = first == null ? (int?)null : first.ChildID,
				};

			AssertQuery(query);

			query
				.GetSelectQuery()
				.Find(e => e is SqlJoinedTable join && join.Condition.Find(x => x is SelectQuery) != null)
				.ShouldBeNull();
		}

		// Oracle refuses the subquery in the condition when SQL text of the same statement has an APPLY
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinBesideSqlTextComparedWithSubquery(
			[IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context,
			[Values("FromSql", "TableExpression", "Filter")]         string text)
		{
			using var db = GetDataContext(context);

			var children = text switch
			{
				"FromSql"         => db.FromSql<Child>(
					"""
					SELECT c.*
					FROM "Child" c
						OUTER APPLY (SELECT p."ParentID" as "Id" FROM "Parent" p WHERE p."ParentID" = c."ParentID") a
					"""),
				"TableExpression" => db.Child.WithTableExpression(
					"""
					(SELECT c.* FROM {0} c OUTER APPLY (SELECT p."ParentID" as "Id" FROM "Parent" p WHERE p."ParentID" = c."ParentID") a) {1}
					"""),
				_                 => (IQueryable<Child>)db.Child,
			};

			var query =
				from p in db.Parent
				from c in children
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					ChildID = (int?)c.ChildID,
				};

			if (text == "Filter")
			{
				query = query
					.Where(r => Sql.Expr<bool>(
						"""
						EXISTS (SELECT 1 FROM "Child" y OUTER APPLY (SELECT z."ParentID" as "Id" FROM "Parent" z WHERE z."ParentID" = y."ParentID") a)
						"""));
			}

			var expected =
				from p in Parent
				from c in Child
					.Where(c => c.ChildID == Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
					.DefaultIfEmpty()
				select new
				{
					p.ParentID,
					ChildID = c?.ChildID,
				};

			// AssertQuery cannot evaluate SQL text on the client
			AreEqual(expected, query);
		}

		sealed class OracleNumber
		{
			[Column("COLUMN_VALUE")] public int Value { get; set; }
		}

		[Sql.TableFunction("ODCINUMBERLIST", argIndices: new[] { 1, 2, 3 }, Schema = "SYS")]
		static ITable<OracleNumber> OracleNumbers(IDataContext db, int first, int second, int third)
			=> db.TableFromExpression(() => OracleNumbers(db, first, second, third));

		// Oracle refuses the subquery in the condition next to a table function
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinOfTableFunctionComparedWithSubquery([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from n in OracleNumbers(db, 1, 2, 5)
				from c in db.Child
					.LeftJoin(c => c.ParentID == n.Value && c.ChildID == db.Child
						.Where(x => x.ParentID == n.Value)
						.Max(x => (int?)x.ChildID))
				select new
				{
					n.Value,
					ChildID = (int?)c.ChildID,
				};

			var expected =
				from n in new[] { 1, 2, 5 }
				from c in Child
					.Where(c => c.ChildID == Child
						.Where(x => x.ParentID == n)
						.Max(x => (int?)x.ChildID))
					.DefaultIfEmpty()
				select new
				{
					Value   = n,
					ChildID = c?.ChildID,
				};

			// AssertQuery cannot evaluate the function on the client
			AreEqual(expected, query);
		}

		// Oracle 11 cannot read the outer row from inside a derived table (ORA-00904), so the subquery stays in the condition there
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		[ThrowsForProvider("Oracle.ManagedDataAccess.Client.OracleException", ProviderName.Oracle11Managed, ErrorMessage = "ORA-01799")]
		public void LeftJoinInsideExistsComparedWithSubqueryOverOuterRow([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				where
					(
						from d in db.Child
						from c in db.Child
							.LeftJoin(c => c.ChildID == db.Child
								.Where(x => x.ParentID == p.ParentID)
								.Max(x => (int?)x.ChildID))
						where d.ParentID == p.ParentID
						select c == null ? (int?)null : c.ChildID
					)
					.Any(id => id > 12)
				select new { p.ParentID };

			AssertQuery(query);
		}

		// The subquery stays in the condition of its join
		static void AssertSubqueryStaysInCondition<T>(IQueryable<T> query)
		{
			query
				.ToSqlQuery()
				.Sql
				.ShouldNotContain("NO_MERGE");

			query
				.GetSelectQuery()
				.Find(e => e is SqlJoinedTable join && join.Condition.Find(x => x is SelectQuery) != null)
				.ShouldNotBeNull();
		}

		static void AssertSubqueryIsMoved<T>(IQueryable<T> query)
		{
			query
				.ToSqlQuery()
				.Sql
				.ShouldContain("NO_MERGE");
		}

		static void AssertChecksOuterRowWithFunction<T>(IQueryable<T> query)
		{
			query
				.ToSqlQuery()
				.Sql
				.ShouldContain("NVL2(");
		}

		// Oracle accepts each of these conditions as it is
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void JoinWithAcceptedSubqueryKeepsIt([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var constant =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID) == 22)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(constant);
			AssertSubqueryStaysInCondition(constant);

			var notNull =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && db.Child
						.Where(x => x.ParentID == p.ParentID && x.ChildID < 30)
						.Max(x => (int?)x.ChildID) != null)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(notNull);
			AssertSubqueryStaysInCondition(notNull);

			var preservedSide =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && p.ParentID * 11 == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(preservedSide);
			AssertSubqueryStaysInCondition(preservedSide);

			var exists =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && db.Child.Any(x => x.ParentID == p.ParentID && x.ChildID > c.ChildID))
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(exists);
			AssertSubqueryStaysInCondition(exists);

			var contains =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && db.Child
						.Where(x => x.ParentID == p.ParentID && x.ChildID > 21)
						.Select(x => x.ChildID)
						.Contains(c.ChildID))
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(contains);
			AssertSubqueryStaysInCondition(contains);

			var innerJoin =
				from p in db.Parent
				from c in db.Child
					.InnerJoin(c => c.ParentID == p.ParentID && c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					c.ChildID,
				};

			AssertQuery(innerJoin);
			AssertSubqueryStaysInCondition(innerJoin);

			// the joined side is the preserved one here, and AssertQuery cannot evaluate a RIGHT join on the client
			var rightJoin =
				from p in db.Parent
				from c in db.Child
					.RightJoin(c => c.ParentID == p.ParentID && c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID))
				select new
				{
					ParentID = (int?)p.ParentID,
					ChildID  = (int?)c.ChildID,
				};

			var expected = Parent
				.SqlJoinInternal(
					Child,
					SqlJoinType.Right,
					(p, c) => c.ParentID == p.ParentID && c.ChildID == Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID),
					(p, c) => new { p?.ParentID, c?.ChildID });

			AreEqual(expected, rightJoin);
			AssertSubqueryStaysInCondition(rightJoin);
		}

		// A derived table over one side of the join cannot read the other side
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		[ThrowsForProvider("Oracle.ManagedDataAccess.Client.OracleException", ProviderName.Oracle11Managed, ErrorMessage = "ORA-01799")]
		public void LeftJoinComparedWithSubqueryOverBothSidesKeepsIt([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID == db.Child
						.Where(x => x.ParentID == p.ParentID && x.ChildID <= c.ChildID)
						.Max(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(query);
			AssertSubqueryStaysInCondition(query);
		}

		// Oracle drops the connection for a derived table that reads an outer row in a CROSS APPLY, and returns wrong rows for
		// one below a FULL JOIN. Oracle 12+: 11 has no APPLY, and linq2db refuses a nested FULL JOIN there
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void JoinComparedWithSubqueryOverOuterRowKeepsIt([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var crossApply =
				from p in db.Parent
				let max = db.Child
					.Where(x => x.ParentID == p.ParentID)
					.Max(x => (int?)x.ParentID)
				from n in
					from c in db.Child
					where c.ParentID == p.ParentID
					from other in db.Parent.LeftJoin(other => other.ParentID == max)
					select new
					{
						c.ChildID,
						Other = (int?)other.ParentID,
					}
				select new
				{
					p.ParentID,
					n.ChildID,
					n.Other,
				};

			AssertSubqueryStaysInCondition(crossApply);

			var fullJoin = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Max =
						(
							from c in db.Child
							where c.ParentID == p.ParentID
							from other in db.Parent
								.FullJoin(other => other.ParentID == db.Child
									.Where(x => x.ParentID == p.ParentID)
									.Min(x => (int?)x.ParentID))
							select (int?)other.ParentID
						)
						.Max(),
				});

			AssertSubqueryStaysInCondition(fullJoin);
		}

		// As columns of a derived table in an APPLY of a nested query, these subqueries make Oracle return wrong rows.
		// It raises ORA-01799 for them in the condition. Oracle 12+: 11 has no APPLY
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinInsideNestedApplyComparedWithSubqueryOverOuterRowKeepsIt([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var firstRow = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Count =
						(
							from d in db.Child
							from c in db.Child
								.LeftJoin(c => c.ChildID == db.Child
									.Where(x => x.ParentID == d.ParentID && x.ChildID > p.Value1)
									.OrderByDescending(x => x.ChildID)
									.Select(x => (int?)x.ChildID)
									.FirstOrDefault())
							where d.ParentID == p.ParentID
							select c
						)
						.Count(c => c != null),
				});

			AssertSubqueryStaysInCondition(db.Parent
				.Where(t => firstRow.Any(r => r.ParentID == t.ParentID && r.Count > 0)));

			AssertSubqueryStaysInCondition(firstRow.Concat(firstRow));

			var grouped = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Count =
						(
							from d in db.Child
							from c in db.Child
								.LeftJoin(c => c.ChildID == db.Child
									.Where(x => x.ParentID == d.ParentID && x.ChildID > p.Value1)
									.GroupBy(x => x.ParentID)
									.Select(g => g.Max(x => (int?)x.ChildID))
									.Max())
							where d.ParentID == p.ParentID
							select c
						)
						.Count(c => c != null),
				});

			AssertSubqueryStaysInCondition(db.Parent
				.Where(t => grouped.Any(r => r.ParentID == t.ParentID && r.Count > 0)));

			var union = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Count =
						(
							from d in db.Child
							from c in db.Child
								.LeftJoin(c => c.ChildID == db.Child
									.Where(x => x.ParentID == d.ParentID && db.Child
										.Where(y => y.ParentID == d.ParentID && y.ChildID > p.Value1)
										.Select(y => y.ChildID)
										.Concat(db.Parent
											.Select(y => y.ParentID))
										.Contains(x.ChildID))
									.Max(x => (int?)x.ChildID))
							where d.ParentID == p.ParentID
							select c
						)
						.Count(c => c != null),
				});

			AssertSubqueryStaysInCondition(db.Parent
				.Where(t => union.Any(r => r.ParentID == t.ParentID && r.Count > 0)));
		}

		// Without a query inside, the subquery can be a column of a derived table there. Oracle 12+: 11 has no APPLY
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinInsideNestedApplyComparedWithMaxOverOuterRow([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var counts = db.Parent
				.Select(p => new
				{
					p.ParentID,
					Count =
						(
							from d in db.Child
							where d.ParentID == p.ParentID
							from c in db.Child
								.LeftJoin(c => c.ChildID == db.Child
									.Where(x => x.ParentID == d.ParentID && x.ChildID > p.Value1)
									.Max(x => (int?)x.ChildID))
							select c
						)
						.Count(c => c != null),
				});

			var query = counts.Concat(counts);

			AssertQuery(query);
			AssertSubqueryIsMoved(query);
		}

		// With the subquery left in the condition, Oracle 11 raises ORA-01799. The subquery is compared and also selected
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithSelectedSubquery([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var maxValues =
				from c in db.Child
				from sibling in db.Child.InnerJoin(sibling => sibling.ParentID == c.ParentID)
				let max = db.Parent
					.Where(x => x.ParentID == sibling.ParentID)
					.Max(x => (int?)x.ParentID)
				from other in db.Parent.LeftJoin(other => other.ParentID == max)
				select new { Max = max };

			var query =
				from p in db.Parent
				from m in maxValues
				select new
				{
					p.ParentID,
					m.Max,
				};

			AssertQuery(query);
		}

		void LeftJoinOnConditionalColumn(ITestDataContext db, IQueryable<Parent> parents)
		{
			// the grouping leaves a column in the EXISTS, as a compared subquery has
			var query =
				from p in parents
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && (db.Child
						.Where(x => x.ParentID == p.ParentID && x.ChildID > 21)
						.GroupBy(x => x.ChildID)
						.Any(g => g.Count() == 1) ? c.ChildID : 0) == db.Child
							.Where(x => x.ParentID == p.ParentID)
							.Max(x => (int?)x.ChildID))
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(query);
		}

		// With the subquery left in the condition, Oracle 11 raises ORA-01799
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithMaxByConditionalColumn([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			LeftJoinOnConditionalColumn(db, db.Parent);
		}

		// With the subquery left in the condition, Oracle 12+ raises ORA-01799 because of the APPLY
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithMaxByConditionalColumnBesideApply([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			LeftJoinOnConditionalColumn(db, ParentsWithApply(db.Parent, db.Child));
		}

		// The condition and the outer query read the same expression over the subquery. Oracle 12+: 11 has no APPLY
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithExpressionReadOutside([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var source =
				from c in db.Child
				from sibling in db.Child.InnerJoin(sibling => sibling.ParentID == c.ParentID)
				where c.ChildID == 33 || c.ChildID == 44
				select new
				{
					c.ParentID,
					c.ChildID,
					NextID = db.Parent
						.Where(x => x.ParentID == sibling.ParentID)
						.Max(x => (int?)x.ParentID) + 1,
				};

			var withFirst =
				from s in source
				from first in
					(
						from d in db.Child
						from other in db.Parent.LeftJoin(other => other.ParentID == s.NextID)
						where d.ParentID == s.ParentID + 1
						orderby d.ChildID
						select new
						{
							d.ChildID,
							OtherID = other == null ? (int?)null : other.ParentID,
						}
					)
					.Take(1)
					.DefaultIfEmpty()
				select new
				{
					s.ChildID,
					s.NextID,
					OtherID = first == null ? null : first.OtherID,
				};

			var firstQuery =
				from p in db.Parent
				from s in withFirst
				where p.ParentID == 1
				select new
				{
					p.ParentID,
					s.ChildID,
					s.NextID,
					s.OtherID,
				};

			AssertQuery(firstQuery);

			firstQuery
				.ToSqlQuery()
				.Sql
				.ShouldContain("NO_MERGE");

			var withMax =
				from s in source
				select new
				{
					s.ChildID,
					s.NextID,
					OtherID =
						(
							from d in db.Child
							from other in db.Parent.LeftJoin(other => other.ParentID == s.NextID)
							where d.ParentID == s.ParentID + 1
							select other == null ? (int?)null : other.ParentID
						)
						.Max(),
				};

			var maxQuery =
				from p in db.Parent
				from s in withMax
				where p.ParentID == 1
				select new
				{
					p.ParentID,
					s.ChildID,
					s.NextID,
					s.OtherID,
				};

			AssertQuery(maxQuery);

			maxQuery
				.ToSqlQuery()
				.Sql
				.ShouldContain("NO_MERGE");
		}

		[Sql.Expression("CASE WHEN {0} = ANY {1} THEN 1 ELSE 0 END", ServerSideOnly = true)]
		static int? EqualToAny(int? value, IQueryable<int?> values)
		{
			return values.Contains(value) ? 1 : 0;
		}

		[Sql.Expression("CASE WHEN EXISTS {0} THEN 1 ELSE 0 END", ServerSideOnly = true)]
		static int? HasRows(IQueryable<int?> values)
		{
			return values.Any() ? 1 : 0;
		}

		// The condition reads the rows of these subqueries, not one value, so they cannot become a column.
		// Oracle 12+: 11 refuses such a condition with ORA-01799
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithSubqueryOfManyValuesKeepsIt([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var any =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && EqualToAny(c.ChildID, db.Child
						.Where(x => x.ParentID == p.ParentID && x.ChildID > 21)
						.Select(x => (int?)x.ChildID)) == 1)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(any);
			AssertSubqueryStaysInCondition(any);

			var exists =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID > 20 + HasRows(db.Child
						.Where(x => x.ParentID == p.ParentID && x.ChildID > 21)
						.Select(x => (int?)x.ChildID)
						.Take(1)))
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(exists);
			AssertSubqueryStaysInCondition(exists);

			var grouped =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && EqualToAny(c.ChildID, db.Child
						.Where(x => x.ParentID == p.ParentID && x.ChildID > 21)
						.GroupBy(x => x.ChildID)
						.Select(g => g.Max(x => (int?)x.ChildID))) == 1)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(grouped);
			AssertSubqueryStaysInCondition(grouped);

			var minAndMax =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && EqualToAny(c.ChildID, db.Child
						.Where(x => x.ParentID == p.ParentID)
						.GroupBy(x => 1)
						.Select(g => g.Max(x => (int?)x.ChildID))
						.Concat(db.Child
							.Where(x => x.ParentID == p.ParentID)
							.GroupBy(x => 1)
							.Select(g => g.Min(x => (int?)x.ChildID)))) == 1)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(minAndMax);
			AssertSubqueryStaysInCondition(minAndMax);
		}

		// Without an equality of the two sides only the check of the template keeps these subqueries. Oracle can refuse the queries
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedOnlyWithSubqueryOfManyValuesKeepsIt([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			var conditions = new Expression<Func<Parent, Child, bool>>[]
			{
				(p, c) => EqualToAny(c.ChildID, db.Child
					.Where(x => x.ParentID == p.ParentID && x.ChildID > 21)
					.Select(x => (int?)x.ChildID)) == 1,

				(p, c) => c.ChildID > 20 + HasRows(db.Child
					.Where(x => x.ParentID == p.ParentID && x.ChildID > 21)
					.Select(x => (int?)x.ChildID)),

				(p, c) => EqualToAny(c.ChildID, db.Child
					.Where(x => x.ParentID == p.ParentID && x.ChildID > 21)
					.GroupBy(x => x.ChildID)
					.Select(g => g.Max(x => (int?)x.ChildID))) == 1,

				(p, c) => EqualToAny(c.ChildID, db.Child
					.Where(x => x.ParentID == p.ParentID)
					.GroupBy(x => 1)
					.Select(g => g.Max(x => (int?)x.ChildID))
					.Concat(db.Child
						.Where(x => x.ParentID == p.ParentID)
						.GroupBy(x => 1)
						.Select(g => g.Min(x => (int?)x.ChildID)))) == 1,
			};

			foreach (var condition in conditions)
			{
				var query = db.Parent
					.LeftJoin(
						db.Child,
						condition,
						(p, c) => new
						{
							p.ParentID,
							ChildID = c == null ? (int?)null : c.ChildID,
						});

				AssertSubqueryStaysInCondition(query);
			}
		}

		// One column cannot hold a row. Oracle 12+: linq2db refuses to compare a row with a subquery on 11
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		[ActiveIssue(6828, Configurations = [TestProvName.AllOracle18, TestProvName.AllOracle19, TestProvName.AllOracle21], ErrorMessage = "Assert.That(exceptExpected, Is.Zero)", Details = "These servers join every parent with the child that the subquery finds for the first one")]
		public void LeftJoinComparedWithRowOfSubqueryKeepsIt([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			var row =
				from p in db.Parent
				from c in db.Child
					.LeftJoin(c => Sql.Row(c.ParentID, c.ChildID) ==
						(
							from x in db.Child
							where x.ParentID == p.ParentID
							orderby x.ChildID descending
							select Sql.Row(x.ParentID, x.ChildID)
						)
						.First())
				select new
				{
					p.ParentID,
					ChildID = (int?)c.ChildID,
				};

			// Sql.Row cannot be compared on the client
			var expected = Parent
				.Select(p => new
				{
					p.ParentID,
					ChildID = Child
						.Where(x => x.ParentID == p.ParentID)
						.Max(x => (int?)x.ChildID),
				});

			AreEqual(expected, row);
			AssertSubqueryStaysInCondition(row);
		}

		void LeftJoinOnMaxWithOwnLeftJoin(ITestDataContext db, IQueryable<Parent> parents)
		{
			var query =
				from p in parents
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID ==
						(
							from d in db.Child
							where d.ParentID == p.ParentID
							from last in db.Child
								.LeftJoin(last => last.ParentID == d.ParentID && last.ChildID == db.Child
									.Where(x => x.ParentID == d.ParentID)
									.Max(x => (int?)x.ChildID))
							select last == null ? (int?)null : last.ChildID
						)
						.Max())
				where p.ParentID == 2 || p.ParentID == 5
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(query);
		}

		// With the subquery left in the condition, Oracle raises ORA-01799
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithMaxOverSameLeftJoin([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			LeftJoinOnMaxWithOwnLeftJoin(db, db.Parent);
		}

		// With the subquery left in the condition, Oracle raises ORA-01799
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithMaxOverSameLeftJoinBesideApply([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			LeftJoinOnMaxWithOwnLeftJoin(db, ParentsWithApply(db.Parent, db.Child));
		}

		void LeftJoinOnDayOfMaxDate(ITestDataContext db, IQueryable<Parent> parents)
		{
			// parent 1 has the child 11, and the date of its row is January 11
			var query =
				from p in parents
				from c in db.Child
					.LeftJoin(c => c.ParentID == p.ParentID && c.ChildID == db.Types
						.Where(x => x.ID == p.ParentID)
						.Max(x => x.DateTimeValue)
						.Day)
				select new
				{
					p.ParentID,
					ChildID = c == null ? (int?)null : c.ChildID,
				};

			AssertQuery(query);
		}

		// With the subquery left in the condition, Oracle 11 raises ORA-01799. The subquery is an argument of EXTRACT
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithPartOfMaxDate([IncludeDataSources(true, TestProvName.AllOracle)] string context)
		{
			using var db = GetDataContext(context);

			LeftJoinOnDayOfMaxDate(db, db.Parent);
		}

		// With the subquery left in the condition, Oracle 12+ raises ORA-01799 because of the APPLY
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6336")]
		public void LeftJoinComparedWithPartOfMaxDateBesideApply([IncludeDataSources(true, TestProvName.AllOracle12Plus)] string context)
		{
			using var db = GetDataContext(context);

			LeftJoinOnDayOfMaxDate(db, ParentsWithApply(db.Parent, db.Child));
		}

		public class RightJoinFolder
		{
			public int Id       { get; set; }
			public int TenantId { get; set; }
		}

		public class RightJoinMember
		{
			public int     AccountId { get; set; }
			public string? Role      { get; set; }
		}

		public class RightJoinDocument
		{
			public int    Id       { get; set; }
			public int    FolderId { get; set; }
			public bool   IsPublic { get; set; }
			public string Text     { get; set; } = null!;
		}

		[ActiveIssue(6364, Configuration = TestProvName.AllAccessLibRed, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"orphan\"]{1}but was",
			Details = "LibRed returns no rows instead of the expected 'orphan'; measured on CI: Access.LibRed.Accdb/Mdb")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6364")]
		// Access LibRed: an inner join on a value is moved past the following RIGHT JOIN; native Access rejects the join ("JOIN expression not supported"); SQLite is the control
		public void InnerJoinOnValueBeforeRightJoin([IncludeDataSources(true, TestProvName.AllAccessLibRed, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			using var folders   = db.CreateLocalTable(new[] { new RightJoinFolder { Id = 1, TenantId = 7 } });
			using var members   = db.CreateLocalTable(new[] { new RightJoinMember { AccountId = 1, Role = null }, new RightJoinMember { AccountId = 2, Role = "admin" } });
			using var documents = db.CreateLocalTable(
			[
				new RightJoinDocument { Id = 10, FolderId = 1,  IsPublic = false, Text = "private" },
				new RightJoinDocument { Id = 11, FolderId = 99, IsPublic = true,  Text = "orphan"  },
			]);

			// no member of this account: the inner join yields no rows, so the right join returns documents with NULL folder and member
			var accountId  = 3;
			var tenantId   = 7;
			var documentId = 11;

			var query =
				from folder in folders
				join member in members on accountId equals member.AccountId
				from document in documents.RightJoin(d => d.FolderId == folder.Id && folder.TenantId == tenantId)
				where document.Id == documentId && (document.IsPublic || member.Role != null)
				select document.Text;

			query
				.ToList()
				.ShouldBe(["orphan"]);
		}

		[ActiveIssue(6667, Configuration = TestProvName.AllAccessOleDb, ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}[\"orphan\"]{1}but was",
			Details = "The two values are swapped, so no row is returned; measured on Access.Ace.OleDb")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6667")]
		// Access OLE DB counts the WHERE marker before the one in ON; Access ODBC, LibRed and SQLite are the controls
		public void ParameterInLeftJoinConditionBesideParameterInWhere([IncludeDataSources(true, TestProvName.AllAccess, TestProvName.AllSQLiteBase)] string context)
		{
			using var db = GetDataContext(context);

			using var folders   = db.CreateLocalTable(new[] { new RightJoinFolder { Id = 1, TenantId = 7 } });
			using var documents = db.CreateLocalTable(
			[
				new RightJoinDocument { Id = 10, FolderId = 1,  Text = "private" },
				new RightJoinDocument { Id = 11, FolderId = 99, Text = "orphan"  },
			]);

			var tenantId   = 7;
			var documentId = 11;

			var query =
				from document in documents
				from folder in folders.LeftJoin(f => document.FolderId == f.Id && f.TenantId == tenantId)
				where document.Id == documentId
				select document.Text;

			query
				.ToList()
				.ShouldBe(["orphan"]);
		}

		[ActiveIssue(6536, Configuration = ProviderName.SQLiteMS, ErrorTypeName = "Microsoft.Data.Sqlite.SqliteException", ErrorMessage = "no such column: p.ParentID",
			Details = "The ROW_NUMBER derived table selects the outer table's column out of scope; measured on SQLite.MS")]
		[ActiveIssue(6536, Configuration = ProviderName.Oracle11Managed, ErrorTypeName = "Oracle.ManagedDataAccess.Client.OracleException", ErrorMessage = "ORA-00904: \"P\".\"Value1\": invalid identifier",
			Details = "The ROW_NUMBER derived table selects the outer table's column out of scope; measured on Oracle 11 Managed")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6536")]
		// SQLite.MS and Oracle 11: the ROW_NUMBER derived table selects the outer table's column out of scope; DuckDB is the control
		public void FirstOrDefaultProjectionReadingOuterSource([IncludeDataSources(true, ProviderName.SQLiteMS, ProviderName.Oracle11Managed, ProviderName.DuckDB)] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				from c in db.Child
				where c.ParentID == p.ParentID
				let x = db.GrandChild
					.Where(g => g.ChildID == c.ChildID)
					.Select(g => new { P = (int?)p.ParentID, Q = p.Value1 })
					.FirstOrDefault()
				select new
				{
					c.ChildID,
					A = x == null ? null : x.P,
					B = x == null ? null : x.Q,
				};

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6310")]
		public void JoinMethodWithNullComparer([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent.Join(db.Child, p => p.ParentID, c => c.ParentID, (p, c) => new { p.ParentID, c.ChildID }, comparer: null);

			AssertQuery(query);
		}

		// The comparer is refused by JoinBuilder.CanBuildMethod before any SQL is built, so one provider covers it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6310")]
		public void JoinMethodWithComparerIsNotTranslated([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent.Join(db.Child, p => p.ParentID, c => c.ParentID, (p, c) => new { p.ParentID, c.ChildID }, EqualityComparer<int>.Default);

			var act = () => query.ToArray();
			act
				.ShouldThrow<LinqToDBException>()
				.Message
				.ShouldContain("could not be converted to SQL");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6311")]
		public void JoinMethodLookalikeWithThreeGenericArguments([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = JoinLookalike.Join(db.Parent, db.Child, p => p.ParentID, c => c.ParentID, (p, c) => new { p.ParentID, c.ChildID });

			var expected =
				from p in Parent
				join c in Child on p.ParentID equals c.ParentID
				select new { p.ParentID, c.ChildID };

			AreEqual(expected, query);
		}

		// Not an extension method, so it never competes with Queryable.Join in this namespace. Its three generic arguments match
		// the .NET 11 tuple-returning Join, but it takes a result selector.
		static class JoinLookalike
		{
			[IsQueryable]
			public static IQueryable<TResult> Join<TOuter, TInner, TResult>(
				IQueryable<TOuter> outer,
				IQueryable<TInner> inner,
				Expression<Func<TOuter, int>> outerKeySelector,
				Expression<Func<TInner, int>> innerKeySelector,
				Expression<Func<TOuter, TInner, TResult>> resultSelector)
			{
				var method = typeof(JoinLookalike)
					.GetMethod(nameof(Join))!
					.MakeGenericMethod(typeof(TOuter), typeof(TInner), typeof(TResult));

				return outer.Provider.CreateQuery<TResult>(
					Expression.Call(
						method,
						outer.Expression,
						inner.Expression,
						Expression.Quote(outerKeySelector),
						Expression.Quote(innerKeySelector),
						Expression.Quote(resultSelector)));
			}
		}

#if NET11_0_OR_GREATER
		// The comparer is refused by JoinBuilder.CanBuildMethod before any SQL is built, so one provider covers it.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6311")]
		public void JoinMethodTupleOverloadWithComparerIsNotTranslated([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent.Join(db.Child, p => p.ParentID, c => c.ParentID, EqualityComparer<int>.Default);

			var act = () => query.ToArray();
			act
				.ShouldThrow<LinqToDBException>()
				.Message
				.ShouldContain("could not be converted to SQL");
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6311")]
		public void JoinMethodTupleOverload([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent.Join(db.Child, p => p.ParentID, c => c.ParentID);

			AssertQuery(query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/6311")]
		public void JoinMethodTupleOverloadComposed([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Join(db.Child, p => p.ParentID, c => c.ParentID)
				.Where(t => t.Inner.ChildID > 20)
				.Select(t => new { t.Outer.ParentID, t.Outer.Value1, t.Inner.ChildID });

			AssertQuery(query);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6311")]
		public void JoinMethodEnumerableTupleOverload([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => p.Children
					.Join(p.GrandChildren, c => (int?)c.ChildID, g => g.ChildID)
					.Any(t => t.Inner.GrandChildID > 0));

			AreEqual(ExpectedParentsWithJoinedGrandChildren(), query);
		}

		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6310")]
		public void JoinMethodEnumerableTupleOverloadWithNullComparer([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Where(p => p.Children
					.Join(p.GrandChildren, c => (int?)c.ChildID, g => g.ChildID, comparer: null)
					.Any(t => t.Inner.GrandChildID > 0));

			AreEqual(ExpectedParentsWithJoinedGrandChildren(), query);
		}

		// The in-memory Parent rows carry no Children / GrandChildren, so the expected side spells the associations out.
		IEnumerable<Parent> ExpectedParentsWithJoinedGrandChildren()
			=> Parent.Where(p => Child
				.Where(c => c.ParentID == p.ParentID)
				.Join(GrandChild.Where(g => g.ParentID == p.ParentID), c => (int?)c.ChildID, g => g.ChildID, (c, g) => g)
				.Any(g => g.GrandChildID > 0));
#endif

		[Test(Description = "https://github.com/linq2db/linq2db/issues/67")]
		[ThrowsRequiresCorrelatedSubquery]
		public void GroupJoinCountFilteredByPositiveCount([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in Parent
				join c in Child on p.ParentID equals c.ParentID into ch
				select new { p.ParentID, count = ch.Count() } into t
				where t.count > 0
				select t,
				from p in db.Parent
				join c in db.Child on p.ParentID equals c.ParentID into ch
				select new { p.ParentID, count = ch.Count() } into t
				where t.count > 0
				select t);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1084")]
		public void TupleKeyJoinSelectsViaCopyConstructor([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable(PersonWithTrackedCtors.Data))
			using (db.CreateLocalTable(StudentWithStringNumber.Data))
			{
				var result = from k in db.GetTable<PersonWithTrackedCtors>()
							 join ks in db.GetTable<StudentWithStringNumber>() on
								Tuple.Create(k.Id, k.Number.ToString()) equals Tuple.Create(ks.Id, ks.Number)
								into joinedTable
							 from g in joinedTable.DefaultIfEmpty()
							 select new PersonWithTrackedCtors(k)
							 {
								 IsBlocked        = (k.StatusBitmask & 0x80) != 0,
								 IsBlockedStudent = (g.StatusBitmask & 0x80) != 0
							 };

				var res = result.ToList();
				Assert.That(res, Has.Count.EqualTo(2));
				using (Assert.EnterMultipleScope())
				{
					Assert.That(res[0].Default, Is.False);
					Assert.That(res[1].Default, Is.False);
					Assert.That(res[0].Copy, Is.True);
					Assert.That(res[1].Copy, Is.True);
				}
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1084")]
		public void TupleKeyJoinWithoutDefaultConstructorThrows([DataSources] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<PersonWithoutDefaultCtor>())
			using (db.CreateLocalTable<StudentWithStringNumber>())
			{
				var result = from k  in db.GetTable<PersonWithoutDefaultCtor>()
							 join ks in db.GetTable<StudentWithStringNumber>() on
								Tuple.Create(k.Id, k.Number.ToString()) equals Tuple.Create(ks.Id, ks.Number)
								into joinedTable
							 from g in joinedTable.DefaultIfEmpty()
							 select new PersonWithoutDefaultCtor(k)
							 {
								 IsBlocked        = (k.StatusBitmask & 0x80) != 0,
								 IsBlockedStudent = (g.StatusBitmask & 0x80) != 0
							 };

				// because for k we need default constructor, which is missing
				Assert.That(() => result.ToList(), Throws.TypeOf<InvalidOperationException>());
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1084")]
		public void TupleKeyJoinWithDefaultConstructor([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<PersonWithDefaultCtor>())
			using (db.CreateLocalTable<StudentWithStringNumber>())
			{
				var result = from k  in db.GetTable<PersonWithoutDefaultCtor>()
							 join ks in db.GetTable<StudentWithStringNumber>() on
								Tuple.Create(k.Id, k.Number.ToString()) equals Tuple.Create(ks.Id, ks.Number)
								into joinedTable
							 from g in joinedTable.DefaultIfEmpty()
							 select new PersonWithDefaultCtor()
							 {
								 IsBlocked        = (k.StatusBitmask & 0x80) != 0,
								 IsBlockedStudent = (g.StatusBitmask & 0x80) != 0
							 };

				result.ToList();
			}
		}

		[Table("TupleJoinPerson")]
		sealed class PersonWithoutDefaultCtor
		{
			public PersonWithoutDefaultCtor(PersonWithoutDefaultCtor k)
			{
			}

			[PrimaryKey] public int Id        { get; set; }
			[Column] public int Number        { get; set; }
			[Column] public int StatusBitmask { get; set; }

			public bool IsBlocked        { get; set; }
			public bool IsBlockedStudent { get; set; }
		}

		[Table("TupleJoinPerson")]
		sealed class PersonWithDefaultCtor
		{
			public PersonWithDefaultCtor()
			{
			}

			[PrimaryKey] public int Id        { get; set; }
			[Column] public int Number        { get; set; }
			[Column] public int StatusBitmask { get; set; }

			public bool IsBlocked        { get; set; }
			public bool IsBlockedStudent { get; set; }
		}

		[Table("TupleJoinPerson")]
		sealed class PersonWithTrackedCtors
		{
			public bool Default;
			public bool Copy;
			public PersonWithTrackedCtors()
			{
				Default = true;
			}

			public PersonWithTrackedCtors(PersonWithTrackedCtors k)
			{
				Copy = true;
			}

			[PrimaryKey] public int Id            { get; set; }
			[Column] public int Number        { get; set; }
			[Column] public int StatusBitmask { get; set; }

			public bool IsBlocked        { get; set; }
			public bool IsBlockedStudent { get; set; }

			public static PersonWithTrackedCtors[] Data { get; } = new[]
			{
				new PersonWithTrackedCtors() { Id = 1, Number = 1 },
				new PersonWithTrackedCtors() { Id = 2, Number = 2 }
			};
		}

		[Table("TupleJoinStudent")]
		sealed class StudentWithStringNumber
		{
			[PrimaryKey] public int     Id            { get; set; }
			[Column] public string? Number        { get; set; }
			[Column] public int     StatusBitmask { get; set; }

			public static StudentWithStringNumber[] Data { get; } = new[]
			{
				new StudentWithStringNumber() { Id = 1, Number = "1" },
				new StudentWithStringNumber() { Id = 2, Number = "2" }
			};
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/1397")]
		public void InnerJoinFilterOverConcatQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var query =
					from m in db.Parent
					from id in
						(
							from t in db.Parent
							where t.ParentID == 1
							select t.ParentID
						)
						.Concat
						(
							from t in db.Parent
							where t.ParentID == 2
							select t.ParentID
						)
						.InnerJoin(id => id == m.ParentID)
					select m;

			var expected =
					from m in db.Parent
					from id in
						(
							from t in db.Parent
							where t.ParentID == 1
							select t.ParentID
						)
						.Concat
						(
							from t in db.Parent
							where t.ParentID == 2
							select t.ParentID
						)
					where id == m.ParentID
					select m;

			AreEqual(expected, query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/pull/1397")]
		public void InnerJoinTwoSourceOverConcatQuery([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var query =
					db.Parent.InnerJoin(
						db.Parent.Where(t => t.ParentID == 1).Select(t => t.ParentID).Concat(
						db.Parent.Where(t => t.ParentID == 2).Select(t => t.ParentID)),
					(m, id) => m.ParentID == id, (m, id) => m);

			var expected =
					from m in db.Parent
					from id in
						(
							from t in db.Parent
							where t.ParentID == 1
							select t.ParentID
						)
						.Concat
						(
							from t in db.Parent
							where t.ParentID == 2
							select t.ParentID
						)
					where id == m.ParentID
					select m;

			AreEqual(expected, query);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1441")]
		public void InnerJoinOnReassignedQueryVariable([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var authorsTable = db.CreateLocalTable<JoinAuthor>();
			using var booksTable = db.CreateLocalTable<JoinBook>();
			IQueryable<JoinAuthor> authors = authorsTable;

			var onlyWithBooks = true; // Some filter logic

			if (onlyWithBooks)
			{
				authors =
					from author in authors
					from book in booksTable.InnerJoin(book => book.AuthorId == author.Id)
					select author;
			}

			var authorsList = authors.ToList();

			// Consume authors list
		}

		[Table("JoinAuthors")]
		internal sealed class JoinAuthor
		{
			[PrimaryKey, Column(CanBeNull = false)]
			public int Id { get; set; }

			[Column(CanBeNull = false, DataType = DataType.NVarChar, Length = 100)]
			public string Name { get; set; } = null!;
		}

		[Table("JoinBooks")]
		internal sealed class JoinBook
		{
			[PrimaryKey, Column(CanBeNull = false)]
			public int Id { get; set; }

			[Column(CanBeNull = false)]
			public int AuthorId { get; set; }

			[Column(CanBeNull = false, DataType = DataType.NVarChar, Length = 100)]
			public string Title { get; set; } = null!;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/1556")]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void InnerJoinPredicateWithAnyOnChildCollection([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				from p in db.Parent
				from c in db.Child
				where p.ParentID == c.ParentID || c.GrandChildren.Any(y => y.ParentID == p.ParentID)
				select new { p, c }
				,
				db.Parent
					.InnerJoin(db.Child,
						(p, c) => p.ParentID == c.ParentID || c.GrandChildren.Any(y => y.ParentID == p.ParentID),
						(p, c) => new { p, c }));
		}

		[Table("Parent", IsColumnAttributeRequired = false)]
		public class NullableKeyParent
		{
			public int? ParentID;
		}

		[Table("Child", IsColumnAttributeRequired = false)]
		public class NullableKeyChild
		{
			public int? ParentID;
			public int? ChildID;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/175")]
		public void InnerJoinOnNullableKeys([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var q = from c in db.GetTable<NullableKeyChild>()
					join p in db.GetTable<NullableKeyParent>() on c.ParentID equals p.ParentID
					select c;

			Assert.That(q, Is.Not.Empty);
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2470")]
		public void GroupJoinWithSelectManyTakeSubquery([IncludeDataSources(TestProvName.AllSqlServer2008Plus)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<GroupJoinOrder>())
			using (db.CreateLocalTable<GroupJoinOrderItem>())
			{
				var query = db.GetTable<GroupJoinOrder>()
					.GroupJoin(
						db.GetTable<GroupJoinOrder>().SelectMany(
							Order => db.GetTable<GroupJoinOrderItem>()
								.Where(OrderItem => Order.Id == OrderItem.OrderId)
								.OrderBy(orderItem => orderItem.Id)
								.Take(1)
						),
						Order => Order.Id,
						OrderItem => OrderItem.OrderId,
						(outer, inner) => new { outer, inner })
					.SelectMany(
						t => t.inner.DefaultIfEmpty(),
						(source, collection) => new { source.outer, collection })
					.ToArray();
			}
		}

		[Table(Schema = "dbo", Name = "GroupJoinOrder")]
		public class GroupJoinOrder
		{
			[PrimaryKey, Identity] public int Id { get; set; }
			[Column, NotNull] public string Name { get; set; } = null!;

			[Association(ThisKey = "Id", OtherKey = "OrderId", CanBeNull = true)]
			public IEnumerable<GroupJoinOrderItem> Items { get; set; } = null!;
		}

		[Table(Schema = "dbo", Name = "GroupJoinOrderItem")]
		public class GroupJoinOrderItem
		{
			[PrimaryKey, Identity] public int Id { get; set; }
			[Column, NotNull] public int OrderId { get; set; }
			[Column, NotNull] public string Product { get; set; } = null!;

			[Association(ThisKey = "OrderId", OtherKey = "Id", CanBeNull = false)]
			public GroupJoinOrder Order { get; set; } = null!;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3506")]
		public void InnerJoinNullableKeyHasValueThenValueAccess([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var cats = new[]
			{
				new { OwnerId = (int?)1 }
			};

			var owners = new[]
			{
				new { Id = 1 }
			};

			using var db = GetDataContext(context);
			using var catsTable = db.CreateLocalTable("catz", cats);
			using var ownerTable = db.CreateLocalTable("owners", owners);
			var result = catsTable
					.InnerJoin(
					ownerTable,
					(cat, owner) =>
						cat.OwnerId.HasValue
						// .Value
						&& cat.OwnerId.Value == owner.Id,
					(cat, owner) => cat)
				.Count();

			Assert.That(result, Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3506")]
		public void InnerJoinNullableKeyHasValueThenDirectCompare([IncludeDataSources(true, TestProvName.AllSQLite, TestProvName.AllClickHouse)] string context)
		{
			var cats = new[]
			{
				new { OwnerId = (int?)1 }
			};

			var owners = new[]
			{
				new { Id = 1 }
			};

			using var db = GetDataContext(context);
			using var catsTable = db.CreateLocalTable("catz", cats);
			using var ownerTable = db.CreateLocalTable("owners", owners);
			var result = catsTable
					.InnerJoin(
					ownerTable,
					(cat, owner) =>
						cat.OwnerId.HasValue
						// no .Value
						&& cat.OwnerId == owner.Id,
					(cat, owner) => cat)
				.Count();

			Assert.That(result, Is.EqualTo(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/3586")]
		public void ComplexWhereWithAny([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using (var db = (DataConnection)GetDataContext(context))
			using (db.CreateLocalTable<AnyJoinInventory>())
			using (db.CreateLocalTable<AnyJoinLoadCarrier>())
			using (db.CreateLocalTable<AnyJoinOutfeedReservation>())
			using (db.CreateLocalTable<AnyJoinResourceType>())
			using (db.CreateLocalTable<AnyJoinResourcePoint>())
			using (db.CreateLocalTable<AnyJoinMaterial>())
			using (db.CreateLocalTable<AnyJoinBatch>())
			using (db.CreateLocalTable<AnyJoinInfeedPosition>())
			{
				var inventoryQry = db.GetTable<AnyJoinInventory>();
				var lcQry = db.GetTable<AnyJoinLoadCarrier>();
				var reservation = db.GetTable<AnyJoinOutfeedReservation>();

				var qry =
					from inventory in inventoryQry
					join res in lcQry on inventory.ResourceID equals res.Id into reslist
					from r in reslist.DefaultIfEmpty()
					join restp in db.GetTable<AnyJoinResourceType>() on r.TypeID equals restp.Id into rtplst
					from rtp in rtplst.DefaultIfEmpty()
					join resp in db.GetTable<AnyJoinResourcePoint>() on r.ResourcePointID equals resp.Id into resplst
					from rp in resplst.DefaultIfEmpty()
					join mat1 in db.GetTable<AnyJoinMaterial>() on inventory.MaterialID equals mat1.Id into mat1list
					from material in mat1list.DefaultIfEmpty()
					join bat1 in db.GetTable<AnyJoinBatch>() on new {inventory.MaterialID, inventory.BatchNumber} equals new {bat1.MaterialID, bat1.BatchNumber} into bat1list
					from batch in bat1list.DefaultIfEmpty()
					join resvir in db.GetTable<AnyJoinOutfeedReservation>() on inventory.Id equals resvir.InventoryResourceID into resvirlist
					join infAdv in db.GetTable<AnyJoinInfeedPosition>() on inventory.InfeedAdviceID equals infAdv.Id into infList
					from infeed in infList.DefaultIfEmpty()
					where inventory.Status == AnyJoinStatus.Inactive
					select new AnyJoinCombined()
					{
						InventoryResource = inventory,
						LoadCarrier = r,
						ResourceType = rtp,
						Material = material,
						Batch = batch,
						Reservations =
							reservation.Any(resvr => resvr.ResourceID == inventory.ResourceID && !resvr.InventoryResourceID.HasValue) ? inventory.Quantity : ((decimal?)reservation.Where(resvir => resvir.InventoryResourceID == inventory.Id).Sum(resvir => resvir.Quantity) ?? 0m),
						ResourcePoint = rp,
						InfeedAdviceNumber = infeed.InfeedAdviceNumber,
						InfeedAdvicePosition = infeed.InfeedAdvicePosition
					};

				var anyTest = db.GetTable<AnyJoinInventory>().Where(x => qry.Any(y => y.InventoryResource!.Id == x.Id))
					.ToArray();
			}
		}

		public enum AnyJoinStatus
		{
			Active,
			Inactive
		}

		public class AnyJoinCombined
		{
			public AnyJoinInventory? InventoryResource { get; set; }
			public AnyJoinLoadCarrier? LoadCarrier { get; set; }
			public AnyJoinResourceType? ResourceType { get; set; }
			public AnyJoinMaterial? Material { get; set; }
			public AnyJoinBatch? Batch { get; set; }
			public decimal Reservations { get; set; }

			public AnyJoinResourcePoint? ResourcePoint { get; set; }
			public string? InfeedAdviceNumber { get; set; }
			public string? InfeedAdvicePosition { get; set; }
		}

		[Table]
		public class AnyJoinInventory
		{
			[Column, PrimaryKey] public Guid Id { get; set; } 
			[Column] public AnyJoinStatus Status { get; set; }
			[Column] public Guid ResourceID { get; set; }
			[Column] public Guid MaterialID { get; set; }
			[Column] public string? BatchNumber { get; set; }
			[Column] public Guid InfeedAdviceID { get; set; }
			[Column] public decimal Quantity { get; set; }
		}

		[Table]
		public class AnyJoinResourceType
		{
			[Column, PrimaryKey] public Guid Id { get; set; }
		}

		[Table]
		public class AnyJoinResourcePoint
		{
			[Column, PrimaryKey] public Guid Id { get; set; }
		}

		[Table]
		public class AnyJoinOutfeedReservation
		{
			[Column, PrimaryKey] public Guid Id { get; set; }
			[Column] public Guid? InventoryResourceID { get; set; }
			[Column] public Guid? ResourceID { get; set; }
			[Column] public decimal Quantity { get; set; }
		}

		[Table]
		public class AnyJoinInfeedPosition
		{
			[Column, PrimaryKey] public Guid Id { get; set; }
			[Column] public Guid InventoryResourceID { get; set; }
			[Column] public string? InfeedAdviceNumber { get; set; }
			[Column] public string? InfeedAdvicePosition { get; set; }
		}

		public class AnyJoinMaterial
		{
			[Column, PrimaryKey] public Guid Id { get; set; }
		}

		public class AnyJoinBatch
		{
			[Column, PrimaryKey] public Guid Id { get; set; }
			[Column] public Guid MaterialID { get; set; }
			[Column] public string? BatchNumber { get; set; }
		}

		[Table]
		public class AnyJoinLoadCarrier
		{
			[Column, PrimaryKey] public Guid Id { get; set; }
			[Column] public Guid TypeID { get; set; }
			[Column] public Guid ResourcePointID { get; set; }
		}

		static List<AggJoinCoverage> GetAggJoinCoverages() => new List<AggJoinCoverage>
		{
			new AggJoinCoverage { Id = 1, TestId = 1, TesteeId = 1, Status = 14650, Distance = 10.5m, Placement = 2 },
			new AggJoinCoverage { Id = 2, TestId = 2, TesteeId = 2, Status = 14650, Distance = 5.3m, Placement  = 1 }
		};

		static List<AggJoinTest> GetAggJoinTests() => new List<AggJoinTest>
		{
			new AggJoinTest { Id = 1 },
			new AggJoinTest { Id = 2 }
		};

		static List<AggJoinTestee> GetAggJoinTestees() => new List<AggJoinTestee>
		{
			new AggJoinTestee { Id = 1, WorkblankId = 1 },
			new AggJoinTestee { Id = 2, WorkblankId = 2 }
		};

		static List<AggJoinOutfit> GetAggJoinOutfits() => new List<AggJoinOutfit>
		{
			new AggJoinOutfit { WorkblankId = 1, AccountId = 1 },
			new AggJoinOutfit { WorkblankId = 2, AccountId = 2 }
		};

		static List<AggJoinAccount> GetAggJoinAccounts() => new List<AggJoinAccount>
		{
			new AggJoinAccount { Id = 1, Name = "John", Surname = "Doe" },
			new AggJoinAccount { Id = 2, Name = "Jane", Surname = "Smith" }
		};

		static List<AggJoinExecutant> GetAggJoinExecutants() => new List<AggJoinExecutant>
		{
			new AggJoinExecutant { Id = 1, TestId = 1 },
			new AggJoinExecutant { Id = 2, TestId = 2 }
		};

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4800")]
		public void JoinUsingAggregateResult([DataSources] string context)
		{
			using var db = GetDataContext(context);

			using var testeeCoverageTable = db.CreateLocalTable(GetAggJoinCoverages());
			using var testTable = db.CreateLocalTable(GetAggJoinTests());
			using var executantTable = db.CreateLocalTable(GetAggJoinExecutants());
			using var testeeTable = db.CreateLocalTable(GetAggJoinTestees());
			using var outfitTable = db.CreateLocalTable(GetAggJoinOutfits());
			using var accountTable = db.CreateLocalTable(GetAggJoinAccounts());

			var query =
				from coverage in db.GetTable<AggJoinCoverage>()
				join test in db.GetTable<AggJoinTest>() on coverage.TestId equals test.Id
				join executant in db.GetTable<AggJoinExecutant>() on test.Id equals executant.TestId into executants
				from executant in executants.DefaultIfEmpty()
				join testee in db.GetTable<AggJoinTestee>() on coverage.TesteeId equals testee.Id into testees
				from testee in testees.DefaultIfEmpty()
				join outfit in db.GetTable<AggJoinOutfit>() on testee.WorkblankId equals outfit.WorkblankId into outfits
				from outfit in outfits.DefaultIfEmpty()
				join account in db.GetTable<AggJoinAccount>() on outfit.AccountId equals account.Id into accounts
				from account in accounts.DefaultIfEmpty()
				where coverage.Status == 14650
				select new
				{
					Coverage = coverage,
					Test     = test,
					Account  = account
				} into item
				group item by new { item.Coverage.Token, item.Coverage.TesteeId, item.Coverage.TestId, item.Coverage.StructureId, item.Coverage.SoleId, item.Coverage.Distance, item.Coverage.Placement } into elements
				select new
				{
					elements.Key.Token,
					elements.Key.TesteeId,
					elements.Key.TestId,
					elements.Key.StructureId,
					elements.Key.SoleId,
					elements.Key.Distance,
					elements.Key.Placement,
					Win = elements.Key.Placement == 1 ? 1 : 0
				} into entry
				group entry by entry.Token into elements
				select new
				{
					elements.Key,
					TesteeId    = elements.Min(item => item.TesteeId),
					StructureId = elements.Min(item => item.StructureId),
					SoleId      = elements.Min(item => item.SoleId),
					Wins        = elements.Sum(item => item.Win),
					Runs        = elements.Select(item => item.TestId).Count(),
					Distance    = elements.Average(item => item.Distance),
					Placement   = elements.Average(item => item.Placement)
				};

			var query2 =
				from q in query
				join t in testeeTable on q.TesteeId equals t.Id into gj
				from t in gj.DefaultIfEmpty()
				select new { q.TesteeId };

			var result = query2.ToList();

			result.Count.ShouldBe(1);
		}

		// Data Model Classes
		public class AggJoinTest
		{
			[PrimaryKey] public int    Id   { get; set; }
			public string Name { get; set; } = default!;
		}

		public class AggJoinExecutant
		{
			[PrimaryKey] public int Id     { get; set; }
			public int TestId { get; set; }
		}

		public class AggJoinTestee
		{
			[PrimaryKey] public int Id          { get; set; }
			public int WorkblankId { get; set; }
		}

		public class AggJoinOutfit
		{
			[PrimaryKey] public int WorkblankId { get; set; }
			[PrimaryKey] public int AccountId   { get; set; }
		}

		public class AggJoinAccount
		{
			[PrimaryKey] public int    Id      { get; set; }
			public string Name    { get; set; } = default!;
			public string Surname { get; set; } = default!;
		}

		public class AggJoinCoverage
		{
			[PrimaryKey] public int Id { get; set; }
			public int     TestId      { get; set; }
			public int     TesteeId    { get; set; }
			public int     StructureId { get; set; }
			public int     SoleId      { get; set; }
			public decimal Distance    { get; set; }
			public int     Placement   { get; set; }
			public int     Status      { get; set; }
			public string Token { get; set; } = default!;
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/4891")]
		public void InnerJoinWithGenericResultType([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using (var db = GetDataContext(context))
			using (db.CreateLocalTable<GenericJoinProduct>())
			using (db.CreateLocalTable<GenericJoinCategory>())
			{
				var productId = TestData.Guid1;

				var query = GenericJoinHelper.InnerJoin<GenericJoinProduct, GenericJoinCategory, GenericJoinProductCategory>(
					db.GetTable<GenericJoinProduct>(),
					db.GetTable<GenericJoinCategory>(),
					(product, category) => product.Id == category.ProductId)
					.Where(x => x.Source1.Id == productId);

				var result = query.ToArray();
				Assert.That(result, Has.Length.Zero);
			}
		}

		public class GenericJoinBaseEntity
		{
			public virtual Guid Id { get; set; }
		}

		public class GenericJoinProduct : GenericJoinBaseEntity
		{
			public string? ProductName { get; set; }
		}

		public class GenericJoinCategory : GenericJoinBaseEntity
		{
			public string? CategoryName { get; set; }

			public Guid ProductId { get; set; }
		}

		public class GenericJoinProductCategory : IGenericJoinResult<GenericJoinProduct, GenericJoinCategory>
		{
			public GenericJoinProduct Source1 { get; set; } = default!;

			public GenericJoinCategory Source2 { get; set; } = default!;
		}

		public interface IGenericJoinResult<T1, T2>
		{
			T1 Source1 { get; set; }

			T2 Source2 { get; set; }
		}

		public static class GenericJoinHelper
		{
			public static IQueryable<TResult> InnerJoin<T1, T2, TResult>(IQueryable<T1> query1, IQueryable<T2> query2, Expression<Func<T1, T2, bool>> predicate)
				where T1 : GenericJoinBaseEntity
				where T2 : GenericJoinBaseEntity
				where TResult : IGenericJoinResult<T1, T2>, new()
			{
				return query1
					.InnerJoin(query2, predicate, (product, category) =>
						new TResult
						{
							Source1 = product,
							Source2 = category,
						});
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/928")]
		public void JoinGroupedSubqueryWithDefaultIfEmpty([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var subquery =
					from p in db.Parent
					where db.Child.Select(ch => ch.ParentID).Contains(p.ParentID)
					group p by p.ParentID into g
					select new { ParentID = g.Key, Sum = g.Sum(x => x.ParentID) };

			var q3 =
					from p1 in db.Parent//subquery
					from p2 in subquery.Where(o => o.ParentID == p1.ParentID).DefaultIfEmpty()
					select new { p1, p2 };

			q3.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/928")]
		public void JoinGroupedSubqueryInSelectMany([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var subquery =
					from p in db.Parent
					where db.Child.Select(ch => ch.ParentID).Contains(p.ParentID)
					group p by p.ParentID into g
					select new { ParentID = g.Key, Sum = g.Sum(x => x.ParentID) };

			var q3 =
					from p1 in db.Parent//subquery
					from p2 in subquery.Where(o => o.ParentID == p1.ParentID)
					select new { p1, p2 };

			q3.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/928")]
		public void JoinGroupedSubqueryWithLeftJoinMethod([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var subquery =
					from p in db.Parent
					where db.Child.Select(ch => ch.ParentID).Contains(p.ParentID)
					group p by p.ParentID into g
					select new { ParentID = g.Key, Sum1 = g.Sum(x => x.ParentID) };

			var q3 =
					from p1 in db.Parent
					from p2 in subquery.LeftJoin(o => o.ParentID == p1.ParentID)
					select new { p1, p2 };

			q3.ToList();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/928")]
		public void GroupedSubqueryGroupJoinWithItself([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);
			var subquery =
					from p in db.Parent
					where db.Child.Select(ch => ch.ParentID).Contains(p.ParentID)
					group p by p.ParentID into g
					select new { ParentID = g.Key, Sum = g.Sum(x => x.ParentID) };

			var q3 =
					from p1 in subquery
					join p2 in subquery on p1.ParentID equals p2.ParentID into gp2
					from p2 in gp2.DefaultIfEmpty()
					select new { p1, p2 };

			q3.ToList();
		}
	}
}
