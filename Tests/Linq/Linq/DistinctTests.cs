using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Numerics;

using LinqToDB;
using LinqToDB.Interceptors;
using LinqToDB.Internal.Common;
using LinqToDB.Mapping;

using NUnit.Framework;

using Shouldly;

using Tests.Model;

namespace Tests.Linq
{
	[TestFixture]
	public class DistinctTests : TestBase
	{
		[Test]
		public void Distinct1([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from ch in Child select ch.ParentID).Distinct(),
				(from ch in db.Child select ch.ParentID).Distinct());
		}

		[Test]
		public void Distinct2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from p in Parent select p.Value1 ?? p.ParentID % 2).Distinct(),
				(from p in db.Parent select p.Value1 ?? p.ParentID % 2).Distinct());
		}

		[Test]
		public void Distinct3([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from p in Parent select new { Value = p.Value1 ?? p.ParentID % 2, p.Value1 }).Distinct(),
				(from p in db.Parent select new { Value = p.Value1 ?? p.ParentID % 2, p.Value1 }).Distinct());
		}

		[Test]
		public void Distinct4([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from p in Parent select new Parent { ParentID = p.Value1 ?? p.ParentID % 2, Value1 = p.Value1 }).Distinct(),
				(from p in db.Parent select new Parent { ParentID = p.Value1 ?? p.ParentID % 2, Value1 = p.Value1 }).Distinct());
		}

		[Test, QueryCacheTest]
		public void Distinct5([DataSources] string context, [Values(2, 3)] int id, [Values(0, 1)] int iteration)
		{
			using var db = GetDataContext(context);

			var query = (from p in db.Parent select new Parent { ParentID = p.Value1 ?? p.ParentID % 2, Value1 = id + 1 }).Distinct();

			AssertQuery(query);

			var cacheMissCount = query.GetCacheMissCount();

			var query2 = (from p in db.Parent select new Parent { ParentID = p.Value1 ?? p.ParentID % 2, Value1 = id + 1 }).Distinct();

			AssertQuery(query);

			query2.GetCacheMissCount().ShouldBe(cacheMissCount);
		}

		[Test, QueryCacheTest]
		public void Distinct6([DataSources] string context, [Values(2, 3)] int id, [Values(0, 1)] int iteration)
		{
			using var db = GetDataContext(context);

			var query = (from p in db.Parent select new Parent { ParentID = p.Value1 ?? p.ParentID + id % 2, Value1 = id + 1 }).Distinct();

			var cacheMissCount = query.GetCacheMissCount();

			AssertQuery(query);

			if (iteration > 0)
				query.GetCacheMissCount().ShouldBe(cacheMissCount);
		}

		[Test]
		public void DistinctCount([DataSources] string context)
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

			Assert.That(result.Distinct().Count(), Is.EqualTo(expected.Distinct().Count()));
		}

		[Test]
		public void DistinctMax([DataSources] string context)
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

			Assert.That(result.Distinct().Max(p => p.ParentID), Is.EqualTo(expected.Distinct().Max(p => p.ParentID)));
		}

		[Table]
		sealed class DistinctNullItem
		{
			[PrimaryKey] public int  Id      { get; set; }
			[Column]     public int  GroupId { get; set; }
			[Column]     public int? Value   { get; set; }
		}

		static readonly DistinctNullItem[] _distinctNullItems =
		[
			new() { Id = 1, GroupId = 1, Value = null },
			new() { Id = 2, GroupId = 1, Value = 1    },
			new() { Id = 3, GroupId = 1, Value = 1    },
		];

		[ActiveIssue(6165, Configurations = [TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllFirebird, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllAccessLibRed, TestProvName.AllInformix, TestProvName.AllSapHana, TestProvName.AllClickHouse, TestProvName.AllYdb],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "grouped Distinct().Count()",
			Details = "Grouped Distinct().Count() becomes COUNT(DISTINCT x), which skips NULL; measured on SQLite, PostgreSQL 18, MySqlConnector 8.0, Oracle 11 Managed, Firebird 5, SQL Server 2022, Sybase.Managed, DB2, DuckDB, ClickHouse.Driver, YDB; CI also: Access.LibRed, Informix.DB2, SapHana; SqlCe passes.")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6165")]
		// Native Access has no COUNT(DISTINCT): the grouped Distinct().Count() is not translated.
		public void DistinctCountCountsNullInGrouped([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_distinctNullItems);

			var topLevel = t
				.Select(o => o.Value)
				.Distinct()
				.Count();

			var grouped = t
				.GroupBy(o => o.GroupId)
				.Select(g => g
					.Select(x => x.Value)
					.Distinct()
					.Count())
				.Single();

			topLevel.ShouldBe(2);
			grouped.ShouldBe(2, "grouped Distinct().Count()");
		}

		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6165, Configurations = [TestProvName.AllSQLite, TestProvName.AllPostgreSQL, TestProvName.AllMySql, TestProvName.AllOracle, TestProvName.AllFirebird, TestProvName.AllSqlServer, TestProvName.AllSybase, TestProvName.AllDB2, TestProvName.AllDuckDB, TestProvName.AllAccessLibRed, TestProvName.AllInformix, TestProvName.AllSapHana],
			ErrorTypeName = "Shouldly.ShouldAssertException", ErrorMessage = "should be{0}2{1}but was",
			Details = "Correlated Distinct().Count() becomes COUNT(DISTINCT x), which skips NULL; SqlCe passes")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6165")]
		// Native Access has no COUNT(DISTINCT): the correlated Distinct().Count() is not translated.
		public void DistinctCountCountsNullInCorrelated([DataSources(TestProvName.AllNativeAccess)] string context)
		{
			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(_distinctNullItems);

			var correlated = t
				.Where(o => o.Id == 1)
				.Select(o => new
				{
					Cnt = t
						.Where(i => i.GroupId == o.GroupId)
						.Select(i => i.Value)
						.Distinct()
						.Count(),
				})
				.Single()
				.Cnt;

			correlated.ShouldBe(2);
		}

		sealed class DistinctClientItem
		{
			public int Id { get; set; }
			public int A  { get; set; }
		}

		static int DistinctClientMethod(int value) => value * 2;

		[ThrowsCannotBeConverted]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6226")]
		public void DistinctCountWithClientMethodProjection(
			// SQLite and SQL Server 2022: both were reported to count SELECT DISTINCT 1, no control
			[IncludeDataSources(true, TestProvName.AllSQLiteBase, TestProvName.AllSqlServer2022)] string context)
		{
			DistinctClientItem[] data =
			[
				new() { Id = 1, A = 1 },
				new() { Id = 2, A = 2 },
				new() { Id = 3, A = 3 },
			];

			using var db  = GetDataContext(context);
			using var tbl = db.CreateLocalTable(data);

			var count = tbl
				.Select(x => new { V = DistinctClientMethod(x.A) })
				.Distinct()
				.Count();

			count.ShouldBe(3);
		}

		sealed class DistinctLastDigitHolder
		{
			public DistinctLastDigitHolder(int value)
			{
				V = value % 10;
			}

			public int V { get; }

			public override bool Equals(object? obj) => obj is DistinctLastDigitHolder h && h.V == V;
			public override int  GetHashCode()       => V;
		}

		static int DistinctLastDigit(int v) => v % 10;

		[ThrowsCannotBeConverted]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6250")]
		public void DistinctOverClientSideComputedValue([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Child
				.Select(c => new { V = DistinctLastDigit(c.ChildID) })
				.Distinct()
				.ToList();

			var result = db.Child
				.Select(c => new { V = DistinctLastDigit(c.ChildID) })
				.Distinct()
				.ToList();

			result.Count.ShouldBe(expected.Count);
		}

		// A constructor parameter that no member holds is computed by the constructor, as a method computes its result.
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6250")]
		public void DistinctCountOverClientSideConstructedValue([DataSources] string context)
		{
			using var db = GetDataContext(context);

			Assert.That(
				() => db.Child
					.Select(c => new DistinctLastDigitHolder(c.ChildID))
					.Distinct()
					.Count(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("compute the value after Distinct()"));

			AssertNotConverted(
				() => db.Child
					.Select(c => new DistinctLastDigitHolder(c.ChildID))
					.Distinct()
					.ToList());

			var held = db.Child
				.Select(c => new { c.ChildID, Holder = new DistinctLastDigitHolder(c.ChildID) })
				.Distinct();

			AreEqual(
				Child
					.Select(c => new { c.ChildID, Holder = new DistinctLastDigitHolder(c.ChildID) })
					.Distinct(),
				held);

			held
				.Count()
				.ShouldBe(Child.Select(c => c.ChildID).Distinct().Count());

			// The rewrite the message names.
			db.Child
				.Select(c => c.ChildID)
				.Distinct()
				.AsEnumerable()
				.Select(id => new DistinctLastDigitHolder(id))
				.Distinct()
				.Count()
				.ShouldBe(Child.Select(c => new DistinctLastDigitHolder(c.ChildID)).Distinct().Count());
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[Test]
		public void TakeDistinct([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				(from ch in Child orderby ch.ParentID select ch.ParentID).Take(4).Distinct(),
				(from ch in db.Child orderby ch.ParentID select ch.ParentID).Take(4).Distinct());
		}

		[Test]
		public void DistinctOrderBy([DataSources] string context)
		{
			using var db = GetDataContext(context);
			AreEqual(
				   Child.Select(ch => ch.ParentID).Distinct().OrderBy(ch => ch),
				db.Child.Select(ch => ch.ParentID).Distinct().OrderBy(ch => ch));
		}

		[Test]
		public void DistinctOrderByNulls(
			[DataSources] string context,
			[Values(Sql.NullsPosition.First, Sql.NullsPosition.Last)] Sql.NullsPosition nulls,
			[Values] bool descending)
		{
			using var db = GetDataContext(context);

			// DISTINCT + NULLS: the emulation CASE key must stay valid under DISTINCT (sub-query wrapping where
			// the database requires ORDER BY items to appear in the select list).
			var distinct = db.Parent.Select(p => p.Value1).Distinct();

			var ordered = descending
				? distinct.OrderByDescending(x => x, nulls)
				: distinct.OrderBy          (x => x, nulls);

			AssertQuery(ordered.Take(3));
		}

		[Test]
		public void DistinctOrderByExpression([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.Select(ch => ch.MiddleName)
				.Distinct()
				.OrderBy(ch => ch ?? "-1");

			AssertQuery(query);
		}

		[Test]
		public void DistinctOrderByBoolean([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Types
				.Select(t => new { t.ID, t.BoolValue })
				.Distinct()
				.OrderBy(t => t.BoolValue)
				.ThenBy(t => t.ID);

			AssertQuery(query);
		}

		[Test]
		public void DistinctOrderByNullableBoolean([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Types2
				.Select(t => new { t.ID, t.BoolValue })
				.Distinct()
				.OrderBy(t => t.BoolValue)
				.ThenBy(t => t.ID);

			AssertQuery(query);
		}

		[Test]
		public void GroupByNullableBooleanOrderByKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Types2
				.GroupBy(t => t.BoolValue)
				.Select(g => new { g.Key, Count = g.Count() })
				.OrderBy(g => g.Key);

			AssertQuery(query);
		}

		[Test]
		public void ConcatOrderByBoolean([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Types
				.Select(t => new { t.ID, t.BoolValue })
				.Concat(db.Types.Where(t => t.ID > 5).Select(t => new { t.ID, t.BoolValue }))
				.OrderBy(t => t.BoolValue)
				.ThenBy(t => t.ID);

			AssertQuery(query);
		}

		[Test]
		public void GroupByBooleanOrderByKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Types
				.GroupBy(t => t.BoolValue)
				.Select(g => new { g.Key, Count = g.Count() })
				.OrderBy(g => g.Key);

			AssertQuery(query);
		}

		[Test]
		public void DistinctOrderByBooleanSequence([DataSources] string context, [Values] bool descending)
		{
			using var db = GetDataContext(context);

			var source = Types
				.Select(t => new { t.ID, t.BoolValue })
				.Distinct();

			var query = db.Types
				.Select(t => new { t.ID, t.BoolValue })
				.Distinct();

			var expected = (descending ? source.OrderByDescending(t => t.BoolValue) : source.OrderBy(t => t.BoolValue))
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray();

			var ordered = descending ? query.OrderByDescending(t => t.BoolValue) : query.OrderBy(t => t.BoolValue);

			ordered
				.ThenBy(t => t.ID)
				.Select(t => t.ID)
				.ToArray()
				.ShouldBe(expected);
		}

		// Access-only: under DISTINCT Jet and ACE read an outer-joined Yes/No column as False, not NULL; LibRed reads NULL.
		[Test]
		public void DistinctOrderByOuterJoinedBooleanKey([IncludeDataSources(true, TestProvName.AllAccess)] string context, [Values] bool descending)
		{
			using var db = GetDataContext(context);

			var unmatchedIsNull = context.IsAnyOf(TestProvName.AllAccessLibRed);

			var source =
				(
					from p in Parent
					join t in Types2 on p.ParentID + 8 equals t.ID into g
					from t in g.DefaultIfEmpty()
					select new { p.ParentID, BoolValue = unmatchedIsNull ? t?.BoolValue : (t?.BoolValue ?? false) }
				)
				.Distinct();

			var query =
				(
					from p in db.Parent
					join t in db.Types2 on p.ParentID + 8 equals t.ID into g
					from t in g.DefaultIfEmpty()
					select new { p.ParentID, BoolValue = t!.BoolValue }
				)
				.Distinct();

			var expected = (descending ? source.OrderByDescending(r => r.BoolValue) : source.OrderBy(r => r.BoolValue))
				.ThenBy(r => r.ParentID)
				.Select(r => (r.ParentID, r.BoolValue))
				.ToArray();

			var ordered = descending ? query.OrderByDescending(r => r.BoolValue) : query.OrderBy(r => r.BoolValue);

			ordered
				.ThenBy(r => r.ParentID)
				.ToArray()
				.Select(r => (r.ParentID, r.BoolValue))
				.ToArray()
				.ShouldBe(expected);
		}

		// Access-only: the other providers place NULL by their own DefaultNullsOrdering.
		[Test]
		public void DistinctOrderByNullableBooleanExpression([IncludeDataSources(true, TestProvName.AllAccess)] string context, [Values] bool descending)
		{
			using var db = GetDataContext(context);

			var source = Types2
				.Select(t => new { t.ID, Value = t.ID > 8 ? null : t.BoolValue })
				.Distinct();

			var query = db.Types2
				.Select(t => new { t.ID, Value = t.ID > 8 ? null : t.BoolValue })
				.Distinct();

			var expected = (descending ? source.OrderByDescending(r => r.Value) : source.OrderBy(r => r.Value))
				.ThenBy(r => r.ID)
				.Select(r => (r.ID, r.Value))
				.ToArray();

			var ordered = descending ? query.OrderByDescending(r => r.Value) : query.OrderBy(r => r.Value);

			ordered
				.ThenBy(r => r.ID)
				.ToArray()
				.Select(r => (r.ID, r.Value))
				.ToArray()
				.ShouldBe(expected);
		}

		// Access-only, pins a known Jet / ACE limitation: under DISTINCT a nullable key can only be flipped, not negated,
		// so NULL sorts after True instead of before False. LibRed accepts the negation and keeps the .NET order.
		[Test]
		public void DistinctOrderByNullableBooleanSubQueryColumn([IncludeDataSources(true, TestProvName.AllAccess)] string context, [Values] bool descending)
		{
			using var db = GetDataContext(context);

			var source = Types2
				.Select(t => new { t.ID, Value = t.ID > 8 ? null : t.BoolValue })
				.Distinct();

			var query = db.Types2
				.Select(t => new { t.ID, Value = t.ID > 8 ? null : t.BoolValue })
				.AsSubQuery()
				.Distinct();

			var flipOnly = !context.IsAnyOf(TestProvName.AllAccessLibRed);

			var expected = (flipOnly
					? descending
						? source
							.OrderBy(r => r.Value != null)
							.ThenByDescending(r => r.Value)
						: source
							.OrderBy(r => r.Value == null)
							.ThenBy(r => r.Value)
					: descending
						? source.OrderByDescending(r => r.Value)
						: source.OrderBy(r => r.Value))
				.ThenBy(r => r.ID)
				.Select(r => (r.ID, r.Value))
				.ToArray();

			var ordered = descending ? query.OrderByDescending(r => r.Value) : query.OrderBy(r => r.Value);

			ordered
				.ThenBy(r => r.ID)
				.ToArray()
				.Select(r => (r.ID, r.Value))
				.ToArray()
				.ShouldBe(expected);
		}

		[Test]
		public void OrderByExpressionDistinct([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Person
				.Select(p => new
				{
					p.MiddleName,
					LastName = p.LastName == "Pupkin" ? null : p.LastName
				})
				.OrderBy(x => x.LastName ?? "-1")
				.Distinct()
				.OrderByDescending(x => x.MiddleName ?? "-2")
				.Select(x => new
				{
					MiddleName = x.MiddleName ?? "",
					LastName = x.LastName ?? ""
				});

			AssertQuery(query);
		}

		[Test]
		public void DistinctJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);
			var q1 = GetTypes(context);
			var q2 = db.Types.Select(_ => new LinqDataTypes {ID = _.ID, SmallIntValue = _.SmallIntValue }).Distinct();

			AreEqual(
				from e in q1
				from p in q1.Where(_ => _.ID == e.ID).DefaultIfEmpty()
				select new { e.ID, p.SmallIntValue },
				from e in q2
				from p in q2.Where(_ => _.ID == e.ID).DefaultIfEmpty()
				select new { e.ID, p.SmallIntValue }
				);
		}

		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void AssociationAfterDistinct1([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.Distinct()
				.OrderBy(ch => ch.Parent!.Children.Count);

			AssertQuery(query);
		}

		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void AssociationAfterDistinct2([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.LoadWith(c => c.Parent!.Children) // for AssertQuery
				.Select(c => new { Child = c, Parent = c.Parent })
				.Distinct()
				.OrderBy(r => r.Parent!.Children.Count)
				.Select(r => new { r.Child, r.Parent, Count = r.Parent!.Children.Count });

			AssertQuery(query);
		}

		[Test]
		public void AssociationAfterDistinct3([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.LoadWith(c => c.Parent) // for AssertQuery
				.Distinct()
				.Select(ch => new { ch.ChildID, ch.ParentID, ParentValue = ch.Parent!.Value1 });

			AssertQuery(query);
		}

		[Test]
		public void AssociationAfterDistinctWithWhere([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.LoadWith(c => c.Parent) // for AssertQuery
				.Where(c => c.ChildID > 10)
				.Distinct()
				.OrderBy(ch => ch.Parent!.ParentID)
				.ThenBy(ch => ch.ChildID);

			AssertQuery(query);
		}

		[Test]
		public void AssociationAfterDistinctWithMultipleNavigations([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.GrandChild
				.LoadWith(gc => gc.Child!.Parent) // for AssertQuery
				.Distinct()
				.Select(gc => new { gc.GrandChildID, ParentID = gc.Child!.ParentID, GrandParentValue = gc.Child!.Parent!.Value1 })
				.OrderBy(x => x.GrandChildID);

			AssertQuery(query);
		}

		[Test]
		public void AssociationAfterDistinctWithFilter([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.LoadWith(c => c.Parent)
				.Distinct()
				.Where(ch => ch.Parent!.ParentID > 1)
				.OrderBy(ch => ch.ChildID);

			AssertQuery(query);
		}

		[Test]
		public void DistinctWithManyToOneAssociation([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.LoadWith(c => c.Parent) // for AssertQuery
				.Select(c => new { c.ChildID, c.Parent })
				.Distinct()
				.OrderBy(r => r.ChildID);

			AssertQuery(query);
		}

		[Test]
		public void DistinctBeforeLoadWith([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.Where(c => c.ParentID < 4)
				.Distinct()
				.LoadWith(c => c.Parent)
				.OrderBy(c => c.ChildID);

			AssertQuery(query);

			var result = query.ToList();

			result.ShouldNotBeEmpty();
			result.ShouldAllBe(c => c.Parent != null && c.Parent.ParentID == c.ParentID);

			// The loaded entity is joined to the distinct rows, its columns are not DISTINCT columns.
			query
				.EnumQueries()
				.Single(q => q.Select.IsDistinct)
				.Select.Columns.Count.ShouldBe(2);
		}

		[Test]
		public void DistinctBeforeLoadWithCollection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Parent
				.Distinct()
				.LoadWith(p => p.Children)
				.OrderBy(p => p.ParentID)
				.ToList();

			result.Count.ShouldBe(Parent.Count());
			result
				.Sum(p => p.Children.Count)
				.ShouldBe(Child.Count());
		}

		// A LoadWith after the Distinct is an explicit load, also where an implicit one is refused.
		[Test]
		public void DistinctBeforeLoadWithUnderExplicitLoading([DataSources] string context)
		{
			using var db = GetDataContext(context, o => o.UseImplicitCollectionLoading(ImplicitCollectionLoading.Throw));

			var parents = db.Parent
				.Distinct()
				.LoadWith(p => p.Children)
				.OrderBy(p => p.ParentID)
				.ToList();

			parents.Count.ShouldBe(Parent.Count());
			parents
				.Sum(p => p.Children.Count)
				.ShouldBe(Child.Count());

			var children = db.Child
				.Distinct()
				.LoadWith(c => c.Parent)
				.OrderBy(c => c.ChildID)
				.ToList();

			children.Count.ShouldBe(Child.Count());
			children.ShouldAllBe(c => c.Parent != null && c.Parent.ParentID == c.ParentID);
		}

		[Test]
		public void DistinctBeforeLoadWithFilterAndThenLoad([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var filtered = db.Parent
				.Distinct()
				.LoadWith(p => p.Children, q => q.Where(c => c.ChildID > 30))
				.OrderBy(p => p.ParentID)
				.ToList();

			var expectedFiltered = db.Parent
				.LoadWith(p => p.Children, q => q.Where(c => c.ChildID > 30))
				.OrderBy(p => p.ParentID)
				.ToList();

			filtered
				.Select(p => p.Children.Count)
				.ShouldBe(expectedFiltered.Select(p => p.Children.Count));

			filtered
				.SelectMany(p => p.Children)
				.ShouldAllBe(c => c.ChildID > 30);

			var nested = db.Parent
				.Distinct()
				.LoadWith(p => p.Children)
				.ThenLoad(c => c.GrandChildren)
				.OrderBy(p => p.ParentID)
				.ToList();

			var expectedNested = db.Parent
				.LoadWith(p => p.Children)
				.ThenLoad(c => c.GrandChildren)
				.OrderBy(p => p.ParentID)
				.ToList();

			nested
				.SelectMany(p => p.Children)
				.ShouldAllBe(c => c.GrandChildren != null);

			nested
				.Select(p => p.Children.Sum(c => c.GrandChildren.Count))
				.ShouldBe(expectedNested.Select(p => p.Children.Sum(c => c.GrandChildren.Count)));
		}

		sealed class EntityCounter : EntityServiceInterceptor
		{
			public int Count { get; private set; }

			public override object EntityCreated(EntityCreatedEventData eventData, object entity)
			{
				Count++;

				return base.EntityCreated(eventData, entity);
			}
		}

		// A distinct entity is still a row of its table for everything but the LoadWith applied to it.
		[Test]
		public void DistinctBeforeTypeCheck([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				db.ParentInheritance
					.Distinct()
					.Where(p => p is ParentInheritance1));

			var counter = new EntityCounter();

			using var counted = GetDataContext(context);

			counted.AddInterceptor(counter);

			var typed = counted.ParentInheritance
				.Distinct()
				.OfType<ParentInheritance1>()
				.ToList();

			typed.ShouldNotBeEmpty();
			counter.Count.ShouldBe(typed.Count);
		}

		[Table]
		sealed class DistinctDmlRow
		{
			[PrimaryKey] public int Id    { get; set; }
			[Column]     public int Value { get; set; }
		}

		[Test]
		public void DistinctBeforeDelete([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new DistinctDmlRow { Id = 1, Value = 1 },
				new DistinctDmlRow { Id = 2, Value = 2 },
				new DistinctDmlRow { Id = 3, Value = 3 },
			]);

			table
				.Where(x => x.Id == 3)
				.Distinct()
				.Delete();

			table
				.Distinct()
				.Where(x => x.Id == 2)
				.Delete();

			var rows = table.ToList();

			rows.Count.ShouldBe(1);
			rows[0].Id.ShouldBe(1);
		}

		// The update reads the DISTINCT sub-query. Access does not update through a join with a DISTINCT sub-query. YDB
		// would need it correlated.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllYdb], ErrorMessage = ErrorHelper.Error_Correlated_Subqueries)]
		[ThrowsForProvider("System.Data.Odbc.OdbcException", TestProvName.AllAccessOdbc, ErrorMessage = "Operation must use an updateable query")]
		[ThrowsForProvider("System.Data.OleDb.OleDbException", TestProvName.AllAccessOleDb, ErrorMessage = "Operation must use an updateable query")]
		[ActiveIssue(6641, Configuration = TestProvName.AllClickHouse, ErrorMessage = "Expected one of: token, Equals")]
		public void DistinctBeforeUpdate([DataSources] string context)
		{
			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(
			[
				new DistinctDmlRow { Id = 1, Value = 1 },
				new DistinctDmlRow { Id = 2, Value = 2 },
			]);

			table
				.Where(x => x.Id == 1)
				.Distinct()
				.Update(x => new DistinctDmlRow { Value = 10 });

			var rows = table
				.OrderBy(x => x.Id)
				.ToList();

			rows.Count.ShouldBe(2);
			rows[0].Value.ShouldBe(10);
			rows[1].Value.ShouldBe(2);
		}

		[Test]
		public void DistinctBeforeLoadWithNeedsKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.Select(c => new Child { ChildID = c.ChildID })
				.Distinct()
				.LoadWith(c => c.Parent);

			Assert.That(
				() => query.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("ParentID"));
		}

		[Test]
		[ThrowsRequiresCorrelatedSubquery(simple: true)]
		public void DistinctWithOneToManyAssociation([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.LoadWith(p => p.Children) // for AssertQuery
				.Select(p => new { p.ParentID, ChildCount = p.Children.Count })
				.Distinct()
				.OrderBy(r => r.ParentID);

			AssertQuery(query);
		}

		[Test]
		public void AssociationAfterDistinctWithGroupBy([DataSources(TestProvName.AllNativeAccess, TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.LoadWith(c => c.Parent) // for AssertQuery
				.Distinct()
				.GroupBy(ch => ch.Parent!.ParentID)
				.Select(g => new { ParentID = g.Key, Count = g.Count() })
				.OrderBy(r => r.ParentID);

			AssertQuery(query);
		}

		[Test]
		public void DistinctAfterAssociationProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.LoadWith(c => c.Parent) // for AssertQuery
				.Select(c => new { c.ChildID, ParentValue = c.Parent!.Value1 })
				.Distinct()
				.OrderBy(r => r.ChildID);

			AssertQuery(query);
		}

		[Test]
		public void MultipleDistinctWithAssociations([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query1 = db.Child
				.LoadWith(c => c.Parent) // for AssertQuery
				.Select(c => c.Parent!.ParentID)
				.Distinct();

			var query2 = db.Parent
				.Where(p => query1.Contains(p.ParentID))
				.Select(p => new { p.ParentID, p.Value1 })
				.Distinct()
				.OrderBy(r => r.ParentID);

			AssertQuery(query2);
		}

		[ThrowsRequiredOuterJoins(TestProvName.AllNativeAccess)]
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void DistinctWithAssociationInSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.LoadWith(p => p.Children) // for AssertQuery
				.Where(p => p.Children.Select(c => c.ChildID).Distinct().Count() > 0)
				.Select(p => new { p.ParentID, p.Value1 })
				.OrderBy(r => r.ParentID);

			AssertQuery(query);
		}

		// The correlated DISTINCT derived table is refused where the provider limits correlation depth,
		// and reaches the server on Sybase (#6166).
		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/6035")]
		public void DistinctCountOfAnonymousInCorrelatedSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Cnt = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => new { g.ChildID })
						.Distinct()
						.Count(x => x.ChildID != null),
				};

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[Test]
		public void DistinctCountWithPredicateInCorrelatedSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Anonymous = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => new { g.ChildID })
						.Distinct()
						.Count(x => x.ChildID > 20),
					Scalar = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => g.ChildID)
						.Distinct()
						.Count(x => x > 20),
				};

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[Test]
		public void DistinctCountAfterWhereInCorrelatedSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Anonymous = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => new { g.ChildID })
						.Distinct()
						.Where(x => x.ChildID > 20)
						.Count(),
					Scalar = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => g.ChildID)
						.Distinct()
						.Where(x => x > 20)
						.Count(),
				};

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[Test]
		public void DistinctCountOfMultiMemberAnonymousInCorrelatedSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Count = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => new { g.ChildID })
						.Distinct()
						.Count(),
					LongCount = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => new { g.ParentID, g.ChildID })
						.Distinct()
						.LongCount(),
				};

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[Test]
		public void DistinctSumAfterWhereInCorrelatedSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Sum = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => g.ChildID ?? 0)
						.Distinct()
						.Where(x => x > 20)
						.Sum(),
				};

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[Test]
		public void DistinctCountInCorrelatedPredicate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				where db.GrandChild
					.Where(g => g.ParentID == p.ParentID)
					.Select(g => new { g.ChildID })
					.Distinct()
					.Count(x => x.ChildID > 20) > 2
				orderby p.ParentID
				select p.ParentID;

			AssertQuery(query, EqualityComparer<int>.Default);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[Test]
		public void DistinctCountOverAssociation([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent.LoadWith(p => p.Children) // for AssertQuery
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Anonymous = p.Children
						.Select(c => new { c.ChildID })
						.Distinct()
						.Count(),
					WithPredicate = p.Children
						.Select(c => c.ChildID)
						.Distinct()
						.Count(x => x > 20),
					AfterWhere = p.Children
						.Select(c => c.ChildID)
						.Distinct()
						.Where(x => x > 20)
						.Count(),
					OfMethodCall = p.Children
						.Select(c => Math.Abs(c.ChildID % 3))
						.Distinct()
						.Count(),
					OfAnonymousMethodCall = p.Children
						.Select(c => new { V = Math.Abs(c.ChildID % 3) })
						.Distinct()
						.Count(),
				};

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[ActiveIssue(6175, Configuration = TestProvName.AllOracle12, ErrorMessage = "<> { Key = 1, Anonymous = 8, Entity = 22 }")]
		[Test]
		public void DistinctCountOfAnonymousInGroup([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from g in db.GrandChild
				group g by g.ParentID into grp
				orderby grp.Key
				select new
				{
					grp.Key,
					Anonymous = grp
						.Select(x => new { x.ChildID })
						.Distinct()
						.Count(),
					Entity = grp
						.Distinct()
						.Count(),
				};

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[ActiveIssue(6175, Configuration = TestProvName.AllOracle12, ErrorMessage = "Expected: property Count equal to 1")]
		[Test]
		public void DistinctCountOfAnonymousInHaving([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from g in db.GrandChild
				group g by g.ParentID into grp
				where grp
					.Select(x => new { x.ChildID })
					.Distinct()
					.Count() > 2
				orderby grp.Key
				select grp.Key;

			AssertQuery(query, EqualityComparer<int?>.Default);
		}

		// Grouped: a non-outermost Distinct keeps the eager-load fallback, so providers that refuse
		// the correlated derived table still answer it; native Access refuses the grouped form either way.
		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess)]
		[Test]
		public void DistinctCountAfterWhereInGroup([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from g in db.GrandChild
				group g by g.ParentID into grp
				orderby grp.Key
				select new
				{
					grp.Key,
					Scalar = grp
						.Select(x => x.ChildID)
						.Distinct()
						.Where(x => x > 20)
						.Count(),
					Anonymous = grp
						.Select(x => new { x.ChildID })
						.Distinct()
						.Where(x => x.ChildID > 20)
						.Count(),
				};

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6173, Configuration = TestProvName.AllPostgreSQL93Minus, ErrorMessage = "syntax error at or near")]
		[Test]
		public void DistinctStringJoinAfterWhereInCorrelatedSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Ids = string.Join(
						",",
						db.Child
							.Where(c => c.ParentID == p.ParentID)
							.Select(c => c.ChildID.ToString())
							.Distinct()
							.Where(x => x != "11")),
				};

			var expected =
				from p in Parent
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Ids = Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => c.ChildID.ToString())
						.Distinct()
						.Where(x => x != "11")
						.OrderBy(x => x)
						.ToArray(),
				};

			// SQL gives no order for the joined values; compare them sorted.
			var actual =
				from r in query.ToList()
				select new
				{
					r.ParentID,
					Ids = (r.Ids ?? "")
						.Split(',')
						.Where(x => x.Length > 0)
						.OrderBy(x => x)
						.ToArray(),
				};

			actual
				.Select(r => r.ParentID + ":" + string.Join(",", r.Ids))
				.ShouldBe(expected.Select(r => r.ParentID + ":" + string.Join(",", r.Ids)));
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess)]
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void DistinctCountOfScalarInCorrelatedSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Cnt = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => g.ChildID)
						.Distinct()
						.Count(),
				};

			AssertQuery(query);
		}

		[ThrowsCannotBeConverted(TestProvName.AllNativeAccess, TestProvName.AllOracle11, TestProvName.AllMySql57, TestProvName.AllMariaDB, TestProvName.AllDB2)]
		[ThrowsRequiresCorrelatedSubquery]
		[ActiveIssue(6166, Configuration = TestProvName.AllSybase, ErrorMessage = "does not match with a table name or alias name")]
		[Test]
		public void DistinctCountWithNullsInCorrelatedSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query =
				from p in db.Parent
				orderby p.ParentID
				select new
				{
					p.ParentID,
					Anonymous = db.Parent
						.Where(x => x.ParentID <= p.ParentID)
						.Select(x => new { x.Value1 })
						.Distinct()
						.Count(),
					AfterWhere = db.Parent
						.Where(x => x.ParentID <= p.ParentID)
						.Select(x => x.Value1)
						.Distinct()
						.Where(v => v != 1)
						.Count(),
				};

			AssertQuery(query);
		}

		static int LastDigit(int? value) => value.GetValueOrDefault() % 10;

		static string Label(int value) => "#" + value;

		static string Label(int first, int second) => first + "#" + second;

		static string Label(Child child) => child.ParentID + "#" + child.ChildID;

		static void AssertNotConverted(Func<object?> query)
		{
			Assert.That(
				() => query(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("could not be converted to SQL"));
		}

		// DISTINCT over the columns a client-side value reads is not DISTINCT over the value, so the query is refused.
		[Test]
		public void DistinctOfClientValue([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(
				() => db.Child
					.Select(c => LastDigit(c.ChildID))
					.Distinct()
					.ToList());

			Assert.That(
				() => db.Child
					.Select(c => LastDigit(c.ChildID))
					.Distinct()
					.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("compute the value after Distinct()"));

			AssertNotConverted(
				() => db.Child
					.Select(c => new { V = LastDigit(c.ChildID) })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, Name = Label(c.ChildID) })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { Name = Label(c.ChildID % 3) })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, Name = Label(c.ParentID, c.ChildID) })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => Label(c))
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => LastDigit(c.Parent!.Value1))
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, Name = Label(c.ChildID) })
					.Select(x => new { x.ParentID, x.Name })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, Name = Label(c.ChildID) })
					.Take(100)
					.Distinct()
					.ToList());

			// The value is refused even where a later Select drops it: it has already decided which rows are distinct.
			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, Name = Label(c.ChildID) })
					.Distinct()
					.Select(x => x.ParentID)
					.ToList());
		}

		[Test]
		public void DistinctOfClientValueUnderAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(
				() => db.Child
					.Select(c => LastDigit(c.ChildID))
					.Distinct()
					.Count());

			AssertNotConverted(
				() => db.Child
					.Select(c => LastDigit(c.ChildID))
					.Distinct()
					.Take(100)
					.Count());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, Name = Label(c.ChildID) })
					.Distinct()
					.Count());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, Name = Label(c.ChildID) })
					.Distinct()
					.Max(x => x.ParentID));

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, Name = Label(c.ChildID) })
					.Distinct()
					.Sum(x => x.ParentID));
		}

		// Loading the rows and computing on the client is not offered in place of the refusal.
		[Test]
		public void DistinctOfClientValueInSubquery([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var correlated =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Count = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => LastDigit(g.GrandChildID))
						.Distinct()
						.Count(),
				};

			AssertNotConverted(() => correlated.ToList());

			var correlatedWithMember =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Count = db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { c.ParentID, Name = Label(c.ChildID) })
						.Distinct()
						.Count(),
				};

			AssertNotConverted(() => correlatedWithMember.ToList());

			var grouped =
				from g in db.GrandChild
				group g by g.ParentID into grp
				select new
				{
					grp.Key,
					Count = grp
						.Select(x => new { V = LastDigit(x.GrandChildID) })
						.Distinct()
						.Count(),
				};

			AssertNotConverted(() => grouped.ToList());

			var association =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Count = p.Children
						.Select(c => Label(c.ChildID % 3))
						.Distinct()
						.Count(),
				};

			AssertNotConverted(() => association.ToList());
		}

		// An argument without an SQL form stays on the client with the call that takes it.
		[Test]
		public void ClientValueWithClientOnlyArgument([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var culture = CultureInfo.InvariantCulture;

			AssertQuery(
				db.Child
					.Select(c => new { V = c.ChildID.ToString("D5", culture) })
					.Concat(
						db.Child
							.Select(c => new { V = c.ChildID.ToString("D5", culture) })));

			AssertNotConverted(
				() => db.Child
					.Select(c => new { V = c.ChildID.ToString("D5", CultureInfo.InvariantCulture) })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { V = string.Format(culture, "{0:D5}", c.ChildID) })
					.Distinct()
					.ToList());
		}

		// A client-side value that reads only what the row already holds cannot make two rows equal or different.
		[Test]
		public void DistinctOfClientValueOverRowColumns([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				db.Child
					.Select(c => new { c.ChildID, N = LastDigit(c.ChildID) })
					.Distinct());

			AssertQuery(
				db.Child
					.Select(c => new { c.ChildID, Name = Label(c.ChildID) })
					.OrderBy(x => x.ChildID)
					.Distinct());

			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, c.ChildID, Name = Label(c.ParentID, c.ChildID) })
					.Distinct());

			// ParentID repeats, so these rows have duplicates to remove.
			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, N = LastDigit(c.ParentID) })
					.Distinct());

			var parentCount = Child
				.Select(c => c.ParentID)
				.Distinct()
				.Count();

			db.Child
				.Select(c => new { c.ParentID, N = LastDigit(c.ParentID) })
				.Distinct()
				.ToList()
				.Count
				.ShouldBe(parentCount);

			db.Child
				.Select(c => new { c.ParentID, Name = Label(c.ParentID) })
				.Distinct()
				.Count()
				.ShouldBe(parentCount);

			db.Child
				.Select(c => new { c, N = LastDigit(c.ChildID) })
				.Distinct()
				.ToList()
				.Count
				.ShouldBe(Child.Count());

			db.Child
				.Select(c => new { c.ChildID, N = LastDigit(c.ChildID) })
				.Distinct()
				.Count()
				.ShouldBe(Child.Count());

			db.Child
				.Select(c => new { c, Name = Label(c) })
				.Distinct()
				.Count()
				.ShouldBe(Child.Count());

			db.Child
				.Select(c => new { c.ChildID, Name = Label(c.ChildID) })
				.Distinct()
				.Where(x => x.ChildID > 20)
				.Count()
				.ShouldBe(Child.Count(c => c.ChildID > 20));

			db.Child
				.Select(c => new { c.ChildID, Name = Label(c.ChildID) })
				.Distinct()
				.Max(x => x.ChildID)
				.ShouldBe(Child.Max(c => c.ChildID));
		}

		static string[] DigitRows<T>(IEnumerable<T> rows, Func<T, int?> key, Func<T, IEnumerable<int>> digits)
		{
			return rows
				.OrderBy(key)
				.Select(r => key(r) + ":" + string.Join(",", digits(r).OrderBy(d => d)))
				.ToArray();
		}

		// A Distinct that ends in a list is loaded and compared on the client.
		[Test]
		public void DistinctOfClientValueInList([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var correlated =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Digits = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => LastDigit(g.GrandChildID))
						.Distinct()
						.ToList(),
				};

			var expectedCorrelated =
				from p in Parent
				select new
				{
					p.ParentID,
					Digits = GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => LastDigit(g.GrandChildID))
						.Distinct()
						.ToList(),
				};

			DigitRows(correlated.ToList(), r => r.ParentID, r => r.Digits)
				.ShouldBe(DigitRows(expectedCorrelated, r => r.ParentID, r => r.Digits));

			var onClient =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Digits = db.GrandChild
						.Where(g => g.ParentID == p.ParentID)
						.Select(g => LastDigit(g.GrandChildID))
						.AsEnumerable()
						.Distinct()
						.ToList(),
				};

			DigitRows(onClient.ToList(), r => r.ParentID, r => r.Digits)
				.ShouldBe(DigitRows(expectedCorrelated, r => r.ParentID, r => r.Digits));

			var association =
				from p in db.Parent
				select new
				{
					p.ParentID,
					Digits = p.GrandChildren
						.Select(g => LastDigit(g.GrandChildID))
						.Distinct()
						.ToList(),
				};

			DigitRows(association.ToList(), r => r.ParentID, r => r.Digits)
				.ShouldBe(DigitRows(expectedCorrelated, r => r.ParentID, r => r.Digits));

			var grouped =
				from g in db.GrandChild
				group g by g.ParentID into grp
				select new
				{
					grp.Key,
					Digits = grp
						.Select(x => LastDigit(x.GrandChildID))
						.Distinct()
						.ToList(),
				};

			var expectedGrouped =
				from g in GrandChild
				group g by g.ParentID into grp
				select new
				{
					grp.Key,
					Digits = grp
						.Select(x => LastDigit(x.GrandChildID))
						.Distinct()
						.ToList(),
				};

			DigitRows(grouped.ToList(), r => r.Key, r => r.Digits)
				.ShouldBe(DigitRows(expectedGrouped, r => r.Key, r => r.Digits));
		}

		static bool IsOdd(int value) => value % 2 != 0;

		// The test of a conditional decides the value as much as its branches do.
		[Test]
		public void DistinctOfClientValueInCondition([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(
				() => db.Child
					.Select(c => IsOdd(c.ChildID) ? 1 : 2)
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => IsOdd(c.ChildID) ? 1 : 2)
					.Distinct()
					.Count());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { V = IsOdd(c.ChildID) ? c.ParentID : 0 })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { V = IsOdd(c.ChildID) ? c.ParentID : 0 })
					.Distinct()
					.Count());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { V = IsOdd(c.ChildID) ? new { c.ParentID } : null })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { V = !IsOdd(c.ChildID) ? 1 : 2 })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { V = IsOdd(c.ParentID) && IsOdd(c.ChildID) ? 1 : 2 })
					.Distinct()
					.ToList());

			// The row holds what the call reads, and not the column it is compared with.
			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ChildID, V = c.ParentID == LastDigit(c.ChildID) ? 1 : 2 })
					.Distinct()
					.ToList());
		}

		// A column of a branch is refused under a test left to the client even where both branches read it.
		[Test]
		public void DistinctOfBranchColumnUnderClientTest([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, V = IsOdd(c.ParentID) ? new { c.ChildID, Kind = "odd" } : new { c.ChildID, Kind = "even" } })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, V = IsOdd(c.ParentID) ? c.ChildID : c.ChildID + 1 })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Parent
					.Select(p => new { p.Value1, K = IsOdd(p.Value1 ?? 0) ? p.Children.ToList() : new List<Child>() })
					.Distinct()
					.ToList());
		}

		static int? NullIfOdd(int value) => IsOdd(value) ? null : value;

		// A value of the client on the left of ?? decides which side a row takes, as the test of a conditional does.
		[Test]
		public void DistinctOfClientValueCoalescedWithColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, V = NullIfOdd(c.ParentID) ?? c.ChildID })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, V = NullIfOdd(c.ParentID) ?? c.ChildID })
					.Distinct()
					.Count());

			// The row holds the column the right side reads.
			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, V = NullIfOdd(c.ParentID) ?? -c.ParentID })
					.Distinct());

			// A column on the left is compared by the DISTINCT as it is.
			AssertQuery(
				db.Parent
					.Select(p => new { p.ParentID, V = p.Value1 ?? Twice(p.ParentID) })
					.Distinct());
		}

		// A test left to the client that reads only what the row holds cannot make two rows equal or different.
		[Test]
		public void DistinctOfClientConditionOverRowColumns([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var local = 5;

			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, V = IsOdd(c.ParentID) ? 1 : 2 })
					.Distinct());

			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, V = !IsOdd(c.ParentID) ? 1 : 2 })
					.Distinct());

			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, V = IsOdd(c.ParentID) || LastDigit(c.ParentID) == 4 ? 1 : 2 })
					.Distinct());

			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, V = c.ParentID == LastDigit(c.ParentID) ? 1 : 2 })
					.Distinct());

			// A value that reads no column is the same for every row.
			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, Name = Label(local) })
					.Distinct());

			var parentCount = Child
				.Select(c => c.ParentID)
				.Distinct()
				.Count();

			db.Child
				.Select(c => new { c.ParentID, V = IsOdd(c.ParentID) ? 1 : 2 })
				.Distinct()
				.Count()
				.ShouldBe(parentCount);
		}

		// Put together with a client-side test, a column the row does not hold makes rows with the same value different.
		[Test]
		public void DistinctOfClientConditionOverOutsideColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(() => db.Child
				.Select(c => new { c.ParentID, V = c.ChildID > 42 && IsOdd(c.ParentID) ? 1 : 2 })
				.Distinct()
				.ToList());

			AssertNotConverted(() => db.Child
				.Select(c => new { c.ParentID, V = IsOdd(c.ParentID) || c.ChildID > 32 ? 1 : 2 })
				.Distinct()
				.Count());

			AssertNotConverted(() =>
				(
					from p in db.Parent
					from c in db.Child
						.Where(c => c.ParentID == p.ParentID && c.ChildID > 30)
						.DefaultIfEmpty()
					select new { p.Value1, V = c != null && IsOdd(p.Value1 ?? 0) ? 1 : 2 }
				)
				.Distinct()
				.Count());

			// So does such a column in a branch that a client-side test chooses.
			AssertNotConverted(() => db.Child
				.Select(c => new { c.ParentID, V = IsOdd(c.ParentID) ? 0 : c.ChildID })
				.Distinct()
				.ToList());

			AssertNotConverted(() => db.Child
				.Select(c => new { c.ParentID, V = IsOdd(c.ParentID) ? (int?)null : c.ChildID })
				.Distinct()
				.Count());

			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, V = c.ParentID > 3 && IsOdd(c.ParentID) ? 1 : 2 })
					.Distinct());

			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, V = IsOdd(c.ParentID) ? 0 : c.ParentID })
					.Distinct());

			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, V = c.ParentID > 2 ? 0 : c.ChildID })
					.Distinct());
		}

		// Distinct does not change whether a row exists, so Any and All do not need its row.
		[Test]
		public void DistinctOfClientValueUnderAnyAll([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.Child
				.Select(c => new { c.ParentID, N = Twice(c.ChildID) })
				.Distinct()
				.Any()
				.ShouldBeTrue();

			db.Child
				.Select(c => new { c.ParentID, N = Twice(c.ChildID) })
				.Distinct()
				.Any(x => x.ParentID > 3)
				.ShouldBe(Child.Any(c => c.ParentID > 3));

			db.Child
				.Select(c => new { c.ParentID, N = Twice(c.ChildID) })
				.Distinct()
				.All(x => x.ParentID > 0)
				.ShouldBe(Child.All(c => c.ParentID > 0));

			db.Child
				.Select(c => new { c.ParentID, N = Twice(c.ChildID) })
				.Distinct()
				.Any(x => x.ParentID > 1000)
				.ShouldBeFalse();
		}

		// A value computed with a parameter of a compiled query is one DISTINCT column, as it is with a captured variable.
		[Test]
		public void DistinctOfValueOverCompiledParameter([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var scalar = CompiledQuery.Compile((ITestDataContext dc, int divisor) => dc.Child
				.Select(c => c.ChildID % divisor)
				.Distinct());

			scalar(db, 10)
				.ToList()
				.OrderBy(x => x)
				.ShouldBe(Child.Select(c => c.ChildID % 10).Distinct().OrderBy(x => x));

			// The value is the call's, not the first call's.
			scalar(db, 3)
				.ToList()
				.OrderBy(x => x)
				.ShouldBe(Child.Select(c => c.ChildID % 3).Distinct().OrderBy(x => x));

			var row = CompiledQuery.Compile((ITestDataContext dc, int divisor) => dc.Child
				.Select(c => new { K = c.ChildID % divisor })
				.Distinct());

			row(db, 10)
				.ToList()
				.OrderBy(x => x.K)
				.ShouldBe(Child.Select(c => new { K = c.ChildID % 10 }).Distinct().OrderBy(x => x.K));

			row(db, 3)
				.ToList()
				.OrderBy(x => x.K)
				.ShouldBe(Child.Select(c => new { K = c.ChildID % 3 }).Distinct().OrderBy(x => x.K));
		}

		sealed record Bucket(int Value);

		static Bucket ToBucket(int id) => new(id % 3);

		// A method that returns an object computes it as any other method does. It is read as a constructor only when
		// each of its arguments is a member of that object.
		[Test]
		public void DistinctOfFactoryMethod([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(
				() => db.Child
					.Select(c => ToBucket(c.ChildID))
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => ToBucket(c.ChildID))
					.Distinct()
					.Count());

			AssertQuery(
				db.Child
					.Select(c => Tuple.Create(c.ParentID, c.ChildID % 2))
					.Distinct());

			AssertQuery(
				db.Child
					.Select(c => ValueTuple.Create(c.ParentID, c.ChildID % 2))
					.Distinct());
		}

#if !NETFRAMEWORK
		[Test]
		public void DistinctOfKeyValuePairFactoryMethod([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				db.Child
					.Select(c => KeyValuePair.Create(c.ParentID, c.ChildID % 2))
					.Distinct());
		}
#endif

		// The constructor of a scalar type is a call like any other: it is not a row of its arguments.
		[Test]
		public void DistinctOfScalarConstructor([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(
				() => db.Child
					.Select(c => new TimeSpan(c.ChildID % 3, 0, 0))
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Child
					.Select(c => new { c.ParentID, Time = new TimeSpan(c.ChildID % 3, 0, 0) })
					.Distinct()
					.ToList());

			AssertQuery(
				db.Child
					.Select(c => new { c.ChildID, Time = new TimeSpan(c.ChildID, 0, 0) })
					.Distinct());
		}

		sealed record DistinctTag(string Text)
		{
			public int Length => Text.Length;
		}

		sealed class DistinctTagRow
		{
			public int          Id  { get; set; }
			public DistinctTag? Tag { get; set; }
		}

		static MappingSchema TagMappingSchema()
		{
			var ms = new MappingSchema();

			new FluentMappingBuilder(ms)
				.Entity<DistinctTagRow>()
				.Property(e => e.Id)
				.IsPrimaryKey()
				.Property(e => e.Tag)
				.HasDataType(DataType.VarChar)
				.HasLength(20)
				.HasConversion(v => v!.Text, v => new DistinctTag(v))
				.Build();

			return ms;
		}

		// A member of a converted column is read on the client from a column the row holds.
		[Test]
		public void DistinctOfConvertedColumnMember([DataSources] string context)
		{
			using var db    = GetDataContext(context, TagMappingSchema());
			using var table = db.CreateLocalTable(
			[
				new DistinctTagRow { Id = 1, Tag = new("one")   },
				new DistinctTagRow { Id = 2, Tag = new("one")   },
				new DistinctTagRow { Id = 3, Tag = new("three") },
			]);

			var rows = table
				.Select(x => new { x.Tag, x.Tag!.Length })
				.Distinct()
				.ToList()
				.OrderBy(x => x.Length)
				.ToList();

			rows.Count.ShouldBe(2);
			rows[0].ShouldBe(new { Tag = (DistinctTag?)new DistinctTag("one"),   Length = 3 });
			rows[1].ShouldBe(new { Tag = (DistinctTag?)new DistinctTag("three"), Length = 5 });

			table
				.Select(x => new { x.Tag, x.Tag!.Length })
				.Distinct()
				.Count()
				.ShouldBe(2);

			AssertNotConverted(
				() => table
					.Select(x => x.Tag!.Length)
					.Distinct()
					.ToList());
		}

		// A correlated aggregate is a column of the row, with or without the check materialization puts around it.
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void DistinctOfCorrelatedAggregate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				db.Parent
					.LoadWith(p => p.Children) // for AssertQuery
					.Where(p => p.Children.Any())
					.Select(p => new { p.ParentID, Max = p.Children.Max(c => c.ChildID) })
					.Distinct());

			AssertQuery(
				db.Parent
					.LoadWith(p => p.Children) // for AssertQuery
					.Where(p => p.Children.Any())
					.Select(p => new { p.ParentID, Min = p.Children.Min(c => c.ChildID) })
					.Distinct());

			AssertQuery(
				db.Parent
					.LoadWith(p => p.Children) // for AssertQuery
					.Where(p => p.Children.Any())
					.Select(p => new { p.ParentID, Average = p.Children.Average(c => (double)c.ChildID) })
					.Distinct());

			AssertQuery(
				db.Parent
					.LoadWith(p => p.Children) // for AssertQuery
					.Where(p => p.Children.Any())
					.Select(p => new Child { ParentID = p.ParentID, ChildID = p.Children.Max(c => c.ChildID) })
					.Distinct());

			db.Parent
				.Where(p => p.Children.Any())
				.Select(p => new { p.ParentID, Max = p.Children.Max(c => c.ChildID) })
				.Distinct()
				.Count()
				.ShouldBe(
					Child
						.Select(c => c.ParentID)
						.Distinct()
						.Count());

			db.Parent
				.Where(p => p.Children.Any())
				.Select(p => new Child { ParentID = p.ParentID, ChildID = p.Children.Min(c => c.ChildID) })
				.Distinct()
				.Count()
				.ShouldBe(
					Child
						.Select(c => c.ParentID)
						.Distinct()
						.Count());
		}

		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void DistinctCountOfCorrelatedAggregateSelectsItOnce([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			db.Child
				.Select(c => new { c.ParentID, N = c.Parent!.Children.Count() })
				.Distinct()
				.Count()
				.ShouldBe(
					Child
						.Select(c => c.ParentID)
						.Distinct()
						.Count());

			// The outer COUNT, the DISTINCT and the correlated sub-query.
			var sql = db.LastQuery!;

			var selects = sql.Split(["SELECT"], StringSplitOptions.None).Length - 1;

			selects.ShouldBe(3, sql);
		}

		// A distinct entity is still compared by its key.
		[Test]
		public void DistinctEntityComparedByKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// In memory the entities are compared by reference, so the expected rows are joined by the key.
			AreEqual(
				from pt in Patient
				join pr in Person on pt.PersonID equals pr.ID
				select new { pt.PersonID, pr.FirstName },
				from pt in db.Patient
				join pr in db.Person.Distinct() on pt.Person equals pr
				select new { pt.PersonID, pr.FirstName });

			AreEqual(
				Patient
					.Where(pt => Person.Any(pr => pr.ID == pt.PersonID))
					.Select(pt => new { pt.PersonID, pt.Diagnosis }),
				db.Patient
					.Where(pt => db.Person.Distinct().Contains(pt.Person))
					.Select(pt => new { pt.PersonID, pt.Diagnosis }));
		}

		// The groups count the distinct rows, not the rows the DISTINCT was taken from.
		[Test]
		public void DistinctThenGroupByWithHaving([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				db.Child
					.Select(c => c.ParentID)
					.Distinct()
					.GroupBy(x => x)
					.Where(g => g.Count() == 1)
					.Select(g => g.Key));

			AssertQuery(
				db.Child
					.Select(c => new { c.ParentID, N = c.ParentID + 1 })
					.Distinct()
					.GroupBy(x => x.ParentID)
					.Where(g => g.Count() == 1)
					.Select(g => g.Key));
		}

		// A wrapper that only passes a part of the row on is read through.
		[Test]
		public void DistinctOfWrappedRowParts([DataSources] string context)
		{
			using var db = GetDataContext(context);

			// The rows are compared as rows of the table, whichever type each is read as.
			db.ParentInheritance
				.Select(p => new { D = p as ParentInheritance1 })
				.Distinct()
				.ToList()
				.Count
				.ShouldBe(ParentInheritance.Count());

			db.ParentInheritance
				.Select(p => new { D = p as ParentInheritance1 })
				.Distinct()
				.Count()
				.ShouldBe(ParentInheritance.Count());

			AssertQuery(
				db.Child
					.Select(c => new { A = c.ParentID as int? })
					.Distinct());

			db.Child
				.Select(c => new { A = c.ParentID as int? })
				.Distinct()
				.Count()
				.ShouldBe(
					Child
						.Select(c => c.ParentID)
						.Distinct()
						.Count());

			var coalesce =
				from p in db.Parent
				from c in db.Child
					.Where(c => c.ParentID == p.ParentID && c.ChildID > 20)
					.DefaultIfEmpty()
				select new { A = c ?? new Child { ChildID = -1 } };

			var expectedCoalesce =
				from p in Parent
				from c in Child
					.Where(c => c.ParentID == p.ParentID && c.ChildID > 20)
					.DefaultIfEmpty()
				select new { A = c ?? new Child { ChildID = -1 } };

			var expectedIds = expectedCoalesce
				.Select(x => x.A.ChildID)
				.Distinct()
				.OrderBy(id => id)
				.ToArray();

			coalesce
				.Distinct()
				.ToList()
				.Select(x => x.A.ChildID)
				.OrderBy(id => id)
				.ShouldBe(expectedIds);

			coalesce
				.Distinct()
				.Count()
				.ShouldBe(expectedIds.Length);

			using var throwing = GetDataContext(context, o => o.UseImplicitCollectionLoading(ImplicitCollectionLoading.Throw));

			var loaded = throwing.Child
				.LoadWith(c => c.Parent)
				.Distinct()
				.ToList();

			loaded.Count.ShouldBe(Child.Count());
			loaded.ShouldAllBe(c => c.Parent != null);
		}

		// An array or a list has no value equality in .NET, so there is no LINQ to Objects result to compare with. In SQL
		// its row is its elements, and a comparison among them is a column as it is anywhere else.
		[Test]
		public void DistinctOfComparisonInCollection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				db.Child
					.Select(c => new { IsOne = c.ParentID == 1 })
					.Distinct());

			db.Child
				.Select(c => new object[] { c.ParentID == 1 })
				.Distinct()
				.ToList()
				.Count
				.ShouldBe(2);

			db.Child
				.Select(c => new object[] { c.ParentID == 1 })
				.Distinct()
				.Count()
				.ShouldBe(2);

			db.Child
				.Select(c => new List<bool> { c.ParentID == 1 })
				.Distinct()
				.ToList()
				.Count
				.ShouldBe(2);

			db.Child
				.Select(c => new List<bool> { c.ParentID == 1 })
				.Distinct()
				.Count()
				.ShouldBe(2);
		}

		class ValueHolder
		{
			public int? V { get; set; }
		}

		sealed class FirstHolder : ValueHolder;

		sealed class SecondHolder : ValueHolder;

		[Test]
		public void DistinctOfConcatenatedSubtypes([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var first = db.Parent
				.Select(p => new { Id = (int?)p.ParentID, D = (ValueHolder)new FirstHolder { V = p.Value1 } });

			var second = db.Parent
				.Select(p => new { Id = (int?)null, D = (ValueHolder)new SecondHolder { V = p.Value1 } });

			var expected = 2 * Parent
				.Select(p => p.Value1)
				.Distinct()
				.Count();

			first
				.Concat(second)
				.Select(r => r.D)
				.Distinct()
				.ToList()
				.Count
				.ShouldBe(expected);
		}

		[Test]
		public void DistinctOfScalarComparison([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				db.Child
					.Select(c => c.ParentID == 1)
					.Distinct(),
				EqualityComparer<bool>.Default);

			AssertQuery(
				db.Child
					.Select(c => c.ParentID != 1)
					.Distinct(),
				EqualityComparer<bool>.Default);

			AssertQuery(
				db.Parent
					.Select(p => p.Value1 == null)
					.Distinct(),
				EqualityComparer<bool>.Default);

			db.Child
				.Select(c => c.ParentID == 1)
				.Distinct()
				.Count()
				.ShouldBe(2);
		}

		// The row holds the predicate. Its other operand reads no column and is not told apart by the row, but SQL needs it.
		[Test]
		public void DistinctOfStringPredicate([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var letter = "o";

			AssertQuery(
				db.Person
					.Select(p => new { X = p.FirstName.Contains(letter) })
					.Distinct());

			AssertQuery(
				db.Person
					.Select(p => new { X = p.FirstName.Contains("o") })
					.Distinct());

			AssertQuery(
				db.Person
					.Select(p => new { Starts = p.FirstName.StartsWith("J"), Ends = p.FirstName.EndsWith("er") })
					.Distinct());

			db.Person
				.Select(p => new { X = p.FirstName.Contains(letter) })
				.Distinct()
				.Count()
				.ShouldBe(2);

			var equals = CompiledQuery.Compile((ITestDataContext dc, string name) => dc.Person
				.Select(p => new { X = p.FirstName.Equals(name) })
				.Distinct());

			AreEqual(
				Person
					.Select(p => new { X = p.FirstName.Equals("John") })
					.Distinct(),
				equals(db, "John"));
		}

		[Test]
		public void DistinctCountOfMemberAndEagerLoad([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var count = db.Parent
				.Select(p => new { p.ParentID, Kids = p.Children.Select(c => c.ChildID).ToList() })
				.Distinct()
				.Count();

			count.ShouldBe(
				Parent
					.Select(p => p.ParentID)
					.Distinct()
					.Count());

			db.Parent
				.Select(p => new { p.Value1, Kids = p.Children.Select(c => c.ChildID).ToList() })
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());

			// The columns an eager load reads stay DISTINCT columns when a later Select drops the collection.
			AssertQuery(
				db.Parent
					.LoadWith(p => p.Children) // for AssertQuery
					.Select(p => new { p.Value1, Kids = p.Children.Select(c => c.ChildID).ToList() })
					.Distinct()
					.Select(x => x.Value1),
				EqualityComparer<int?>.Default);
		}

		[Test]
		public void DistinctCountOfCollectionsMadeFromEagerLoad([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.Parent
				.Select(p => new { p.Value1, Kids = p.Children.Select(c => c.ChildID).ToArray() })
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());

			db.Parent
				.Select(p => new { p.Value1, Kids = p.Children.ToDictionary(c => c.ChildID) })
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());
		}

		static int CountParity(IEnumerable<Child> children) => children.Count() % 2;

		[Test]
		public void DistinctOfClientValueOverEagerLoad([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(
				() => db.Parent
					.Select(p => CountParity(p.Children))
					.Distinct()
					.Count());

			AssertNotConverted(
				() => db.Parent
					.Select(p => new { N = CountParity(p.Children) })
					.Distinct()
					.ToList());

			AssertNotConverted(
				() => db.Parent
					.Select(p => new { p.Value1, N = CountParity(p.Children) })
					.Distinct()
					.Count());

			AssertNotConverted(
				() => db.Parent
					.Select(p => new { N = p.ParentID == 1 ? 0 : CountParity(p.Children) })
					.Distinct()
					.Count());

			// The filter of the collection reads a column that the row does not hold. On YDB it holds the declared key of the parent,
			// which decides the column.
			if (!context.IsAnyOf(ProviderName.Ydb))
			{
				AssertNotConverted(
					() => db.Parent
						.Select(p => new { p.ParentID, N = CountParity(p.Children.Where(c => c.ChildID > p.Value1).ToList()) })
						.Distinct()
						.ToList());
			}
		}

		[Test]
		public void DistinctOfClientValueOverEagerLoadAndKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var parents = db.Parent.LoadWith(p => p.Children); // for AssertQuery

			AssertQuery(
				parents
					.Select(p => new { p.ParentID, N = CountParity(p.Children) })
					.Distinct());

			AssertQuery(
				parents
					.Select(p => new { p.ParentID, N = p.ParentID == 1 ? 0 : CountParity(p.Children) })
					.Distinct());

			db.Parent
				.Select(p => new { p.ParentID, N = CountParity(p.Children) })
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());

			// Each row has its own list, so the rows differ whatever the client-side value is.
			db.Parent
				.Select(p => new { Kids = p.Children.Select(c => c.ChildID).ToList(), N = CountParity(p.Children) })
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());
		}

		// The collection is keyed by the parent's key, which equals the foreign key the row holds.
		[Test]
		public void DistinctOfClientValueOverEagerLoadKeyedByRowForeignKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Child
				.Select(c => c.ParentID)
				.Distinct()
				.Count();

			var navigation = db.Child
				.Select(c => new { c.ParentID, N = CountParity(c.Parent!.Children) })
				.Distinct();

			AreEqual(
				Child
					.Select(c => new { c.ParentID, N = CountParity(c.Parent!.Children) })
					.Distinct(),
				navigation);

			navigation
				.Count()
				.ShouldBe(expected);

			var joined =
				(
					from c in db.Child
					join p in db.Parent on c.ParentID equals p.ParentID
					select new { c.ParentID, N = CountParity(p.Children) }
				)
				.Distinct();

			AreEqual(
				(
					from c in Child
					join p in Parent on c.ParentID equals p.ParentID
					select new { c.ParentID, N = CountParity(p.Children) }
				)
				.Distinct(),
				joined);

			joined
				.Count()
				.ShouldBe(expected);

			// A column that is not a key does not decide the key.
			AssertNotConverted(() => db.Child
				.Select(c => new { c.Parent!.Value1, N = CountParity(c.Parent!.Children) })
				.Distinct()
				.ToList());
		}

		// A collection made from a loaded one in more than one step is still another object for each row.
		[Test]
		public void DistinctCountOfCollectionsChainedFromEagerLoad([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.Parent
				.Select(p => new { p.Value1, Kids = p.Children.ToDictionary(c => c.ChildID).ToList() })
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());

			db.Parent
				.Select(p => new { p.Value1, Kids = p.Children.Select(c => c.ChildID).ToList().ToArray() })
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());

			db.Parent
				.Select(p => new { p.Value1, Kids = p.Children.Select(c => c.ChildID).ToList().AsReadOnly() })
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());
		}

		// A list constructed from a projection of a loaded collection is such a collection too.
		[Test]
		public void DistinctOfListConstructedFromLoadedCollection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var result = db.Parent
				.Select(p => new { p.Value1, Kids = new List<int>(p.Children.Select(c => c.ChildID)) })
				.Distinct()
				.ToList();

			result.Count.ShouldBe(Parent.Count());

			result
				.Sum(r => r.Kids.Count)
				.ShouldBe(Child.Count());
		}

		// So is a collection that a method makes from the constructed one.
		[Test]
		public void DistinctOfCollectionMadeFromConstructedOne([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.Parent
				.Select(p => new { p.Value1, Kids = new HashSet<int>(p.Children.Select(c => c.ChildID)).ToArray() })
				.Distinct()
				.ToList()
				.Sum(r => r.Kids.Length)
				.ShouldBe(Child.Count());

			db.Parent
				.Select(p => new { p.Value1, Kids = new List<int>(p.Children.Select(c => c.ChildID)).AsReadOnly() })
				.Distinct()
				.ToList()
				.Sum(r => r.Kids.Count)
				.ShouldBe(Child.Count());
		}

		// A string is compared by its characters, so one built from a loaded collection is a value of the client.
		[Test]
		public void DistinctOfStringConstructedFromLoadedCollection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(() => db.Parent
				.Select(p => new { p.Value1, S = new string(p.Children.Where(c => c.ChildID > 1000).Select(c => 'x').ToArray()) })
				.Distinct()
				.ToList());
		}

		// A method of the loaded list, or a conversion of it, makes such a collection as a method of Enumerable does.
		[Test]
		public void DistinctOfCollectionsMadeByListMethodOrCast([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var arrays = db.Parent
				.Select(p => new { p.Value1, Kids = p.Children.ToArray() })
				.Distinct()
				.ToList();

			arrays.Count.ShouldBe(Parent.Count());
			arrays
				.Sum(r => r.Kids.Length)
				.ShouldBe(Child.Count());

			var readOnly = db.Parent
				.Select(p => new { p.Value1, Kids = p.Children.AsReadOnly() })
				.Distinct()
				.ToList();

			readOnly.Count.ShouldBe(Parent.Count());
			readOnly
				.Sum(r => r.Kids.Count)
				.ShouldBe(Child.Count());

			var cast = db.Parent
				.Select(p => new { p.Value1, Kids = ((IEnumerable<Child>)p.Children).ToList() })
				.Distinct()
				.ToList();

			cast.Count.ShouldBe(Parent.Count());
			cast
				.Sum(r => r.Kids.Count)
				.ShouldBe(Child.Count());
		}

		[Test]
		public void DistinctOfNullCheckedCollection([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var lists = db.Parent
				.Select(p => new { p.ParentID, Kids = p.Children == null ? null : p.Children.ToList() })
				.Distinct();

			lists
				.Count()
				.ShouldBe(Parent.Count());

			lists
				.ToList()
				.Sum(r => r.Kids?.Count ?? 0)
				.ShouldBe(Child.Count());

			AreEqual(
				Parent
					.Select(p => new { p.ParentID, N = p.Children == null ? 0 : CountParity(p.Children) })
					.Distinct(),
				db.Parent
					.Select(p => new { p.ParentID, N = p.Children == null ? 0 : CountParity(p.Children) })
					.Distinct());
		}

		static int Twice(int value) => value * 2;

		static int Plus(int value, int add) => value + add;

		// What is computed in SQL from columns the row holds has one value for each row.
		[Test]
		public void DistinctOfClientValueOverColumnExpression([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var arithmetic = db.Parent
				.Select(p => new { p.ParentID, N = Twice(p.ParentID + 1) })
				.Distinct();

			AssertQuery(arithmetic);

			arithmetic
				.Count()
				.ShouldBe(Parent.Count());

			var coalesce = db.Parent
				.Select(p => new { p.Value1, N = Twice(p.Value1 ?? -1) })
				.Distinct();

			AssertQuery(coalesce);

			coalesce
				.Count()
				.ShouldBe(Parent.Select(p => p.Value1).Distinct().Count());

			AssertNotConverted(() => db.Child
				.Select(c => new { c.ParentID, N = Twice(c.ParentID * c.ChildID) })
				.Distinct()
				.ToList());
		}

		static string DistinctColumns(string sql)
		{
			var start = sql.IndexOf("DISTINCT", StringComparison.Ordinal);
			var end   = sql.IndexOf("FROM", start, StringComparison.Ordinal);

			return sql.Substring(start, end - start);
		}

		// A column computed from the other columns of the DISTINCT has one value for each distinct row, so a count
		// does not select it.
		[Test]
		public void DistinctCountLeavesOutComputedColumn([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			db.Parent
				.Select(p => new { p.ParentID, N = p.ParentID + 1 })
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());

			var computed = db.LastQuery!;

			DistinctColumns(computed)
				.ShouldNotContain(",", customMessage: computed);

			db.Parent
				.Select(p => new { p.ParentID, N = Twice(p.ParentID + 1) })
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());

			var clientValue = db.LastQuery!;

			DistinctColumns(clientValue)
				.ShouldNotContain(",", customMessage: clientValue);

			// A column computed from a column the DISTINCT does not select tells rows apart.
			db.Child
				.Select(c => new { c.ParentID, N = c.ChildID + 1 })
				.Distinct()
				.Count()
				.ShouldBe(
					Child
						.Select(c => new { c.ParentID, N = c.ChildID + 1 })
						.Distinct()
						.Count());

			var outside = db.LastQuery!;

			DistinctColumns(outside)
				.ShouldContain(",", customMessage: outside);

			// Two strings can be equal for the DISTINCT and differ for what is computed from them.
			db.Person
				.Select(p => new { p.FirstName, N = p.FirstName.Length })
				.Distinct()
				.Count()
				.ShouldBe(
					Person
						.Select(p => new { p.FirstName, N = p.FirstName.Length })
						.Distinct()
						.Count());

			var overString = db.LastQuery!;

			DistinctColumns(overString)
				.ShouldContain(",", customMessage: overString);
		}

		// A column the query makes equal to another column of the DISTINCT has one value for each distinct row too.
		[ThrowsForProvider("Ydb.Sdk.Ado.YdbException", TestProvName.AllYdb, ErrorMessage = "JOIN ON expression must be a conjunction of equality predicates")]
		[Test]
		public void DistinctCountLeavesOutEqualColumn([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var joined =
				from c in db.Child
				join p in db.Parent on c.ParentID equals p.ParentID
				select new { c.ParentID, ID = p.ParentID };

			joined
				.Distinct()
				.Count()
				.ShouldBe(
					Child
						.Where(c => Parent.Any(p => p.ParentID == c.ParentID))
						.Select(c => c.ParentID)
						.Distinct()
						.Count());

			var inner = db.LastQuery!;

			DistinctColumns(inner)
				.ShouldNotContain(",", customMessage: inner);

			var leftJoined =
				from c in db.Child
				from p in db.Parent
					.Where(p => p.ParentID == c.ParentID)
					.DefaultIfEmpty()
				select new { c.ParentID, ID = (int?)p.ParentID };

			leftJoined
				.Distinct()
				.Count()
				.ShouldBe(
					Child
						.Select(c => c.ParentID)
						.Distinct()
						.Count());

			var left = db.LastQuery!;

			DistinctColumns(left)
				.ShouldNotContain(",", customMessage: left);

			// Whether the join finds a row is decided here by a column the DISTINCT does not select.
			var filtered =
				from c in db.Child
				from p in db.Parent
					.Where(p => p.ParentID == c.ParentID && c.ChildID > p.ParentID + 10)
					.DefaultIfEmpty()
				select new { c.ParentID, ID = (int?)p.ParentID };

			filtered
				.Distinct()
				.Count()
				.ShouldBe(
					(
						from c in Child
						from p in Parent
							.Where(p => p.ParentID == c.ParentID && c.ChildID > p.ParentID + 10)
							.DefaultIfEmpty()
						select new { c.ParentID, ID = p == null ? (int?)null : p.ParentID }
					)
					.Distinct()
					.Count());

			var outside = db.LastQuery!;

			DistinctColumns(outside)
				.ShouldContain(",", customMessage: outside);
		}

		[Table]
		sealed class NoCaseName
		{
			[Column(DbType = "TEXT COLLATE NOCASE")] public string? Name { get; set; }
		}

		[Table]
		sealed class ExactName
		{
			[Column] public string? Name { get; set; }
		}

		// Two strings that are equal for the join are two values for the DISTINCT where their collations differ.
		[Test]
		public void DistinctCountKeepsEqualStringColumn([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var noCase = db.CreateLocalTable([new NoCaseName { Name = "x" }]);
			using var exact  = db.CreateLocalTable([new ExactName { Name = "x" }, new ExactName { Name = "X" }]);

			(
				from a in noCase
				join b in exact on a.Name equals b.Name
				select new { B = b.Name, A = a.Name }
			)
				.Distinct()
				.Count()
				.ShouldBe(2);
		}

		static string? Shout(string? value) => value?.ToUpperInvariant();

		// For the same reason the row that holds one of them does not hold the other.
		[Test]
		public void DistinctOfClientValueOverEqualStringColumn([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db     = GetDataContext(context);
			using var noCase = db.CreateLocalTable([new NoCaseName { Name = "x" }]);
			using var exact  = db.CreateLocalTable([new ExactName { Name = "x" }, new ExactName { Name = "X" }]);

			var query =
				(
					from a in noCase
					join b in exact on a.Name equals b.Name
					select new { a.Name, Loud = Shout(b.Name) }
				)
				.Distinct();

			Assert.That(
				() => query.ToList(),
				Throws.TypeOf<LinqToDBException>().With.Message.Contains("compute the value after Distinct()"));
		}

		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void DistinctCountOfEntityWithKeySelectsSubQueryOnce([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			db.Child
				.Select(c => new Child { ParentID = c.ParentID, ChildID = c.Parent!.Children.Count() })
				.Distinct()
				.Count()
				.ShouldBe(
					Child
						.Select(c => new { c.ParentID, N = c.Parent!.Children.Count() })
						.Distinct()
						.Count());

			var sql = db.LastQuery!;

			sql
				.Split(["SELECT"], StringSplitOptions.None)
				.Length
				.ShouldBe(4, sql);
		}

		static int CountSelects(string sql)
		{
			return CountOf(sql, "SELECT");
		}

		static int CountOf(string sql, string token)
		{
			return sql.Split([token], StringSplitOptions.None).Length - 1;
		}

		// The outer query, the DISTINCT and the correlated sub-query, whatever reads the member afterwards.
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void DistinctMemberReadInOtherShapesSelectsSubQueryOnce([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var query = db.Child
				.Select(c => new { c.ParentID, N = c.Parent!.Children.Count() })
				.Distinct();

			var expected = Child
				.Select(c => new { c.ParentID, N = c.Parent!.Children.Count() })
				.Distinct()
				.ToList();

			query
				.Count(x => x.N > 2)
				.ShouldBe(expected.Count(x => x.N > 2));

			CountSelects(db.LastQuery!)
				.ShouldBe(3, db.LastQuery);

			query
				.Select(x => x.N)
				.Count()
				.ShouldBe(expected.Count);

			CountSelects(db.LastQuery!)
				.ShouldBe(3, db.LastQuery);

			query
				.Max(x => x.N)
				.ShouldBe(expected.Max(x => x.N));

			CountSelects(db.LastQuery!)
				.ShouldBe(3, db.LastQuery);

			query
				.GroupBy(x => x.N)
				.Select(g => new { g.Key, Count = g.Count() })
				.ToList()
				.OrderBy(x => x.Key)
				.ShouldBe(
					expected
						.GroupBy(x => x.N)
						.Select(g => new { g.Key, Count = g.Count() })
						.OrderBy(x => x.Key));

			CountSelects(db.LastQuery!)
				.ShouldBe(3, db.LastQuery);
		}

		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void DistinctMemberOrderedAndLimitedSelectsSubQueryOnce([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			db.Child
				.Select(c => new { c.ParentID, N = c.Parent!.Children.Count() })
				.Distinct()
				.OrderBy(x => x.N)
				.ThenBy(x => x.ParentID)
				.Take(3)
				.ToList()
				.ShouldBe(
					Child
						.Select(c => new { c.ParentID, N = c.Parent!.Children.Count() })
						.Distinct()
						.OrderBy(x => x.N)
						.ThenBy(x => x.ParentID)
						.Take(3));

			// How many queries a limit takes differs by provider, so the sub-query itself is counted.
			CountOf(db.LastQuery!, "COUNT(*)")
				.ShouldBe(1, db.LastQuery);
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void DistinctMemberReadFromCorrelatedSourceSelectsSubQueryOnce([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var query =
				from p in db.Parent
				from x in db.Child
					.Select(c => new { c.ParentID, N = c.Parent!.Children.Count() })
					.Distinct()
					.Where(x => x.ParentID == p.ParentID)
					.Take(2)
				select x.N;

			var expected =
				from p in Parent
				from x in Child
					.Select(c => new { c.ParentID, N = c.Parent!.Children.Count() })
					.Distinct()
					.Where(x => x.ParentID == p.ParentID)
					.Take(2)
				select x.N;

			query
				.ToList()
				.OrderBy(n => n)
				.ShouldBe(expected.OrderBy(n => n));

			CountOf(db.LastQuery!, "COUNT(*)")
				.ShouldBe(1, db.LastQuery);
		}

		// Two different sub-queries over one navigation stay two.
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void DistinctDifferentSubQueriesOverOneNavigationStayApart([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var query = db.Child
				.Select(c => new { c.ParentID, A = c.Parent!.Children.Count(), B = c.Parent!.Children.Count(x => x.ChildID > 21) })
				.Distinct();

			var expected = Child
				.Select(c => new { c.ParentID, A = c.Parent!.Children.Count(), B = c.Parent!.Children.Count(x => x.ChildID > 21) })
				.Distinct()
				.ToList();

			query
				.Sum(x => x.A)
				.ShouldBe(expected.Sum(x => x.A));

			CountSelects(db.LastQuery!)
				.ShouldBe(4, db.LastQuery);

			query
				.Sum(x => x.B)
				.ShouldBe(expected.Sum(x => x.B));

			CountSelects(db.LastQuery!)
				.ShouldBe(4, db.LastQuery);
		}

		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void DistinctMemberReadAfterwardsSelectsSubQueryOnce([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var query = db.Child
				.Select(c => new { c.ParentID, N = c.Parent!.Children.Count() })
				.Distinct();

			query
				.Sum(x => x.N)
				.ShouldBe(
					Child
						.Select(c => new { c.ParentID, N = c.Parent!.Children.Count() })
						.Distinct()
						.Sum(x => x.N));

			var sql = db.LastQuery!;

			sql
				.Split(["SELECT"], StringSplitOptions.None)
				.Length
				.ShouldBe(4, sql);

			query
				.Where(x => x.N > 2)
				.Count()
				.ShouldBe(
					Child
						.Select(c => new { c.ParentID, N = c.Parent!.Children.Count() })
						.Distinct()
						.Count(x => x.N > 2));

			sql = db.LastQuery!;

			sql
				.Split(["SELECT"], StringSplitOptions.None)
				.Length
				.ShouldBe(4, sql);
		}

		// A count reads no row, so what only a client-side value reads is not selected.
		[Test]
		public void DistinctCountOfClientValueOverNavigationLoad([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			db.Child
				.Select(c => new { c.ParentID, N = CountParity(c.Parent!.Children) })
				.Distinct()
				.Count()
				.ShouldBe(
					Child
						.Select(c => c.ParentID)
						.Distinct()
						.Count());

			var sql = db.LastQuery!;

			DistinctColumns(sql)
				.ShouldNotContain(",", customMessage: sql);
			sql.ShouldNotContain("JOIN", customMessage: sql);
		}

		[Test]
		public void DistinctCountOfClientValueOverJoinedLoad([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			var query =
				from c in db.Child
				join p in db.Parent on c.ParentID equals p.ParentID
				select new { c.ParentID, N = CountParity(p.Children) };

			query
				.Distinct()
				.Count()
				.ShouldBe(
					Child
						.Select(c => c.ParentID)
						.Distinct()
						.Count());

			var sql = db.LastQuery!;

			DistinctColumns(sql)
				.ShouldNotContain(",", customMessage: sql);
		}

		[Test]
		public void DistinctOfClientValueOverColumnExpressionReadLater([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => new { p.ParentID, N = Twice(p.ParentID + 1) })
				.Distinct();

			AssertQuery(query.Select(x => x.N));

			AssertQuery(query.Where(x => x.ParentID > 1));

			AssertQuery(
				query
					.OrderBy(x => x.ParentID)
					.Take(2));

			AssertQuery(
				from x in query
				join c in db.Child on x.ParentID equals c.ParentID
				select new { x.N, c.ChildID });

			query
				.Max(x => x.ParentID)
				.ShouldBe(Parent.Max(p => p.ParentID));

			query
				.Count(x => x.ParentID > 1)
				.ShouldBe(Parent.Count(p => p.ParentID > 1));
		}

		// A constant or a variable does not tell two rows apart, so it is not a DISTINCT column.
		[Test]
		public void DistinctOfClientValueWithConstantArgument([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var add = 3;

			var constant = db.Parent
				.Select(p => new { p.ParentID, N = Plus(p.ParentID, 5) })
				.Distinct();

			AssertQuery(constant);

			constant
				.EnumQueries()
				.Single(q => q.Select.IsDistinct)
				.Select.Columns.Count.ShouldBe(1);

			var variable = db.Parent
				.Select(p => new { p.ParentID, N = Plus(p.ParentID, add) })
				.Distinct();

			AssertQuery(variable);

			variable
				.EnumQueries()
				.Single(q => q.Select.IsDistinct)
				.Select.Columns.Count.ShouldBe(1);
		}

		[Test]
		public void DistinctCountOfConditionalSelectsTestOnce([DataSources(false)] string context)
		{
			using var db = GetDataConnection(context);

			db.Parent
				.Select(p => new { p.ParentID, N = p.Value1 == null ? 0 : Twice(p.ParentID) })
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());

			var sql = db.LastQuery!;

			var tests = sql.Split(["IS NULL"], StringSplitOptions.None).Length - 1;

			// The key of the row decides the test. Only YDB declares it, and there the count selects no test at all.
			tests.ShouldBe(context.IsAnyOf(ProviderName.Ydb) ? 0 : 1, sql);
		}

		// An operator between the Select and the Distinct only wraps the query the expression is computed in.
		[Test]
		public void DistinctOfClientValueOverNestedColumnExpression([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Parent
				.Select(p => new { p.ParentID, N = Twice(p.ParentID + 1) });

			AssertQuery(
				query
					.Where(x => x.ParentID > 0)
					.Distinct());

			AssertQuery(
				query
					.OrderBy(x => x.ParentID)
					.Distinct());

			AssertQuery(
				query
					.Select(x => new { x.ParentID, x.N })
					.Distinct());

			query
				.Where(x => x.ParentID > 0)
				.Distinct()
				.Count()
				.ShouldBe(Parent.Count());
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[Test]
		public void DistinctOfClientValueOverColumnExpressionBeforeTake([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				db.Parent
					.Select(p => new { p.ParentID, N = Twice(p.ParentID + 1) })
					.OrderBy(x => x.ParentID)
					.Take(100)
					.Distinct());
		}

		// So does a join that keeps the values of the rows it joins to.
		[Test]
		public void DistinctOfClientValueOverColumnExpressionBeforeJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var inner =
				(
					from x in db.Child.Select(c => new { c.ParentID, N = Twice(c.ParentID + 1) })
					join p in db.Parent on x.ParentID equals p.ParentID
					select new { x.ParentID, x.N }
				)
				.Distinct();

			AssertQuery(inner);

			var left = db.Child
				.Select(c => new { c.ParentID, N = Twice(c.ParentID + 1) })
				.LeftJoin(
					db.Parent,
					(x, p) => x.ParentID == p!.ParentID,
					(x, p) => new { x.ParentID, x.N })
				.Distinct();

			var expected = Child
				.Select(c => new { c.ParentID, N = Twice(c.ParentID + 1) })
				.Distinct()
				.ToList();

			AreEqual(expected, left);

			left
				.Count()
				.ShouldBe(expected.Count);
		}

		// A column that the query makes equal to one the row holds has one value for each row, wherever the equality stands.
		[Test]
		public void DistinctOfClientValueOverEqualColumn([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var mainTable =
				(
					from c in db.Child
					join p in db.Parent on c.ParentID equals p.ParentID
					select new { p.ParentID, N = Twice(c.ParentID) }
				)
				.Distinct();

			AssertQuery(mainTable);

			var twoJoins =
				(
					from c in db.Child
					join p in db.Parent on c.ParentID equals p.ParentID
					join g in db.GrandChild on (int?)p.ParentID equals g.ParentID
					select new { c.ParentID, N = LastDigit(g.ParentID) }
				)
				.Distinct();

			AssertQuery(twoJoins);

			var where =
				(
					from c in db.Child
					from p in db.Parent
					where c.ParentID == p.ParentID
					select new { c.ParentID, N = Twice(p.ParentID) }
				)
				.Distinct();

			AssertQuery(where);

			where
				.Count()
				.ShouldBe(
					Child
						.Select(c => c.ParentID)
						.Distinct()
						.Count());

			// Where a left join finds no row, the key of the joined table does not tell the other one.
			AssertNotConverted(() =>
				(
					from p in db.Parent
					from c in db.Child
						.Where(c => c.ParentID == p.ParentID && c.ChildID > 30)
						.DefaultIfEmpty()
					select new { Key = (int?)c.ParentID, N = Twice(p.ParentID) }
				)
				.Distinct()
				.ToList());
		}

		// The columns of a set operation read other columns in each of its queries.
		[Test]
		public void DistinctOfClientValueOverSetOperationColumns([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(() => db.Parent
				.Select(p => new { X = p.ParentID, Y = p.ParentID })
				.Concat(db.Child.Select(c => new { X = c.ParentID, Y = c.ChildID }))
				.Select(r => new { r.X, N = Twice(r.Y) })
				.Distinct()
				.ToList());
		}

		public sealed record ParentWithTest(int ParentID, bool HasChild);

		// The null test of an entity is a column. Left to the client, it would make DISTINCT columns of the whole entity.
		[Test]
		public void DistinctOfNullCheckedEntity([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var withoutKey = db.Parent
				.Select(p => new { p.Value1, N = p == null ? 0 : Twice(p.Value1 ?? -1) })
				.Distinct();

			AssertQuery(withoutKey);

			withoutKey
				.Count()
				.ShouldBe(
					Parent
						.Select(p => p.Value1)
						.Distinct()
						.Count());

			var withClientTest =
				(
					from p in db.Parent
					from c in db.Child
						.Where(c => c.ParentID == p.ParentID)
						.DefaultIfEmpty()
					select new { p.ParentID, N = c != null && IsOdd(p.ParentID) ? 1 : 2 }
				)
				.Distinct();

			AssertQuery(withClientTest);

			withClientTest
				.Count()
				.ShouldBe(Parent.Count());

			var asArgument =
				(
					from p in db.Parent
					from c in db.Child
						.Where(c => c.ParentID == p.ParentID)
						.DefaultIfEmpty()
					select new ParentWithTest(p.ParentID, c != null)
				)
				.Distinct();

			AssertQuery(asArgument);

			asArgument
				.Count()
				.ShouldBe(Parent.Count());
		}

		// The constant of a joined source is NULL where the join finds no row, so the row has to decide whether it does.
		[Test]
		[ActiveIssue(6534, Configuration = TestProvName.AllNativeAccess, ErrorMessage = "{ ParentID = 5, N = 0 } <> { ParentID = 5, N = 1 }")]
		[ActiveIssue(6717, Configuration = TestProvName.AllMySql57, ErrorMessage = "{ ParentID = 1, N = 1 } <> { ParentID = 1, N = 0 }")]
		public void DistinctOfClientValueOverJoinedConstant([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var decided =
				(
					from p in db.Parent
					from c in db.Child
						.Where(c => c.ParentID == p.ParentID)
						.Select(c => new { Flag = (int?)Sql.AsSql(1) })
						.DefaultIfEmpty()
					select new { p.ParentID, N = LastDigit(c.Flag) }
				)
				.Distinct();

			AreEqual(
				Parent.Select(p => new { p.ParentID, N = Child.Any(c => c.ParentID == p.ParentID) ? 1 : 0 }),
				decided);

			decided
				.Count()
				.ShouldBe(Parent.Count());
		}

		[Test]
		public void DistinctOfClientValueOverJoinedConstantOutsideRow([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(() =>
				(
					from p in db.Parent
					from c in db.Child
						.Where(c => c.ParentID == p.ParentID && c.ChildID > 30)
						.Select(c => new { Flag = (int?)Sql.AsSql(1) })
						.DefaultIfEmpty()
					select new { p.Value1, N = LastDigit(c.Flag) }
				)
				.Distinct()
				.Count());
		}

		// The rows of each parent are limited after the DISTINCT.
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess3, TestProvName.AllMySql57, TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[Test]
		public void CorrelatedDistinctThenTake([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(
				from p in db.Parent
				from x in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => c.ParentID)
					.Distinct()
					.Take(2)
				select new { p.ParentID, X = x });

			AssertQuery(
				from p in db.Parent
				from x in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => new { c.ParentID, N = c.ParentID + 1 })
					.Distinct()
					.Take(2)
				select new { p.ParentID, X = x.ParentID });
		}

		// A parent has up to six values here, and without an order any two of them may come back, so the rows of
		// each parent are counted. A DISTINCT column that is not the key the rows are matched by needs a lateral join.
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllNativeAccess, TestProvName.AllFirebirdLess4, TestProvName.AllMySql57, TestProvName.AllSybase, TestProvName.AllSQLite, TestProvName.AllMariaDB, TestProvName.AllDB2, TestProvName.AllInformix, TestProvName.AllOracle11, ProviderName.PostgreSQL92], ErrorMessage = ErrorHelper.Error_OUTER_Joins)]
		[ThrowsRequiresCorrelatedSubquery]
		[Test]
		public void CorrelatedDistinctThenTakeLimitsRows([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var counted =
				from p in db.Parent
				from x in db.Child
					.Where(c => c.ParentID == p.ParentID)
					.Select(c => c.ChildID)
					.Distinct()
					.Take(2)
				select new { p.ParentID, X = x };

			counted
				.ToList()
				.GroupBy(r => r.ParentID)
				.Select(g => new { ParentID = g.Key, Count = g.Count() })
				.OrderBy(r => r.ParentID)
				.ShouldBe(
					Parent
						.Select(p => new { p.ParentID, Count = Math.Min(2, Child.Count(c => c.ParentID == p.ParentID)) })
						.Where(r => r.Count > 0)
						.OrderBy(r => r.ParentID));
		}

		// Counted on the client, the rows would be numbered after the DISTINCT.
		[Test]
		[ThrowsForProvider(typeof(LinqToDBException), TestProvName.AllNativeAccess, ProviderName.Firebird25, TestProvName.AllMySql57, ProviderName.SqlCe, TestProvName.AllSybase, ErrorMessage = ErrorHelper.Error_RowNumber)]
		public void DistinctOfRowIndex([DataSources] string context)
		{
			using var db = GetDataContext(context);

			db.Child
				.OrderBy(c => c.ChildID)
				.Select((c, i) => new { c.ParentID, Index = i })
				.Distinct()
				.ToList()
				.Count
				.ShouldBe(Child.Count());
		}

		[Test]
		public void DistinctOfClientValueOverRowIndex([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(() => db.Child
				.OrderBy(c => c.ChildID)
				.Select((c, i) => new { c.ParentID, N = Twice(i) })
				.Distinct()
				.ToList());
		}

		// The key a collection is loaded by is a DISTINCT column, so the row has to hold it.
		[Test]
		public void DistinctOfNullCheckedCollectionWithoutKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertNotConverted(() => db.Parent
				.Select(p => new { p.Value1, N = p.Children == null ? 0 : Twice(p.Value1 ?? -1) })
				.Distinct()
				.ToList());

			AssertNotConverted(() => db.Parent
				.Select(p => new { p.Value1, N = p.Children == null ? 0 : Twice(p.Value1 ?? -1) })
				.Distinct()
				.Count());
		}

		// A list made from a group is another object for each group, whether the guard leaves the group in the row or not.
		[Test]
		public void DistinctCountOfListMadeFromGroup([DataSources] string context, [Values] bool guardGrouping)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(guardGrouping));

			db.Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { Items = g.ToList() })
				.Distinct()
				.Count()
				.ShouldBe(
					Child
						.Select(c => c.ParentID)
						.Distinct()
						.Count());
		}

		// The join makes the parent's key equal to the foreign key the row holds, whatever else its condition reads.
		[Test]
		public void DistinctOfClientValueOverJoinedKey([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var expected = Child
				.Select(c => c.ParentID)
				.Distinct()
				.Count();

			var inner = db.Child
				.InnerJoin(
					db.Parent,
					(c, p) => c.ParentID == p.ParentID && c.ChildID > p.ParentID,
					(c, p) => new { c.ParentID, N = CountParity(p.Children) })
				.Distinct();

			inner
				.Count()
				.ShouldBe(expected);

			AreEqual(
				(
					from c in Child
					join p in Parent on c.ParentID equals p.ParentID
					where c.ChildID > p.ParentID
					select new { c.ParentID, N = CountParity(p.Children) }
				)
				.Distinct(),
				inner);

			var expression = db.Child
				.Select(c => new { c.ParentID, N = Twice(c.Parent!.ParentID + 1) })
				.Distinct();

			expression
				.Count()
				.ShouldBe(expected);

			AreEqual(
				Child
					.Select(c => new { c.ParentID, N = Twice(c.Parent!.ParentID + 1) })
					.Distinct(),
				expression);

			// Whether a left join finds the parent depends on ChildID, which the row does not hold.
			AssertNotConverted(() => db.Child
				.LeftJoin(
					db.Parent,
					(c, p) => c.ParentID == p.ParentID && c.ChildID > 21,
					(c, p) => new { c.ParentID, N = CountParity(p!.Children) })
				.Distinct()
				.ToList());
		}

		enum JoinKeyKind
		{
			First  = 1,
			Second = 2,
		}

		enum JoinKeyText
		{
			[MapValue("F")] First  = 1,
			[MapValue("S")] Second = 2,
		}

		readonly record struct JoinKeyId(int Value);

		sealed class JoinKeyIdConverter() : ValueConverter<JoinKeyId, int>(v => v.Value, v => new JoinKeyId(v), false);

		sealed class JoinKeyFlagConverter() : ValueConverter<bool, string>(v => v ? "Y" : "N", v => v == "Y", false);

		[Table]
		sealed class TextKeyRow
		{
			[PrimaryKey]                                                           public int         Id   { get; set; }
			[Column(Length = 10)]                                                  public JoinKeyText Text { get; set; }
			[Column, ValueConverter(ConverterType = typeof(JoinKeyFlagConverter))] public bool        Flag { get; set; }
			[Column(DataType = DataType.VarChar, Length = 36)]                     public Guid        Code { get; set; }
		}

		[Table]
		sealed class KeyedParent
		{
			[PrimaryKey]                                                          public int         Id     { get; set; }
			[Column]                                                              public Guid        Guid   { get; set; }
			[Column]                                                              public DateTime    Date   { get; set; }
			[Column]                                                              public JoinKeyKind Kind   { get; set; }
			[Column, ValueConverter(ConverterType = typeof(JoinKeyIdConverter))]  public JoinKeyId   Typed  { get; set; }
			[Column(Length = 10), NotNull]                                        public string      Name   { get; set; } = null!;
			[Column(Precision = 10, Scale = 2)]                                   public decimal     Amount { get; set; }
			[Column]                                                              public int?        Number { get; set; }
			[Column]                                                              public int?        UpId   { get; set; }

			[Association(ThisKey = nameof(UpId), OtherKey = nameof(Id), CanBeNull = true)]
			public KeyedParent? Up { get; set; }

			[Association(ThisKey = nameof(Guid), OtherKey = nameof(KeyedChild.Guid))]
			public List<KeyedChild> ByGuid { get; set; } = null!;

			[Association(ThisKey = nameof(Date), OtherKey = nameof(KeyedChild.Date))]
			public List<KeyedChild> ByDate { get; set; } = null!;

			[Association(ThisKey = nameof(Kind), OtherKey = nameof(KeyedChild.Kind))]
			public List<KeyedChild> ByKind { get; set; } = null!;

			[Association(ThisKey = nameof(Number), OtherKey = nameof(KeyedChild.Number))]
			public List<KeyedChild> ByNumber { get; set; } = null!;

			public static KeyedParent[] Data =>
			[
				new() { Id = 1, Guid = TestData.Guid1, Date = new DateTime(2026, 5, 4), Kind = JoinKeyKind.First,  Typed = new(1), Name = "a", Amount = 1.5m, Number = 11 },
				new() { Id = 2, Guid = TestData.Guid2, Date = new DateTime(2026, 5, 5), Kind = JoinKeyKind.Second, Typed = new(2), Name = "b", Amount = 2.5m, Number = 12, UpId = 1 },
			];
		}

		[Table]
		sealed class KeyedChild
		{
			[PrimaryKey]                                                          public int         Id       { get; set; }
			[Column]                                                              public Guid?       Guid     { get; set; }
			[Column]                                                              public DateTime    Date     { get; set; }
			[Column]                                                              public JoinKeyKind Kind     { get; set; }
			[Column, ValueConverter(ConverterType = typeof(JoinKeyIdConverter))]  public JoinKeyId   Typed    { get; set; }
			[Column(Length = 10), NotNull]                                        public string      Name     { get; set; } = null!;
			[Column(Precision = 10, Scale = 2)]                                   public decimal     Amount   { get; set; }
			[Column]                                                              public int?        Number   { get; set; }
			[Column]                                                              public int?        ParentId { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(KeyedParent.Id), CanBeNull = true)]
			public KeyedParent? ParentById { get; set; }

			[Association(ThisKey = nameof(Guid), OtherKey = nameof(KeyedParent.Guid), CanBeNull = true)]
			public KeyedParent? Parent { get; set; }

			[Association(ThisKey = nameof(Date), OtherKey = nameof(KeyedParent.Date), CanBeNull = true)]
			public KeyedParent? ParentByDate { get; set; }

			[Association(ThisKey = nameof(Kind), OtherKey = nameof(KeyedParent.Kind), CanBeNull = true)]
			public KeyedParent? ParentByKind { get; set; }

			[Association(ThisKey = nameof(Number), OtherKey = nameof(KeyedParent.Number), CanBeNull = true)]
			public KeyedParent? ParentByNumber { get; set; }

			public static KeyedChild[] Data =>
			[
				.. KeyedParent.Data.SelectMany(p => new[] { p.Id * 10, p.Id * 10 + 1 }, (p, id) => new KeyedChild
				{
					Id       = id,
					Guid     = p.Guid,
					Date     = p.Date,
					Kind     = p.Kind,
					Typed    = p.Typed,
					Name     = p.Name,
					Amount   = p.Amount,
					Number   = p.Number,
					ParentId = p.Id,
					Parent   = p,
				}),
				// Finds no parent by any of the keys.
				new() { Id = 99, Guid = null, Date = new DateTime(2000, 1, 1), Kind = (JoinKeyKind)3, Typed = new(3), Name = "z", Amount = 9m, Number = 13 },
			];
		}

		static string Describe<T>(T value) => string.Format(CultureInfo.InvariantCulture, "<{0}>", value);

		// A key counts as held through its join where its type has one way to write a value, whatever type that is.
		[Test]
		public void DistinctOfClientValueOverJoinedKeyOfType([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(KeyedParent.Data);
			using var children = db.CreateLocalTable(KeyedChild.Data);

			// The association is optional, so its join also checks that the child has a key, which it always has.
			AreEqual(
				KeyedChild.Data
					.Select(c => new { c.Guid, N = Describe(c.Parent?.Guid ?? default) })
					.Distinct(),
				children
					.Select(c => new { c.Guid, N = Describe(c.Parent!.Guid) })
					.Distinct());

			children
				.Select(c => new { c.Guid, N = Describe(c.Parent!.Guid) })
				.Distinct()
				.Count()
				.ShouldBe(3);

			Check(c => c.Date,  p => p.Date);
			Check(c => c.Kind,  p => p.Kind);
			Check(c => c.Typed, p => p.Typed);

			void Check<TKey>(Expression<Func<KeyedChild, TKey>> childKey, Expression<Func<KeyedParent, TKey>> parentKey)
			{
				var expected = KeyedParent.Data
					.AsQueryable()
					.Select(parentKey)
					.AsEnumerable()
					.Select(k => new { Key = k, N = Describe(k) });

				var query = MakeQuery(children, parents, childKey, parentKey);

				query
					.ToList()
					.OrderBy(r => r.N)
					.Select(r => (r.Key, r.N))
					.ShouldBe(expected.OrderBy(r => r.N).Select(r => (r.Key, r.N)));

				query
					.Count()
					.ShouldBe(2);
			}
		}

		static int CountOf<T>(IEnumerable<T> items) => items.Count();

		// A row that holds the key of a table row decides the rest of that row, and so what is reached from it.
		[Test]
		public void DistinctOfClientValueOverKeyedRow([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(KeyedParent.Data);
			using var children = db.CreateLocalTable(KeyedChild.Data);

			Check(parents .Select(p => new KeyValueRow<int?> { Key = p.Id,       N = Describe(p.Kind) }),                             2);
			Check(children.Select(c => new KeyValueRow<int?> { Key = c.ParentId, N = Describe(c.ParentById!.Kind) }),                 3);
			Check(children.Select(c => new KeyValueRow<int?> { Key = c.ParentId, N = Describe(CountOf(c.ParentById!.ByGuid)) }),      3);
			Check(children.Select(c => new KeyValueRow<int?> { Key = c.ParentId, N = Describe(c.ParentById!.Up!.Number) }),           3);
			Check(children.Select(c => new KeyValueRow<int?> { Key = c.ParentId, N = Describe(CountOf(c.ParentById!.Up!.ByGuid)) }),  3);

			// The key of the parent in between is not needed: its foreign key is.
			Check(children.Select(c => new KeyValueRow<int?> { Key = c.ParentById!.UpId, N = Describe(CountOf(c.ParentById!.Up!.ByGuid)) }), 2);

			// The other way round it decides nothing.
			AssertNotConverted(() => children
				.Select(c => new { c.ParentById!.Kind, N = Describe(c.ParentById!.Id) })
				.Distinct()
				.ToList());

			static void Check(IQueryable<KeyValueRow<int?>> rows, int count)
			{
				var expected = rows
					.ToList()
					.Select(r => (r.Key, r.N))
					.Distinct()
					.OrderBy(r => r.Key)
					.ToList();

				expected.Count.ShouldBe(count);

				rows
					.Distinct()
					.ToList()
					.Select(r => (r.Key, r.N))
					.OrderBy(r => r.Key)
					.ShouldBe(expected);

				rows
					.Distinct()
					.Count()
					.ShouldBe(count);
			}
		}

		// The association is keyed by another column than the primary key of the parent, so what the load reads is not that key.
		[Test]
		public void DistinctOfClientValueOverAssociationByOtherKey([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(KeyedParent.Data);
			using var children = db.CreateLocalTable(KeyedChild.Data);

			Check(children.Select(c => new KeyValueRow<Guid?>       { Key = c.Guid,   N = Describe(CountOf(c.Parent!.ByGuid)) }));
			Check(children.Select(c => new KeyValueRow<DateTime>    { Key = c.Date,   N = Describe(CountOf(c.ParentByDate!.ByDate)) }));
			Check(children.Select(c => new KeyValueRow<JoinKeyKind> { Key = c.Kind,   N = Describe(CountOf(c.ParentByKind!.ByKind)) }));

			// A key that can be NULL does not tell whether the parent is there. YDB joins by equalities only.
			if (!context.IsAnyOf(ProviderName.Ydb))
				Check(children.Select(c => new KeyValueRow<int?>    { Key = c.Number, N = Describe(CountOf(c.ParentByNumber!.ByNumber)) }));

			// Neither does the value of a guard say more than the row does.
			Check(children.Select(c => new KeyValueRow<Guid?>       { Key = c.Guid,   N = c.Parent == null ? "<0>" : Describe(CountOf(c.Parent.ByGuid)) }));

			// The key of the parent is another matter: the row does not hold it.
			AssertNotConverted(() => children
				.Select(c => new { c.Guid, N = Describe(c.Parent!.Id) })
				.Distinct()
				.ToList());

			static void Check<TKey>(IQueryable<KeyValueRow<TKey>> rows)
			{
				rows
					.Distinct()
					.ToList()
					.Select(r => r.N)
					.OrderBy(n => n)
					.ShouldBe(["<0>", "<2>", "<2>"]);

				rows
					.Distinct()
					.Count()
					.ShouldBe(3);
			}
		}

		[Table]
		sealed class CodedParent
		{
			[PrimaryKey] public int Id   { get; set; }
			[Column]     public int Code { get; set; }

			[Association(ThisKey = nameof(Code), OtherKey = nameof(CodedChild.ParentCode))]
			public List<CodedChild> Children { get; set; } = null!;

			public static readonly CodedParent[] Data =
			[
				new() { Id = 1, Code = 10 },
				new() { Id = 2, Code = 20 },
				new() { Id = 3, Code = 0 },
			];
		}

		[Table]
		sealed class CodedChild
		{
			[PrimaryKey] public int  Id         { get; set; }
			[Column]     public int? ParentCode { get; set; }

			[Association(ThisKey = nameof(ParentCode), OtherKey = nameof(CodedParent.Code), CanBeNull = true)]
			public CodedParent? Parent { get; set; }

			public static readonly CodedChild[] Data =
			[
				new() { Id = 1, ParentCode = 10 },
				new() { Id = 2, ParentCode = 10 },
				new() { Id = 3, ParentCode = 20 },
				new() { Id = 4, ParentCode = null },
				new() { Id = 5, ParentCode = 90 },
				new() { Id = 6, ParentCode = 0 },
			];

			public static int[] SiblingsOf(int? code)
			{
				if (code == null || !CodedParent.Data.Any(p => p.Code == code))
					return [];

				return Data
					.Where(c => c.ParentCode == code)
					.Select(c => c.Id)
					.ToArray();
			}
		}

		// The key of a parent that is not there is NULL, not the default of its type, which another parent has for a key.
		[Test]
		public void CollectionOfMissingParentWithDefaultKeyOfAnother([DataSources] string context, [Values] EagerLoadingStrategy strategy)
		{
			using var db       = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var parents  = db.CreateLocalTable(CodedParent.Data);
			using var children = db.CreateLocalTable(CodedChild.Data);

			var rows = children
				.Select(c => new
				{
					c.Id,
					c.ParentCode,
					Siblings = c.Parent!.Children
						.Select(s => s.Id)
						.ToList(),
				})
				.ToList();

			rows.Count.ShouldBe(CodedChild.Data.Length);

			foreach (var row in rows)
				row.Siblings.ShouldBe(CodedChild.SiblingsOf(row.ParentCode), ignoreOrder: true, customMessage: $"child {row.Id}");

			var distinct = children
				.Select(c => new
				{
					c.ParentCode,
					Siblings = c.Parent!.Children
						.Select(s => s.Id)
						.ToList(),
				})
				.Distinct()
				.ToList();

			distinct.Count.ShouldBe(5);

			foreach (var row in distinct)
				row.Siblings.ShouldBe(CodedChild.SiblingsOf(row.ParentCode), ignoreOrder: true, customMessage: $"code {row.ParentCode}");
		}

		[Table]
		sealed class RegionParent
		{
			[PrimaryKey(1)] public int Region { get; set; }
			[PrimaryKey(2)] public int Code   { get; set; }

			[Association(ThisKey = nameof(Code), OtherKey = nameof(RegionChild.ParentCode))]
			public List<RegionChild> Children { get; set; } = null!;

			public static readonly RegionParent[] Data =
			[
				new() { Region = 1, Code = 10 },
				new() { Region = 3, Code = 0 },
			];
		}

		[Table]
		sealed class RegionChild
		{
			[PrimaryKey] public int  Id           { get; set; }
			[Column]     public int? ParentRegion { get; set; }
			[Column]     public int? ParentCode   { get; set; }

			[Association(ThisKey = nameof(ParentCode), OtherKey = nameof(RegionParent.Code), CanBeNull = true)]
			public RegionParent? ByCode { get; set; }

			[Association(ThisKey = $"{nameof(ParentRegion)},{nameof(ParentCode)}", OtherKey = $"{nameof(RegionParent.Region)},{nameof(RegionParent.Code)}", CanBeNull = true)]
			public RegionParent? ByKey { get; set; }

			public static readonly RegionChild[] Data =
			[
				new() { Id = 1, ParentRegion = 1,    ParentCode = 10 },
				new() { Id = 4, ParentRegion = null, ParentCode = null },
				new() { Id = 5, ParentRegion = 9,    ParentCode = 90 },
				new() { Id = 6, ParentRegion = 3,    ParentCode = 0 },
			];
		}

		// A part of the primary key does not tell the row apart.
		[Test]
		public void CollectionOfMissingParentWithDefaultPartOfKeyOfAnother([DataSources] string context, [Values] EagerLoadingStrategy strategy)
		{
			using var db       = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var parents  = db.CreateLocalTable(RegionParent.Data);
			using var children = db.CreateLocalTable(RegionChild.Data);

			var rows = children
				.Select(c => new
				{
					c.Id,
					ByCode = c.ByCode!.Children
						.Select(s => s.Id)
						.ToList(),
					ByKey  = c.ByKey!.Children
						.Select(s => s.Id)
						.ToList(),
				})
				.ToList();

			rows.Count.ShouldBe(RegionChild.Data.Length);

			foreach (var row in rows)
			{
				int[] expected = row.Id is 1 or 6 ? [row.Id] : [];

				row.ByCode.ShouldBe(expected, ignoreOrder: true, customMessage: $"child {row.Id} by the code");
				row.ByKey .ShouldBe(expected, ignoreOrder: true, customMessage: $"child {row.Id} by the key");
			}
		}

		[Table]
		sealed class PlainParent
		{
			[PrimaryKey] public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(PlainChild.ParentId))]
			public List<PlainChild> Children { get; set; } = null!;
		}

		[Table]
		sealed class PlainChild
		{
			[PrimaryKey] public int  Id       { get; set; }
			[Column]     public int? ParentId { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(PlainParent.Id), CanBeNull = true)]
			public PlainParent? Parent { get; set; }
		}

		// The primary key of another parent is the default of its type.
		[Test]
		public void CollectionOfMissingParentWithDefaultPrimaryKeyOfAnother([DataSources] string context, [Values] EagerLoadingStrategy strategy)
		{
			using var db       = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var parents  = db.CreateLocalTable<PlainParent>([new() { Id = 0 }, new() { Id = 10 }]);
			using var children = db.CreateLocalTable<PlainChild>([new() { Id = 1, ParentId = 10 }, new() { Id = 2, ParentId = null }, new() { Id = 3, ParentId = 0 }]);

			var rows = children
				.OrderBy(c => c.Id)
				.Select(c => new
				{
					c.Id,
					Siblings = c.Parent!.Children
						.Select(s => s.Id)
						.ToList(),
				})
				.ToList();

			rows
				.Select(r => string.Join(",", r.Siblings))
				.ShouldBe(["1", "", "3"]);
		}

		[Table]
		sealed class StrictParent
		{
			[PrimaryKey] public int Id     { get; set; }
			[Column]     public int Code   { get; set; }
			[Column]     public int Region { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(StrictChild.ParentId))]
			public List<StrictChild> ById { get; set; } = null!;

			[Association(ThisKey = nameof(Code), OtherKey = nameof(StrictChild.ParentCode))]
			public List<StrictChild> ByCode { get; set; } = null!;

			[Association(ThisKey = $"{nameof(Region)},{nameof(Code)}", OtherKey = $"{nameof(StrictChild.ParentRegion)},{nameof(StrictChild.ParentCode)}")]
			public List<StrictChild> ByRegionAndCode { get; set; } = null!;

			[Association(ThisKey = $"{nameof(Region)},{nameof(Code)}", OtherKey = $"{nameof(StrictChild.NullableRegion)},{nameof(StrictChild.ParentCode)}")]
			public List<StrictChild> ByNullableRegionAndCode { get; set; } = null!;

			public static readonly StrictParent[] Data =
			[
				new() { Id = 0,  Code = 0,  Region = 0 },
				new() { Id = 10, Code = 20, Region = 1 },
			];
		}

		[Table]
		sealed class StrictChild
		{
			[PrimaryKey] public int  Id             { get; set; }
			[Column]     public int  ParentId       { get; set; }
			[Column]     public int  ParentCode     { get; set; }
			[Column]     public int  ParentRegion   { get; set; }
			[Column]     public int? NullableRegion { get; set; }

			[Association(ThisKey = nameof(ParentId), OtherKey = nameof(StrictParent.Id), CanBeNull = true)]
			public StrictParent? ById { get; set; }

			[Association(ThisKey = nameof(ParentCode), OtherKey = nameof(StrictParent.Code), CanBeNull = true)]
			public StrictParent? ByCode { get; set; }

			[Association(ThisKey = $"{nameof(ParentRegion)},{nameof(ParentCode)}", OtherKey = $"{nameof(StrictParent.Region)},{nameof(StrictParent.Code)}", CanBeNull = true)]
			public StrictParent? ByRegionAndCode { get; set; }

			[Association(ThisKey = $"{nameof(NullableRegion)},{nameof(ParentCode)}", OtherKey = $"{nameof(StrictParent.Region)},{nameof(StrictParent.Code)}", CanBeNull = true)]
			public StrictParent? ByNullableRegionAndCode { get; set; }

			public static readonly StrictChild[] Data =
			[
				new() { Id = 1, ParentId = 10, ParentCode = 20, ParentRegion = 1, NullableRegion = 1 },
				new() { Id = 2, ParentId = 90, ParentCode = 90, ParentRegion = 9, NullableRegion = null },
				new() { Id = 3, ParentId = 0,  ParentCode = 0,  ParentRegion = 0, NullableRegion = 0 },
			];
		}

		// The foreign key is never NULL, and the parent can be missing all the same.
		[Test]
		public void CollectionOfMissingParentOfKeyThatIsNeverNull([DataSources] string context, [Values] EagerLoadingStrategy strategy)
		{
			using var db       = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var parents  = db.CreateLocalTable(StrictParent.Data);
			using var children = db.CreateLocalTable(StrictChild.Data);

			Check(children.Select(c => new SiblingRow
			{
				Id       = c.Id,
				Siblings = c.ById!.ById
					.Select(s => s.Id)
					.ToList(),
			}));

			Check(children.Select(c => new SiblingRow
			{
				Id       = c.Id,
				Siblings = c.ByCode!.ByCode
					.Select(s => s.Id)
					.ToList(),
			}));

			Check(children.Select(c => new SiblingRow
			{
				Id       = c.Id,
				Siblings = c.ByRegionAndCode!.ByRegionAndCode
					.Select(s => s.Id)
					.ToList(),
			}));

			Check(children.Select(c => new SiblingRow
			{
				Id       = c.Id,
				Siblings = c.ByNullableRegionAndCode!.ByNullableRegionAndCode
					.Select(s => s.Id)
					.ToList(),
			}));

			static void Check(IQueryable<SiblingRow> rows)
			{
				rows
					.ToList()
					.OrderBy(r => r.Id)
					.Select(r => r.Id + ":" + string.Join(",", r.Siblings))
					.ShouldBe(["1:1", "2:", "3:3"]);
			}
		}

		// The key of the parent is read twice: by the load and by the row itself.
		[Test]
		public void KeyOfMissingParentBesideCollection([DataSources] string context, [Values(EagerLoadingStrategy.Default, EagerLoadingStrategy.KeyedQuery)] EagerLoadingStrategy strategy)
		{
			using var db       = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));
			using var parents  = db.CreateLocalTable(StrictParent.Data);
			using var children = db.CreateLocalTable(StrictChild.Data);

			children
				.Select(c => new
				{
					c.Id,
					Key      = (int?)c.ById!.Id,
					Siblings = c.ById!.ById
						.Select(s => s.Id)
						.ToList(),
				})
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => $"{r.Id}:{r.Key}:{string.Join(",", r.Siblings)}")
				.ShouldBe(["1:10:1", "2::", "3:0:3"]);
		}

		sealed class SiblingRow
		{
			public int       Id       { get; set; }
			public List<int> Siblings { get; set; } = null!;
		}

		[Test]
		public void CollectionThroughOptionalParent([DataSources] string context, [Values] EagerLoadingStrategy strategy)
		{
			using var db = GetDataContext(context, o => o.UseDefaultEagerLoadingStrategy(strategy));

			var rows = db.Child
				.Select(c => new
				{
					c.ParentID,
					Siblings = c.Parent!.Children
						.Select(s => s.ChildID)
						.ToList(),
				})
				.ToList();

			rows.Count.ShouldBe(Child.Count());

			foreach (var row in rows)
				row.Siblings.ShouldBe(SiblingsOf(row.ParentID), ignoreOrder: true, customMessage: $"parent {row.ParentID}");

			var loaded = db.Child
				.LoadWith(c => c.Parent!.Children)
				.ToList();

			loaded.Count.ShouldBe(Child.Count());

			foreach (var child in loaded)
			{
				child.Parent!.Children
					.Select(s => s.ChildID)
					.ShouldBe(SiblingsOf(child.ParentID), ignoreOrder: true, customMessage: $"parent {child.ParentID}");
			}

			IEnumerable<int> SiblingsOf(int parentId)
			{
				return Child
					.Where(c => c.ParentID == parentId)
					.Select(c => c.ChildID);
			}
		}

		static string DescribeObject     (object?       value) => "<" + value + ">";
		static string DescribeComparable (IComparable?  value) => "<" + value + ">";
		static string DescribeFormattable(IFormattable? value) => "<" + value + ">";
		static string DescribeValueType  (ValueType?    value) => "<" + value + ">";
		static string DescribeEnum       (Enum?         value) => "<" + value + ">";

		// The conversion asks for the NULL of a row that is not there, also where the value is boxed after it.
		[Test]
		public void DistinctOfClientValueOverBoxedKeyOfMissingRow([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(CodedParent.Data);
			using var children = db.CreateLocalTable(CodedChild.Data);

			var rows =
				from p in parents
				from c in children
					.Where(c => c.ParentCode == p.Code && c.Id > 2)
					.DefaultIfEmpty()
				select new
				{
					p.Code,
					c.ParentCode,
					N = DescribeObject((int?)c.Parent!.Code),
					C = DescribeComparable((int?)c.Parent!.Code),
					F = DescribeFormattable((int?)c.Parent!.Code),
					V = DescribeValueType((int?)c.Parent!.Code),
				};

			rows
				.Distinct()
				.ToList()
				.OrderBy(r => r.Code)
				.Select(r => (r.Code, r.ParentCode, r.N, r.C, r.F, r.V))
				.ShouldBe(
				[
					(0,  0,    "<0>",  "<0>",  "<0>",  "<0>"),
					(10, null, "<>",   "<>",   "<>",   "<>"),
					(20, 20,   "<20>", "<20>", "<20>", "<20>"),
				]);
		}

		// A value that is never NULL is boxed the same way, and a string is not boxed at all.
		[Test]
		public void DistinctOfClientValueOverColumnPassedAsInterface([DataSources] string context)
		{
			using var db      = GetDataContext(context);
			using var parents = db.CreateLocalTable(KeyedParent.Data);

			parents
				.Select(p => new
				{
					p.Id,
					C = DescribeComparable(p.Id),
					F = DescribeFormattable(p.Id),
					V = DescribeValueType(p.Id),
					O = DescribeObject(p.Id),
					E = DescribeEnum(p.Kind),
					S = DescribeComparable(p.Name),
				})
				.Distinct()
				.ToList()
				.OrderBy(r => r.Id)
				.Select(r => (r.C, r.F, r.V, r.O, r.E, r.S))
				.ShouldBe(
				[
					("<1>", "<1>", "<1>", "<1>", "<First>",  "<a>"),
					("<2>", "<2>", "<2>", "<2>", "<Second>", "<b>"),
				]);
		}

		// The row says whether the left-joined child is there, and with it whether the association of that child is.
		[Test]
		public void DistinctOfClientValueOverAssociationOfJoinedRow([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(KeyedParent.Data);
			using var children = db.CreateLocalTable(KeyedChild.Data);

			var rows =
				from p in parents
				from c in children
					.Where(c => c.Guid == p.Guid && c.Id > 19)
					.DefaultIfEmpty()
				select new { p.Guid, Key = c.Guid, N = Describe(CountOf(c.Parent!.ByGuid)), K = Describe((Guid?)c.Parent!.Guid) };

			rows
				.Distinct()
				.ToList()
				.OrderBy(r => r.N)
				.Select(r => (r.Guid, r.Key, r.N, r.K))
				.ShouldBe(
				[
					(TestData.Guid1, null,                  "<0>", "<>"),
					(TestData.Guid2, (Guid?)TestData.Guid2, "<2>", $"<{TestData.Guid2}>"),
				]);

			rows
				.Distinct()
				.Count()
				.ShouldBe(2);
		}

		// Here it does not: two children can hold the same key and only one of them be there, or the condition reads a column that
		// the row does not hold.
		[Test]
		public void DistinctOfClientValueOverAssociationOfUndecidedRow([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(KeyedParent.Data);
			using var children = db.CreateLocalTable(KeyedChild.Data);

			var joined =
				from p in parents
				from c in children
					.Where(c => c.Guid == p.Guid && c.Id > 19)
					.DefaultIfEmpty()
				select new { p, c };

			// NULL is both a child without a number and no child, and it finds the parents without a number for the former only.
			AssertNotConverted(() => joined
				.Select(r => new { r.c.Number, N = Describe(CountOf(r.c.ParentByNumber!.ByNumber)) })
				.Distinct()
				.ToList());

			// Whether the child is there says Id, and the row holds nothing that decides it.
			AssertNotConverted(() => joined
				.Select(r => new { r.p.Kind, N = Describe(r.c == null) })
				.Distinct()
				.ToList());
		}

		// A count selects neither the key a collection is loaded by nor the join it comes from where the row decides them.
		[Test]
		public void DistinctCountLeavesOutEqualKeyOfType([DataSources(false)] string context)
		{
			using var db       = GetDataConnection(context);
			using var parents  = db.CreateLocalTable(KeyedParent.Data);
			using var children = db.CreateLocalTable(KeyedChild.Data);

			Check(children.Select(c => new
			{
				c.Guid,
				K = c.Parent!.ByGuid
					.Select(k => k.Id)
					.ToList(),
			}));

			Check(children.Select(c => new
			{
				c.Date,
				K = c.ParentByDate!.ByDate
					.Select(k => k.Id)
					.ToList(),
			}));

			Check(children.Select(c => new
			{
				c.Kind,
				K = c.ParentByKind!.ByKind
					.Select(k => k.Id)
					.ToList(),
			}));

			Check(children.Select(c => new { c.Guid, N = CountOf(c.Parent!.ByGuid) }));
			Check(children.Select(c => new { c.Date, N = CountOf(c.ParentByDate!.ByDate) }));
			Check(children.Select(c => new { c.Kind, N = CountOf(c.ParentByKind!.ByKind) }));

			Check(children.Select(c => new { c.Guid, N = Describe(c.Parent!.Guid) }));

			void Check<T>(IQueryable<T> rows)
			{
				rows
					.Distinct()
					.Count()
					.ShouldBe(3);

				var sql = db.LastQuery!;

				DistinctColumns(sql)
					.ShouldNotContain(",", customMessage: sql);

				sql
					.ShouldNotContain("JOIN", customMessage: sql);
			}
		}

		[Table]
		sealed class BigNumberRow
		{
			[PrimaryKey] public int        Id    { get; set; }
			[Column]     public BigInteger Left  { get; set; }
			[Column]     public BigInteger Right { get; set; }
		}

		// Though the operators are methods of the type, the server has the same ones for its numbers.
		[Test]
		public void DistinctOfBigNumbers([IncludeDataSources(true, TestProvName.AllDuckDB)] string context)
		{
			var data = new[]
			{
				new BigNumberRow { Id = 1, Left = BigInteger.Pow(10, 30), Right = 3 },
				new BigNumberRow { Id = 2, Left = BigInteger.Pow(10, 30), Right = 3 },
				new BigNumberRow { Id = 3, Left = 7, Right = -2 },
			};

			using var db    = GetDataContext(context);
			using var table = db.CreateLocalTable(data);

			AreEqual(
				data
					.Select(r => new { Sum = r.Left + r.Right, Difference = r.Left - r.Right })
					.Distinct(),
				table
					.Select(r => new { Sum = r.Left + r.Right, Difference = r.Left - r.Right })
					.Distinct());
		}

		// The parent is joined only to a child with a number. The row does not hold the number, so the parent tells two rows with
		// equal keys apart. YDB joins by equalities only, Access finds the parent whatever the test says.
		[Test]
		public void DistinctCountKeepsJoinWithTestOfNullableColumn([DataSources(ProviderName.Ydb, TestProvName.AllNativeAccess)] string context)
		{
			var date = new DateTime(2026, 5, 4);

			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(KeyedParent.Data);
			using var children = db.CreateLocalTable(
			[
				new KeyedChild { Id = 1, Guid = TestData.Guid1, Number = 5, Name = "a", Date = date },
				new KeyedChild { Id = 2, Guid = TestData.Guid1, Name = "b", Date = date },
				new KeyedChild { Id = 3, Guid = TestData.Guid2, Number = 7, Name = "c", Date = date },
			]);

			var rows =
				from c in children
				from p in parents.LeftJoin(p => p.Guid == c.Guid && c.Number != null)
				select new { c.Guid, Key = (Guid?)p.Guid };

			rows
				.Distinct()
				.Count()
				.ShouldBe(3);

			rows
				.Distinct()
				.Where(r => r.Guid != TestData.Guid2)
				.Select(r => r.Guid)
				.ToList()
				.ShouldBe([TestData.Guid1, TestData.Guid1]);

			// The key itself is another matter: the equality says that it is not NULL.
			var keyed =
				from c in children
				from p in parents.LeftJoin(p => p.Guid == c.Guid && c.Guid != null)
				select new { c.Guid, Key = (Guid?)p.Guid };

			keyed
				.Distinct()
				.Count()
				.ShouldBe(2);
		}

		// A row of a set that leaves a key out holds NULL for it, whatever the query below the grouping makes that key equal to.
		[Test]
		public void DistinctCountKeepsKeysOfRollup([IncludeDataSources(
			true,
			TestProvName.AllSqlServer2008Plus,
			TestProvName.AllPostgreSQL95Plus,
			TestProvName.AllOracle,
			TestProvName.AllSapHana,
			TestProvName.AllDuckDB)]
			string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(KeyedParent.Data);
			using var children = db.CreateLocalTable(KeyedChild.Data);

			var groups =
				from p in parents
				join c in children on p.Date equals c.Date
				group c by Sql.GroupBy.Rollup(new { Parent = p.Date, Child = c.Date }) into g
				select new { g.Key.Parent, g.Key.Child, Count = g.Count() };

			var rows =
				from g in groups
				from p in parents
				where p.Id == 1
				select new { Parent = (DateTime?)g.Parent, Child = (DateTime?)g.Child };

			rows
				.Distinct()
				.Count()
				.ShouldBe(5);

			rows
				.Distinct()
				.ToList()
				.Count
				.ShouldBe(5);
		}

		sealed class JoinChain
		{
			public KeyedChild First { get; set; } = null!;
			public KeyedChild Last  { get; set; } = null!;
		}

		// Each join tests the one before it twice. Were each test answered anew, the time would double with every join.
		[Test, MaxTime(60000)]
		public void DistinctCountOverJoinChain([IncludeDataSources(TestProvName.AllSQLite, TestProvName.AllDuckDB)] string context)
		{
			using var db       = GetDataContext(context);
			using var children = db.CreateLocalTable(KeyedChild.Data);

			var chain = children.Select(c => new JoinChain { First = c, Last = c });

			for (var i = 0; i < 24; i++)
			{
				chain =
					from r in chain
					from c in children.LeftJoin(c => c.Id == r.Last.Id && Sql.ToNullable(r.Last.Id) != null && Sql.ToNullable(r.Last.Date) != null)
					select new JoinChain { First = r.First, Last = c };
			}

			chain
				.Select(r => new { r.First.Id, Key = (int?)r.Last.Id })
				.Distinct()
				.Count()
				.ShouldBe(KeyedChild.Data.Length);
		}

		// Two texts and two decimals can be equal for the server and still be written differently.
		[Test]
		public void DistinctOfClientValueOverJoinedKeyOfText([DataSources] string context)
		{
			using var db       = GetDataContext(context);
			using var parents  = db.CreateLocalTable(KeyedParent.Data);
			using var children = db.CreateLocalTable(KeyedChild.Data);

			AssertNotConverted(() => MakeQuery(children, parents, c => c.Name,   p => p.Name).ToList());
			AssertNotConverted(() => MakeQuery(children, parents, c => c.Amount, p => p.Amount).ToList());

			// A text is stored here too, whatever the type of the member is. The table is not there: the query is refused before.
			var texts = db.GetTable<TextKeyRow>();

			AssertNotConverted(() =>
				(
					from a in texts
					join b in texts on a.Text equals b.Text
					select new { a.Text, N = Describe(b.Text) }
				)
				.Distinct()
				.ToList());

			AssertNotConverted(() =>
				(
					from a in texts
					join b in texts on a.Flag equals b.Flag
					select new { a.Flag, N = Describe(b.Flag) }
				)
				.Distinct()
				.ToList());

			AssertNotConverted(() =>
				(
					from a in texts
					join b in texts on a.Code equals b.Code
					select new { a.Code, N = Describe(b.Code) }
				)
				.Distinct()
				.ToList());
		}

		[Table]
		sealed class PeriodRow
		{
			[PrimaryKey] public int      Id    { get; set; }
			[Column]     public DateTime Plain { get; set; }
			[Column]     public DateTime Start { get; set; }
			[Column]     public DateTime End   { get; set; }
		}

		[Test]
		public void DistinctOfDateDifference([DataSources(false)] string context)
		{
			var span  = new TimeSpan(1, 2, 3, 4);
			var plain = new DateTime(2026, 5, 4, 22, 10, 11);
			var start = new DateTime(2026, 1, 1);

			using var db = GetDataContext(context);
			using var t  = db.CreateLocalTable(new[]
			{
				new PeriodRow { Id = 1, Plain = plain, Start = start,            End = start + span            },
				new PeriodRow { Id = 2, Plain = plain, Start = start.AddDays(1), End = start.AddDays(1) + span },
			});

			var differences = t
				.Select(r => r.End - r.Start)
				.Distinct();

			var sums = t
				.Select(r => r.Plain + (r.End - r.Start))
				.Distinct();

			// Neither subtracts two dates, so the difference is computed on the client from columns the row does not hold.
			if (context.IsAnyOf(TestProvName.AllNativeAccess, TestProvName.AllInformix))
			{
				AssertNotConverted(() => differences.ToList());
				AssertNotConverted(() => sums.ToList());
				return;
			}

			differences
				.ToList()
				.ShouldBe([span]);

			// These subtract, and have nothing to add the difference with.
			if (context.IsAnyOf(TestProvName.AllDB2, TestProvName.AllSapHana))
			{
				Assert.That(
					() => sums.ToList(),
					Throws.TypeOf<LinqToDBException>().With.Message.Contains(ErrorHelper.Error_Interval_Shift));

				return;
			}

			sums
				.ToList()
				.ShouldBe([plain + span]);
		}

		sealed class KeyValueRow<TKey>
		{
			public TKey   Key { get; set; } = default!;
			public string N   { get; set; } = null!;
		}

		// from c in children join p in parents on c.Key equals p.Key select { c.Key, Describe(p.Key) }, distinct.
		static IQueryable<KeyValueRow<TKey>> MakeQuery<TKey>(
			IQueryable<KeyedChild>              children,
			IQueryable<KeyedParent>             parents,
			Expression<Func<KeyedChild, TKey>>  childKey,
			Expression<Func<KeyedParent, TKey>> parentKey)
		{
			var c   = childKey.Parameters[0];
			var p   = parentKey.Parameters[0];
			var row = Expression.Lambda<Func<KeyedChild, KeyedParent, KeyValueRow<TKey>>>(
				Expression.MemberInit(
					Expression.New(typeof(KeyValueRow<TKey>)),
					Expression.Bind(typeof(KeyValueRow<TKey>).GetProperty(nameof(KeyValueRow<>.Key))!, childKey.Body),
					Expression.Bind(typeof(KeyValueRow<TKey>).GetProperty(nameof(KeyValueRow<>.N))!, Expression.Call(typeof(DistinctTests), nameof(Describe), [typeof(TKey)], parentKey.Body))),
				c,
				p);

			return children
				.Join(parents, childKey, parentKey, row)
				.Distinct();
		}

		[Test]
		public void DistinctOfClientValueOverJoinedKeyOfCte([CteContextSource] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.AsCte()
				.Select(c => new { c.ParentID, N = CountParity(c.Parent!.Children) })
				.Distinct();

			var expected = Child
				.Select(c => c.ParentID)
				.Distinct()
				.Count();

			query
				.Count()
				.ShouldBe(expected);

			query
				.ToList()
				.Count
				.ShouldBe(expected);
		}

		[Test]
		public void DistinctWithNestedAssociationNavigation([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.GrandChild
				.LoadWith(gc => gc.Child!.Parent) // for AssertQuery
				.Select(gc => new { gc.GrandChildID, gc.Child!.Parent!.Value1 })
				.Distinct()
				.OrderBy(r => r.GrandChildID);

			AssertQuery(query);
		}

		[Test]
		public void DistinctWithAssociationAndJoin([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = from c in db.Child.LoadWith(c => c.Parent).Distinct()
				join p in db.Parent on c.ParentID equals p.ParentID
				select new { c.ChildID, ParentFromAssociation = c.Parent!.ParentID, ParentFromJoin = p.ParentID };

			AssertQuery(query.OrderBy(r => r.ChildID));
		}

		[Test]
		public void AssociationAfterDistinctWithThenLoad([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var query = db.Child
				.LoadWith(c => c.Parent)
				.ThenLoad(p => p!.Children)
				.Distinct()
				.OrderBy(c => c.ChildID);

			AssertQuery(query);
		}

		[Test]
		public void DistinctWithMultipleAssociationLevels([DataSources(TestProvName.AllClickHouse)] string context)
		{
			using var db = GetDataContext(context);

			var query = db.GrandChild
				.LoadWith(gc => gc.Child!.Parent) // for AssertQuery
				.Distinct()
				.Where(gc => gc.Child!.Parent!.ParentID > 0)
				.Select(gc => new { gc.GrandChildID, gc.Child!.ChildID, gc.Child.Parent!.ParentID })
				.OrderBy(r => r.GrandChildID);

			AssertQuery(query);
		}

		[Table]
		public class DistinctOrderByTable
		{
			[PrimaryKey] public int    Id { get; set; }
			[Column]     public int    F1 { get; set; }
			[Column]     public string F2 { get; set; } = null!;
			[Column]     public int    F3 { get; set; }

			public static readonly DistinctOrderByTable[] Data = new[]
			{
				new DistinctOrderByTable() { Id = 8, F1 = 8, F2 = "8", F3 = 5 },
				new DistinctOrderByTable() { Id = 3, F1 = 3, F2 = "3", F3 = 3 },
				new DistinctOrderByTable() { Id = 2, F1 = 2, F2 = "2", F3 = 1 },
				new DistinctOrderByTable() { Id = 6, F1 = 3, F2 = "3", F3 = 4 },
				new DistinctOrderByTable() { Id = 1, F1 = 3, F2 = "3", F3 = 7 },
				new DistinctOrderByTable() { Id = 5, F1 = 5, F2 = "5", F3 = 2 },
				new DistinctOrderByTable() { Id = 7, F1 = 2, F2 = "2", F3 = 8 },
				new DistinctOrderByTable() { Id = 4, F1 = 4, F2 = "4", F3 = 6 },
			};
		}

		[Test]
		public void DistinctOrderBy2([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);
			var res = t.Select(_ => new { _.F1, _.F2 }).Distinct().OrderByDescending(_ => _.F1).Select(_ => _.F2).ToArray();

			Assert.That(res, Has.Length.EqualTo(5));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0], Is.EqualTo("8"));
				Assert.That(res[1], Is.EqualTo("5"));
				Assert.That(res[2], Is.EqualTo("4"));
				Assert.That(res[3], Is.EqualTo("3"));
				Assert.That(res[4], Is.EqualTo("2"));
			}
		}

		[Test]
		public void DistinctOrderBySkipTake([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);
			var res = t.Select(_ => new { _.F1, _.F2 }).Distinct().OrderByDescending(_ => _.F1).Select(_ => _.F2).Skip(1).Take(2).ToArray();

			Assert.That(res, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0], Is.EqualTo("5"));
				Assert.That(res[1], Is.EqualTo("4"));
			}
		}

		[Test]
		public void DistinctOrderByTake([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);
			var res = t.Select(_ => new { _.F1, _.F2 }).Distinct().OrderByDescending(_ => _.F1).Select(_ => _.F2).Take(2).ToArray();

			Assert.That(res, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0], Is.EqualTo("8"));
				Assert.That(res[1], Is.EqualTo("5"));
			}
		}

		[Test]
		public void DistinctOrderBySkip([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);
			var res = t.Select(_ => new { _.F1, _.F2 }).Distinct().OrderByDescending(_ => _.F1).Select(_ => _.F2).Skip(2).ToArray();

			Assert.That(res, Has.Length.EqualTo(3));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0], Is.EqualTo("4"));
				Assert.That(res[1], Is.EqualTo("3"));
				Assert.That(res[2], Is.EqualTo("2"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2943")]
		public void OrderByDistinct([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);
			var res = t.OrderByDescending(_ => _.F3).Select(_ => new { _.F1, _.F2 }).Distinct().Select(_ => _.F2).ToArray();

			Assert.That(res, Has.Length.EqualTo(5));
			using (Assert.EnterMultipleScope())
			{
				// ordering optimized out for non-selected column and not preserved
				Assert.That(res, Contains.Item("2"));
				Assert.That(res, Contains.Item("3"));
				Assert.That(res, Contains.Item("4"));
				Assert.That(res, Contains.Item("8"));
				Assert.That(res, Contains.Item("5"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2943")]
		public void OrderByDistinctSkipTake([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);
			var res = t.OrderByDescending(_ => _.F3).Select(_ => new { _.F1, _.F2 }).Distinct().OrderBy(_ => _.F1).Select(_ => _.F2).Skip(1).Take(2).ToArray();

			Assert.That(res, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0], Is.EqualTo("3"));
				Assert.That(res[1], Is.EqualTo("4"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2943")]
		public void OrderByDistinctTake([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);
			var res = t.OrderByDescending(_ => _.F3).Select(_ => new { _.F1, _.F2 }).Distinct().OrderBy(_ => _.F1).Select(_ => _.F2).Take(2).ToArray();

			Assert.That(res, Has.Length.EqualTo(2));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0], Is.EqualTo("2"));
				Assert.That(res[1], Is.EqualTo("3"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2943")]
		public void OrderByDistinctSkip([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);
			var res = t.OrderByDescending(_ => _.F3).Select(_ => new { _.F1, _.F2 }).Distinct().OrderBy(r => r.F1).Select(_ => _.F2).Skip(2).ToArray();

			Assert.That(res, Has.Length.EqualTo(3));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0], Is.EqualTo("4"));
				Assert.That(res[1], Is.EqualTo("5"));
				Assert.That(res[2], Is.EqualTo("8"));
			}
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllNativeAccess], ErrorMessage = ErrorHelper.Error_Skip_in_Subquery)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2943")]
		public void OrderByDistinctSkipTakeFirst([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);
			var res = t.OrderByDescending(_ => _.F3).Skip(1).Take(4).Select(_ => new { _.F1, _.F2 }).Distinct().Select(_ => _.F2).ToArray();

			Assert.That(res, Has.Length.EqualTo(3));
			using (Assert.EnterMultipleScope())
			{
				// order not preserved
				Assert.That(res, Contains.Item("3"));
				Assert.That(res, Contains.Item("4"));
				Assert.That(res, Contains.Item("8"));
			}
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2943")]
		public void OrderByDistinctTakeFirst([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);
			var res = t.OrderByDescending(_ => _.F3).Take(5).Select(_ => new { _.F1, _.F2 }).Distinct().Select(_ => _.F2).ToArray();

			Assert.That(res, Has.Length.EqualTo(4));
			using (Assert.EnterMultipleScope())
			{
				// ordering not guaranteed
				Assert.That(res, Contains.Item("2"));
				Assert.That(res, Contains.Item("3"));
				Assert.That(res, Contains.Item("4"));
				Assert.That(res, Contains.Item("8"));
			}
		}

		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllSybase], ErrorMessage = ErrorHelper.Error_OrderBy_in_Derived)]
		[ThrowsForProvider(typeof(LinqToDBException), providers: [TestProvName.AllYdb, TestProvName.AllNativeAccess, TestProvName.AllSQLite], ErrorMessage = ErrorHelper.Error_Skip_in_Subquery)]
		[Test(Description = "https://github.com/linq2db/linq2db/issues/2943")]
		public void OrderByDistinctSkipFirst([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);
			var res = t.OrderByDescending(_ => _.F3).Skip(2).Select(_ => new { _.F1, _.F2 }).Distinct().Select(_ => _.F2).ToArray();

			Assert.That(res, Has.Length.EqualTo(5));
			using (Assert.EnterMultipleScope())
			{
				// ordering not preserved
				Assert.That(res, Contains.Item("4"));
				Assert.That(res, Contains.Item("8"));
				Assert.That(res, Contains.Item("3"));
				Assert.That(res, Contains.Item("5"));
				Assert.That(res, Contains.Item("2"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2943")]
		public void DistinctAfterOrderByThenByProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);

			var res = t.OrderByDescending(r => r.F1).ThenBy(r => r.F3).ThenBy(r => r.F2).Select(r => new { r.F1, r.F2 }).Distinct().ToArray();

			Assert.That(res, Has.Length.EqualTo(5));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].F2, Is.EqualTo("8"));
				Assert.That(res[1].F2, Is.EqualTo("5"));
				Assert.That(res[2].F2, Is.EqualTo("4"));
				Assert.That(res[3].F2, Is.EqualTo("3"));
				Assert.That(res[4].F2, Is.EqualTo("2"));
			}
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/2943")]
		public void DistinctAfterOrderByProjection([DataSources] string context)
		{
			using var db = GetDataContext(context);
			using var t = db.CreateLocalTable(DistinctOrderByTable.Data);

			var res = t.OrderByDescending(r => r.F1).Select(r => new { r.F1, r.F2 }).Distinct().ToArray();

			Assert.That(res, Has.Length.EqualTo(5));
			using (Assert.EnterMultipleScope())
			{
				Assert.That(res[0].F2, Is.EqualTo("8"));
				Assert.That(res[1].F2, Is.EqualTo("5"));
				Assert.That(res[2].F2, Is.EqualTo("4"));
				Assert.That(res[3].F2, Is.EqualTo("3"));
				Assert.That(res[4].F2, Is.EqualTo("2"));
			}
		}

		sealed class Level1
		{
			[PrimaryKey] public int Id { get; set; }

			[Association(ThisKey = nameof(Id), OtherKey = nameof(Level2.FK2))]
			public Level2 Lvl2 { get; set; } = null!;

			public static readonly Level1[] Data =
			[
				new Level1() { Id = 1 }
			];
		}

		sealed class Level2
		{
			[PrimaryKey] public int Id { get; set; }
			public int FK2 { get; set; }
			public int FK3 { get; set; }

			[Association(ThisKey = nameof(FK3), OtherKey = nameof(Level3.Id))]
			public Level3 Lvl3 { get; set; } = null!;

			[Association(ThisKey = nameof(FK3), OtherKey = nameof(Level3AllNull.Id))]
			public Level3AllNull Lvl3AllNull { get; set; } = null!;

			public static readonly Level2[] Data =
			[
				new Level2() { Id = 11, FK2 = 1, FK3 = 21 },
				new Level2() { Id = 12, FK2 = 1, FK3 = 21 }
			];
		}

		sealed class Level3
		{
			[PrimaryKey] public int Id { get; set; }
			public int Value { get; set; }

			public static readonly Level3[] Data =
			[
				new Level3() { Id = 21 },
				new Level3() { Id = 22 }
			];
		}

		sealed class Level3AllNull
		{
			public int? Id { get; set; }
			public int? Value { get; set; }

			public static readonly Level3AllNull[] Data =
			[
				new Level3AllNull() { Id = 21 },
				new Level3AllNull() { Id = 22 }
			];
		}

		[Test]
		public void DistinctSelectsUnusedColumn([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable(Level1.Data);
			using var t2 = db.CreateLocalTable(Level2.Data);
			using var t3 = db.CreateLocalTable(Level3.Data);

			t1.Select(c => c.Lvl2.Lvl3).Where(p => p.Id == 21).Distinct().Select(p => p.Value).Single();
		}

		[Test]
		public void DistinctSelectsUnusedColumn_Nullable([IncludeDataSources(TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context);
			using var t1 = db.CreateLocalTable(Level1.Data);
			using var t2 = db.CreateLocalTable(Level2.Data);
			using var t3 = db.CreateLocalTable(Level3AllNull.Data);

			t1.Select(c => c.Lvl2.Lvl3AllNull).Where(p => p.Id == 21).Distinct().Select(p => p.Value).Single();
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/424")]
		public void DistinctOrderByTakeOne([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(db.Parent.Distinct().OrderBy(_ => _.ParentID).Take(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/424")]
		public void DistinctOrderBySkipOneTakeOne([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(db.Parent.Distinct().OrderBy(_ => _.ParentID).Skip(1).Take(1));
		}

		[Test(Description = "https://github.com/linq2db/linq2db/issues/424")]
		public void DistinctOrderByDescendingSkipOneTakeOne([DataSources] string context)
		{
			using var db = GetDataContext(context);

			AssertQuery(db.Parent.Distinct().OrderByDescending(_ => _.ParentID).Skip(1).Take(1));
		}

		[Test]
		public void DistinctOfGroupReadByPartOfKey([DataSources] string context, [Values] bool guardGrouping)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(guardGrouping));

			AssertQuery(
				db.Child
					.GroupBy(c => new { c.ParentID, c.ChildID })
					.Distinct()
					.Select(g => new { g.Key.ParentID }));
		}

		[Test]
		public void DistinctOfRowWithGroup([DataSources] string context, [Values] bool guardGrouping)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(guardGrouping));

			var rows = db.Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { Group = g, Value = 1 })
				.Distinct();

			AssertQuery(rows.Select(r => new { r.Group.Key, r.Value }));
			AssertQuery(rows.Select(r => new { r.Value }));
		}

		static int Parity(IGrouping<int, Child> group) => group.Key % 2;

		[Test]
		public void DistinctOfClientValueOverGroup([DataSources] string context, [Values] bool guardGrouping)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(guardGrouping));

			var groups = db.Child.GroupBy(c => c.ParentID);

			AssertNotConverted(
				() => groups
					.Select(g => Parity(g))
					.Distinct()
					.Count());

			AssertNotConverted(
				() => groups
					.Select(g => new { V = 1, X = Parity(g) })
					.Distinct()
					.Count());

			AssertNotConverted(
				() => groups
					.Select(g => new { X = Parity(g) })
					.Distinct()
					.ToList());
		}

		[Test]
		public void DistinctOfClientValueOverGroupAndKey([DataSources] string context, [Values] bool guardGrouping)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(guardGrouping));

			var rows = db.Child
				.GroupBy(c => c.ParentID)
				.Select(g => new { g.Key, X = Parity(g) })
				.Distinct();

			AssertQuery(rows.Select(r => new { r.Key }));

			rows
				.Count()
				.ShouldBe(Child.Select(c => c.ParentID).Distinct().Count());
		}

		// The first query of the Concat reads one column for both members, the second does not.
		[Test]
		public void DistinctOfClientValueOverSetOperation([DataSources] string context)
		{
			using var db = GetDataContext(context);

			var rows = db.Child
				.Select(c => new { A = c.ParentID, B = c.ParentID })
				.Concat(db.Child.Select(c => new { A = c.ParentID, B = c.ChildID }));

			AssertNotConverted(
				() => rows
					.Select(r => new { r.A, N = LastDigit(r.B) })
					.Distinct()
					.ToList());

			AssertQuery(
				rows
					.Select(r => new { r.B, N = LastDigit(r.B) })
					.Distinct());
		}

		// SQLite only: the guard is raised while the query is built, before any provider takes part.
		[Test]
		public void DistinctOfGroupMeetsGuardWhenRead([IncludeDataSources(true, TestProvName.AllSQLite)] string context)
		{
			using var db = GetDataContext(context, o => o.UseGuardGrouping(true));

			var groups = db.Child.GroupBy(c => c.ParentID);
			var rows   = groups.Select(g => new { Group = g, Value = 1 });

			Assert.That(() => groups.Distinct().ToList(),     Throws.TypeOf<LinqToDBException>().With.Message.Contains("GuardGrouping"));
			Assert.That(() => rows.Distinct().ToList(),       Throws.TypeOf<LinqToDBException>().With.Message.Contains("GuardGrouping"));
			Assert.That(() => groups.Concat(groups).ToList(), Throws.TypeOf<LinqToDBException>().With.Message.Contains("GuardGrouping"));
		}
	}
}
